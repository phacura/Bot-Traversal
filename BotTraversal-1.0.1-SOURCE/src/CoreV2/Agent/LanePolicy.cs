#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>RC169f: the polyline the Walk executor follows (staging, the learned lane, settle), planar arcs.</summary>
    internal sealed class Lane
    {
        public float[] X, Y, Z, Arc;    // Arc[i]: planar length from vertex 0 to vertex i
        public bool[] Gate;             // vertex i must be reached before the body turns onto the next segment
        public int Count => X.Length;
        public float Total => Arc[Arc.Length - 1];
    }

    /// <summary>
    /// RC169f: one walk along a lane (pure; the Walk executor and the offline tests run the same code). Tracks the
    /// entry (the lane's start must be reached first unless the body stands in the lane mouth) and the gates.
    /// </summary>
    internal sealed class LaneFollower
    {
        internal Lane Lane;
        internal int GateVertex = -1, SegmentFloor, GatesPassed;   // GateVertex: next sharp vertex not reached yet (-1: none)
        internal bool EntryPending, EntryGateAtBegin;
        internal float EntryDistanceAtBegin;

        /// <summary>No entry or gate ahead: the completion rule may end the walk on the lane's last stretch.</summary>
        internal bool Open => !EntryPending && GateVertex < 0;

        internal LanePolicy.Projection Begin(Lane lane, float px, float pz)
        {
            Lane = lane;
            GateVertex = LanePolicy.NextGate(lane, 1);
            SegmentFloor = 0; GatesPassed = 0;
            LanePolicy.Projection p0 = LanePolicy.Project(lane, 0, 0, px, pz);
            EntryDistanceAtBegin = DistanceToStart(px, pz);
            EntryPending = LanePolicy.EntryGateNeeded(p0.Arc, Math.Abs(p0.Lateral), EntryDistanceAtBegin);
            EntryGateAtBegin = EntryPending;
            return p0;
        }

        internal float DistanceToStart(float px, float pz)
            => (float)Math.Sqrt((px - Lane.X[0]) * (px - Lane.X[0]) + (pz - Lane.Z[0]) * (pz - Lane.Z[0]));

        /// <summary>The last segment the body may be on: the one ending at the next gate (the first one while the entry is pending).</summary>
        internal int AllowedSegment => EntryPending ? 0 : GateVertex > 0 ? GateVertex - 1 : Lane.Count - 2;

        /// <summary>Where the body is on the lane; opens the entry and every gate it has reached.</summary>
        internal LanePolicy.Projection Locate(float px, float pz)
        {
            LanePolicy.Projection proj = LanePolicy.Project(Lane, SegmentFloor, AllowedSegment, px, pz);
            if (EntryPending && !LanePolicy.EntryGateNeeded(proj.Arc, Math.Abs(proj.Lateral), DistanceToStart(px, pz)))
            {
                EntryPending = false;
                proj = LanePolicy.Project(Lane, SegmentFloor, AllowedSegment, px, pz);
            }
            for (int guard = 0; !EntryPending && GateVertex > 0 && guard < Lane.Count; guard++)
            {
                float dx = px - Lane.X[GateVertex], dz = pz - Lane.Z[GateVertex];
                if (!LanePolicy.GatePassed((float)Math.Sqrt(dx * dx + dz * dz), proj.Arc, Lane.Arc[GateVertex], Math.Abs(proj.Lateral))) break;
                SegmentFloor = GateVertex;
                GateVertex = LanePolicy.NextGate(Lane, GateVertex + 1);
                GatesPassed++;
                proj = LanePolicy.Project(Lane, SegmentFloor, AllowedSegment, px, pz);
            }
            return proj;
        }

        /// <summary>The lane point to steer at: the lane's start while the entry is pending, else pure pursuit up to the next gate.</summary>
        internal void Target(float along, float lookahead, out float x, out float z)
        {
            if (EntryPending) { x = Lane.X[0]; z = Lane.Z[0]; return; }
            float gateArc = GateVertex > 0 ? Lane.Arc[GateVertex] : float.NaN;
            LanePolicy.PointAt(Lane, LanePolicy.TargetArc(along, lookahead, gateArc, Lane.Total), out x, out _, out z);
        }

        /// <summary>Progress measure for the no-progress rule: nearing the start while the entry is pending, then the arc.</summary>
        internal float Progress(float px, float pz, float along) => EntryPending ? -DistanceToStart(px, pz) : along;
    }

    /// <summary>
    /// RC169f pure rules for following a lane (offline-tested, no Unity types). The legacy WalkThrough contract in
    /// Core v2 terms: the body first reaches the entry (vertex 0) unless it already stands in the lane mouth, a sharp
    /// vertex is a gate that must be reached before the turn (so the body cannot cut a corner around a fence end), and
    /// between gates the body steers by pure pursuit along the lane.
    /// </summary>
    internal static class LanePolicy
    {
        internal const float MinSpacingMetres = 0.15f;
        internal const float GateTurnDegrees = 35f;
        internal const float GateReachMetres = 0.3f;      // legacy: allowedLateral 0.22 at the physical entry
        internal const float GatePastMetres = 0.15f;
        internal const float GatePastLateral = 0.45f;
        internal const float EntryReachMetres = 0.45f;    // AgentStateMachine.ApproachArriveMetres
        internal const float TerminalFreeMetres = 1.0f;   // no gate this close to the end: the completion rule decides
        internal const float PastEndMetres = 0.6f;

        internal const float SkipLateralMetres = 0.8f;    // RC172b3: a body this near the learned lane stands in it
        internal const float SkipMinArc = 0.2f;
        internal const float SkipVerticalMetres = 0.45f;

        /// <summary>
        /// RC172b3 (raid 20261117-202849, the van): points = {start, learned lane ..., end}. A body already standing in the
        /// learned lane past its first point (a trail chain starts at the body; an in-lane resume) walks on from where it is:
        /// the learned points behind it are dropped and the lane starts at the body. Before, the chain's lane ran body ->
        /// the learned lane's first point 1.3 m behind -> on, and both followers walked back about a metre into the van's
        /// entry before going forward (z -118.9 -> -117.9 -> -119.1). A body at or before the lane's start keeps the points.
        /// </summary>
        internal static List<float[]> SkipBehind(List<float[]> points, float px, float py, float pz, out int skipped)
        {
            skipped = 0;
            if (points == null || points.Count < 3) return points;
            var tail = Create(points.GetRange(1, points.Count - 1));
            if (tail.Count < 2) return points;
            Projection p = Project(tail, 0, tail.Count - 2, px, pz);
            if (float.IsInfinity(p.Distance) || p.Distance > SkipLateralMetres || p.Arc < SkipMinArc) return points;
            PointAt(tail, p.Arc, out _, out float ly, out _);
            if (Math.Abs(py - ly) > SkipVerticalMetres) return points;   // another level (outside the van's floor): not in the lane
            var kept = new List<float[]> { new[] { px, py, pz } };
            for (int i = p.Segment + 1; i < tail.Count; i++)
                kept.Add(new[] { tail.X[i], tail.Y[i], tail.Z[i] });
            if (kept.Count < 2) return points;
            skipped = points.Count - kept.Count;
            return kept;
        }

        /// <summary>Lane from points {x, y, z}; points nearer than MinSpacingMetres to the previous one are dropped (the last point is kept).</summary>
        internal static Lane Create(IList<float[]> points)
        {
            var kept = new List<float[]>();
            if (points != null)
                for (int i = 0; i < points.Count; i++)
                {
                    float[] p = points[i];
                    if (p == null || p.Length < 3 || float.IsNaN(p[0]) || float.IsNaN(p[1]) || float.IsNaN(p[2])) continue;
                    if (kept.Count > 0 && Planar(kept[kept.Count - 1], p) < MinSpacingMetres)
                    {
                        if (i == points.Count - 1 && kept.Count > 1) kept[kept.Count - 1] = p;   // the end point wins
                        continue;
                    }
                    kept.Add(p);
                }
            if (kept.Count == 0) kept.Add(new[] { 0f, 0f, 0f });
            if (kept.Count == 1) kept.Add(kept[0]);
            int n = kept.Count;
            var lane = new Lane { X = new float[n], Y = new float[n], Z = new float[n], Arc = new float[n], Gate = new bool[n] };
            for (int i = 0; i < n; i++)
            {
                lane.X[i] = kept[i][0]; lane.Y[i] = kept[i][1]; lane.Z[i] = kept[i][2];
                lane.Arc[i] = i == 0 ? 0f : lane.Arc[i - 1] + Planar(kept[i - 1], kept[i]);
            }
            for (int i = 1; i < n - 1; i++)
                lane.Gate[i] = TurnDegrees(lane, i) >= GateTurnDegrees && lane.Arc[i] <= lane.Total - TerminalFreeMetres;
            return lane;
        }

        private static float Planar(float[] a, float[] b) => (float)Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[2] - b[2]) * (a[2] - b[2]));

        /// <summary>Planar turn at an interior vertex, 0 (straight on) to 180 degrees.</summary>
        internal static float TurnDegrees(Lane lane, int vertex)
        {
            if (lane == null || vertex <= 0 || vertex >= lane.Count - 1) return 0f;
            float ax = lane.X[vertex] - lane.X[vertex - 1], az = lane.Z[vertex] - lane.Z[vertex - 1];
            float bx = lane.X[vertex + 1] - lane.X[vertex], bz = lane.Z[vertex + 1] - lane.Z[vertex];
            float al = (float)Math.Sqrt(ax * ax + az * az), bl = (float)Math.Sqrt(bx * bx + bz * bz);
            if (al < 1e-4f || bl < 1e-4f) return 0f;
            float dot = (ax * bx + az * bz) / (al * bl);
            dot = dot < -1f ? -1f : dot > 1f ? 1f : dot;
            return (float)(Math.Acos(dot) * 180.0 / Math.PI);
        }

        /// <summary>First gate vertex at or after fromVertex (interior vertices only), or -1.</summary>
        internal static int NextGate(Lane lane, int fromVertex)
        {
            if (lane == null) return -1;
            for (int i = Math.Max(1, fromVertex); i < lane.Count - 1; i++) if (lane.Gate[i]) return i;
            return -1;
        }

        internal struct Projection
        {
            public float Arc, Lateral, Distance, AxisX, AxisZ;   // Lateral signed: left of the segment positive (as WalkPolicy.Project)
            public int Segment;
        }

        /// <summary>
        /// Nearest point of segments fromSegment..toSegment. On the first allowed segment the arc may run behind its
        /// start, on the last allowed one up to PastEndMetres past its end (a body walking past a vertex).
        /// </summary>
        internal static Projection Project(Lane lane, int fromSegment, int toSegment, float px, float pz)
        {
            var best = new Projection { Distance = float.PositiveInfinity };
            if (lane == null || lane.Count < 2) return best;
            int last = lane.Count - 2;
            fromSegment = fromSegment < 0 ? 0 : fromSegment > last ? last : fromSegment;
            toSegment = toSegment < fromSegment ? fromSegment : toSegment > last ? last : toSegment;
            for (int s = fromSegment; s <= toSegment; s++)
            {
                float dx = lane.X[s + 1] - lane.X[s], dz = lane.Z[s + 1] - lane.Z[s];
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-4f) continue;
                float ux = dx / len, uz = dz / len;
                float rx = px - lane.X[s], rz = pz - lane.Z[s];
                float t = rx * ux + rz * uz;
                float lo = s == fromSegment ? -2f : 0f, hi = s == toSegment ? len + PastEndMetres : len;
                float tc = t < lo ? lo : t > hi ? hi : t;
                float cx = lane.X[s] + ux * tc, cz = lane.Z[s] + uz * tc;
                float d = (float)Math.Sqrt((px - cx) * (px - cx) + (pz - cz) * (pz - cz));
                if (d < best.Distance)
                    best = new Projection { Distance = d, Arc = lane.Arc[s] + tc, Lateral = rx * -uz + rz * ux, AxisX = ux, AxisZ = uz, Segment = s };
            }
            if (float.IsInfinity(best.Distance))
                best = new Projection { Distance = 0f, Arc = 0f, Lateral = 0f, AxisX = 0f, AxisZ = 0f, Segment = fromSegment };
            return best;
        }

        /// <summary>The lane point at an arc; before the start and past the end it runs on along the first / last segment.</summary>
        internal static void PointAt(Lane lane, float arc, out float x, out float y, out float z)
        {
            int n = lane.Count;
            int s = 0;
            while (s < n - 2 && arc > lane.Arc[s + 1]) s++;
            float len = lane.Arc[s + 1] - lane.Arc[s];
            if (len < 1e-4f) { x = lane.X[s + 1]; y = lane.Y[s + 1]; z = lane.Z[s + 1]; return; }
            float f = (arc - lane.Arc[s]) / len;
            x = lane.X[s] + (lane.X[s + 1] - lane.X[s]) * f;
            z = lane.Z[s] + (lane.Z[s + 1] - lane.Z[s]) * f;
            float fy = f < 0f ? 0f : f > 1f ? 1f : f;
            y = lane.Y[s] + (lane.Y[s + 1] - lane.Y[s]) * fy;
        }

        /// <summary>The gate vertex is behind the body: reached, or walked past it along the lane.</summary>
        internal static bool GatePassed(float distanceToVertex, float arc, float vertexArc, float absLateral)
        {
            if (float.IsNaN(distanceToVertex) || float.IsNaN(arc)) return false;
            return distanceToVertex <= GateReachMetres || (arc >= vertexArc + GatePastMetres && absLateral <= GatePastLateral);
        }

        /// <summary>At takeover: must the body first walk to the lane's start? Not when it already stands in the lane mouth.</summary>
        internal static bool EntryGateNeeded(float arc, float absLateral, float distanceToStart)
        {
            if (float.IsNaN(distanceToStart) || distanceToStart <= EntryReachMetres) return false;
            return float.IsNaN(arc) || arc <= 0f || absLateral > EntryReachMetres;
        }

        /// <summary>Pure pursuit arc: lookahead past the body, never past the next gate, a little past the end.</summary>
        internal static float TargetArc(float arc, float lookahead, float gateArc, float total)
        {
            if (float.IsNaN(arc)) arc = 0f;
            float target = Math.Max(0f, arc) + lookahead;
            if (!float.IsNaN(gateArc) && target > gateArc) target = gateArc;
            return Math.Min(target, total + 0.3f);
        }
    }
}
