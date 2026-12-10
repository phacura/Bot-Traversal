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
        /// RC230 (raid 20261206-215858, a box-to-top route): the player walked 3.5-4.0 m along a top off the NavMesh
        /// between two legs; with 3 m no chain formed (noNextLeg) and the followers chased partial paths round. The gap may now
        /// be 4.5 m across (was: 3.0 m) - still within a demonstration chain's spatial gap (CapturePolicy.ChainMaxMetres) and
        /// still only where the host's test finds a standing body clear and ground under every step of it.
        /// </summary>
        internal const float GapPlanar = 4.5f, GapVertical = 0.6f;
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

        /// <summary>
        /// RC213 (raid 20261201-130037, F12 test bots; RC212): the line a gap leg is walked along - the line the host tested
        /// (its lane, or its entry and exit when the gap is straight), not the straight line from wherever the leg before it
        /// left the body. The Walk executor's lane is the body, this line, then the settle point, and the line's first point
        /// (where the test began) is a gate the body reaches before it walks on (LanePolicy.GateStart). Any other Walk edge: its
        /// learned lane, as before.
        /// </summary>
        internal static List<V3> WalkLine(TraversalEdge e)
        {
            if (e == null) return null;
            if (!IsGapLeg(e)) return e.Lane;
            if (e.Lane != null && e.Lane.Count >= 2) return e.Lane;
            if (float.IsNaN(e.Entry.X) || float.IsNaN(e.Exit.X)) return null;
            return new List<V3> { e.Entry, e.Exit };
        }

        /// <summary>
        /// RC213: where a crouched gap leg goes down - the first sample of its tested line where a standing body hits (the
        /// samples in walking order); -1 when there is none. Before it the body walks standing, as the player and the followers
        /// do over a crack (RC195); the crouch of the whole leg made the body creep into the crack it should have stepped over.
        /// </summary>
        internal static int CrouchFromIndex(IList<bool> standingHits)
        {
            if (standingHits == null) return -1;
            for (int i = 0; i < standingHits.Count; i++) if (standingHits[i]) return i;
            return -1;
        }

        /// <summary>RC210: one leg's exit and the next leg's entry are a short walk apart (more than a join, at most a gap).</summary>
        internal static bool Bridges(V3 exit, V3 entry)
        {
            V3 d = entry - exit;
            float planar = d.PlanarLength;
            return !Joins(exit, entry) && !float.IsNaN(planar) && planar <= GapPlanar && Math.Abs(d.Y) <= GapVertical;
        }

        /// <summary>RC210: a first leg that ends on the NavMesh (a chain only when the next leg starts off it).</summary>
        internal static bool IslandStart(TraversalEdge e, bool entryOn, bool exitOn) => Usable(e) && entryOn && exitOn;

        // ---------------- RC211 the gap's lane ----------------

        /// <summary>
        /// RC211 (raid 20261201-113546; RC210, F12 test bots): Climb #330 was published and a test bot climbed it, but the gap
        /// to DropDown #318 failed the host's test, so no chain; the bot stood on the top (a NavMesh patch whose only way is
        /// the climb) until the test tool moved it. The player crosses there along one line: from the top over a narrow crack
        /// onto the sill (RC195: 0.15 - 0.3 m) where the straight line from the climb's exit to the drop's entry need not go.
        /// The host now stands the body on the ground under each point (not on the straight line), lets a body step over a
        /// crack of up to <see cref="GapStride"/> with ground on both sides, and when the straight line is not clean, bends
        /// the lane through a point the player stood on (another record's end, <see cref="Waypoints"/>). A gap leg follows
        /// its lane. Every gap test is logged (link.gapTest: the first point that failed and what it hit).
        /// </summary>
        internal const float GapStride = 0.6f;       // a crack a walking body steps over (ground before and after it)
        internal const float GapBend = 1.0f;         // what a bent lane may add over the straight gap
        internal const float WaypointMinMetres = 0.3f;
        internal const int MaxWaypoints = 6;
        internal const string GapBodyBlocked = "bodyBlocked", GapNoGround = "noGround";

        // ---------------- RC212 the layers a body stands on and is stopped by ----------------

        /// <summary>
        /// RC212 (raid 20261201-120243; RC211, F12 test bots): the gap tests from Climb #330's top to DropDown #318 failed:
        /// no ground under the drop's entry (the ledge the player crouched on) and, on the straight line, a pane's
        /// ballistic collider. The host's rays used the bullet layers (high-poly colliders and terrain), which need not be
        /// what a character stands on or is stopped by. The ground is now either (the bullet layers or the layers the game's
        /// own player collides with), the body is tested against the player's collision layers (the bullet layers when the
        /// game gives none). Both masks are read from the game at run time.
        /// </summary>
        internal static int GapMasks(int highPolyWithTerrain, int playerStatic, out int body)
        {
            body = playerStatic != 0 ? playerStatic : highPolyWithTerrain;
            return highPolyWithTerrain | playerStatic;
        }

        /// <summary>
        /// RC211: the verdict of one straight segment sampled every <paramref name="step"/> metres: null when a body walks it;
        /// <see cref="GapBodyBlocked"/> at the first sample a standing and a crouched body both hit; <see cref="GapNoGround"/>
        /// when the first or last sample has no ground or a run of samples without ground is longer than a stride.
        /// <paramref name="at"/> is the failing sample, <paramref name="stride"/> the longest crack stepped over (metres).
        /// </summary>
        internal static string GapSamples(IList<bool> ground, IList<bool> blocked, float step, out int at, out float stride)
            => GapSamples(ground, blocked, step, false, out at, out stride);

        /// <summary>
        /// RC212: <see cref="GapSamples(IList{bool}, IList{bool}, float, out int, out float)"/> where both ends of the segment
        /// are points the player stood on (a record's settled end, a waypoint): with <paramref name="endsStood"/> an end has
        /// ground by the demonstration even where the host's ray finds none; the samples between still need it.
        /// </summary>
        internal static string GapSamples(IList<bool> ground, IList<bool> blocked, float step, bool endsStood, out int at, out float stride)
        {
            at = -1; stride = 0f;
            if (ground == null || blocked == null || ground.Count == 0 || ground.Count != blocked.Count || !(step > 0f)) { at = 0; return GapNoGround; }
            int run = 0;
            for (int i = 0; i < ground.Count; i++)
            {
                if (blocked[i]) { at = i; return GapBodyBlocked; }
                bool end = i == 0 || i == ground.Count - 1;
                if (ground[i] || (end && endsStood)) { run = 0; continue; }   // RC212: an end the player stood on
                if (end) { at = i; return GapNoGround; }
                run++;
                if (run * step > GapStride + 1e-4f) { at = i; return GapNoGround; }
                if (run * step > stride) stride = run * step;
            }
            return null;
        }

        /// <summary>
        /// RC211: points the player stood on that a gap's lane may bend through, best first: within <see cref="GapVertical"/>
        /// of both ends, at least <see cref="WaypointMinMetres"/> from each, adding at most <see cref="GapBend"/> to the
        /// straight gap; nearer than 0.2 m to a better one is the same point. At most <see cref="MaxWaypoints"/>.
        /// </summary>
        internal static List<V3> Waypoints(V3 a, V3 b, IEnumerable<V3> points)
        {
            var found = new List<KeyValuePair<float, V3>>();
            float straight = (b - a).PlanarLength;
            if (points == null || float.IsNaN(straight)) return new List<V3>();
            foreach (V3 w in points)
            {
                if (float.IsNaN(w.X) || float.IsNaN(w.Y) || float.IsNaN(w.Z)) continue;
                float da = (w - a).PlanarLength, db = (b - w).PlanarLength;
                if (da < WaypointMinMetres || db < WaypointMinMetres) continue;
                if (Math.Abs(w.Y - a.Y) > GapVertical || Math.Abs(w.Y - b.Y) > GapVertical) continue;
                float added = da + db - straight;
                if (added > GapBend) continue;
                found.Add(new KeyValuePair<float, V3>(added, w));
            }
            found.Sort((x, y) => x.Key.CompareTo(y.Key));
            var result = new List<V3>();
            foreach (var kv in found)
            {
                bool same = false;
                foreach (V3 r in result) if ((r - kv.Value).PlanarLength < 0.2f && Math.Abs(r.Y - kv.Value.Y) < 0.2f) { same = true; break; }
                if (same) continue;
                result.Add(kv.Value);
                if (result.Count >= MaxWaypoints) break;
            }
            return result;
        }

        /// <summary>
        /// RC211: which lane a gap takes. A clean lane (no crack) before one that steps over a crack; then the shorter.
        /// Not walkable: never.
        /// </summary>
        internal static float RouteRank(bool walkable, float stride, float added)
            => !walkable ? float.PositiveInfinity : (stride > 0f ? 1000f : 0f) + Math.Max(0f, added);

        /// <summary>RC211: an island chain over a gap starts at the island's exit when the island leg is a link of its own.</summary>
        internal static bool TailOnly(TraversalEdge island) => island != null && island.Publishable;

        /// <summary>RC210: the straight walk from one leg's exit to the next leg's entry, crossed by the Walk executor.</summary>
        internal static TraversalEdge GapLeg(TraversalEdge from, TraversalEdge to, int id) => GapLeg(from, to, id, null);

        /// <summary>
        /// RC211: a gap leg along <paramref name="lane"/> (from one leg's exit, through the points the player stood on, to the
        /// next leg's entry; WalkLane's entry - points - exit). Two points or none: the straight line (no lane).
        /// </summary>
        internal static TraversalEdge GapLeg(TraversalEdge from, TraversalEdge to, int id, List<V3> lane)
        {
            V3 d = to.Entry - from.Exit;
            float planar = WalkLane.HasShape(lane) ? WalkLane.PlanarLength(lane) : d.PlanarLength;
            int proofs = Math.Min(PublishPolicy.Proofs(from), PublishPolicy.Proofs(to));
            return new TraversalEdge
            {
                Id = id,
                Key = GapKeyPrefix + (from.Key ?? ("#" + from.Id)) + ">" + (to.Key ?? ("#" + to.Id)),
                Kind = EdgeKind.WalkThrough,
                Class = EdgeClass.Walk,
                Entry = from.Exit,
                Exit = to.Entry,
                Axis = d.PlanarLength >= 0.5f ? d.PlanarUnit : to.Axis,
                LearnedDuration = Math.Max(0.5f, planar / GapWalkSpeed),
                NativeSuccesses = Math.Max(0, proofs),
                PlayerValidated = true,
                FromCandidate = from.FromCandidate || to.FromCandidate,
                RawEndpoints = true,
                Validated = true,
                Lane = WalkLane.HasShape(lane) ? new List<V3>(lane) : null,   // RC211
                Reason = "gapLeg"
            };
        }

        internal static List<TraversalEdge> Build(List<TraversalEdge> edges, Func<TraversalEdge, bool> entryOnNavMesh, Func<TraversalEdge, bool> exitOnNavMesh,
                                                  Func<V3, V3, bool> gapWalkable, out Dictionary<string, int> refused)
        {
            Func<TraversalEdge, TraversalEdge, List<V3>> lanes = null;   // RC211: a straight gap only
            if (gapWalkable != null) lanes = (f, t) => gapWalkable(f.Exit, t.Entry) ? new List<V3> { f.Exit, t.Entry } : null;
            return BuildLanes(edges, entryOnNavMesh, exitOnNavMesh, lanes, out refused);
        }

        /// <summary>
        /// RC211 (raid 20261201-113546; RC210, F12 test bots): the gap test is the host's <paramref name="gapLane"/>, which
        /// returns the lane a body walks from one leg's exit to the next leg's entry (null: no way). A chain whose first leg
        /// ends on the NavMesh and is a link of its own (an island start, validated publishable) starts at that leg's exit with
        /// the gap leg (<see cref="TailOnly"/>): the island's own link brings a bot up, the chain takes it on, and a bot that
        /// already stands on the top has a way on too.
        /// </summary>
        internal static List<TraversalEdge> BuildLanes(List<TraversalEdge> edges, Func<TraversalEdge, bool> entryOnNavMesh, Func<TraversalEdge, bool> exitOnNavMesh,
                                                       Func<TraversalEdge, TraversalEdge, List<V3>> gapLane, out Dictionary<string, int> refused)
        {
            refused = new Dictionary<string, int>(StringComparer.Ordinal);
            var chains = new List<TraversalEdge>();
            LastBacktracks = LastRoundTrips = LastBacktrackedChains = 0;   // RC256
            if (edges == null) return chains;
            var entryOn = new Dictionary<TraversalEdge, bool>();
            var exitOn = new Dictionary<TraversalEdge, bool>();
            bool EntryOn(TraversalEdge e) { if (!entryOn.TryGetValue(e, out bool v)) entryOn[e] = v = entryOnNavMesh == null || entryOnNavMesh(e); return v; }
            bool ExitOn(TraversalEdge e) { if (!exitOn.TryGetValue(e, out bool v)) exitOn[e] = v = exitOnNavMesh == null || exitOnNavMesh(e); return v; }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var lanes = new Dictionary<KeyValuePair<TraversalEdge, TraversalEdge>, List<V3>>();   // RC256: one host gap test per pair
            int gapIds = 0;
            foreach (TraversalEdge first in edges)
            {
                if (!Usable(first)) continue;
                bool island = false;
                if (!StartLeg(first, EntryOn(first), ExitOn(first)))
                {
                    // RC210: a first leg ending on the NavMesh starts a chain only with the gap test (IslandStart)
                    if (gapLane == null || !IslandStart(first, EntryOn(first), ExitOn(first))) continue;
                    island = true;
                }
                string why = LegGate(first);
                if (why != null)
                {
                    if (island) continue;   // RC210: a link of its own or not, never a chain refusal
                    why = LegRefusedPrefix + why; refused.TryGetValue(why, out int r0); refused[why] = r0 + 1; continue;
                }
                // RC256: a search over the next legs (LegOrder: an exit on the NavMesh first, then the most proofs), backing
                // up from a branch that ends nowhere; a chain that comes back to where it began is no chain (RoundTrip)
                var legs = new List<TraversalEdge> { first };
                var search = new LegSearch { Edges = edges, EntryOn = EntryOn, ExitOn = ExitOn, GapLane = gapLane, First = first, Lanes = lanes };
                if (Extend(search, legs, ref gapIds)) why = null;
                else why = search.FirstFailure ?? "noNextLeg";
                if (search.Backtracks > 0) LastBacktracks += search.Backtracks;
                if (search.RoundTrips > 0) LastRoundTrips += search.RoundTrips;
                if (why == null && search.Backtracks > 0) LastBacktrackedChains++;
                if (why != null && island && search.Explored == 0) why = IslandNoNext;   // RC210: no leg on from the island
                if (why == IslandNoNext) continue;   // RC210: the island leg is a link of its own; nothing to report
                if (why != null) { refused.TryGetValue(why, out int r); refused[why] = r + 1; continue; }
                if (island && legs.Count >= 3 && IsGapLeg(legs[1]) && TailOnly(first)) legs.RemoveAt(0);   // RC211
                TraversalEdge chain = Compose(legs, IdBase + chains.Count + 1);
                if (!seen.Add(chain.Key)) continue;
                chains.Add(chain);
            }
            return chains;
        }

        // ---------------- RC256 the search over the next legs ----------------

        /// <summary>
        /// RC256 (raid 20261210-160536, a large map): a chain took the next leg with the most proofs and never looked back.
        /// From a walk down's exit on a lip (171 proofs, its exit off the NavMesh) two records start: a short walk along the
        /// lip (25 proofs, its exit off the NavMesh again) and the drop to the ground (15 proofs, its exit on the NavMesh).
        /// The walk was taken, the leg after it was refused, and the chain was given up as "noNextLeg" - though the drop
        /// completed it in two legs; the followers ran a 60 m way round instead of the 21 m down. Another chain of four walks
        /// down went down a ledge and back up onto the very place it began (its exit 0 m from its entry) and was refused only
        /// at the validator.
        ///
        /// The next leg is now chosen in <see cref="LegOrder"/> (a leg whose exit is on the NavMesh, which completes the chain,
        /// before one that does not; then the most proofs), and a branch that ends nowhere is backed out of and the next
        /// candidate tried (at most <see cref="MaxLegs"/> legs, at most <see cref="MaxSearchSteps"/> legs tried per first
        /// leg; each gap's lane is asked of the host once per build). A chain whose last exit stands within <see cref="RoundTripPlanar"/> / <see cref="RoundTripVertical"/> of its
        /// first leg's entry is no chain (<see cref="RoundTripReason"/>). A gap leg is tried only after every direct one,
        /// as before.
        /// </summary>
        internal const string RoundTripReason = "roundTrip";
        internal const float RoundTripPlanar = 0.5f, RoundTripVertical = 0.5f;   // the same spot: a chain up and over a box ends 1 - 2 m from its start
        internal const int MaxSearchSteps = 200;

        /// <summary>RC256: of the last BuildLanes call - legs backed out of, chains refused as round trips, chains found after a back-up.</summary>
        internal static int LastBacktracks, LastRoundTrips, LastBacktrackedChains;

        /// <summary>RC256: a chain that ends where it began.</summary>
        internal static bool RoundTrip(V3 firstEntry, V3 lastExit)
        {
            V3 d = lastExit - firstEntry;
            float planar = d.PlanarLength;
            return !float.IsNaN(planar) && planar <= RoundTripPlanar && Math.Abs(d.Y) <= RoundTripVertical;
        }

        /// <summary>RC256: the order next legs are tried in (negative: <paramref name="a"/> first) - an exit on the NavMesh, then proofs, then list order.</summary>
        internal static int LegOrder(bool aExitOn, int aProofs, int aIndex, bool bExitOn, int bProofs, int bIndex)
        {
            if (aExitOn != bExitOn) return aExitOn ? -1 : 1;
            if (aProofs != bProofs) return aProofs > bProofs ? -1 : 1;
            return aIndex.CompareTo(bIndex);
        }

        private sealed class LegSearch
        {
            internal List<TraversalEdge> Edges;
            internal Func<TraversalEdge, bool> EntryOn, ExitOn;
            internal Func<TraversalEdge, TraversalEdge, List<V3>> GapLane;
            internal TraversalEdge First;
            internal Dictionary<KeyValuePair<TraversalEdge, TraversalEdge>, List<V3>> Lanes;   // the host's gap answers of this build (null: no way)
            internal string FirstFailure;   // the reason of the first branch that ended (a refused leg, no next leg, too many legs, a round trip)
            internal int Backtracks, RoundTrips, Explored, Steps;
        }

        private static void Fail(LegSearch s, string why) { if (s.FirstFailure == null) s.FirstFailure = why; }

        /// <summary>RC256: extends <paramref name="legs"/> to a complete chain (true) or leaves it as it was (false).</summary>
        private static bool Extend(LegSearch s, List<TraversalEdge> legs, ref int gapIds)
        {
            TraversalEdge cur = legs[legs.Count - 1];
            var direct = new List<KeyValuePair<int, TraversalEdge>>();
            TraversalEdge gated = null;
            string gatedWhy = null;
            for (int i = 0; i < s.Edges.Count; i++)
            {
                TraversalEdge n = s.Edges[i];
                if (!Usable(n) || legs.Contains(n)) continue;
                if (!Joins(cur.Exit, n.Entry)) continue;
                if (Joins(n.Exit, cur.Entry)) continue;   // the way back
                if (!NextLeg(n, s.EntryOn(n))) continue;
                string gate = LegGate(n);
                if (gate != null)
                {
                    if (gated == null || PublishPolicy.Proofs(n) > PublishPolicy.Proofs(gated)) { gated = n; gatedWhy = gate; }
                    continue;
                }
                direct.Add(new KeyValuePair<int, TraversalEdge>(i, n));
            }
            Sort(s, direct);
            foreach (var kv in direct)
                if (Try(s, legs, kv.Value, null, ref gapIds)) return true;
            if (s.GapLane != null && legs.Count + 1 < MaxLegs)
            {
                // RC210: a leg that starts a short walk away, a gap leg first
                var gaps = new List<KeyValuePair<int, TraversalEdge>>();
                for (int i = 0; i < s.Edges.Count; i++)
                {
                    TraversalEdge n = s.Edges[i];
                    if (!Usable(n) || legs.Contains(n)) continue;
                    if (!Bridges(cur.Exit, n.Entry)) continue;
                    if (Joins(n.Exit, cur.Entry) || Bridges(n.Exit, cur.Entry)) continue;   // the way back
                    if (!NextLeg(n, s.EntryOn(n)) || LegGate(n) != null) continue;
                    gaps.Add(new KeyValuePair<int, TraversalEdge>(i, n));
                }
                Sort(s, gaps);
                foreach (var kv in gaps)
                {
                    if (s.Steps >= MaxSearchSteps) break;
                    var pair = new KeyValuePair<TraversalEdge, TraversalEdge>(cur, kv.Value);
                    if (!s.Lanes.TryGetValue(pair, out List<V3> lane)) s.Lanes[pair] = lane = s.GapLane(cur, kv.Value);
                    if (lane == null) continue;
                    if (Try(s, legs, kv.Value, lane, ref gapIds)) return true;
                }
            }
            if (direct.Count == 0) Fail(s, gated != null ? LegRefusedPrefix + gatedWhy : "noNextLeg");
            return false;
        }

        private static void Sort(LegSearch s, List<KeyValuePair<int, TraversalEdge>> list)
            => list.Sort((a, b) => LegOrder(s.ExitOn(a.Value), PublishPolicy.Proofs(a.Value), a.Key, s.ExitOn(b.Value), PublishPolicy.Proofs(b.Value), b.Key));

        private static bool Try(LegSearch s, List<TraversalEdge> legs, TraversalEdge next, List<V3> lane, ref int gapIds)
        {
            if (s.Steps >= MaxSearchSteps) return false;
            s.Steps++; s.Explored++;
            int count = legs.Count, ids = gapIds;
            if (lane != null) legs.Add(GapLeg(legs[count - 1], next, GapIdBase + (++gapIds), lane));
            legs.Add(next);
            if (s.ExitOn(next))
            {
                if (!RoundTrip(s.First.Entry, next.Exit)) return true;
                s.RoundTrips++;
                Fail(s, RoundTripReason);
            }
            else if (legs.Count >= MaxLegs) Fail(s, "tooManyLegs");
            else if (Extend(s, legs, ref gapIds)) return true;
            legs.RemoveRange(count, legs.Count - count);
            gapIds = ids;
            s.Backtracks++;
            return false;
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
