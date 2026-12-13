#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC264: how a follower walks its yield way, and where it yields on a stair flight. Pure (offline-testable).
    ///
    /// A yield walks by per-frame input, not by the NavMesh agent, so nothing keeps the body on the NavMesh. Before RC264 the input
    /// pointed straight at the next corner and a corner counted as reached 0.3 m away on the ground plan only. On a narrow flight
    /// (a NavMesh lane 0.2 m wide) the body drifted off the side and fell to the corridor below, and the game's own mover then put
    /// it back on its last NavMesh point (a 2 m snap the guard counted as a teleport and answered with a second move of its own).
    /// Raid 20261213-153922: one follower fell 4 m from the dormitory's middle flight while it yielded; three snaps and two
    /// respots followed.
    ///
    /// Now the input points at a point 0.6 m further along the way from where the body stands on it (it is pulled back onto the
    /// line, never cut across a turn). The way is followed only on pieces at the body's own height (a flight above or below is not
    /// the one it walks). A body more than 0.55 m beside its way stops. A spot is reached only at its height (a body under it
    /// stopped on another floor). A body without ground for 0.2 s stops its input.
    ///
    /// On a stair flight (the NavMesh climbs 0.3 m or more per metre around the body), a yield to the player goes along the
    /// flight past the player's reach in one walk (the walk-ahead spots), not in 1 m steps up or down the flight: in the same
    /// raid 163 of 191 yields were in that one stairwell, a follower walking ahead of the player in 1 m hops.
    /// </summary>
    internal static class YieldStepPolicy
    {
        internal const float LookAheadMetres = 0.6f;
        internal const float OffPathMetres = 0.55f;
        internal const float SegmentHeightMetres = 1.0f;
        internal const int SegmentsAhead = 2;
        internal const float ArriveHeightMetres = 0.8f;
        internal const float AirborneStopSeconds = 0.2f;
        /// <summary>The body may be this far beside its way before a NavMesh edge ahead turns it back onto the line.</summary>
        internal const float RecenterMetres = 0.15f;
        internal const float EdgeProbeMetres = 0.35f;
        internal const float BodyNavMeshMetres = 0.6f;
        internal const float OffNavMeshStopSeconds = 0.3f;
        internal const float FlightProbeMetres = 0.6f;
        internal const float FlightSlope = 0.3f;
        /// <summary>A height change steeper than this over the probe span is a ledge or another floor, not a flight.</summary>
        internal const float FlightMaxSlope = 1.2f;

        internal const string Arrived = "arrived", OtherFloor = "otherFloor", OffPath = "offPath", OffNavMesh = "offNavMesh", Airborne = "airborne";

        /// <summary>How a yield ends when the body stands over its spot (null: not there yet).</summary>
        internal static string ArriveEnd(float planar, float dy, float arriveMetres)
        {
            if (!Finite(planar) || planar > arriveMetres) return null;
            return Finite(dy) && Math.Abs(dy) <= ArriveHeightMetres ? Arrived : OtherFloor;
        }

        internal static bool IsOffPath(float lateral) => Finite(lateral) && lateral > OffPathMetres;

        internal static bool StopAirborne(float sinceGrounded) => float.IsNaN(sinceGrounded) || sinceGrounded > AirborneStopSeconds;

        internal static bool StopOffNavMesh(float sinceOnNavMesh) => float.IsNaN(sinceOnNavMesh) || sinceOnNavMesh > OffNavMeshStopSeconds;

        /// <summary>A NavMesh edge right ahead turns the body back onto its line only when it walks beside the line (on the line
        /// the way itself is walkable; a seam between a built piece and the NavMesh around it also stops a NavMesh ray).</summary>
        internal static bool Recenter(bool edgeAhead, float lateral) => edgeAhead && Finite(lateral) && lateral > RecenterMetres;

        /// <summary>The NavMesh around the body climbs like a stair flight (dy over span metres).</summary>
        internal static bool Flight(float dy, float span)
        {
            if (!Finite(dy) || !Finite(span) || span <= 0f) return false;
            float slope = Math.Abs(dy) / span;
            return slope >= FlightSlope && slope <= FlightMaxSlope;
        }

        /// <summary>On a flight the walk-ahead spots replace the ring spots when there is one.</summary>
        internal static bool LeadOnly(bool flight, int leadOptions) => flight && leadOptions > 0;

        /// <summary>
        /// The point to walk at: the body's place on its way (searched from <paramref name="segment"/> on, at most
        /// <see cref="SegmentsAhead"/> pieces further, pieces at the body's height first), then <paramref name="lookAhead"/> metres
        /// further along the way (the last corner at most). <paramref name="segment"/> moves on to the piece the body is on.
        /// Returns false when the way has no piece.
        /// </summary>
        internal static bool Steer(float[] xs, float[] ys, float[] zs, int count, ref int segment, float px, float py, float pz, float lookAhead,
            out float sx, out float sz, out float lateral, out float qx, out float qz)
        {
            sx = sz = qx = qz = 0f; lateral = float.NaN;
            if (xs == null || ys == null || zs == null || count < 2) return false;
            if (segment < 0) segment = 0;
            if (segment > count - 2) segment = count - 2;
            int best = -1; float bestD = float.MaxValue, bestT = 0f;
            for (int pass = 0; pass < 2 && best < 0; pass++)
            {
                for (int i = segment; i < count - 1 && i <= segment + SegmentsAhead; i++)
                {
                    float t = Project(xs[i], zs[i], xs[i + 1], zs[i + 1], px, pz);
                    float y = ys[i] + (ys[i + 1] - ys[i]) * t;
                    if (pass == 0 && Finite(py) && Math.Abs(py - y) > SegmentHeightMetres) continue;
                    float x = xs[i] + (xs[i + 1] - xs[i]) * t, z = zs[i] + (zs[i + 1] - zs[i]) * t;
                    float d = Planar(px, pz, x, z);
                    if (d < bestD - 1e-3f) { best = i; bestD = d; bestT = t; }
                }
            }
            if (best < 0) return false;
            segment = best;
            lateral = bestD;
            float fx = xs[best] + (xs[best + 1] - xs[best]) * bestT, fz = zs[best] + (zs[best + 1] - zs[best]) * bestT;
            qx = fx; qz = fz;
            float left = Finite(lookAhead) ? Math.Max(0f, lookAhead) : 0f;
            for (int i = best; i < count - 1; i++)
            {
                float l = Planar(fx, fz, xs[i + 1], zs[i + 1]);
                if (l >= left && l > 1e-4f)
                {
                    float f = left / l;
                    sx = fx + (xs[i + 1] - fx) * f; sz = fz + (zs[i + 1] - fz) * f;
                    return true;
                }
                left -= l;
                fx = xs[i + 1]; fz = zs[i + 1];
            }
            sx = xs[count - 1]; sz = zs[count - 1];
            return true;
        }

        private static float Project(float ax, float az, float bx, float bz, float px, float pz)
        {
            float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            if (l2 < 1e-8f) return 0f;
            float t = ((px - ax) * dx + (pz - az) * dz) / l2;
            return t < 0f ? 0f : t > 1f ? 1f : t;
        }

        private static float Planar(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
