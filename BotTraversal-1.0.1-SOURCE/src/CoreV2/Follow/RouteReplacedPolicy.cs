#nullable disable
using System;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC256 (raid 20261210-160536, a large map, 230 - 262 s): two followers were sent to a trail step's staging point on
    /// an upper floor. A fight began and the followers' own fight logic gave the mover its own cover points on the ground.
    /// When the fight ended Bot Traversal still held its staging route, but the mover kept walking to the old cover points
    /// (one follower ran 101 m in 22 s, the other 107 m in 24 s). RouteLostPolicy (RC252) caught it only once the body
    /// stood still at the end of that path, 11 - 14 s later; by then the followers were below and the re-issued route
    /// took them back up.
    ///
    /// The rule: while Bot Traversal holds a route for the body, no fight is on, the own logic is plain following, the
    /// agent does not drive the body and the own logic is not waited for, a mover whose path leads more than
    /// <see cref="ReplacedMetres"/> away from Bot Traversal's target (while the body is still more than
    /// <see cref="RouteLostPolicy.ArriveMetres"/> from it) for <see cref="ReplacedSeconds"/> has had its route replaced.
    /// It is issued again from the same budget as a lost route (RouteLostPolicy.MaxReissues in its window), then given back.
    /// Told by the mover's destination only - no logic, mod or version name. Pure, offline-testable.
    /// </summary>
    internal static class RouteReplacedPolicy
    {
        internal const string Cause = "replaced";
        internal const float ReplacedMetres = 3f, ReplacedSeconds = 1f;

        /// <summary>The held route was replaced by another destination now.</summary>
        internal static bool Replaced(bool held, bool moverHasPath, float destinationToTarget, float bodyToTarget, bool agentDrives,
                                      bool ownLogicWaitedFor, bool fighting, bool ownLogicFollows)
            => held && moverHasPath && !agentDrives && !ownLogicWaitedFor && !fighting && ownLogicFollows &&
               !float.IsNaN(destinationToTarget) && !float.IsInfinity(destinationToTarget) && destinationToTarget > ReplacedMetres &&
               !float.IsNaN(bodyToTarget) && bodyToTarget > RouteLostPolicy.ArriveMetres;

        /// <summary>
        /// RC268 (raid 20261213-215932, RC267, 486 - 567 s): a follower was sent to a vault's start on top of a crate, 6 m away up
        /// a short ramp. The mover's path ended there, but the point it was walking to (its next waypoint, the ramp's foot) lay
        /// 4.2 - 4.7 m from the start, so the route was called replaced after 1 s, issued twice and given back. The own logic
        /// then walked the plain way to the player - 220 m round the yard - and every ~9 s the step was tried again: the
        /// follower ran back and forth while drifting 120 m away (30 such spells in the raid). The mover's destination is
        /// the end of its path when the path has one; the waypoint walked to now is used only when it does not.
        /// </summary>
        internal static float JudgedDistance(bool pathEndKnown, float pathEndToTarget, float waypointToTarget)
            => pathEndKnown && !float.IsNaN(pathEndToTarget) && !float.IsInfinity(pathEndToTarget) ? pathEndToTarget : waypointToTarget;

        /// <summary>What to do after the route was replaced for <paramref name="replacedFor"/> s (null: wait), given the re-issues in the window.</summary>
        internal static string Act(float replacedFor, int reissuesInWindow)
        {
            if (float.IsNaN(replacedFor) || replacedFor < ReplacedSeconds) return null;
            return reissuesInWindow < RouteLostPolicy.MaxReissues ? RouteLostPolicy.Reissue : RouteLostPolicy.GiveBack;
        }
    }
}
