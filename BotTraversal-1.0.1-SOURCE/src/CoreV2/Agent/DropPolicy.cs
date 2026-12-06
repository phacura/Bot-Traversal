#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    internal enum DropPhase { WalkOff, Airborne, Landed }

    /// <summary>
    /// RC169 pure rules of the Drop executor (DropDown): walk off the edge along the link axis, fall, confirm the
    /// landing. Values come from the legacy native DropDown that the learning data was recorded with (minimum
    /// descent 0.14 m, airborne 0.06 s, landing stable 0.30 s at |vy| &lt;= 0.4 m/s, no progress 1.2 s, far side
    /// 58 % of the span, landing corridor max(1.25, 0.9 x span)). EFT may report "grounded" for one frame on an
    /// intermediate ledge while still falling fast, so a landing only counts when it is stable. No Unity types.
    /// </summary>
    internal static class DropPolicy
    {
        internal const float MinDescentMetres = 0.14f;
        internal const float MinAirborneSeconds = 0.06f;
        internal const float LandingStableSeconds = 0.30f;
        internal const float LandingMaxVerticalSpeed = 0.40f;
        internal const float NoProgressSeconds = 1.2f;
        internal const float BlockedNoProgressSeconds = 3.0f;     // RC163: blocked by a body is not a failure
        internal const float AirborneMaxSeconds = 3.0f;
        internal const float FarSideRatio = 0.58f;
        internal const float LandingMinLateral = 1.25f;
        internal const float LandingSpanScale = 0.90f;
        internal const float BelowSettleMetres = 1.5f;
        internal const float AboveSettleMetres = 1.0f;
        internal const float WalkOffMinSpeed = 1.0f;              // full walk input: clear the lip
        internal const float MinimumExecuteSeconds = 2.5f;       // architecture 3.1 class minimum
        /// <summary>RC173e: a landing on the plain NavMesh at most this far below the settle point is a crossing.</summary>
        internal const float LowerFloorMaxMetres = 5f;
        // RC173h: an airborne frame is progress only when the body is lower than it has been (or goes forward)
        internal const float FallProgressMetres = 0.01f;

        internal struct State
        {
            public float BestAlong, LastAdvanceAt;
            public float AirborneSince;          // -1 while grounded
            public bool SawAirborne;             // airborne at least MinAirborneSeconds
            public float LandingStableSince;     // -1 until grounded and slow after the drop
            public float LowestY;
        }

        internal struct Input
        {
            public float Now;
            public float Along, Lateral, Length;     // planar, staging -> settle
            public float BodyY, StagingY, SettleY;
            public bool Grounded;
            public float VerticalSpeed;
            /// <summary>RC173j: planar body speed (the slope allowance of the steady-landing rule).</summary>
            public float PlanarSpeed;
            public bool BlockedByBody;
            /// <summary>RC173e: the body stands on the floor further down (LowerLandingAccepted); asked only below the settle window.</summary>
            public bool LowerLanding;
        }

        internal struct Result
        {
            public ExecutorStatus Status;
            public DropPhase Phase;
            public string Failure;
            public bool Descended;
            /// <summary>RC173e: completed on the floor below the settle point.</summary>
            public bool LandedBelow;
            /// <summary>RC199: completed where the landed body stopped on the far side (StalledLanding).</summary>
            public bool StalledLanding;
            /// <summary>RC208: completed with nothing to fall - the staging point resolved on the settle floor (LevelArrival).</summary>
            public bool Level;
        }

        internal static State Begin(float along, float bodyY, float now)
            => new State { BestAlong = along, LastAdvanceAt = now, AirborneSince = -1f, LandingStableSince = -1f, LowestY = bodyY };

        /// <summary>RC232 rule C: a step back of this much or more before the drop is counted.</summary>
        internal const float BackStepMetres = 0.25f;

        /// <summary>RC232 rule C: the largest way back along the drop so far (begin minus now, never negative).</summary>
        internal static float BackStep(float sofar, float beginAlong, float along)
        {
            if (float.IsNaN(beginAlong) || float.IsNaN(along)) return sofar;
            return Math.Max(sofar, beginAlong - along);
        }

        /// <summary>Expected fall height of the link (>= the minimum descent).</summary>
        internal static float ExpectedDrop(float stagingY, float settleY) => Math.Max(MinDescentMetres, stagingY - settleY);

        /// <summary>The body descended enough to be below the edge (half the expected drop, at least the minimum).</summary>
        internal static bool HasDescended(float stagingY, float bodyY, float settleY)
            => stagingY - bodyY >= Math.Max(MinDescentMetres, 0.5f * ExpectedDrop(stagingY, settleY));

        internal static float LandingLateral(float length) => Math.Max(LandingMinLateral, LandingSpanScale * length);

        /// <summary>The body is under the settle window (more than 1.5 m below the settle point).</summary>
        internal static bool BelowSettle(float bodyY, float settleY) => bodyY < settleY - BelowSettleMetres;

        /// <summary>
        /// RC173e (raid 20261119-111236, Customs, the bridge): the player's DropDown #94 ends on a narrow ledge 0.4 - 0.5 m
        /// down (y 3.6 - 3.75), then a WalkThrough and a second DropDown take him to the ground (y 0.73 - 0.85). Both followers
        /// fell past the ledge to that ground - 0.2 - 0.8 m from where the player's chain ended - and the landing was "landingInvalid"
        /// (3 m under the settle point): Chris was teleported back to the top (3126.7 s) and chased the 56 - 62 m way round; at
        /// 3332 - 3341 s both were sent back up to the WalkThrough's entry. A landing below the settle window counts when the
        /// body stands where a later step of the same demonstrated chain ended, or on the plain NavMesh within the landing
        /// corridor and at most 5 m below the settle point (a lower floor the bot routes on from). Anything else stays invalid.
        /// </summary>
        internal static bool LowerLandingAccepted(bool landedOnChainEnd, bool onNavMesh, float belowSettle, float lateral, float length)
        {
            if (landedOnChainEnd) return true;
            if (!onNavMesh || float.IsNaN(belowSettle) || float.IsNaN(lateral) || float.IsNaN(length)) return false;
            return belowSettle <= LowerFloorMaxMetres && Math.Abs(lateral) <= LandingLateral(length);
        }

        internal static Result Step(ref State s, in Input i)
        {
            var r = new Result { Status = ExecutorStatus.Running };
            float lowestBefore = s.LowestY;
            if (i.BodyY < s.LowestY) s.LowestY = i.BodyY;
            bool descended = HasDescended(i.StagingY, s.LowestY, i.SettleY);
            r.Descended = descended;

            // airborne bookkeeping
            if (!i.Grounded)
            {
                if (s.AirborneSince < 0f) s.AirborneSince = i.Now;
                if (i.Now - s.AirborneSince >= MinAirborneSeconds) s.SawAirborne = true;
                s.LandingStableSince = -1f;
                // RC173h (raid 20261119-172209, 777.1 - 782.4 s): Ghost on the wagon floor bumped its door - airborne for a frame or
                // two, grounded again, never lower (fall 0.0 m, along 0.31 m) - and every airborne frame counted as progress, so
                // the step ran 5.3 s to executeTimeout. Falling is progress only while the body goes down (or forward).
                if (AirborneProgress(lowestBefore, i.BodyY)) s.LastAdvanceAt = i.Now;
                if (Advanced(s.BestAlong, i.Along)) { s.BestAlong = i.Along; s.LastAdvanceAt = i.Now; }
                r.Phase = DropPhase.Airborne;
                if (i.Now - s.AirborneSince > AirborneMaxSeconds) { r.Status = ExecutorStatus.Failed; r.Failure = "airborneTimeout"; }
                return r;
            }
            s.AirborneSince = -1f;

            bool dropped = s.SawAirborne || descended;
            if (Advanced(s.BestAlong, i.Along)) { s.BestAlong = i.Along; s.LastAdvanceAt = i.Now; }

            if (dropped)
            {
                r.Phase = DropPhase.Landed;
                // RC173e: on the floor further down (the chain's end, or the NavMesh below): grounded there is the landing
                if (i.LowerLanding && BelowSettle(i.BodyY, i.SettleY))
                {
                    if (s.LandingStableSince < 0f) s.LandingStableSince = i.Now;
                    if (i.Now - s.LandingStableSince >= LandingStableSeconds) { r.Status = ExecutorStatus.Completed; r.LandedBelow = true; }
                    return r;
                }
                // RC199: landed on the far side and stopped there (no progress for the no-progress time) inside the landing window:
                // the landing is done where the body stands, steady or not
                if (StalledLanding(i.Along, i.Length, i.Now - s.LastAdvanceAt, i.BlockedByBody, i.BodyY, i.SettleY, i.Lateral))
                {
                    r.Status = ExecutorStatus.Completed; r.StalledLanding = true; return r;
                }
                // RC173j: the measured vertical speed, with the slope allowance of a grounded body walking on (VerticalSpeedPolicy)
                bool slow = VerticalSpeedPolicy.Steady(i.VerticalSpeed, i.PlanarSpeed, LandingMaxVerticalSpeed);
                if (!slow) { s.LandingStableSince = -1f; return r; }
                if (s.LandingStableSince < 0f) s.LandingStableSince = i.Now;
                if (i.Now - s.LandingStableSince < LandingStableSeconds) return r;
                // stable landing: where?
                if (i.BodyY < i.SettleY - BelowSettleMetres || Math.Abs(i.Lateral) > LandingLateral(i.Length))
                {
                    r.Status = ExecutorStatus.Failed; r.Failure = "landingInvalid"; return r;
                }
                if (i.BodyY > i.SettleY + AboveSettleMetres)
                {
                    // On an intermediate ledge: keep walking toward the settle point while it makes progress.
                    if (i.Now - s.LastAdvanceAt > NoProgress(i.BlockedByBody)) { r.Status = ExecutorStatus.Failed; r.Failure = "fellShort"; }
                    return r;
                }
                if (i.Length < 1e-3f || i.Along / i.Length >= FarSideRatio) { r.Status = ExecutorStatus.Completed; return r; }
                if (i.Now - s.LastAdvanceAt > NoProgress(i.BlockedByBody)) { r.Status = ExecutorStatus.Failed; r.Failure = "fellShort"; }
                return r;
            }

            r.Phase = DropPhase.WalkOff;
            if (Math.Abs(i.Lateral) > WalkPolicy.MaxLateralMetres) { r.Status = ExecutorStatus.Failed; r.Failure = "lateralDrift"; return r; }
            // RC208: nothing to fall (the staging point resolved on the settle floor): on the far side on that floor is the arrival
            if (LevelArrival(i.StagingY, i.SettleY, i.BodyY, i.Along, i.Length, i.Lateral)) { r.Status = ExecutorStatus.Completed; r.Level = true; return r; }
            // Walked past the far end without ever dropping: the edge is not where the link says.
            if (i.Length > 1e-3f && i.Along > i.Length + 1.0f) { r.Status = ExecutorStatus.Failed; r.Failure = "fellShort"; return r; }
            if (i.Now - s.LastAdvanceAt > NoProgress(i.BlockedByBody)) { r.Status = ExecutorStatus.Failed; r.Failure = "noProgress"; }
            return r;
        }

        /// <summary>RC173o: how far above a fallen body a teleport target may be (a step, not the floor it fell from).</summary>
        internal const float NoClimbBackMetres = 1.0f;

        /// <summary>
        /// RC173o (DropDown #1000031): the last step teleported a body that had fallen 3.2 m back up next to the staging point
        /// (the settle point's NavMesh sample snapped to the upper floor). A body that went down the drop is never put back
        /// up: a target more than NoClimbBackMetres above it is replaced by the NavMesh where the body stands.
        /// </summary>
        internal static bool TeleportBackUp(bool descended, float targetY, float bodyY)
            => descended && !float.IsNaN(targetY) && !float.IsNaN(bodyY) && targetY > bodyY + NoClimbBackMetres;

        /// <summary>RC173o: the body went down this drop - the executor saw it, or it stands below the lip now.</summary>
        internal static bool WentDown(bool executorDescended, float stagingY, float bodyY, float settleY)
            => executorDescended || (!float.IsNaN(bodyY) && HasDescended(stagingY, bodyY, settleY));

        /// <summary>RC173h: an airborne frame lower than the body has been (by 1 cm) is progress; a bump up and back is not.</summary>
        internal static bool AirborneProgress(float lowestBefore, float bodyY)
            => !float.IsNaN(bodyY) && !float.IsNaN(lowestBefore) && bodyY < lowestBefore - FallProgressMetres;

        internal static float NoProgress(bool blockedByBody) => blockedByBody ? BlockedNoProgressSeconds : NoProgressSeconds;

        // ---------------- RC173j: no circling at the landing, a body already inside the drop ----------------
        // Raid 20261119-214635, DropDown #72: both followers landed 0.4 m past the settle point (along 3.08 / 3.21 of 2.69).
        // The pursuit target (along + 1 m, at most length + 0.3 m) was then behind the body; with the Drop's full walk input
        // the body ran round it in 0.3 m circles for 2.5 s (Chris turned 1116 degrees, Ghost 1044) until executeTimeout.

        /// <summary>
        /// RC173j: landed on the far side of the drop (along >= 58 % of it): the body walks on along the link's axis while
        /// the landing settles - it never turns back to a point it has passed.
        /// </summary>
        internal static bool LandedSteersAlongAxis(DropPhase phase, float along, float length)
            => phase == DropPhase.Landed && length > 1e-3f && !float.IsNaN(along) && along >= FarSideRatio * length;

        // Raid 20261119-214635, DropDown #239: Ghost waited in line at the staging point (the drop's lip) after a 3.45 m/s walk
        // and slid 0.84 m over the lip onto a step 0.58 m down. Admitted, it was sent back up to the staging point, could not
        // get there (approachStalled twice) and was teleported. A body already over the lip is inside the drop: it goes on.
        internal const float InsideMinAlong = 0.2f, InsideMinDescent = 0.3f;

        /// <summary>RC173j: past the lip along the drop (at least 0.2 m, not past its end) and at least 0.3 m below the staging point.</summary>
        internal static bool InsideDrop(float along, float length, float dyFromStaging)
            => !float.IsNaN(along) && !float.IsNaN(length) && !float.IsNaN(dyFromStaging) && length > 1e-3f &&
               along >= InsideMinAlong && along <= length && dyFromStaging <= -InsideMinDescent;

        // ---------------- RC199: inside the drop means on its own line; a landing that stopped on the far side ----------------
        // Raid 20261126-220839 (Interchange), temporary DropDown #1000001 (staging on a crate edge, run-in over a crate top, settle
        // 5.19 m on): Chris waited on the floor beside the crate, 2.41 m from the staging point and 2.4 m to the side of the
        // staging -> settle line, 0.46 m below the staging point. The along / height test alone called that "inside the drop":
        // admitted, it started there (startedInside), was "landed" at once (already below the lip), made no progress toward a
        // settle point on the far side of the crate (fellShort), and was teleported. A body inside the drop is on its line.
        internal const float InsideMaxLaneMetres = 0.6f;

        /// <summary>
        /// RC199: InsideDrop, and the body within 0.6 m (planar) of the drop's own path (staging, its run-in, settle) - not
        /// beside it on the floor below.
        /// </summary>
        internal static bool InsideDrop(float along, float length, float dyFromStaging, float laneDistance)
            => InsideDrop(along, length, dyFromStaging) && !float.IsNaN(laneDistance) && laneDistance <= InsideMaxLaneMetres;

        // The same drop: Knight, Leon and Ghost walked off the crate top, fell 0.45 m and stopped 0.55 m short of the settle point
        // (along 4.56 - 4.64 of 5.19, at the settle height): something stood in the last half metre. The landing never read as
        // steady for 0.3 s while the body pressed on, so each ran the full 5 s to executeTimeout and the arbiter finished it
        // there (partialSettled) - three "failures" where the body had landed where the player went.

        /// <summary>
        /// RC199: a landed body on the far side of the drop (along >= 58 %) that has made no progress for the no-progress time
        /// (1.2 s, 3 s behind a body), at most 1.5 m below / 1 m above the settle point and inside the landing corridor, has
        /// landed: the crossing completes where it stands.
        /// </summary>
        internal static bool StalledLanding(float along, float length, float sinceAdvance, bool blockedByBody, float bodyY, float settleY, float lateral)
        {
            if (float.IsNaN(along) || float.IsNaN(length) || float.IsNaN(sinceAdvance) || float.IsNaN(bodyY) || float.IsNaN(settleY) || float.IsNaN(lateral)) return false;
            if (length <= 1e-3f || along < FarSideRatio * length) return false;
            if (!(sinceAdvance > NoProgress(blockedByBody))) return false;
            return bodyY >= settleY - BelowSettleMetres && bodyY <= settleY + AboveSettleMetres && Math.Abs(lateral) <= LandingLateral(length);
        }

        // ---------------- RC173l: no run past the landing, a lower landing on the way on ----------------
        // Raid 20261120-104816, DropDown #1000017 (a 0.62 m step, 1.51 m long): Chris came in sprinting at 5.45 m/s (the Approach
        // had released sprint 36 times; EFT kept it), landed, and the RC173j rule walked it on along the axis at sprint speed,
        // 4.5 m past the settle point and off the next ledge 3 m down (landingInvalid, fall 3.68 m). It was then walked toward the
        // staging point 3.6 m above for 2 s (UnstickToNearestEnd) and teleported back up - while the player had run down to that
        // same floor a second earlier. Ghost started the same drop standing and landed by the settle point.

        /// <summary>RC173l: a landed body this far past the settle point stands while the landing settles.</summary>
        internal const float LandedStopPastSettleMetres = 0.5f;

        /// <summary>
        /// RC173l: landed more than 0.5 m past the settle point (along the link): no input - the body stands and the landing
        /// completes there (it is past 58 %); it never runs on off the next ledge.
        /// </summary>
        internal static bool LandedStops(DropPhase phase, float along, float length)
            => phase == DropPhase.Landed && length > 1e-3f && !float.IsNaN(along) && along >= length + LandedStopPastSettleMetres;

        /// <summary>
        /// RC173l: a Drop that fell further than its settle point onto the plain NavMesh (at most 5 m below the settle point),
        /// from where the way on is open (a follower: a plain path to the player; any other bot: to its destination), is
        /// finished there (TreatAsPartial) - not walked back to the staging point above and teleported up.
        /// </summary>
        internal static bool LowerOnTheWay(bool onPlainNavMesh, float belowSettle, bool wayOnFromThere)
            => onPlainNavMesh && wayOnFromThere && !float.IsNaN(belowSettle) && belowSettle > 0f && belowSettle <= LowerFloorMaxMetres;

        // ---------------- RC208: a Drop with nothing left to fall ----------------
        // Raid 20261129-202507 (Interchange), trial DropDown #800005 (a 0.66 m drop, its entry 0.66 m above the nearest NavMesh):
        // the staging point resolved on the NavMesh below, on the settle floor (staging and settle both at y 27.11). Chris and
        // Ghost started there, walked to and past the settle point on that floor and never fell (fall 0.0 m), so the Drop read
        // as noProgress (along 0.77 of 0.65) and fellShort (along 1.85, walked past the end): one teleport, one detour, the
        // link failed twice. With the staging point on the settle floor there is no fall to wait for: the far side reached on
        // that floor is the arrival, as a Walk would finish it.

        /// <summary>RC208: the body stands this close (above) to the settle point to be on its floor (the minimum descent).</summary>
        internal const float LevelFloorMetres = MinDescentMetres;

        /// <summary>
        /// RC208: the staging point is less than the minimum descent (0.14 m) above the settle point - nothing to fall - and the
        /// body is on the far side (along >= 58 %), on the settle floor (at most 0.14 m above it, at most 1.5 m below it) and
        /// inside the landing corridor: the crossing is done. A real drop (staging above the settle point) never reads level.
        /// </summary>
        internal static bool LevelArrival(float stagingY, float settleY, float bodyY, float along, float length, float lateral)
        {
            if (float.IsNaN(stagingY) || float.IsNaN(settleY) || float.IsNaN(bodyY) || float.IsNaN(along) || float.IsNaN(length) || float.IsNaN(lateral)) return false;
            if (length <= 1e-3f || stagingY - settleY >= MinDescentMetres) return false;
            if (along < FarSideRatio * length) return false;
            return bodyY <= settleY + LevelFloorMetres && bodyY >= settleY - BelowSettleMetres && Math.Abs(lateral) <= LandingLateral(length);
        }

        private static bool Advanced(float best, float along) => along >= best + WalkPolicy.ProgressStepMetres;
    }
}
