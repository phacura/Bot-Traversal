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
    ///  - a path that runs through a teammate who could move adds that teammate to the group (it is moved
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

        internal struct Agent
        {
            public float X, Z;
            /// <summary>Must move (conflict with the player or another body).</summary>
            public bool Need;
            /// <summary>May be moved if it stands in someone's way.</summary>
            public bool Movable;
            /// <summary>Distance to the player; agents are assigned farthest first.</summary>
            public float PlayerDistance;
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
        }

        internal static Plan Assign(Agent[] agents, int agentCount, Option[] options, int optionCount, float[] px, float[] pz)
        {
            var need = new bool[agentCount];
            for (int i = 0; i < agentCount; i++) need[i] = agents[i].Need;
            var chosen = new int[agentCount];
            var processed = new bool[agentCount];
            int rounds = 0, added = 0;
            var order = new List<int>(agentCount);
            var blockers = new List<int>(4);
            var best = new List<int>(4);
            for (; rounds < MaxRounds; rounds++)
            {
                for (int i = 0; i < agentCount; i++) { chosen[i] = -1; processed[i] = false; }
                order.Clear();
                for (int i = 0; i < agentCount; i++) if (need[i]) order.Add(i);
                order.Sort((a, b) => agents[b].PlayerDistance.CompareTo(agents[a].PlayerDistance));
                bool grew = false;
                foreach (int a in order)
                {
                    int bestOption = -1;
                    float bestCost = float.MaxValue;
                    best.Clear();
                    for (int o = 0; o < optionCount; o++)
                    {
                        if (options[o].Agent != a) continue;
                        if (!Evaluate(a, o, agents, agentCount, need, chosen, processed, options, px, pz, blockers, out float cost)) continue;
                        if (cost < bestCost)
                        {
                            bestCost = cost;
                            bestOption = o;
                            best.Clear();
                            best.AddRange(blockers);
                        }
                    }
                    chosen[a] = bestOption;
                    processed[a] = true;
                    foreach (int b in best)
                        if (!need[b]) { need[b] = true; grew = true; added++; }
                }
                if (!grew) { rounds++; break; }
            }
            return new Plan { Chosen = chosen, Moves = need, Rounds = rounds, BlockersAdded = added };
        }

        private static bool Evaluate(int a, int o, Agent[] agents, int agentCount, bool[] need, int[] chosen, bool[] processed,
            Option[] options, float[] px, float[] pz, List<int> blockers, out float cost)
        {
            blockers.Clear();
            Option opt = options[o];
            cost = opt.Cost;
            for (int b = 0; b < agentCount; b++)
            {
                if (b == a) continue;
                float fx = chosen[b] >= 0 ? options[chosen[b]].X : agents[b].X;
                float fz = chosen[b] >= 0 ? options[chosen[b]].Z : agents[b].Z;
                if (Dist(opt.X, opt.Z, fx, fz) < SpotSeparation)
                {
                    if (need[b] && !processed[b]) cost += PendingPenalty; // it is still to move away
                    else return false;
                }
            }
            for (int k = 0; k < opt.PathCount; k++)
            {
                float x = px[opt.PathStart + k], z = pz[opt.PathStart + k];
                for (int b = 0; b < agentCount; b++)
                {
                    // A teammate that will move vacates its spot; one that found no spot stays in the way.
                    if (b == a || (need[b] && (!processed[b] || chosen[b] >= 0))) continue;
                    if (Dist(x, z, agents[b].X, agents[b].Z) >= PathBodyClear) continue;
                    if (need[b] || !agents[b].Movable) return false; // stuck teammate or one that cannot move
                    if (!blockers.Contains(b)) blockers.Add(b);
                }
            }
            cost += BlockerPenalty * blockers.Count;
            for (int b = 0; b < agentCount; b++)
            {
                if (b == a || chosen[b] < 0) continue;
                Option other = options[chosen[b]];
                if (PathsClose(opt, other, px, pz)) cost += CrossPenalty;
            }
            return true;
        }

        private static bool PathsClose(Option a, Option b, float[] px, float[] pz)
        {
            for (int i = 0; i < a.PathCount; i++)
                for (int j = 0; j < b.PathCount; j++)
                    if (Dist(px[a.PathStart + i], pz[a.PathStart + i], px[b.PathStart + j], pz[b.PathStart + j]) < PathPathClear)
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
