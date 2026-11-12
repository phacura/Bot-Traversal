#nullable disable
using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC168: while a test bot runs to a Native / QB / LB target, the run's mover is the only one that may give
    /// it a destination. The bot's own brain (patrol, look-around stops) kept replacing the target in the
    /// RC167b raid (a QB run walked 40 m and ended 80 m from its target). Destination writes and StopMove from
    /// anyone else are dropped while the run lasts; the test tool's own calls and Core v2's rejoin run inside
    /// <see cref="Issue"/>. ORBIT runs are left alone (ORBIT owns that bot). PIT followers are never test bots.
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
        }

        private static void Patch(Harmony harmony, MethodBase target, string prefix)
        {
            if (target == null) { Core.Logger.Instance?.LogWarning("[BT][TestTools] motion guard target missing for " + prefix); return; }
            try { harmony.Patch(target, prefix: new HarmonyMethod(typeof(TestBotMotionGuard), prefix) { priority = Priority.First }); }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] motion guard patch failed for " + prefix + ": " + e.Message); }
        }

        /// <summary>A foreign write to this bot is dropped.</summary>
        internal static bool Refuses(BotOwner bot)
        {
            if (issuing > 0 || bot == null || !TestBotRoster.Any || !TestBotRoster.IsTest(bot)) return false;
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

        private static bool MoverPrefix(BotMover __instance)
        {
            BotOwner bot = Core.FollowerMovementWriterAuthorityPatch.ResolveBotOwner(__instance);
            if (!Refuses(bot)) return true;
            Refused++;
            return false;
        }
    }
}
