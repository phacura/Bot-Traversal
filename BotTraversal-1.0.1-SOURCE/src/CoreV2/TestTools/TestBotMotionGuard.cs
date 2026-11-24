#nullable disable
using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC168: while a test bot runs to a Native / QB / LB target, the run's mover is the only one that may give
    /// it a destination. The bot's own brain (patrol, look-around stops) kept replacing the target in the
    /// RC167b raid (a QB run walked 40 m and ended 80 m from its target). Destination writes and StopMove from
    /// anyone else are dropped while the run lasts; the test tool's own calls and Core v2's rejoin run inside
    /// <see cref="Issue"/>. ORBIT runs are left alone (ORBIT owns that bot). PIT followers are never test bots.
    /// RC172b: a Core v2 PIT follower is guarded the same way while a BT route or its agent holds it (PitTrailDriver.Guards);
    /// PIT 1.1.2 writes its follow way to BotPathController.GoToByWay directly, refused here too for those followers only.
    /// </summary>
    internal static class TestBotMotionGuard
    {
        private static bool installed;
        private static int issuing;
        internal static int Refused;

        internal struct IssueScope : IDisposable
        {
            public void Dispose() { if (issuing > 0) issuing--; }
        }

        /// <summary>Writes inside this scope come from the test tool or Core v2 and are never refused.</summary>
        internal static IssueScope Issue() { issuing++; return new IssueScope(); }

        internal static bool Issuing => issuing > 0;

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            installed = true;
            Patch(harmony, AccessTools.Method(typeof(BotOwner), "GoToPoint",
                new[] { typeof(Vector3), typeof(bool), typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }), nameof(GoToPointPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotOwner), "StopMove"), nameof(StopMovePrefix));
            Patch(harmony, AccessTools.Method(typeof(BotMover), "GoToByWay", new[] { typeof(Vector3[]), typeof(float) }), nameof(GoToByWayPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotMover), "GoToPointNoWay"), nameof(MoverPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotPathController), "GoToByWay", new[] { typeof(Vector3[]), typeof(float) }), nameof(PathControllerPrefix));   // RC172b
        }

        private static void Patch(Harmony harmony, MethodBase target, string prefix)
        {
            if (target == null) { V2Log.Warning("[BT][TestTools] motion guard target missing for " + prefix); return; }
            try { harmony.Patch(target, prefix: new HarmonyMethod(typeof(TestBotMotionGuard), prefix) { priority = Priority.First }); }
            catch (Exception e) { V2Log.Warning("[BT][TestTools] motion guard patch failed for " + prefix + ": " + e.Message); }
        }

        /// <summary>A foreign write to this bot is dropped.</summary>
        internal static bool Refuses(BotOwner bot)
        {
            if (issuing > 0 || bot == null) return false;
            if (global::BotTraversal.CoreV2.Follow.PitTrailDriver.Any && global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tracks(bot))
            {
                // RC172b: a Core v2 PIT follower: PIT's paths and stops wait while BT's route or the agent holds it
                if (!global::BotTraversal.CoreV2.Follow.PitTrailDriver.Guards(bot)) return false;
                global::BotTraversal.CoreV2.Follow.PitTrailDriver.NoteRefused(bot);
                return true;
            }
            if (!TestBotRoster.Any || !TestBotRoster.IsTest(bot)) return false;
            if (global::BotTraversal.CoreV2.Agent.MotionDriver.IsLeased(bot)) return true;
            return TestBotTargets.GuardsRun(bot.ProfileId);
        }

        private static bool GoToPointPrefix(BotOwner __instance, ref NavMeshPathStatus __result)
        {
            if (!Refuses(__instance)) return true;
            Refused++;
            __result = NavMeshPathStatus.PathComplete; // the bot is moving, to the test target
            return false;
        }

        private static bool StopMovePrefix(BotOwner __instance)
        {
            if (!Refuses(__instance)) return true;
            Refused++;
            return false;
        }

        private static bool GoToByWayPrefix(BotMover __instance) => MoverPrefix(__instance);

        private static readonly FieldInfo BotDataOwnerField = AccessTools.Field(typeof(BotData), "_owner");

        /// <summary>RC172b: PIT's follow way to a Core v2 follower (BotPathController.GoToByWay); test bots keep BotMover's own re-paths.</summary>
        private static bool PathControllerPrefix(BotPathController __instance)
        {
            if (issuing > 0 || BotDataOwnerField == null || !global::BotTraversal.CoreV2.Follow.PitTrailDriver.Any) return true;
            BotOwner bot;
            try { bot = BotDataOwnerField.GetValue(__instance) as BotOwner; } catch { return true; }
            if (bot == null || !global::BotTraversal.CoreV2.Follow.PitTrailDriver.Guards(bot)) return true;
            if (!global::BotTraversal.CoreV2.Host.PitContract.IsPitFollowCall()) return true;   // only PIT's follow way (a stack walk: last); RC184: Core v2's own (item 13 C)
            global::BotTraversal.CoreV2.Follow.PitTrailDriver.NoteRefused(bot);
            Refused++;
            return false;
        }

        private static bool MoverPrefix(BotMover __instance)
        {
            BotOwner bot = global::BotTraversal.CoreV2.Host.MovementWriters.ResolveBotOwner(__instance);   // RC179 (item 4)
            if (!Refuses(bot)) return true;
            Refused++;
            return false;
        }
    }
}
