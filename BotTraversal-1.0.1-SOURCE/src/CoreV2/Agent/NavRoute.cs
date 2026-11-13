#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC169g: the route Core v2 walks a body along outside a link's lane (to its wait spot, back to the staging point,
    /// to a restage point). Raid 20261113-163008: every one of the 8 takeovers at #153 crossed, but all 4 bots that
    /// had to queue failed before the takeover: Queue and Approach steered one straight line, the wait spot was 3 m
    /// behind the staging point along the link axis - on the far side of the wall west of the narrow gap the bots
    /// arrive through - and the straight line back slid along that wall and stopped 1.5 m short of the staging point
    /// ("approachStalled", then routed around). The legacy follower holds a bot on the route it arrived by. The body is
    /// now walked along NavMesh corners (pure pursuit corner to corner) and wait spots come from the bot's own arrival
    /// route first; any spot must be reachable from the staging point without a detour. Pure (no Unity types).
    /// </summary>
    internal sealed class NavRoute
    {
        internal const float CornerReachedMetres = 0.35f;
        internal const float MinSpacingMetres = 0.05f;
        internal const float DetourFactor = 1.5f;       // a wait / restage spot: NavMesh path <= 1.5 x straight + 1 m
        internal const float DetourSlackMetres = 1.0f;

        private readonly List<V3> corners = new List<V3>();
        private int index;

        internal int Count => corners.Count;
        internal int Index => index;
        internal bool Valid => corners.Count >= 2;
        internal float Length { get; private set; }
        internal bool FromNavMesh { get; private set; }

        internal void Clear() { corners.Clear(); index = 0; Length = 0f; FromNavMesh = false; }

        /// <summary>The route through <paramref name="points"/> (the first is where the body is).</summary>
        internal void Set(IList<V3> points, bool fromNavMesh)
        {
            Clear();
            if (points == null) return;
            foreach (V3 p in points)
            {
                if (float.IsNaN(p.X) || float.IsNaN(p.Z)) continue;
                if (corners.Count > 0 && (p - corners[corners.Count - 1]).PlanarLength < MinSpacingMetres) { corners[corners.Count - 1] = p; continue; }
                corners.Add(p);
            }
            index = corners.Count > 1 ? 1 : 0;
            Length = WalkLane.PlanarLength(corners);
            FromNavMesh = fromNavMesh && corners.Count >= 2;
        }

        internal V3 Corner(int i) => corners[i < 0 ? 0 : i >= corners.Count ? corners.Count - 1 : i];

        /// <summary>The corner to steer to: the next one not yet reached (the last corner is never skipped).</summary>
        internal V3 Target(float x, float z)
        {
            if (corners.Count == 0) return new V3(x, 0f, z);
            while (index < corners.Count - 1 && Planar(corners[index], x, z) <= CornerReachedMetres) index++;
            return corners[index];
        }

        /// <summary>Planar metres left: to the next corner, then along the rest of the route.</summary>
        internal float Remaining(float x, float z)
        {
            if (corners.Count == 0) return float.NaN;
            int i = index < corners.Count ? index : corners.Count - 1;
            float left = Planar(corners[i], x, z);
            for (int k = i + 1; k < corners.Count; k++) left += (corners[k] - corners[k - 1]).PlanarLength;
            return left;
        }

        /// <summary>A spot reached from the staging point by a path this long is "behind" it, not around a wall.</summary>
        internal static bool Reachable(float pathLength, float straight)
        {
            if (float.IsNaN(pathLength) || float.IsNaN(straight) || pathLength < 0f) return false;
            return pathLength <= Math.Max(0f, straight) * DetourFactor + DetourSlackMetres;
        }

        /// <summary>
        /// The point <paramref name="back"/> metres before the end of a polyline, walking back from its last point
        /// along it. False when the polyline is shorter.
        /// </summary>
        internal static bool PointBack(IList<V3> line, float back, out V3 point)
        {
            point = default(V3);
            if (line == null || line.Count < 2 || float.IsNaN(back) || back < 0f) return false;
            float left = back;
            for (int i = line.Count - 1; i > 0; i--)
            {
                V3 a = line[i], b = line[i - 1];
                float seg = (b - a).PlanarLength;
                if (seg < 1e-4f) continue;
                if (left <= seg)
                {
                    float f = left / seg;
                    point = new V3(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, a.Z + (b.Z - a.Z) * f);
                    return true;
                }
                left -= seg;
            }
            return false;
        }

        private static float Planar(V3 c, float x, float z)
        {
            float dx = c.X - x, dz = c.Z - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
