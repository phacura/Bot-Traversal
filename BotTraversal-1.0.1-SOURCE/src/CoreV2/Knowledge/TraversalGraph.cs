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

        // Filled by the validator (main thread).
        public V3 StagingIn, SettleOut;
        public bool Validated, Publishable;
        public string Reason = "notValidated";
        public float BaselinePathLength = float.PositiveInfinity;
        public string BaselineStatus = "none";
    }

    internal struct ImportResult
    {
        public List<TraversalEdge> Edges;
        public int Read, Imported, SkippedNoSettledPoints, SkippedDisabled, SkippedUnknownKind;
        public int ImportedRawEndpoints;   // RC169d: part of Imported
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
        internal static ImportResult Import(string json)
        {
            var result = new ImportResult { Edges = new List<TraversalEdge>() };
            object root = MiniJson.Parse(json);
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
                    Disabled = false
                });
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
                    RawEndpoints = true
                });
                result.Imported++;
                result.ImportedRawEndpoints++;
                result.SkippedNoSettledPoints--;
            }
            return result;
        }

        /// <summary>RC169d: minimum walks for a WalkThrough record with a raw (unsettled) end.</summary>
        internal const int RawMinNativeSuccesses = 3;
        internal const float RepeatMetres = 0.75f;

        /// <summary>Does an imported Walk edge already run between (about) these two points in this direction?</summary>
        internal static bool RepeatsWalkEdge(List<TraversalEdge> edges, V3 entry, V3 exit)
        {
            foreach (TraversalEdge e in edges)
            {
                if (e.Class != EdgeClass.Walk) continue;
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

        /// <summary>Minimum native successes before an edge may be published.</summary>
        internal static int MinNativeSuccesses(EdgeClass c) => c == EdgeClass.Walk ? 1 : c == EdgeClass.Jump ? 3 : 2;

        /// <summary>Plausible planar span and height change per class; legacy data holds a few chained or
        /// corrupt records hundreds of metres long that must never become a link.</summary>
        internal static bool SpanPlausible(EdgeClass c, float planar, float dy)
        {
            if (float.IsNaN(planar) || float.IsNaN(dy)) return false;
            switch (c)
            {
                case EdgeClass.Walk: return planar <= 15f && Math.Abs(dy) <= 3f;
                case EdgeClass.Drop: return planar <= 8f && dy <= 0.5f && dy >= -12f;
                case EdgeClass.VaultClimb: return planar <= 4f && dy <= 3f && dy >= -4f;
                case EdgeClass.Jump: return planar <= 9f && Math.Abs(dy) <= 3f;
                default: return false;
            }
        }

        internal static float StagingBack(EdgeClass c) => c == EdgeClass.Walk ? 1.0f : c == EdgeClass.Drop ? 1.0f : c == EdgeClass.Jump ? 2.0f : 1.3f;
        internal static float SettleAhead(EdgeClass c) => c == EdgeClass.Walk ? 0.8f : 1.2f;

        /// <summary>Learning-quality gate (before any geometry): reason or null.</summary>
        internal static string Eligibility(TraversalEdge e)
        {
            if (e.Disabled) return "disabled";
            if (e.NativeSuccesses < MinNativeSuccesses(e.Class)) return "tooFewNativeSuccesses";
            int attempts = e.NativeSuccesses + e.Failures;
            if (e.Class != EdgeClass.Walk && attempts >= 5 && (float)e.Failures / attempts > 0.2f) return "failureRateTooHigh";
            V3 span = e.Exit - e.Entry;
            if (!SpanPlausible(e.Class, span.PlanarLength, span.Y)) return "spanImplausible";
            return null;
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

        /// <summary>Unity link cost = link length x costModifier.</summary>
        internal static float CostModifier(float costMetres, float linkLength) => costMetres / Math.Max(0.1f, linkLength);
    }
}
