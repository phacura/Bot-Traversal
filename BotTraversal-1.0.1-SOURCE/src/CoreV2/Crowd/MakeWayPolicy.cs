#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC250 (raid 20261210-120430, a walk-through on a large map): a teammate whose own logic ran to cover and then healed
    /// parked 0.86 m from the walk-through's staging point for 18 s and blocked the teammate behind it, which gave the step
    /// up; the parked one was in the end teleported by the watchdog.
    ///
    /// The rule: a teammate that stands on the staging point another bot waits for (StagingOccupiedPolicy) for
    /// <see cref="StillSeconds"/> or more, out of a fight and not held by anything of Bot Traversal's, is walked
    /// <see cref="StepMetres"/> aside - to the reachable NavMesh spot beside the link that keeps the most room from the
    /// staging point, the link's line and the waiting bot's way in. One short step (at most <see cref="MaxSeconds"/>) at most
    /// once in <see cref="CooldownSeconds"/> per teammate; whether its own logic walks it back is watched for
    /// <see cref="WatchSeconds"/> and logged. Pure, offline-testable.
    /// </summary>
    internal static class MakeWayPolicy
    {
        internal const float StillSeconds = 3f;
        internal const float CooldownSeconds = 20f;
        internal const float StepMetres = 1.8f;
        internal const float ClearMetres = 1.3f;       // the spot at least this far from the staging point
        internal const float LaneClearMetres = 1.0f;   // and from the link's line and the waiting bot's way in
        internal const float ArriveMetres = 0.35f;
        internal const float MaxSeconds = 2.5f;
        internal const float StallSeconds = 0.8f, StallMetres = 0.2f;
        internal const float WatchSeconds = 10f;
        internal const float ReturnMetres = 1.0f;
        internal const float NeedFreshSeconds = 0.5f;
        internal const float MaxRiseMetres = 1.0f;     // a spot on another floor is never taken

        /// <summary>The spots tried, as (side, along) in step lengths: square to the link on both sides, then a little ahead or back.</summary>
        internal static readonly float[] SideOffsets = { 1f, -1f, 1f, -1f, 1f, -1f };
        internal static readonly float[] AlongOffsets = { 0f, 0f, -0.5f, -0.5f, 0.5f, 0.5f };

        /// <summary>The teammate is walked aside now.</summary>
        internal static bool Moves(bool teammate, bool fighting, bool heldByBt, float occupiedSeconds, float sinceLastMove)
            => teammate && !fighting && !heldByBt && !float.IsNaN(occupiedSeconds) && occupiedSeconds >= StillSeconds &&
               !(sinceLastMove < CooldownSeconds);

        /// <summary>
        /// The room a spot keeps (metres past the limits; below 0: refused): from the staging point, from the link's line
        /// (staging -> settle) and from the waiting bot's way in (waiter -> staging).
        /// </summary>
        internal static float Clearance(float x, float z, float sx, float sz, float ex, float ez, float wx, float wz)
        {
            float toStaging = Dist(x, z, sx, sz) - ClearMetres;
            float toLine = Segment(x, z, sx, sz, ex, ez) - LaneClearMetres;
            float toWay = Segment(x, z, wx, wz, sx, sz) - LaneClearMetres;
            return Math.Min(toStaging, Math.Min(toLine, toWay));
        }

        /// <summary>How the step ends now (null: it goes on).</summary>
        internal static string StepEnd(bool alive, bool fighting, float left, float elapsed, float sinceProgress)
        {
            if (!alive) return "dead";
            if (fighting) return "fight";
            if (left <= ArriveMetres) return "reached";
            if (elapsed > MaxSeconds) return "timeout";
            if (sinceProgress > StallSeconds) return "blocked";
            return null;
        }

        /// <summary>The own logic walked the teammate back onto the staging point within the watch.</summary>
        internal static bool Returned(float toStaging, float sinceEnd)
            => !float.IsNaN(toStaging) && toStaging <= ReturnMetres && sinceEnd >= 0f && sinceEnd <= WatchSeconds;

        private static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        internal static float Segment(float px, float pz, float ax, float az, float bx, float bz)
        {
            float vx = bx - ax, vz = bz - az;
            float len2 = vx * vx + vz * vz;
            if (len2 < 1e-6f) return Dist(px, pz, ax, az);
            float t = ((px - ax) * vx + (pz - az) * vz) / len2;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Dist(px, pz, ax + t * vx, az + t * vz);
        }
    }
}
