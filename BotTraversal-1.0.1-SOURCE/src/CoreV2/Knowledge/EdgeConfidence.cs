#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC174 (architecture 8.4): how far an edge's evidence goes.</summary>
    internal enum EdgeConfidence { Hypothesis, Candidate, Proven, Trusted, Quarantined, Disabled }

    /// <summary>
    /// RC174 (architecture 8.4): the confidence of an edge from its own evidence, and what it changes. Disabled and
    /// quarantined records are never used; an edge without a crossing is a hypothesis; below the class's publish minimum
    /// (or a zero-shot rescue's, or the re-proof after a NavMesh change) a candidate, never published; at the minimum
    /// proven; with 5 or more proofs and at most 1 in 10 attempts failed trusted - its link costs 15 % less, so a route
    /// prefers the crossings that keep working. Only native successes are proofs (PublishPolicy.Proofs).
    /// </summary>
    internal static class EdgeConfidencePolicy
    {
        internal const int TrustedMinProofs = 5;
        internal const float TrustedMaxFailureRate = 0.1f;
        internal const float TrustedCostFactor = 0.85f;

        /// <summary>A zero-shot rescue's edge needs two crossings at least (one success makes only a candidate).</summary>
        internal static int RescueMinProofs(EdgeClass c) => Math.Max(2, PublishPolicy.MinNativeSuccesses(c));

        /// <summary>The proofs an edge needs before it is published: its class, a rescue's two, a NavMesh re-proof.</summary>
        internal static int RequiredProofs(TraversalEdge e)
        {
            int need = e.FromRescue ? RescueMinProofs(e.Class) : PublishPolicy.MinNativeSuccesses(e.Class);
            if (e.ReproofBaseline >= 0) need = Math.Max(need, e.ReproofBaseline + PublishPolicy.MinNativeSuccesses(e.Class));
            return need;
        }

        internal static EdgeConfidence Of(TraversalEdge e)
        {
            if (e == null || e.Disabled) return EdgeConfidence.Disabled;
            if (e.Quarantine != null) return EdgeConfidence.Quarantined;
            int proofs = PublishPolicy.Proofs(e);
            if (proofs <= 0) return EdgeConfidence.Hypothesis;
            if (proofs < RequiredProofs(e)) return EdgeConfidence.Candidate;
            int failures = Math.Max(0, e.Failures) + (e.HasV2 ? Math.Max(0, e.V2.Failed) : 0);
            int attempts = proofs + failures;
            if (proofs >= TrustedMinProofs && (float)failures / attempts <= TrustedMaxFailureRate) return EdgeConfidence.Trusted;
            return EdgeConfidence.Proven;
        }

        /// <summary>The link's cost factor (on PublishPolicy.CostMetres): trusted 0.85, everything else 1.</summary>
        internal static float CostFactor(EdgeConfidence c) => c == EdgeConfidence.Trusted ? TrustedCostFactor : 1f;

        /// <summary>
        /// The publish gate's confidence part (PublishPolicy.Eligibility, after the quarantine): null, or why the edge
        /// stays a candidate. The class minimum itself stays "tooFewNativeSuccesses".
        /// </summary>
        internal static string PublishGate(TraversalEdge e)
        {
            int proofs = PublishPolicy.Proofs(e);
            if (e.ReproofBaseline >= 0 && proofs < e.ReproofBaseline + PublishPolicy.MinNativeSuccesses(e.Class)) return "navMeshReproof";
            if (e.FromRescue && proofs >= PublishPolicy.MinNativeSuccesses(e.Class) && proofs < RescueMinProofs(e.Class)) return "rescueCandidate";
            return null;
        }
    }

    /// <summary>RC174 (architecture 8.5): a NavMesh's identity - its triangulation's sizes, bounds and a sampled vertex hash.</summary>
    internal struct NavMeshFingerprint
    {
        internal const int SampleEvery = 97;
        internal const float Quantum = 0.1f;

        public int Vertices, Indices;
        public int MinX, MinY, MinZ, MaxX, MaxY, MaxZ;   // whole decimetres
        public uint Hash;

        internal bool Known => Vertices > 0;

        internal bool SameAs(in NavMeshFingerprint o)
            => Vertices == o.Vertices && Indices == o.Indices && Hash == o.Hash &&
               MinX == o.MinX && MinY == o.MinY && MinZ == o.MinZ && MaxX == o.MaxX && MaxY == o.MaxY && MaxZ == o.MaxZ;

        public override string ToString() =>
            Vertices.ToString(CultureInfo.InvariantCulture) + "v/" + Indices.ToString(CultureInfo.InvariantCulture) + "i/" + Hash.ToString("x8", CultureInfo.InvariantCulture);

        /// <summary>Built vertex by vertex (the host walks NavMesh.CalculateTriangulation's arrays; tests walk their own).</summary>
        internal struct Builder
        {
            private int count;
            private uint hash;
            private float minX, minY, minZ, maxX, maxY, maxZ;

            internal void Add(float x, float y, float z)
            {
                if (count == 0) { hash = 2166136261u; minX = maxX = x; minY = maxY = y; minZ = maxZ = z; }
                else
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                    if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
                }
                if (count % SampleEvery == 0) { Mix(Q(x)); Mix(Q(y)); Mix(Q(z)); }
                count++;
            }

            private void Mix(int v)
            {
                unchecked
                {
                    for (int b = 0; b < 4; b++) { hash ^= (uint)(v >> (8 * b)) & 0xFFu; hash *= 16777619u; }
                }
            }

            internal NavMeshFingerprint Finish(int indices)
            {
                var f = new NavMeshFingerprint { Vertices = count, Indices = indices, Hash = count > 0 ? hash : 0u };
                if (count > 0) { f.MinX = Q(minX); f.MinY = Q(minY); f.MinZ = Q(minZ); f.MaxX = Q(maxX); f.MaxY = Q(maxY); f.MaxZ = Q(maxZ); }
                return f;
            }

            private static int Q(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0 : (int)Math.Round(v / Quantum, MidpointRounding.AwayFromZero);
        }
    }

    internal enum NavMeshEdgeDecision { Keep, Realign, Quarantine }

    /// <summary>
    /// RC174 (architecture 8.5): what a NavMesh change means for one edge. When the fingerprint differs from the last raid
    /// of the map (or the F12 debug option says so), every edge is validated again (it always is) and its ends are compared
    /// with where they stood on the NavMesh last time: moved up to 0.15 m - kept; up to 0.5 m - realigned to the new
    /// NavMesh and downgraded to a candidate until it crosses natively again (MinNativeSuccesses more proofs); further,
    /// or an end the NavMesh no longer has - quarantined for the raid. No link is published with an end off the NavMesh
    /// (EdgeValidator samples both ends every raid).
    /// </summary>
    internal static class NavMeshChangePolicy
    {
        internal const float KeepMetres = 0.15f;
        internal const float RealignMetres = 0.5f;

        internal static float Shift(V3 before, V3 now)
        {
            if (float.IsNaN(before.X) || float.IsNaN(now.X)) return float.NaN;
            V3 d = now - before;
            return (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
        }

        /// <summary>The larger of the two ends' shifts (NaN: no earlier position to compare - a new edge).</summary>
        internal static float EdgeShift(V3 entryBefore, V3 exitBefore, V3 entryNow, V3 exitNow)
        {
            float a = Shift(entryBefore, entryNow), b = Shift(exitBefore, exitNow);
            if (float.IsNaN(a)) return b;
            if (float.IsNaN(b)) return a;
            return Math.Max(a, b);
        }

        internal static NavMeshEdgeDecision Decide(float shift)
        {
            if (float.IsNaN(shift) || shift <= KeepMetres) return NavMeshEdgeDecision.Keep;
            if (shift <= RealignMetres) return NavMeshEdgeDecision.Realign;
            return NavMeshEdgeDecision.Quarantine;
        }

        /// <summary>A downgraded edge crossed natively enough times since: back to its own confidence.</summary>
        internal static bool Reproven(int proofs, int baseline, EdgeClass c) => baseline < 0 || proofs >= baseline + PublishPolicy.MinNativeSuccesses(c);
    }

    /// <summary>RC174: the map's NavMesh watch file (Data/CoreV2/{map}.navmesh.json): the fingerprint, each edge's ends, the downgraded edges.</summary>
    internal sealed class NavMeshWatchBook
    {
        internal const int FormatVersion = 1;

        public string Map;
        public NavMeshFingerprint Fingerprint;
        public readonly Dictionary<string, V3[]> Ends = new Dictionary<string, V3[]>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Downgraded = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static NavMeshWatchBook Parse(string json, string map)
        {
            var b = new NavMeshWatchBook { Map = map };
            if (string.IsNullOrEmpty(json)) return b;
            object root = MiniJson.Parse(json);
            Dictionary<string, object> f = MiniJson.Obj(root, "Fingerprint");
            if (f != null)
                b.Fingerprint = new NavMeshFingerprint
                {
                    Vertices = I(f, "Vertices"), Indices = I(f, "Indices"), MinX = I(f, "MinX"), MinY = I(f, "MinY"), MinZ = I(f, "MinZ"),
                    MaxX = I(f, "MaxX"), MaxY = I(f, "MaxY"), MaxZ = I(f, "MaxZ"),
                    Hash = uint.TryParse(MiniJson.Str(f, "Hash") ?? "", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h) ? h : 0u
                };
            Dictionary<string, object> ends = MiniJson.Obj(root, "Ends");
            if (ends != null)
                foreach (KeyValuePair<string, object> kv in ends)
                {
                    List<object> a = kv.Value as List<object>;
                    if (a == null || a.Count != 6) continue;
                    b.Ends[kv.Key] = new[] { new V3(N(a[0]), N(a[1]), N(a[2])), new V3(N(a[3]), N(a[4]), N(a[5])) };
                }
            Dictionary<string, object> down = MiniJson.Obj(root, "Downgraded");
            if (down != null) foreach (KeyValuePair<string, object> kv in down) if (kv.Value is double d) b.Downgraded[kv.Key] = (int)d;
            return b;
        }

        internal string ToJson(string release)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(FormatVersion).Append(",\n  \"Release\": \"").Append(release ?? "").Append("\",\n  \"Map\": \"").Append((Map ?? "").Replace("\"", "")).Append("\",\n");
            NavMeshFingerprint f = Fingerprint;
            sb.Append("  \"Fingerprint\": {\"Vertices\": ").Append(f.Vertices).Append(", \"Indices\": ").Append(f.Indices)
              .Append(", \"MinX\": ").Append(f.MinX).Append(", \"MinY\": ").Append(f.MinY).Append(", \"MinZ\": ").Append(f.MinZ)
              .Append(", \"MaxX\": ").Append(f.MaxX).Append(", \"MaxY\": ").Append(f.MaxY).Append(", \"MaxZ\": ").Append(f.MaxZ)
              .Append(", \"Hash\": \"").Append(f.Hash.ToString("x8", CultureInfo.InvariantCulture)).Append("\"},\n");
            sb.Append("  \"Downgraded\": {");
            var keys = new List<string>(Downgraded.Keys); keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++) sb.Append(i == 0 ? "" : ", ").Append('"').Append(Esc(keys[i])).Append("\": ").Append(Downgraded[keys[i]]);
            sb.Append("},\n  \"Ends\": {");
            keys = new List<string>(Ends.Keys); keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                V3[] e = Ends[keys[i]];
                sb.Append(i == 0 ? "\n    \"" : ",\n    \"").Append(Esc(keys[i])).Append("\": [")
                  .Append(F(e[0].X)).Append(", ").Append(F(e[0].Y)).Append(", ").Append(F(e[0].Z)).Append(", ")
                  .Append(F(e[1].X)).Append(", ").Append(F(e[1].Y)).Append(", ").Append(F(e[1].Z)).Append(']');
            }
            sb.Append(keys.Count == 0 ? "}\n}\n" : "\n  }\n}\n");
            return sb.ToString();
        }

        private static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        private static string F(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "0" : v.ToString("0.###", CultureInfo.InvariantCulture);
        private static int I(Dictionary<string, object> o, string k) => (int)MiniJson.Num(o, k, 0);
        private static float N(object o) => o is double d ? (float)d : float.NaN;
    }
}
