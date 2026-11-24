#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC171d: what the audit measured for one WalkThrough / DropDown demonstration.</summary>
    internal struct AuditResult
    {
        public string Verdict;            // null: keep (LearningIntakePolicy.Verdict)
        public bool Crouched, Sampled, Complete, BodyBlocked;
        public bool Steep;                // RC171e: the NavMesh path has a segment steeper than 50 degrees (a drop link)
        public bool AlongLane;            // RC171f: the body was checked along the walked lane
        public bool WalkedBlocked;        // RC171g: the standing body hit something along the walked lane (or line)
        public bool PathBodyChecked;      // RC171g: ... so it was also checked along the NavMesh path between the ends
        public float Planar, Dy, PathLength;
        public string Kind, Mode;
        public float Pose, Speed;

        internal string Detail() => string.Format(CultureInfo.InvariantCulture, "planar {0:0.00} m, dy {1:0.00}, path {2}, body {3}{4}",
            Planar, Dy, !Sampled ? "notSampled" : Complete ? PathLength.ToString("0.00", CultureInfo.InvariantCulture) + " m" : "incomplete",
            Body(), (Crouched ? ", crouched" : "") + (Steep ? ", steep" : ""));

        private string Body()
        {
            string walked = AlongLane ? "the lane" : "the line";
            if (!WalkedBlocked) return "clear" + (AlongLane ? " along the lane" : "");
            if (!BodyBlocked) return "clear along the NavMesh path (" + walked + " hits something)";   // RC171g
            return "blocked along " + walked + (PathBodyChecked ? " and the NavMesh path" : "");
        }

        /// <summary>RC171g: why the record was kept (LearningIntakePolicy.KeptReason), null when refused.</summary>
        internal string KeptReason() => LearningIntakePolicy.KeptReason(Kind, Pose, Mode, Speed, Planar, Dy, Sampled, Complete, PathLength, BodyBlocked, Steep);
    }

    /// <summary>RC171d: one legacy record in the raid-start audit.</summary>
    internal sealed class AuditRecord
    {
        public int LegacyId;
        public string Key, Kind, Mode;
        public Vector3 Start, End;
        public List<Vector3> Lane;                   // RC171f: the walked corridor (WalkThrough), null when none
        public float Pose = 1f, Speed = float.NaN;
        public int NativeSuccesses;
        public AuditResult Result;
    }

    /// <summary>
    /// RC171d learning audit (LearningIntakePolicy decides; this measures). Three uses:
    /// 1. the intake gate: Runtime.LearningIntakePrefix (a Harmony prefix on the legacy learner's
    ///    RememberLearnedTraversalEdge) asks Judge before a WalkThrough / DropDown demonstration is learned;
    /// 2. the raid-start audit of the legacy records already learned: WalkThroughs that teach nothing are set aside for
    ///    this raid through the legacy follower's own runtime-only disproof set (never written to Data/Learning);
    /// 3. Core v2's validator: such records are not published (EdgeValidator, reason learningAudit).
    /// The audit list is written to Data/CoreV2/{map}.learningaudit.json (Data/Learning stays read only).
    /// </summary>
    internal static class LearningAudit
    {
        internal const string Folder = "CoreV2", Suffix = ".learningaudit.json";
        internal const int PerFrame = 6;
        internal const float StartDelaySeconds = 3f;
        private static readonly NavMeshPath Path = new NavMeshPath();
        private static readonly List<Vector3> LanePoints = new List<Vector3>();
        private static readonly List<Vector3> PathCorners = new List<Vector3>();   // RC171g
        private static readonly List<AuditRecord> Records = new List<AuditRecord>();
        private static readonly List<int> SetAside = new List<int>();
        private static readonly List<int> Hold = new List<int>();   // RC171e: flagged DropDowns held from the legacy follower
        // RC185 (item 13 B): the records come from Core v2's own read of {map}.nativeproven.json (CoreV2Host's import, else the
        // file read here), not from the legacy learner; Core v2 holds the flagged places itself (HoldAt)
        private static List<AuditRecord> taken;
        private static string recordsFrom;
        private static readonly List<AuditRecord> HeldWalks = new List<AuditRecord>();
        private static readonly List<AuditRecord> HeldDrops = new List<AuditRecord>();
        private static string map;
        private static float startAfter;
        private static int cursor;
        private static bool started, finished;

        // intake gate counters (this raid)
        internal static int IntakeChecked, IntakeRefused, IntakeKeptLogged;
        internal static readonly Dictionary<string, int> IntakeReasons = new Dictionary<string, int>(StringComparer.Ordinal);
        // raid-start audit results
        internal static int Audited, Flagged, WalkThroughsSetAside, DropDownsFlagged, DropDownsHeld, KeptCrouchPassages;
        internal static readonly Dictionary<string, int> AuditReasons = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static bool Finished => finished;

        /// <summary>Measure one demonstration (main thread; NavMesh and physics of the loaded map).</summary>
        internal static AuditResult Judge(string kind, Vector3 start, Vector3 end, float pose, string mode, float speed)
            => Judge(kind, start, end, pose, mode, speed, null);

        /// <summary>RC171f: as above, with the walked lane (corridor samples) the standing body is checked along.</summary>
        internal static AuditResult Judge(string kind, Vector3 start, Vector3 end, float pose, string mode, float speed, IList<Vector3> lane)
        {
            float dx = end.x - start.x, dz = end.z - start.z;
            var r = new AuditResult
            {
                Crouched = LearningIntakePolicy.IsWalk(kind) && LearningIntakePolicy.Crouched(pose),
                Planar = Mathf.Sqrt(dx * dx + dz * dz), Dy = end.y - start.y, PathLength = float.PositiveInfinity,
                Kind = kind, Mode = mode, Pose = pose, Speed = speed
            };
            PathCorners.Clear();
            if (!LearningIntakePolicy.Audited(kind)) return r;
            int mask = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            r.Sampled = SampleNear(start, mask, out Vector3 a) & SampleNear(end, mask, out Vector3 b);
            if (r.Sampled)
            {
                using (NavQueryObserver.Scope(0))
                {
                    r.Complete = NavMesh.CalculatePath(a, b, mask, Path) && Path.status == NavMeshPathStatus.PathComplete;
                    if (r.Complete)
                    {
                        float length = 0f;
                        var c = Path.corners;
                        PathCorners.AddRange(c);   // RC171g
                        for (int i = 1; i < c.Length; i++)
                        {
                            length += Vector3.Distance(c[i - 1], c[i]);
                            float sx = c[i].x - c[i - 1].x, sz = c[i].z - c[i - 1].z;
                            if (LearningIntakePolicy.SteepSegment(Mathf.Sqrt(sx * sx + sz * sz), c[i].y - c[i - 1].y)) r.Steep = true;   // RC171e
                        }
                        r.PathLength = length;
                    }
                }
            }
            float laneLength = BuildLane(start, end, lane);
            r.AlongLane = LearningIntakePolicy.UseLane(LanePoints.Count, laneLength, Vector3.Distance(start, end));
            r.BodyBlocked = r.AlongLane ? LaneBodyBlocked(laneLength) : BodyBlocked(start, end);
            r.WalkedBlocked = r.BodyBlocked;
            if (r.WalkedBlocked && r.Complete && PathCorners.Count >= 2)   // RC171g: a standing body may still walk the NavMesh path
            {
                r.PathBodyChecked = true;
                r.BodyBlocked = LearningIntakePolicy.StandingBlocked(true, r.Complete, PathBodyBlocked());
            }
            r.Verdict = LearningIntakePolicy.Verdict(kind, pose, mode, speed, r.Planar, r.Dy, r.Sampled, r.Complete, r.PathLength, r.BodyBlocked, r.Steep);
            return r;
        }

        /// <summary>The plain NavMesh at the point: within 0.6 m and 0.4 m of height (a ledge top never snaps to the floor below).</summary>
        private static bool SampleNear(Vector3 p, int mask, out Vector3 hit)
        {
            hit = p;
            if (!NavMesh.SamplePosition(p, out NavMeshHit h, LearningIntakePolicy.SampleRadius, mask)) return false;
            if (Mathf.Abs(h.position.y - p.y) > LearningIntakePolicy.SampleMaxDy) return false;
            hit = h.position;
            return true;
        }

        /// <summary>RC171f: start, the finite lane points (5 cm apart at least), end; returns the polyline length.</summary>
        private static float BuildLane(Vector3 start, Vector3 end, IList<Vector3> lane)
        {
            LanePoints.Clear();
            if (lane == null || lane.Count == 0) return 0f;
            LanePoints.Add(start);
            foreach (Vector3 q in lane) AddLanePoint(q);
            AddLanePoint(end);
            float length = 0f;
            for (int i = 1; i < LanePoints.Count; i++) length += Vector3.Distance(LanePoints[i - 1], LanePoints[i]);
            return length;
        }

        private static void AddLanePoint(Vector3 q)
        {
            if (float.IsNaN(q.x) || float.IsInfinity(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z)) return;
            if (Vector3.Distance(LanePoints[LanePoints.Count - 1], q) < LearningIntakePolicy.LaneMinSpacing) return;
            LanePoints.Add(q);
        }

        /// <summary>RC171f: does a standing body hit the world anywhere along the walked lane (evenly by length)?</summary>
        private static bool LaneBodyBlocked(float laneLength)
        {
            int n = LearningIntakePolicy.LaneBodySamples(laneLength);
            return PolylineBlocked(LanePoints, laneLength, n, LearningIntakePolicy.BodyRadius);
        }

        /// <summary>RC171g: does a standing body (0.2 m radius) hit the world along the NavMesh path corners of this Judge?</summary>
        private static bool PathBodyBlocked()
        {
            float length = 0f;
            for (int i = 1; i < PathCorners.Count; i++) length += Vector3.Distance(PathCorners[i - 1], PathCorners[i]);
            if (length <= 1e-4f) return false;
            return PolylineBlocked(PathCorners, length, LearningIntakePolicy.LaneBodySamples(length), LearningIntakePolicy.PathBodyRadius);
        }

        /// <summary>n standing-body capsules evenly by length along a polyline (two or more points).</summary>
        private static bool PolylineBlocked(List<Vector3> points, float length, int n, float radius)
        {
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            int seg = 1;
            float segStart = 0f;
            for (int i = 0; i < n; i++)
            {
                float at = n == 1 ? 0f : length * i / (n - 1);
                while (seg < points.Count - 1 && segStart + Vector3.Distance(points[seg - 1], points[seg]) < at)
                {
                    segStart += Vector3.Distance(points[seg - 1], points[seg]);
                    seg++;
                }
                float len = Vector3.Distance(points[seg - 1], points[seg]);
                Vector3 p = len > 1e-4f ? Vector3.Lerp(points[seg - 1], points[seg], Mathf.Clamp01((at - segStart) / len)) : points[seg];
                if (Physics.CheckCapsule(p + Vector3.up * LearningIntakePolicy.BodyBottom, p + Vector3.up * LearningIntakePolicy.BodyTop,
                                         radius, mask, QueryTriggerInteraction.Ignore))
                    return true;
            }
            return false;
        }

        /// <summary>Does a standing body hit the world (HighPolyWithTerrain) anywhere along the straight line?</summary>
        private static bool BodyBlocked(Vector3 a, Vector3 b)
        {
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            int n = LearningIntakePolicy.BodySamples(Vector3.Distance(a, b));
            for (int i = 0; i < n; i++)
            {
                Vector3 p = n == 1 ? a : Vector3.Lerp(a, b, i / (float)(n - 1));
                if (Physics.CheckCapsule(p + Vector3.up * LearningIntakePolicy.BodyBottom, p + Vector3.up * LearningIntakePolicy.BodyTop,
                                         LearningIntakePolicy.BodyRadius, mask, QueryTriggerInteraction.Ignore))
                    return true;
            }
            return false;
        }

        /// <summary>The intake gate's book (Runtime.LearningIntakePrefix).</summary>
        internal static void NoteIntake(string verdict)
        {
            IntakeChecked++;
            if (verdict == null) return;
            IntakeRefused++;
            IntakeReasons.TryGetValue(verdict, out int n);
            IntakeReasons[verdict] = n + 1;
        }

        // ---------------- raid-start audit of the legacy records ----------------

        internal static void ResetRaid(string mapId, float now)
        {
            map = mapId;
            startAfter = now + StartDelaySeconds;
            cursor = 0;
            started = finished = false;
            Records.Clear();
            SetAside.Clear();
            Hold.Clear();
            taken = null; recordsFrom = null;
            HeldWalks.Clear(); HeldDrops.Clear();
            LearningHolds.Clear();   // RC171e: a new raid holds nothing until its own audit finishes (RC185: through the adapter)
            IntakeChecked = IntakeRefused = IntakeKeptLogged = 0;
            IntakeReasons.Clear();
            Audited = Flagged = WalkThroughsSetAside = DropDownsFlagged = DropDownsHeld = KeptCrouchPassages = 0;
            AuditReasons.Clear();
        }

        /// <summary>A few records per frame once the legacy learner has loaded its records (3 s after the raid start).</summary>
        internal static void Tick(float now)
        {
            if (finished || map == null || now < startAfter) return;
            try
            {
                if (!started)
                {
                    Records.Clear();
                    recordsFrom = taken != null ? "import" : "file";
                    Records.AddRange(taken ?? ReadFile());
                    taken = null;
                    started = true;
                }
                for (int n = 0; n < PerFrame && cursor < Records.Count; n++)
                {
                    AuditRecord r = Records[cursor++];
                    r.Result = Judge(r.Kind, r.Start, r.End, r.Pose, r.Mode, r.Speed, r.Lane);   // RC171f: along the walked lane
                }
                if (cursor >= Records.Count) Finish();
            }
            catch (Exception ex)
            {
                finished = true;
                V2Log.Warning("[BT] learning audit failed: " + ex.Message);
                V2Log.Event("learning.audit", null, new { map, error = ex.GetType().Name + ": " + ex.Message });
            }
        }

        private static void Finish()
        {
            finished = true;
            Audited = Records.Count;
            foreach (AuditRecord r in Records)
            {
                string v = r.Result.Verdict;
                if (v == null) continue;
                Flagged++;
                AuditReasons.TryGetValue(v, out int n);
                AuditReasons[v] = n + 1;
                if (LearningIntakePolicy.IsWalk(r.Kind)) { SetAside.Add(r.LegacyId); HeldWalks.Add(r); }
                else
                {
                    DropDownsFlagged++;
                    if (LearningIntakePolicy.HoldDropDown(r.Kind, v)) { Hold.Add(r.LegacyId); HeldDrops.Add(r); }   // RC171e
                }
            }
            WalkThroughsSetAside = LearningHolds.SetAside(SetAside);   // RC185: the legacy follower's holds through the adapter
            DropDownsHeld = LearningHolds.Hold(Hold);   // RC171e
            var list = new List<object>();
            foreach (AuditRecord r in Records)
            {
                if (r.Result.Verdict == null || list.Count >= 80) continue;
                list.Add(new
                {
                    link = LinkOf(r.Key), legacyId = r.LegacyId, kind = r.Kind, verdict = r.Result.Verdict, natives = r.NativeSuccesses,
                    detail = r.Result.Detail(), start = new { x = Math.Round(r.Start.x, 2), y = Math.Round(r.Start.y, 2), z = Math.Round(r.Start.z, 2) }
                });
            }
            var crouch = new List<object>();   // RC171g: the crouch passages kept, and why
            foreach (AuditRecord r in Records)
            {
                if (r.Result.Verdict != null || !r.Result.Crouched || crouch.Count >= 40) continue;
                crouch.Add(new
                {
                    link = LinkOf(r.Key), legacyId = r.LegacyId, kept = r.Result.KeptReason(), natives = r.NativeSuccesses, detail = r.Result.Detail(),
                    start = new { x = Math.Round(r.Start.x, 2), y = Math.Round(r.Start.y, 2), z = Math.Round(r.Start.z, 2) }
                });
            }
            KeptCrouchPassages = crouch.Count;
            V2Log.Event("learning.audit", null, new
            {
                map, audited = Audited, flagged = Flagged, reasons = AuditReasons, walkThroughsSetAside = WalkThroughsSetAside,
                recordsFrom, legacyFollowerHolds = LearningHolds.LegacyRegistered,   // RC185
                dropDownsFlagged = DropDownsFlagged, dropDownsHeld = DropDownsHeld, legacyFilesTouched = false, report = Folder + "/" + map + Suffix, records = list,
                keptCrouchPassages = crouch
            });
            WriteReport();
        }

        // ---------------- RC185: Core v2's own records and holds ----------------
        /// <summary>CoreV2Host's raid-start import hands over the parsed {map}.nativeproven.json (one parse for both).</summary>
        internal static void TakeRecords(object root) => taken = RecordsOf(root);

        /// <summary>
        /// The audited records of a parsed {map}.nativeproven.json, as the legacy learner held them: WalkThrough / DropDown,
        /// not disabled, both raw ends finite; the id is the record's position in the file (the legacy learner's id).
        /// </summary>
        internal static List<AuditRecord> RecordsOf(object root)
        {
            var list = new List<AuditRecord>();
            List<object> links = MiniJson.Arr(root, "Links");
            if (links == null) return list;
            for (int i = 0; i < links.Count; i++)
            {
                object link = links[i];
                string kind = MiniJson.Str(link, "Kind");
                if (MiniJson.Bool(link, "Disabled") || MiniJson.Bool(link, "RuntimeOnlyTraversal") || MiniJson.Bool(link, "SyntheticPhysicalCorridor")) continue;
                if (!LearningIntakePolicy.Audited(kind)) continue;
                if (!Point(MiniJson.Obj(link, "RawStart"), out Vector3 start) || !Point(MiniJson.Obj(link, "RawEnd"), out Vector3 end)) continue;
                bool walk = LearningIntakePolicy.IsWalk(kind);
                List<Vector3> lane = null;
                List<object> samples = walk ? MiniJson.Arr(link, "CorridorSamples") : null;
                if (samples != null && samples.Count > 0)
                {
                    lane = new List<Vector3>(samples.Count);
                    foreach (object s in samples) if (Point(s as Dictionary<string, object>, out Vector3 p)) lane.Add(p);
                }
                list.Add(new AuditRecord
                {
                    LegacyId = i + 1,
                    Key = MiniJson.Str(link, "ExperienceKey"),
                    Kind = walk ? "WalkThrough" : "DropDown",
                    Mode = MiniJson.Str(link, "ApproachMode"),
                    Speed = (float)MiniJson.Num(link, "ApproachSpeed", 0.0),
                    Pose = walk ? Agent.PosturePolicy.Normalize((float)MiniJson.Num(link, "RequiredPose", 1.0)) : 1f,
                    Start = start, End = end,
                    Lane = lane != null && lane.Count > 0 ? lane : null,   // RC171f
                    NativeSuccesses = (int)MiniJson.Num(link, "NativeSuccessCount", 0.0)
                });
            }
            return list;
        }

        /// <summary>Core v2 off (no import): the audit reads the file itself, 3 s into the raid as before.</summary>
        private static List<AuditRecord> ReadFile()
        {
            string path = Host.CoreV2Host.LearnedFile(map);   // read only
            return File.Exists(path) ? RecordsOf(MiniJson.Parse(File.ReadAllText(path))) : new List<AuditRecord>();
        }

        private static bool Point(Dictionary<string, object> o, out Vector3 v)
        {
            v = new Vector3((float)MiniJson.Num(o, "x"), (float)MiniJson.Num(o, "y"), (float)MiniJson.Num(o, "z"));
            return o != null && !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
        }

        /// <summary>
        /// The hold of a new demonstration of Core v2's recorder at a flagged record's place (the legacy learner merged such a
        /// demonstration into the flagged record, so its hold reached it): a held stair DropDown ("audit"), or a WalkThrough set
        /// aside ("disproof", either way round). Null before the audit finished, or elsewhere.
        /// </summary>
        internal static string HoldAt(string kind, V3 start, V3 end)
        {
            if (!finished) return null;
            if (LearningIntakePolicy.IsDrop(kind))
                foreach (AuditRecord r in HeldDrops)
                    if (Follow.CapturePolicy.SamePlace(false, start, end, V(r.Start), V(r.End))) return LiveDemoPolicy.HoldAudit;
            if (Follow.CapturePolicy.Family(kind) == "Walk")
                foreach (AuditRecord r in HeldWalks)
                    if (Follow.CapturePolicy.SamePlace(true, start, end, V(r.Start), V(r.End))) return LiveDemoPolicy.HoldDisproof;
            return null;
        }

        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        /// <summary>The Core v2 link number of a record (the number the F12 tool and the reports use), or -1.</summary>
        private static int LinkOf(string key) => Host.CoreV2Host.LinkIdOfKey(key);

        private static void WriteReport()
        {
            try
            {
                string dir = System.IO.Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, Folder);
                Directory.CreateDirectory(dir);
                var sb = new StringBuilder();
                sb.Append("{\n  \"Release\": \"").Append(DiagnosticsSession.ReleaseMarker).Append("\",\n  \"Map\": \"").Append(map)
                  .Append("\",\n  \"Note\": \"RC171d learning audit. Data/Learning is not modified: flagged WalkThroughs are set aside and flagged stair DropDowns held from the legacy follower each raid, flagged records are not published by Core v2.\",\n");
                sb.Append("  \"Audited\": ").Append(Audited).Append(",\n  \"Flagged\": ").Append(Flagged)
                  .Append(",\n  \"WalkThroughsSetAside\": ").Append(WalkThroughsSetAside).Append(",\n  \"DropDownsHeld\": ").Append(DropDownsHeld)
                  .Append(",\n  \"Records\": [");
                bool first = true;
                foreach (AuditRecord r in Records)
                {
                    if (r.Result.Verdict == null) continue;
                    sb.Append(first ? "\n" : ",\n");
                    first = false;
                    sb.Append("    {\"Link\": ").Append(LinkOf(r.Key)).Append(", \"LegacyId\": ").Append(r.LegacyId)
                      .Append(", \"ExperienceKey\": \"").Append(Safe(r.Key)).Append("\", \"Kind\": \"").Append(r.Kind)
                      .Append("\", \"Verdict\": \"").Append(r.Result.Verdict).Append("\", \"NativeSuccesses\": ").Append(r.NativeSuccesses)
                      .Append(", \"Detail\": \"").Append(Safe(r.Result.Detail())).Append("\", \"Start\": [")
                      .Append(F(r.Start.x)).Append(", ").Append(F(r.Start.y)).Append(", ").Append(F(r.Start.z)).Append("], \"End\": [")
                      .Append(F(r.End.x)).Append(", ").Append(F(r.End.y)).Append(", ").Append(F(r.End.z)).Append("]}");
                }
                sb.Append(first ? "]" : "\n  ]");
                // RC171g: the crouch WalkThroughs kept (the legacy follower crouches through them), and why
                sb.Append(",\n  \"KeptCrouchPassages\": [");
                bool firstKept = true;
                foreach (AuditRecord r in Records)
                {
                    if (r.Result.Verdict != null || !r.Result.Crouched) continue;
                    sb.Append(firstKept ? "\n" : ",\n");
                    firstKept = false;
                    sb.Append("    {\"Link\": ").Append(LinkOf(r.Key)).Append(", \"LegacyId\": ").Append(r.LegacyId)
                      .Append(", \"ExperienceKey\": \"").Append(Safe(r.Key)).Append("\", \"Kept\": \"").Append(r.Result.KeptReason())
                      .Append("\", \"NativeSuccesses\": ").Append(r.NativeSuccesses)
                      .Append(", \"Detail\": \"").Append(Safe(r.Result.Detail())).Append("\", \"Start\": [")
                      .Append(F(r.Start.x)).Append(", ").Append(F(r.Start.y)).Append(", ").Append(F(r.Start.z)).Append("], \"End\": [")
                      .Append(F(r.End.x)).Append(", ").Append(F(r.End.y)).Append(", ").Append(F(r.End.z)).Append("]}");
                }
                sb.Append(firstKept ? "]\n}\n" : "\n  ]\n}\n");
                // RC173z1 rule 1: in play on the worker (Data/CoreV2 only; Data/Learning is never written)
                Host.StoreWriter.Write(System.IO.Path.Combine(dir, map + Suffix), sb.ToString(), "report", (ok, error, ms, background) =>
                {
                    if (!ok) V2Log.Warning("[BT] learning audit report not written: " + error);
                });
            }
            catch (Exception ex)
            {
                V2Log.Warning("[BT] learning audit report not written: " + ex.Message);
            }
        }

        private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        private static string Safe(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
