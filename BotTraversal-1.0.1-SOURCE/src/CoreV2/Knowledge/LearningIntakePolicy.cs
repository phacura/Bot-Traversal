#nullable disable
using System;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC171d pure learning audit (offline-tested): which WalkThrough / DropDown demonstrations teach nothing a bot
    /// needs. Raid 20261116-135548: the legacy learner turned every crouched step into a WalkThrough candidate without
    /// any NavMesh check (FollowerCapabilityPosturePolicy.Capture): #298 (0.44 m crouched in a room, NavMesh path 0.44 m)
    /// was learned at 539 s and Chris failed it twice at 605 / 611 s; #300 was a 5.2 m crouched run down a staircase
    /// (NavMesh path complete at every step). The Learning file holds 18 such crouch records (speed 0.00 - 0.82 m/s,
    /// 0.44 - 2.2 m) and DropDowns of 0.56 - 0.67 m over 0.5 - 0.6 m on staircases (606, -126: three steps at a run).
    ///
    /// Rules, for WalkThrough and DropDown only (Vault / Climb / Jump are actions the NavMesh cannot do):
    ///   crouched WalkThrough: crouchNotMoving (demonstrated under 0.3 m/s: a crouched stance, not a passage),
    ///     crouchTooShort (under 0.6 m: a posture change in place), crouchNotNeeded (a standing body fits along the line
    ///     and the plain NavMesh already walks it); a crouch passage with a low ceiling is kept;
    ///   standing WalkThrough / DropDown: navMeshWalks (a standing body fits along the line and the plain NavMesh path
    ///     between the two ends, BT link areas hidden, is complete and at most 1.6 x planar + height + 0.5 m: stairs and
    ///     ordinary floor, the RC171b stair rule).
    /// An end the NavMesh cannot be sampled at (within 0.6 m, 0.4 m of height: a ledge top is never projected onto the
    /// floor below) and a line a standing body does not fit keep the record. No Unity types.
    /// </summary>
    internal static class LearningIntakePolicy
    {
        internal const float CrouchedPose = 0.6f;               // FollowerCapabilityPosturePolicy.Crouched
        internal const float StillSpeed = 0.3f, MinCrouchPassage = 0.6f;
        internal const float PathSlope = 1.6f, PathSlack = 0.5f;
        internal const float SampleRadius = 0.6f, SampleMaxDy = 0.4f;
        // the standing body along the line: a capsule from 0.30 m to 1.70 m above the line, radius 0.25 m, every 0.25 m
        internal const float BodyStep = 0.25f, BodyBottom = 0.55f, BodyTop = 1.45f, BodyRadius = 0.25f;
        internal const int MaxBodySamples = 40;
        // RC171f: the standing body is checked along the lane the player walked (start, corridor samples, end), not the
        // straight line between the ends: raid 20261116-155800 learned an L-shaped crouched walk in the #298 room
        // (618.6, -125.2) -> corner (621.2, -125.5) -> (622.5, -127.6) whose straight line cuts the room corner, so the body
        // "hit" the wall there and the record was kept as a crouch passage; both followers crouched through it next raid.
        internal const int MaxLaneBodySamples = 120;
        internal const float LaneMinSpacing = 0.05f;
        // RC171e: a NavMesh path segment steeper than 50 degrees (and over 0.5 m of height) is a baked drop link, not
        // stairs (NavMesh surfaces stay under the agent slope): such a path does not "walk" and the record is kept
        internal const float SteepRatio = 1.2f, SteepMinDrop = 0.5f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal static bool IsWalk(string kind) => string.Equals(kind, "WalkThrough", StringComparison.OrdinalIgnoreCase);
        internal static bool IsDrop(string kind) => string.Equals(kind, "DropDown", StringComparison.OrdinalIgnoreCase);
        internal static bool Audited(string kind) => IsWalk(kind) || IsDrop(kind);

        /// <summary>The legacy crouch pose (PoseLevel at most 0.6); an invalid pose is standing.</summary>
        internal static bool Crouched(float pose) => Finite(pose) && pose >= 0f && pose <= CrouchedPose;

        /// <summary>The plain NavMesh path is about the straight walk: complete, at most 1.6 x planar + |dy| + 0.5 m.</summary>
        internal static bool PathWalks(bool complete, float pathLength, float planar, float dy)
            => complete && Finite(pathLength) && Finite(planar) && Finite(dy) && pathLength <= planar * PathSlope + Math.Abs(dy) + PathSlack;

        /// <summary>Null: keep the record; else why it teaches nothing (see the class comment).</summary>
        internal static string Verdict(string kind, float pose, string mode, float speed, float planar, float dy,
                                       bool sampled, bool complete, float pathLength, bool bodyBlocked)
            => Verdict(kind, pose, mode, speed, planar, dy, sampled, complete, pathLength, bodyBlocked, false);

        /// <summary>RC171e: as above; a path with a steep segment (SteepSegment: a baked drop link) does not walk.</summary>
        internal static string Verdict(string kind, float pose, string mode, float speed, float planar, float dy,
                                       bool sampled, bool complete, float pathLength, bool bodyBlocked, bool pathSteep)
        {
            if (!Audited(kind)) return null;
            bool walks = !bodyBlocked && sampled && !pathSteep && PathWalks(complete, pathLength, planar, dy);
            if (IsWalk(kind) && Crouched(pose))
            {
                if (!string.IsNullOrEmpty(mode) && Finite(speed) && speed < StillSpeed) return "crouchNotMoving";
                if (Finite(planar) && planar < MinCrouchPassage) return "crouchTooShort";
                return walks ? "crouchNotNeeded" : null;
            }
            return walks ? "navMeshWalks" : null;
        }

        /// <summary>RC171e: one NavMesh path segment (corner to corner) steeper than 50 degrees over more than 0.5 m of height.</summary>
        internal static bool SteepSegment(float planar, float dy)
            => Finite(planar) && Finite(dy) && Math.Abs(dy) > SteepMinDrop && Math.Abs(dy) > Math.Max(0f, planar) * SteepRatio;

        /// <summary>
        /// RC171e: a flagged DropDown the legacy follower no longer takes this raid (runtime only): stairs and slopes the
        /// plain NavMesh walks (navMeshWalks). The legacy follower has no DropDown disproof set, so RC171d only reported them.
        /// </summary>
        internal static bool HoldDropDown(string kind, string verdict) => IsDrop(kind) && verdict == "navMeshWalks";

        /// <summary>
        /// A kept crouch passage a standing body does not fit: Core v2 has no crouch gait, so it is not published (the
        /// legacy follower crouches through it). One a standing body fits is walked standing like any other Walk link.
        /// </summary>
        internal static bool CoreV2CannotCrouch(string kind, float pose, bool bodyBlocked) => IsWalk(kind) && Crouched(pose) && bodyBlocked;

        /// <summary>RC171f: how many body checks along a walked lane of this length (one every 0.25 m, both ends included, 120 at most).</summary>
        internal static int LaneBodySamples(float laneLength)
        {
            if (!Finite(laneLength) || laneLength <= 0f) return 1;
            return Math.Min(MaxLaneBodySamples, (int)Math.Ceiling(laneLength / BodyStep) + 1);
        }

        /// <summary>
        /// RC171f: the body is checked along the lane when the demonstration has one (two or more points, as long as the
        /// straight line at least); otherwise along the straight line.
        /// </summary>
        internal static bool UseLane(int lanePoints, float laneLength, float straight)
            => lanePoints >= 2 && Finite(laneLength) && laneLength > 0f && (!Finite(straight) || laneLength + 1e-3f >= straight);

        /// <summary>How many body checks along a line of this length (one every 0.25 m, both ends included, 40 at most).</summary>
        internal static int BodySamples(float length)
        {
            if (!Finite(length) || length <= 0f) return 1;
            return Math.Min(MaxBodySamples, (int)Math.Ceiling(length / BodyStep) + 1);
        }
    }
}
