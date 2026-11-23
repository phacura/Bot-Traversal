#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC170e: what Core v2 itself did with each link (crossed, partial, failed), per ExperienceKey, kept apart from the
    /// legacy learning files (which Core v2 never writes). Counts belong to one release: when the release changes, the
    /// counts move to Prior* and start again, because a new executor makes the old verdict stale. Pure (offline-tested);
    /// <see cref="Host.OutcomeLedgerStore"/> reads and writes the file.
    /// </summary>
    internal sealed class OutcomeLedger
    {
        internal const int FormatVersion = 1;

        internal sealed class Entry
        {
            public string Release, Kind, Last;
            public int Attempts, Crossed, Partial, Failed, PriorAttempts, PriorCrossed;
            public int Timed;        // RC175c: crossings timed (any release: the bots' pace, not a verdict)
            public float Seconds;    // RC175c: their mean (BotPacePolicy.Mean)
        }

        internal readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        internal string Map;
        internal bool Dirty;
        internal int Notes;

        /// <summary>One finished crossing of a link. Outcome: "crossed", "partial" or "failed"; anything else is ignored.</summary>
        internal bool Note(string key, string kind, string release, string outcome) => Note(key, kind, release, outcome, float.NaN);

        /// <summary>RC175c: and how long a crossed one took (NaN: not timed).</summary>
        internal bool Note(string key, string kind, string release, string outcome, float seconds)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(release)) return false;
            if (outcome != "crossed" && outcome != "partial" && outcome != "failed") return false;
            if (!Entries.TryGetValue(key, out Entry e)) Entries[key] = e = new Entry { Release = release };
            if (e.Release != release)
            {
                e.PriorAttempts += e.Attempts; e.PriorCrossed += e.Crossed;
                e.Attempts = e.Crossed = e.Partial = e.Failed = 0;
                e.Release = release;
            }
            e.Attempts++;
            if (outcome == "crossed" && BotPacePolicy.Usable(seconds)) { e.Seconds = BotPacePolicy.Mean(e.Seconds, e.Timed, seconds); e.Timed++; }   // RC175c
            if (outcome == "crossed") e.Crossed++;
            else if (outcome == "partial") e.Partial++;
            else e.Failed++;
            e.Last = outcome;
            if (kind != null) e.Kind = kind;
            Dirty = true;
            Notes++;
            return true;
        }

        /// <summary>The counts of this release only (none from an older release).</summary>
        internal Dictionary<string, V2Outcomes> Current(string release)
        {
            var d = new Dictionary<string, V2Outcomes>(StringComparer.Ordinal);
            foreach (var kv in Entries)
                if (kv.Value.Release == release && kv.Value.Attempts > 0)
                    d[kv.Key] = new V2Outcomes { Attempts = kv.Value.Attempts, Crossed = kv.Value.Crossed, Partial = kv.Value.Partial, Failed = kv.Value.Failed };
            return d;
        }

        /// <summary>RC181 trial links: per key, the crossings of older releases and every attempt of any release that did not cross.</summary>
        internal Dictionary<string, int[]> TrialCounts()
        {
            var d = new Dictionary<string, int[]>(StringComparer.Ordinal);
            foreach (var kv in Entries)
            {
                TrialLinkPolicy.FromLedger(kv.Value.Attempts, kv.Value.Crossed, kv.Value.PriorAttempts, kv.Value.PriorCrossed, out int prior, out int failures);
                if (prior > 0 || failures > 0) d[kv.Key] = new[] { prior, failures };
            }
            return d;
        }

        /// <summary>RC175c: the bots' pace per key (every release).</summary>
        internal Dictionary<string, BotPace> Paces()
        {
            var d = new Dictionary<string, BotPace>(StringComparer.Ordinal);
            foreach (var kv in Entries)
                if (kv.Value.Timed > 0) d[kv.Key] = new BotPace { Timed = kv.Value.Timed, Seconds = kv.Value.Seconds };
            return d;
        }

        internal string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(FormatVersion).Append(",\n  \"Map\": ").Append(Q(Map)).Append(",\n  \"Entries\": {");
            bool first = true;
            var keys = new List<string>(Entries.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                Entry e = Entries[k];
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    ").Append(Q(k)).Append(": { \"Release\": ").Append(Q(e.Release)).Append(", \"Kind\": ").Append(Q(e.Kind))
                  .Append(", \"Attempts\": ").Append(N(e.Attempts)).Append(", \"Crossed\": ").Append(N(e.Crossed))
                  .Append(", \"Partial\": ").Append(N(e.Partial)).Append(", \"Failed\": ").Append(N(e.Failed))
                  .Append(", \"PriorAttempts\": ").Append(N(e.PriorAttempts)).Append(", \"PriorCrossed\": ").Append(N(e.PriorCrossed))
                  .Append(", \"Last\": ").Append(Q(e.Last));
                if (e.Timed > 0) sb.Append(", \"Timed\": ").Append(N(e.Timed)).Append(", \"Seconds\": ").Append(e.Seconds.ToString("0.###", CultureInfo.InvariantCulture));   // RC175c
                sb.Append(" }");
            }
            sb.Append(first ? "}\n}\n" : "\n  }\n}\n");
            return sb.ToString();
        }

        internal static OutcomeLedger Parse(string json, string map)
        {
            var ledger = new OutcomeLedger { Map = map };
            if (string.IsNullOrEmpty(json)) return ledger;
            object root = MiniJson.Parse(json);
            Dictionary<string, object> entries = MiniJson.Obj(root, "Entries");
            if (entries == null) return ledger;
            foreach (var kv in entries)
            {
                if (string.IsNullOrEmpty(kv.Key)) continue;
                object o = kv.Value;
                string release = MiniJson.Str(o, "Release");
                if (string.IsNullOrEmpty(release)) continue;
                ledger.Entries[kv.Key] = new Entry
                {
                    Release = release, Kind = MiniJson.Str(o, "Kind"), Last = MiniJson.Str(o, "Last"),
                    Attempts = I(o, "Attempts"), Crossed = I(o, "Crossed"), Partial = I(o, "Partial"), Failed = I(o, "Failed"),
                    PriorAttempts = I(o, "PriorAttempts"), PriorCrossed = I(o, "PriorCrossed"),
                    Timed = I(o, "Timed"), Seconds = (float)MiniJson.Num(o, "Seconds", 0)   // RC175c
                };
                Entry pe = ledger.Entries[kv.Key];
                if (!BotPacePolicy.Usable(pe.Seconds)) { pe.Timed = 0; pe.Seconds = 0f; }
            }
            return ledger;
        }

        private static int I(object o, string name) => Math.Max(0, (int)MiniJson.Num(o, name, 0));

        private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

        private static string Q(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
