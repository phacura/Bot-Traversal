#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC172c Core v2's own learning store (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.5), pure (offline-tested).
    ///
    /// Why: a new demonstration reaches {map}.nativeproven.json (the only file Core v2 imports) only after a legacy
    /// follower crossed it natively. With every follower on Core v2 (F12 11 = All) nobody legacy crosses, so the
    /// demonstrations of the raid were gone next raid. Here a demonstration Core v2 itself crossed (a temporary trail
    /// edge, outcome "crossed") is kept in Data/CoreV2/{map}.candidates.json - never under Data/Learning, which stays read
    /// only - in the form of one nativeproven.json link (Kind, ExperienceKey, RawStart / RawEnd, SettledStart / SettledEnd
    /// = the temporary edge's ends, CorridorSamples = the crossing's breadcrumbs, NativeVaultParameters, ...), so the same
    /// importer (LegacyLearningImporter) reads it. Core v2's own counts are under "CoreV2"; NativeSuccessCount stays 0
    /// (no legacy proof).
    ///
    /// Merge at import (<see cref="Merge"/>): a candidate whose ExperienceKey is an imported legacy record, or that crosses
    /// the same place (same class, entry and exit within 1.5 m / 0.6 m), adds its crossings to that record's Core v2
    /// proofs; any other candidate becomes an edge of its own. The publish gate (PublishPolicy.Eligibility) counts legacy
    /// native successes + Core v2 proofs against the same minimum as before (Walk 1, Drop / Vault / Climb 2, Jump 3): two
    /// followers crossing a new box once each publish it next raid, as two legacy crossings did. Everything else (learning
    /// audit, hygiene, validator, dedupe) is unchanged.
    /// </summary>
    internal sealed class CandidateBook
    {
        internal const int FormatVersion = 1;
        internal const int MaxCandidates = 400;
        internal const float SameMetres = 1.5f, SameVertical = 0.6f;

        internal sealed class Candidate
        {
            public string Key, Kind, Release, FirstRelease;
            public EdgeClass Class;
            public V3 Entry, Exit;
            public int Crossed, Partial, Failed, Seq;
            public int Demonstrated;   // RC182: the player's demonstrations of it (Core v2's own record of what the player taught)
            public Dictionary<string, object> Link;   // the nativeproven.json link (without "CoreV2")
        }

        internal readonly List<Candidate> Items = new List<Candidate>();
        internal string Map;
        internal bool Dirty;
        internal int Notes, Seq;

        internal Candidate Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (Candidate c in Items) if (c.Key == key) return c;
            return null;
        }

        internal Candidate FindPlace(EdgeClass cls, V3 entry, V3 exit)
        {
            foreach (Candidate c in Items) if (Same(c.Class, c.Entry, c.Exit, cls, entry, exit)) return c;
            return null;
        }

        internal static bool Same(EdgeClass a, V3 aEntry, V3 aExit, EdgeClass b, V3 bEntry, V3 bExit)
            => a == b &&
               (aEntry - bEntry).PlanarLength <= SameMetres && Math.Abs(aEntry.Y - bEntry.Y) <= SameVertical &&
               (aExit - bExit).PlanarLength <= SameMetres && Math.Abs(aExit.Y - bExit.Y) <= SameVertical;

        /// <summary>RC182: the player demonstrated the crossing (Core v2's own record of it; no proof).</summary>
        internal const string Demonstration = "demonstrated";

        /// <summary>
        /// One finished crossing of a temporary trail edge. "crossed" makes a candidate (the link must have a key and a
        /// kind) or counts on the one of the same key or place; "partial" / "failed" count only on an existing candidate.
        /// RC182: "demonstrated" (the player's own crossing) makes a candidate as "crossed" does, but counts no proof.
        /// Returns "created", "counted" or "ignored:&lt;why&gt;".
        /// </summary>
        internal string Note(Dictionary<string, object> link, EdgeClass cls, V3 entry, V3 exit, string outcome, string release)
        {
            if (outcome != "crossed" && outcome != "partial" && outcome != "failed" && outcome != Demonstration) return "ignored:outcome";
            string key = link != null ? MiniJson.Str(link, "ExperienceKey") : null;
            string kind = link != null ? MiniJson.Str(link, "Kind") : null;
            if (!Finite(entry) || !Finite(exit)) return "ignored:noEnds";
            Candidate c = Find(key) ?? FindPlace(cls, entry, exit);
            if (c == null)
            {
                if (outcome != "crossed" && outcome != Demonstration) return "ignored:notCrossedYet";
                if (link == null) return "ignored:noRecord";
                if (string.IsNullOrEmpty(kind)) return "ignored:noKind";
                bool placeKey = string.IsNullOrEmpty(key);
                if (placeKey)
                {
                    // RC172c2: a legacy record without an ExperienceKey (raid 20261117-232034: a Vault with both ends on the
                    // NavMesh crossed 4 times, "ignored:noKey" each time) is kept under a key of its place
                    key = PlaceKey(kind, entry, exit);
                    link = new Dictionary<string, object>(link, StringComparer.Ordinal) { ["ExperienceKey"] = key };
                }
                c = new Candidate { Key = key, Kind = kind, Class = cls, Entry = entry, Exit = exit, Link = link, FirstRelease = release };
                Items.Add(c);
                Count(c, outcome, release);
                Trim();
                return placeKey ? "created:placeKey" : "created";
            }
            Count(c, outcome, release);
            return "counted";
        }

        /// <summary>
        /// RC172c2: the key of a candidate whose record has none: "v2place:" + kind + both ends in whole decimetres (integer
        /// arithmetic: the same text under Mono and .NET). Later crossings find it by place (1.5 m) as well.
        /// </summary>
        internal static string PlaceKey(string kind, V3 entry, V3 exit)
            => "v2place:" + kind + ":" + P(entry) + ">" + P(exit);

        private static string P(V3 v) => D(v.X) + "," + D(v.Y) + "," + D(v.Z);

        private static string D(float f) => ((long)Math.Round((double)f * 10.0, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

        private void Count(Candidate c, string outcome, string release)
        {
            if (outcome == "crossed") c.Crossed++;
            else if (outcome == Demonstration) c.Demonstrated++;   // RC182
            else if (outcome == "partial") c.Partial++;
            else c.Failed++;
            c.Release = release;
            c.Seq = ++Seq;
            Dirty = true;
            Notes++;
        }

        /// <summary>Over <see cref="MaxCandidates"/>: the fewest crossings go first, then the oldest note.</summary>
        private void Trim()
        {
            while (Items.Count > MaxCandidates)
            {
                int worst = 0;
                for (int i = 1; i < Items.Count; i++)
                {
                    Candidate a = Items[i], w = Items[worst];
                    if (a.Crossed < w.Crossed || (a.Crossed == w.Crossed && a.Seq < w.Seq)) worst = i;
                }
                Items.RemoveAt(worst);
            }
        }

        internal struct MergeResult
        {
            public int Read, MatchedKey, MatchedPlace, Imported, Refused;
        }

        /// <summary>
        /// Import step: each candidate onto the imported legacy edges (same key or place: CoreV2Proofs += crossings) or, as
        /// an edge of its own, through the legacy importer (ids after the highest id; NativeSuccesses 0, Failures = Core v2
        /// failures, CoreV2Proofs = crossings, FromCandidate). Returns the counts.
        /// </summary>
        internal MergeResult Merge(List<TraversalEdge> edges)
        {
            var m = new MergeResult();
            if (edges == null) return m;
            int legacy = edges.Count;
            int highest = 0;
            foreach (TraversalEdge e in edges) highest = Math.Max(highest, e.Id);
            var own = new List<Candidate>();
            foreach (Candidate c in Items)
            {
                m.Read++;
                TraversalEdge match = null;
                for (int i = 0; i < legacy && match == null; i++) if (edges[i].Key == c.Key) { match = edges[i]; m.MatchedKey++; }
                for (int i = 0; i < legacy && match == null; i++)
                    if (Same(edges[i].Class, edges[i].Entry, edges[i].Exit, c.Class, c.Entry, c.Exit)) { match = edges[i]; m.MatchedPlace++; }
                if (match != null) { match.CoreV2Proofs += c.Crossed; continue; }
                own.Add(c);
            }
            if (own.Count == 0) return m;
            var links = new List<object>(own.Count);
            foreach (Candidate c in own) links.Add(c.Link);
            ImportResult r = LegacyLearningImporter.ImportRoot(new Dictionary<string, object>(StringComparer.Ordinal) { ["Links"] = links });
            foreach (TraversalEdge e in r.Edges)
            {
                Candidate c = Find(e.Key);
                if (c == null) continue;
                e.Id = ++highest;
                e.NativeSuccesses = 0;
                e.Failures = c.Failed;
                e.CoreV2Proofs = c.Crossed;
                e.FromCandidate = true;
                e.FromRescue = MiniJson.Bool(c.Link, "CoreV2Rescue");   // RC174: a zero-shot rescue's record
                edges.Add(e);
                m.Imported++;
            }
            m.Refused = own.Count - m.Imported;
            return m;
        }

        // ---------------- the file ----------------

        internal string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(FormatVersion).Append(",\n  \"Map\": ");
            Write(sb, Map);
            sb.Append(",\n  \"Seq\": ").Append(Seq.ToString(CultureInfo.InvariantCulture)).Append(",\n  \"Links\": [");
            bool first = true;
            foreach (Candidate c in Items)
            {
                sb.Append(first ? "\n    " : ",\n    ");
                first = false;
                var link = new Dictionary<string, object>(c.Link, StringComparer.Ordinal)
                {
                    ["CoreV2"] = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["Crossed"] = (double)c.Crossed, ["Partial"] = (double)c.Partial, ["Failed"] = (double)c.Failed,
                        ["Release"] = c.Release, ["FirstRelease"] = c.FirstRelease, ["Seq"] = (double)c.Seq,
                        ["Demonstrated"] = (double)c.Demonstrated   // RC182
                    }
                };
                Write(sb, link);
            }
            sb.Append(first ? "]\n}\n" : "\n  ]\n}\n");
            return sb.ToString();
        }

        internal static CandidateBook Parse(string json, string map)
        {
            var book = new CandidateBook { Map = map };
            if (string.IsNullOrEmpty(json)) return book;
            object root = MiniJson.Parse(json);
            book.Seq = Math.Max(0, (int)MiniJson.Num(root, "Seq", 0));
            List<object> links = MiniJson.Arr(root, "Links");
            if (links == null) return book;
            foreach (object o in links)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                string key = MiniJson.Str(d, "ExperienceKey"), kind = MiniJson.Str(d, "Kind");
                EdgeKind k = LegacyLearningImporter.ParseKind(kind);
                if (string.IsNullOrEmpty(key) || k == EdgeKind.Unknown || book.Find(key) != null) continue;
                V3 entry = Vec(MiniJson.Obj(d, "SettledStart")), exit = Vec(MiniJson.Obj(d, "SettledEnd"));
                if (!Finite(entry) || !Finite(exit)) continue;
                Dictionary<string, object> v2 = MiniJson.Obj(d, "CoreV2");
                var link = new Dictionary<string, object>(d, StringComparer.Ordinal);
                link.Remove("CoreV2");
                book.Items.Add(new Candidate
                {
                    Key = key, Kind = kind, Class = PublishPolicy.ClassOf(k), Entry = entry, Exit = exit, Link = link,
                    Crossed = I(v2, "Crossed"), Partial = I(v2, "Partial"), Failed = I(v2, "Failed"), Seq = I(v2, "Seq"),
                    Demonstrated = I(v2, "Demonstrated"),   // RC182 (0 in older files)
                    Release = MiniJson.Str(v2, "Release"), FirstRelease = MiniJson.Str(v2, "FirstRelease")
                });
            }
            return book;
        }

        /// <summary>
        /// The nativeproven.json link of one crossed temporary trail edge: the legacy record (LeaderEpisodeRecord: Kind,
        /// ExperienceKey, this demonstration's RawStart / RawEnd, gait, NativeVaultParameters, ObstacleFingerprint, ...)
        /// with the temporary edge's settled ends, the crossing's breadcrumbs and the pose it was crossed at. Null without
        /// a record.
        /// </summary>
        internal static Dictionary<string, object> LinkOf(Dictionary<string, object> record, V3 entry, V3 exit, List<V3> crossing, float requiredPose)
        {
            if (record == null) return null;
            var link = new Dictionary<string, object>(record, StringComparer.Ordinal)
            {
                ["HasSettledStart"] = true, ["SettledStart"] = J(entry),
                ["HasSettledEnd"] = true, ["SettledEnd"] = J(exit),
                ["NativeSuccessCount"] = 0.0, ["SuccessfulExecutions"] = 0.0, ["FailedExecutions"] = 0.0,
                ["Disabled"] = false, ["PlayerValidated"] = true,
                ["RequiredPose"] = (double)(float.IsNaN(requiredPose) ? 1f : requiredPose)
            };
            var samples = new List<object>();
            if (crossing != null) foreach (V3 p in crossing) if (Finite(p)) samples.Add(J(p));
            link["CorridorSamples"] = samples;
            return link;
        }

        internal static Dictionary<string, object> J(V3 v) => new Dictionary<string, object>(StringComparer.Ordinal)
        { ["x"] = Math.Round(v.X, 3), ["y"] = Math.Round(v.Y, 3), ["z"] = Math.Round(v.Z, 3) };

        private static V3 Vec(Dictionary<string, object> o) =>
            o == null ? new V3(float.NaN, float.NaN, float.NaN) : new V3((float)MiniJson.Num(o, "x"), (float)MiniJson.Num(o, "y"), (float)MiniJson.Num(o, "z"));

        private static bool Finite(V3 v) => !float.IsNaN(v.X) && !float.IsNaN(v.Y) && !float.IsNaN(v.Z) && !float.IsInfinity(v.X) && !float.IsInfinity(v.Y) && !float.IsInfinity(v.Z);

        private static int I(Dictionary<string, object> o, string name) => o == null ? 0 : Math.Max(0, (int)MiniJson.Num(o, name, 0));

        /// <summary>A small JSON writer for what MiniJson reads (objects, arrays, numbers, strings, booleans, null).</summary>
        internal static void Write(StringBuilder sb, object o)
        {
            switch (o)
            {
                case null: sb.Append("null"); return;
                case string s:
                    sb.Append('"');
                    foreach (char ch in s)
                    {
                        if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                        else if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                    }
                    sb.Append('"');
                    return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case double d: sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : d.ToString("R", CultureInfo.InvariantCulture)); return;
                case float f: Write(sb, (double)f); return;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case IDictionary<string, object> map:
                {
                    sb.Append('{');
                    bool first = true;
                    var keys = new List<string>(map.Keys);
                    keys.Sort(StringComparer.Ordinal);
                    foreach (string k in keys)
                    {
                        if (!first) sb.Append(", ");
                        first = false;
                        Write(sb, k);
                        sb.Append(": ");
                        Write(sb, map[k]);
                    }
                    sb.Append('}');
                    return;
                }
                case IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (object x in list)
                    {
                        if (!first) sb.Append(", ");
                        first = false;
                        Write(sb, x);
                    }
                    sb.Append(']');
                    return;
                }
                default: Write(sb, Convert.ToString(o, CultureInfo.InvariantCulture)); return;
            }
        }
    }
}
