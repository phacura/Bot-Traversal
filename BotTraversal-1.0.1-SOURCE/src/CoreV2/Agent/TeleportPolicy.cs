#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173h: the rules for a teleport of a follower (pure; TeleportGuard is the host).
    ///
    /// Raid 20261119-172209 (Customs, 33 F4 presses): PIT's F4 (Player.Teleport) moved a follower next to the player, but
    /// BotMover still held its NavMesh link at the point it left (_prevSuccessLinkedFrom, refreshed 0.02 s before the
    /// teleport). When BotMover ran again it put the body back there: Ghost 886.7 -> 887.7 s 226.6 m back to 261.2 / -185.5,
    /// Chris 1084.4 -> 1085.4 s 157.4 m back (the player pressed F4 again at 1090 s). The same stale link is what RC168d
    /// re-anchors after a crossing (BotMoverAdapter.Relink); a teleport needs it as well, whoever teleports the bot (PIT,
    /// another mod, EFT itself), so the guard works on Player.Teleport and on any one-tick body jump, never on PIT's code.
    ///
    ///  - a teleport: Player.Teleport moved the body more than 2 m, or the body moved more than 6 m in one tick (no bot runs
    ///    that far in a frame);
    ///  - after it, for 3 s, BotMover's link is re-anchored at the body whenever it is more than 1 m away from it;
    ///  - a pull-back: within those 3 s the body jumps back to within max(3 m, 15 % of the teleport) of the point it left
    ///    and more than 4 m from where it was put: it is put back there once more (at most twice per teleport);
    ///  - a regroup spot (a follower put within 10 m of its player): it must stand on the NavMesh (within 0.5 m), on the
    ///    player's floor (1.2 m), with a complete NavMesh path to the player no longer than max(8 m, 2 x the line + 4 m).
    ///    Otherwise the bot may be on another floor or fall (F4 "to another floor", "fall damage"): a ring spot round the
    ///    player that passes the same test is used instead.
    /// </summary>
    internal static class TeleportPolicy
    {
        internal const float TeleportMetres = 2f;          // Player.Teleport that far is a teleport (not a nudge)

        // RC196 (raid 20261125-212139, 516.1 s): the last step of Chris's failed DropDown #1000031 put him back at the nearer
        // end - the staging point on the pipe, as the drop had not gone down. The trail then gave the step up and no plain way
        // led off the pipe: the watchdog teleported him again 21 s later. A PIT follower's trail step is the way the player
        // went; its last step puts the follower at the far end (the settle point), once.
        internal const string FarEnd = "farEnd";

        /// <summary>RC196: the last step of a PIT follower's trail step teleports to the step's far end, not the nearer one.</summary>
        internal static bool ToFarEnd(bool pitFollower, bool trailStep) => pitFollower && trailStep;

        /// <summary>
        /// RC209: and when the staging point itself stands off the NavMesh (a later leg of a leg chain starts where the previous
        /// leg ended - raid 20261129-214646, leg 2 of #700007 on a trailer bed): the nearer end would put the follower back off
        /// the NavMesh, the settle point is on it.
        /// </summary>
        internal static bool ToFarEnd(bool pitFollower, bool trailStep, bool stagingOffNavMesh) => pitFollower && (trailStep || stagingOffNavMesh);
        internal const float BodyJumpMetres = 6f;          // one tick: no bot runs 6 m in a frame
        internal const float BodyJumpMaxSeconds = 0.5f;    // ... between two ticks at most this far apart
        internal const float SettleSeconds = 3f;           // the window in which BotMover's link is watched
        internal const float RelinkDriftMetres = 1f;       // the link this far from the body is re-anchored
        internal const float PullBackMinMetres = 3f, PullBackFraction = 0.15f;
        internal const float PullBackAwayMetres = 4f;      // ... and the body this far from where it was put
        internal const int MaxRestores = 2;
        internal const float RegroupNearLeaderMetres = 10f;
        internal const float SpotNavMeshMetres = 0.5f;
        internal const float SpotFloorMetres = 1.2f;
        internal const float SpotPathMinMetres = 8f, SpotPathRatio = 2f, SpotPathExtraMetres = 4f;

        /// <summary>Player.Teleport moved the body this far: a teleport.</summary>
        internal static bool IsTeleport(float moved) => Finite(moved) && moved > TeleportMetres;

        /// <summary>The body moved this far between two ticks this close in time: a teleport nobody announced.</summary>
        internal static bool IsBodyJump(float moved, float seconds)
            => Finite(moved) && Finite(seconds) && seconds >= 0f && seconds <= BodyJumpMaxSeconds && moved > BodyJumpMetres;

        /// <summary>Within the settle window after a teleport.</summary>
        internal static bool Settling(float sinceTeleport) => Finite(sinceTeleport) && sinceTeleport >= 0f && sinceTeleport <= SettleSeconds;

        /// <summary>BotMover's link is far enough from the body to pull it back: re-anchor it.</summary>
        internal static bool NeedsRelink(float sinceTeleport, float linkToBody)
            => Settling(sinceTeleport) && Finite(linkToBody) && linkToBody > RelinkDriftMetres;

        /// <summary>
        /// The body is back where it was teleported from: within max(3 m, 15 % of the teleport) of that point, more than 4 m
        /// from where it was put, inside the settle window. <paramref name="teleported"/> is the teleport's length.
        /// </summary>
        internal static bool IsPullBack(float sinceTeleport, float teleported, float toFrom, float toTarget)
        {
            if (!Settling(sinceTeleport) || !Finite(teleported) || !Finite(toFrom) || !Finite(toTarget)) return false;
            if (teleported <= PullBackAwayMetres) return false;
            return toFrom <= Math.Max(PullBackMinMetres, PullBackFraction * teleported) && toTarget > PullBackAwayMetres;
        }

        /// <summary>Put the body back where it was teleported to (at most twice per teleport).</summary>
        internal static bool Restore(bool pullBack, int restoresSoFar) => pullBack && restoresSoFar < MaxRestores;

        /// <summary>A follower teleported this close to its player is a regroup (F4, a liveness teleport): its spot is checked.</summary>
        internal static bool IsRegroup(bool follower, float toLeaderPlanar)
            => follower && Finite(toLeaderPlanar) && toLeaderPlanar <= RegroupNearLeaderMetres;

        /// <summary>
        /// RC264 (raid 20261213-153922): a short move by someone else - the game's own mover putting a body that left the NavMesh
        /// on a stair flight back on its last NavMesh point, 2.1 - 3.2 m - is no regroup. A body it put on the NavMesh is left where
        /// it is (a spot 2.3 m below the player on the same staircase is not another floor to fix: the respot moved the follower
        /// 2.1 m again, a second visible jump); only a body left off the NavMesh is still put on a ring spot. A long move
        /// (5 m or more) or a move during PIT's regroup is a regroup, checked as before.
        /// </summary>
        internal const float RespotMinMetres = 5f;

        internal static bool RespotAfter(float length, bool pitRegroup, string problem)
            => problem != null && (pitRegroup || (Finite(length) && length >= RespotMinMetres) || problem == "offNavMesh");

        /// <summary>
        /// A regroup spot the bot can stand on and walk from: on the NavMesh, on the player's floor, and a complete path to the
        /// player that is no detour. <paramref name="navMeshGap"/> &lt; 0 means no NavMesh near the spot.
        /// </summary>
        internal static string SpotProblem(float navMeshGap, float dyToLeader, bool pathComplete, float pathLength, float straight)
        {
            if (!Finite(navMeshGap) || navMeshGap < 0f || navMeshGap > SpotNavMeshMetres) return "offNavMesh";
            if (!Finite(dyToLeader) || Math.Abs(dyToLeader) > SpotFloorMetres) return "otherFloor";
            if (!pathComplete || !Finite(pathLength)) return "noPath";
            float s = Finite(straight) ? Math.Max(0f, straight) : 0f;
            if (pathLength > Math.Max(SpotPathMinMetres, SpotPathRatio * s + SpotPathExtraMetres)) return "detour";
            return null;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
