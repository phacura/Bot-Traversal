#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>
    /// RC176a pure rule (offline-tested): which NavMesh agent types a private link is tried with, in order.
    ///
    /// A NavMeshLinkData attaches only to the NavMesh surface baked for its own agentTypeID. BT published every link with
    /// agent type 0. When the map's NavMesh is replaced at raid start (another mod loads its own NavMeshData, baked for
    /// other agent types), a type-0 link attaches to nothing: every self-check failed and no link was published for the
    /// raid (raid 20261122-213046: 101 of 101 "selfCheckFailed", the one-frame probe's link unused, 5 agent types in the
    /// NavMesh settings). The agent type is therefore resolved from what is loaded, not assumed:
    ///  - the type that already made a link work this raid comes first;
    ///  - then the agent types of the scene's NavMeshAgent components (most agents first), then the other types of the
    ///    NavMesh settings, each only where a NavMesh surface of that type lies under both ends of the link;
    ///  - when no type has a surface under both ends, type 0 alone (the old behaviour - nothing is lost).
    /// The caller tries them in order until its own path check uses the link, and remembers the one that did.
    /// </summary>
    internal static class LinkAgentTypePolicy
    {
        internal const int Fallback = 0;
        internal const int MaxCandidates = 8;

        /// <summary>
        /// The candidates in order (no duplicates, at most <see cref="MaxCandidates"/>). <paramref name="agentTypes"/>: the
        /// NavMeshAgent components' types, most used first; <paramref name="settingsTypes"/>: the NavMesh settings' types;
        /// <paramref name="surfacedAtBothEnds"/>: a surface of that type lies under both ends (null: unknown, every type is kept).
        /// </summary>
        internal static List<int> Candidates(int? remembered, IList<int> agentTypes, IList<int> settingsTypes, Func<int, bool> surfacedAtBothEnds)
        {
            var list = new List<int>(MaxCandidates);
            if (remembered.HasValue) Add(list, remembered.Value, surfacedAtBothEnds);
            if (agentTypes != null) foreach (int t in agentTypes) Add(list, t, surfacedAtBothEnds);
            if (settingsTypes != null) foreach (int t in settingsTypes) Add(list, t, surfacedAtBothEnds);
            if (list.Count == 0) list.Add(Fallback);
            return list;
        }

        private static void Add(List<int> list, int type, Func<int, bool> surfaced)
        {
            if (list.Count >= MaxCandidates || list.Contains(type)) return;
            bool ok;
            try { ok = surfaced == null || surfaced(type); } catch { ok = false; }
            if (ok) list.Add(type);
        }

        /// <summary>Types ordered by how many agents use them (most first; ties by first seen).</summary>
        internal static List<int> ByUse(IList<int> agentTypeOfEachAgent)
        {
            var counts = new Dictionary<int, int>();
            var order = new List<int>();
            if (agentTypeOfEachAgent != null)
                foreach (int t in agentTypeOfEachAgent)
                {
                    if (!counts.TryGetValue(t, out int n)) order.Add(t);
                    counts[t] = n + 1;
                }
            var result = new List<int>(order);
            result.Sort((a, b) => { int c = counts[b].CompareTo(counts[a]); return c != 0 ? c : order.IndexOf(a).CompareTo(order.IndexOf(b)); });
            return result;
        }
    }
}
