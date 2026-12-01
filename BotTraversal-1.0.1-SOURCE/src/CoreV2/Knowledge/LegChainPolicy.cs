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
    ///
    /// RC175b (raid 20261122-110641: the Climb + Climb + DropDown way still had no link, "noNextLeg" 2): a leg was told by the
    /// validator's first refusal, so a record refused earlier (the DropDown down from the top: "tooFewNativeSuccesses", 1
    /// proof) was no leg at all and the chain ended with nothing said. A leg is now told by its ends on the NavMesh (the
    /// host's own end tests), and each leg must pass the publish gate of its class on its own (PublishPolicy.Eligibility);
    /// a chain that stops at a leg that does not is refused as "legRefused:" + that gate, so the reason is in link.legChains.
    /// </summary>
    internal static class LegChainPolicy
    {
        internal const int MaxLegs = 4;
        internal const float JoinPlanar = 1.0f, JoinVertical = 0.5f;
        internal const int IdBase = 700000;
        internal const string ChainPrefix = "legs:";

        internal static bool IsLegChain(int id) => id > IdBase && id < IdBase + 100000;

        /// <summary>
        /// RC209 (raid 20261129-214646): chain #700007 = DropDown #46 (top surface 28.23 m down onto an off-NavMesh
        /// bed at 27.77 m) + Climb #43 (the bed back up onto the neighbouring top at 28.37 m) joined two surfaces that the
        /// published WalkThrough #50 already joins in one 0.6 m step (its ends 0.2 m from the chain's). The validator's
        /// "nativeAlreadyConnected" test sees only the plain NavMesh, where the two tops are apart, so the chain was published
        /// and the followers' paths took the down-and-up loop: on the narrow bed one slid into the pocket below, one queued
        /// on it, one stalled at the climb, then RouteAround walked a 194 m plain path. A chain is published after every single
        /// link (it joins the edges last), so a path that may use BT's published links tells whether its ends are already
        /// joined: complete and at most the validator's own detour (straight x 1.25 + 1 m) means the chain is not published.
        /// </summary>
        internal const string AlreadyJoinedReason = "linksAlreadyConnect";
        internal const float JoinedDetourFactor = 1.25f, JoinedDetourMetres = 1f;

        internal static bool AlreadyJoined(bool isChain, bool pathComplete, float pathLength, float straight)
            => isChain && pathComplete && !float.IsNaN(pathLength) && !float.IsInfinity(pathLength) &&
               pathLength <= straight * JoinedDetourFactor + JoinedDetourMetres;

        /// <summary>One record's exit and the next record's entry are the same place.</summary>
        internal static bool Joins(V3 exit, V3 entry)
            => (exit - entry).PlanarLength <= JoinPlanar && Math.Abs(exit.Y - entry.Y) <= JoinVertical;

        internal const string LegRefusedPrefix = "legRefused:";

        /// <summary>RC175b: the first leg starts on the NavMesh and ends off it; a later leg starts off it.</summary>
        internal static bool StartLeg(TraversalEdge e, bool entryOn, bool exitOn) => Usable(e) && entryOn && !exitOn;
        internal static bool NextLeg(TraversalEdge e, bool entryOn) => Usable(e) && !entryOn;

        /// <summary>RC175b: why a leg may not be crossed on its own (its class's publish gate), null when it may.</summary>
        internal static string LegGate(TraversalEdge e) => PublishPolicy.Eligibility(e);

        private static bool Usable(TraversalEdge e) => e != null && e.Legs == null && e.DuplicateOf < 0 && !e.Disabled && e.Quarantine == null;

        /// <summary>
        /// The leg chains among the validated records. <paramref name="entryOnNavMesh"/> and <paramref name="exitOnNavMesh"/>
        /// say whether a record's entry and exit stand on the NavMesh (RC175b: not its reason, which names only the first gate
        /// it failed). A chain ends at the first leg whose exit is on the NavMesh; without one within <see cref="MaxLegs"/> legs
        /// there is no chain. The next leg is the one that passes its gate with the most proofs, starts where the current one
        /// ends and does not lead back to its start; when only legs that fail their gate start there, the chain is refused with
        /// the gate of the one with the most proofs.
        /// </summary>
        internal static List<TraversalEdge> Build(List<TraversalEdge> edges, Func<TraversalEdge, bool> entryOnNavMesh, Func<TraversalEdge, bool> exitOnNavMesh, out Dictionary<string, int> refused)
            => Build(edges, entryOnNavMesh, exitOnNavMesh, null, out refused);

        // ---------------- RC210 walk gaps and on-NavMesh first legs ----------------

        /// <summary>
        /// RC210 (raid 20261201-104641; RC209, F12 test bots): the player climbed onto a narrow top (Climb #330, its exit on a
        /// small NavMesh patch there), walked 2.6 m along the top off the NavMesh and dropped through an opening (DropDown #318,
        /// its entry off the NavMesh, 30 proofs). The followers replayed the trail; the test bots took the long plain way round:
        /// #318 was refused ("entryOffNavMesh") and no chain held it, for a chain needed every leg to start within 1 m of the
        /// last one's end and its first leg to end off the NavMesh. With the host's gap test (<paramref name="gapWalkable"/>:
        /// a standing body clear along the straight line, ground under it) a chain now walks a short gap between two legs (a gap
        /// leg: Walk class, at most <see cref="GapPlanar"/> across and <see cref="GapVertical"/> up or down), and its first leg
        /// may end on the NavMesh when the next leg starts off it (an island start: without a next leg it is no chain and no
        /// refusal, the leg is a link of its own). A direct join still comes first. Without the gap test nothing changes.
        /// </summary>
        internal const float GapPlanar = 3.0f, GapVertical = 0.6f;
        internal const float GapWalkSpeed = 1.2f;    // the gap leg's learned duration: across at a walk
        internal const int GapIdBase = 800000000;    // gap legs: never a link of their own, never an id of the link registry
        internal const string GapKeyPrefix = "gap:";

        internal static bool IsGapLeg(int id) => id > GapIdBase;
        // RC210: the host's body and ground tests of a gap (LearningIntakePolicy's standing body; a crouched one up to 0.95 m)
        internal const float CrouchBodyTop = 0.95f, GroundProbeUp = 0.4f;
        internal const float CrouchPose = 0f;   // a learned crouch record's pose (PosturePolicy.ForcedPose)

        /// <summary>RC210: a Walk or Drop leg of a gap chain crouches where a standing body hits and a crouched one does not.</summary>
        internal static bool LegCrouches(bool standingHits, bool crouchedHits) => standingHits && !crouchedHits;
        private const string IslandNoNext = "islandNoNext";
        internal static bool IsGapLeg(TraversalEdge e) => e != null && IsGapLeg(e.Id);

        /// <summary>RC210: one leg's exit and the next leg's entry are a short walk apart (more than a join, at most a gap).</summary>
        internal static bool Bridges(V3 exit, V3 entry)
        {
            V3 d = entry - exit;
            float planar = d.PlanarLength;
            return !Joins(exit, entry) && !float.IsNaN(planar) && planar <= GapPlanar && Math.Abs(d.Y) <= GapVertical;
        }

        /// <summary>RC210: a first leg that ends on the NavMesh (a chain only when the next leg starts off it).</summary>
        internal static bool IslandStart(TraversalEdge e, bool entryOn, bool exitOn) => Usable(e) && entryOn && exitOn;

        /// <summary>RC210: the straight walk from one leg's exit to the next leg's entry, crossed by the Walk executor.</summary>
        internal static TraversalEdge GapLeg(TraversalEdge from, TraversalEdge to, int id)
        {
            V3 d = to.Entry - from.Exit;
            float planar = d.PlanarLength;
            int proofs = Math.Min(PublishPolicy.Proofs(from), PublishPolicy.Proofs(to));
            return new TraversalEdge
            {
                Id = id,
                Key = GapKeyPrefix + (from.Key ?? ("#" + from.Id)) + ">" + (to.Key ?? ("#" + to.Id)),
                Kind = EdgeKind.WalkThrough,
                Class = EdgeClass.Walk,
                Entry = from.Exit,
                Exit = to.Entry,
                Axis = planar >= 0.5f ? d.PlanarUnit : to.Axis,
                LearnedDuration = Math.Max(0.5f, planar / GapWalkSpeed),
                NativeSuccesses = Math.Max(0, proofs),
                PlayerValidated = true,
                FromCandidate = from.FromCandidate || to.FromCandidate,
                RawEndpoints = true,
                Validated = true,
                Reason = "gapLeg"
            };
        }

        internal static List<TraversalEdge> Build(List<TraversalEdge> edges, Func<TraversalEdge, bool> entryOnNavMesh, Func<TraversalEdge, bool> exitOnNavMesh,
                                                  Func<V3, V3, bool> gapWalkable, out Dictionary<string, int> refused)
        {
            refused = new Dictionary<string, int>(StringComparer.Ordinal);
            var chains = new List<TraversalEdge>();
            if (edges == null) return chains;
            var entryOn = new Dictionary<TraversalEdge, bool>();
            var exitOn = new Dictionary<TraversalEdge, bool>();
            bool EntryOn(TraversalEdge e) { if (!entryOn.TryGetValue(e, out bool v)) entryOn[e] = v = entryOnNavMesh == null || entryOnNavMesh(e); return v; }
            bool ExitOn(TraversalEdge e) { if (!exitOn.TryGetValue(e, out bool v)) exitOn[e] = v = exitOnNavMesh == null || exitOnNavMesh(e); return v; }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int gapIds = 0;
            foreach (TraversalEdge first in edges)
            {
                if (!Usable(first)) continue;
                bool island = false;
                if (!StartLeg(first, EntryOn(first), ExitOn(first)))
                {
                    // RC210: a first leg ending on the NavMesh starts a chain only with the gap test (IslandStart)
                    if (gapWalkable == null || !IslandStart(first, EntryOn(first), ExitOn(first))) continue;
                    island = true;
                }
                string why = LegGate(first);
                if (why != null)
                {
                    if (island) continue;   // RC210: a link of its own or not, never a chain refusal
                    why = LegRefusedPrefix + why; refused.TryGetValue(why, out int r0); refused[why] = r0 + 1; continue;
                }
                var legs = new List<TraversalEdge> { first };
                while (true)
                {
                    TraversalEdge cur = legs[legs.Count - 1];
                    TraversalEdge next = null, gated = null;
                    string gatedWhy = null;
                    bool viaGap = false;
                    foreach (TraversalEdge n in edges)
                    {
                        if (!Usable(n) || legs.Contains(n)) continue;
                        if (!Joins(cur.Exit, n.Entry)) continue;
                        if (Joins(n.Exit, cur.Entry)) continue;   // the way back
                        if (!NextLeg(n, EntryOn(n))) continue;
                        string gate = LegGate(n);
                        if (gate != null)
                        {
                            if (gated == null || PublishPolicy.Proofs(n) > PublishPolicy.Proofs(gated)) { gated = n; gatedWhy = gate; }
                            continue;
                        }
                        if (next == null || PublishPolicy.Proofs(n) > PublishPolicy.Proofs(next)) next = n;
                    }
                    if (next == null && gapWalkable != null && legs.Count + 1 < MaxLegs)
                    {
                        // RC210: no leg starts where this one ends: one that starts a short walk away, a gap leg first
                        foreach (TraversalEdge n in edges)
                        {
                            if (!Usable(n) || legs.Contains(n)) continue;
                            if (!Bridges(cur.Exit, n.Entry)) continue;
                            if (Joins(n.Exit, cur.Entry) || Bridges(n.Exit, cur.Entry)) continue;   // the way back
                            if (!NextLeg(n, EntryOn(n)) || LegGate(n) != null) continue;
                            if (next != null && PublishPolicy.Proofs(n) <= PublishPolicy.Proofs(next)) continue;
                            if (!gapWalkable(cur.Exit, n.Entry)) continue;
                            next = n;
                        }
                        viaGap = next != null;
                    }
                    if (next == null)
                    {
                        if (island && legs.Count == 1) { why = IslandNoNext; break; }
                        why = gated != null ? LegRefusedPrefix + gatedWhy : "noNextLeg"; break;
                    }
                    if (viaGap) legs.Add(GapLeg(cur, next, GapIdBase + (++gapIds)));
                    legs.Add(next);
                    if (ExitOn(next)) break;
                    if (legs.Count >= MaxLegs) { why = "tooManyLegs"; break; }
                }
                if (why == IslandNoNext) continue;   // RC210: the island leg is a link of its own; nothing to report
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
