#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Crowd
{
    internal enum PortalZone { None, Entry, Crossing, Exit }

    internal enum AdmissionResult { Granted, WaitForEntryZone, WaitForExitClear, WaitBodyBlocked }

    /// <summary>
    /// RC169 pure admission rule of one link (architecture 6.1, interfaces doc 6). Admission is decided by where the
    /// bodies are, never by a timer:
    ///  - entry: the first bot in line may enter the entry zone (staging run-up); the others queue behind it;
    ///  - crossing: a bot may start Execute only when no other bot is crossing and every bot that crossed is
    ///    <see cref="ExitClearanceMetres"/> past the settle point (the RC163 rule, same value); a Walk corridor lets
    ///    the next one follow at <see cref="CorridorFollowSpacing"/> behind the previous one;
    ///  - a bot body within <see cref="BlockedMetres"/> in front of the first in line extends the wait (RC163:
    ///    blocked is not a failure).
    /// </summary>
    internal static class PortalAdmissionPolicy
    {
        internal const float ExitClearanceMetres = 1.0f;     // RC163 verified value
        internal const float CorridorFollowSpacing = 1.5f;
        internal const float BlockedMetres = 1.2f;

        internal struct Occupant
        {
            public string BotId;
            public PortalZone Zone;
            public float PastSettleMetres;      // along the axis beyond the settle point (Exit)
            public float AlongCorridor;         // along the axis from the staging point (Crossing)
            public int Order;                   // arrival order in the line (lower = earlier)
            public bool Pending;                // RC172c6: granted, still walking to the staging point (Execute not begun)
            public bool ByYield;                // RC172c6: granted because another gave its grant up (never asked to yield again)
            public float DistanceToStaging;     // RC172b3: planar metres to the staging point (NaN: unknown, order only)
            public string TurnFrom;             // RC173q: the bot that gave this one its turn (QueueTurnPolicy rule 1)
        }

        internal struct Input
        {
            public EdgeClass Class;
            public bool AllowsFollowSpacing;    // a Walk corridor (WalkThrough / PhysicalCorridor)
            public List<Occupant> Occupants;    // every bot holding this link, the requester included
            public string RequesterId;
            public bool RequestCrossing;
            public float BlockingBodyMetres;    // nearest other body ahead of the requester on the axis (inf: none)
            public float FollowAlongMetres;     // RC172c3: a Vault: the next may go once the one crossing is this far along (0: never)
            public int GrantTransfers;          // RC173z rule 2: grant hand-overs in this line since a crossing last began
        }

        // RC172c3 (raid 20261118-100447, the fence Vault 1000040 - 42): the second follower waited 2.0 - 3.5 s each time for
        // the first one's whole crossing (1.6 s of EFT's vault, the landing and the settle). A Vault lands on the far side
        // and walks on; the next may start once the one crossing is over the obstacle. A Climb lands on top (the box, the
        // car roof), where the next would land too: unchanged.
        internal const float VaultFollowAlongMetres = 1.5f;

        /// <summary>
        /// RC173i: why a chain step may not go straight on (null: it may) - the line has someone ahead ("entry") or the link
        /// is still crossed / its staging point taken ("crossing"). Raid 20261119-200217: 21 chain steps went in without
        /// asking; two collided (Vault #126 at 358.1 s, DropDown #72 at 336.4 s).
        /// </summary>
        internal static string ChainDenied(bool entryGranted, bool crossingGranted)
            => !entryGranted ? "entry" : !crossingGranted ? "crossing" : null;

        /// <summary>RC172c3: how far along the one crossing must be before the next may cross (0: not before it cleared).</summary>
        internal static float FollowAlong(EdgeClass c, bool climb) => c == EdgeClass.VaultClimb && !climb ? VaultFollowAlongMetres : 0f;

        // RC172c5: links at the same place share one line
        internal const float ShareStagingMetres = 1.2f;
        internal const float ShareSettleMetres = 1.5f;
        internal const float ShareVerticalMetres = 0.5f;

        /// <summary>
        /// RC172c5 (raid 20261118-115843, van roof): Jump #20 and Climb #3 start 0.16 m apart (staging 0.88 m, settle 0.49 m
        /// apart) - one passage published twice. Each had its own line, so a bot on each was admitted at once, both run-ins
        /// stalled against each other and one bot was teleported. Two links whose staging points and settle points are both
        /// this close (planar, and level within ShareVerticalMetres) share one admission line.
        /// </summary>
        internal static bool SharesLine(V3 stagingA, V3 settleA, V3 stagingB, V3 settleB)
            => Close(stagingA, stagingB, ShareStagingMetres) && (Close(settleA, settleB, ShareSettleMetres) || SameWay(stagingA, settleA, stagingB, settleB));   // RC173s: or the same way

        // RC173s (raid 20261120-211118, bigmap): Jump #89 and Vault #126 start at one staging point (0.02 m apart) and land on one
        // roof (same height) 3.66 m apart along the same way - one passage published twice, each with its own line: Knight ran up
        // the jump while Chris vaulted at the same wall, Ghost's vault entry was blocked by Knight's body (vaultEntryNotAcquired),
        // and the bots waiting for the vault were held 12.7 s / 23.3 s by the jump's line. Links from one staging point to one
        // level along one way (settle points within 5 m, directions within 14 degrees) share one line too.
        internal const float ShareWaySettleMetres = 5f, ShareWayDot = 0.97f, ShareWayMinLength = 0.5f;

        /// <summary>RC173s: the settle points are on one level within 5 m and lie the same way from the staging points (dot 0.97).</summary>
        internal static bool SameWay(V3 stagingA, V3 settleA, V3 stagingB, V3 settleB)
        {
            if (!Close(settleA, settleB, ShareWaySettleMetres)) return false;
            float ax = settleA.X - stagingA.X, az = settleA.Z - stagingA.Z, bx = settleB.X - stagingB.X, bz = settleB.Z - stagingB.Z;
            float la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz);
            if (!(la >= ShareWayMinLength) || !(lb >= ShareWayMinLength)) return false;
            return (ax * bx + az * bz) / (la * lb) >= ShareWayDot;
        }

        private static bool Close(V3 a, V3 b, float planarMetres)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return dx * dx + dz * dz <= planarMetres * planarMetres && Math.Abs(a.Y - b.Y) <= ShareVerticalMetres;
        }

        internal const float YieldCloserMetres = 0.5f;   // RC172c6

        /// <summary>
        /// RC172c6 (raid 20261118-174819, van roof #3, 424.7 s): Ghost was granted the crossing 2.46 m from the staging point;
        /// Chris joined 0.1 s later 0.92 m from it and waited in place - in Ghost's way. Ghost's approach timed out against
        /// Chris's body and the arbiter teleported it (10 s lost). The bot closer to the entrance goes first: a holder granted
        /// but still walking to the staging point (Pending: Execute not begun) gives its grant to a waiting bot closer to the
        /// staging point by YieldCloserMetres, and waits. A grant got this way is never taken back (no ping-pong).
        /// </summary>
        internal static bool YieldsGrant(bool pending, bool byYield, float holderDistance, float requesterDistance)
            => pending && !byYield && !float.IsNaN(holderDistance) && !float.IsNaN(requesterDistance) &&
               requesterDistance + YieldCloserMetres < holderDistance;

        internal const int MaxGrantTransfers = 4;   // RC173z rule 2

        /// <summary>
        /// RC209 (raid 20261129-214646, Interchange, 760 - 775 s): a leg chain hands on to its next leg where the last one
        /// ended (AgentTrail.ContinueLeg) and the bot leaves the first leg's line there. Chain #700007's first leg (DropDown
        /// #46) ended on a narrow trailer bed off the NavMesh; Ghost, Leon and Chris dropped onto it one after another while
        /// the first was still on it (the line was free), Ghost slid off into the pocket below and Leon queued for leg 2 on the
        /// bed. A leg that ends off the plain NavMesh with more legs to come keeps its line held for the bot standing there
        /// (a middle hold) until its chain ends, it leaves every line, or <see cref="MiddleHoldSeconds"/> pass: no other bot
        /// begins that leg meanwhile.
        /// </summary>
        internal const float MiddleHoldSeconds = 8f;

        internal static bool HoldsMiddle(bool nextLegFollows, bool bodyOnPlainNavMesh) => nextLegFollows && !bodyOnPlainNavMesh;

        internal static bool MiddleBlocks(bool heldByOther, float now, float until) => heldByOther && now < until;

        /// <summary>
        /// RC173z rule 2 (raid 20261121-163411, Climb #1000009, 254 - 283 s): the grant went between Ghost and Knight 35 times
        /// in 30 s (18 yields, 17 given back) and neither climbed (the player teleported them with PIT F4). A line whose grant changed hands
        /// MaxGrantTransfers times (a yield or a grant given back) without a crossing beginning gives no more grants up to a
        /// closer bot until one begins: whatever two rules disagree next, the line still moves.
        /// </summary>
        internal static bool YieldsGrant(bool pending, bool byYield, float holderDistance, float requesterDistance, int transfersWithoutCrossing)
            => transfersWithoutCrossing < MaxGrantTransfers && YieldsGrant(pending, byYield, holderDistance, requesterDistance);

        /// <summary>
        /// RC173z rule 1 (the same raid): the grant given up to a closer bot (RC172c6, closer by 0.5 m) did not carry the turn;
        /// the line order (RC172b3, closer by 1.0 m, else arrival) still put the giver first. Ghost 0.6 m from the staging
        /// point was granted, refused the crossing as second in line, gave the grant back (RC173o), Knight 1.1 m away was
        /// granted and gave it to Ghost again. The grant given up carries the turn: the taker holds the giver's turn
        /// (RC173q TurnFrom; returns the taker's new TurnFrom). A turn the giver had from the taker goes back.
        /// </summary>
        internal static string TurnAfterYield(string giverId, string giverTurnFrom, string takerId, out string giverTurnFromAfter)
        {
            giverTurnFromAfter = giverTurnFrom != null && giverTurnFrom == takerId ? null : giverTurnFrom;
            return giverId;
        }

        internal static AdmissionResult Decide(in Input i, out int queueIndex)
        {
            queueIndex = QueueIndex(i.Occupants, i.RequesterId);
            if (queueIndex > 0) return AdmissionResult.WaitForEntryZone;
            if (!i.RequestCrossing) return AdmissionResult.Granted;
            float myDistance = float.NaN;   // RC172c6
            if (i.Occupants != null) foreach (Occupant o in i.Occupants) if (o.BotId == i.RequesterId) { myDistance = o.DistanceToStaging; break; }
            if (i.Occupants != null)
                foreach (Occupant o in i.Occupants)
                {
                    if (o.BotId == i.RequesterId) continue;
                    if (o.Zone == PortalZone.Crossing && YieldsGrant(o.Pending, o.ByYield, o.DistanceToStaging, myDistance, i.GrantTransfers)) continue;   // RC172c6, RC173z rule 2
                    bool vaultFollow = i.FollowAlongMetres > 0f;   // RC172c3
                    if (o.Zone == PortalZone.Crossing && !(i.AllowsFollowSpacing && o.AlongCorridor >= CorridorFollowSpacing) &&
                        !(vaultFollow && o.AlongCorridor >= i.FollowAlongMetres))
                        return AdmissionResult.WaitForExitClear;
                    if (o.Zone == PortalZone.Exit && o.PastSettleMetres < ExitClearanceMetres && !i.AllowsFollowSpacing && !vaultFollow)
                        return AdmissionResult.WaitForExitClear;
                }
            if (i.BlockingBodyMetres <= BlockedMetres) return AdmissionResult.WaitBodyBlocked;
            return AdmissionResult.Granted;
        }

        internal const float CloserFirstMetres = 1.0f;   // RC172b3

        /// <summary>
        /// Place in line among the bots still waiting to cross (Entry / None), by arrival order. RC172b3: a bot clearly closer
        /// to the staging point (CloserFirstMetres) goes first. Raid 20261117-202849 (van, 237.5 s): Chris stood 0.12 m from the
        /// staging point but joined 0.3 s after Ghost (1.16 m away); Ghost was blocked by Chris's body, Chris was sent 3.4 m back
        /// to a wait spot, then both walked in again - the "few steps in, back to the entrance" the user saw.
        /// </summary>
        internal static int QueueIndex(List<Occupant> occupants, string requesterId)
        {
            if (occupants == null) return 0;
            int mine = int.MaxValue;
            float myDistance = float.NaN;
            string myTurnFrom = null;   // RC173q
            foreach (Occupant o in occupants) if (o.BotId == requesterId) { mine = o.Order; myDistance = o.DistanceToStaging; myTurnFrom = o.TurnFrom; break; }
            if (mine == int.MaxValue) return 0;
            int ahead = 0;
            foreach (Occupant o in occupants)
            {
                if (o.BotId == requesterId || !(o.Zone == PortalZone.Entry || o.Zone == PortalZone.None)) continue;
                // RC173q rule 1: a turn given goes over the closer-first and arrival rules between the two bots
                if (o.TurnFrom == requesterId) { ahead++; continue; }
                if (myTurnFrom != null && myTurnFrom == o.BotId) continue;
                if (Ahead(o.Order, o.DistanceToStaging, mine, myDistance)) ahead++;
            }
            return ahead;
        }

        /// <summary>RC172b3: is the other waiting bot ahead of me? Closer by CloserFirstMetres wins; otherwise arrival order.</summary>
        internal static bool Ahead(int otherOrder, float otherDistance, int myOrder, float myDistance)
        {
            if (!float.IsNaN(otherDistance) && !float.IsNaN(myDistance))
            {
                if (otherDistance + CloserFirstMetres < myDistance) return true;
                if (myDistance + CloserFirstMetres < otherDistance) return false;
            }
            return otherOrder < myOrder;
        }

        /// <summary>The body is clear of the link: this far past the settle point (then the holder leaves).</summary>
        internal static bool Cleared(PortalZone zone, float pastSettleMetres) => zone == PortalZone.Exit && pastSettleMetres >= ExitClearanceMetres;

        /// <summary>
        /// RC169b: the zone of a body that no longer runs the executor. Still between the ends (inside the lane, before
        /// the settle point) it is crossing, so a Walk follower may not walk into it; otherwise it is on the exit side.
        /// </summary>
        internal static PortalZone BodyZone(bool insideLane, float pastSettleMetres)
            => insideLane && pastSettleMetres < 0f ? PortalZone.Crossing : PortalZone.Exit;

        /// <summary>
        /// RC169b: how far past the settle point the body counts. A body that left the lane sideways or backwards
        /// (rejoined its route, turned away) is clear at once. Raid 20261113-095714: holders that walked off to the
        /// side kept the link until the 6 s hold limit.
        /// </summary>
        internal static float ClearancePast(bool insideLane, float pastSettleMetres)
            => insideLane || float.IsNaN(pastSettleMetres) ? pastSettleMetres : Math.Max(pastSettleMetres, ExitClearanceMetres);
    }

    /// <summary>
    /// RC169 per-link admission (interfaces doc 6, IPortalAdmission). Holds who is in line for each link and where
    /// their bodies are; decisions are <see cref="PortalAdmissionPolicy"/>'s. Holders that stop reporting (bot gone,
    /// agent reset) are dropped after <see cref="StaleSeconds"/>. Pure (string ids, no Unity), so the offline tests
    /// drive it with 2-6 simulated bots.
    /// </summary>
    internal static class PortalAdmission
    {
        internal const float StaleSeconds = 2f;

        private sealed class Holder
        {
            internal string BotId;
            internal PortalZone Zone;
            internal float Past, Along, LastReportAt, EnteredAt;
            internal int Order;
            internal float Distance = float.NaN;   // RC172b3: planar metres to the staging point at the last request
            internal bool Pending, ByYield, Yielded;   // RC172c6: granted not begun / granted by a yield / gave its grant up
            internal string TurnFrom;                  // RC173q: the bot that gave this one its turn
            internal float FreedBeforeGrant = float.NaN;   // RC197: when the link it was waiting for became free (the handoff to the start)
        }

        private static readonly Dictionary<int, List<Holder>> Lines = new Dictionary<int, List<Holder>>();
        private static readonly List<PortalAdmissionPolicy.Occupant> Scratch = new List<PortalAdmissionPolicy.Occupant>(8);
        private static readonly List<int> Empty = new List<int>();
        private static int order;
        internal static int Granted, Waits, Dropped;
        internal static int VaultFollowGrants;   // RC172c3
        internal static int GrantsYielded;   // RC172c6: grants given up to a bot closer to the staging point
        internal static readonly List<float> WaitSeconds = new List<float>();
        /// <summary>RC169b: seconds from the link becoming free to the grant of a bot that was already waiting (handoff gap).</summary>
        internal static readonly List<float> GapSeconds = new List<float>();
        /// <summary>RC197: seconds from the link becoming free to the start of the crossing of the bot that was waiting (the gap plus its walk in).</summary>
        internal static readonly List<float> StartGapSeconds = new List<float>();
        private static readonly Dictionary<int, float> FreedAt = new Dictionary<int, float>();
        private static float clock;
        private static readonly Dictionary<int, int> Transfers = new Dictionary<int, int>();   // RC173z rule 2: line -> hand-overs since a crossing began
        internal static int TurnsCarried, FlipHolds, MaxTransfers;   // RC173z rules 1 / 2
        private sealed class MiddleHold { internal string BotId; internal float Until; }
        private static readonly Dictionary<int, MiddleHold> Middles = new Dictionary<int, MiddleHold>();   // RC209: line -> the bot on its off-NavMesh end
        private static readonly List<int> MiddleScratch = new List<int>(4);
        internal static int MiddleHolds, MiddleWaits;   // RC209

        /// <summary>RC209: the line of a leg that ended off the plain NavMesh stays held for this bot (PortalAdmissionPolicy.HoldsMiddle).</summary>
        internal static void HoldMiddle(int edgeId, string botId, float now)
        {
            Middles[edgeId] = new MiddleHold { BotId = botId, Until = now + PortalAdmissionPolicy.MiddleHoldSeconds };
            MiddleHolds++;
        }

        /// <summary>RC209: every middle hold of this bot ends (its chain ended, it left every line).</summary>
        internal static void ReleaseMiddle(string botId)
        {
            if (Middles.Count == 0) return;
            MiddleScratch.Clear();
            foreach (var kv in Middles) if (kv.Value.BotId == botId) MiddleScratch.Add(kv.Key);
            foreach (int id in MiddleScratch) Middles.Remove(id);
        }

        /// <summary>RC209: another bot stands on this line's off-NavMesh end and still holds it.</summary>
        internal static bool MiddleHeldByOther(int edgeId, string botId, float now)
            => Middles.TryGetValue(edgeId, out MiddleHold m) && PortalAdmissionPolicy.MiddleBlocks(m.BotId != botId, now, m.Until);

        private static int TransfersOf(int edgeId) => Transfers.TryGetValue(edgeId, out int n) ? n : 0;

        private static void NoteTransfer(int edgeId)
        {
            int n = TransfersOf(edgeId) + 1;
            Transfers[edgeId] = n;
            if (n > MaxTransfers) MaxTransfers = n;
        }

        internal static void Reset()
        {
            Lines.Clear();
            Transfers.Clear(); TurnsCarried = FlipHolds = MaxTransfers = 0;   // RC173z
            Middles.Clear(); MiddleHolds = MiddleWaits = 0;   // RC209
            order = 0;
            Granted = Waits = Dropped = 0;
            VaultFollowGrants = 0;   // RC172c3
            GrantsYielded = 0;   // RC172c6
            GrantsReturned = 0; HeldAt.Clear();   // RC173o
            TurnsGiven = 0;   // RC173q
            WaitSeconds.Clear();
            GapSeconds.Clear();
            StartGapSeconds.Clear();   // RC197
            FreedAt.Clear();
            clock = 0f;
        }

        internal static int HolderCount(int edgeId) => Lines.TryGetValue(edgeId, out var l) ? l.Count : 0;

        /// <summary>Join (or stay in) the line of a link and ask to enter its entry zone.</summary>
        internal static AdmissionResult RequestEntry(int edgeId, string botId, float now, out int queueIndex)
            => RequestEntry(edgeId, botId, now, float.NaN, out queueIndex);

        /// <summary>RC172b3: with the body's planar distance to the staging point (the closer bot goes first).</summary>
        internal static AdmissionResult RequestEntry(int edgeId, string botId, float now, float distanceToStaging, out int queueIndex)
        {
            clock = now;
            Holder h = Join(edgeId, botId, now);
            h.Distance = distanceToStaging;
            var r = Decide(edgeId, botId, false, float.PositiveInfinity, EdgeClass.Walk, false, out queueIndex);
            if (r != AdmissionResult.Granted) Waits++;
            return r;
        }

        /// <summary>Ask to start Execute. Granted marks the holder as crossing at once (the next one waits).</summary>
        internal static AdmissionResult RequestCrossing(int edgeId, string botId, EdgeClass edgeClass, bool followSpacing, float blockingBodyMetres, float now, out int queueIndex)
            => RequestCrossing(edgeId, botId, edgeClass, followSpacing, blockingBodyMetres, now, float.NaN, out queueIndex);

        internal static AdmissionResult RequestCrossing(int edgeId, string botId, EdgeClass edgeClass, bool followSpacing, float blockingBodyMetres, float now, float distanceToStaging, out int queueIndex)
            => RequestCrossing(edgeId, botId, edgeClass, followSpacing, 0f, blockingBodyMetres, now, distanceToStaging, out queueIndex);

        /// <summary>RC172c3: <paramref name="followAlongMetres"/> from PortalAdmissionPolicy.FollowAlong (a Vault's next goes early).</summary>
        internal static AdmissionResult RequestCrossing(int edgeId, string botId, EdgeClass edgeClass, bool followSpacing, float followAlongMetres, float blockingBodyMetres, float now, float distanceToStaging, out int queueIndex)
        {
            clock = now;
            Holder h = Join(edgeId, botId, now);
            if (!float.IsNaN(distanceToStaging)) h.Distance = distanceToStaging;
            var r = Decide(edgeId, botId, true, blockingBodyMetres, edgeClass, followSpacing, followAlongMetres, out queueIndex);
            if (r == AdmissionResult.Granted && MiddleHeldByOther(edgeId, botId, now)) { r = AdmissionResult.WaitForExitClear; MiddleWaits++; }   // RC209
            if (r != AdmissionResult.Granted && TransfersOf(edgeId) >= PortalAdmissionPolicy.MaxGrantTransfers && Lines.TryGetValue(edgeId, out var flipped))
                foreach (Holder o in flipped)   // RC173z rule 2: a yield the hand-over limit refused
                    if (o != h && o.Zone == PortalZone.Crossing && PortalAdmissionPolicy.YieldsGrant(o.Pending, o.ByYield, o.Distance, h.Distance)) { FlipHolds++; break; }
            if (r == AdmissionResult.Granted)
            {
                if (h.Zone != PortalZone.Crossing)
                {
                    Granted++;
                    WaitSeconds.Add(Math.Max(0f, now - h.EnteredAt));
                    // RC169b: a bot that was already in line when the link became free: the handoff gap
                    // (one gap per freeing: a Walk follower granted behind a crossing body measures none)
                    h.FreedBeforeGrant = float.NaN;   // RC197
                    if (FreedAt.TryGetValue(edgeId, out float freed) && freed >= h.EnteredAt) { GapSeconds.Add(Math.Max(0f, now - freed)); h.FreedBeforeGrant = freed; }
                    FreedAt.Remove(edgeId);
                }
                // RC172c3: granted while another body is still crossing (a Vault's early follower)
                if (h.Zone != PortalZone.Crossing && followAlongMetres > 0f && Lines.TryGetValue(edgeId, out var held))
                    foreach (Holder o in held) if (o != h && o.Zone == PortalZone.Crossing) { VaultFollowGrants++; break; }
                if (h.Zone != PortalZone.Crossing)
                {
                    // RC172c6: a granted holder still walking in, farther from the staging point, gives its grant up and waits
                    bool byYield = false;
                    int transfers = TransfersOf(edgeId);   // RC173z rule 2
                    if (Lines.TryGetValue(edgeId, out var all))
                        foreach (Holder o in all)
                            if (o != h && o.Zone == PortalZone.Crossing && PortalAdmissionPolicy.YieldsGrant(o.Pending, o.ByYield, o.Distance, h.Distance, transfers))
                            {
                                o.Zone = PortalZone.Entry; o.Pending = false; o.Yielded = true; GrantsYielded++; byYield = true;
                                h.TurnFrom = PortalAdmissionPolicy.TurnAfterYield(o.BotId, o.TurnFrom, h.BotId, out o.TurnFrom);   // RC173z rule 1: the turn goes with the grant
                                TurnsCarried++;
                                NoteTransfer(edgeId);
                            }
                    h.Pending = true; h.ByYield = byYield;
                }
                h.Zone = PortalZone.Crossing; h.Along = 0f; h.LastReportAt = now;
            }
            else Waits++;
            return r;
        }

        /// <summary>Where the holder's body is now. A body 1 m past the settle point leaves the line.</summary>
        internal static void ReportZone(int edgeId, string botId, PortalZone zone, float pastSettleMetres, float alongCorridor, float now)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return;
            clock = now;
            foreach (Holder h in line)
            {
                if (h.BotId != botId) continue;
                if (zone != PortalZone.None) h.Zone = zone;
                h.Pending = false;   // RC172c6: the body reports from the crossing: begun
                h.Past = pastSettleMetres; h.Along = alongCorridor; h.LastReportAt = now;
                if (PortalAdmissionPolicy.Cleared(h.Zone, pastSettleMetres)) Leave(edgeId, botId, "cleared");
                return;
            }
        }

        internal static void Leave(int edgeId, string botId, string reason)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return;
            foreach (Holder h in line)
                if (h.BotId == botId && (h.Zone == PortalZone.Crossing || h.Zone == PortalZone.Exit)) FreedAt[edgeId] = clock;
            line.RemoveAll(h => h.BotId == botId);
            if (line.Count == 0) { Lines.Remove(edgeId); Transfers.Remove(edgeId); }   // RC173z
        }

        /// <summary>Leave every line this bot is in (agent reset, bot gone).</summary>
        internal static void LeaveAll(string botId)
        {
            ReleaseMiddle(botId);   // RC209
            if (Lines.Count == 0) return;
            Empty.Clear();
            foreach (var kv in Lines) { kv.Value.RemoveAll(h => h.BotId == botId); if (kv.Value.Count == 0) Empty.Add(kv.Key); }
            foreach (int id in Empty) Lines.Remove(id);
        }

        /// <summary>RC172c6: Execute began: the grant is no longer given up to a closer bot.</summary>
        internal static void Start(int edgeId, string botId)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return;
            Transfers.Remove(edgeId);   // RC173z rule 2: a crossing began
            foreach (Holder h in line)
                if (h.BotId == botId)
                {
                    h.Pending = false; h.Yielded = false;
                    if (!float.IsNaN(h.FreedBeforeGrant)) { StartGapSeconds.Add(Math.Max(0f, clock - h.FreedBeforeGrant)); h.FreedBeforeGrant = float.NaN; }   // RC197
                    return;
                }
        }

        /// <summary>RC172c6: true once after this holder gave its grant up to a closer bot (its Approach then waits in line).</summary>
        internal static bool TakeYielded(int edgeId, string botId)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return false;
            foreach (Holder h in line) if (h.BotId == botId && h.Yielded) { h.Yielded = false; return true; }
            return false;
        }

        internal static bool Holds(int edgeId, string botId)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return false;
            foreach (Holder h in line) if (h.BotId == botId) return true;
            return false;
        }

        /// <summary>Drop holders that stopped reporting.</summary>
        internal static void Tick(float now)
        {
            clock = now;
            if (Lines.Count == 0) return;
            Empty.Clear();
            foreach (var kv in Lines)
            {
                foreach (Holder h in kv.Value)
                    if (now - h.LastReportAt > StaleSeconds && (h.Zone == PortalZone.Crossing || h.Zone == PortalZone.Exit)) FreedAt[kv.Key] = now;
                int before = kv.Value.Count;
                kv.Value.RemoveAll(h => now - h.LastReportAt > StaleSeconds);
                Dropped += before - kv.Value.Count;
                if (kv.Value.Count == 0) Empty.Add(kv.Key);
            }
            foreach (int id in Empty) Lines.Remove(id);
        }

        internal static float WaitP90() => P90(WaitSeconds);
        internal static float GapP90() => P90(GapSeconds);
        internal static float StartGapP90() => P90(StartGapSeconds);   // RC197

        private static float P90(List<float> values)
        {
            if (values.Count == 0) return -1f;
            var copy = new List<float>(values);
            copy.Sort();
            int i = (int)Math.Ceiling(0.9 * copy.Count) - 1;
            return copy[Math.Max(0, Math.Min(copy.Count - 1, i))];
        }

        internal static int GrantsReturned;   // RC173o
        private static readonly Dictionary<int, float> HeldAt = new Dictionary<int, float>();   // RC173o: line -> last head-of-line run-up hold

        /// <summary>RC173o rule 1: the bot waits in line - a crossing grant it still holds goes back (QueueGrantPolicy).</summary>
        internal static int TurnsGiven;   // RC173q

        /// <summary>RC173q: this bot waits in this line (not crossing, not on the exit side).</summary>
        internal static bool WaitsInLine(int edgeId, string botId)
        {
            if (botId == null || !Lines.TryGetValue(edgeId, out var line)) return false;
            foreach (Holder h in line) if (h.BotId == botId) return h.Zone == PortalZone.Entry || h.Zone == PortalZone.None;
            return false;
        }

        /// <summary>RC173q: <paramref name="takerId"/> holds a turn <paramref name="giverId"/> gave it in this line.</summary>
        internal static bool TurnGivenBy(int edgeId, string giverId, string takerId)
        {
            if (giverId == null || takerId == null || !Lines.TryGetValue(edgeId, out var line)) return false;
            foreach (Holder h in line) if (h.BotId == takerId) return h.TurnFrom == giverId;
            return false;
        }

        /// <summary>RC173q rule 1: the first in line gives its turn to the waiting body that blocks its staging point.</summary>
        internal static bool GiveTurn(int edgeId, string giverId, string takerId)
        {
            if (giverId == null || takerId == null || giverId == takerId || !Lines.TryGetValue(edgeId, out var line)) return false;
            Holder giver = null, taker = null;
            foreach (Holder h in line) { if (h.BotId == giverId) giver = h; else if (h.BotId == takerId) taker = h; }
            if (giver == null || taker == null || taker.TurnFrom == giverId || giver.TurnFrom == takerId) return false;
            taker.TurnFrom = giverId;
            TurnsGiven++;
            return true;
        }

        internal static bool ReturnGrant(int edgeId, string botId)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return false;
            foreach (Holder h in line)
            {
                if (h.BotId != botId) continue;
                if (!QueueGrantPolicy.ReturnsGrant(h.Zone)) return false;
                h.Zone = PortalZone.Entry; h.Pending = false; h.ByYield = false; h.Along = 0f;
                GrantsReturned++;
                NoteTransfer(edgeId);   // RC173z rule 2
                return true;
            }
            return false;
        }

        /// <summary>RC173o rule 2: the head of this line is held for a run-up ahead (RC173n rule 3) at <paramref name="now"/>.</summary>
        internal static void MarkHeld(int edgeId, float now) => HeldAt[edgeId] = now;

        /// <summary>RC173o rule 2: seconds since the head of this line was last held (NaN: never).</summary>
        internal static float SinceHeld(int edgeId, float now) => HeldAt.TryGetValue(edgeId, out float at) ? now - at : float.NaN;

        /// <summary>RC173: a bot of this line other than <paramref name="exceptBotId"/> that holds the crossing (null: none).</summary>
        /// <summary>RC198: every other holder of the crossing (Crossing or Exit zone) with whether it is past its settle point and granted not begun.</summary>
        internal static void OtherHolders(int edgeId, string exceptBotId, List<string> ids, List<bool> exit, List<bool> pending)
        {
            ids.Clear(); exit.Clear(); pending.Clear();
            if (!Lines.TryGetValue(edgeId, out var line)) return;
            foreach (Holder h in line)
            {
                if (h.BotId == exceptBotId || (h.Zone != PortalZone.Crossing && h.Zone != PortalZone.Exit)) continue;
                ids.Add(h.BotId); exit.Add(h.Zone == PortalZone.Exit); pending.Add(h.Pending);
            }
        }

        internal static string CrossingHolder(int edgeId, string exceptBotId)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) return null;
            foreach (Holder h in line) if (h.BotId != exceptBotId && h.Zone == PortalZone.Crossing) return h.BotId;
            return null;
        }

        private static Holder Join(int edgeId, string botId, float now)
        {
            if (!Lines.TryGetValue(edgeId, out var line)) { line = new List<Holder>(4); Lines[edgeId] = line; }
            foreach (Holder h in line) if (h.BotId == botId) { h.LastReportAt = now; return h; }
            var n = new Holder { BotId = botId, Zone = PortalZone.Entry, LastReportAt = now, EnteredAt = now, Order = ++order };
            line.Add(n);
            return n;
        }

        private static AdmissionResult Decide(int edgeId, string botId, bool crossing, float blocking, EdgeClass c, bool followSpacing, out int queueIndex)
            => Decide(edgeId, botId, crossing, blocking, c, followSpacing, 0f, out queueIndex);

        private static AdmissionResult Decide(int edgeId, string botId, bool crossing, float blocking, EdgeClass c, bool followSpacing, float followAlong, out int queueIndex)
        {
            Scratch.Clear();
            if (Lines.TryGetValue(edgeId, out var line))
                foreach (Holder h in line)
                    Scratch.Add(new PortalAdmissionPolicy.Occupant { BotId = h.BotId, Zone = h.Zone, PastSettleMetres = h.Past, AlongCorridor = h.Along, Order = h.Order, DistanceToStaging = h.Distance,
                                                                     Pending = h.Pending, ByYield = h.ByYield, TurnFrom = h.TurnFrom });   // RC172c6, RC173q
            var input = new PortalAdmissionPolicy.Input
            {
                Class = c, AllowsFollowSpacing = followSpacing, Occupants = Scratch, RequesterId = botId,
                RequestCrossing = crossing, BlockingBodyMetres = blocking, FollowAlongMetres = followAlong,   // RC172c3
                GrantTransfers = TransfersOf(edgeId)   // RC173z rule 2
            };
            return PortalAdmissionPolicy.Decide(input, out queueIndex);
        }
    }

    /// <summary>
    /// RC169 pure wait-spot geometry (architecture 6.2): the k-th spot is staging - axis x (1.2 + 1.0 k), staggered
    /// left and right by 0.45 m (0.9 m between neighbours). The host checks each candidate (NavMesh, not in a link
    /// lane, not near a drop) and tries a few more along the line before giving up.
    /// </summary>
    internal static class WaitSpotPolicy
    {
        internal const float FirstBackMetres = 1.2f;
        internal const float SpacingMetres = 1.0f;
        internal const float StaggerMetres = 0.45f;
        internal const float LaneHalfWidth = 0.8f;
        internal const float ArriveMetres = 0.5f;
        internal const float WaitInPlaceMetres = 2.5f;      // RC172b3 (was AgentCrowd's): the first in line waits where it stands

        internal const float RunInPastStagingMetres = 0.3f;   // RC172c5

        /// <summary>
        /// RC172c5 (raid 20261118-115843, van roof Climb #3): the first in line waited in place 1.31 m past the staging point,
        /// 0.04 m off the axis - where the crossing bot runs in. Its run-in stalled twice (blocked) and the waiting bot timed
        /// out (13 s lost). A body in its own link's corridor (past the staging point by RunInPastStagingMetres, before the
        /// settle point, within LaneHalfWidth of the axis) does not wait there: it walks to its wait spot.
        /// </summary>
        internal static bool InOwnRunIn(V3 p, V3 staging, V3 settle)
        {
            float dx = settle.X - staging.X, dz = settle.Z - staging.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(len >= 1e-3f)) return false;
            float ux = dx / len, uz = dz / len;
            float rx = p.X - staging.X, rz = p.Z - staging.Z;
            float along = rx * ux + rz * uz, lateral = Math.Abs(rx * -uz + rz * ux);
            if (Math.Abs(p.Y - staging.Y) > 2.5f && Math.Abs(p.Y - settle.Y) > 2.5f) return false;
            return along > RunInPastStagingMetres && along < len && lateral <= LaneHalfWidth;
        }

        internal const float LeadInBackMetres = 2.0f;   // RC173

        /// <summary>
        /// RC173 (raid 20261118-184301, van roof, 283 s): Ghost waited first in shared line 3 (Climb #3) while Chris took Jump #20
        /// of the same line at a sprint; Ghost, still sprinting, drifted onto #20's staging point - into Chris's run-up - and
        /// Chris's lead-in stalled until the arbiter teleported it. A waiting body stays out of the lead-in lane of a link of its
        /// line that another bot is crossing: from LeadInBackMetres before that link's staging point to its settle point, within
        /// LaneHalfWidth of the axis, on either end's level.
        /// </summary>
        internal static bool InLeadInLane(V3 p, V3 staging, V3 settle) => InLeadInLane(p, staging, settle, LeadInBackMetres);

        /// <summary>
        /// RC173i: the lead-in back length by the crossing's class - a Jump's run-up starts at the rolling hand-over point
        /// (RollingStartPolicy.HandoffJumpMetres before the staging point); every other class uses LeadInBackMetres.
        /// </summary>
        internal static float LeadInBackFor(EdgeClass cls)
            => cls == EdgeClass.Jump ? Agent.RollingStartPolicy.HandoffJumpMetres : LeadInBackMetres;

        /// <summary>
        /// RC173i (raid 20261119-200217, #1000042): the lead-in lane of the link a teammate is crossing matters also when it is
        /// this bot's own link - Ghost, first in line, waited in place 1.05 m before the staging point on the axis while Chris,
        /// holding the crossing, ran in from behind it; Chris's approach timed out and it took a 31 m detour. For the same link
        /// the lane stays closed only until the holder is past its staging point (then the next in line may stand behind it).
        /// </summary>
        internal static bool LeadInMatters(bool sameLink, float holderAlong)
            => !sameLink || float.IsNaN(holderAlong) || holderAlong <= RunInPastStagingMetres;

        /// <summary>
        /// RC173y rule 1 (raid 20261121-141132, ramp WalkThrough #1000025 -> DropDown #1000026, 514 - 519 s): every time the
        /// next teammate took the crossing, the ones behind it in line were sent out of its lead-in lane - Knight and Leon
        /// 0.2 m back, Ghost 0.9 m back (1.3 -> 2.4 m from the staging point) - and then walked in again: the step back before
        /// the ramp. Each of them stood behind the bot crossing (0.8 - 1.6 m further back on the axis), where a Walk or a Drop
        /// never goes: those crossings only move forward from the body (a Vault's lead-in and a Jump's run-up may walk back).
        /// A waiter more than <see cref="BehindHolderMetres"/> behind such a holder is not in its way and stays where it is.
        /// </summary>
        internal const float BehindHolderMetres = 0.6f;

        /// <summary>RC173y rule 1: the crossing of this class only moves forward from the holder's body (Walk, Drop).</summary>
        internal static bool HolderOnlyForward(EdgeClass cls) => cls == EdgeClass.Walk || cls == EdgeClass.Drop;

        /// <summary>RC173y rule 1: the waiter is more than BehindHolderMetres behind the holder along the link's axis.</summary>
        internal static bool BehindHolder(float waiterAlong, float holderAlong)
            => !float.IsNaN(waiterAlong) && !float.IsNaN(holderAlong) && !float.IsInfinity(waiterAlong) && !float.IsInfinity(holderAlong) &&
               waiterAlong < holderAlong - BehindHolderMetres;

        /// <summary>RC173y rule 1: <see cref="LeadInMatters(bool,float)"/>, never for a waiter behind a holder that only moves forward.</summary>
        internal static bool LeadInMatters(bool sameLink, float holderAlong, float waiterAlong, EdgeClass holderClass)
            => LeadInMatters(sameLink, holderAlong) && !(HolderOnlyForward(holderClass) && BehindHolder(waiterAlong, holderAlong));

        // RC197 (raid 20261125-220446, 134 grants): a bot granted the crossing from its wait spot still walked 1 - 2 m to the
        // staging point first - 0.5 s a handoff on the median (Walk 0.68 s, Drop 0.37 s, p90 0.85 / 0.94 s), 29 s in the raid.
        // A Walk or a Drop only moves forward from the holder's body, so once the holder is clear of the staging point (by the
        // admission's own body distance) the first in line may stand just before it: it walks up while the holder crosses
        // and starts as soon as the link is free. A Vault / Climb starts from its own lead-in and a Jump from its run-up
        // (those stay where they are).
        internal const float MoveUpBackMetres = 0.5f;                                      // the spot: on the axis, this far before the staging point
        internal const float MoveUpHolderAlongMetres = PortalAdmissionPolicy.BlockedMetres; // the holder this far past the staging point
        internal const float MoveUpGainMetres = 0.3f;                                      // worth walking: farther than the spot by this much

        /// <summary>
        /// RC197: the first in line walks up to the spot before the staging point (<see cref="MoveUpSpot"/>) while a teammate
        /// crosses the same link - a Walk or a Drop whose body is <see cref="MoveUpHolderAlongMetres"/> past the staging point -
        /// when the waiter stands farther from the staging point than the spot (by <see cref="MoveUpGainMetres"/>) and not in the
        /// link's own run-in.
        /// </summary>
        internal static bool MoveUp(int queueIndex, bool sameLink, EdgeClass holderClass, float holderAlong, float waiterAlong, float waiterDistance)
            => MoveUp(queueIndex, sameLink, holderClass, holderAlong, float.NaN, waiterAlong, waiterDistance);

        /// <summary>
        /// RC198 (raid 20261125-225250, crouched WalkThrough 1.42 m): on a link shorter than the blocked length the holder is
        /// past MoveUpHolderAlongMetres only for an instant before it reaches its exit, so the far end of the corridor is
        /// enough (<see cref="MoveUpHolderAlong"/>). <paramref name="holderAlong"/> is the least progress of every teammate
        /// holding the crossing (<see cref="AheadAlong"/>), not only the first one crossing.
        /// </summary>
        internal static bool MoveUp(int queueIndex, bool sameLink, EdgeClass holderClass, float holderAlong, float corridorMetres, float waiterAlong, float waiterDistance)
            => queueIndex == 0 && sameLink && HolderOnlyForward(holderClass) &&
               !float.IsNaN(holderAlong) && !float.IsInfinity(holderAlong) && holderAlong >= MoveUpHolderAlong(corridorMetres) &&
               !float.IsNaN(waiterDistance) && !float.IsInfinity(waiterDistance) && waiterDistance > MoveUpBackMetres + MoveUpGainMetres &&
               !float.IsNaN(waiterAlong) && waiterAlong <= RunInPastStagingMetres;

        /// <summary>RC198: the holder's progress for the move-up - the blocked length, or the corridor's end when it is shorter (never under the run-in allowance).</summary>
        internal static float MoveUpHolderAlong(float corridorMetres)
            => float.IsNaN(corridorMetres) || float.IsInfinity(corridorMetres) || corridorMetres <= 0f
                ? MoveUpHolderAlongMetres
                : Math.Max(RunInPastStagingMetres, Math.Min(MoveUpHolderAlongMetres, corridorMetres));

        /// <summary>
        /// RC198 (raid 20261125-225250, WalkThrough #1000001, 224 - 232 s): RC197 looked at the first teammate crossing only.
        /// Leon was granted 1.85 m before the staging point and still walked in while Knight, ahead, was 1.51 m along; Ghost
        /// moved up into Leon's lead-in, was sent back out of it, came to the grant farther than Chris and gave its turn up -
        /// four times in the raid. The least progress of every teammate holding the crossing: a holder past its settle point
        /// (exit) is at the corridor's end; one granted and not begun (pending) or with no known place on this link gives NaN
        /// (no move-up). NaN when nobody holds the crossing.
        /// </summary>
        internal static float AheadAlong(IList<bool> exit, IList<bool> pending, IList<float> along, float corridorMetres)
        {
            if (exit == null || pending == null || along == null || exit.Count == 0 || exit.Count != pending.Count || exit.Count != along.Count) return float.NaN;
            float least = float.PositiveInfinity;
            for (int i = 0; i < exit.Count; i++)
            {
                if (exit[i]) continue;
                if (pending[i] || float.IsNaN(along[i]) || float.IsInfinity(along[i])) return float.NaN;
                least = Math.Min(least, along[i]);
            }
            if (float.IsPositiveInfinity(least)) return float.IsNaN(corridorMetres) || float.IsInfinity(corridorMetres) ? MoveUpHolderAlongMetres : Math.Max(0f, corridorMetres);
            return least;
        }

        /// <summary>RC197: the move-up spot, <see cref="MoveUpBackMetres"/> before the staging point on the link's axis (the staging point for a degenerate link).</summary>
        internal static V3 MoveUpSpot(V3 staging, V3 settle)
        {
            float dx = settle.X - staging.X, dz = settle.Z - staging.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(len >= 1e-3f)) return staging;
            return new V3(staging.X - dx / len * MoveUpBackMetres, staging.Y, staging.Z - dz / len * MoveUpBackMetres);
        }

        /// <summary>RC173i: how far along the axis a point is from the staging point (NaN for a degenerate link).</summary>
        internal static float Along(V3 p, V3 staging, V3 settle)
        {
            float dx = settle.X - staging.X, dz = settle.Z - staging.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(len >= 1e-3f)) return float.NaN;
            return ((p.X - staging.X) * dx + (p.Z - staging.Z) * dz) / len;
        }

        /// <summary>RC173i: wait-spot candidates needed to reach past a lead-in of <paramref name="back"/> metres.</summary>
        internal static int CandidatesBeyond(float back)
            => back <= FirstBackMetres ? 1 : (int)Math.Ceiling((back - FirstBackMetres) / SpacingMetres) + 1;

        /// <summary>RC173i: <see cref="InLeadInLane(V3,V3,V3)"/> with the back length given (<see cref="LeadInBackFor"/>).</summary>
        internal static bool InLeadInLane(V3 p, V3 staging, V3 settle, float back)
        {
            float dx = settle.X - staging.X, dz = settle.Z - staging.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(len >= 1e-3f)) return false;
            float ux = dx / len, uz = dz / len;
            float rx = p.X - staging.X, rz = p.Z - staging.Z;
            float along = rx * ux + rz * uz, lateral = Math.Abs(rx * -uz + rz * ux);
            if (Math.Abs(p.Y - staging.Y) > 2.5f && Math.Abs(p.Y - settle.Y) > 2.5f) return false;
            return along > -back && along < len && lateral <= LaneHalfWidth;
        }

        /// <summary>RC172c5: WaitInPlace, never inside the bot's own link's run-in (<see cref="InOwnRunIn"/>).</summary>
        internal static bool WaitInPlace(int queueIndex, float distanceToStaging, bool insideLane, bool inOwnRunIn)
            => !inOwnRunIn && WaitInPlace(queueIndex, distanceToStaging, insideLane);

        /// <summary>
        /// RC172b3: wait where the body stands instead of walking to a wait spot. The first in line within WaitInPlaceMetres
        /// always does (also inside a lane: it is that link's own entry and it goes next - the wait spot behind every lane of
        /// the van's entry was 3.4-3.9 m back). A later one does when it is out of every lane, not on the staging point
        /// (PortalAdmissionPolicy.BlockedMetres) and no farther than its own spot would be.
        /// </summary>
        internal static bool WaitInPlace(int queueIndex, float distanceToStaging, bool insideLane)
        {
            if (float.IsNaN(distanceToStaging)) return false;
            if (queueIndex <= 0) return distanceToStaging <= WaitInPlaceMetres;
            return !insideLane && distanceToStaging >= PortalAdmissionPolicy.BlockedMetres &&
                   distanceToStaging <= WaitInPlaceMetres + SpacingMetres * queueIndex;
        }

        internal static V3 Spot(V3 staging, V3 axisUnit, int k)
        {
            if (k < 0) k = 0;
            V3 a = axisUnit.PlanarUnit;
            float back = FirstBackMetres + SpacingMetres * k;
            float side = (k % 2 == 0 ? 1f : -1f) * StaggerMetres;
            var left = new V3(-a.Z, 0f, a.X);
            return new V3(staging.X - a.X * back + left.X * side, staging.Y, staging.Z - a.Z * back + left.Z * side);
        }

        /// <summary>
        /// RC169g: the k-th spot on the bot's own arrival route (its NavMesh corners up to the staging point), walking
        /// back from the staging point 1.2 + 1.0 k metres. Single file, no stagger: the route may be a narrow gap.
        /// </summary>
        internal static bool ArrivalSpot(IList<V3> arrival, int k, out V3 spot)
            => Agent.NavRoute.PointBack(arrival, FirstBackMetres + SpacingMetres * (k < 0 ? 0 : k), out spot);

        /// <summary>Is a point inside a link's lane: staging to 1 m past settle, within LaneHalfWidth of the axis?</summary>
        internal static bool InsideLane(V3 p, V3 staging, V3 settle)
        {
            float dx = settle.X - staging.X, dz = settle.Z - staging.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-3f) return Math.Sqrt((p.X - staging.X) * (p.X - staging.X) + (p.Z - staging.Z) * (p.Z - staging.Z)) < LaneHalfWidth;
            float ux = dx / len, uz = dz / len;
            float rx = p.X - staging.X, rz = p.Z - staging.Z;
            float along = rx * ux + rz * uz, lateral = Math.Abs(rx * -uz + rz * ux);
            if (Math.Abs(p.Y - staging.Y) > 2.5f && Math.Abs(p.Y - settle.Y) > 2.5f) return false;
            return along >= -0.2f && along <= len + PortalAdmissionPolicy.ExitClearanceMetres && lateral <= LaneHalfWidth;
        }
    }
}
