#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC170g: the link number of a learned record stays the same from raid to raid. The importer numbers the records
    /// in file order, and the legacy learner adds records to {map}.nativeproven.json while you play (raid 20261114-112235:
    /// 223 records, raid 20261115-135430: 241), so every number after an inserted record moved: the gate Vault at
    /// (285.8, 3.6, -172.0) was #122 on RC170c / RC170d and #124 on RC170e, and "122" in the F12 sweep range found an
    /// unpublished record somewhere else. The registry remembers the number each ExperienceKey got the first time it
    /// was seen; a key it has never seen gets the next number after the highest one ever given, so a number is never
    /// reused. Pure (offline-tested); <see cref="Host.LinkIdStore"/> reads and writes Data/CoreV2/{map}.linkids.json.
    /// </summary>
    internal sealed class LinkIdRegistry
    {
        internal const int FormatVersion = 1;

        internal readonly Dictionary<string, int> Ids = new Dictionary<string, int>(StringComparer.Ordinal);
        internal string Map;
        internal int Highest;       // the highest number ever given (the next new key gets Highest + 1)
        internal bool Dirty;

        internal struct AssignResult
        {
            public int Kept, Added, Unkeyed, Repeated, Moved;
        }

        /// <summary>A key that names the record itself (not "legacy-N", which is only its place in the file).</summary>
        internal static bool Stable(string key) => !string.IsNullOrEmpty(key) && !key.StartsWith("legacy-", StringComparison.Ordinal);

        /// <summary>
        /// Give every edge its registered number. Edges whose key was seen before keep that number; new keys get new
        /// numbers in file order and are registered; an edge with no stable key, or a second edge with the same key,
        /// gets a new number for this raid only. Moved: edges whose number differs from their place in the file.
        /// </summary>
        internal AssignResult Assign(List<TraversalEdge> edges)
        {
            var r = new AssignResult();
            if (edges == null) return r;
            foreach (int v in Ids.Values) if (v > Highest) Highest = v;
            var original = new int[edges.Count];
            for (int i = 0; i < edges.Count; i++) original[i] = edges[i].Id;
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var pending = new List<TraversalEdge>();
            foreach (TraversalEdge e in edges)
            {
                if (Stable(e.Key) && Ids.TryGetValue(e.Key, out int id) && taken.Add(e.Key)) { e.Id = id; r.Kept++; }
                else pending.Add(e);
            }
            int next = Highest;
            foreach (TraversalEdge e in pending)
            {
                e.Id = ++next;
                if (!Stable(e.Key)) r.Unkeyed++;
                else if (Ids.ContainsKey(e.Key)) r.Repeated++;   // a second record with a key already given out
                else { Ids[e.Key] = e.Id; r.Added++; }
            }
            if (next != Highest) { Highest = next; Dirty = true; }
            for (int i = 0; i < edges.Count; i++) if (edges[i].Id != original[i]) r.Moved++;
            return r;
        }

        internal string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(FormatVersion).Append(",\n  \"Map\": ").Append(Q(Map))
              .Append(",\n  \"Highest\": ").Append(Highest.ToString(CultureInfo.InvariantCulture)).Append(",\n  \"Ids\": {");
            var list = new List<KeyValuePair<string, int>>(Ids);
            list.Sort((a, b) => a.Value != b.Value ? a.Value.CompareTo(b.Value) : string.CompareOrdinal(a.Key, b.Key));
            bool first = true;
            foreach (var kv in list)
            {
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    ").Append(Q(kv.Key)).Append(": ").Append(kv.Value.ToString(CultureInfo.InvariantCulture));
            }
            sb.Append(first ? "}\n}\n" : "\n  }\n}\n");
            return sb.ToString();
        }

        internal static LinkIdRegistry Parse(string json, string map)
        {
            var reg = new LinkIdRegistry { Map = map };
            if (string.IsNullOrEmpty(json)) return reg;
            object root = MiniJson.Parse(json);
            double h = MiniJson.Num(root, "Highest", 0);
            if (!double.IsNaN(h) && h > 0 && h < int.MaxValue) reg.Highest = (int)h;
            Dictionary<string, object> ids = MiniJson.Obj(root, "Ids");
            if (ids == null) return reg;
            var used = new HashSet<int>();
            foreach (var kv in ids)
            {
                if (!Stable(kv.Key) || !(kv.Value is double d) || d < 1 || d >= int.MaxValue || d != Math.Floor(d)) continue;
                int id = (int)d;
                if (!used.Add(id)) continue;   // a number belongs to one key
                reg.Ids[kv.Key] = id;
                if (id > reg.Highest) reg.Highest = id;
            }
            return reg;
        }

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
