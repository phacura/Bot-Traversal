#nullable disable
using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC252 (raid 20261210-130355, the player's question: do teammates with their own fight logic, not the one RC242 knows,
    /// see and use the links in a fight?): their moves did - every move ends in the game's GoToPoint, which
    /// PitOwnPathScope opens - but the logic chose its cover, its push point and its back-up step by asking the NavMesh
    /// itself, outside any scope, so a place reached only over a link counted as unreachable and a way over a link was
    /// never measured. RC242 opened such queries for one logic by its method names.
    ///
    /// Here the scope opens for the whole of a follower's own thinking: the game's brain agent update of a Core v2
    /// follower whose own moves may cross links now (FightTraversalPolicy.ScopesOwnThinking: a fight or a command, no BT
    /// route) runs inside the follower's link areas, whatever logic thinks for it. The hook is the game's own (the brain's
    /// agent type is read from BotOwner.Brain.Agent, its Update found by name); it runs first so a logic that replaces the
    /// update in its own prefix is covered, and closes in a finalizer. No mod name, no version: a missing type installs
    /// nothing. No feature logic here.
    /// </summary>
    internal static class OwnBrainScope
    {
        internal static bool Installed { get; private set; }
        internal static string Target { get; private set; }

        internal static void Install(Harmony harmony)
        {
            if (Installed || harmony == null) return;
            try
            {
                Type brain = AccessTools.Property(typeof(BotOwner), "Brain")?.PropertyType;
                Type agent = brain != null ? AccessTools.Property(brain, "Agent")?.PropertyType : null;
                MethodInfo update = agent != null ? AccessTools.Method(agent, "Update", Type.EmptyTypes) : null;
                if (update == null || update.IsAbstract) { V2Log.Warning("[BT][CoreV2] own brain scope: the brain agent's Update was not found"); return; }
                harmony.Patch(update,
                    prefix: new HarmonyMethod(typeof(OwnBrainScope), nameof(Prefix)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(OwnBrainScope), nameof(Finalizer)));
                Target = agent.Name + "." + update.Name;
                Installed = true;
            }
            catch (Exception e) { V2Log.Warning("[BT][CoreV2] own brain scope patch failed: " + e.Message); }
        }

        private static void Prefix(object __instance, out long __state)
        {
            __state = -1;
            try
            {
                if (!PitTrailDriver.AnyOwnThinking) return;
                BotOwner bot = PitTrailDriver.OwnThinker(__instance);
                if (!FightTraversalPolicy.ScopesOwnThinking(bot != null, bot != null)) return;
                int areas = PitTrailDriver.OwnPathAreas(bot);
                if (areas == 0 || !NavQueryObserver.PushScope(areas)) return;
                __state = NavQueryObserver.Calls;
                PitTrailDriver.BrainScopes++;
            }
            catch { __state = -1; }
        }

        private static void Finalizer(long __state)
        {
            if (__state < 0) return;
            PitTrailDriver.BrainScopeQueries += Math.Max(0L, NavQueryObserver.Calls - __state);
            NavQueryObserver.PopScope();
        }
    }
}
