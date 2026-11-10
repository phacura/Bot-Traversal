#nullable disable
using System;

namespace BotTraversal.CoreV2.Traversal
{
    /// <summary>
    /// RC161 pure policies (no Unity types) for two failure classes seen in the RC160 raid:
    ///  1. "No-attempt" failures: the queue head never moved onto its entry, or a probe timed out in
    ///     Aligning / entry acquisition without the native actuator ever firing. These are not engine
    ///     failures, so they get one staging pass (back to the entry, retry the ORIGINAL native action)
    ///     instead of the alternate-template / self-rescue / recovery-teleport ladder.
    ///  2. WalkThrough wall contact: a capsule sweep that starts inside a thin collider reports
    ///     distance 0 with the normal opposite the sweep, which clipped every target to the body.
    /// </summary>
    internal static class TraversalRecoveryPolicy
    {
        internal const float NoAttemptStagingCooldownSeconds = 30f;

        internal static bool IsEntryStage(string stage)
        {
            switch (stage ?? string.Empty)
            {
                case "Aligning":
                case "Approaching":
                case "RollingApproach":
                case "NativeEntryAcquisition":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>A failure qualifies for no-attempt staging only when nothing physical was attempted.</summary>
        internal static bool QualifiesForNoAttemptStaging(bool hasFailureSequence, bool probeActive, string probeStage,
            bool actuatorAttempted, float secondsSinceLastStagingForEdge)
        {
            if (hasFailureSequence) return false;                 // an existing ladder keeps its own order
            if (secondsSinceLastStagingForEdge < NoAttemptStagingCooldownSeconds) return false; // once per edge window
            if (!probeActive) return true;                        // queue head that never started an attempt
            return !actuatorAttempted && IsEntryStage(probeStage);
        }

        /// <summary>Unity reports an initial overlap as distance 0 with the normal opposite the sweep.</summary>
        internal static bool IsInitialOverlap(float distance, float directionDotNormal)
            => !float.IsNaN(distance) && distance <= 0.001f && directionDotNormal <= -0.95f;

        internal const float MinSlideTangent = 0.25f;   // ~75 degrees off head-on
        internal const float MaxSlideMeters = 0.6f;
        internal const float MinUsefulSlideMeters = 0.05f;

        /// <summary>
        /// Tangent of the planar move direction along a wall with planar normal (nx, nz).
        /// Returns false for head-on contact, degenerate normals or a normal that does not oppose the move.
        /// </summary>
        internal static bool TrySlideDirection(float dx, float dz, float nx, float nz, out float sx, out float sz, out float tangentFraction)
        {
            sx = 0f; sz = 0f; tangentFraction = 0f;
            float dl = (float)Math.Sqrt(dx * dx + dz * dz);
            float nl = (float)Math.Sqrt(nx * nx + nz * nz);
            if (dl < 1e-4f || nl < 0.2f || float.IsNaN(dl) || float.IsNaN(nl)) return false;
            dx /= dl; dz /= dl; nx /= nl; nz /= nl;
            float dot = dx * nx + dz * nz;
            if (dot >= 0f) return false;
            float tx = dx - nx * dot, tz = dz - nz * dot;
            float tl = (float)Math.Sqrt(tx * tx + tz * tz);
            if (tl < MinSlideTangent) return false;
            sx = tx / tl; sz = tz / tl; tangentFraction = tl;
            return true;
        }

        internal static float SlideBudget(float requestedDistance, float tangentFraction)
        {
            if (float.IsNaN(requestedDistance) || requestedDistance <= 0f) return 0f;
            return Math.Min(MaxSlideMeters, requestedDistance * Math.Max(0f, Math.Min(1f, tangentFraction)));
        }
    }
}
