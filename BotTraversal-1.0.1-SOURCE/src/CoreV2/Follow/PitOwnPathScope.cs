#nullable disable
using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC172b2 (the player's request after raid 20261117-150620: "the teammates follow me when I hide where it needs a
    /// vault, especially in a fight"): a Core v2 PIT follower's own GoToPoint (EFT's combat layers, a PIT command's walk)
    /// may plan over the links while it fights or runs a PIT command (PitTrailDriver.OwnPathAreas). The scope opens before
    /// the path is found and closes in a finalizer; BT's own calls (TestBotMotionGuard.Issue) bring their own scope. The
    /// agent then finds the link on the bot's route and crosses it, as for any route of BT's. No feature logic here: the
    /// rule is PitFollowerPolicy.OwnPathLinks.
    /// </summary>
    internal static class PitOwnPathScope
    {
        internal static bool Installed { get; private set; }

        internal static void Install(Harmony harmony)
        {
            if (Installed || harmony == null) return;
            MethodBase target = AccessTools.Method(typeof(BotOwner), "GoToPoint",
                new[] { typeof(Vector3), typeof(bool), typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            if (target == null) { V2Log.Warning("[BT][CoreV2] own-path scope: GoToPoint not found"); return; }
            try
            {
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(PitOwnPathScope), nameof(Prefix)),
                    finalizer: new HarmonyMethod(typeof(PitOwnPathScope), nameof(Finalizer)));
                Installed = true;
            }
            catch (Exception e) { V2Log.Warning("[BT][CoreV2] own-path scope patch failed: " + e.Message); }
        }

        private static void Prefix(BotOwner __instance, out bool __state)
        {
            __state = false;
            try
            {
                if (TestBotMotionGuard.Issuing) return;
                int areas = PitTrailDriver.Any ? PitTrailDriver.OwnPathAreas(__instance) : 0;
                bool general = false;
                // RC173: a general bot's own GoToPoint (EFT's layers, QuestingBots, LootingBots, ORBIT's native mover)
                if (areas == 0 && global::BotTraversal.CoreV2.Host.GeneralBots.Any)
                {
                    areas = global::BotTraversal.CoreV2.Host.GeneralBots.OwnPathAreas(__instance);
                    general = areas != 0;
                }
                if (areas == 0) return;
                __state = NavQueryObserver.PushScope(areas);
                if (__state) { if (general) global::BotTraversal.CoreV2.Host.GeneralBots.PathScopes++; else PitTrailDriver.OwnPathScopes++; }
            }
            catch { }
        }

        private static void Finalizer(bool __state)
        {
            if (__state) NavQueryObserver.PopScope();
        }
    }
}
