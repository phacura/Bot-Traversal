#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>
    /// RC260: proven walk links built as real NavMesh (rules: <see cref="WalkPatchPolicy"/>). At raid start, before a walk
    /// link would be published, the stretch of its lane the baked NavMesh misses is built from thin sloped boxes along the
    /// lane (NavMeshBuilder.BuildNavMeshData, area Walkable, agent type 0, the baked build's settings with a small region
    /// minimum and a finer voxel), added with NavMesh.AddNavMeshData and joined to the baked NavMesh by short two-way links
    /// at each end (PrivateLinkPublisher.AddSeam). Its own check: the middle of each hole is on the NavMesh and an unscoped
    /// plain path runs staging -> settle and back about as long as the lane. A failed patch is removed and the link is
    /// published as before. Every patch is removed when the links are (raid end, links off in F12).
    /// RC262: cracks (neighbouring lane samples on the NavMesh with no way between them) get a short two-way Walkable link
    /// each (a bridge, kept and removed like a patch); a narrow lane is built with a fitted, smaller patch radius.
    /// </summary>
    internal static class WalkPatches
    {
        private sealed class Patch
        {
            internal TraversalEdge Edge;
            internal NavMeshDataInstance Data;
            internal readonly List<NavMeshLinkInstance> Seams = new List<NavMeshLinkInstance>(4);
            internal V3 Entry, Exit;
        }

        /// <summary>RC262: one straight piece of a hole's lane and the room beside it (the radius is fitted once all are measured).</summary>
        private struct Seg
        {
            internal Vector3 A, B, Dir, Right;
            internal float Len, Left, RightRoom, ExtraA, ExtraB;
        }

        private static readonly List<Patch> Patches = new List<Patch>();
        private static readonly List<NavMeshBuildSource> Sources = new List<NavMeshBuildSource>();
        private static readonly NavMeshPath CheckPath = new NavMeshPath();
        private static readonly Dictionary<string, int> Refusals = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static int Built, Covered, Failed, Removed;
        internal static int Bridged, Bridges, Narrowed;   // RC262: lanes joined by bridges only, bridges laid in all, patches with a fitted radius
        internal static int DoorsBeside, DoorsCrossed;    // RC263: doors near a walk lane that it passes beside / through
        internal static int ObstacleRefusals, SidesCapped;   // RC268: lanes kept links (a vault or jump runs there); side rooms cut to the proven room
        internal static readonly List<object> NotTried = new List<object>();   // RC262: walk links not tried, with the reason (logged once at publish)

        /// <summary>RC262: builds and bridges tried so far (the publisher does one a frame).</summary>
        internal static int Attempts => Built + Bridged + Failed;
        private static double buildMs, maxBuildMs;
        private static string settingsNote;

        internal static int Count => Patches.Count;

        internal static bool SwitchOn => BotTraversalPlugin.WalkLinkNavMesh == null || BotTraversalPlugin.WalkLinkNavMesh.Value;

        internal static void ResetRaid()
        {
            RemoveAll("raidReset", log: false);
            Built = Covered = Failed = Removed = 0;
            Bridged = Bridges = Narrowed = 0;
            DoorsBeside = DoorsCrossed = 0;
            ObstacleRefusals = SidesCapped = 0;   // RC268
            NotTried.Clear();
            buildMs = maxBuildMs = 0;
            settingsNote = null;
            Refusals.Clear();
        }

        /// <summary>
        /// Try to make the edge NavMesh. True: it is NavMesh now (patched, or already covered by an earlier patch) and must
        /// not be published as a link; <paramref name="reason"/> says which. False: publish the link as before.
        /// </summary>
        internal static bool TryPatch(TraversalEdge e, out string reason)
        {
            reason = null;
            if (e == null) return false;
            List<V3> line = LaneOf(e);
            bool door = line.Count >= 2 && DoorOnLane(e, line);
            string refused = WalkPatchPolicy.Refusal(SwitchOn, e.Class, e.Crouch, e.Trial, e.Legs != null && e.Legs.Count >= 2,
                                                     line.Count, door, !door && e.Class == EdgeClass.Walk && ObstacleAt(e));   // RC268
            if (refused != null) { Note(refused); NoteEdge(e, refused, 0); return false; }
            float[] arc = WalkPatchPolicy.Arcs(line);
            float laneLength = arc[arc.Length - 1];
            if (laneLength < 0.3f) { Note(WalkPatchPolicy.NoLane); NoteEdge(e, WalkPatchPolicy.NoLane, 0); return false; }
            var onMesh = new List<bool>();
            var at = new List<Vector3>();
            for (float s = 0f; ; s += WalkPatchPolicy.SampleStep)
            {
                if (s > laneLength) s = laneLength;
                onMesh.Add(OnMesh(PrivateLinkPublisher.U(WalkPatchPolicy.At(line, arc, s)), out Vector3 hit));
                at.Add(hit);
                if (s >= laneLength) break;
            }
            // RC262: neighbouring samples both on the NavMesh with no way between them - a crack (the foot of a flight)
            var joined = new List<bool>(onMesh.Count) { true };
            for (int i = 1; i < onMesh.Count; i++) joined.Add(!(onMesh[i - 1] && onMesh[i]) || JoinedAt(at[i - 1], at[i]));
            List<int> cracks = WalkPatchPolicy.Cracks(onMesh, joined);
            List<WalkHole> holes = WalkPatchPolicy.Holes(onMesh, WalkPatchPolicy.SampleStep, out refused);
            if (refused == WalkPatchPolicy.NoHole)
            {
                if (cracks.Count > 0) return Bridge(e, line, arc, laneLength, onMesh, joined, at, cracks, out reason);
                // an earlier patch (the same stairs the other way) covers it: the plain way runs already
                if (Patches.Count > 0 && PlainBothWays(e, laneLength, out _, out _))
                {
                    Covered++;
                    reason = WalkPatchPolicy.CoveredReason;
                    e.ReasonDetail = "plain NavMesh over an earlier patch";
                    V2Log.Event("v2.navPatch", null, new { edgeId = e.Id, result = "covered", lane = Round(laneLength) });
                    return true;
                }
                Note(refused);
                NoteEdge(e, refused, 0);
                return false;
            }
            if (refused != null) { Note(refused); NoteEdge(e, refused, cracks.Count); return false; }

            long t0 = Stopwatch.GetTimestamp();
            NavMeshBuildSettings settings;
            try { settings = NavMesh.GetSettingsByID(0); }
            catch (Exception ex) { Note("settings:" + ex.GetType().Name); return false; }
            float usual = WalkPatchPolicy.PatchRadius(settings.agentRadius);
            int ground = LegChainPolicy.GapMasks(LayersMaskController.HighPolyWithTerrainMask, LayersMaskController.PlayerStaticCollisionsMask, out int body);
            Sources.Clear();
            // first pass: the hole's lane in straight pieces and the room beside each (RC262: the radius is fitted after)
            var segs = new List<Seg>();
            float steepest = 0f, width = float.PositiveInfinity, minLeft = float.PositiveInfinity, minRight = float.PositiveInfinity;
            foreach (WalkHole h in holes)
            {
                // the hole's lane, run on past each end by the patch radius (the build takes the radius off every edge)
                var pts = new List<V3> { WalkPatchPolicy.At(line, arc, h.From - usual) };
                for (int i = 1; i < line.Count - 1; i++) if (arc[i] > h.From - usual && arc[i] < h.To + usual) pts.Add(line[i]);
                pts.Add(WalkPatchPolicy.At(line, arc, h.To + usual));
                List<int> keep = WalkPatchPolicy.Simplify(pts, WalkPatchPolicy.SimplifyTolerance);
                for (int k = 1; k < keep.Count; k++)
                {
                    Vector3 a = PrivateLinkPublisher.U(pts[keep[k - 1]]), b = PrivateLinkPublisher.U(pts[keep[k]]);
                    Vector3 d = b - a;
                    float len = d.magnitude;
                    if (len < 0.05f) continue;
                    Vector3 dir = d / len;
                    Vector3 right = Vector3.Cross(Vector3.up, dir);
                    if (right.sqrMagnitude < 1e-4f) { Note(WalkPatchPolicy.Steep); NoteEdge(e, WalkPatchPolicy.Steep, cracks.Count); return false; }
                    right.Normalize();
                    steepest = Mathf.Max(steepest, WalkPatchPolicy.SlopeDegrees(pts[keep[k - 1]], pts[keep[k]]));
                    float left = float.PositiveInfinity, rightRoom = float.PositiveInfinity;
                    foreach (Vector3 p in new[] { a, (a + b) * 0.5f, b })
                    {
                        left = Mathf.Min(left, Side(p, -right, ground, body));
                        rightRoom = Mathf.Min(rightRoom, Side(p, right, ground, body));
                    }
                    width = Mathf.Min(width, left + rightRoom);
                    minLeft = Mathf.Min(minLeft, left);
                    minRight = Mathf.Min(minRight, rightRoom);
                    // joints overlap so the boxes make one surface; the outer ends are already run on by the radius
                    segs.Add(new Seg
                    {
                        A = a, B = b, Dir = dir, Right = right, Len = len, Left = left, RightRoom = rightRoom,
                        ExtraA = k > 1 ? WalkPatchPolicy.JointOverlap : 0f, ExtraB = k < keep.Count - 1 ? WalkPatchPolicy.JointOverlap : 0f
                    });
                }
            }
            if (segs.Count == 0) { Note(WalkPatchPolicy.NoHole); NoteEdge(e, WalkPatchPolicy.NoHole, cracks.Count); return false; }
            // RC262: a narrow lane gets a smaller patch radius (crossings proved the body fits); refused only below 0.1 m
            float radius = WalkPatchPolicy.FitRadius(usual, width);
            if (float.IsNaN(radius)) { Note(WalkPatchPolicy.Narrow); LogRefused(e, WalkPatchPolicy.Narrow, minLeft, minRight, usual); return false; }
            if (radius < usual - 1e-4f) Narrowed++;
            float narrowest = float.PositiveInfinity;
            var boxMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            var boxMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            foreach (Seg g in segs)
            {
                float walkable = WalkPatchPolicy.Walkable(g.Left, g.RightRoom, radius);
                if (float.IsNaN(walkable)) { Note(WalkPatchPolicy.Narrow); Sources.Clear(); LogRefused(e, WalkPatchPolicy.Narrow, g.Left, g.RightRoom, radius); return false; }
                narrowest = Mathf.Min(narrowest, walkable);
                Vector3 up = Vector3.Cross(g.Dir, g.Right).normalized;
                Quaternion rot = Quaternion.LookRotation(g.Dir, up);
                Vector3 mid = (g.A + g.B) * 0.5f + g.Dir * ((g.ExtraB - g.ExtraA) * 0.5f) + g.Right * ((g.RightRoom - g.Left) * 0.5f) - up * (WalkPatchPolicy.BoxThickness * 0.5f);
                var size = new Vector3(g.Left + g.RightRoom, WalkPatchPolicy.BoxThickness, g.Len + g.ExtraA + g.ExtraB);
                Sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = size,
                    transform = Matrix4x4.TRS(mid, rot, Vector3.one),
                    area = 0
                });
                Vector3 half = new Vector3(size.x * 0.5f + 0.5f, size.y + 0.5f, size.z * 0.5f + 0.5f);
                float reach = half.magnitude;
                boxMin = Vector3.Min(boxMin, mid - Vector3.one * reach);
                boxMax = Vector3.Max(boxMax, mid + Vector3.one * reach);
            }
            float slope = WalkPatchPolicy.BuildSlope(steepest, settings.agentSlope);
            if (float.IsNaN(slope)) { Note(WalkPatchPolicy.Steep); Sources.Clear(); NoteEdge(e, WalkPatchPolicy.Steep, cracks.Count); return false; }
            float bakedRadius = settings.agentRadius, bakedSlope = settings.agentSlope;
            settings.agentRadius = radius;
            settings.agentSlope = slope;
            settings.overrideVoxelSize = true;
            settings.voxelSize = WalkPatchPolicy.Voxel(radius);
            settings.overrideTileSize = true;
            settings.tileSize = 128;
            settings.minRegionArea = 0f;
            var bounds = new Bounds((boxMin + boxMax) * 0.5f, boxMax - boxMin);
            if (settingsNote == null)
                settingsNote = "baked radius " + bakedRadius.ToString("0.###") + " slope " + bakedSlope.ToString("0.#") + " climb " + settings.agentClimb.ToString("0.##") +
                               " height " + settings.agentHeight.ToString("0.##") + "; patch radius " + usual.ToString("0.###") + " voxel " + WalkPatchPolicy.Voxel(usual).ToString("0.###");
            string[] report = null;
            try { report = settings.ValidationReport(bounds); } catch { }
            var patch = new Patch { Edge = e, Entry = e.StagingIn, Exit = e.SettleOut };
            string failure = null;
            try
            {
                NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, Sources, bounds, Vector3.zero, Quaternion.identity);
                if (data == null) failure = "buildNull";
                else
                {
                    patch.Data = NavMesh.AddNavMeshData(data);
                    if (!patch.Data.valid) failure = "addInvalid";
                }
            }
            catch (Exception ex) { failure = "build:" + ex.GetType().Name; }
            Sources.Clear();
            float seamWidth = WalkPatchPolicy.SeamWidth(narrowest);
            if (failure == null)
                foreach (WalkHole h in holes)
                {
                    failure = AddSeam(patch, line, arc, laneLength, h, true, seamWidth) ?? AddSeam(patch, line, arc, laneLength, h, false, seamWidth);
                    if (failure != null) break;
                }
            // RC262: cracks outside the holes get a bridge of their own
            int bridges = 0;
            if (failure == null)
                foreach (int c in cracks)
                {
                    if (WalkPatchPolicy.CrackInHole(c, WalkPatchPolicy.SampleStep, holes)) continue;
                    failure = AddBridge(patch, line, arc, onMesh, joined, at, c, bakedRadius, ground, body, out _);
                    if (failure != null) break;
                    bridges++;
                }
            bool holesOn = failure == null, forward = false, back = false;
            float lengthForward = float.NaN, lengthBack = float.NaN;
            if (failure == null)
            {
                foreach (WalkHole h in holes)
                    if (!Near(PrivateLinkPublisher.U(WalkPatchPolicy.At(line, arc, h.Middle)), WalkPatchPolicy.CheckPlanar, WalkPatchPolicy.CheckVertical)) holesOn = false;
                PlainBothWays(e, laneLength, out lengthForward, out lengthBack);
                forward = WalkPatchPolicy.PathAccepted(!float.IsNaN(lengthForward), lengthForward, laneLength);
                back = WalkPatchPolicy.PathAccepted(!float.IsNaN(lengthBack), lengthBack, laneLength);
                failure = WalkPatchPolicy.Check(holesOn, forward, back);
            }
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            buildMs += ms;
            if (ms > maxBuildMs) maxBuildMs = ms;
            var holeList = new List<object>(holes.Count);
            foreach (WalkHole h in holes) holeList.Add(new[] { Round(h.From), Round(h.To) });
            if (failure != null)
            {
                Remove(patch);
                Failed++;
                Note("check:" + failure);
                V2Log.Event("v2.navPatch", null, new
                {
                    edgeId = e.Id, result = "failed", failure, lane = Round(laneLength), holes = holeList, cracks = CrackList(cracks), radius = Round(radius),
                    steepest = Round(steepest), slope = Round(slope), walkable = Round(narrowest), forward = Round(lengthForward), back = Round(lengthBack),
                    ms = Math.Round(ms, 2), report = report != null && report.Length > 0 ? report : null
                });
                return false;
            }
            Patches.Add(patch);
            Built++;
            Bridges += bridges;
            reason = WalkPatchPolicy.PatchedReason;
            e.ReasonDetail = "NavMesh patch over " + holes.Count + " hole(s)" + (bridges > 0 ? " and " + bridges + " crack(s)" : "") + ", walkable " + narrowest.ToString("0.00") + " m";
            V2Log.Event("v2.navPatch", null, new
            {
                edgeId = e.Id, result = "built", lane = Round(laneLength), holes = holeList, cracks = CrackList(cracks), bridges, radius = Round(radius),
                steepest = Round(steepest), slope = Round(slope), walkable = Round(narrowest), seams = patch.Seams.Count, seamWidth = Round(seamWidth),
                forward = Round(lengthForward), back = Round(lengthBack), ms = Math.Round(ms, 2), staging = Vec(e.StagingIn), settle = Vec(e.SettleOut),
                report = report != null && report.Length > 0 ? report : null
            });
            return true;
        }

        /// <summary>
        /// RC262: a lane the NavMesh covers everywhere but at cracks (sides on the NavMesh, no way between them): each crack
        /// gets a short two-way Walkable link (a bridge), then the same check as a patch (the plain way runs both ways).
        /// </summary>
        private static bool Bridge(TraversalEdge e, List<V3> line, float[] arc, float laneLength, List<bool> onMesh, List<bool> joined,
                                   List<Vector3> at, List<int> cracks, out string reason)
        {
            reason = null;
            long t0 = Stopwatch.GetTimestamp();
            float bakedRadius = float.NaN;
            try { bakedRadius = NavMesh.GetSettingsByID(0).agentRadius; } catch { }
            int ground = LegChainPolicy.GapMasks(LayersMaskController.HighPolyWithTerrainMask, LayersMaskController.PlayerStaticCollisionsMask, out int body);
            var patch = new Patch { Edge = e, Entry = e.StagingIn, Exit = e.SettleOut };
            string failure = null;
            var widths = new List<double>(cracks.Count);
            foreach (int c in cracks)
            {
                failure = AddBridge(patch, line, arc, onMesh, joined, at, c, bakedRadius, ground, body, out float w);
                if (failure != null) break;
                widths.Add(Round(w));
            }
            float forward = float.NaN, back = float.NaN;
            if (failure == null)
            {
                PlainBothWays(e, laneLength, out forward, out back);
                failure = WalkPatchPolicy.Check(true, WalkPatchPolicy.PathAccepted(!float.IsNaN(forward), forward, laneLength),
                                                WalkPatchPolicy.PathAccepted(!float.IsNaN(back), back, laneLength));
            }
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            buildMs += ms;
            if (ms > maxBuildMs) maxBuildMs = ms;
            if (failure != null)
            {
                Remove(patch);
                Failed++;
                Note("bridge:" + failure);
                V2Log.Event("v2.navPatch", null, new
                {
                    edgeId = e.Id, result = "failed", kind = "bridge", failure, lane = Round(laneLength), cracks = CrackList(cracks), widths,
                    forward = Round(forward), back = Round(back), ms = Math.Round(ms, 2)
                });
                return false;
            }
            Patches.Add(patch);
            Bridged++;
            Bridges += cracks.Count;
            reason = WalkPatchPolicy.PatchedReason;
            e.ReasonDetail = "NavMesh bridge over " + cracks.Count + " crack(s)";
            V2Log.Event("v2.navPatch", null, new
            {
                edgeId = e.Id, result = "bridged", lane = Round(laneLength), cracks = CrackList(cracks), widths, links = patch.Seams.Count,
                forward = Round(forward), back = Round(back), ms = Math.Round(ms, 2), staging = Vec(e.StagingIn), settle = Vec(e.SettleOut)
            });
            return true;
        }

        /// <summary>Does a patch carry this walk crossing (either way)? Steps and demonstrations over it are plain NavMesh.</summary>
        internal static bool Covers(EdgeClass cls, V3 entry, V3 exit)
        {
            if (cls != EdgeClass.Walk || Patches.Count == 0) return false;
            foreach (Patch p in Patches)
            {
                TraversalEdge e = p.Edge;
                if (Follow.TrailEdges.SamePlace(e.Class, e.Entry, e.Exit, cls, entry, exit)) return true;
                if (Follow.TrailEdges.SamePlace(e.Class, e.Exit, e.Entry, cls, entry, exit)) return true;
            }
            return false;
        }

        internal static void RemoveAll(string reason, bool log = true)
        {
            int n = Patches.Count;
            foreach (Patch p in Patches) Remove(p);
            Patches.Clear();
            Removed += n;
            if (log && n > 0) V2Log.Event("v2.navPatch", null, new { result = "removed", reason, removed = n });
        }

        internal static object Summary() => new
        {
            on = SwitchOn, patches = Patches.Count, built = Built, bridged = Bridged, bridges = Bridges, narrowed = Narrowed, notTried = NotTried.Count, doorsBeside = DoorsBeside, doorsCrossed = DoorsCrossed, obstacleLinks = ObstacleRefusals, sidesCapped = SidesCapped, covered = Covered, failed = Failed, removed = Removed,
            ms = Math.Round(buildMs, 1), maxMs = Math.Round(maxBuildMs, 1), settings = settingsNote, refused = new Dictionary<string, int>(Refusals)
        };

        // ---------------- pieces ----------------

        /// <summary>Staging, the recorded lane (entry .. exit), settle: points closer than 5 cm dropped.</summary>
        private static List<V3> LaneOf(TraversalEdge e)
        {
            var line = new List<V3>();
            void Add(V3 v)
            {
                if (float.IsNaN(v.X) || float.IsNaN(v.Y) || float.IsNaN(v.Z)) return;
                if (line.Count > 0 && WalkPatchPolicy.Dist(line[line.Count - 1], v) < 0.05f) return;
                line.Add(v);
            }
            Add(e.StagingIn);
            if (e.Lane != null) foreach (V3 v in e.Lane) Add(v);
            else { Add(e.Entry); Add(e.Exit); }
            Add(e.SettleOut);
            return line;
        }

        /// <summary>
        /// RC263: the lane passes through a doorway (WalkPatchPolicy.CrossesDoor). Doors near it that it only passes beside
        /// are logged (v2.navPatch result doorBeside) and do not keep it off the NavMesh.
        /// </summary>
        private static bool DoorOnLane(TraversalEdge e, List<V3> line)
        {
            var seen = new HashSet<string>();
            bool crossed = false;
            for (int i = 1; i < line.Count; i++)
                foreach (var d in global::BotTraversal.CoreV2.Agent.DoorLinkIndex.NearLane(PrivateLinkPublisher.U(line[i - 1]), PrivateLinkPublisher.U(line[i]), WalkPatchPolicy.DoorNearMetres))
                {
                    string key = (d.Id ?? "?") + (d.Crosses ? "+" : "-");
                    if (!seen.Add(key)) continue;
                    if (d.Crosses) { crossed = true; DoorsCrossed++; } else DoorsBeside++;
                    V2Log.Event("v2.navPatch", null, new
                    {
                        edgeId = e?.Id ?? -1, result = d.Crosses ? "doorCrossed" : "doorBeside", door = d.Id, segment = i, noLeaf = d.NoLeaf,
                        mid = Vec(V(d.Mid)), hinge = Vec(V(d.Hinge)), leafEnd = Vec(V(d.LeafEnd))
                    });
                }
            return crossed;
        }

        /// <summary>
        /// RC268 (WalkPatchPolicy.SharesObstacle): a proven vault or jump (published, or still to be published) runs where
        /// this walk lane runs - the lane crosses an obstacle and stays a link. Logged as v2.navPatch result obstacleLink.
        /// </summary>
        private static bool ObstacleAt(TraversalEdge e)
        {
            List<TraversalEdge> all = global::BotTraversal.CoreV2.Host.CoreV2Host.ImportedEdges;
            if (all == null) return false;
            foreach (TraversalEdge o in all)
            {
                if (o == null || ReferenceEquals(o, e) || !WalkPatchPolicy.ObstacleClass(o.Class)) continue;
                if (!o.Publishable && !PrivateLinkPublisher.TryGetEdge(o.Id, out _)) continue;
                if (!WalkPatchPolicy.SharesObstacle(e.Entry, e.Exit, o.Entry, o.Exit)) continue;
                ObstacleRefusals++;
                V2Log.Event("v2.navPatch", null, new
                {
                    edgeId = e.Id, result = WalkPatchPolicy.Obstacle, obstacle = o.Id, kind = o.Kind.ToString(), cls = o.Class.ToString(),
                    entry = Vec(e.Entry), exit = Vec(e.Exit), obstacleEntry = Vec(o.Entry), obstacleExit = Vec(o.Exit)
                });
                return true;
            }
            return false;
        }

        private static bool OnMesh(Vector3 p, out Vector3 at)
        {
            bool hit = NavMesh.SamplePosition(p, out NavMeshHit h, WalkPatchPolicy.SampleRadius, NavMesh.AllAreas);
            at = hit ? h.position : p;
            return WalkPatchPolicy.OnMesh(hit, V(p), V(at));
        }

        /// <summary>RC262: two neighbouring samples on the NavMesh are joined (straight over it, or a plain way of at most 1 m; BT's link areas left out).</summary>
        private static bool JoinedAt(Vector3 a, Vector3 b)
        {
            int areas = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            if (!NavMesh.Raycast(a, b, out NavMeshHit _, areas)) return WalkPatchPolicy.Joined(true, false, float.NaN);
            float len = PlainLength(a, b, areas);
            return WalkPatchPolicy.Joined(false, !float.IsNaN(len), len);
        }

        /// <summary>
        /// RC262: a bridge over one crack - a two-way Walkable link between the NavMesh points of the samples up to 0.3 m on
        /// each side (WalkPatchPolicy.BridgeEnds), as wide as the room at the crack allows (a point link when it is narrow).
        /// </summary>
        private static string AddBridge(Patch patch, List<V3> line, float[] arc, List<bool> onMesh, List<bool> joined, List<Vector3> at,
                                        int crack, float bakedRadius, int ground, int body, out float width)
        {
            width = 0f;
            WalkPatchPolicy.BridgeEnds(onMesh, joined, crack, out int from, out int to);
            Vector3 a = at[from], b = at[to];
            if (Vector3.Distance(a, b) < 0.05f) return "bridgeShort";
            float s = (crack - 0.5f) * WalkPatchPolicy.SampleStep;
            Vector3 p = PrivateLinkPublisher.U(WalkPatchPolicy.At(line, arc, s));
            Vector3 dir = b - a;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude > 1e-6f)
            {
                right.Normalize();
                width = WalkPatchPolicy.SeamWidth(WalkPatchPolicy.Walkable(Side(p, -right, ground, body), Side(p, right, ground, body), WalkPatchPolicy.PatchRadius(bakedRadius)));
            }
            NavMeshLinkInstance link = PrivateLinkPublisher.AddSeam(new NavMeshLinkData
            {
                startPosition = a,
                endPosition = b,
                width = width,
                costModifier = -1f,
                bidirectional = true,
                area = 0,
                agentTypeID = 0
            });
            if (!link.valid) return "bridgeInvalid";
            patch.Seams.Add(link);
            return null;
        }

        private static List<double> CrackList(List<int> cracks)
        {
            var list = new List<double>(cracks.Count);
            foreach (int c in cracks) list.Add(Round((c - 0.5f) * WalkPatchPolicy.SampleStep));
            return list;
        }

        private static bool Near(Vector3 p, float planar, float vertical)
        {
            if (!NavMesh.SamplePosition(p, out NavMeshHit h, Mathf.Max(planar, vertical) + 0.1f, NavMesh.AllAreas)) return false;
            Vector3 d = h.position - p;
            return new Vector2(d.x, d.z).magnitude <= planar && Mathf.Abs(d.y) <= vertical;
        }

        /// <summary>How far the side is free at a lane point: ground near the lane's height, no wall (WalkPatchPolicy.SideRoom).</summary>
        private static float Side(Vector3 p, Vector3 side, int groundMask, int bodyMask)
        {
            float wall = float.NaN;
            foreach (float h in new[] { 0.35f, 0.9f })
                if (Physics.Raycast(p + Vector3.up * h, side, out RaycastHit w, WalkPatchPolicy.MaxSide + 0.1f, bodyMask, QueryTriggerInteraction.Ignore))
                    wall = float.IsNaN(wall) ? w.distance : Mathf.Min(wall, w.distance);
            int steps = Mathf.RoundToInt(WalkPatchPolicy.MaxSide / WalkPatchPolicy.SideStep);
            var ok = new List<bool>(steps);
            for (int k = 1; k <= steps; k++)
            {
                Vector3 at = p + side * (k * WalkPatchPolicy.SideStep);
                bool hit = Physics.Raycast(at + Vector3.up * WalkPatchPolicy.SideGroundUp, Vector3.down, out RaycastHit g,
                                           WalkPatchPolicy.SideGroundUp + WalkPatchPolicy.SideGroundDown, groundMask, QueryTriggerInteraction.Ignore);
                bool good = WalkPatchPolicy.SideGround(hit, hit ? g.point.y : 0f, p.y);
                ok.Add(good);
                if (!good) break;
            }
            float room = WalkPatchPolicy.SideRoom(wall, ok, WalkPatchPolicy.SideStep);
            float proven = WalkPatchPolicy.ProvenRoom(room);   // RC268: no wider than the line the crossings walked
            if (proven < room) SidesCapped++;
            return proven;
        }

        private static string AddSeam(Patch patch, List<V3> line, float[] arc, float laneLength, WalkHole h, bool start, float width)
        {
            WalkPatchPolicy.Seam(h, start, laneLength, out float outside, out float inside);
            Vector3 o = PrivateLinkPublisher.U(WalkPatchPolicy.At(line, arc, outside));
            Vector3 i = PrivateLinkPublisher.U(WalkPatchPolicy.At(line, arc, inside));
            if (NavMesh.SamplePosition(o, out NavMeshHit oh, WalkPatchPolicy.SampleRadius, NavMesh.AllAreas)) o = oh.position;
            else return start ? "seamStartOff" : "seamEndOff";
            if (NavMesh.SamplePosition(i, out NavMeshHit ih, WalkPatchPolicy.SampleRadius, NavMesh.AllAreas)) i = ih.position;
            else return start ? "seamStartInsideOff" : "seamEndInsideOff";
            NavMeshLinkInstance link = PrivateLinkPublisher.AddSeam(new NavMeshLinkData
            {
                startPosition = o,
                endPosition = i,
                width = width,
                costModifier = -1f,
                bidirectional = true,
                area = 0,
                agentTypeID = 0
            });
            if (!link.valid) return start ? "seamStartInvalid" : "seamEndInvalid";
            patch.Seams.Add(link);
            return null;
        }

        /// <summary>An unscoped plain path staging -> settle and back (BT's own link areas stay stripped).</summary>
        private static bool PlainBothWays(TraversalEdge e, float laneLength, out float forward, out float back)
        {
            Vector3 a = PrivateLinkPublisher.U(e.StagingIn), b = PrivateLinkPublisher.U(e.SettleOut);
            forward = PlainLength(a, b);
            back = PlainLength(b, a);
            return WalkPatchPolicy.PathAccepted(!float.IsNaN(forward), forward, laneLength) && WalkPatchPolicy.PathAccepted(!float.IsNaN(back), back, laneLength);
        }

        private static float PlainLength(Vector3 a, Vector3 b) => PlainLength(a, b, NavMesh.AllAreas);

        private static float PlainLength(Vector3 a, Vector3 b, int areas)
        {
            if (!NavMesh.CalculatePath(a, b, areas, CheckPath) || CheckPath.status != NavMeshPathStatus.PathComplete) return float.NaN;
            Vector3[] c = CheckPath.corners;
            float total = 0f;
            for (int k = 1; k < c.Length; k++) total += Vector3.Distance(c[k - 1], c[k]);
            return total;
        }

        private static void Remove(Patch p)
        {
            foreach (NavMeshLinkInstance s in p.Seams) PrivateLinkPublisher.RemoveSeam(s);
            p.Seams.Clear();
            try { if (p.Data.valid) NavMesh.RemoveNavMeshData(p.Data); } catch { }
        }

        private static void Note(string why)
        {
            Refusals.TryGetValue(why, out int n);
            Refusals[why] = n + 1;
        }

        /// <summary>RC262: a walk link not tried as a patch, with the reason (only walk links; logged in v2.navPatch at publish).</summary>
        private static void NoteEdge(TraversalEdge e, string why, int cracks)
        {
            if (e == null || e.Class != EdgeClass.Walk || NotTried.Count >= 64) return;
            NotTried.Add(new { edgeId = e.Id, why, cracks });
            V2Log.Event("v2.navPatch", null, new { edgeId = e.Id, result = "notTried", why, cracks });
        }

        private static void LogRefused(TraversalEdge e, string why, float left, float right, float radius)
            => V2Log.Event("v2.navPatch", null, new { edgeId = e.Id, result = "refused", why, left = Round(left), right = Round(right), radius = Round(radius) });

        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);
        private static double Round(float v) => float.IsNaN(v) || float.IsInfinity(v) ? -1 : Math.Round(v, 2);
        private static double[] Vec(V3 v) => new[] { Math.Round(v.X, 2), Math.Round(v.Y, 2), Math.Round(v.Z, 2) };
    }
}
