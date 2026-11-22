#nullable disable
using System;
using EFT;
using HarmonyLib;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC173d: when a patrol-status change may not stop a Core v2 PIT follower. Pure.
    /// Raid 20261118-230254 (Customs): EFT's PatrollingData.Status setter calls BotOwner.StopMove when the status turns to
    /// its "stay" value, and PIT's peace-change handler sets that status every 1.5 - 2 s after a fight: 28 brakes of the
    /// followers while they ran after the player (16 in the raid before). A follower that runs after a moving player, not
    /// in a fight, not held (healing, a PIT command) and with a path keeps running; every other stop goes through as before.
    /// </summary>
    internal static class PatrolStopPolicy
    {
        internal const float MinBodySpeed = 1.0f;       // the follower is running (planar m/s)
        internal const float MinLeaderDistance = 5f;    // the moving-leader chase distance (F12 default): near the player PIT settles
        internal const float MinLeaderSpeed = 1.0f;     // MovingLeaderFollowPolicy.LeaderMovingSpeed

        internal static bool Refuse(bool insideStatusChange, bool coreV2Follower, string holdReason, string combatReason,
                                    bool moverHasPath, float bodySpeed, float leaderDistance, float leaderSpeed)
            => insideStatusChange && coreV2Follower && holdReason == null && combatReason == null && moverHasPath &&
               !float.IsNaN(bodySpeed) && bodySpeed >= MinBodySpeed &&
               !float.IsNaN(leaderDistance) && leaderDistance >= MinLeaderDistance &&
               !float.IsNaN(leaderSpeed) && leaderSpeed >= MinLeaderSpeed;
    }

    /// <summary>
    /// RC173d: refuses the stop EFT's patrol-status setter makes (PatrolStopPolicy) for a running Core v2 PIT follower.
    /// The hooks are EFT's own (PatrollingData.Status setter, BotOwner.StopMove), found by shape: no SAIN / ORBIT / PIT
    /// name or version. A missing hook installs nothing; any failure lets the stop through.
    /// </summary>
    internal static class PatrolStopGuard
    {
        [ThreadStatic] private static int statusDepth;
        internal static int Patches, Refused, Admitted;
        internal static bool Installed => Patches == 3;

        internal static void Install(Harmony harmony)
        {
            try
            {
                var setter = AccessTools.PropertySetter(typeof(PatrollingData), nameof(PatrollingData.Status));
                var stop = AccessTools.Method(typeof(BotOwner), nameof(BotOwner.StopMove), Type.EmptyTypes);
                if (setter == null || stop == null)
                {
                    V2Log.Warning("[BT][RC173d] patrol stop guard: hook missing (status setter " + (setter != null) + ", StopMove " + (stop != null) + ")");
                    return;
                }
                harmony.Patch(setter, prefix: new HarmonyMethod(typeof(PatrolStopGuard), nameof(StatusPrefix)) { priority = Priority.First },
                              finalizer: new HarmonyMethod(typeof(PatrolStopGuard), nameof(StatusFinalizer)));
                Patches += 2;
                harmony.Patch(stop, prefix: new HarmonyMethod(typeof(PatrolStopGuard), nameof(StopPrefix)) { priority = Priority.First });
                Patches++;
            }
            catch (Exception e) { V2Log.Warning("[BT][RC173d] patrol stop guard not installed: " + e.Message); }
        }

        private static void StatusPrefix() => statusDepth++;

        private static Exception StatusFinalizer(Exception __exception)
        {
            if (statusDepth > 0) statusDepth--;
            return __exception;
        }

        private static bool StopPrefix(BotOwner __instance)
        {
            if (statusDepth == 0 || !PitTrailDriver.Any) return true;
            try
            {
                if (!PitTrailDriver.PatrolStopRefusable(__instance)) { Admitted++; return true; }
                Refused++;
                return false;
            }
            catch { return true; }
        }

        internal static object Summary() => new { installed = Installed, patches = Patches, refused = Refused, admitted = Admitted };

        internal static void ResetRaid() { Refused = Admitted = 0; statusDepth = 0; }
    }
}
