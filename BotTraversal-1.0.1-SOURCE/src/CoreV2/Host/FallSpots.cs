#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>RC220: a place where bot bodies left the NavMesh and fell out of the map.</summary>
    internal sealed class FallSpot
    {
        public int Id;
        public V3 Center;
        public float Radius;
        public int Exits;
        public int Raids;
        public readonly List<V3> Points = new List<V3>();
        public bool Refused;
        public string RefusedWhy;
        public string Release;
    }

    /// <summary>
    /// RC220: where to cut the NavMesh so that no route leads into a hole again (pure). A rescue back from outside the map only
    /// puts the body back; its route still leads to the same hole (raid 20261204-213040: four exits within 5 m, each avoided
    /// point by point and the next one taken). The exits within a few metres make one spot; the spot's disc - its exits plus a
    /// margin, kept clear of every link end - is cut out of the NavMesh, so every path query (whichever mod asks) goes round it.
    /// A cut that disconnects the NavMesh around it is undone and the spot is refused.
    /// </summary>
    internal static class FallSpotPolicy
    {
        internal const float MergePlanar = 5f;
        internal const float MergeDy = 2f;
        internal const float Margin = 1.25f;
        internal const float MinRadius = 1.5f;
        internal const float MaxRadius = 4f;
        internal const float LinkEndClear = 0.75f;
        internal const float MinCarve = 1f;
        internal const float LinkEndDy = 2.5f;
        internal const int MaxPoints = 8;
        internal const int MaxSpots = 24;
        internal const int StartCarveExits = 2;   // a spot carved from the raid start once two exits confirmed it
        internal const float CarveHeight = 2.4f;
        internal const float RingExtra = 2f;
        internal const int RingPoints = 8;
        internal const float RingDy = 2f;
        internal const float VerifySeconds = 0.5f;
        internal const float StartFallbackSeconds = 30f;

        internal const string RefusedLinkEnd = "linkEnd";
        internal const string RefusedCutsOff = "cutsOff";

        // RC226: a cut whose surroundings could not be checked (no two points round it reached each other before it) is not
        // kept: a check of nothing passed every cut (raid 20261205-210429: "0 of 0 pairs", a 3.35 m cut kept). And the file
        // format went to 2 with the moved-not-fallen rule (OutOfMapPolicy.Jumped): spots of an older file may come from bodies
        // someone moved out of the map, so they are dropped when the file is read, and the file is written again without them.
        internal const string RefusedUnchecked = "unchecked";
        internal const int Format = 2;

        /// <summary>RC226: a cut can be checked when at least one pair of points round it reached each other before it.</summary>
        internal static bool Checkable(bool[] before)
        {
            if (before == null) return false;
            foreach (bool b in before) if (b) return true;
            return false;
        }

        /// <summary>RC226: a file older than <see cref="Format"/> (or without one) is not trusted.</summary>
        internal static bool Current(double format) => !double.IsNaN(format) && format >= Format;

        internal static float Planar(V3 a, V3 b) { float x = a.X - b.X, z = a.Z - b.Z; return (float)Math.Sqrt(x * x + z * z); }

        /// <summary>The spot an exit belongs to: the nearest within <see cref="MergePlanar"/> and <see cref="MergeDy"/>, or -1.</summary>
        internal static int Find(IList<FallSpot> spots, V3 p)
        {
            int best = -1; float bestD = float.MaxValue;
            if (spots == null) return -1;
            for (int i = 0; i < spots.Count; i++)
            {
                FallSpot s = spots[i];
                float d = Planar(s.Center, p);
                if (d <= MergePlanar && Math.Abs(s.Center.Y - p.Y) <= MergeDy && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }

        /// <summary>Adds an exit: the last <see cref="MaxPoints"/> exits are kept, the centre is their mean, the radius covers them.</summary>
        internal static void Add(FallSpot s, V3 p)
        {
            s.Points.Add(p);
            while (s.Points.Count > MaxPoints) s.Points.RemoveAt(0);
            s.Exits++;
            Recompute(s);
        }

        internal static void Recompute(FallSpot s)
        {
            if (s.Points.Count == 0) { s.Radius = MinRadius; return; }
            float x = 0f, y = 0f, z = 0f;
            foreach (V3 p in s.Points) { x += p.X; y += p.Y; z += p.Z; }
            int n = s.Points.Count;
            s.Center = new V3(x / n, y / n, z / n);
            s.Radius = RadiusFor(s.Center, s.Points);
        }

        internal static float RadiusFor(V3 center, IList<V3> points)
        {
            float far = 0f;
            if (points != null) foreach (V3 p in points) far = Math.Max(far, Planar(center, p));
            return Math.Max(MinRadius, Math.Min(MaxRadius, far + Margin));
        }

        /// <summary>The radius kept <see cref="LinkEndClear"/> away from the nearest link end (NaN or infinity: none near).</summary>
        internal static float Cleared(float radius, float nearestLinkEnd)
            => float.IsNaN(nearestLinkEnd) || float.IsInfinity(nearestLinkEnd) ? radius : Math.Min(radius, nearestLinkEnd - LinkEndClear);

        internal static bool Carvable(float cleared) => cleared >= MinCarve;

        /// <summary>A spot is cut at the raid start once confirmed by <see cref="StartCarveExits"/> exits and never refused.</summary>
        internal static bool CarveAtStart(FallSpot s) => s != null && !s.Refused && s.Exits >= StartCarveExits;

        /// <summary>A cut disconnects the NavMesh around it when a pair of points that reached each other before no longer does.</summary>
        internal static bool CutsOff(bool[] before, bool[] after)
        {
            if (before == null || after == null) return false;
            int n = Math.Min(before.Length, after.Length);
            for (int i = 0; i < n; i++) if (before[i] && !after[i]) return true;
            return false;
        }

        internal static bool Full(int count) => count >= MaxSpots;

        // ---- the file (Data/CoreV2/{map}.fallspots.json) ----

        internal static List<FallSpot> Parse(string json) => Parse(json, out _);

        /// <summary>The spots of a file; <paramref name="stale"/>: the spots of an older format, dropped (RC226).</summary>
        internal static List<FallSpot> Parse(string json, out int stale)
        {
            var list = new List<FallSpot>();
            stale = 0;
            if (string.IsNullOrEmpty(json)) return list;
            object root = MiniJson.Parse(json);
            List<object> items = MiniJson.Arr(root, "Spots");
            if (items == null) return list;
            if (!Current(MiniJson.Num(root, "Format")))
            {
                foreach (object o in items) if (o is Dictionary<string, object>) stale++;
                return list;
            }
            foreach (object o in items)
            {
                if (!(o is Dictionary<string, object>)) continue;
                var s = new FallSpot
                {
                    Id = (int)Num(o, "Id", list.Count + 1), Exits = (int)Num(o, "Exits", 0), Raids = (int)Num(o, "Raids", 0),
                    Refused = MiniJson.Bool(o, "Refused"), RefusedWhy = MiniJson.Str(o, "RefusedWhy"), Release = MiniJson.Str(o, "Release")
                };
                List<object> pts = MiniJson.Arr(o, "Points");
                if (pts != null)
                    foreach (object q in pts)
                        if (q is List<object> a && a.Count >= 3 && a[0] is double px && a[1] is double py && a[2] is double pz && Finite(px) && Finite(py) && Finite(pz))
                            s.Points.Add(new V3((float)px, (float)py, (float)pz));
                if (s.Points.Count == 0 || s.Exits <= 0) continue;
                while (s.Points.Count > MaxPoints) s.Points.RemoveAt(0);
                Recompute(s);
                list.Add(s);
                if (list.Count >= MaxSpots) break;
            }
            return list;
        }

        internal static string ToJson(string map, string release, IList<FallSpot> spots)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(Format).Append(",\n  \"Map\": ").Append(MiniJson.Write(map ?? string.Empty))
              .Append(",\n  \"Release\": ").Append(MiniJson.Write(release ?? string.Empty))
              .Append(",\n  \"Note\": \"RC220 fall spots: where bot bodies left the NavMesh and fell out of the map. Cut out of the NavMesh at the raid start once two exits confirm a spot; a spot whose cut disconnected the NavMesh around it, or could not be checked, is refused. Format 2 (RC226): bodies someone moved out of the map are not falls.\"")
              .Append(",\n  \"Spots\": [");
            for (int i = 0; i < (spots?.Count ?? 0); i++)
            {
                FallSpot s = spots[i];
                var pts = new List<object>();
                foreach (V3 p in s.Points) pts.Add(new List<object> { R(p.X), R(p.Y), R(p.Z) });
                var d = new Dictionary<string, object>
                {
                    ["Id"] = s.Id, ["Center"] = new List<object> { R(s.Center.X), R(s.Center.Y), R(s.Center.Z) }, ["Radius"] = R(s.Radius),
                    ["Exits"] = s.Exits, ["Raids"] = s.Raids, ["Refused"] = s.Refused, ["RefusedWhy"] = s.RefusedWhy, ["Release"] = s.Release, ["Points"] = pts
                };
                sb.Append(i == 0 ? "\n    " : ",\n    ").Append(MiniJson.Write(d));
            }
            sb.Append(spots != null && spots.Count > 0 ? "\n  ]\n}\n" : "]\n}\n");
            return sb.ToString();
        }

        private static double R(float v) => Math.Round(v, 3);
        private static double Num(object o, string key, double fallback) { double d = MiniJson.Num(o, key, fallback); return double.IsNaN(d) ? fallback : d; }
        private static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
    }

    /// <summary>
    /// RC220: the fall spots of this map. An exit reported by the out-of-map rescue joins a spot (or starts one), the spot is
    /// written to Data/CoreV2/{map}.fallspots.json at once and cut out of the NavMesh with a carving NavMeshObstacle (Unity's
    /// own NavMesh, so the path queries of the game and of every movement mod go round it). Before the cut the points around
    /// the spot are checked for reaching each other; half a second after it they are checked again, and a cut that broke a
    /// connection is undone and the spot refused. Spots confirmed by two exits are cut at the next raid's start, after the
    /// NavMesh was read and the links validated (the NavMesh fingerprint is taken before any cut).
    /// </summary>
    internal static class FallSpots
    {
        private sealed class Cut
        {
            public FallSpot Spot;
            public GameObject Go;
            public float Radius;
            public float VerifyAt = float.NaN;
            public Vector3[] Ring;
            public bool[] Before;
            public string Origin;
        }

        internal const string Suffix = ".fallspots.json";
        private static readonly List<FallSpot> Spots = new List<FallSpot>();
        private static readonly Dictionary<int, Cut> Cuts = new Dictionary<int, Cut>();
        private static readonly HashSet<int> ThisRaid = new HashSet<int>();
        private static readonly List<TraversalEdge> EdgeScratch = new List<TraversalEdge>();
        private static readonly NavMeshPath PathScratch = new NavMeshPath();
        private static string map;
        private static bool loaded, startDone;
        private static float raidStartAt;
        internal static int Loaded, ExitsSeen, NewSpots, Carves, StartCarves, Recarves, Verified, Undone, RefusedLinkEnd, FullRefusals, Writes, WriteErrors, Errors;
        internal static int Stale, Unchecked;   // RC226

        internal static string PathFor(string mapId) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, "CoreV2", mapId + Suffix);

        /// <summary>At the raid start (Core v2 on or off): forget the last raid's cuts, read this map's spots.</summary>
        internal static void RaidStarted(string mapId)
        {
            ResetRaid();
            map = mapId;
            raidStartAt = Time.time;
            if (string.IsNullOrEmpty(mapId) || BotTraversalPlugin.DataRoot == null) return;
            try
            {
                string path = PathFor(mapId);
                int stale = 0;
                if (File.Exists(path)) Spots.AddRange(FallSpotPolicy.Parse(File.ReadAllText(path), out stale));
                for (int i = 0; i < Spots.Count; i++) Spots[i].Id = i + 1;
                Loaded = Spots.Count;
                loaded = true;
                if (stale > 0)
                {
                    // RC226: an older file may hold spots of bodies someone moved out of the map; it is written again without them
                    Stale = stale;
                    V2Log.Info("[BT] RC226 fall spots of an older file dropped: " + stale + " (they may come from bodies moved out of the map, not falls)");
                    V2Log.Event("v2.fallSpot.store", null, new { map = mapId, action = "staleDropped", stale });
                    Save();
                }
                int carve = 0; foreach (FallSpot s in Spots) if (FallSpotPolicy.CarveAtStart(s)) carve++;
                V2Log.Event("v2.fallSpot.store", null, new { map = mapId, action = "read", spots = Spots.Count, toCarve = carve });
            }
            catch (Exception e)
            {
                Errors++;
                V2Log.Event("v2.fallSpot.store", null, new { map = mapId, action = "readFailed", error = e.GetType().Name + ": " + e.Message });
                Spots.Clear();
                loaded = false;   // a file that cannot be read is never written over
            }
        }

        /// <summary>Every frame: the start cuts once the NavMesh was read, the checks after each cut.</summary>
        internal static void Tick(float now)
        {
            if (!loaded) return;
            try
            {
                if (!startDone && (CoreV2Host.NavMeshValidated || now - raidStartAt >= FallSpotPolicy.StartFallbackSeconds && RaidLifecycle.GameStarted()))
                {
                    startDone = true;
                    foreach (FallSpot s in Spots) if (FallSpotPolicy.CarveAtStart(s)) { if (Carve(s, now, "raidStart")) StartCarves++; }
                }
                if (Cuts.Count == 0) return;
                foreach (Cut c in Cuts.Values)
                    if (!float.IsNaN(c.VerifyAt) && now >= c.VerifyAt) { c.VerifyAt = float.NaN; Verify(c); }
                if (pendingUndo.Count > 0)
                {
                    foreach (int id in pendingUndo) Cuts.Remove(id);
                    pendingUndo.Clear();
                    Save();
                }
            }
            catch (Exception e) { if (Errors++ < 3) V2Log.Warning("[BT] RC220 fall spots: " + e.Message); }
        }

        private static readonly List<int> pendingUndo = new List<int>();

        /// <summary>The out-of-map rescue found where a body left the NavMesh: the spot grows (or starts) and is cut.</summary>
        internal static void NoteExit(BotOwner bot, Vector3 exit, string why)
        {
            if (!loaded) return;
            try
            {
                ExitsSeen++;
                V3 p = new V3(exit.x, exit.y, exit.z);
                int i = FallSpotPolicy.Find(Spots, p);
                bool isNew = i < 0;
                if (isNew)
                {
                    if (FallSpotPolicy.Full(Spots.Count)) { FullRefusals++; V2Log.Event("v2.fallSpot.full", bot, new { at = V(exit), spots = Spots.Count }); return; }
                    Spots.Add(new FallSpot { Id = Spots.Count + 1, Release = DiagnosticsSession.ReleaseMarker });
                    i = Spots.Count - 1;
                    NewSpots++;
                }
                FallSpot s = Spots[i];
                FallSpotPolicy.Add(s, p);
                s.Release = DiagnosticsSession.ReleaseMarker;
                if (ThisRaid.Add(s.Id)) s.Raids++;
                V2Log.Event("v2.fallSpot.exit", bot, new { spot = s.Id, isNew, why, exit = V(exit), exits = s.Exits, raids = s.Raids, radius = Math.Round(s.Radius, 2), refused = s.Refused });
                Save();
                if (!s.Refused) { if (Carve(s, Time.time, isNew ? "live" : "grown") && !isNew) Recarves++; }
            }
            catch (Exception e) { if (Errors++ < 3) V2Log.Warning("[BT] RC220 fall spot: " + e.Message); }
        }

        private static bool Carve(FallSpot s, float now, string origin)
        {
            Vector3 c = new Vector3(s.Center.X, s.Center.Y, s.Center.Z);
            float cleared = FallSpotPolicy.Cleared(s.Radius, NearestLinkEnd(c));
            if (!FallSpotPolicy.Carvable(cleared))
            {
                RefusedLinkEnd++;
                V2Log.Event("v2.fallSpot.refused", null, new { spot = s.Id, why = FallSpotPolicy.RefusedLinkEnd, radius = Math.Round(s.Radius, 2), cleared = Math.Round(cleared, 2), origin });
                return false;   // not refused for good: the links may differ next raid
            }
            if (Cuts.TryGetValue(s.Id, out Cut old) && old.Go != null) UnityEngine.Object.Destroy(old.Go);
            Vector3[] ring = Ring(c, cleared);
            bool[] before = Pairs(ring);
            var go = new GameObject("BotTraversal.FallSpot." + s.Id);
            go.transform.position = c;
            NavMeshObstacle ob = go.AddComponent<NavMeshObstacle>();
            ob.shape = NavMeshObstacleShape.Capsule;
            ob.radius = cleared;
            ob.height = FallSpotPolicy.CarveHeight;
            ob.center = Vector3.zero;
            ob.carveOnlyStationary = false;
            ob.carving = true;
            Cuts[s.Id] = new Cut { Spot = s, Go = go, Radius = cleared, VerifyAt = now + FallSpotPolicy.VerifySeconds, Ring = ring, Before = before, Origin = origin };
            Carves++;
            V2Log.Info("[BT] RC220 fall spot " + s.Id + " cut out of the NavMesh (" + origin + "): " + c.ToString("F1") + " radius " + cleared.ToString("F2", CultureInfo.InvariantCulture) + " m, " + s.Exits + " exit(s)");
            V2Log.Event("v2.fallSpot.carve", null, new { spot = s.Id, origin, at = V(c), radius = Math.Round(cleared, 2), wanted = Math.Round(s.Radius, 2), exits = s.Exits, ring = ring.Length, pairs = before.Length });
            return true;
        }

        private static void Verify(Cut c)
        {
            bool[] after = Pairs(c.Ring);
            bool cut = FallSpotPolicy.CutsOff(c.Before, after);
            bool notChecked = !FallSpotPolicy.Checkable(c.Before);   // RC226: a check of nothing is no check
            int was = 0, now = 0;
            foreach (bool b in c.Before) if (b) was++;
            foreach (bool b in after) if (b) now++;
            if (notChecked)
            {
                if (c.Go != null) UnityEngine.Object.Destroy(c.Go);
                c.Go = null;
                c.Spot.Refused = true; c.Spot.RefusedWhy = FallSpotPolicy.RefusedUnchecked;
                pendingUndo.Add(c.Spot.Id);
                Unchecked++;
                V2Log.Warning("[BT] RC226 fall spot " + c.Spot.Id + " cut undone: no two points round it reached each other before the cut, so it could not be checked; refused.");
            }
            else if (cut)
            {
                if (c.Go != null) UnityEngine.Object.Destroy(c.Go);
                c.Go = null;
                c.Spot.Refused = true; c.Spot.RefusedWhy = FallSpotPolicy.RefusedCutsOff;
                pendingUndo.Add(c.Spot.Id);
                Undone++;
                V2Log.Warning("[BT] RC220 fall spot " + c.Spot.Id + " cut undone: it disconnected the NavMesh around it (" + now + " of " + was + " pairs still reach each other); refused.");
            }
            else Verified++;
            V2Log.Event("v2.fallSpot.verified", null, new { spot = c.Spot.Id, origin = c.Origin, cutsOff = cut, notChecked, pairsBefore = was, pairsAfter = now, ring = c.Ring.Length });
        }

        private static Vector3[] Ring(Vector3 c, float radius)
        {
            var pts = new List<Vector3>(FallSpotPolicy.RingPoints);
            float r = radius + FallSpotPolicy.RingExtra;
            for (int k = 0; k < FallSpotPolicy.RingPoints; k++)
            {
                float a = k * (2f * Mathf.PI / FallSpotPolicy.RingPoints);
                Vector3 q = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if (NavMesh.SamplePosition(q, out NavMeshHit h, 1.5f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - c.y) <= FallSpotPolicy.RingDy) pts.Add(h.position);
            }
            return pts.ToArray();
        }

        private static bool[] Pairs(Vector3[] ring)
        {
            int n = ring.Length;
            var r = new bool[n * (n - 1) / 2];
            int k = 0;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    r[k++] = NavMesh.CalculatePath(ring[i], ring[j], NavMesh.AllAreas, PathScratch) && PathScratch.status == NavMeshPathStatus.PathComplete;
            return r;
        }

        private static float NearestLinkEnd(Vector3 c)
        {
            float best = float.PositiveInfinity;
            EdgeScratch.Clear();
            PrivateLinkPublisher.All(EdgeScratch);
            foreach (TraversalEdge e in EdgeScratch)
            {
                foreach (V3 end in new[] { e.StagingIn, e.SettleOut })
                {
                    if (Mathf.Abs(end.Y - c.y) > FallSpotPolicy.LinkEndDy) continue;
                    float dx = end.X - c.x, dz = end.Z - c.z;
                    best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
                }
            }
            return best;
        }

        private static void Save()
        {
            if (!loaded || string.IsNullOrEmpty(map) || BotTraversalPlugin.DataRoot == null) return;
            string path = PathFor(map), tmp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tmp, FallSpotPolicy.ToJson(map, DiagnosticsSession.ReleaseMarker, Spots));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                Writes++;
            }
            catch (Exception e)
            {
                if (WriteErrors++ < 3) V2Log.Event("v2.fallSpot.store", null, new { map, action = "writeFailed", error = e.GetType().Name + ": " + e.Message });
            }
        }

        internal static void ResetRaid()
        {
            foreach (Cut c in Cuts.Values) if (c.Go != null) { try { UnityEngine.Object.Destroy(c.Go); } catch { } }
            Cuts.Clear(); Spots.Clear(); ThisRaid.Clear(); pendingUndo.Clear();
            map = null; loaded = false; startDone = false;
            Loaded = ExitsSeen = NewSpots = Carves = StartCarves = Recarves = Verified = Undone = RefusedLinkEnd = FullRefusals = Writes = WriteErrors = Errors = 0;
            Stale = Unchecked = 0;   // RC226
        }

        internal static object Summary() => new
        {
            loaded = Loaded, spots = Spots.Count, cutNow = Cuts.Count, exits = ExitsSeen, newSpots = NewSpots, carves = Carves, startCarves = StartCarves,
            recarves = Recarves, verified = Verified, undone = Undone, refusedLinkEnd = RefusedLinkEnd, full = FullRefusals, writes = Writes, writeErrors = WriteErrors, errors = Errors
        };

        /// <summary>RC226: spots of an older file dropped, cuts undone because they could not be checked.</summary>
        internal static object Rc226Summary() => new { stale = Stale, notChecked = Unchecked, format = FallSpotPolicy.Format };

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
