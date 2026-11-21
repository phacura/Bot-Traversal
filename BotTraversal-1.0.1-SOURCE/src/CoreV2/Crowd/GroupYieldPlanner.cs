#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// Group yield planner (pure, offline-tested).
    ///
    /// RC166b-e assigned spots greedily, one follower at a time (farthest from the player first). In a
    /// single-file lane that cannot work: the follower in front takes the nearest spot and leaves none for
    /// the ones behind it, so they waited and pushed (RC166e raid: pathThroughActive 24, pathThroughStuck 18).
    ///
    /// RC166f searches the whole group jointly: every follower that must or may move gets its options plus
    /// "stay", and the cheapest combination in which nobody collides is chosen:
    ///  - final positions (a spot, or where a follower stays) are at least 0.9 m apart;
    ///  - a moving follower's path keeps 0.55 m from every follower that stays (after its first 0.3 m) and
    ///    from followers that cannot move at all;
    ///  - two moving followers are simulated walking their paths at the same speed from the same moment:
    ///    they may never come closer than 0.5 m (or than they start, if already closer). Followers walking
    ///    the same way down a lane pass; a head-on swap or walking into a spot another follower already
    ///    reached does not;
    ///  - a follower still walking an earlier yield (Active) is an obstacle: no spot on its remaining path,
    ///    no path through where it stands;
    ///  - cost = option costs + 1 per idle follower moved out of the way + 1.5 per pair of paths within 0.5 m
    ///    + 100 per follower that had to move but stays.
    /// The host prefilters options against the player (sweep, clearance, path through or past the player).
    /// </summary>
    internal static class GroupYieldPlanner
    {
        internal const float SpotSeparation = 0.9f;
        internal const float PathBodyClear = 0.55f;
        internal const float PathPathClear = 0.5f;
        internal const float MoveClear = 0.5f;
        internal const float BlockerPenalty = 1.0f;
        internal const float CrossPenalty = 1.5f;
        internal const float UnresolvedPenalty = 100f;
        internal const int MaxRounds = 4;
        internal const int NodeBudget = 20000;
        private const float SimStep = 0.15f;

        internal struct Agent
        {
            public float X, Z;
            /// <summary>Must move (conflict with the player or another body).</summary>
            public bool Need;
            /// <summary>May be moved if it stands in someone's way.</summary>
            public bool Movable;
            /// <summary>Distance to the player (search order: farthest first).</summary>
            public float PlayerDistance;
            /// <summary>
            /// RC166d: a follower still walking an earlier yield. X/Z is its target; the sampled remaining
            /// path (from where it stands now) is in the shared point arrays.
            /// </summary>
            public bool Active;
            public int ActiveStart, ActiveCount;
        }

        internal struct Option
        {
            public int Agent;
            public float X, Z;
            public float Cost;
            /// <summary>Range of sampled path points in the shared point arrays (after the first 0.3 m).</summary>
            public int PathStart, PathCount;
        }

        internal struct Plan
        {
            public int[] Chosen;     // option index per agent, -1 = stays
            public bool[] Moves;     // had to move, or was moved
            public int Rounds;
            public int BlockersAdded;
            /// <summary>Why a follower that had to move got no spot (null otherwise).</summary>
            public string[] Why;
            /// <summary>Search nodes visited; equal to the budget when the search was cut short.</summary>
            public int Nodes;
            /// <summary>RC173x rule 2: movers that started closer than PathBodyClear to a body that stays (and walked away from it).</summary>
            public int OverlapStarts;
        }

        private sealed class Ctx
        {
            public Agent[] Agents;
            public int N;
            public Option[] Options;
            public float[] Px, Pz;
            public bool[] Searchable;          // need or movable (and not an active walker)
            public List<int>[] Domain;         // option indices per agent, cheapest first (statically valid)
            public string[] StaticWhy;         // last static rejection per agent
            public float[][] Arc;              // per option: cumulative arc length of [start, samples...]
            public int[] Order;
            public int[] Current, Best;
            public float BestCost;
            public int Nodes;
            public Dictionary<long, byte> Pair = new Dictionary<long, byte>();
        }

        internal static Plan Assign(Agent[] agents, int agentCount, Option[] options, int optionCount, float[] px, float[] pz)
        {
            var c = new Ctx { Agents = agents, N = agentCount, Options = options, Px = px, Pz = pz };
            c.Searchable = new bool[agentCount];
            c.Domain = new List<int>[agentCount];
            c.StaticWhy = new string[agentCount];
            c.Arc = new float[optionCount][];
            for (int a = 0; a < agentCount; a++)
            {
                c.Searchable[a] = (agents[a].Need || agents[a].Movable) && !agents[a].Active;
                c.Domain[a] = new List<int>();
            }
            for (int o = 0; o < optionCount; o++)
            {
                int a = options[o].Agent;
                if (a < 0 || a >= agentCount || !c.Searchable[a]) continue;
                if (!StaticOk(c, a, o, out string why)) { c.StaticWhy[a] = why; continue; }
                c.Domain[a].Add(o);
                c.Arc[o] = ArcOf(c, a, o);
            }
            for (int a = 0; a < agentCount; a++) c.Domain[a].Sort((x, y) => options[x].Cost.CompareTo(options[y].Cost));

            var order = new List<int>();
            for (int a = 0; a < agentCount; a++) if (c.Searchable[a] && agents[a].Need) order.Add(a);
            order.Sort((x, y) => agents[y].PlayerDistance.CompareTo(agents[x].PlayerDistance));
            var rest = new List<int>();
            for (int a = 0; a < agentCount; a++) if (c.Searchable[a] && !agents[a].Need) rest.Add(a);
            rest.Sort((x, y) => agents[y].PlayerDistance.CompareTo(agents[x].PlayerDistance));
            order.AddRange(rest);
            c.Order = order.ToArray();

            c.Current = new int[agentCount];
            c.Best = new int[agentCount];
            for (int a = 0; a < agentCount; a++) { c.Current[a] = -1; c.Best[a] = -1; }
            // Everyone staying is always consistent: start from it.
            c.BestCost = 0f;
            for (int a = 0; a < agentCount; a++) if (c.Searchable[a] && agents[a].Need) c.BestCost += UnresolvedPenalty;
            Search(c, 0, 0f);

            var plan = new Plan
            {
                Chosen = c.Best, Moves = new bool[agentCount], Why = new string[agentCount], Rounds = 1, Nodes = c.Nodes
            };
            plan.OverlapStarts = CountOverlapStarts(c);   // RC173x rule 2
            for (int a = 0; a < agentCount; a++)
            {
                plan.Moves[a] = agents[a].Need || c.Best[a] >= 0;
                if (!agents[a].Need && c.Best[a] >= 0) plan.BlockersAdded++;
                if (agents[a].Need && c.Best[a] < 0) plan.Why[a] = Explain(c, a);
            }
            return plan;
        }

        private static void Search(Ctx c, int depth, float cost)
        {
            if (cost >= c.BestCost) return;
            if (depth == c.Order.Length)
            {
                c.BestCost = cost;
                Array.Copy(c.Current, c.Best, c.N);
                return;
            }
            if (c.Nodes >= NodeBudget) return;
            c.Nodes++;
            int a = c.Order[depth];
            foreach (int o in c.Domain[a])
            {
                float add = c.Options[o].Cost + (c.Agents[a].Need ? 0f : BlockerPenalty);
                if (cost + add >= c.BestCost) break;          // domain is sorted by cost
                if (!Consistent(c, depth, a, o, ref add)) continue;
                c.Current[a] = o;
                Search(c, depth + 1, cost + add);
                c.Current[a] = -1;
            }
            // stay
            float stay = c.Agents[a].Need ? UnresolvedPenalty : 0f;
            if (Consistent(c, depth, a, -1, ref stay)) Search(c, depth + 1, cost + stay);
        }

        /// <summary>Is agent a (option o, or -1 = stay) compatible with every agent already decided?</summary>
        private static bool Consistent(Ctx c, int depth, int a, int o, ref float cost)
        {
            for (int d = 0; d < depth; d++)
            {
                int b = c.Order[d];
                if (PairWhy(c, a, o, b, c.Current[b], out bool close) != null) return false;
                if (close) cost += CrossPenalty;
            }
            // Followers outside the search (not involved, or an active walker) stay where they are / keep walking:
            // they were checked statically for moving options; a staying searchable follower must not overlap
            // nothing new, so nothing to check here.
            return true;
        }

        /// <summary>Null when a (option oa / stay) and b (option ob / stay) can coexist; else the reason.</summary>
        private static string PairWhy(Ctx c, int a, int oa, int b, int ob, out bool close)
        {
            close = false;
            if (oa < 0 && ob < 0) return null;
            long key = ((long)(oa < 0 ? -1 - a : oa) << 32) ^ (uint)(ob < 0 ? -1 - b : ob);
            if (c.Pair.TryGetValue(key, out byte cached))
            {
                close = cached == 2;
                return cached == 0 || cached == 2 ? null : Reason(cached);
            }
            string why = PairWhyUncached(c, a, oa, b, ob, out close);
            c.Pair[key] = why == null ? (byte)(close ? 2 : 0) : Code(why);
            return why;
        }

        private static string PairWhyUncached(Ctx c, int a, int oa, int b, int ob, out bool close)
        {
            close = false;
            var A = c.Agents; var O = c.Options;
            float ax = oa >= 0 ? O[oa].X : A[a].X, az = oa >= 0 ? O[oa].Z : A[a].Z;
            float bx = ob >= 0 ? O[ob].X : A[b].X, bz = ob >= 0 ? O[ob].Z : A[b].Z;
            if (Dist(ax, az, bx, bz) < SpotSeparation)
                return oa >= 0 && ob >= 0 ? "spotTaken" : SpotNear(c, oa < 0 ? a : b);
            if (oa >= 0 && ob < 0) return PathPastStayer(c, oa, b) ? null : PathNear(c, b);
            if (oa < 0 && ob >= 0) return PathPastStayer(c, ob, a) ? null : PathNear(c, a);
            // both move: walk them together
            if (!WalkTogether(c, a, oa, b, ob, out bool afterArrival)) return afterArrival ? "pathThroughSpot" : "pathsCollide";
            close = PathsClose(c, oa, ob);
            return null;
        }

        private static string SpotNear(Ctx c, int stayer) => c.Agents[stayer].Need ? "spotNearStuck" : "spotNearFixed";
        private static string PathNear(Ctx c, int stayer) => c.Agents[stayer].Need ? "pathThroughStuck" : "pathThroughFixed";

        private static readonly string[] Reasons = { null, null, null, "spotTaken", "spotNearStuck", "spotNearFixed", "pathThroughStuck", "pathThroughFixed", "pathThroughSpot", "pathsCollide" };
        private static byte Code(string why) => (byte)Math.Max(3, Array.IndexOf(Reasons, why));
        private static string Reason(byte code) => code < Reasons.Length ? Reasons[code] : "conflict";

        private static bool PathPastStayer(Ctx c, int o, int stayer)
        {
            var opt = c.Options[o];
            var mover = c.Agents[opt.Agent];
            return PathClearOf(c.Px, c.Pz, opt.PathStart, opt.PathCount, mover.X, mover.Z, c.Agents[stayer].X, c.Agents[stayer].Z);
        }

        internal const float OverlapSlack = 0.05f;   // RC173x rule 2

        /// <summary>
        /// RC173x rule 2 (raid 20261121-131021, 121.3 - 124.1 s): the four followers spawned on one point beside the player. Each had
        /// the same 6 spots (1.8 m and out, away from the player), but only three of them lay 0.9 m apart, so one follower had to
        /// stay - and every path of the other three began inside its 0.55 m clearance, so every plan with a mover was
        /// "pathThroughStuck" and all four stayed: 36 "groupNoSpot" in 3 s, until the player walked off. A path whose start is
        /// already closer than PathBodyClear to a body (they overlap) only has to walk away from it: never closer than it started
        /// (OverlapSlack), and once clear, clear from then on. A path that starts clear keeps PathBodyClear as before.
        /// </summary>
        internal static bool PathClearOf(float[] px, float[] pz, int start, int count, float fromX, float fromZ, float bodyX, float bodyZ)
        {
            float floor = Dist(fromX, fromZ, bodyX, bodyZ);
            if (float.IsNaN(floor)) return false;
            if (floor >= PathBodyClear)
            {
                for (int k = 0; k < count; k++)
                    if (Dist(px[start + k], pz[start + k], bodyX, bodyZ) < PathBodyClear) return false;
                return true;
            }
            for (int k = 0; k < count; k++)
            {
                float d = Dist(px[start + k], pz[start + k], bodyX, bodyZ);
                if (d < floor - OverlapSlack) return false;
                if (d > floor) floor = Math.Min(d, PathBodyClear);
            }
            return true;
        }

        /// <summary>RC173x rule 2: chosen movers that started on top of a follower that stays (or cannot move).</summary>
        private static int CountOverlapStarts(Ctx c)
        {
            int n = 0;
            for (int a = 0; a < c.N; a++)
            {
                if (c.Best[a] < 0) continue;
                for (int b = 0; b < c.N; b++)
                {
                    if (b == a || c.Agents[b].Active || (c.Searchable[b] && c.Best[b] >= 0)) continue;
                    if (Dist(c.Agents[a].X, c.Agents[a].Z, c.Agents[b].X, c.Agents[b].Z) < PathBodyClear) { n++; break; }
                }
            }
            return n;
        }

        /// <summary>
        /// Both followers start together and walk at the same speed; they must keep 0.5 m apart (or not get
        /// closer than they start). afterArrival: the clash happens where b (or a) already stands at its spot.
        /// </summary>
        private static bool WalkTogether(Ctx c, int a, int oa, int b, int ob, out bool afterArrival)
        {
            afterArrival = false;
            float[] arcA = c.Arc[oa], arcB = c.Arc[ob];
            float la = arcA[arcA.Length - 1], lb = arcB[arcB.Length - 1];
            PointAt(c, a, oa, 0f, out float x0, out float z0);
            PointAt(c, b, ob, 0f, out float x1, out float z1);
            float d0 = Dist(x0, z0, x1, z1);
            float limit = Math.Min(MoveClear, d0) - 0.05f;
            float end = Math.Max(la, lb);
            for (float s = SimStep; s <= end + 1e-3f; s += SimStep)
            {
                PointAt(c, a, oa, Math.Min(s, la), out float pxa, out float pza);
                PointAt(c, b, ob, Math.Min(s, lb), out float pxb, out float pzb);
                if (Dist(pxa, pza, pxb, pzb) < limit)
                {
                    afterArrival = s >= la || s >= lb;
                    return false;
                }
            }
            return true;
        }

        private static float[] ArcOf(Ctx c, int a, int o)
        {
            var opt = c.Options[o];
            var arc = new float[opt.PathCount + 1];
            float px = c.Agents[a].X, pz = c.Agents[a].Z;
            for (int k = 0; k < opt.PathCount; k++)
            {
                float x = c.Px[opt.PathStart + k], z = c.Pz[opt.PathStart + k];
                arc[k + 1] = arc[k] + Dist(px, pz, x, z);
                px = x; pz = z;
            }
            return arc;
        }

        private static void PointAt(Ctx c, int a, int o, float s, out float x, out float z)
        {
            var opt = c.Options[o];
            float[] arc = c.Arc[o];
            if (opt.PathCount == 0 || s <= 0f) { x = c.Agents[a].X; z = c.Agents[a].Z; if (opt.PathCount == 0) { x = opt.X; z = opt.Z; } return; }
            int i = 1;
            while (i < arc.Length - 1 && arc[i] < s) i++;
            float s0 = arc[i - 1], s1 = arc[i];
            float ax = i == 1 ? c.Agents[a].X : c.Px[opt.PathStart + i - 2], az = i == 1 ? c.Agents[a].Z : c.Pz[opt.PathStart + i - 2];
            float bx = c.Px[opt.PathStart + i - 1], bz = c.Pz[opt.PathStart + i - 1];
            float f = s1 - s0 > 1e-4f ? Math.Min(1f, (s - s0) / (s1 - s0)) : 1f;
            x = ax + (bx - ax) * f;
            z = az + (bz - az) * f;
        }

        /// <summary>Checks against followers outside the search: those that cannot move, and active walkers.</summary>
        private static bool StaticOk(Ctx c, int a, int o, out string why)
        {
            why = null;
            var opt = c.Options[o];
            for (int b = 0; b < c.N; b++)
            {
                if (b == a || c.Searchable[b]) continue;
                var ag = c.Agents[b];
                if (ag.Active)
                {
                    for (int k = 0; k < ag.ActiveCount; k++)
                        if (Dist(opt.X, opt.Z, c.Px[ag.ActiveStart + k], c.Pz[ag.ActiveStart + k]) < SpotSeparation) { why = "spotOnActivePath"; return false; }
                    if (Dist(opt.X, opt.Z, ag.X, ag.Z) < SpotSeparation) { why = "spotOnActivePath"; return false; }
                    if (ag.ActiveCount > 0)
                    {
                        float cx = c.Px[ag.ActiveStart], cz = c.Pz[ag.ActiveStart];
                        for (int k = 0; k < opt.PathCount; k++)
                            if (Dist(c.Px[opt.PathStart + k], c.Pz[opt.PathStart + k], cx, cz) < PathBodyClear) { why = "pathThroughActive"; return false; }
                    }
                    continue;
                }
                if (Dist(opt.X, opt.Z, ag.X, ag.Z) < SpotSeparation) { why = "spotNearFixed"; return false; }
                // RC173x rule 2: a fixed body the mover starts on top of only has to be walked away from
                if (!PathClearOf(c.Px, c.Pz, opt.PathStart, opt.PathCount, c.Agents[a].X, c.Agents[a].Z, ag.X, ag.Z)) { why = "pathThroughFixed"; return false; }
            }
            return true;
        }

        /// <summary>Why a follower that had to move got no spot: its cheapest option against the final plan.</summary>
        private static string Explain(Ctx c, int a)
        {
            if (c.Domain[a].Count == 0) return c.StaticWhy[a] ?? "noOptions";
            foreach (int o in c.Domain[a])
                for (int b = 0; b < c.N; b++)
                {
                    if (b == a || !c.Searchable[b]) continue;
                    string why = PairWhy(c, a, o, b, c.Best[b], out _);
                    if (why != null) return why;
                }
            return "budget";
        }

        private static bool PathsClose(Ctx c, int oa, int ob)
        {
            var a = c.Options[oa]; var b = c.Options[ob];
            for (int i = 0; i < a.PathCount; i++)
                for (int j = 0; j < b.PathCount; j++)
                    if (Dist(c.Px[a.PathStart + i], c.Pz[a.PathStart + i], c.Px[b.PathStart + j], c.Pz[b.PathStart + j]) < PathPathClear)
                        return true;
            return false;
        }

        private static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
