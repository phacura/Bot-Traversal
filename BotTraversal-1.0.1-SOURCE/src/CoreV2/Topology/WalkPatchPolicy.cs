#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>One stretch of a walk lane the baked NavMesh does not cover (arc lengths along the lane, metres).</summary>
    internal struct WalkHole
    {
        public float From, To;
        public float Length => To - From;
        public float Middle => (From + To) * 0.5f;
    }

    /// <summary>
    /// RC260 (raid 20261212-165731, a large map, RC259): an outside staircase whose flights only published walk links join -
    /// the landings are NavMesh islands, the flights have no NavMesh. A follower standing on a flight outside a crossing
    /// (pushed there, or yielding) is more than 0.4 m from any NavMesh, and the game's own mover pulls the body back to the
    /// last NavMesh point it left (1.3 - 1.7 m in one frame: the "teleports" seen there). Every follower that crosses a link
    /// is also taken over one at a time, so they queue and push on the flight. A proven walk link is now real NavMesh: the
    /// stretch of its lane the baked NavMesh misses is built as a small NavMesh patch (area Walkable, every bot and every
    /// plain query sees it) joined to the baked NavMesh by short two-way links at each end. A patch that fails its own check
    /// is taken out and the private link is published as before. These are the rules; Topology.WalkPatches builds.
    /// RC262 (raid 20261213-135623, the same staircase, RC261): the flights were not patched. One flight was refused as too
    /// narrow (0.77 m of room, the 0.3 m radius on both sides left 0.17 m), the other found no hole: its breaks are cracks
    /// a few decimetres wide at the foot of each flight, and every sample lies within 0.2 m of NavMesh on one side or the
    /// other. Neighbouring samples are now checked for a way between them; where there is none (a crack) a short two-way
    /// Walkable link joins the two sides (a bridge). A narrow lane is built with a smaller patch radius (down to 0.1 m)
    /// instead of being refused: crossings already proved the body fits there.
    /// RC263 (raid 20261213-150228, RC262): the lower flight was built, the upper one was not tried - a door's middle lay
    /// within 1.2 m of its lane (the door off the top landing, beside the flight, not across it). A lane is now kept off
    /// the NavMesh only when it passes through a doorway: it crosses the door's closed leaf (hinge to leaf end, 0.25 m
    /// longer at both ends) at the door's height. A door beside the lane is logged and the lane is built.
    /// No mod, map, bot or version is named here.
    /// </summary>
    internal static class WalkPatchPolicy
    {
        internal const string NotWalk = "notWalk", Crouch = "crouch", Trial = "trial", LegChain = "legChain", NoLane = "noLane",
                              Door = "doorOnLane", EndOffMesh = "endOffMesh", NoHole = "noHole", HoleLong = "holeTooLong",
                              Narrow = "narrow", Steep = "steep", Switch = "switchOff", Obstacle = "obstacleLink";
        internal const string PatchedReason = "navPatched", CoveredReason = "navPatchCovered";
        internal const float MinPatchRadius = 0.1f;       // RC262: a narrow lane's patch radius goes no lower
        internal const float JoinPathMax = 1.0f;          // RC262: neighbouring samples joined by a way no longer than this
        internal const int BridgeReachSamples = 2;        // RC262: a bridge's ends sit up to 2 samples (0.3 m) from its crack

        internal const float SampleStep = 0.15f;          // metres between lane samples
        internal const float OnMeshPlanar = 0.2f, OnMeshVertical = 0.45f, SampleRadius = 0.5f;
        internal const float HoleMergeGap = 0.6f;         // on-mesh runs shorter than this between holes join them
        internal const float MaxHoleLength = 12f;         // a longer stretch off the NavMesh is not a walk to fill
        internal const float SimplifyTolerance = 0.15f;   // the lane line through the hole, within 15 cm
        internal const float SideStep = 0.1f, MaxSide = 1.25f;
        internal const float SideGroundUp = 0.6f, SideGroundDown = 1.2f, SideGroundDy = 0.35f, WallGap = 0.05f;
        internal const float MinWalkable = 0.2f;          // centre-line room left after the agent radius on both sides
        internal const float MaxPatchRadius = 0.3f;       // the patch's agent radius (no more than the baked one)
        internal const float MaxSlope = 50f, SlopeMargin = 5f, MaxBuildSlope = 60f;
        internal const float BoxThickness = 0.3f, JointOverlap = 0.25f;
        internal const float SeamOut = 0.35f, SeamIn = 0.35f, SeamWidthMax = 1f;
        internal const float VoxelMax = 0.05f, VoxelMin = 0.02f;
        internal const float PathFactor = 1.5f, PathSlack = 1.5f;
        internal const float CheckPlanar = 0.3f, CheckVertical = 0.45f;
        internal const float DoorNearMetres = 1.2f;       // RC263: only a door this near is looked at, and logged when it is beside
        internal const float DoorLeafMargin = 0.25f;      // RC263: the closed leaf counts this much longer at both ends
        internal const float DoorHeight = 1.5f;           // RC263: the lane within this height of the leaf
        internal const float DoorLeafMin = 0.05f;         // RC263: a shorter leaf is no leaf (the door's middle is used instead)

        /// <summary>
        /// RC263: does the lane segment a-b pass through the doorway whose closed leaf runs c1 (hinge) to c2 (leaf end)?
        /// Planar crossing with the leaf made <see cref="DoorLeafMargin"/> longer at both ends, the lane at the crossing
        /// within <see cref="DoorHeight"/> of <paramref name="doorY"/>. A lane along the leaf (parallel) does not pass through.
        /// </summary>
        internal static bool CrossesDoor(V3 a, V3 b, V3 c1, V3 c2, float doorY)
        {
            float lx = c2.X - c1.X, lz = c2.Z - c1.Z;
            float len = (float)Math.Sqrt(lx * lx + lz * lz);
            if (len < DoorLeafMin) return false;
            float ux = lx / len, uz = lz / len;
            float p1x = c1.X - ux * DoorLeafMargin, p1z = c1.Z - uz * DoorLeafMargin;
            float sx = lx + 2f * ux * DoorLeafMargin, sz = lz + 2f * uz * DoorLeafMargin;
            float rx = b.X - a.X, rz = b.Z - a.Z;
            float den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-6f) return false;
            float qx = p1x - a.X, qz = p1z - a.Z;
            float t = (qx * sz - qz * sx) / den;
            float u = (qx * rz - qz * rx) / den;
            if (t < 0f || t > 1f || u < 0f || u > 1f) return false;
            float y = a.Y + (b.Y - a.Y) * t;
            return Math.Abs(y - doorY) <= DoorHeight;
        }

        /// <summary>RC263: a door with a usable leaf is judged by <see cref="CrossesDoor"/>; one without (leaf shorter than
        /// <see cref="DoorLeafMin"/>) keeps the RC260 rule - its middle near the lane is a door on the lane.</summary>
        internal static bool HasLeaf(V3 c1, V3 c2)
        {
            float lx = c2.X - c1.X, lz = c2.Z - c1.Z;
            return lx * lx + lz * lz >= DoorLeafMin * DoorLeafMin;
        }

        /// <summary>Why a link is not built as a patch (null: it may be).</summary>
        internal static string Refusal(bool switchOn, EdgeClass cls, bool crouch, bool trial, bool legChain, int lanePoints, bool doorOnLane)
            => Refusal(switchOn, cls, crouch, trial, legChain, lanePoints, doorOnLane, false);

        /// <summary>RC268: and a walk lane that runs where a proven vault or jump runs (<see cref="SharesObstacle"/>) is kept a link.</summary>
        internal static string Refusal(bool switchOn, EdgeClass cls, bool crouch, bool trial, bool legChain, int lanePoints, bool doorOnLane, bool obstacle)
        {
            if (!switchOn) return Switch;
            if (cls != EdgeClass.Walk) return NotWalk;
            if (crouch) return Crouch;
            if (trial) return Trial;
            if (legChain) return LegChain;
            if (lanePoints < 2) return NoLane;
            if (doorOnLane) return Door;
            if (obstacle) return Obstacle;
            return null;
        }

        // ---------------- RC268 ----------------
        /// <summary>
        /// RC268 (raid 20261213-215932, RC267), rule 1: two walk lanes over a low wooden pallet beside a small door ran where two
        /// published Vault links over the same pallet ran (ends 0.2 - 0.5 m apart). Built as NavMesh (a patch and two bridges
        /// joined the NavMesh on the pallet's top to the floor on both sides), the plain way went up onto the pallet, and two
        /// followers stood 9 - 11 s at its foot walking into it (one was teleported). As links they had been crossed smoothly.
        /// A walk lane whose two ends lie within <see cref="ObstaclePlanar"/> (planar) and <see cref="ObstacleVertical"/> of a
        /// proven vault or jump's two ends (either way round) crosses an obstacle: it stays a link.
        /// </summary>
        internal const float ObstaclePlanar = 1.0f, ObstacleVertical = 0.75f;

        /// <summary>RC268: the kinds of crossing that go over something (a walk lane where one of these runs crosses it too).</summary>
        internal static bool ObstacleClass(EdgeClass cls) => cls == EdgeClass.VaultClimb || cls == EdgeClass.Jump;

        /// <summary>RC268: the walk lane runs where the other crossing runs (both ends near, either way round).</summary>
        internal static bool SharesObstacle(V3 walkEntry, V3 walkExit, V3 entry, V3 exit)
            => (EndsMeet(walkEntry, entry) && EndsMeet(walkExit, exit)) || (EndsMeet(walkEntry, exit) && EndsMeet(walkExit, entry));

        private static bool EndsMeet(V3 a, V3 b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz) <= ObstaclePlanar && Math.Abs(a.Y - b.Y) <= ObstacleVertical;
        }

        /// <summary>
        /// RC268 rule 2: a patch beside a small door near a rugged lane was measured with 1.2 m of room on both sides
        /// (walkable 1.80 m, seams and its bridge 1 m wide) and a door lane's bridges 1 m wide; the wall rays missed what
        /// stands there. The NavMesh reached beside the walked line through the wall, and the followers' bodies were snapped
        /// 0.7 - 1.25 m in a frame there (9 of the raid's 51 such frames). The room counted on each side of a lane is at most
        /// <see cref="ProvenSide"/>: with the patch radius taken off, a body keeps to within 0.3 m of the line the crossings
        /// walked, and seams and bridges are at most 0.5 m wide.
        /// </summary>
        internal const float ProvenSide = 0.6f;

        /// <summary>RC268: the side room the patch and bridges use (at most <see cref="ProvenSide"/>).</summary>
        internal static float ProvenRoom(float room) => float.IsNaN(room) ? room : Math.Min(room, ProvenSide);

        /// <summary>Arc lengths of a polyline (0 at the first point).</summary>
        internal static float[] Arcs(IList<V3> line)
        {
            var arc = new float[line.Count];
            for (int i = 1; i < line.Count; i++) arc[i] = arc[i - 1] + Dist(line[i - 1], line[i]);
            return arc;
        }

        /// <summary>The point at arc length <paramref name="s"/>; past either end it goes on straight along the end segment.</summary>
        internal static V3 At(IList<V3> line, float[] arc, float s)
        {
            int n = line.Count;
            if (n == 1) return line[0];
            if (s <= 0f) return Lerp(line[0], line[1], arc[1] > 1e-5f ? s / arc[1] : 0f);
            for (int i = 1; i < n; i++)
            {
                if (s > arc[i] && i < n - 1) continue;
                float len = arc[i] - arc[i - 1];
                return Lerp(line[i - 1], line[i], len > 1e-5f ? (s - arc[i - 1]) / len : 1f);
            }
            return line[n - 1];
        }

        /// <summary>Is a sample on the NavMesh (the hit within 0.2 m planar and 0.45 m in height)?</summary>
        internal static bool OnMesh(bool hit, V3 sample, V3 at)
            => hit && (at - sample).PlanarLength <= OnMeshPlanar && Math.Abs(at.Y - sample.Y) <= OnMeshVertical;

        /// <summary>
        /// The holes of a lane sampled every <paramref name="step"/> metres from its first point. Holes closer than 0.6 m join.
        /// Null when either end is off the NavMesh (<see cref="EndOffMesh"/>): a patch must join NavMesh at both ends.
        /// </summary>
        internal static List<WalkHole> Holes(IList<bool> onMesh, float step, out string refusal)
        {
            refusal = null;
            var holes = new List<WalkHole>();
            int n = onMesh == null ? 0 : onMesh.Count;
            if (n < 2 || !onMesh[0] || !onMesh[n - 1]) { refusal = EndOffMesh; return null; }
            int i = 0;
            while (i < n)
            {
                if (onMesh[i]) { i++; continue; }
                int j = i;
                while (j + 1 < n && !onMesh[j + 1]) j++;
                // the hole runs from the last sample on the NavMesh before it to the first one after it
                var h = new WalkHole { From = (i - 1) * step, To = (j + 1) * step };
                if (holes.Count > 0 && h.From - holes[holes.Count - 1].To < HoleMergeGap)
                {
                    var last = holes[holes.Count - 1];
                    last.To = h.To;
                    holes[holes.Count - 1] = last;
                }
                else holes.Add(h);
                i = j + 1;
            }
            if (holes.Count == 0) { refusal = NoHole; return holes; }
            foreach (var h in holes) if (h.Length > MaxHoleLength) { refusal = HoleLong; return holes; }
            return holes;
        }

        /// <summary>
        /// RC262: two neighbouring samples are joined when the NavMesh between them is straight (no edge hit) or a plain way
        /// between them is complete and at most 1 m long.
        /// </summary>
        internal static bool Joined(bool straight, bool pathComplete, float pathLength)
            => straight || (pathComplete && !float.IsNaN(pathLength) && pathLength <= JoinPathMax);

        /// <summary>
        /// RC262: the cracks of a lane - sample indices i where samples i - 1 and i are both on the NavMesh but not joined
        /// (<paramref name="joined"/>[i]: sample i is joined to sample i - 1). Samples off the NavMesh are holes, not cracks.
        /// </summary>
        internal static List<int> Cracks(IList<bool> onMesh, IList<bool> joined)
        {
            var cracks = new List<int>();
            int n = onMesh == null || joined == null ? 0 : Math.Min(onMesh.Count, joined.Count);
            for (int i = 1; i < n; i++)
                if (onMesh[i - 1] && onMesh[i] && !joined[i]) cracks.Add(i);
            return cracks;
        }

        /// <summary>
        /// RC262: the samples a bridge over crack <paramref name="crack"/> runs between: back from i - 1 and on from i, each
        /// at most <see cref="BridgeReachSamples"/> samples, staying on the NavMesh and on the same side (joined samples).
        /// </summary>
        internal static void BridgeEnds(IList<bool> onMesh, IList<bool> joined, int crack, out int from, out int to)
        {
            int n = Math.Min(onMesh.Count, joined.Count);
            from = crack - 1;
            for (int s = 0; s < BridgeReachSamples && from - 1 >= 0 && onMesh[from - 1] && joined[from]; s++) from--;
            to = crack;
            for (int s = 0; s < BridgeReachSamples && to + 1 < n && onMesh[to + 1] && joined[to + 1]; s++) to++;
        }

        /// <summary>RC262: is the crack between samples crack - 1 and crack inside a hole the patch already covers (or its seams)?</summary>
        internal static bool CrackInHole(int crack, float step, IList<WalkHole> holes)
        {
            if (holes == null) return false;
            float s = (crack - 0.5f) * step;
            foreach (WalkHole h in holes)
                if (s >= h.From - SeamOut && s <= h.To + SeamOut) return true;
            return false;
        }

        /// <summary>Douglas-Peucker in 3D: the indices of the points kept (first and last always).</summary>
        internal static List<int> Simplify(IList<V3> pts, float tolerance)
        {
            var keep = new List<int>();
            int n = pts == null ? 0 : pts.Count;
            if (n == 0) return keep;
            if (n == 1) { keep.Add(0); return keep; }
            var flag = new bool[n];
            flag[0] = flag[n - 1] = true;
            var stack = new Stack<KeyValuePair<int, int>>();
            stack.Push(new KeyValuePair<int, int>(0, n - 1));
            while (stack.Count > 0)
            {
                var span = stack.Pop();
                int a = span.Key, b = span.Value, worst = -1;
                float worstD = tolerance;
                for (int k = a + 1; k < b; k++)
                {
                    float d = SegmentDistance(pts[k], pts[a], pts[b]);
                    if (d > worstD) { worstD = d; worst = k; }
                }
                if (worst < 0) continue;
                flag[worst] = true;
                stack.Push(new KeyValuePair<int, int>(a, worst));
                stack.Push(new KeyValuePair<int, int>(worst, b));
            }
            for (int k = 0; k < n; k++) if (flag[k]) keep.Add(k);
            return keep;
        }

        /// <summary>The slope of a segment in degrees (0: level).</summary>
        internal static float SlopeDegrees(V3 a, V3 b)
        {
            float planar = (b - a).PlanarLength, rise = Math.Abs(b.Y - a.Y);
            if (planar < 1e-4f) return rise < 1e-4f ? 0f : 90f;
            return (float)(Math.Atan2(rise, planar) * 180.0 / Math.PI);
        }

        /// <summary>The build's slope limit: the steepest segment + 5 deg, at least the baked limit, at most 60. NaN: too steep (over 50).</summary>
        internal static float BuildSlope(float steepest, float baked)
        {
            if (float.IsNaN(steepest) || steepest > MaxSlope) return float.NaN;
            float s = Math.Max(steepest + SlopeMargin, float.IsNaN(baked) ? 0f : baked);
            return Math.Min(s, MaxBuildSlope);
        }

        /// <summary>The patch's agent radius: the baked one, at most 0.3 m.</summary>
        internal static float PatchRadius(float baked) => float.IsNaN(baked) || baked <= 0f ? MaxPatchRadius : Math.Min(baked, MaxPatchRadius);

        /// <summary>
        /// RC262: the patch radius for a lane with <paramref name="width"/> metres of room (left + right, narrowest place):
        /// the usual radius, made smaller so at least 0.2 m stays walkable, never under 0.1 m (NaN: too narrow even then).
        /// </summary>
        internal static float FitRadius(float usual, float width)
        {
            if (float.IsNaN(width) || float.IsInfinity(width)) return float.NaN;
            float r = Math.Min(usual, (width - MinWalkable) * 0.5f);
            return r >= MinPatchRadius - 1e-4f ? Math.Max(r, MinPatchRadius) : float.NaN;
        }

        /// <summary>The voxel size: a third of the radius, 2 - 5 cm.</summary>
        internal static float Voxel(float radius) => Math.Max(VoxelMin, Math.Min(VoxelMax, radius / 3f));

        /// <summary>
        /// How far one side is free: the side stops at the first step without ground near the lane's height, or 5 cm short
        /// of a wall. <paramref name="groundOk"/>[k] is the ground at (k + 1) side steps.
        /// </summary>
        internal static float SideRoom(float wallDistance, IList<bool> groundOk, float step)
        {
            float room = 0f;
            if (groundOk != null)
                for (int k = 0; k < groundOk.Count; k++)
                {
                    if (!groundOk[k]) break;
                    room = (k + 1) * step;
                }
            if (!float.IsNaN(wallDistance)) room = Math.Min(room, Math.Max(0f, wallDistance - WallGap));
            return Math.Min(room, MaxSide);
        }

        /// <summary>Ground at a side step is near the lane's height (within 0.35 m).</summary>
        internal static bool SideGround(bool hit, float groundY, float laneY) => hit && Math.Abs(groundY - laneY) <= SideGroundDy;

        /// <summary>The centre-line room a body has once the patch radius is taken off both sides; NaN when the body does not fit.</summary>
        internal static float Walkable(float left, float right, float radius)
        {
            float w = left + right - 2f * radius;
            return w >= MinWalkable - 1e-3f ? w : float.NaN;   // RC262: 1 mm slack for a fitted radius
        }

        /// <summary>The seam links' width: the walkable room less 10 cm, at most 1 m.</summary>
        internal static float SeamWidth(float walkable) => float.IsNaN(walkable) ? 0f : Math.Max(0f, Math.Min(SeamWidthMax, walkable - 0.1f));

        /// <summary>
        /// The seam points of one hole end: the NavMesh side 0.35 m outside the hole (not before the lane's start or past its
        /// end), the patch side 0.35 m inside (at most to the hole's middle).
        /// </summary>
        internal static void Seam(WalkHole h, bool start, float laneLength, out float outside, out float inside)
        {
            if (start)
            {
                outside = Math.Max(0f, h.From - SeamOut);
                inside = Math.Min(h.From + SeamIn, h.Middle);
            }
            else
            {
                outside = Math.Min(laneLength, h.To + SeamOut);
                inside = Math.Max(h.To - SeamIn, h.Middle);
            }
        }

        /// <summary>A plain path over the patch is as good as the lane (at most 1.5 x its length + 1.5 m).</summary>
        internal static bool PathAccepted(bool complete, float length, float laneLength)
            => complete && !float.IsNaN(length) && length <= laneLength * PathFactor + PathSlack;

        /// <summary>The patch's own check: every hole's middle is on the NavMesh now and the plain way runs both ways.</summary>
        internal static string Check(bool holesOnMesh, bool forward, bool back)
            => !holesOnMesh ? "holeStillOff" : !forward ? "noPathForward" : !back ? "noPathBack" : null;

        internal static float Dist(V3 a, V3 b) { V3 d = b - a; return (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z); }

        internal static V3 Lerp(V3 a, V3 b, float t) => new V3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        private static float SegmentDistance(V3 p, V3 a, V3 b)
        {
            V3 ab = b - a, ap = p - a;
            float len2 = ab.X * ab.X + ab.Y * ab.Y + ab.Z * ab.Z;
            float t = len2 < 1e-8f ? 0f : Math.Max(0f, Math.Min(1f, (ap.X * ab.X + ap.Y * ab.Y + ap.Z * ab.Z) / len2));
            return Dist(p, Lerp(a, b, t));
        }
    }
}
