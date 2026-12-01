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
                // RC173j: a body already on the leg after the gate (it ran wide of the corner at speed) has passed it too
                if (!LanePolicy.GatePassed((float)Math.Sqrt(dx * dx + dz * dz), proj.Arc, Lane.Arc[GateVertex], Math.Abs(proj.Lateral)) &&
                    !LanePolicy.OnOutgoingLeg(Lane, GateVertex, px, pz)) break;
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

        internal const float GateOvershootMetres = 1.5f;

        /// <summary>
        /// RC173j: the body is on the leg that leaves the gate vertex - along it (not before the vertex, not past the leg's
        /// end), within GatePastLateral of it and within 1.5 m of the vertex. A body that ran wide of a corner at speed is past
        /// the gate: steering it back to the vertex is a turn round (the gate exists against cutting a corner, which this is not:
        /// the body is beyond the corner on the far leg).
        /// </summary>
        internal static bool OnOutgoingLeg(Lane lane, int vertex, float px, float pz)
        {
            if (lane == null || vertex <= 0 || vertex >= lane.Count - 1 || float.IsNaN(px) || float.IsNaN(pz)) return false;
            float dx = lane.X[vertex + 1] - lane.X[vertex], dz = lane.Z[vertex + 1] - lane.Z[vertex];
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-4f) return false;
            float ux = dx / len, uz = dz / len;
            float rx = px - lane.X[vertex], rz = pz - lane.Z[vertex];
            float t = rx * ux + rz * uz, lateral = Math.Abs(rx * -uz + rz * ux);
            return t >= 0f && t <= len && lateral <= GatePastLateral && (float)Math.Sqrt(rx * rx + rz * rz) <= GateOvershootMetres;
        }

        // ---------------- RC173j: short hairpins out of a composed lane ----------------
        // Raid 20261119-214635, WalkThrough #1000056 / #1000058 / #1000062 (rough ground, a trail step on a learned record): the
        // lane is the trail's staging point, the learned record's points, then the trail's settle point. The record's entry
        // lay 0.8 m to the side of the player's straight line and its first points went back the other way, so the lane
        // doubled back on itself in legs of about a metre: Ghost ran to the entry, turned round, ran back, turned again
        // (turned 763 degrees in one 4.7 m crossing), Chris 354 degrees on the next link. A switchback stair's legs are
        // metres long; a fence end is gated by the lane check. A vertex where the lane turns back by 100 degrees or more
        // with a leg shorter than 1.5 m is dropped when the straight way past it is open.
        internal const float HairpinDegrees = 100f, HairpinLegMetres = 1.5f;

        // ---------------- RC173t rule 1: no step back inside a composed lane ----------------
        // Raid 20261120-223650, temporary WalkThrough #1000004 (legacy #215, a stair down to the north): the player sprinted
        // north along x = 163.2; the episode's crossing points start two breadcrumbs before its raw start, so the lane went
        // staging, entry, raw start (163.43 / 26.02), then back 0.37 m to breadcrumb 133 (163.24 / 25.70, 0.23 m behind the
        // raw start along the passage), then on north: a 156-degree hairpin. RC173j left it in (the straight way past it ran
        // over the stair edge, so the shortcut check said shut, although it is 0.19 m long); Ghost turned 411 degrees there in
        // 2.2 s, back up the stair, and stalled. A short hairpin whose vertex steps back along the passage (the line from the
        // lane's first point to its last) is a point recorded before the passage began: no lane turns round to come straight
        // back. It is dropped without the shortcut check when the way past it is short and level (inside the body's own
        // sweep). A switchback stair's landing lies ahead of the flight before it, and its two flights a storey apart.
        internal const float BacktrackMetres = 0.1f, BacktrackSkipMetres = 1.0f, BacktrackSkipRise = 0.5f;

        /// <summary>
        /// RC173t rule 1: is the vertex b between a and c a step back? A hairpin (RC173j: turn of 100 degrees or more, a leg
        /// shorter than 1.5 m) whose vertex lies more than 0.1 m behind a along (ux, uz), with a and c within 1 m and 0.5 m
        /// of rise of each other. NaN anywhere: no.
        /// </summary>
        internal static bool Backtrack(float[] a, float[] b, float[] c, float ux, float uz)
        {
            if (a == null || b == null || c == null || a.Length < 3 || b.Length < 3 || c.Length < 3) return false;
            if (!Finite(ux) || !Finite(uz) || ux * ux + uz * uz < 0.25f) return false;
            for (int k = 0; k < 3; k++) if (!Finite(a[k]) || !Finite(b[k]) || !Finite(c[k])) return false;
            float inX = b[0] - a[0], inZ = b[2] - a[2], outX = c[0] - b[0], outZ = c[2] - b[2];
            float li = (float)Math.Sqrt(inX * inX + inZ * inZ), lo = (float)Math.Sqrt(outX * outX + outZ * outZ);
            if (li < 1e-4f || lo < 1e-4f) return false;
            float dot = (inX * outX + inZ * outZ) / (li * lo);
            dot = dot < -1f ? -1f : dot > 1f ? 1f : dot;
            if ((float)(Math.Acos(dot) * 180.0 / Math.PI) < HairpinDegrees || Math.Min(li, lo) >= HairpinLegMetres) return false;
            if (inX * ux + inZ * uz >= -BacktrackMetres) return false;
            float sx = c[0] - a[0], sz = c[2] - a[2];
            return (float)Math.Sqrt(sx * sx + sz * sz) <= BacktrackSkipMetres && Math.Abs(c[1] - a[1]) <= BacktrackSkipRise;
        }

        /// <summary>RC173t rule 1: the points without their step-back vertices (first and last points kept).</summary>
        internal static List<float[]> DropBacktracks(List<float[]> points, out int removed)
        {
            removed = 0;
            if (points == null || points.Count < 3) return points;
            float[] first = points[0], last = points[points.Count - 1];
            if (first == null || last == null || first.Length < 3 || last.Length < 3) return points;
            float dx = last[0] - first[0], dz = last[2] - first[2], len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!Finite(len) || len < 0.3f) return points;
            float ux = dx / len, uz = dz / len;
            var kept = new List<float[]>(points);
            for (int guard = 0; guard < points.Count && kept.Count >= 3; guard++)
            {
                int drop = -1;
                for (int i = 1; i < kept.Count - 1 && drop < 0; i++)
                    if (Backtrack(kept[i - 1], kept[i], kept[i + 1], ux, uz)) drop = i;
                if (drop < 0) break;
                kept.RemoveAt(drop);
                removed++;
            }
            return removed > 0 ? kept : points;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// RC173j: the points without their short hairpins (first and last points kept). <paramref name="shortcutOpen"/>
        /// says whether the straight way between two points is open (null: assume open).
        /// </summary>
        internal static List<float[]> RemoveHairpins(List<float[]> points, Func<float[], float[], bool> shortcutOpen, out int removed)
        {
            removed = 0;
            if (points == null || points.Count < 3) return points;
            var kept = new List<float[]>(points);
            for (int guard = 0; guard < points.Count && kept.Count >= 3; guard++)
            {
                int drop = -1;
                for (int i = 1; i < kept.Count - 1; i++)
                {
                    float[] a = kept[i - 1], b = kept[i], c = kept[i + 1];
                    if (a == null || b == null || c == null || a.Length < 3 || b.Length < 3 || c.Length < 3) continue;
                    float inX = b[0] - a[0], inZ = b[2] - a[2], outX = c[0] - b[0], outZ = c[2] - b[2];
                    float li = (float)Math.Sqrt(inX * inX + inZ * inZ), lo = (float)Math.Sqrt(outX * outX + outZ * outZ);
                    if (li < 1e-4f || lo < 1e-4f) continue;
                    float dot = (inX * outX + inZ * outZ) / (li * lo);
                    dot = dot < -1f ? -1f : dot > 1f ? 1f : dot;
                    float turn = (float)(Math.Acos(dot) * 180.0 / Math.PI);
                    if (turn < HairpinDegrees || Math.Min(li, lo) >= HairpinLegMetres) continue;
                    if (shortcutOpen != null && !shortcutOpen(a, c)) continue;
                    drop = i;
                    break;
                }
                if (drop < 0) break;
                kept.RemoveAt(drop);
                removed++;
            }
            return removed > 0 ? kept : points;
        }

        /// <summary>
        /// RC213 (raid 20261201-130037, a leg chain's walk gap; RC212): the Climb before the gap left the body 0.5 m short of
        /// the point the gap was tested from, 0.3 m lower and 0.25 m to the side; the walk went straight from there to the gap's
        /// end, across ground nobody had tested, and the body sank into a crack in front of a 0.3 m face (5 of the gap's 8
        /// crossings ended in a teleport; each body that began on the tested line crossed). A lane of the body, the tested line, then the settle point: its first tested
        /// point (vertex 1) is a gate - the body reaches it before it turns onto the tested line, whatever the turn there. Not
        /// when the body already stands at it (within GateReachMetres) or stood in the line past it (points skipped behind).
        /// </summary>
        internal static bool GateStart(Lane lane, int skippedBehind)
        {
            if (lane == null || lane.Count < 3 || skippedBehind > 0) return false;
            if (!Finite(lane.Arc[1]) || lane.Arc[1] <= GateReachMetres) return false;
            lane.Gate[1] = true;
            return true;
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
