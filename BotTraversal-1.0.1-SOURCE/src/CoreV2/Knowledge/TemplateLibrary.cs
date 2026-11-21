#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC174 (architecture 8.2): one template - the learned edges of one action (Walk / Vault / Climb / Drop / Jump) whose
    /// obstacles fall in the same height and landing bins, with their native successes and attempts and the native action's
    /// parameters they share (medians, weighted by edge). Only native successes count: a partial crossing is an attempt,
    /// never a success; a teleport is a failure.
    /// </summary>
    internal sealed class TemplateGroup
    {
        public string Key, Strategy;
        public EdgeClass Class;
        public int HeightBin, LandingBin;
        public int Edges, Attempts, Successes, Assisted;
        public float Height = float.NaN, Thickness = float.NaN, LandingDy = float.NaN;
        public float Length = float.NaN, BehindRatio = float.NaN, ForwardVelocity = float.NaN, DemonstratedSpeed = float.NaN, Duration = float.NaN;

        internal ObstacleSignature Signature => ObstacleSignature.Of(Height, Thickness, LandingDy, float.NaN);
    }

    /// <summary>RC174: the legacy follower's per-action totals (global.traversalprofiles.json, read only): the prior.</summary>
    internal struct LegacyPrior
    {
        public int Attempts, Successes;
        public float Rate => Attempts > 0 ? (float)Successes / Attempts : 0f;
    }

    /// <summary>
    /// RC174 (architecture 8.2 / 8.3): the template library. Built each raid from the map's learned edges (legacy records
    /// and Core v2's own outcomes), merged across maps through Data/CoreV2/global.templates.v2.json, with the legacy
    /// follower's global.traversalprofiles.json as a read-only prior whose weight halves every 20 new attempts.
    /// </summary>
    internal static class TemplateLibrary
    {
        internal const int FormatVersion = 1;
        internal const float PriorHalfLifeAttempts = 20f;
        internal const int PriorMaxAttempts = 20;   // the prior counts as at most 20 attempts at its own rate

        internal static string StrategyOf(TraversalEdge e)
        {
            if (e == null) return null;
            switch (e.Class)
            {
                case EdgeClass.VaultClimb: return e.Vault != null && e.Vault.Strategy == "Climb" || e.Vault == null && e.Kind == EdgeKind.Climb ? "Climb" : "Vault";
                case EdgeClass.Drop: return "Drop";
                case EdgeClass.Jump: return "Jump";
                default: return "Walk";
            }
        }

        /// <summary>The legacy profile kinds onto this release's actions (Crouch: a Walk passage, RC171h).</summary>
        internal static string StrategyOfLegacyKind(string kind)
        {
            switch (kind)
            {
                case "Climb": return "Climb";
                case "Vault": return "Vault";
                case "DropDown": return "Drop";
                case "Jump": return "Jump";
                case "WalkThrough":
                case "PhysicalCorridor":
                case "Crouch": return "Walk";
                default: return null;
            }
        }

        internal static EdgeClass ClassOfStrategy(string s) =>
            s == "Vault" || s == "Climb" ? EdgeClass.VaultClimb : s == "Drop" ? EdgeClass.Drop : s == "Jump" ? EdgeClass.Jump : EdgeClass.Walk;

        internal static string KeyOf(string strategy, int heightBin, int landingBin) =>
            strategy + "/h" + heightBin.ToString(CultureInfo.InvariantCulture) + "/l" + landingBin.ToString(CultureInfo.InvariantCulture);

        /// <summary>The native successes and attempts of one edge: the legacy record's evidence and Core v2's own outcomes.</summary>
        internal static void Counts(TraversalEdge e, out int attempts, out int successes, out int assisted)
        {
            LearningHygiene.Counts(e, out int s, out int f);
            successes = Math.Max(0, s) + Math.Max(0, e.CoreV2Proofs);
            attempts = successes + Math.Max(0, f);
            assisted = 0;
            if (e.HasV2)
            {
                successes += Math.Max(0, e.V2.Crossed);
                attempts += Math.Max(0, e.V2.Crossed) + Math.Max(0, e.V2.Failed) + Math.Max(0, e.V2.Partial);
                assisted = Math.Max(0, e.V2.Partial);
            }
        }

        /// <summary>The templates of one map's edges (quarantined and disabled records left out).</summary>
        internal static List<TemplateGroup> Build(IEnumerable<TraversalEdge> edges)
        {
            var groups = new Dictionary<string, TemplateGroup>(StringComparer.Ordinal);
            var samples = new Dictionary<string, List<float[]>>(StringComparer.Ordinal);
            foreach (TraversalEdge e in edges)
            {
                if (e == null || e.Disabled || e.Quarantine != null || e.DuplicateOf >= 0) continue;
                ObstacleSignature sig = ObstacleSignature.OfEdge(e);
                if (sig.HeightBin == int.MinValue || sig.LandingBin == int.MinValue) continue;
                string strategy = StrategyOf(e);
                string key = KeyOf(strategy, sig.HeightBin, sig.LandingBin);
                if (!groups.TryGetValue(key, out TemplateGroup g))
                {
                    groups[key] = g = new TemplateGroup { Key = key, Strategy = strategy, Class = e.Class, HeightBin = sig.HeightBin, LandingBin = sig.LandingBin };
                    samples[key] = new List<float[]>();
                }
                Counts(e, out int a, out int s, out int assisted);
                g.Edges++; g.Attempts += a; g.Successes += s; g.Assisted += assisted;
                VaultData v = e.Vault;
                samples[key].Add(new[]
                {
                    sig.Height, sig.Thickness, sig.LandingDy,
                    v != null ? v.Length : float.NaN, v != null ? v.BehindRatio : float.NaN, v != null ? v.ForwardVelocity : float.NaN,
                    v != null ? v.DemonstratedSpeed : float.NaN, e.LearnedDuration
                });
            }
            var list = new List<TemplateGroup>(groups.Values);
            foreach (TemplateGroup g in list)
            {
                List<float[]> rows = samples[g.Key];
                g.Height = Median(rows, 0); g.Thickness = Median(rows, 1); g.LandingDy = Median(rows, 2);
                g.Length = Median(rows, 3); g.BehindRatio = Median(rows, 4); g.ForwardVelocity = Median(rows, 5);
                g.DemonstratedSpeed = Median(rows, 6); g.Duration = Median(rows, 7);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        /// <summary>The library: every map's templates of one key summed (counts), their parameters weighted by edges.</summary>
        internal static List<TemplateGroup> Merge(IEnumerable<List<TemplateGroup>> maps)
        {
            var merged = new Dictionary<string, TemplateGroup>(StringComparer.Ordinal);
            var weights = new Dictionary<string, float[]>(StringComparer.Ordinal);
            foreach (List<TemplateGroup> map in maps)
            {
                if (map == null) continue;
                foreach (TemplateGroup g in map)
                {
                    if (g == null || g.Key == null) continue;
                    if (!merged.TryGetValue(g.Key, out TemplateGroup m))
                    {
                        merged[g.Key] = m = new TemplateGroup { Key = g.Key, Strategy = g.Strategy, Class = g.Class, HeightBin = g.HeightBin, LandingBin = g.LandingBin };
                        weights[g.Key] = new float[16];
                    }
                    m.Edges += g.Edges; m.Attempts += g.Attempts; m.Successes += g.Successes; m.Assisted += g.Assisted;
                    float[] w = weights[g.Key];
                    Accumulate(w, 0, g.Height, g.Edges); Accumulate(w, 2, g.Thickness, g.Edges); Accumulate(w, 4, g.LandingDy, g.Edges);
                    Accumulate(w, 6, g.Length, g.Edges); Accumulate(w, 8, g.BehindRatio, g.Edges); Accumulate(w, 10, g.ForwardVelocity, g.Edges);
                    Accumulate(w, 12, g.DemonstratedSpeed, g.Edges); Accumulate(w, 14, g.Duration, g.Edges);
                }
            }
            var list = new List<TemplateGroup>(merged.Values);
            foreach (TemplateGroup m in list)
            {
                float[] w = weights[m.Key];
                m.Height = Mean(w, 0); m.Thickness = Mean(w, 2); m.LandingDy = Mean(w, 4); m.Length = Mean(w, 6);
                m.BehindRatio = Mean(w, 8); m.ForwardVelocity = Mean(w, 10); m.DemonstratedSpeed = Mean(w, 12); m.Duration = Mean(w, 14);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        /// <summary>
        /// Architecture 8.3: (successes + 1) / (attempts + 2), with the legacy prior counted as up to 20 attempts at its own
        /// rate, its weight halving every 20 new attempts.
        /// </summary>
        internal static float Estimate(int attempts, int successes, LegacyPrior prior)
        {
            attempts = Math.Max(0, attempts);
            successes = Math.Max(0, Math.Min(successes, attempts));
            float w = Math.Min(prior.Attempts, PriorMaxAttempts) * (float)Math.Pow(0.5, attempts / PriorHalfLifeAttempts);
            return (successes + prior.Rate * w + 1f) / (attempts + w + 2f);
        }

        /// <summary>The legacy follower's totals per action (Successes less its recovery teleports: only native successes).</summary>
        internal static Dictionary<string, LegacyPrior> ParseLegacyProfiles(string json)
        {
            var priors = new Dictionary<string, LegacyPrior>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json)) return priors;
            object root = MiniJson.Parse(json);
            List<object> actions = MiniJson.Arr(root, "Actions");
            if (actions == null) return priors;
            foreach (object o in actions)
            {
                string strategy = StrategyOfLegacyKind(MiniJson.Str(o, "Kind"));
                if (strategy == null) continue;
                int attempts = Math.Max(0, (int)MiniJson.Num(o, "Attempts", 0));
                int successes = Math.Max(0, (int)MiniJson.Num(o, "Successes", 0) - Math.Max(0, (int)MiniJson.Num(o, "RecoveryTeleports", 0)));
                priors.TryGetValue(strategy, out LegacyPrior p);
                p.Attempts += attempts;
                p.Successes += Math.Min(successes, attempts);
                priors[strategy] = p;
            }
            return priors;
        }

        // ---------------- the file (Data/CoreV2/global.templates.v2.json) ----------------

        /// <summary>Per map, its templates (a map's entry is replaced by the raid that played it).</summary>
        internal static Dictionary<string, List<TemplateGroup>> ParseFile(string json)
        {
            var maps = new Dictionary<string, List<TemplateGroup>>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json)) return maps;
            object root = MiniJson.Parse(json);
            Dictionary<string, object> m = MiniJson.Obj(root, "Maps");
            if (m == null) return maps;
            foreach (KeyValuePair<string, object> kv in m)
            {
                List<object> groups = MiniJson.Arr(kv.Value, "Templates");
                if (groups == null) continue;
                var list = new List<TemplateGroup>();
                foreach (object g in groups)
                {
                    string key = MiniJson.Str(g, "Key"), strategy = MiniJson.Str(g, "Strategy");
                    if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(strategy)) continue;
                    list.Add(new TemplateGroup
                    {
                        Key = key, Strategy = strategy, Class = ClassOfStrategy(strategy),
                        HeightBin = (int)MiniJson.Num(g, "HeightBin", 0), LandingBin = (int)MiniJson.Num(g, "LandingBin", 0),
                        Edges = (int)MiniJson.Num(g, "Edges", 0), Attempts = (int)MiniJson.Num(g, "Attempts", 0),
                        Successes = (int)MiniJson.Num(g, "Successes", 0), Assisted = (int)MiniJson.Num(g, "Assisted", 0),
                        Height = F(g, "Height"), Thickness = F(g, "Thickness"), LandingDy = F(g, "LandingDy"), Length = F(g, "Length"),
                        BehindRatio = F(g, "BehindRatio"), ForwardVelocity = F(g, "ForwardVelocity"), DemonstratedSpeed = F(g, "DemonstratedSpeed"),
                        Duration = F(g, "Duration")
                    });
                }
                maps[kv.Key] = list;
            }
            return maps;
        }

        internal static string ToJson(Dictionary<string, List<TemplateGroup>> maps, string release)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(FormatVersion).Append(",\n  \"Release\": \"").Append(release ?? "").Append("\",\n");
            sb.Append("  \"Note\": \"RC174 template library (architecture 8.2). Built from each map's learned edges; only native successes count. global.traversalprofiles.json is read only (the prior).\",\n");
            sb.Append("  \"Maps\": {");
            var names = new List<string>(maps.Keys);
            names.Sort(StringComparer.Ordinal);
            bool firstMap = true;
            foreach (string name in names)
            {
                sb.Append(firstMap ? "\n    \"" : ",\n    \"").Append(name.Replace("\"", "")).Append("\": { \"Templates\": [");
                firstMap = false;
                bool first = true;
                foreach (TemplateGroup g in maps[name])
                {
                    sb.Append(first ? "\n      " : ",\n      ");
                    first = false;
                    sb.Append("{\"Key\": \"").Append(g.Key).Append("\", \"Strategy\": \"").Append(g.Strategy).Append("\", \"HeightBin\": ").Append(g.HeightBin)
                      .Append(", \"LandingBin\": ").Append(g.LandingBin).Append(", \"Edges\": ").Append(g.Edges).Append(", \"Attempts\": ").Append(g.Attempts)
                      .Append(", \"Successes\": ").Append(g.Successes).Append(", \"Assisted\": ").Append(g.Assisted);
                    Num(sb, "Height", g.Height); Num(sb, "Thickness", g.Thickness); Num(sb, "LandingDy", g.LandingDy); Num(sb, "Length", g.Length);
                    Num(sb, "BehindRatio", g.BehindRatio); Num(sb, "ForwardVelocity", g.ForwardVelocity); Num(sb, "DemonstratedSpeed", g.DemonstratedSpeed);
                    Num(sb, "Duration", g.Duration);
                    sb.Append('}');
                }
                sb.Append(first ? "] }" : "\n    ] }");
            }
            sb.Append(firstMap ? "}\n}\n" : "\n  }\n}\n");
            return sb.ToString();
        }

        private static void Num(StringBuilder sb, string name, float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return;
            sb.Append(", \"").Append(name).Append("\": ").Append(v.ToString("0.####", CultureInfo.InvariantCulture));
        }

        private static float F(object o, string key) => (float)MiniJson.Num(o, key);

        private static float Median(List<float[]> rows, int column)
        {
            var v = new List<float>(rows.Count);
            foreach (float[] r in rows) if (!float.IsNaN(r[column]) && !float.IsInfinity(r[column])) v.Add(r[column]);
            if (v.Count == 0) return float.NaN;
            v.Sort();
            return v.Count % 2 == 1 ? v[v.Count / 2] : 0.5f * (v[v.Count / 2 - 1] + v[v.Count / 2]);
        }

        private static void Accumulate(float[] w, int at, float value, int edges)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || edges <= 0) return;
            w[at] += value * edges;
            w[at + 1] += edges;
        }

        private static float Mean(float[] w, int at) => w[at + 1] > 0f ? w[at] / w[at + 1] : float.NaN;
    }
}
