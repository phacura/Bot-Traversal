#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EFT;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>RC269: a place where follower bodies walking on the NavMesh were inside something solid.</summary>
    internal sealed class ClipSpot
    {
        public int Id;
        public V3 Center;
        public float Radius;
        public int Passages;
        public int Raids;
        public readonly List<V3> Points = new List<V3>();
        public bool Refused;
        public string RefusedWhy;
        public string Release;
    }

    /// <summary>
    /// RC269: where the NavMesh runs through something a body cannot pass (pure). Raid 20261213-225856 (a large map, RC268):
    /// beside a small door with a threshold the NavMesh had a low strip that cut the doorway's corner 0.25 - 0.3 m below the
    /// threshold's top; followers walked it and went through the threshold, where the player stepped onto it. The strip on the
    /// threshold's top was NavMesh too (a follower that gave way stood on it and stepped across). A body is inside something
    /// when, standing on the NavMesh, a solid surface lies straight over its feet (<see cref="SinkMin"/> or more above them,
    /// under <see cref="RayFrom"/>) or its body is in a wall. Such passages close together make one spot; once
    /// <see cref="CutPassages"/> confirm it, a small disc is cut out of the NavMesh there - the NavMesh round it must still
    /// join up, and without a long detour, or the cut is undone and the spot refused. A spot the player walks over is
    /// walkable and refused.
    /// </summary>
    internal static class ClipSpotPolicy
    {
        internal const float SampleSeconds = 0.2f;
        internal const float RayFrom = 1.2f;
        internal const float SinkMin = 0.2f;
        internal const float WallProbe = 1.0f;
        internal const float WallProbeRadius = 0.1f;
        internal const float OnNavMeshDy = 0.25f;
        internal const float MovingSpeed = 0.3f;
        internal const float PassageSeconds = 2f;
        internal const float PassageMetres = 1.5f;
        internal const float MergePlanar = 0.6f;
        internal const float MergeDy = 0.6f;
        internal const int MaxPoints = 8;
        internal const int MaxSpots = 32;
        internal const int CutPassages = 3;
        internal const float MinObstacle = 0.05f;
        internal const float MaxObstacle = 0.35f;
        internal const float SpreadMargin = 0.05f;
        internal const float GrowStep = 0.05f;
        internal const float LinkEndClear = 0.2f;
        internal const float LinkEndDy = 2f;
        internal const float PlayerClear = 0.35f;
        internal const float PlayerDy = 0.4f;
        internal const float CarveHeight = 2.4f;
        internal const float RingExtra = 1.5f;
        internal const int RingPoints = 8;
        internal const float RingDy = 1.5f;
        internal const float VerifySeconds = 0.5f;
        internal const float StartFallbackSeconds = 30f;
        internal const float DetourFactor = 1.5f;
        internal const float DetourMetres = 3f;
        internal const float SaveSeconds = 5f;
        internal const int Format = 1;

        internal const string Sunk = "sunk";
        internal const string Wall = "wall";
        internal const string RefusedCutsOff = "cutsOff";
        internal const string RefusedDetour = "detour";
        internal const string RefusedUnchecked = "unchecked";
        internal const string RefusedPlayerWalks = "playerWalks";

        internal static float Planar(V3 a, V3 b) { float x = a.X - b.X, z = a.Z - b.Z; return (float)Math.Sqrt(x * x + z * z); }

        /// <summary>A surface straight over the feet at least <see cref="SinkMin"/> above them (and under the probe's start).</summary>
        internal static bool IsSunk(float feetY, float surfaceY)
            => !float.IsNaN(feetY) && !float.IsNaN(surfaceY) && surfaceY - feetY >= SinkMin && surfaceY - feetY <= RayFrom;

        /// <summary>The body stands on the NavMesh: its feet within <see cref="OnNavMeshDy"/> of the NavMesh under them.</summary>
        internal static bool OnNavMesh(float feetY, float navMeshY) => !float.IsNaN(navMeshY) && Math.Abs(feetY - navMeshY) <= OnNavMeshDy;

        /// <summary>The same body inside something again within <see cref="PassageSeconds"/> and <see cref="PassageMetres"/>: one passage.</summary>
        internal static bool SamePassage(float lastAt, V3 lastAtPos, float now, V3 pos)
            => !float.IsNaN(lastAt) && now - lastAt <= PassageSeconds && Planar(lastAtPos, pos) <= PassageMetres;

        /// <summary>The spot a passage belongs to: the nearest within <see cref="MergePlanar"/> and <see cref="MergeDy"/>, or -1.</summary>
        internal static int Find(IList<ClipSpot> spots, V3 p)
        {
            int best = -1; float bestD = float.MaxValue;
            if (spots == null) return -1;
            for (int i = 0; i < spots.Count; i++)
            {
                ClipSpot s = spots[i];
                float d = Planar(s.Center, p);
                if (d <= MergePlanar && Math.Abs(s.Center.Y - p.Y) <= MergeDy && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }

        /// <summary>Adds a passage: the last <see cref="MaxPoints"/> are kept, the centre is their mean, the radius covers them.</summary>
        internal static void Add(ClipSpot s, V3 p)
        {
            s.Points.Add(p);
            while (s.Points.Count > MaxPoints) s.Points.RemoveAt(0);
            s.Passages++;
            Recompute(s);
        }

        internal static void Recompute(ClipSpot s)
        {
            if (s.Points.Count == 0) { s.Radius = MinObstacle; return; }
            float x = 0f, y = 0f, z = 0f;
            foreach (V3 p in s.Points) { x += p.X; y += p.Y; z += p.Z; }
            int n = s.Points.Count;
            s.Center = new V3(x / n, y / n, z / n);
            s.Radius = ObstacleRadius(s.Center, s.Points);
        }

        /// <summary>The cut's own radius: the passages' spread plus <see cref="SpreadMargin"/>, from <see cref="MinObstacle"/> to <see cref="MaxObstacle"/>
        /// (the NavMesh is cut by that plus its agent radius).</summary>
        internal static float ObstacleRadius(V3 center, IList<V3> points)
        {
            float far = 0f;
            if (points != null) foreach (V3 p in points) far = Math.Max(far, Planar(center, p));
            return Math.Max(MinObstacle, Math.Min(MaxObstacle, far + SpreadMargin));
        }

        /// <summary>How far the NavMesh is cut round the centre: the obstacle plus the NavMesh's agent radius.</summary>
        internal static float HoleRadius(float obstacle, float agentRadius)
            => obstacle + (float.IsNaN(agentRadius) || agentRadius < 0f ? 0f : agentRadius);

        /// <summary>Cut once <see cref="CutPassages"/> passages confirm the spot, never when refused.</summary>
        internal static bool Cuttable(ClipSpot s) => s != null && !s.Refused && s.Passages >= CutPassages;

        /// <summary>A cut spot cut again when its radius grew by <see cref="GrowStep"/> or more.</summary>
        internal static bool Grown(float cutRadius, float radius) => radius - cutRadius >= GrowStep - 1e-4f;

        /// <summary>The hole keeps <see cref="LinkEndClear"/> away from the nearest link end (NaN or infinity: none near).</summary>
        internal static bool ClearOfLinkEnds(float hole, float nearestLinkEnd)
            => float.IsNaN(nearestLinkEnd) || float.IsInfinity(nearestLinkEnd) || nearestLinkEnd - hole >= LinkEndClear;

        /// <summary>The player stands where the spot is: walkable for real.</summary>
        internal static bool PlayerWalks(ClipSpot s, V3 player)
            => s != null && Planar(s.Center, player) <= Math.Max(PlayerClear, s.Radius) && Math.Abs(s.Center.Y - player.Y) <= PlayerDy;

        /// <summary>A pair that reached each other before the cut and now goes the long way: more than <see cref="DetourFactor"/> times and <see cref="DetourMetres"/>.</summary>
        internal static bool Detour(float before, float after)
            => !float.IsNaN(before) && !float.IsNaN(after) && after > before * DetourFactor + DetourMetres;

        /// <summary>The cut's check: null (kept), or why it is undone. Lengths are NaN where a pair did not reach.</summary>
        internal static string Check(float[] before, float[] after)
        {
            if (before == null) return RefusedUnchecked;
            bool any = false;
            foreach (float b in before) if (!float.IsNaN(b)) { any = true; break; }
            if (!any) return RefusedUnchecked;
            if (after == null) return RefusedCutsOff;
            int n = Math.Min(before.Length, after.Length);
            for (int i = 0; i < n; i++) if (!float.IsNaN(before[i]) && float.IsNaN(after[i])) return RefusedCutsOff;
            for (int i = 0; i < n; i++) if (Detour(before[i], after[i])) return RefusedDetour;
            return null;
        }

        internal static bool Full(int count) => count >= MaxSpots;

        // ---- the file (Data/CoreV2/{map}.clipspots.json) ----

        internal static List<ClipSpot> Parse(string json)
        {
            var list = new List<ClipSpot>();
            if (string.IsNullOrEmpty(json)) return list;
            object root = MiniJson.Parse(json);
            List<object> items = MiniJson.Arr(root, "Spots");
            if (items == null) return list;
            double format = MiniJson.Num(root, "Format");
            if (double.IsNaN(format) || format < Format) return list;
            foreach (object o in items)
            {
                if (!(o is Dictionary<string, object>)) continue;
                var s = new ClipSpot
                {
                    Id = (int)Num(o, "Id", list.Count + 1), Passages = (int)Num(o, "Passages", 0), Raids = (int)Num(o, "Raids", 0),
                    Refused = MiniJson.Bool(o, "Refused"), RefusedWhy = MiniJson.Str(o, "RefusedWhy"), Release = MiniJson.Str(o, "Release")
                };
                List<object> pts = MiniJson.Arr(o, "Points");
                if (pts != null)
                    foreach (object q in pts)
                        if (q is List<object> a && a.Count >= 3 && a[0] is double px && a[1] is double py && a[2] is double pz && Finite(px) && Finite(py) && Finite(pz))
                            s.Points.Add(new V3((float)px, (float)py, (float)pz));
                if (s.Points.Count == 0 || s.Passages <= 0) continue;
                while (s.Points.Count > MaxPoints) s.Points.RemoveAt(0);
                Recompute(s);
                list.Add(s);
                if (list.Count >= MaxSpots) break;
            }
            return list;
        }

        internal static string ToJson(string map, string release, IList<ClipSpot> spots)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(Format).Append(",\n  \"Map\": ").Append(MiniJson.Write(map ?? string.Empty))
              .Append(",\n  \"Release\": ").Append(MiniJson.Write(release ?? string.Empty))
              .Append(",\n  \"Note\": \"RC269 clip spots: where follower bodies walking on the NavMesh were inside something solid (a surface straight over the feet, or a wall). Cut out of the NavMesh once three passages confirm a spot; a cut that disconnected the NavMesh round it, sent it the long way or could not be checked is undone and the spot refused, and so is a spot the player walks over.\"")
              .Append(",\n  \"Spots\": [");
            for (int i = 0; i < (spots?.Count ?? 0); i++)
            {
                ClipSpot s = spots[i];
                var pts = new List<object>();
                foreach (V3 p in s.Points) pts.Add(new List<object> { R(p.X), R(p.Y), R(p.Z) });
                var d = new Dictionary<string, object>
                {
                    ["Id"] = s.Id, ["Center"] = new List<object> { R(s.Center.X), R(s.Center.Y), R(s.Center.Z) }, ["Radius"] = R(s.Radius),
                    ["Passages"] = s.Passages, ["Raids"] = s.Raids, ["Refused"] = s.Refused, ["RefusedWhy"] = s.RefusedWhy, ["Release"] = s.Release, ["Points"] = pts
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
    /// RC269: the clip spots of this map. Five times a second each follower walking on the NavMesh (not held by an agent, not
    /// in a vault or a door's interaction) is probed: a ray down from <see cref="ClipSpotPolicy.RayFrom"/> over its feet to
    /// <see cref="ClipSpotPolicy.SinkMin"/> over them, and a small sphere at <see cref="ClipSpotPolicy.WallProbe"/>, on the
    /// player's static collision layers; terrain, doors and other interactive objects and bodies do not count. A passage joins
    /// a spot (or starts one), the file Data/CoreV2/{map}.clipspots.json is written, and a confirmed spot is cut out of the
    /// NavMesh with a carving NavMeshObstacle - like a fall spot, the points round it are checked before and half a second
    /// after, and a cut that broke a connection or sent a pair the long way is undone and the spot refused. Confirmed spots
    /// are cut at the next raid's start once the NavMesh was read and the links validated.
    /// </summary>
    internal static class ClipSpots
    {
        private sealed class Cut
        {
            public ClipSpot Spot;
            public GameObject Go;
            public float Radius;
            public float VerifyAt = float.NaN;
            public Vector3[] Ring;
            public float[] Before;
            public string Origin;
        }

        private sealed class Body
        {
            public float LastAt = float.NaN;
            public V3 LastPos;
        }

        internal const string Suffix = ".clipspots.json";
        private static readonly List<ClipSpot> Spots = new List<ClipSpot>();
        private static readonly Dictionary<int, Cut> Cuts = new Dictionary<int, Cut>();
        private static readonly HashSet<int> ThisRaid = new HashSet<int>();
        private static readonly Dictionary<int, Body> Bodies = new Dictionary<int, Body>();
        private static readonly Dictionary<int, bool> Excluded = new Dictionary<int, bool>();
        private static readonly Collider[] Overlaps = new Collider[8];
        private static readonly List<TraversalEdge> EdgeScratch = new List<TraversalEdge>();
        private static readonly NavMeshPath PathScratch = new NavMeshPath();
        private static readonly List<int> pendingUndo = new List<int>();
        private static string map;
        private static bool loaded, startDone, dirty;
        private static float raidStartAt, nextWatch, nextSave;
        private static int mask;
        private static int ExcludedLogged;
        internal static int Loaded, Probes, SunkSeen, WallSeen, ExcludedHits, Passages, NewSpots, Carves, StartCarves, Recarves, Verified,
                            CutsOff, Detours, Unchecked, PlayerWalked, LinkEndHolds, FullRefusals, Writes, WriteErrors, Errors;

        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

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
                LegChainPolicy.GapMasks(LayersMaskController.HighPolyWithTerrainMask, LayersMaskController.PlayerStaticCollisionsMask, out mask);
                string path = PathFor(mapId);
                if (File.Exists(path)) Spots.AddRange(ClipSpotPolicy.Parse(File.ReadAllText(path)));
                for (int i = 0; i < Spots.Count; i++) Spots[i].Id = i + 1;
                Loaded = Spots.Count;
                loaded = true;
                int cut = 0; foreach (ClipSpot s in Spots) if (ClipSpotPolicy.Cuttable(s)) cut++;
                V2Log.Event("v2.clipSpot.store", null, new { map = mapId, action = "read", spots = Spots.Count, toCut = cut });
            }
            catch (Exception e)
            {
                Errors++;
                V2Log.Event("v2.clipSpot.store", null, new { map = mapId, action = "readFailed", error = e.GetType().Name + ": " + e.Message });
                Spots.Clear();
                loaded = false;   // a file that cannot be read is never written over
            }
        }

        /// <summary>Every frame: the start cuts once the NavMesh was read, the checks after each cut, the file.</summary>
        internal static void Tick(float now)
        {
            if (!loaded) return;
            try
            {
                if (!startDone && (CoreV2Host.NavMeshValidated || now - raidStartAt >= ClipSpotPolicy.StartFallbackSeconds && RaidLifecycle.GameStarted()))
                {
                    startDone = true;
                    foreach (ClipSpot s in Spots) if (ClipSpotPolicy.Cuttable(s)) { if (Carve(s, now, "raidStart")) StartCarves++; }
                }
                if (Cuts.Count > 0)
                {
                    foreach (Cut c in Cuts.Values)
                        if (!float.IsNaN(c.VerifyAt) && now >= c.VerifyAt) { c.VerifyAt = float.NaN; Verify(c); }
                    if (pendingUndo.Count > 0)
                    {
                        foreach (int id in pendingUndo) Cuts.Remove(id);
                        pendingUndo.Clear();
                        dirty = true;
                    }
                }
                if (dirty && now >= nextSave) { dirty = false; nextSave = now + ClipSpotPolicy.SaveSeconds; Save(); }
            }
            catch (Exception e) { if (Errors++ < 3) V2Log.Warning("[BT] RC269 clip spots: " + e.Message); }
        }

        /// <summary>Five times a second: the followers' bodies probed, the player's spot checked.</summary>
        internal static void Watch(List<BotOwner> followers, Player leader, float now)
        {
            if (!loaded || !startDone || now < nextWatch) return;
            nextWatch = now + ClipSpotPolicy.SampleSeconds;
            try
            {
                if (leader != null && Spots.Count > 0) WatchPlayer(leader, now);
                if (followers == null) return;
                foreach (BotOwner bot in followers)
                {
                    try { Probe(bot, now); }
                    catch (Exception e) { if (Errors++ < 3) V2Log.Warning("[BT] RC269 clip probe: " + e.Message); }
                }
            }
            catch (Exception e) { if (Errors++ < 3) V2Log.Warning("[BT] RC269 clip watch: " + e.Message); }
        }

        private static void WatchPlayer(Player leader, float now)
        {
            MovementContext mc = leader.MovementContext;
            if (mc == null || !mc.IsGrounded) return;
            Vector3 p = leader.Position;
            var pv = new V3(p.x, p.y, p.z);
            foreach (ClipSpot s in Spots)
            {
                if (s.Refused || !ClipSpotPolicy.PlayerWalks(s, pv)) continue;
                s.Refused = true; s.RefusedWhy = ClipSpotPolicy.RefusedPlayerWalks;
                PlayerWalked++;
                if (Cuts.TryGetValue(s.Id, out Cut c)) { if (c.Go != null) UnityEngine.Object.Destroy(c.Go); c.Go = null; pendingUndo.Add(s.Id); }
                dirty = true;
                V2Log.Event("v2.clipSpot.refused", null, new { spot = s.Id, why = ClipSpotPolicy.RefusedPlayerWalks, player = V(p), center = Vc(s.Center), passages = s.Passages });
            }
        }

        private static void Probe(BotOwner bot, float now)
        {
            if (bot == null || bot.IsDead) return;
            Player player = bot.GetPlayer;
            if (player == null || !player.gameObject.activeInHierarchy) return;
            if (Agent.AgentHost.HoldsBody(bot)) return;
            MovementContext mc = player.MovementContext;
            if (mc == null || !mc.IsGrounded || mc.CurrentState is DoorInteractState) return;
            if (Agent.MotionDriver.IsActionState(player.CurrentStateName)) return;
            Vector3 v = player.Velocity;
            if (new Vector2(v.x, v.z).magnitude < ClipSpotPolicy.MovingSpeed) return;
            Vector3 pos = player.Position;
            if (!NavMesh.SamplePosition(pos, out NavMeshHit nh, 0.5f, PlainAreas) || !ClipSpotPolicy.OnNavMesh(pos.y, nh.position.y)) return;
            Probes++;
            string kind = null; float sink = float.NaN; Collider hitCollider = null;
            Vector3 top = pos + Vector3.up * ClipSpotPolicy.RayFrom;
            if (Physics.Raycast(top, Vector3.down, out RaycastHit h, ClipSpotPolicy.RayFrom - ClipSpotPolicy.SinkMin, mask, QueryTriggerInteraction.Ignore) &&
                ClipSpotPolicy.IsSunk(pos.y, h.point.y))
            {
                if (Counts(h.collider)) { kind = ClipSpotPolicy.Sunk; sink = h.point.y - pos.y; hitCollider = h.collider; }
                else ExcludedHits++;
            }
            if (kind == null)
            {
                int n = Physics.OverlapSphereNonAlloc(pos + Vector3.up * ClipSpotPolicy.WallProbe, ClipSpotPolicy.WallProbeRadius, Overlaps, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (Counts(Overlaps[i])) { kind = ClipSpotPolicy.Wall; hitCollider = Overlaps[i]; break; }
                    ExcludedHits++;
                }
            }
            if (kind == null) return;
            if (kind == ClipSpotPolicy.Sunk) SunkSeen++; else WallSeen++;
            int id = bot.GetInstanceID();
            if (!Bodies.TryGetValue(id, out Body b)) Bodies[id] = b = new Body();
            var pv = new V3(pos.x, pos.y, pos.z);
            bool same = ClipSpotPolicy.SamePassage(b.LastAt, b.LastPos, now, pv);
            b.LastAt = now; b.LastPos = pv;
            if (same) return;
            NotePassage(bot, pos, kind, sink, hitCollider, now);
        }

        /// <summary>Terrain, doors and other interactive objects, and bodies do not count.</summary>
        private static bool Counts(Collider c)
        {
            if (c == null) return false;
            int id = c.GetInstanceID();
            if (Excluded.TryGetValue(id, out bool ex)) return !ex;
            bool exclude = false;
            try
            {
                exclude = c.GetType().Name == "TerrainCollider" || c.GetComponentInParent<WorldInteractiveObject>() != null || c.GetComponentInParent<Player>() != null;
            }
            catch { exclude = true; }
            Excluded[id] = exclude;
            if (exclude && ExcludedLogged < 12)
            {
                ExcludedLogged++;
                string what = null, why = null;
                try { what = c.gameObject.name; why = c.GetType().Name == "TerrainCollider" ? "terrain" : c.GetComponentInParent<Player>() != null ? "body" : "interactive"; } catch { }
                V2Log.Event("v2.clipSpot.excluded", null, new { what, why, at = V(c.bounds.center) });   // the first few left out, to see what a threshold is made of
            }
            return !exclude;
        }

        private static void NotePassage(BotOwner bot, Vector3 pos, string kind, float sink, Collider hit, float now)
        {
            Passages++;
            var p = new V3(pos.x, pos.y, pos.z);
            int i = ClipSpotPolicy.Find(Spots, p);
            bool isNew = i < 0;
            if (isNew)
            {
                if (ClipSpotPolicy.Full(Spots.Count)) { FullRefusals++; return; }
                Spots.Add(new ClipSpot { Id = Spots.Count + 1, Release = DiagnosticsSession.ReleaseMarker });
                i = Spots.Count - 1;
                NewSpots++;
            }
            ClipSpot s = Spots[i];
            ClipSpotPolicy.Add(s, p);
            s.Release = DiagnosticsSession.ReleaseMarker;
            if (ThisRaid.Add(s.Id)) s.Raids++;
            dirty = true;
            string what = null;
            try { what = hit != null ? hit.gameObject.name : null; } catch { }
            V2Log.Event("v2.clipSpot.passage", bot, new
            {
                spot = s.Id, isNew, kind, at = V(pos), sink = float.IsNaN(sink) ? (double?)null : Math.Round(sink, 2), what,
                passages = s.Passages, raids = s.Raids, radius = Math.Round(s.Radius, 2), refused = s.Refused, cut = Cuts.ContainsKey(s.Id)
            });
            if (!ClipSpotPolicy.Cuttable(s)) return;
            if (Cuts.TryGetValue(s.Id, out Cut c))
            {
                if (ClipSpotPolicy.Grown(c.Radius, s.Radius) && float.IsNaN(c.VerifyAt) && Carve(s, now, "grown")) Recarves++;
                return;
            }
            Carve(s, now, "live");
        }

        private static bool Carve(ClipSpot s, float now, string origin)
        {
            Vector3 c = new Vector3(s.Center.X, s.Center.Y, s.Center.Z);
            float agent = float.NaN;
            try { agent = NavMesh.GetSettingsByID(0).agentRadius; } catch { }
            float hole = ClipSpotPolicy.HoleRadius(s.Radius, agent);
            float nearest = NearestLinkEnd(c);
            if (!ClipSpotPolicy.ClearOfLinkEnds(hole, nearest))
            {
                LinkEndHolds++;
                V2Log.Event("v2.clipSpot.held", null, new { spot = s.Id, why = "linkEnd", hole = Math.Round(hole, 2), linkEnd = Math.Round(nearest, 2), origin });
                return false;   // not refused for good: the links may differ next raid
            }
            if (Cuts.TryGetValue(s.Id, out Cut old) && old.Go != null) UnityEngine.Object.Destroy(old.Go);
            Vector3[] ring = Ring(c, hole);
            float[] before = Lengths(ring);
            var go = new GameObject("BotTraversal.ClipSpot." + s.Id);
            go.transform.position = c;
            NavMeshObstacle ob = go.AddComponent<NavMeshObstacle>();
            ob.shape = NavMeshObstacleShape.Capsule;
            ob.radius = s.Radius;
            ob.height = ClipSpotPolicy.CarveHeight;
            ob.center = Vector3.zero;
            ob.carveOnlyStationary = false;
            ob.carving = true;
            Cuts[s.Id] = new Cut { Spot = s, Go = go, Radius = s.Radius, VerifyAt = now + ClipSpotPolicy.VerifySeconds, Ring = ring, Before = before, Origin = origin };
            Carves++;
            V2Log.Info("[BT] RC269 clip spot " + s.Id + " cut out of the NavMesh (" + origin + "): " + c.ToString("F1") + " radius " +
                       s.Radius.ToString("F2", CultureInfo.InvariantCulture) + " m (hole " + hole.ToString("F2", CultureInfo.InvariantCulture) + " m), " + s.Passages + " passage(s)");
            V2Log.Event("v2.clipSpot.cut", null, new { spot = s.Id, origin, at = V(c), radius = Math.Round(s.Radius, 2), hole = Math.Round(hole, 2), passages = s.Passages, raids = s.Raids, ring = ring.Length });
            return true;
        }

        private static void Verify(Cut c)
        {
            float[] after = Lengths(c.Ring);
            string why = ClipSpotPolicy.Check(c.Before, after);
            int was = 0, now = 0;
            foreach (float b in c.Before) if (!float.IsNaN(b)) was++;
            foreach (float a in after) if (!float.IsNaN(a)) now++;
            if (why != null)
            {
                if (c.Go != null) UnityEngine.Object.Destroy(c.Go);
                c.Go = null;
                c.Spot.Refused = true; c.Spot.RefusedWhy = why;
                pendingUndo.Add(c.Spot.Id);
                if (why == ClipSpotPolicy.RefusedUnchecked) Unchecked++;
                else if (why == ClipSpotPolicy.RefusedDetour) Detours++;
                else CutsOff++;
                V2Log.Warning("[BT] RC269 clip spot " + c.Spot.Id + " cut undone (" + why + "): " + now + " of " + was + " pairs still reach each other; refused.");
            }
            else Verified++;
            V2Log.Event("v2.clipSpot.verified", null, new { spot = c.Spot.Id, origin = c.Origin, kept = why == null, why, pairsBefore = was, pairsAfter = now, ring = c.Ring.Length });
        }

        private static Vector3[] Ring(Vector3 c, float hole)
        {
            var pts = new List<Vector3>(ClipSpotPolicy.RingPoints);
            float r = hole + ClipSpotPolicy.RingExtra;
            for (int k = 0; k < ClipSpotPolicy.RingPoints; k++)
            {
                float a = k * (2f * Mathf.PI / ClipSpotPolicy.RingPoints);
                Vector3 q = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if (NavMesh.SamplePosition(q, out NavMeshHit h, 1f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - c.y) <= ClipSpotPolicy.RingDy) pts.Add(h.position);
            }
            return pts.ToArray();
        }

        /// <summary>The path lengths between the ring's points, NaN where a pair does not reach.</summary>
        private static float[] Lengths(Vector3[] ring)
        {
            int n = ring.Length;
            var r = new float[n * (n - 1) / 2];
            int k = 0;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    float len = float.NaN;
                    if (NavMesh.CalculatePath(ring[i], ring[j], NavMesh.AllAreas, PathScratch) && PathScratch.status == NavMeshPathStatus.PathComplete)
                    {
                        Vector3[] corners = PathScratch.corners;
                        len = 0f;
                        for (int q = 1; q < corners.Length; q++) len += Vector3.Distance(corners[q - 1], corners[q]);
                    }
                    r[k++] = len;
                }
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
                    if (Mathf.Abs(end.Y - c.y) > ClipSpotPolicy.LinkEndDy) continue;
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
                File.WriteAllText(tmp, ClipSpotPolicy.ToJson(map, DiagnosticsSession.ReleaseMarker, Spots));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                Writes++;
            }
            catch (Exception e)
            {
                if (WriteErrors++ < 3) V2Log.Event("v2.clipSpot.store", null, new { map, action = "writeFailed", error = e.GetType().Name + ": " + e.Message });
            }
        }

        internal static void ResetRaid()
        {
            if (loaded && dirty) Save();   // the last raid's passages
            foreach (Cut c in Cuts.Values) if (c.Go != null) { try { UnityEngine.Object.Destroy(c.Go); } catch { } }
            Cuts.Clear(); Spots.Clear(); ThisRaid.Clear(); Bodies.Clear(); Excluded.Clear(); pendingUndo.Clear();
            map = null; loaded = false; startDone = false; dirty = false;
            nextWatch = nextSave = 0f;
            ExcludedLogged = 0;
            Loaded = Probes = SunkSeen = WallSeen = ExcludedHits = Passages = NewSpots = Carves = StartCarves = Recarves = Verified = 0;
            CutsOff = Detours = Unchecked = PlayerWalked = LinkEndHolds = FullRefusals = Writes = WriteErrors = Errors = 0;
        }

        internal static object Summary() => new
        {
            loaded = Loaded, spots = Spots.Count, cutNow = Cuts.Count, probes = Probes, sunk = SunkSeen, walls = WallSeen, excludedHits = ExcludedHits,
            passages = Passages, newSpots = NewSpots, cuts = Carves, startCuts = StartCarves, recuts = Recarves, verified = Verified,
            cutsOff = CutsOff, detours = Detours, notChecked = Unchecked, playerWalks = PlayerWalked, linkEndHolds = LinkEndHolds,
            full = FullRefusals, writes = Writes, writeErrors = WriteErrors, errors = Errors
        };

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
        private static object Vc(V3 v) => new { x = Math.Round(v.X, 2), y = Math.Round(v.Y, 2), z = Math.Round(v.Z, 2) };
    }
}
