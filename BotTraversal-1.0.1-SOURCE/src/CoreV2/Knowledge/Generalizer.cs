#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC174: what the generalizer proposes for one measured obstacle (Ok false: Refused says why).</summary>
    internal struct RescuePlan
    {
        public bool Ok;
        public string Refused;
        public string Strategy;            // Walk / Vault / Climb
        public EdgeClass Class;
        public float Estimate, Similarity, Feasibility, Score;
        public TemplateGroup Template;     // null: only the legacy prior
        public string TemplateKey => Template?.Key;
    }

    /// <summary>
    /// RC174 (architecture 8.3): zero-shot generalization. An obstacle measured in front of a stuck body (ObstacleProbe) is
    /// matched against the template library: the action its shape calls for, whether the body can do it there
    /// (feasibility), how alike the best template of that action is (similarity) and how often that template crossed
    /// natively (estimate). Score = estimate x similarity x feasibility; the ladder runs ZeroShotRescue only at 0.6 or more
    /// (FailureLadder.RescueMinSuccessEstimate). Nothing here is fixed to one place, link or map.
    /// </summary>
    internal static class Generalizer
    {
        internal const float WalkMaxHeight = 0.35f;          // a step a walking body takes
        internal const float MaxHeight = 1.5f;               // above: nothing native climbs it
        internal const float ClimbLandingTolerance = 0.35f;  // landing this close to the top: the body ends on the top (Climb)
        internal const float WalkMaxLandingDy = 0.6f;
        internal const float VaultHeadroom = 0.9f, ClimbHeadroom = 1.5f;
        internal const float MinRoomBehind = 0.6f;
        internal const float MaxFaceDistance = 1.5f;
        internal const float PriorOnlySimilarity = 0.6f;     // no template of the action: the prior alone (0.6 x estimate < 0.6)
        internal const float MinScore = 0.6f;                // = FailureLadder.RescueMinSuccessEstimate (pinned by QA)

        /// <summary>The action an obstacle's shape calls for, or null with the refusal.</summary>
        internal static string StrategyFor(in ObstacleMeasure m, out string refused)
        {
            refused = null;
            if (!m.Hit)
            {
                if (Finite(m.LandingDy) && Math.Abs(m.LandingDy) <= WalkMaxLandingDy && m.LandingOnNavMesh) return "Walk";
                refused = Finite(m.LandingDy) ? "noFaceLandingTooFar" : "noFaceNoLanding";
                return null;
            }
            if (!Finite(m.Height)) { refused = "heightUnknown"; return null; }
            if (m.Height <= WalkMaxHeight) return "Walk";
            if (m.Height > MaxHeight) { refused = "tooHigh"; return null; }
            if (Finite(m.LandingDy) && m.LandingDy >= m.Height - ClimbLandingTolerance) return "Climb";
            if (!Finite(m.LandingDy) && m.TopOnNavMesh) return "Climb";
            return "Vault";
        }

        /// <summary>0 or 1: the body can do the action here (a landing on the NavMesh, the headroom, a run-in, the face in reach).</summary>
        internal static float Feasibility(in ObstacleMeasure m, string strategy, out string why)
        {
            why = null;
            if (strategy == null) { why = "noStrategy"; return 0f; }
            if (m.Hit && !(m.FaceDistance <= MaxFaceDistance)) { why = "faceOutOfReach"; return 0f; }
            if (Finite(m.RoomBehind) && m.RoomBehind < MinRoomBehind) { why = "noRoomBehind"; return 0f; }
            switch (strategy)
            {
                case "Walk":
                    if (!m.LandingOnNavMesh) { why = "landingOffNavMesh"; return 0f; }
                    return 1f;
                case "Vault":
                    if (!m.LandingOnNavMesh) { why = "landingOffNavMesh"; return 0f; }
                    if (!(m.Headroom >= VaultHeadroom)) { why = "headroomLow"; return 0f; }
                    return 1f;
                case "Climb":
                    if (!m.TopOnNavMesh && !m.LandingOnNavMesh) { why = "topOffNavMesh"; return 0f; }
                    if (!(m.Headroom >= ClimbHeadroom)) { why = "headroomLow"; return 0f; }
                    return 1f;
                default:
                    why = "unknownStrategy";
                    return 0f;
            }
        }

        /// <summary>The signature compared against the templates (a Walk's thickness is its span, not an obstacle: left out).</summary>
        internal static ObstacleSignature SignatureFor(in ObstacleMeasure m, string strategy)
        {
            ObstacleSignature s = ObstacleSignature.Of(in m);
            if (strategy == "Walk") s.Thickness = float.NaN;
            return s;
        }

        internal static RescuePlan Plan(in ObstacleMeasure m, IList<TemplateGroup> library, IDictionary<string, LegacyPrior> priors)
        {
            var plan = new RescuePlan();
            string strategy = StrategyFor(in m, out string refused);
            if (strategy == null) { plan.Refused = refused; return plan; }
            plan.Strategy = strategy;
            plan.Class = TemplateLibrary.ClassOfStrategy(strategy);
            plan.Feasibility = Feasibility(in m, strategy, out string why);
            LegacyPrior prior = default(LegacyPrior);
            if (priors != null) priors.TryGetValue(strategy, out prior);
            ObstacleSignature sig = SignatureFor(in m, strategy);
            float bestScore = -1f;
            if (library != null)
                foreach (TemplateGroup g in library)
                {
                    if (g == null || g.Strategy != strategy) continue;
                    ObstacleSignature t = g.Signature;
                    if (strategy == "Walk") t.Thickness = float.NaN;
                    float similarity = ObstacleSignature.Similarity(in sig, in t);
                    float estimate = TemplateLibrary.Estimate(g.Attempts, g.Successes, prior);
                    float score = estimate * similarity;
                    if (score > bestScore) { bestScore = score; plan.Template = g; plan.Similarity = similarity; plan.Estimate = estimate; }
                }
            if (plan.Template == null)
            {
                plan.Similarity = PriorOnlySimilarity;
                plan.Estimate = TemplateLibrary.Estimate(0, 0, prior);
            }
            plan.Score = plan.Estimate * plan.Similarity * plan.Feasibility;
            if (plan.Feasibility <= 0f) { plan.Refused = why; return plan; }
            if (plan.Score < MinScore) { plan.Refused = plan.Template == null ? "noTemplate" : "scoreLow"; return plan; }
            plan.Ok = true;
            return plan;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>
    /// RC174: the temporary edge of a zero-shot rescue. Built from the measured obstacle and the chosen template's native
    /// parameters (medians), held by the agent alone (never published, on no path). One native success makes it a
    /// candidate in Core v2's learning store (CandidateBook, "CoreV2Rescue"): published only after
    /// <see cref="EdgeConfidencePolicy.RescueMinProofs"/> crossings, like any learned edge.
    /// </summary>
    internal static class RescueEdges
    {
        internal const int IdBase = 1500000;   // TrailEdges.IsTrail (temporary), not IsLane
        internal const float EntryBackMetres = 0.5f;
        internal const float ClimbOnTopMetres = 0.3f;
        internal const float VaultLengthDefault = 0.1f, ClimbLengthMax = 0.8f;
        internal const float VaultSpeedDefault = 1.25f, ClimbSpeedDefault = 1.1f;
        internal const float VaultDurationDefault = 0.7f, ClimbDurationDefault = 1.2f;

        internal static bool IsRescue(int id) => id >= IdBase && id < Follow.TrailEdges.LaneIdBase;

        /// <summary>The edge for a plan (null with the reason when the measure cannot make one).</summary>
        internal static TraversalEdge Build(in ObstacleMeasure m, in RescuePlan plan, int id, out string reason)
        {
            reason = null;
            if (!plan.Ok) { reason = plan.Refused ?? "notPlanned"; return null; }
            V3 axis = m.Axis.PlanarUnit;
            if (axis.PlanarLength < 0.5f) { reason = "noAxis"; return null; }
            V3 entry = m.Hit ? Flat(m.FacePoint - axis * EntryBackMetres, m.Body.Y) : m.Body;
            V3 exit;
            if (plan.Strategy == "Climb") exit = m.TopPoint + axis * Math.Min(ClimbOnTopMetres, Finite(m.Thickness) ? m.Thickness * 0.5f : ClimbOnTopMetres);
            else exit = m.Landing;
            if (!Finite(exit.X) || !Finite(entry.X)) { reason = "noEnds"; return null; }
            TemplateGroup t = plan.Template;
            var e = new TraversalEdge
            {
                Id = id, Key = "rescue:" + (id - IdBase), Class = plan.Class,
                Kind = plan.Strategy == "Climb" ? EdgeKind.Climb : plan.Strategy == "Vault" ? EdgeKind.Vault : EdgeKind.WalkThrough,
                Entry = entry, Exit = exit, Axis = axis, Approach = axis,
                Chain = "rescue", RawEndpoints = true, RawStart = entry, RawEnd = exit,
                PlayerValidated = false, ObstacleName = m.Collider, FromRescue = true
            };
            if (plan.Class == EdgeClass.VaultClimb)
            {
                bool climb = plan.Strategy == "Climb";
                e.Vault = new VaultData
                {
                    RawStart = entry, RawEnd = exit, VaultingPoint = m.TopPoint, Strategy = plan.Strategy,
                    Height = m.Height,
                    Length = Or(t?.Length, climb ? Math.Min(ClimbLengthMax, Math.Max(0.1f, Finite(m.Thickness) ? m.Thickness : 0.3f)) : VaultLengthDefault),
                    BehindRatio = Or(t?.BehindRatio, -1f), ForwardVelocity = Or(t?.ForwardVelocity, 0f),
                    DemonstratedSpeed = Or(t?.DemonstratedSpeed, climb ? ClimbSpeedDefault : VaultSpeedDefault),
                    ObstacleSize = new V3(float.NaN, float.NaN, float.NaN), ObstacleName = m.Collider
                };
                e.LearnedDuration = Or(t?.Duration, climb ? ClimbDurationDefault : VaultDurationDefault);
            }
            else
            {
                e.Lane = WalkLane.Build(entry, exit, entry, exit, null);
                e.LearnedDuration = Math.Max(0.5f, (exit - entry).PlanarLength / 1.5f);
            }
            reason = Follow.TrailEdges.Eligibility(e);
            return reason == null ? e : null;
        }

        /// <summary>
        /// The record a rescue crossing leaves in Core v2's learning store: the legacy nativeproven.json form the importer
        /// reads back (CandidateBook.Merge), marked "CoreV2Rescue". No ExperienceKey: the store keys it by place.
        /// </summary>
        internal static Dictionary<string, object> Record(TraversalEdge e)
        {
            if (e == null) return null;
            var r = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Kind"] = e.Kind.ToString(),
                ["HasSettledStart"] = true, ["HasSettledEnd"] = true,
                ["SettledStart"] = Vec(e.Entry), ["SettledEnd"] = Vec(e.Exit),
                ["RawStart"] = Vec(e.Entry), ["RawEnd"] = Vec(e.Exit),
                ["ApproachDirection"] = Vec(e.Axis),
                ["TraversalDuration"] = (double)e.LearnedDuration,
                ["NativeSuccessCount"] = 0.0, ["FailedExecutions"] = 0.0,
                ["PlayerValidated"] = false,
                ["CoreV2Rescue"] = true
            };
            if (!string.IsNullOrEmpty(e.ObstacleName))
                r["ObstacleFingerprint"] = new Dictionary<string, object>(StringComparer.Ordinal) { ["Name"] = e.ObstacleName };
            if (e.Vault != null)
                r["NativeVaultParameters"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["Strategy"] = e.Vault.Strategy, ["VaultingPoint"] = Vec(e.Vault.VaultingPoint),
                    ["VaultingHeight"] = (double)e.Vault.Height, ["VaultingLength"] = (double)e.Vault.Length,
                    ["BehindObstacleRatio"] = (double)e.Vault.BehindRatio, ["AbsoluteForwardVelocity"] = (double)e.Vault.ForwardVelocity,
                    ["DemonstratedVaultingSpeed"] = (double)e.Vault.DemonstratedSpeed
                };
            return r;
        }

        private static Dictionary<string, object> Vec(V3 v) => new Dictionary<string, object>(StringComparer.Ordinal) { ["x"] = (double)v.X, ["y"] = (double)v.Y, ["z"] = (double)v.Z };

        private static V3 Flat(V3 v, float y) => new V3(v.X, y, v.Z);

        private static float Or(float? v, float fallback) => v.HasValue && Finite(v.Value) ? v.Value : fallback;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
