#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    internal enum EdgeKind { WalkThrough, PhysicalCorridor, DropDown, Vault, Climb, Jump, Unknown }

    /// <summary>Executor / link-area class.</summary>
    internal enum EdgeClass { Walk = 0, Drop = 1, VaultClimb = 2, Jump = 3 }

    /// <summary>Plain 3-component vector so the pure layer is testable without UnityEngine.</summary>
    internal struct V3
    {
        public float X, Y, Z;
        public V3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator *(V3 a, float k) => new V3(a.X * k, a.Y * k, a.Z * k);
        public float PlanarLength => (float)Math.Sqrt(X * X + Z * Z);
        public V3 PlanarUnit { get { float m = PlanarLength; return m > 1e-4f ? new V3(X / m, 0f, Z / m) : new V3(0f, 0f, 0f); } }
        public override string ToString() => X.ToString("0.00") + "," + Y.ToString("0.00") + "," + Z.ToString("0.00");
    }

    /// <summary>
    /// One directed traversal edge imported (read only) from the legacy learning data. RC166 keeps only
    /// what the private link layer needs; executor parameters stay in the legacy files.
    /// </summary>
    internal sealed class TraversalEdge
    {
        public int Id;
        public string Key;
        public EdgeKind Kind;
        public EdgeClass Class;
        public V3 Entry, Exit, Axis;
        public float LearnedDuration;
        public int NativeSuccesses, Failures;
        public bool Disabled;
        public bool RawEndpoints;   // RC169d: a Walk record whose start or end never settled; the raw point is used
        public string Chain;        // RC169e: "walk+drop" for a WalkThrough record joined to the DropDown record after it
        public List<TraversalEdge> Legs;   // RC175a: a leg-chain link (LegChainPolicy): the records crossed one after another, in order; null otherwise
        public List<V3> Lane;       // RC169f: Walk class: entry, the recorded lane points, exit (WalkLane.Build); null otherwise
        // RC195: a temporary Drop's run-in - the player's breadcrumbs from its staging point to the entry (TrailPolicy.DropRunIn,
        // the staging itself left out), walked by the Drop executor instead of the straight line; null otherwise. A crouched
        // Drop goes down where the player went down on it (RunInCrouchAt, when HasRunInCrouch), standing before.
        public List<V3> RunIn;
        public bool HasRunInCrouch;
        public V3 RunInCrouchAt;
        // RC213: a leg chain's walk gap goes down where a standing body first stops fitting on its tested line (CrouchFrom, when
        // HasCrouchFrom), standing before it - across a crack it steps over as the player did, not crouched from its start.
        public bool HasCrouchFrom;
        public V3 CrouchFrom;
        public VaultData Vault;     // RC170: VaultClimb class: what the native action needs (null when the record has none)
        public JumpData Jump;       // RC171: Jump class: the takeoff and landing points and the demonstrated gait (null when the record has none)
        // RC171d learning audit inputs (LearningIntakePolicy): the demonstrated pose (WalkThrough only, 1 = standing),
        // gait and speed, and the raw demonstrated ends (NaN when missing; the audit then uses Entry / Exit)
        public float Pose = 1f, ApproachSpeed = float.NaN;
        public string ApproachMode;
        public V3 RawStart = new V3(float.NaN, float.NaN, float.NaN), RawEnd = new V3(float.NaN, float.NaN, float.NaN);
        // RC171h: a crouch passage (Walk class): the learning audit found a standing body does not fit along the walked
        // lane and the NavMesh path (RC171g rule). Published in LinkRules.AreaCrouch; the Walk executor holds RequiredPose.
        public bool Crouch;
        public float RequiredPose = 1f;
        public string CrouchDetail;

        // RC170e learning hygiene (LearningHygiene): what the record says about itself and what the evidence says
        public V3 Approach = new V3(float.NaN, float.NaN, float.NaN);
        public bool PlayerValidated = true;
        public string ObstacleName;            // ObstacleFingerprint.Name (null: none recorded)
        public bool HasEvidence, HasV2;
        public SkillEvidence Evidence;         // skillevidence.json (the legacy follower's real attempts and failures)
        public V2Outcomes V2;                  // Core v2's own outcomes in this release (OutcomeLedger)
        public BotPace Pace;                   // RC175c: how long Core v2's bots took to cross it (OutcomeLedger, any release)
        public string Quarantine;              // set at import: the record is not used (reason)
        public int DuplicateOf = -1;           // set after validation: the kept record of the same crossing
        // RC172c Core v2's own learning store (CandidateBook): crossings of this demonstration by Core v2 (temporary trail
        // edges) that count toward the publish gate, and an edge that came from the store alone (no legacy record)
        public int CoreV2Proofs;
        public bool FromCandidate;
        // RC174: an edge a zero-shot rescue made (RescueEdges; from the learning store: its record's "CoreV2Rescue"), and the
        // NavMesh watch (NavMeshChangePolicy): the proofs counted when the NavMesh changed under the edge (-1: not
        // downgraded) and where the validator found its ends on the NavMesh this raid (NaN: not found)
        public bool FromRescue;
        public int ReproofBaseline = -1;
        // RC181 trial links (TrialLinkPolicy): published below the class minimum of proofs; the crossings of older releases
        // (the outcome ledger's prior counts) and every attempt there that did not cross
        public bool Trial;
        public int PriorCrossed, LedgerFailures;
        public V3 EntrySnap = new V3(float.NaN, float.NaN, float.NaN), ExitSnap = new V3(float.NaN, float.NaN, float.NaN);

        // Filled by the validator (main thread).
        public V3 StagingIn, SettleOut;
        public bool Validated, Publishable;
        public string Reason = "notValidated";
        public string ReasonDetail;   // RC169e: what the validator measured for the reason (null when ok)
        public float BaselinePathLength = float.PositiveInfinity;
        public string BaselineStatus = "none";
    }

    /// <summary>
    /// RC170: the native Vault / Climb data of one record (docs/CoreV2-VaultClimbContract_zh-TW.md section 2): the raw
    /// start the legacy follower aligned at, the raw end (travel direction), the learned animator parameters it injected
    /// (NativeVaultParameters) and the obstacle bounds that widen the lateral entry tolerance.
    /// </summary>
    internal sealed class VaultData
    {
        public V3 RawStart, RawEnd, VaultingPoint;
        public string Strategy;                       // "Vault" or "Climb" (the record's kind when missing)
        public float Height, Length, BehindRatio, ForwardVelocity, DemonstratedSpeed;
        public V3 ObstacleSize;                       // NaN when the record has no ObstacleFingerprint
        public string ObstacleName, ApproachMode;
        public bool Climb => Strategy == "Climb";
    }

    /// <summary>
    /// RC171: the native Jump data of one record (docs/CoreV2-JumpContract_zh-TW.md section 2): where the player pressed
    /// jump (RawStart), where the body touched down (RawEnd), and the demonstrated gait (ApproachMode Run / Sprint) and
    /// speed (logged only: the player's speed is no threshold for a bot, legacy V4.14).
    /// </summary>
    internal sealed class JumpData
    {
        public V3 RawStart, RawEnd;
        public string ApproachMode;
        public float ApproachSpeed;
        public bool Sprint => ApproachMode == "Sprint";
    }

    internal struct ImportResult
    {
        public List<TraversalEdge> Edges;
        public int Read, Imported, SkippedNoSettledPoints, SkippedDisabled, SkippedUnknownKind;
        public int ImportedRawEndpoints;   // RC169d: part of Imported
        public int ImportedChains;         // RC169e: part of Imported
        public int ImportedLanes;          // RC169f: Walk edges whose lane has more than its two ends
        public int ImportedVaults;         // RC170: VaultClimb edges with native parameters
        public int ImportedJumps;          // RC171: Jump edges with takeoff and landing points
    }

    /// <summary>
    /// RC166 read-only importer for {map}.nativeproven.json. Uses only edges whose start and end were both
    /// settled (HasSettledStart and HasSettledEnd), as the Core v2 design requires. Never writes.
    /// RC169d: a WalkThrough record the player walked at least <see cref="RawMinNativeSuccesses"/> times whose start
    /// or end never settled (rugged ground: the body kept moving; raid 20261113-124940, the north-to-south records at
    /// the rugged passage near (-151, -45) have 38 to 112 walks and no settled end) uses the raw point for the missing
    /// end. It must not repeat an imported Walk edge, and the validator checks it like any edge. Its id follows the
    /// settled edges, so the ids of the settled edges do not change.
    /// </summary>
    internal static class LegacyLearningImporter
    {
        internal static ImportResult Import(string json) => ImportRoot(MiniJson.Parse(json));

        /// <summary>RC172c: the same import from a parsed root ({"Links": [...]}); Core v2's learning store uses it too.</summary>
        internal static ImportResult ImportRoot(object root)
        {
            var result = new ImportResult { Edges = new List<TraversalEdge>() };
            List<object> links = MiniJson.Arr(root, "Links");
            if (links == null) return result;
            int id = 0;
            var unsettled = new List<object>();
            foreach (object link in links)
            {
                result.Read++;
                if (!MiniJson.Bool(link, "HasSettledStart") || !MiniJson.Bool(link, "HasSettledEnd")) { result.SkippedNoSettledPoints++; unsettled.Add(link); continue; }
                if (MiniJson.Bool(link, "Disabled")) { result.SkippedDisabled++; continue; }
                EdgeKind kind = ParseKind(MiniJson.Str(link, "Kind"));
                if (kind == EdgeKind.Unknown) { result.SkippedUnknownKind++; continue; }
                V3 entry = Vec(MiniJson.Obj(link, "SettledStart"));
                V3 exit = Vec(MiniJson.Obj(link, "SettledEnd"));
                V3 approach = Vec(MiniJson.Obj(link, "ApproachDirection"));
                V3 axis = PublishPolicy.AxisFor(kind, entry, exit, approach);
                result.Edges.Add(new TraversalEdge
                {
                    Id = ++id,
                    Key = MiniJson.Str(link, "ExperienceKey") ?? ("legacy-" + id),
                    Kind = kind,
                    Class = PublishPolicy.ClassOf(kind),
                    Entry = entry,
                    Exit = exit,
                    Axis = axis,
                    LearnedDuration = (float)MiniJson.Num(link, "TraversalDuration", 1.0),
                    NativeSuccesses = (int)MiniJson.Num(link, "NativeSuccessCount", 0),
                    Failures = (int)MiniJson.Num(link, "FailedExecutions", 0),
                    Disabled = false,
                    Lane = LaneOf(link, kind, entry, exit),
                    Vault = VaultOf(link, kind),
                    Jump = JumpOf(link, kind),   // RC171
                    Approach = approach, PlayerValidated = MiniJson.Bool(link, "PlayerValidated", true), ObstacleName = ObstacleNameOf(link)   // RC170e
                });
                ReadMotion(result.Edges[result.Edges.Count - 1], link);   // RC171d
                if (WalkLane.HasShape(result.Edges[result.Edges.Count - 1].Lane)) result.ImportedLanes++;
                if (result.Edges[result.Edges.Count - 1].Vault != null) result.ImportedVaults++;
                if (result.Edges[result.Edges.Count - 1].Jump != null) result.ImportedJumps++;   // RC171
                result.Imported++;
            }
            // RC169d: second pass, Walk records with a raw end
            foreach (object link in unsettled)
            {
                if (MiniJson.Bool(link, "Disabled")) continue;
                EdgeKind kind = ParseKind(MiniJson.Str(link, "Kind"));
                if (kind == EdgeKind.Unknown || PublishPolicy.ClassOf(kind) != EdgeClass.Walk) continue;
                int natives = (int)MiniJson.Num(link, "NativeSuccessCount", 0);
                if (natives < RawMinNativeSuccesses) continue;
                V3 entry = Vec(MiniJson.Obj(link, MiniJson.Bool(link, "HasSettledStart") ? "SettledStart" : "RawStart"));
                V3 exit = Vec(MiniJson.Obj(link, MiniJson.Bool(link, "HasSettledEnd") ? "SettledEnd" : "RawEnd"));
                if (float.IsNaN(entry.X) || float.IsNaN(exit.X)) continue;
                if (RepeatsWalkEdge(result.Edges, entry, exit)) continue;
                V3 approach = Vec(MiniJson.Obj(link, "ApproachDirection"));
                result.Edges.Add(new TraversalEdge
                {
                    Id = ++id,
                    Key = MiniJson.Str(link, "ExperienceKey") ?? ("legacy-" + id),
                    Kind = kind,
                    Class = EdgeClass.Walk,
                    Entry = entry,
                    Exit = exit,
                    Axis = PublishPolicy.AxisFor(kind, entry, exit, approach),
                    LearnedDuration = (float)MiniJson.Num(link, "TraversalDuration", 1.0),
                    NativeSuccesses = natives,
                    Failures = (int)MiniJson.Num(link, "FailedExecutions", 0),
                    Disabled = false,
                    RawEndpoints = true,
                    Lane = LaneOf(link, kind, entry, exit),
                    Approach = approach, PlayerValidated = MiniJson.Bool(link, "PlayerValidated", true), ObstacleName = ObstacleNameOf(link)   // RC170e
                });
                ReadMotion(result.Edges[result.Edges.Count - 1], link);   // RC171d
                if (WalkLane.HasShape(result.Edges[result.Edges.Count - 1].Lane)) result.ImportedLanes++;
                result.Imported++;
                result.ImportedRawEndpoints++;
                result.SkippedNoSettledPoints--;
            }
            ImportChains(links, ref result, ref id);
            return result;
        }

        /// <summary>
        /// RC169f: the lane of a Walk-class record (raw start, corridor samples, raw end between the imported entry and
        /// exit). The legacy executor walks these points; RC168 imported only the two ends ("executor parameters stay
        /// in the legacy files"), which lost the passage's shape.
        /// </summary>
        private static List<V3> LaneOf(object link, EdgeKind kind, V3 entry, V3 exit)
        {
            if (PublishPolicy.ClassOf(kind) != EdgeClass.Walk) return null;
            var samples = new List<V3>();
            List<object> raw = MiniJson.Arr(link, "CorridorSamples");
            if (raw != null) foreach (object o in raw) samples.Add(Vec(o as Dictionary<string, object>));
            return WalkLane.Build(entry, exit, Vec(MiniJson.Obj(link, "RawStart")), Vec(MiniJson.Obj(link, "RawEnd")), samples);
        }

        /// <summary>RC170: the native Vault / Climb data of a VaultClimb record, or null (no RawStart, or no NativeVaultParameters).</summary>
        internal static VaultData VaultOf(object link, EdgeKind kind)
        {
            if (PublishPolicy.ClassOf(kind) != EdgeClass.VaultClimb) return null;
            V3 rawStart = Vec(MiniJson.Obj(link, "RawStart")), rawEnd = Vec(MiniJson.Obj(link, "RawEnd"));
            Dictionary<string, object> p = MiniJson.Obj(link, "NativeVaultParameters");
            if (p == null || float.IsNaN(rawStart.X) || float.IsNaN(rawEnd.X)) return null;
            string strategy = MiniJson.Str(p, "Strategy");
            if (strategy != "Vault" && strategy != "Climb") strategy = kind == EdgeKind.Climb ? "Climb" : "Vault";
            Dictionary<string, object> fp = MiniJson.Obj(link, "ObstacleFingerprint");
            return new VaultData
            {
                RawStart = rawStart, RawEnd = rawEnd, VaultingPoint = Vec(MiniJson.Obj(p, "VaultingPoint")),
                Strategy = strategy,
                Height = (float)MiniJson.Num(p, "VaultingHeight"), Length = (float)MiniJson.Num(p, "VaultingLength"),
                BehindRatio = (float)MiniJson.Num(p, "BehindObstacleRatio", 0.0), ForwardVelocity = (float)MiniJson.Num(p, "AbsoluteForwardVelocity", 0.0),
                DemonstratedSpeed = (float)MiniJson.Num(p, "DemonstratedVaultingSpeed", 0.0),
                ObstacleSize = fp != null ? Vec(MiniJson.Obj(fp, "BoundsSize")) : new V3(float.NaN, float.NaN, float.NaN),
                ObstacleName = fp != null ? MiniJson.Str(fp, "Name") : null,
                ApproachMode = MiniJson.Str(link, "ApproachMode")
            };
        }

        /// <summary>RC171: the native Jump data of a Jump record, or null (no RawStart or RawEnd).</summary>
        internal static JumpData JumpOf(object link, EdgeKind kind)
        {
            if (PublishPolicy.ClassOf(kind) != EdgeClass.Jump) return null;
            V3 rawStart = Vec(MiniJson.Obj(link, "RawStart")), rawEnd = Vec(MiniJson.Obj(link, "RawEnd"));
            if (float.IsNaN(rawStart.X) || float.IsNaN(rawEnd.X)) return null;
            string mode = MiniJson.Str(link, "ApproachMode");
            return new JumpData
            {
                RawStart = rawStart, RawEnd = rawEnd,
                ApproachMode = mode == "Sprint" ? "Sprint" : "Run",   // a Walk or missing gait jumps from Run (EFT needs Run or Sprint)
                ApproachSpeed = (float)MiniJson.Num(link, "ApproachSpeed", 0.0)
            };
        }

        /// <summary>
        /// RC171d: what the learning audit reads of a record: RequiredPose (WalkThrough only; an invalid pose is standing,
        /// FollowerCapabilityPosturePolicy.Normalize), ApproachMode, ApproachSpeed and the raw ends.
        /// </summary>
        internal static void ReadMotion(TraversalEdge e, object link)
        {
            float pose = (float)MiniJson.Num(link, "RequiredPose", 1.0);
            e.Pose = e.Kind == EdgeKind.WalkThrough && !float.IsNaN(pose) && !float.IsInfinity(pose) && pose >= 0f && pose <= 1f ? pose : 1f;
            e.ApproachMode = MiniJson.Str(link, "ApproachMode");
            e.ApproachSpeed = (float)MiniJson.Num(link, "ApproachSpeed");
            e.RawStart = Vec(MiniJson.Obj(link, "RawStart"));
            e.RawEnd = Vec(MiniJson.Obj(link, "RawEnd"));
        }

        /// <summary>RC170e: the recorded obstacle's name (ObstacleFingerprint.Name), or null.</summary>
        internal static string ObstacleNameOf(object link)
        {
            Dictionary<string, object> fp = MiniJson.Obj(link, "ObstacleFingerprint");
            string name = fp != null ? MiniJson.Str(fp, "Name") : null;
            return string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary>
        /// RC170e: the legacy skill evidence ({map}.skillevidence.json "Records", read only) by ExperienceKey: the real
        /// native attempts and failures (nativeproven.json's FailedExecutions is never filled).
        /// </summary>
        internal static Dictionary<string, SkillEvidence> ReadEvidence(string json)
        {
            var d = new Dictionary<string, SkillEvidence>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json)) return d;
            List<object> records = MiniJson.Arr(MiniJson.Parse(json), "Records");
            if (records == null) return d;
            foreach (object r in records)
            {
                string key = MiniJson.Str(r, "ExperienceKey");
                if (string.IsNullOrEmpty(key)) continue;
                d[key] = new SkillEvidence
                {
                    Attempts = Math.Max(0, (int)MiniJson.Num(r, "NativeAttempts", 0)),
                    Successes = Math.Max(0, (int)MiniJson.Num(r, "NativeSuccesses", 0)),
                    Failures = Math.Max(0, (int)MiniJson.Num(r, "NativeFailures", 0)),
                    Consecutive = Math.Max(0, (int)MiniJson.Num(r, "ConsecutiveNativeFailures", 0))
                };
            }
            return d;
        }

        /// <summary>RC169e: minimum walks for each record of a Walk -> Drop chain.</summary>
        internal const int ChainMinNativeSuccesses = 3;
        internal const float ChainJoinMetres = 0.75f;
        internal const float ChainJoinVertical = 0.5f;
        internal const float ChainLateralMetres = 0.6f;

        private sealed class ChainPart
        {
            public V3 Start, End;
            public bool StartRaw, EndRaw;
            public int Natives, Failures;
            public float Duration;
            public string Key;
        }

        /// <summary>
        /// RC169e third pass: a WalkThrough record whose end joins the start of a DropDown record (the slope at
        /// (-142, 11) on Customs: a 1.8 m walk over a NavMesh gap onto a ledge, then a 2.2 m drop, 387 and 122 walks;
        /// the junction on the ledge is not on the NavMesh, so neither record could be a link on its own). The two
        /// become one Drop link from the walk's start to the drop's end when the junction lies on that line, so the
        /// Drop executor's straight line passes through it. Only chains whose junction never settled (the body kept
        /// moving: a real chain) are joined, one per walk record (its most-walked drop). Ids follow the raw-end edges.
        /// </summary>
        private static void ImportChains(List<object> links, ref ImportResult result, ref int id)
        {
            var walks = new List<ChainPart>();
            var drops = new List<ChainPart>();
            foreach (object link in links)
            {
                if (MiniJson.Bool(link, "Disabled")) continue;
                EdgeKind kind = ParseKind(MiniJson.Str(link, "Kind"));
                if (kind == EdgeKind.Unknown) continue;
                EdgeClass c = PublishPolicy.ClassOf(kind);
                if (c != EdgeClass.Walk && c != EdgeClass.Drop) continue;
                int natives = (int)MiniJson.Num(link, "NativeSuccessCount", 0);
                if (natives < ChainMinNativeSuccesses) continue;
                bool startSettled = MiniJson.Bool(link, "HasSettledStart"), endSettled = MiniJson.Bool(link, "HasSettledEnd");
                var part = new ChainPart
                {
                    Start = Vec(MiniJson.Obj(link, startSettled ? "SettledStart" : "RawStart")),
                    End = Vec(MiniJson.Obj(link, endSettled ? "SettledEnd" : "RawEnd")),
                    StartRaw = !startSettled, EndRaw = !endSettled,
                    Natives = natives, Failures = (int)MiniJson.Num(link, "FailedExecutions", 0),
                    Duration = (float)MiniJson.Num(link, "TraversalDuration", 1.0),
                    Key = MiniJson.Str(link, "ExperienceKey")
                };
                if (float.IsNaN(part.Start.X) || float.IsNaN(part.End.X)) continue;
                (c == EdgeClass.Walk ? walks : drops).Add(part);
            }
            foreach (ChainPart w in walks)
            {
                // the most-walked drop that continues this walk (one chain per walk record)
                ChainPart d = null;
                foreach (ChainPart candidate in drops)
                {
                    if (!(w.EndRaw || candidate.StartRaw)) continue;
                    if (!ChainJoins(w.End, candidate.Start)) continue;
                    if (!ChainStraight(w.Start, w.End, candidate.End)) continue;
                    V3 s = candidate.End - w.Start;
                    if (!PublishPolicy.SpanPlausible(EdgeClass.Drop, s.PlanarLength, s.Y)) continue;
                    if (d == null || candidate.Natives > d.Natives) d = candidate;
                }
                if (d == null) continue;
                {
                    V3 entry = w.Start, exit = d.End;
                    V3 span = exit - entry;
                    if (RepeatsEdge(result.Edges, EdgeClass.Drop, entry, exit)) continue;
                    result.Edges.Add(new TraversalEdge
                    {
                        Id = ++id,
                        Key = (w.Key ?? "walk") + "+" + (d.Key ?? "drop"),
                        Kind = EdgeKind.DropDown,
                        Class = EdgeClass.Drop,
                        Entry = entry,
                        Exit = exit,
                        Axis = span.PlanarUnit,
                        LearnedDuration = w.Duration + d.Duration,
                        NativeSuccesses = Math.Min(w.Natives, d.Natives),
                        Failures = w.Failures + d.Failures,
                        Disabled = false,
                        RawEndpoints = w.StartRaw || d.EndRaw,
                        Chain = "walk+drop"
                    });
                    result.Imported++;
                    result.ImportedChains++;
                }
            }
        }

        /// <summary>The walk's end and the drop's start are the same place.</summary>
        internal static bool ChainJoins(V3 walkEnd, V3 dropStart)
            => (walkEnd - dropStart).PlanarLength <= ChainJoinMetres && Math.Abs(walkEnd.Y - dropStart.Y) <= ChainJoinVertical;

        /// <summary>The junction lies between start and end, within <see cref="ChainLateralMetres"/> of the straight line.</summary>
        internal static bool ChainStraight(V3 start, V3 junction, V3 end)
        {
            V3 span = end - start;
            float length = span.PlanarLength;
            if (length < 1e-3f) return false;
            V3 u = span.PlanarUnit;
            V3 r = junction - start;
            float along = r.X * u.X + r.Z * u.Z;
            float lateral = Math.Abs(r.X * -u.Z + r.Z * u.X);
            return along > 0f && along < length && lateral <= ChainLateralMetres;
        }

        /// <summary>RC169d: minimum walks for a WalkThrough record with a raw (unsettled) end.</summary>
        internal const int RawMinNativeSuccesses = 3;
        internal const float RepeatMetres = 0.75f;

        /// <summary>Does an imported Walk edge already run between (about) these two points in this direction?</summary>
        internal static bool RepeatsWalkEdge(List<TraversalEdge> edges, V3 entry, V3 exit) => RepeatsEdge(edges, EdgeClass.Walk, entry, exit);

        /// <summary>RC169e: the same for any class.</summary>
        internal static bool RepeatsEdge(List<TraversalEdge> edges, EdgeClass cls, V3 entry, V3 exit)
        {
            foreach (TraversalEdge e in edges)
            {
                if (e.Class != cls) continue;
                if (Near(e.Entry, entry) && Near(e.Exit, exit)) return true;
            }
            return false;
        }

        private static bool Near(V3 a, V3 b) => (a - b).PlanarLength <= RepeatMetres && Math.Abs(a.Y - b.Y) <= 0.5f;

        internal static EdgeKind ParseKind(string kind)
        {
            switch (kind)
            {
                case "WalkThrough": return EdgeKind.WalkThrough;
                case "PhysicalCorridor": return EdgeKind.PhysicalCorridor;
                case "DropDown": return EdgeKind.DropDown;
                case "Vault": return EdgeKind.Vault;
                case "Climb": return EdgeKind.Climb;
                case "Jump": return EdgeKind.Jump;
                default: return EdgeKind.Unknown;
            }
        }

        private static V3 Vec(Dictionary<string, object> o) =>
            o == null ? new V3(float.NaN, float.NaN, float.NaN)
                : new V3((float)MiniJson.Num(o, "x"), (float)MiniJson.Num(o, "y"), (float)MiniJson.Num(o, "z"));
    }

    /// <summary>
    /// RC166 pure publishing rules (architecture 2.1 problem 7 and 2.3), offline-tested.
    /// </summary>
    internal static class PublishPolicy
    {
        internal static EdgeClass ClassOf(EdgeKind kind)
        {
            switch (kind)
            {
                case EdgeKind.DropDown: return EdgeClass.Drop;
                case EdgeKind.Vault:
                case EdgeKind.Climb: return EdgeClass.VaultClimb;
                case EdgeKind.Jump: return EdgeClass.Jump;
                default: return EdgeClass.Walk;
            }
        }

        /// <summary>Planar travel axis: entry to exit; for short vault/climb/jump the learned approach direction.</summary>
        internal static V3 AxisFor(EdgeKind kind, V3 entry, V3 exit, V3 approach)
        {
            V3 span = (exit - entry).PlanarUnit;
            bool approachValid = !float.IsNaN(approach.X) && approach.PlanarLength > 0.5f;
            if ((kind == EdgeKind.Vault || kind == EdgeKind.Climb || kind == EdgeKind.Jump) && approachValid &&
                ((exit - entry).PlanarLength < 0.6f || (span.X * approach.PlanarUnit.X + span.Z * approach.PlanarUnit.Z) > 0.3f))
                return approach.PlanarUnit;
            return span.PlanarLength > 0.5f ? span : (approachValid ? approach.PlanarUnit : span);
        }

        /// <summary>RC172c: legacy native successes + Core v2 crossings (learning store + this release's ledger).</summary>
        internal static int Proofs(TraversalEdge e)
            => Math.Max(0, e.NativeSuccesses) + Math.Max(0, e.CoreV2Proofs) + (e.HasV2 ? Math.Max(0, e.V2.Crossed) : 0);

        /// <summary>Minimum native successes before an edge may be published.</summary>
        internal static int MinNativeSuccesses(EdgeClass c) => c == EdgeClass.Walk ? 1 : c == EdgeClass.Jump ? 3 : 2;

        /// <summary>Plausible planar span and height change per class; legacy data holds a few chained or
        /// corrupt records hundreds of metres long that must never become a link.</summary>
        internal static bool SpanPlausible(EdgeClass c, float planar, float dy)
        {
            if (float.IsNaN(planar) || float.IsNaN(dy)) return false;
            switch (c)
            {
                case EdgeClass.Walk: return planar <= 15f && (Math.Abs(dy) <= 3f || WalkRampPlausible(planar, dy));
                case EdgeClass.Drop: return planar <= 8f && dy <= 0.5f && dy >= -12f;
                case EdgeClass.VaultClimb: return planar <= 4f && dy <= 3f && dy >= -4f;
                case EdgeClass.Jump: return planar <= 9f && Math.Abs(dy) <= 3f;
                default: return false;
            }
        }

        /// <summary>
        /// RC188: the span gate of a record Core v2 recorded itself (<paramref name="captured"/>: the learning store, this raid's
        /// demonstrations): what the recorder can keep (CapturePolicy.WalkSpanMax / AirSpan), so a demonstration it kept is
        /// never refused later for its size. Legacy records keep the plain gate above.
        /// </summary>
        internal static bool SpanPlausible(EdgeClass c, float planar, float dy, bool captured)
        {
            if (!captured || float.IsNaN(planar) || float.IsNaN(dy)) return SpanPlausible(c, planar, dy);
            switch (c)
            {
                case EdgeClass.Walk: return planar <= Follow.CapturePolicy.WalkSpanMax && (Math.Abs(dy) <= 3f || WalkRampPlausible(planar, dy));
                case EdgeClass.Drop: return Follow.CapturePolicy.AirSpan(false, planar, dy);
                case EdgeClass.Jump: return Follow.CapturePolicy.AirSpan(true, planar, dy);
                default: return SpanPlausible(c, planar, dy);
            }
        }

        /// <summary>
        /// RC173d: a walked ramp may climb more than 3 m when its slope is one a body walks up. Raid 20261118-230254
        /// (Customs): the double-plank WalkThrough (#198 up, #199 down, 181 and 128 native successes) climbs 3.5 m over
        /// 6.8 m and was never published ("spanImplausible"); the followers' trail refused the player's crossings the same
        /// way and they took the 46 - 59 m way round, both directions. Up to 6 m, at most 0.75 m up per metre (37 degrees).
        /// </summary>
        internal const float WalkRampMaxRise = 6f, WalkRampMaxSlope = 0.75f;

        internal static bool WalkRampPlausible(float planar, float dy)
            => !float.IsNaN(planar) && !float.IsNaN(dy) && planar > 0f && Math.Abs(dy) <= WalkRampMaxRise && Math.Abs(dy) <= WalkRampMaxSlope * planar;

        internal static float StagingBack(EdgeClass c) => c == EdgeClass.Walk ? 1.0f : c == EdgeClass.Drop ? 1.0f : c == EdgeClass.Jump ? 2.0f : 1.3f;
        internal static float SettleAhead(EdgeClass c) => c == EdgeClass.Walk ? 0.8f : 1.2f;

        /// <summary>Learning-quality gate (before any geometry): reason or null.</summary>
        internal static string Eligibility(TraversalEdge e)
        {
            e.Trial = false;   // RC181: decided below
            if (e.Disabled) return "disabled";
            if (e.Quarantine != null) return e.Quarantine;   // RC170e: LearningHygiene at import
            string confidence = EdgeConfidencePolicy.PublishGate(e);   // RC174: a rescue candidate, a NavMesh re-proof
            if (confidence != null) return confidence;
            // RC172c: the proofs are the legacy native successes + Core v2's own crossings (its learning store and, in this
            // release, its outcome ledger), against the same minimum as before
            // RC181 trial links: the crossings of older releases count, and below the minimum the edge is a trial link
            // unless it failed twice (TrialLinkPolicy; "tooFewNativeSuccesses" up to RC180)
            int proofs = TrialLinkPolicy.Proofs(Proofs(e), e.PriorCrossed);
            if (TrialLinkPolicy.IsTrial(proofs, MinNativeSuccesses(e.Class)))
            {
                if (e.FromRescue) return "tooFewNativeSuccesses";   // a zero-shot rescue is the agent's own try, never a trial for every bot
                string trialGate = TrialLinkPolicy.Gate(e.Failures + e.LedgerFailures);
                if (trialGate != null) return trialGate;
                e.Trial = true;
            }
            int attempts = proofs + e.Failures;
            if (e.Class != EdgeClass.Walk && attempts >= 5 && (float)e.Failures / attempts > 0.2f) return "failureRateTooHigh";
            V3 span = e.Exit - e.Entry;
            if (e.Legs != null)
            {
                // RC175a: a leg-chain link is as plausible as each of its legs (a Climb + Climb rises more than one Climb)
                foreach (TraversalEdge leg in e.Legs)
                {
                    V3 ls = leg.Exit - leg.Entry;
                    if (!SpanPlausible(leg.Class, ls.PlanarLength, ls.Y, leg.FromCandidate)) return "spanImplausible";   // RC188
                }
            }
            else if (!SpanPlausible(e.Class, span.PlanarLength, span.Y, e.FromCandidate)) return "spanImplausible";   // RC188: Core v2's own records by its recorder's reach
            // RC170: a Vault / Climb link needs the learned animator parameters the native action is started with
            if (e.Class == EdgeClass.VaultClimb && (e.Vault == null || !Agent.VaultClimbPolicy.ParametersValid(e.Vault.Height, e.Vault.Length))) return "vaultParametersInvalid";
            // RC171: a Jump link needs the takeoff and landing points the executor runs to
            if (e.Class == EdgeClass.Jump && e.Jump == null) return "jumpDataMissing";
            return null;
        }

        /// <summary>
        /// RC171h: a crouch Walk link: walked at the crouch pace (PosturePolicy.CostDuration; RC175c: 1.25 m/s, was the 0.8 speed cap) and a bonus of 2
        /// (between Walk 1 and Drop 3), so it is taken only where it saves a real detour.
        /// </summary>
        internal static float CostMetres(EdgeClass c, bool crouch, float duration, float planarLength, int successes, int failures)
        {
            if (!crouch || c != EdgeClass.Walk) return CostMetres(c, duration, successes, failures);
            int attempts = successes + failures;
            float failRate = attempts > 0 ? (float)failures / attempts : 0f;
            return Agent.PosturePolicy.CostDuration(duration, planarLength) * 4.5f + Agent.PosturePolicy.CostBonus + 10f * failRate;
        }

        /// <summary>Equivalent metres for the link (architecture 2.3): duration x 4.5 + class bonus + 10 x failure rate.</summary>
        internal static float CostMetres(EdgeClass c, float duration, int successes, int failures)
        {
            float bonus = c == EdgeClass.Walk ? 1f : c == EdgeClass.Drop ? 3f : c == EdgeClass.VaultClimb ? 4f : 8f;
            int attempts = successes + failures;
            float failRate = attempts > 0 ? (float)failures / attempts : 0f;
            float d = float.IsNaN(duration) || duration <= 0f ? 1f : duration;
            return d * 4.5f + bonus + 10f * failRate;
        }

        /// <summary>
        /// RC175c: the cost the publisher uses - by the bots' own crossing time once 3 are timed (BotPacePolicy), otherwise by
        /// the learned time held to the class's floor (a crouch Walk link by its planar length at the crouch pace, as before).
        /// </summary>
        internal static float CostMetres(EdgeClass c, bool crouch, float learned, float planarLength, int successes, int failures, BotPace pace)
        {
            if (!BotPacePolicy.Timed(pace)) return CostMetres(c, crouch, BotPacePolicy.Prior(c, learned), planarLength, successes, failures);
            if (!crouch || c != EdgeClass.Walk) return CostMetres(c, pace.Seconds, successes, failures);
            int attempts = successes + failures;
            float failRate = attempts > 0 ? (float)failures / attempts : 0f;
            return pace.Seconds * 4.5f + Agent.PosturePolicy.CostBonus + 10f * failRate;
        }

        /// <summary>Unity link cost = link length x costModifier.</summary>
        internal static float CostModifier(float costMetres, float linkLength) => costMetres / Math.Max(0.1f, linkLength);
    }
}
