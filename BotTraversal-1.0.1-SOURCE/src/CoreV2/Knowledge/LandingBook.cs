#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC256 (raid 20261210-160536, a large map): a walk down's record ends on a lip 3.76 m up where the player stopped
    /// (its exit off the NavMesh), so it was never published ("exitOffNavMesh") - though followers and bots crossed it 175
    /// times, and every one of them went on down to the ground and stood at about the same spot 0.8 m up, on the NavMesh.
    /// Another record started where no NavMesh is, while the bots always began it from the same standing spot.
    ///
    /// The book keeps, per record key, where bodies actually began (<see cref="Entry.Starts"/>) and ended
    /// (<see cref="Entry.Lands"/>) each crossing that crossed - the newest <see cref="MaxPoints"/> of each, within
    /// <see cref="MaxShiftPlanar"/> / <see cref="MaxShiftVertical"/> of the record's own end. A spot is consistent when at
    /// least <see cref="MinAgreeing"/> of them, and at least half, lie within <see cref="ClusterPlanar"/> /
    /// <see cref="ClusterVertical"/> of each other: their mean is then the end the record is validated and published with,
    /// where its own end is off the NavMesh (the host tests the spot on the NavMesh). Never a place, map or object name.
    /// Pure (offline-tested); <see cref="Host.LandingStore"/> reads and writes Data/CoreV2/{map}.landings.json.
    /// </summary>
    internal sealed class LandingBook
    {
        internal const int FormatVersion = 1;
        internal const int MaxPoints = 8, MinAgreeing = 2, MaxEntries = 2000;
        internal const float ClusterPlanar = 1.0f, ClusterVertical = 0.5f;
        internal const float MaxShiftPlanar = 4f, MaxShiftVertical = 6f;
        internal const string LandedExit = "landedExit", LandedEntry = "landedEntry";

        internal sealed class Entry
        {
            public readonly List<V3> Starts = new List<V3>(), Lands = new List<V3>();
            public int Crossings;
        }

        internal readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        internal string Map;
        internal bool Dirty;
        internal int Notes, Refused;

        /// <summary>
        /// One crossing that crossed: where the body began (<paramref name="start"/>, NaN: unknown) and where it stands now
        /// (<paramref name="land"/>), against the record's own <paramref name="entry"/> and <paramref name="exit"/>. False
        /// when nothing was kept.
        /// </summary>
        internal bool Note(string key, V3 entry, V3 exit, V3 start, V3 land)
        {
            if (string.IsNullOrEmpty(key)) return false;
            bool keepStart = Near(entry, start), keepLand = Near(exit, land);
            if (!keepStart && !keepLand) { Refused++; return false; }
            if (!Entries.TryGetValue(key, out Entry e))
            {
                if (Entries.Count >= MaxEntries) { Refused++; return false; }
                Entries[key] = e = new Entry();
            }
            if (keepStart) Push(e.Starts, start);
            if (keepLand) Push(e.Lands, land);
            e.Crossings++;
            Dirty = true;
            Notes++;
            return true;
        }

        /// <summary>A point within the shift a body may land from the record's end (a walk down may fall on below its exit).</summary>
        internal static bool Near(V3 end, V3 p)
        {
            if (!Finite(end) || !Finite(p)) return false;
            V3 d = p - end;
            return d.PlanarLength <= MaxShiftPlanar && Math.Abs(d.Y) <= MaxShiftVertical;
        }

        private static void Push(List<V3> list, V3 p)
        {
            list.Add(p);
            if (list.Count > MaxPoints) list.RemoveAt(0);
        }

        /// <summary>The consistent landing of <paramref name="key"/> (false: none yet).</summary>
        internal bool Landing(string key, out V3 spot, out int agreeing)
        {
            spot = default(V3); agreeing = 0;
            return key != null && Entries.TryGetValue(key, out Entry e) && Consistent(e.Lands, out spot, out agreeing);
        }

        /// <summary>The consistent start of <paramref name="key"/> (false: none yet).</summary>
        internal bool Start(string key, out V3 spot, out int agreeing)
        {
            spot = default(V3); agreeing = 0;
            return key != null && Entries.TryGetValue(key, out Entry e) && Consistent(e.Starts, out spot, out agreeing);
        }

        /// <summary>
        /// The mean of the largest group of points within <see cref="ClusterPlanar"/> / <see cref="ClusterVertical"/> of one of
        /// them (the newest wins a tie), when it holds at least <see cref="MinAgreeing"/> points and at least half of them.
        /// </summary>
        internal static bool Consistent(IList<V3> points, out V3 spot, out int agreeing)
        {
            spot = default(V3); agreeing = 0;
            if (points == null || points.Count < MinAgreeing) return false;
            int best = -1, bestCount = 0;
            for (int i = 0; i < points.Count; i++)
            {
                int n = 0;
                for (int j = 0; j < points.Count; j++) if (Close(points[i], points[j])) n++;
                if (n >= bestCount) { best = i; bestCount = n; }
            }
            if (best < 0 || bestCount < MinAgreeing || bestCount * 2 < points.Count) return false;
            double x = 0, y = 0, z = 0;
            foreach (V3 p in points) if (Close(points[best], p)) { x += p.X; y += p.Y; z += p.Z; }
            spot = new V3((float)(x / bestCount), (float)(y / bestCount), (float)(z / bestCount));
            agreeing = bestCount;
            return true;
        }

        private static bool Close(V3 a, V3 b)
        {
            V3 d = b - a;
            return d.PlanarLength <= ClusterPlanar && Math.Abs(d.Y) <= ClusterVertical;
        }

        private static bool Finite(V3 p) => !float.IsNaN(p.X) && !float.IsNaN(p.Y) && !float.IsNaN(p.Z) && !float.IsInfinity(p.X) && !float.IsInfinity(p.Y) && !float.IsInfinity(p.Z);

        // ---------------- the file ----------------

        internal string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"Format\": ").Append(FormatVersion).Append(",\n  \"Map\": ").Append(Q(Map)).Append(",\n  \"Entries\": {");
            var keys = new List<string>(Entries.Keys);
            keys.Sort(StringComparer.Ordinal);
            bool first = true;
            foreach (string k in keys)
            {
                Entry e = Entries[k];
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    ").Append(Q(k)).Append(": { \"Crossings\": ").Append(e.Crossings.ToString(CultureInfo.InvariantCulture))
                  .Append(", \"Starts\": ").Append(Points(e.Starts)).Append(", \"Lands\": ").Append(Points(e.Lands)).Append(" }");
            }
            sb.Append(first ? "}\n}\n" : "\n  }\n}\n");
            return sb.ToString();
        }

        internal static LandingBook Parse(string json, string map)
        {
            var book = new LandingBook { Map = map };
            if (string.IsNullOrEmpty(json)) return book;
            Dictionary<string, object> entries = MiniJson.Obj(MiniJson.Parse(json), "Entries");
            if (entries == null) return book;
            foreach (var kv in entries)
            {
                if (string.IsNullOrEmpty(kv.Key) || book.Entries.Count >= MaxEntries) continue;
                var e = new Entry { Crossings = Math.Max(0, (int)MiniJson.Num(kv.Value, "Crossings", 0)) };
                Read(MiniJson.Arr(kv.Value, "Starts"), e.Starts);
                Read(MiniJson.Arr(kv.Value, "Lands"), e.Lands);
                if (e.Starts.Count == 0 && e.Lands.Count == 0) continue;
                book.Entries[kv.Key] = e;
            }
            return book;
        }

        private static void Read(object o, List<V3> into)
        {
            if (!(o is List<object> list)) return;
            foreach (object p in list)
            {
                if (!(p is List<object> c) || c.Count != 3) continue;
                V3 v = new V3(F(c[0]), F(c[1]), F(c[2]));
                if (Finite(v)) Push(into, v);
            }
        }

        private static float F(object o)
        {
            try { return o == null ? float.NaN : Convert.ToSingle(o, CultureInfo.InvariantCulture); }
            catch { return float.NaN; }
        }

        private static string Points(List<V3> list)
        {
            var sb = new StringBuilder("[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('[').Append(R(list[i].X)).Append(", ").Append(R(list[i].Y)).Append(", ").Append(R(list[i].Z)).Append(']');
            }
            return sb.Append(']').ToString();
        }

        private static string R(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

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
