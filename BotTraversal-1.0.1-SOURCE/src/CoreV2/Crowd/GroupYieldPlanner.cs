#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC166b group yield planner (pure, offline-tested). The RC165 controller let every follower pick its
    /// own spot and path at the same moment (RC166 raid: 124 of 172 yields started within 0.6 s of another
    /// follower's yield), so paths crossed, one follower's spot sat where another stood and they pushed and
    /// jammed each other. This assigns spots to the whole group at once:
    ///  - every final position (assigned spot, or current position of a follower that stays) is at least
    ///    0.9 m from every other final position;
    ///  - a path or a spot that runs through a teammate who could move (and has a spot of its own) adds
    ///    that teammate to the group (RC166c: also when the spot itself is where it stands; it is moved
    ///    out of the way instead of being pushed); through a teammate who cannot move, the option is refused;
    ///  - paths that come within 0.5 m of each other cost extra;
    ///  - agents are assigned farthest from the player first, so the end of a queue clears the way for the
    ///    ones behind it; up to four rounds absorb the teammates found in the way.
    /// The host prefilters options against the player (sweep, clearance, path through the player).
    /// </summary>
    internal static class GroupYieldPlanner
    {
        internal const float SpotSeparation = 0.9f;
        internal const float PathBodyClear = 0.55f;
        internal const float PathPathClear = 0.5f;
        internal const float BlockerPenalty = 1.0f;
        internal const float CrossPenalty = 1.5f;
        internal const float PendingPenalty = 0.4f;
        internal const int MaxRounds = 4;
        /// <summary>RC166e: a pushed follower's spot must keep this far from the pusher's path.</summary>
        internal const float PushClear = 0.75f;
        internal const int MaxPushes = 6;

        /// <summary>
        /// RC166e: follower <see cref="Agent"/> may not stop within <see cref="PushClear"/> of this path
        /// (the path another follower needs to walk). RC166d raid 297 s: in a lane the follower in front got a
        /// spot 0.9 m further on and the one behind it a walk-ahead path straight through that spot.
        /// </summary>
        private struct Zone
        {
            public int Agent, PathStart, PathCount, Option;
        }

        internal struct Agent
        {
            public float X, Z;
            /// <summary>Must move (conflict with the player or another body).</summary>
            public bool Need;
            /// <summary>May be moved if it stands in someone's way.</summary>
            public bool Movable;
            /// <summary>Distance to the player; agents are assigned farthest first.</summary>
            public float PlayerDistance;
            /// <summary>
            /// RC166d: a follower still walking an earlier yield. X/Z is its target; the sampled remaining
            /// path (from where it stands now) is in the shared point arrays. RC166c planned new yields
            /// through those paths (RC166c raid: 7 contacts between two yielding followers).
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
            public bool[] Moves;     // final need set
            public int Rounds;
            public int BlockersAdded;
            /// <summary>RC166c: why an agent that had to move got no spot (null when it got one).</summary>
            public string[] Why;
        }

        internal static Plan Assign(Agent[] agents, int agentCount, Option[] options, int optionCount, float[] px, float[] pz)
        {
            var need = new bool[agentCount];
            for (int i = 0; i < agentCount; i++) need[i] = agents[i].Need;
            // RC166c: a teammate can only be recruited if it has somewhere to go.
            var hasOptions = new bool[agentCount];
            for (int o = 0; o < optionCount; o++) if (options[o].Agent >= 0 && options[o].Agent < agentCount) hasOptions[options[o].Agent] = true;
            var chosen = new int[agentCount];
            var processed = new bool[agentCount];
            var stuck = new bool[agentCount];
            var why = new string[agentCount];
            var stuckWhy = new string[agentCount];
            int rounds = 0, added = 0;
            var order = new List<int>(agentCount);
            var blockers = new List<int>(4);
            var best = new List<int>(4);
            var recruits = new List<int>(4);
            var pushes = new List<int>(4);
            var bestPushes = new List<int>(4);
            var zones = new List<Zone>(4);
            var pushRequests = new List<KeyValuePair<int, int[]>>(4);
            var triedPushes = new HashSet<long>();
            for (; rounds < MaxRounds; rounds++)
            {
                // RC166c: the last round may not recruit anyone new, so every chosen option is consistent
                // with the final set of movers.
                bool allowGrow = rounds < MaxRounds - 1;
                order.Clear();
                for (int i = 0; i < agentCount; i++) { stuck[i] = false; if (need[i]) order.Add(i); }
                order.Sort((x, y) => agents[y].PlayerDistance.CompareTo(agents[x].PlayerDistance));
                // RC166c: a mover that ends up without a spot stays where it is. Options chosen earlier in the
                // pass assumed it would leave, so the pass is repeated with it marked stuck until no new
                // follower gets stuck (at most once per follower).
                for (int pass = 0; pass <= agentCount + 2 * MaxPushes + 1; pass++)
                {
                    for (int i = 0; i < agentCount; i++) { chosen[i] = -1; processed[i] = false; why[i] = null; }
                    recruits.Clear();
                    pushRequests.Clear();
                    foreach (int a in order)
                    {
                        processed[a] = true;
                        if (stuck[a]) { why[a] = stuckWhy[a]; continue; }
                        int bestOption = -1, bestPush = -1;
                        float bestCost = float.MaxValue, bestPushCost = float.MaxValue;
                        string lastReject = hasOptions[a] ? null : "noOptions";
                        best.Clear();
                        for (int o = 0; o < optionCount; o++)
                        {
                            if (options[o].Agent != a) continue;
                            if (!Evaluate(a, o, agents, agentCount, need, chosen, processed, stuck, hasOptions, options, px, pz, blockers, allowGrow,
                                    zones, pushes, out float cost, out string reject))
                            {
                                lastReject = reject;
                                if (pushes.Count > 0 && cost < bestPushCost)
                                {
                                    bestPushCost = cost;
                                    bestPush = o;
                                    bestPushes.Clear();
                                    bestPushes.AddRange(pushes);
                                }
                                continue;
                            }
                            if (cost < bestCost)
                            {
                                bestCost = cost;
                                bestOption = o;
                                best.Clear();
                                best.AddRange(blockers);
                            }
                        }
                        chosen[a] = bestOption;
                        if (bestOption < 0) why[a] = lastReject ?? "noOptions";
                        if (bestOption < 0 && bestPush >= 0) pushRequests.Add(new KeyValuePair<int, int[]>(bestPush, bestPushes.ToArray()));
                        foreach (int r in best) if (!recruits.Contains(r)) recruits.Add(r);
                    }
                    // RC166e: a follower whose only way runs through a spot just given to another follower
                    // pushes that follower on: its spot may no longer lie on that path, and the pass is redone.
                    // A push that left the pushed follower without any spot is undone and never tried again.
                    if (zones.RemoveAll(z => chosen[z.Agent] < 0) > 0) continue;
                    bool pushed = false;
                    foreach (var req in pushRequests)
                        foreach (int b in req.Value)
                        {
                            if (triedPushes.Count >= MaxPushes) break;
                            if (!triedPushes.Add(((long)b << 32) | (uint)req.Key)) continue;
                            zones.Add(new Zone { Agent = b, Option = req.Key, PathStart = options[req.Key].PathStart, PathCount = options[req.Key].PathCount });
                            pushed = true;
                        }
                    if (pushed) continue;
                    bool newStuck = false;
                    foreach (int a in order) if (chosen[a] < 0 && !stuck[a]) { stuck[a] = true; stuckWhy[a] = why[a]; newStuck = true; }
                    if (!newStuck) break;
                }
                bool grew = false;
                foreach (int r in recruits)
                    if (!need[r]) { need[r] = true; grew = true; added++; }
                if (!grew) { rounds++; break; }
            }
            return new Plan { Chosen = chosen, Moves = need, Rounds = rounds, BlockersAdded = added, Why = why };
        }

        private static bool Evaluate(int a, int o, Agent[] agents, int agentCount, bool[] need, int[] chosen, bool[] processed, bool[] stuck, bool[] hasOptions,
            Option[] options, float[] px, float[] pz, List<int> blockers, bool allowGrow, List<Zone> zones, List<int> pushes,
            out float cost, out string reject)
        {
            blockers.Clear();
            pushes.Clear();
            reject = null;
            Option opt = options[o];
            cost = opt.Cost;
            // RC166e: pushed on - keep off the path another follower needs.
            foreach (var zone in zones)
            {
                if (zone.Agent != a) continue;
                for (int k = 0; k < zone.PathCount; k++)
                    if (Dist(opt.X, opt.Z, px[zone.PathStart + k], pz[zone.PathStart + k]) < PushClear)
                    { reject = "pushedOn"; return false; }
            }
            for (int b = 0; b < agentCount; b++)
            {
                if (b == a) continue;
                float fx = chosen[b] >= 0 ? options[chosen[b]].X : agents[b].X;
                float fz = chosen[b] >= 0 ? options[chosen[b]].Z : agents[b].Z;
                if (Dist(opt.X, opt.Z, fx, fz) >= SpotSeparation) continue;
                if (need[b] && !stuck[b] && !processed[b]) { cost += PendingPenalty; continue; } // it is still to move away
                if (need[b]) { reject = chosen[b] >= 0 ? "spotTaken" : "spotNearStuck"; return false; }
                // RC166c: an idle teammate standing on the spot is asked to move (RC166b refused the option,
                // so in a single-file lane every spot behind a follower was "occupied" by the next one and
                // nobody moved - 379 groupNoSpot in the RC166b raid).
                if (agents[b].Movable && hasOptions[b] && allowGrow) { if (!blockers.Contains(b)) blockers.Add(b); continue; }
                reject = "spotNearFixed";
                return false;
            }
            // RC166d: never park on, or walk through the body of, a teammate still walking its yield path.
            for (int b = 0; b < agentCount; b++)
            {
                if (b == a || !agents[b].Active) continue;
                for (int k = 0; k < agents[b].ActiveCount; k++)
                    if (Dist(opt.X, opt.Z, px[agents[b].ActiveStart + k], pz[agents[b].ActiveStart + k]) < SpotSeparation)
                    { reject = "spotOnActivePath"; return false; }
                if (agents[b].ActiveCount > 0)
                {
                    float cx = px[agents[b].ActiveStart], cz = pz[agents[b].ActiveStart];
                    for (int k = 0; k < opt.PathCount; k++)
                        if (Dist(px[opt.PathStart + k], pz[opt.PathStart + k], cx, cz) < PathBodyClear)
                        { reject = "pathThroughActive"; return false; }
                    if (PathsClose(opt, agents[b].ActiveStart, agents[b].ActiveCount, px, pz)) cost += CrossPenalty;
                }
            }
            for (int k = 0; k < opt.PathCount; k++)
            {
                float x = px[opt.PathStart + k], z = pz[opt.PathStart + k];
                for (int b = 0; b < agentCount; b++)
                {
                    // A teammate that will move vacates its spot; one that found no spot stays in the way.
                    if (b == a || (need[b] && !stuck[b] && (!processed[b] || chosen[b] >= 0))) continue;
                    if (Dist(x, z, agents[b].X, agents[b].Z) >= PathBodyClear) continue;
                    if (need[b]) { reject = "pathThroughStuck"; return false; }
                    if (!agents[b].Movable || !hasOptions[b] || !allowGrow) { reject = "pathThroughFixed"; return false; }
                    if (!blockers.Contains(b)) blockers.Add(b);
                }
            }
            cost += BlockerPenalty * blockers.Count;
            for (int b = 0; b < agentCount; b++)
            {
                if (b == a || chosen[b] < 0) continue;
                Option other = options[chosen[b]];
                if (PathsClose(opt, other, px, pz)) cost += CrossPenalty;
                // RC166e: never walk through the spot where another follower will be standing.
                for (int k = 0; k < opt.PathCount; k++)
                    if (Dist(px[opt.PathStart + k], pz[opt.PathStart + k], other.X, other.Z) < PathBodyClear)
                    {
                        if (!pushes.Contains(b)) pushes.Add(b);
                        break;
                    }
            }
            if (pushes.Count > 0) { reject = "pathThroughSpot"; return false; }
            return true;
        }

        private static bool PathsClose(Option a, Option b, float[] px, float[] pz) => PathsClose(a, b.PathStart, b.PathCount, px, pz);

        private static bool PathsClose(Option a, int start, int count, float[] px, float[] pz)
        {
            for (int i = 0; i < a.PathCount; i++)
                for (int j = 0; j < count; j++)
                    if (Dist(px[a.PathStart + i], pz[a.PathStart + i], px[start + j], pz[start + j]) < PathPathClear)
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
