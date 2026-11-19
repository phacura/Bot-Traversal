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
        }

        internal static State Begin(float along, float bodyY, float now)
            => new State { BestAlong = along, LastAdvanceAt = now, AirborneSince = -1f, LandingStableSince = -1f, LowestY = bodyY };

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
                bool slow = Math.Abs(i.VerticalSpeed) <= LandingMaxVerticalSpeed;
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
            // Walked past the far end without ever dropping: the edge is not where the link says.
            if (i.Length > 1e-3f && i.Along > i.Length + 1.0f) { r.Status = ExecutorStatus.Failed; r.Failure = "fellShort"; return r; }
            if (i.Now - s.LastAdvanceAt > NoProgress(i.BlockedByBody)) { r.Status = ExecutorStatus.Failed; r.Failure = "noProgress"; }
            return r;
        }

        /// <summary>RC173h: an airborne frame lower than the body has been (by 1 cm) is progress; a bump up and back is not.</summary>
        internal static bool AirborneProgress(float lowestBefore, float bodyY)
            => !float.IsNaN(bodyY) && !float.IsNaN(lowestBefore) && bodyY < lowestBefore - FallProgressMetres;

        internal static float NoProgress(bool blockedByBody) => blockedByBody ? BlockedNoProgressSeconds : NoProgressSeconds;

        private static bool Advanced(float best, float along) => along >= best + WalkPolicy.ProgressStepMetres;
    }
}
