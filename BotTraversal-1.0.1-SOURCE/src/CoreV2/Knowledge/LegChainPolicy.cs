#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC175a (raid 20261122-094808: the followers never took a Climb + Climb + DropDown way): a record whose exit stands off
    /// the NavMesh (Climb #4 onto a low top, "exitOffNavMesh") and the record that starts where it ends (Climb #19 from that
    /// top onto a higher one, "entryOffNavMesh") are each refused, though the players
    /// crossed them 43 and 49 times and the trail crossed both in a row. A leg chain joins such records into one link: it
    /// starts on the NavMesh, every leg ends where the next begins, and only the last leg's exit is on the NavMesh again. The
    /// link is published like any edge (EdgeValidator, from the first leg's entry to the last leg's exit); the agent crosses
    /// it leg by leg, each with its own executor (TraversalAgent.ContinueLeg). Nothing here is fixed to a place or a map.
    /// </summary>
    internal static class LegChainPolicy
    {
        internal const int MaxLegs = 4;
        internal const float JoinPlanar = 1.0f, JoinVertical = 0.5f;
        internal const int IdBase = 700000;
        internal const string ChainPrefix = "legs:";

        internal static bool IsLegChain(int id) => id > IdBase && id < IdBase + 100000;

        /// <summary>One record's exit and the next record's entry are the same place.</summary>
        internal static bool Joins(V3 exit, V3 entry)
            => (exit - entry).PlanarLength <= JoinPlanar && Math.Abs(exit.Y - entry.Y) <= JoinVertical;

        /// <summary>The validator refused the record only for an end off the NavMesh (every gate before it was passed).</summary>
        internal static bool StartLeg(TraversalEdge e) => Usable(e) && e.Reason == "exitOffNavMesh";
        internal static bool NextLeg(TraversalEdge e) => Usable(e) && e.Reason == "entryOffNavMesh";

        private static bool Usable(TraversalEdge e) => e != null && e.Legs == null && e.DuplicateOf < 0 && !e.Disabled && e.Quarantine == null;

        /// <summary>
        /// The leg chains among the validated records. <paramref name="exitOnNavMesh"/> says whether a record's exit stands on
        /// the NavMesh (the record's own entry was off it, so its reason says nothing about its exit). A chain ends at the first
        /// leg whose exit is on the NavMesh; without one within <see cref="MaxLegs"/> legs there is no chain. The next leg is
        /// the one with the most proofs that starts where the current one ends and does not lead back to its start.
        /// </summary>
        internal static List<TraversalEdge> Build(List<TraversalEdge> edges, Func<TraversalEdge, bool> exitOnNavMesh, out Dictionary<string, int> refused)
        {
            refused = new Dictionary<string, int>(StringComparer.Ordinal);
            var chains = new List<TraversalEdge>();
            if (edges == null) return chains;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (TraversalEdge first in edges)
            {
                if (!StartLeg(first)) continue;
                var legs = new List<TraversalEdge> { first };
                string why = null;
                while (true)
                {
                    TraversalEdge cur = legs[legs.Count - 1];
                    TraversalEdge next = null;
                    foreach (TraversalEdge n in edges)
                    {
                        if (!NextLeg(n) || legs.Contains(n)) continue;
                        if (!Joins(cur.Exit, n.Entry)) continue;
                        if (Joins(n.Exit, cur.Entry)) continue;   // the way back
                        if (next == null || PublishPolicy.Proofs(n) > PublishPolicy.Proofs(next)) next = n;
                    }
                    if (next == null) { why = "noNextLeg"; break; }
                    legs.Add(next);
                    if (exitOnNavMesh != null && exitOnNavMesh(next)) break;
                    if (legs.Count >= MaxLegs) { why = "tooManyLegs"; break; }
                }
                if (why != null) { refused.TryGetValue(why, out int r); refused[why] = r + 1; continue; }
                TraversalEdge chain = Compose(legs, IdBase + chains.Count + 1);
                if (!seen.Add(chain.Key)) continue;
                chains.Add(chain);
            }
            return chains;
        }

        /// <summary>The link of the legs: the first leg's entry and class (its executor starts the crossing) to the last leg's exit.</summary>
        internal static TraversalEdge Compose(List<TraversalEdge> legs, int id)
        {
            TraversalEdge first = legs[0], last = legs[legs.Count - 1];
            var keys = new List<string>(legs.Count);
            var kinds = new List<string>(legs.Count);
            float duration = 0f;
            int proofs = int.MaxValue, failures = 0;
            foreach (TraversalEdge l in legs)
            {
                keys.Add(l.Key ?? ("#" + l.Id));
                kinds.Add(l.Kind.ToString());
                duration += float.IsNaN(l.LearnedDuration) || l.LearnedDuration <= 0f ? 1f : l.LearnedDuration;
                proofs = Math.Min(proofs, PublishPolicy.Proofs(l));
                failures = Math.Max(failures, Math.Max(0, l.Failures));
            }
            V3 span = last.Exit - first.Entry;
            V3 axis = span.PlanarLength >= 0.5f ? span.PlanarUnit : first.Axis;
            return new TraversalEdge
            {
                Id = id,
                Key = string.Join("+", keys),
                Kind = first.Kind,
                Class = first.Class,
                Entry = first.Entry,
                Exit = last.Exit,
                Axis = axis,
                LearnedDuration = duration,
                NativeSuccesses = proofs == int.MaxValue ? 0 : proofs,
                Failures = failures,
                Vault = first.Vault,
                Jump = first.Jump,
                Crouch = false,
                Chain = ChainPrefix + string.Join("+", kinds),
                Legs = new List<TraversalEdge>(legs),
                RawEndpoints = true
            };
        }
    }
}
