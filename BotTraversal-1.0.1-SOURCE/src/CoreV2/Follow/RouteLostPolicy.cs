#nullable disable
using System;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC252 (raid 20261210-130355, a large map, 213 - 232 s): a follower was sent to a trail step's staging point 23 m
    /// away while its own logic waited to heal. That logic stopped the mover once, which threw Bot Traversal's route away;
    /// the agent then took the step and waited in Tracking for a route that no longer existed, while the follower's own
    /// follow paths were still refused because Bot Traversal's route was "held". The body stood 13 s until the watchdog
    /// teleported it.
    ///
    /// The rule: while Bot Traversal holds a route for the body (a staging walk or a chase), the agent does not drive it
    /// and the own logic is not being waited for, a mover with no path that does not move, still more than
    /// <see cref="ArriveMetres"/> from the target for <see cref="LostSeconds"/>, has lost the route. It is issued again,
    /// at most <see cref="MaxReissues"/> times in <see cref="WindowSeconds"/>; after that the route is given back to the
    /// own logic: the step stays owed (never a failure) and is asked again after <see cref="GiveBackWaitSeconds"/>.
    /// Told by the mover's state only - no logic, mod or version name. Pure, offline-testable.
    /// </summary>
    internal static class RouteLostPolicy
    {
        internal const string Reason = "routeLost";
        internal const string Reissue = "reissue", GiveBack = "giveBack";
        internal const float LostSeconds = 1.5f, ArriveMetres = 2f, WindowSeconds = 20f, GiveBackWaitSeconds = 6f;
        internal const int MaxReissues = 2;

        /// <summary>The held route is gone now (no path, no motion, not there, nobody else meant to drive the body).</summary>
        internal static bool Lost(bool held, bool moverHasPath, bool moverMoving, bool agentDrives, bool ownLogicWaitedFor, float distanceToTarget)
            => held && !moverHasPath && !moverMoving && !agentDrives && !ownLogicWaitedFor &&
               !float.IsNaN(distanceToTarget) && distanceToTarget > ArriveMetres;

        /// <summary>What to do after the route was lost for <paramref name="lostFor"/> s (null: wait), given the re-issues in the window.</summary>
        internal static string Act(float lostFor, int reissuesInWindow)
        {
            if (float.IsNaN(lostFor) || lostFor < LostSeconds) return null;
            return reissuesInWindow < MaxReissues ? Reissue : GiveBack;
        }

        /// <summary>The re-issues still counted at <paramref name="sinceWindowStart"/> s into the window (0 once it has passed).</summary>
        internal static int InWindow(int reissues, float sinceWindowStart)
            => float.IsNaN(sinceWindowStart) || sinceWindowStart < 0f || sinceWindowStart >= WindowSeconds ? 0 : reissues;

        /// <summary>A trail result reason for a route given back this way (set aside, never counted toward giving the step up).</summary>
        internal static bool IsLost(string reason) => reason != null && reason.EndsWith(":" + Reason, StringComparison.Ordinal);
    }
}
