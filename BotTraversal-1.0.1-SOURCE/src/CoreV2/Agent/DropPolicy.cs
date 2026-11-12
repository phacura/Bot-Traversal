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
        }

        internal struct Result
        {
            public ExecutorStatus Status;
            public DropPhase Phase;
            public string Failure;
            public bool Descended;
        }

        internal static State Begin(float along, float bodyY, float now)
            => new State { BestAlong = along, LastAdvanceAt = now, AirborneSince = -1f, LandingStableSince = -1f, LowestY = bodyY };

        /// <summary>Expected fall height of the link (>= the minimum descent).</summary>
        internal static float ExpectedDrop(float stagingY, float settleY) => Math.Max(MinDescentMetres, stagingY - settleY);

        /// <summary>The body descended enough to be below the edge (half the expected drop, at least the minimum).</summary>
        internal static bool HasDescended(float stagingY, float bodyY, float settleY)
            => stagingY - bodyY >= Math.Max(MinDescentMetres, 0.5f * ExpectedDrop(stagingY, settleY));

        internal static float LandingLateral(float length) => Math.Max(LandingMinLateral, LandingSpanScale * length);

        internal static Result Step(ref State s, in Input i)
        {
            var r = new Result { Status = ExecutorStatus.Running };
            if (i.BodyY < s.LowestY) s.LowestY = i.BodyY;
            bool descended = HasDescended(i.StagingY, s.LowestY, i.SettleY);
            r.Descended = descended;

            // airborne bookkeeping
            if (!i.Grounded)
            {
                if (s.AirborneSince < 0f) s.AirborneSince = i.Now;
                if (i.Now - s.AirborneSince >= MinAirborneSeconds) s.SawAirborne = true;
                s.LandingStableSince = -1f;
                s.LastAdvanceAt = i.Now;                       // falling is progress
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

        internal static float NoProgress(bool blockedByBody) => blockedByBody ? BlockedNoProgressSeconds : NoProgressSeconds;

        private static bool Advanced(float best, float along) => along >= best + WalkPolicy.ProgressStepMetres;
    }
}
