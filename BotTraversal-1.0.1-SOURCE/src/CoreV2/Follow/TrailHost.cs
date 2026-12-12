#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Follow
{
    internal enum TrailOrderKind { None, Stop, Leader, Staging }

    /// <summary>What the follower's mover is sent to (RC172a).</summary>
    internal struct TrailOrder
    {
        public TrailOrderKind Kind;
        public Vector3 Target;
        public TraversalEdge Edge;      // Staging: the crossing the agent takes over at the staging point
        public string Reason;
    }

    /// <summary>
    /// RC172a trail-first following, the Unity side (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.1). The rules are
    /// TrailPolicy's; this keeps one cursor per follower, reads the leader's trail through the legacy read bridge, finds
    /// the edge of each owed demonstration (the published link of the same crossing, or a temporary edge built for this
    /// trail only, never published), and hands crossings to the follower's Core v2 agent. RC172a drives F12 test bots in the
    /// "FollowPlayer" target mode; RC172b also Core v2's PIT followers (PitTrailDriver).
    /// </summary>
    internal static class TrailHost
    {
        private sealed class Follower
        {
            internal string Id;
            internal int Cursor;
            internal readonly Dictionary<int, int> Failures = new Dictionary<int, int>();   // episode id -> failed / abandoned crossings
            internal readonly Dictionary<int, int> OwnAiSetAsides = new Dictionary<int, int>();   // RC254: episode id -> give-backs to the own logic set aside
            internal int ActiveEdgeId = -1, ActiveEpisode = -1, ActiveEndSeq;
            internal string ActiveSource;
            internal float ActiveSince, ActiveDemoAt;
            internal TrailAction LastAction = TrailAction.None;
            internal int LastEpisode = -1;
            internal int ChainSteps;
            internal int LastCrossedEpisode = -1;
            internal float LastCrossedAt = -100f;   // RC259: when the agent last finished a trail step (ExitClearPolicy.ClearsAfterStop)
            internal int ClearCountedAt = -1;      // RC259: the cursor of the crossing whose step clear was counted
            internal int WalkedTo = -1;   // RC196: the end of the step the body just crossed (NoteCrossed), for the lane back
            internal int LastFailedEpisode = -1;   // RC196: one failure counts once (TrailPolicy.RepeatOfFailure)
            internal float LastFailedAt = float.NegativeInfinity;
            internal bool LeaderOffMap;   // RC173l: logged once per stretch
            internal float NextOnMeshDetourAt;   // RC176a
            internal readonly HashSet<int> HeldCrossed = new HashSet<int>();   // RC173f: held episodes this follower crosses (logged once)
            internal readonly HashSet<int> CrossedEpisodes = new HashSet<int>();   // RC173h: demonstrations this follower crossed (teammate rule)
            internal readonly HashSet<int> ChasedEpisodes = new HashSet<int>();   // RC173y rule 2: owed demonstrations it chased over the links
            internal int ApproachEpisode;   // RC200: the step the active approach lane leads into (NextStep goes on to it)
            internal readonly HashSet<int> ApproachTried = new HashSet<int>();   // RC200: one approach lane per owed step
            internal readonly HashSet<int> StepBeforeTried = new HashSet<int>();   // RC204: one step-before per owed step
            internal int FightHeldEpisode = -1;   // RC241: the owed step held in this fight (logged once)
            internal float NextRecheckAt;   // RC256: the active step is measured again from here on (StepRecheckPolicy)
        }

        private static readonly Dictionary<string, Follower> Followers = new Dictionary<string, Follower>(StringComparer.Ordinal);
        private static readonly List<TrailPoint> Points = new List<TrailPoint>(256);
        private static readonly List<TrailEpisode> Episodes = new List<TrailEpisode>(64);
        private static readonly Dictionary<int, TraversalEdge> Temporary = new Dictionary<int, TraversalEdge>();
        private static readonly Dictionary<int, string> Refused = new Dictionary<int, string>();
        // RC172c: the nativeproven.json link of each temporary edge (CandidateBook.LinkOf), kept when Core v2 crosses it
        private static readonly Dictionary<int, Dictionary<string, object>> Sources = new Dictionary<int, Dictionary<string, object>>();
        private static readonly List<TraversalEdge> Published = new List<TraversalEdge>();
        private static readonly HashSet<int> SameWayLogged = new HashSet<int>();   // RC173h
        private static readonly HashSet<int> ReversedLogged = new HashSet<int>();   // RC201
        private static readonly List<V3> Scratch = new List<V3>(32);
        private static readonly NavMeshPath PlainPath = new NavMeshPath();
        private static int snapshotFrame = -1, laneIds;
        private static float nextSummaryAt;

        internal static int Decisions, Crosses, CrossesPublished, CrossesTemporary, Skips, Chases, Stops, Follows;
        internal static int PlainChecks, PlainPartialChases;   // RC172b2
        internal static int RetiresHeldOpen, StagingDetours;   // RC206
        internal static int WalkedOnSkips;   // RC207
        internal static int ViaStepChecks, ViaStepShorter;     // RC180: trail ways measured over the owed step, and how often that was shorter
        internal static int StepWayChecks, StepWayKept;        // RC248: the way past the step measured on the NavMesh, and the skips it took back
        internal static int StepRechecks, StepRecheckSkips;    // RC256: active steps measured again on the way to them, and how many were skipped then
        internal static int StagingRefusals;   // RC172b3: owed steps chased because their staging point was unreachable
        internal static int Crossed, Failed, Abandoned, ChainNext, ChainLanes, ChainLaneMisses, TemporaryBuilt, TemporaryRefused;
        internal static int LanePointsDropped;   // RC172c3
        internal static int Futiles, RouteCredits;   // RC172a3
        internal static int FutileKept, CrouchDrops, CrouchLanes, StandingDropsPassed;   // RC193b / RC193a
        internal static int HeadsGaveWay;   // RC194: chain heads out of reach, the owed step itself crossed
        internal static int DropRunIns, DropCrouchesDeferred;   // RC195: temporary Drops on the player's run-in; crouched ones down where the player went down
        internal static int LanesFromWalked, RepeatFailures;   // RC196: lanes back from the walked point (past a retired step); failures not counted twice
        internal static int ApproachLanes, ApproachLaneMisses, ApproachLaneRepeats, ApproachChained;   // RC200: approach lanes over a NavMesh gap into an unreachable step
        internal static int StepBeforeOwed;   // RC204: an unreachable owed step's way in (the step before it) owed instead
        internal static int FightHolds, FightLanesKept, FightLanesDeferred;   // RC241: owed steps held in a fight, lanes given back / not spent
        internal static int ReversedSkipped, ReversedSteps;   // RC201: published links passed over because the step crossed them the other way
        internal const string ApproachSource = "approachLane";   // RC200
        private static readonly List<V3> ApproachScratch = new List<V3>(48);   // RC200
        private static readonly HashSet<long> HeadGaveWayLogged = new HashSet<long>();   // RC194: once per follower and step
        private static readonly Dictionary<int, int> PlainJoinOf = new Dictionary<int, int>();   // RC193b: episode -> TrailPolicy.PlainJoin*
        private static readonly HashSet<int> FutileKeptLogged = new HashSet<int>();   // RC193b
        internal static int Teleported, TeammateHolds, SameWayMatches;   // RC173h
        internal static int TeammateChaseHolds;   // RC173y rule 2: skips refused because a teammate chased that demonstration over the links
        internal static int ChainLandings;   // RC173e: crossings that landed where a later step of the chain ended
        internal static int LaterStarts;   // RC173k: Walk steps passed over with the body at a later start
        internal static int OnMeshDetours, OnMeshGaps;   // RC176a: detours past a trail walked on the NavMesh / the gaps found on it
        internal static int FightSetAside;   // RC240: trail steps set aside in a fight (not counted, still owed)
        internal static int OwnAiSetAside;   // RC254: steps given back to the own logic before their crossing, set aside (OwnAiGiveBackPolicy)
        internal static int HeldCrossings, HeldRefusals;   // RC173f: held records crossed (the plain NavMesh does not walk them) / still held
        internal static readonly List<float> ChainGaps = new List<float>();
        internal static readonly List<float> DemoLags = new List<float>();

        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        internal static void ResetRaid()
        {
            Followers.Clear(); Points.Clear(); Episodes.Clear(); Temporary.Clear(); Refused.Clear(); Sources.Clear();
            SameWayLogged.Clear();   // RC173h
            ReversedLogged.Clear();   // RC201
            snapshotFrame = -1; laneIds = 0; nextSummaryAt = 0f;
            Decisions = Crosses = CrossesPublished = CrossesTemporary = Skips = Chases = Stops = Follows = 0;
            PlainChecks = PlainPartialChases = 0;
            ViaStepChecks = ViaStepShorter = 0;   // RC180
            StepWayChecks = StepWayKept = 0;   // RC248
            StepRechecks = StepRecheckSkips = 0;   // RC256
            StagingRefusals = 0;   // RC172b3
            RetiresHeldOpen = StagingDetours = 0;   // RC206
            WalkedOnSkips = 0;   // RC207
            FightSetAside = 0;   // RC240
            OwnAiSetAside = 0;   // RC254
            Crossed = Failed = Abandoned = ChainNext = ChainLanes = ChainLaneMisses = TemporaryBuilt = TemporaryRefused = 0;
            LanePointsDropped = 0;   // RC172c3
            Futiles = RouteCredits = 0;
            FutileKept = CrouchDrops = CrouchLanes = StandingDropsPassed = 0; PlainJoinOf.Clear(); FutileKeptLogged.Clear();   // RC193
            HeadsGaveWay = 0; HeadGaveWayLogged.Clear();   // RC194
            DropRunIns = DropCrouchesDeferred = 0;   // RC195
            LanesFromWalked = RepeatFailures = 0;   // RC196
            ApproachLanes = ApproachLaneMisses = ApproachLaneRepeats = ApproachChained = 0;   // RC200
            StepBeforeOwed = 0;   // RC204
            FightHolds = FightLanesKept = FightLanesDeferred = 0;   // RC241
            ReversedSkipped = ReversedSteps = 0;   // RC201
            HeldCrossings = HeldRefusals = 0;   // RC173f
            Teleported = TeammateHolds = SameWayMatches = 0;   // RC173h
            TeammateChaseHolds = 0;   // RC173y
            LaterStarts = 0;   // RC173k
            OnMeshDetours = OnMeshGaps = 0;   // RC176a
            LeaderOffMaps = 0;   // RC173l
            StepClears = 0;   // RC259
            PatchedSteps = 0; PatchedLogged.Clear();   // RC260
            ChainGaps.Clear(); DemoLags.Clear();
        }

        /// <summary>A follow run starts: nothing before the leader's newest breadcrumb is owed.</summary>
        internal static void Begin(BotOwner bot)
        {
            if (bot?.ProfileId == null) return;
            Followers[bot.ProfileId] = new Follower { Id = bot.ProfileId, Cursor = LeaderCapture.NewestSequence };
        }

        internal static void End(string profileId)
        {
            if (profileId != null) Followers.Remove(profileId);
        }

        internal static bool IsFollowing(BotOwner bot) => bot?.ProfileId != null && Followers.ContainsKey(bot.ProfileId);

        /// <summary>RC172b: this follower still owes a demonstration of the trail (RC161's work-ahead for Core v2).</summary>
        internal static bool HasOwed(BotOwner bot)
        {
            if (bot?.ProfileId == null || !Followers.TryGetValue(bot.ProfileId, out Follower f)) return false;
            Refresh();
            return TrailPolicy.FirstOwed(Episodes, f.Cursor, NewestSeq) >= 0;
        }

        /// <summary>The agent's planned crossing is still this follower's current trail step.</summary>
        internal static bool StillWanted(BotOwner bot, int edgeId)
            => bot?.ProfileId != null && Followers.TryGetValue(bot.ProfileId, out Follower f) && f.ActiveEdgeId == edgeId;

        private static void Refresh()
        {
            if (Time.frameCount == snapshotFrame) return;
            snapshotFrame = Time.frameCount;
            LeaderCapture.SnapshotTrail(Points);
            LeaderCapture.SnapshotEpisodes(Episodes, TrailPolicy.EpisodeKeepSeconds);
        }

        private static int NewestSeq => Points.Count > 0 ? Points[Points.Count - 1].Seq : 0;

        // ---------------- the decision (every 1 - 2 s while the agent is idle; and the agent's own re-issue) ----------------

        internal static TrailOrder Decide(BotOwner bot, Player leader, float now, bool fromAgent)
        {
            var order = new TrailOrder { Kind = TrailOrderKind.None };
            if (bot?.ProfileId == null || leader == null) return order;
            if (!Followers.TryGetValue(bot.ProfileId, out Follower f)) { Begin(bot); f = Followers[bot.ProfileId]; }
            Refresh();
            Decisions++;
            Vector3 body = bot.Position, lp = leader.Position;
            int leaderSeq = NewestSeq;
            bool busy = !fromAgent && AgentHost.IsBusy(bot);
            int cap = TrailPolicy.CursorCap(Episodes, f.Cursor, leaderSeq);
            f.Cursor = TrailPolicy.AdvanceCursor(Points, f.Cursor, V(body), cap);
            int oi = TrailPolicy.FirstOwed(Episodes, f.Cursor, leaderSeq);
            // RC172a3: a demonstration that went nowhere (in place, a Climb without rise, there and back) is not followed
            while (oi >= 0 && RetireFutile(bot, f, oi)) oi = TrailPolicy.FirstOwed(Episodes, f.Cursor, leaderSeq);
            while (oi >= 0 && RetirePatched(bot, f, oi)) oi = TrailPolicy.FirstOwed(Episodes, f.Cursor, leaderSeq);   // RC260
            if (oi >= 0 && PassDoneWalks(bot, f, oi, body, leaderSeq, now)) oi = TrailPolicy.FirstOwed(Episodes, f.Cursor, leaderSeq);   // RC173k
            // RC172a2: an owed step whose entry is off the NavMesh starts from the head of its chain (the box's first Climb)
            // RC186: only while the player stayed there between the two steps (the double plank: down, round, up again)
            int head = oi >= 0 ? TrailPolicy.ChainHead(Episodes, oi, EntryOffNavMesh, Points) : -1;
            TrailEpisode owed = oi >= 0 ? Episodes[oi] : null;
            int headOf = -1;
            if (head >= 0 && head != oi) { headOf = owed.EpisodeId; owed = Episodes[head]; }
            Vector3 target = LeaderTarget(lp, out bool standIn);
            // RC173l: the leader left the map (extracted: moved 500 m up) - stop, chase nothing
            if (standIn && TrailPolicy.LeaderOffMap(lp.y, target.y)) return LeaderGone(bot, f, lp, target);
            f.LeaderOffMap = false;
            bool plainComplete = false, plainKnown = false;
            float plainLength = float.PositiveInfinity, trailLength = 0f;
            TraversalEdge edge = null;
            string refused = null, source = null;
            TraversalEdge unreachable = null;   // RC200: the owed step whose staging point the body cannot walk to
            int approachFrom = -1;   // RC200
            bool teammate = false;
            string teammateId = null;
            bool fighting = PitTrailDriver.Fighting(bot, now);   // RC241: a fight holds an owed step it cannot use (never chased)
            if (!fighting) f.FightHeldEpisode = -1;
            if (owed != null && !busy)
            {
                Plain(body, lp, out plainComplete, out plainLength);
                plainKnown = true;
                trailLength = TrailFrom(body, f.Cursor, leaderSeq, lp);
                // RC180: or over the owed step from where the body stands (a cursor left behind a cut corner overstates it)
                float fromCursor = trailLength;
                trailLength = TrailPolicy.TrailWay(fromCursor, ViaStep(body, owed.StartSeq, leaderSeq, lp));
                if (trailLength < fromCursor) ViaStepShorter++;
                // RC248: a skip measured along the breadcrumbs past the step is checked against the NavMesh walk from its end
                if (TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength))
                {
                    float alongTrail = trailLength;
                    float stepWay = ViaStepEnd(body, owed, leaderSeq, lp);
                    StepWayChecks++;
                    if (TrailPolicy.Finite(stepWay) && stepWay < alongTrail) trailLength = stepWay;
                    if (!TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength))
                    {
                        StepWayKept++;
                        V2Log.Event("v2.trail.stepWay", bot, new
                        {
                            episode = owed.EpisodeId, legacyEdge = owed.EdgeId, kind = owed.Kind, cursor = f.Cursor, leaderSeq,
                            demoAge = Math.Round(now - owed.At, 2), plain = Round(plainLength), alongTrail = Round(alongTrail), stepWay = Round(stepWay),
                            fighting
                        });
                    }
                }
                // RC173h: a teammate crosses this demonstration - the plain way only where it is no longer than the trail + 1 m
                teammate = TeammateCrosses(f, owed, out teammateId, out bool teammateChased);   // RC173y rule 2: or chased it over the links
                if (!TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength, teammate))
                {
                    if (TrailPolicy.TeammateRefusesSkip(teammate, plainLength, trailLength) && TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength))
                    {
                        TeammateHolds++;
                        if (teammateChased) TeammateChaseHolds++;   // RC173y rule 2
                        V2Log.Event("v2.trail.teammate", bot, new
                        {
                            episode = owed.EpisodeId, legacyEdge = owed.EdgeId, kind = owed.Kind, teammate = teammateId, chased = teammateChased,
                            plain = new { complete = plainComplete, length = Round(plainLength), trail = Round(trailLength) }
                        });
                    }
                    edge = Resolve(bot, f, owed, null, plainComplete, plainLength, trailLength, out source, out refused);
                    // RC172b3 (raid 20261117-202849, 359 s): a DropDown staged on the box top was issued to a follower on the
                    // ground (no plain path up); Tracking waited 13 s, the step was issued again and the watchdog teleported
                    // the follower near the player. A step whose staging point the body cannot walk to is chased instead.
                    if (edge != null && StagingUnreachable(body, PrivateLinkPublisher.U(edge.StagingIn), TrailTo(body, f.Cursor, owed.StartSeq)))
                    {
                        refused = "stagingUnreachable"; unreachable = edge; edge = null;
                        StagingRefusals++;
                    }
                    if (TrailPolicy.HeadGivesWay(headOf >= 0, edge != null))
                    {
                        // the head cannot be crossed or reached (RC194: the body is already past it): the owed step itself
                        // (staged as before), else chase
                        TrailEpisode head0 = owed;
                        string headRefused = refused;
                        owed = Episodes[oi]; headOf = -1;
                        unreachable = null;   // RC200: the owed step's own edge from here
                        edge = Resolve(bot, f, owed, null, plainComplete, plainLength, trailLength, out source, out refused);
                        if (edge != null && StagingUnreachable(body, PrivateLinkPublisher.U(edge.StagingIn), TrailTo(body, f.Cursor, owed.StartSeq)))
                        {
                            refused = "stagingUnreachable"; unreachable = edge; edge = null;
                            StagingRefusals++;
                        }
                        if (edge != null && headRefused == "stagingUnreachable") LogHeadGaveWay(bot, f, head0, owed, edge);   // RC194
                    }
                    // RC200: an owed step out of reach is approached along the player's breadcrumbs over the gap, not chased
                    if (edge == null && unreachable != null && refused == "stagingUnreachable" && !FightTraversalPolicy.TriesLane(fighting)) FightLanesDeferred++;   // RC241
                    if (edge == null && unreachable != null && refused == "stagingUnreachable" && FightTraversalPolicy.TriesLane(fighting))
                    {
                        TraversalEdge lane = ApproachLane(bot, f, owed, unreachable, body, out approachFrom);
                        if (lane != null) { edge = lane; source = ApproachSource; refused = null; }
                    }
                    // RC204: else the step that leads into it (behind the cursor), once per owed step, where the body reaches it
                    if (edge == null && unreachable != null && refused == "stagingUnreachable" && FightTraversalPolicy.TriesLane(fighting) && f.StepBeforeTried.Add(owed.EpisodeId))   // RC241: not in a fight
                    {
                        int before = TrailPolicy.StepBefore(Episodes, Episodes.IndexOf(owed), Points);
                        TrailEpisode prev = before >= 0 ? Episodes[before] : null;
                        string prevSource = null;
                        TraversalEdge prevEdge = prev == null ? null : Resolve(bot, f, prev, null, plainComplete, plainLength, trailLength, out prevSource, out _);
                        if (prevEdge != null && !StagingUnreachable(body, PrivateLinkPublisher.U(prevEdge.StagingIn)))
                        {
                            V2Log.Event("v2.trail.stepBefore", bot, new
                            {
                                owed = owed.EpisodeId, owedKind = owed.Kind, before = prev.EpisodeId, kind = prev.Kind, edgeId = prevEdge.Id,
                                cursor = f.Cursor, start = prev.StartSeq, end = prev.EndSeq, staging = Vec(prevEdge.StagingIn), unreachable = unreachable.Id
                            });
                            StepBeforeOwed++;
                            owed = prev; edge = prevEdge; source = prevSource; refused = null; unreachable = null;
                        }
                    }
                }
            }
            // RC172b2: with nothing owed and the player beyond the stop distance, is there a plain way to the player at all?
            if (owed == null && !busy && !plainKnown && !TrailPolicy.NearLeader(Planar(body, lp), lp.y - body.y))
            {
                Plain(body, lp, out plainComplete, out plainLength);
                plainKnown = true;
                PlainChecks++;
                // RC176a: the plain way far longer than the trail the leader walked on the NavMesh - where the NavMesh does not join
                if (now >= f.NextOnMeshDetourAt)
                {
                    float walked = TrailFrom(body, f.Cursor, leaderSeq, lp);
                    if (TrailPolicy.OnMeshDetour(plainComplete, plainLength, walked))
                    {
                        f.NextOnMeshDetourAt = now + TrailPolicy.OnMeshDetourLogSeconds;
                        LogOnMeshDetour(bot, f.Cursor, leaderSeq, plainLength, walked);
                    }
                }
            }
            var input = new TrailInput
            {
                AgentBusy = busy, Suspended = Suspended(bot), HasOwed = owed != null, OwedUsable = edge != null,
                PlainComplete = plainComplete, PlainKnown = plainKnown, PlainLength = plainLength, TrailLength = trailLength,
                LeaderPlanar = Planar(body, lp), LeaderDy = lp.y - body.y, TeammateCrosses = teammate
            };
            TrailDecision d = TrailPolicy.Decide(input);
            if (FightTraversalPolicy.HoldsChase(fighting, d.Action == TrailAction.Chase, owed != null))
            {
                // RC241: the owed step stays owed; the follower fights where it stands and the step is decided after the fight
                if (f.FightHeldEpisode != owed.EpisodeId)
                {
                    f.FightHeldEpisode = owed.EpisodeId;
                    FightHolds++;
                    V2Log.Event("v2.trail.fightHold", bot, new
                    {
                        episode = owed.EpisodeId, legacyEdge = owed.EdgeId, kind = owed.Kind, reason = d.Reason, refused, cursor = f.Cursor, leaderSeq,
                        plain = new { complete = plainComplete, length = Round(plainLength), trail = Round(trailLength) },
                        laneTried = f.ApproachTried.Contains(owed.EpisodeId)
                    });
                }
                return new TrailOrder { Kind = TrailOrderKind.None, Reason = FightTraversalPolicy.HoldReason };
            }
            // RC246: nothing owed and the plain way reaches the player - over the proven links when they are clearly shorter.
            // Asked only here, after the trail: a step the player demonstrated is always crossed first (it is owed above).
            if (d.Action == TrailAction.FollowLeader && owed == null && plainKnown && plainComplete &&
                LinkShortcuts.Wants(bot, body, target, input.LeaderPlanar, fighting, busy, now))
                d = new TrailDecision { Action = TrailAction.Chase, Reason = LinkShortcutPolicy.Reason };
            bool shortcut = string.Equals(d.Reason, LinkShortcutPolicy.Reason, StringComparison.Ordinal);
            switch (d.Action)
            {
                case TrailAction.Cross:
                    if (source == ApproachSource)
                    {
                        // RC200: the lane first; NextStep goes on to the step from its end
                        ActivateApproach(f, owed, edge, now);
                        order = new TrailOrder { Kind = TrailOrderKind.Staging, Target = PrivateLinkPublisher.U(edge.StagingIn), Edge = edge, Reason = ApproachSource };
                        ApproachLanes++;
                        LogApproach(bot, f, owed, unreachable, edge, body, approachFrom, -1, "lane");
                        break;
                    }
                    Activate(f, owed, edge, source, now);
                    order = new TrailOrder { Kind = TrailOrderKind.Staging, Target = PrivateLinkPublisher.U(edge.StagingIn), Edge = edge, Reason = d.Reason };
                    Crosses++;
                    if (source == "published") CrossesPublished++; else CrossesTemporary++;
                    DemoLags.Add(now - owed.At);
                    V2Log.Event("v2.trail.cross", bot, new
                    {
                        episode = owed.EpisodeId, legacyEdge = owed.EdgeId, chainId = owed.ChainId, kind = owed.Kind, edgeId = edge.Id, source,
                        cls = edge.Class.ToString(), crouch = edge.Crouch, demoAge = Math.Round(now - owed.At, 2), cursor = f.Cursor, leaderSeq,
                        start = owed.StartSeq, end = owed.EndSeq, staging = Vec(edge.StagingIn), settle = Vec(edge.SettleOut),
                        plain = new { complete = plainComplete, length = Round(plainLength), trail = Round(trailLength) }, fromAgent,
                        headOf = headOf >= 0 ? (int?)headOf : null   // RC172a2: started from the head of the owed step's chain
                    });
                    break;
                case TrailAction.Skip:
                case TrailAction.Chase:
                    if (shortcut)
                    {
                        // RC246: the link shortcut (logged by LinkShortcuts); the cursor and the owed stretch are left as they are
                        order = LeaderOrder(body, target, LinkShortcutPolicy.Reason, standIn);
                        break;
                    }
                    if (d.Action == TrailAction.Skip) Skips++; else Chases++;
                    if (owed == null) PlainPartialChases++;   // RC172b2: nothing owed, no plain way to the player
                    // RC206: not past a demonstration the player is still in (it is registered after this decision and owed then)
                    int retireTo = TrailPolicy.RetireTo(leaderSeq, LeaderCapture.OpenFromSequence);
                    if (retireTo < leaderSeq) RetiresHeldOpen++;
                    V2Log.Event(d.Action == TrailAction.Skip ? "v2.trail.skip" : "v2.trail.chase", bot, new
                    {
                        episode = owed?.EpisodeId, legacyEdge = owed?.EdgeId, kind = owed?.Kind, reason = d.Action == TrailAction.Skip ? d.Reason : refused ?? d.Reason,
                        demoAge = owed != null ? Math.Round(now - owed.At, 2) : (double?)null, cursorFrom = f.Cursor, cursorTo = Math.Max(f.Cursor, retireTo), heldOpen = retireTo < leaderSeq ? (int?)(leaderSeq - retireTo) : null,
                        plain = new { complete = plainComplete, length = Round(plainLength), trail = Round(trailLength) },
                        owedAfter = CountOwed(leaderSeq, leaderSeq)
                    });
                    if (d.Action == TrailAction.Chase && owed != null) f.ChasedEpisodes.Add(owed.EpisodeId);   // RC173y rule 2: the team's way
                    f.Cursor = Math.Max(f.Cursor, retireTo);   // the owed stretch is retired: the plain NavMesh (Skip) or the links (Chase) take the bot on
                    order = LeaderOrder(body, target, d.Action == TrailAction.Skip ? "skipped" : "chase", standIn);
                    break;
                case TrailAction.StopNearLeader:
                    Stops++;
                    order = new TrailOrder { Kind = TrailOrderKind.Stop, Reason = d.Reason };
                    break;
                case TrailAction.FollowLeader:
                    order = LeaderOrder(body, target, d.Reason, standIn);
                    break;
            }
            // RC259: stopped beside the player right after a crossing: step clear of the landing (the collision yield)
            if (order.Kind == TrailOrderKind.Stop && global::BotTraversal.CoreV2.Crowd.ExitClearPolicy.ClearsAfterStop(now - f.LastCrossedAt, input.LeaderPlanar, input.LeaderDy))
            {
                global::BotTraversal.CoreV2.Crowd.YieldController.RequestClear(bot.ProfileId, now);
                if (f.ClearCountedAt != f.Cursor)
                {
                    f.ClearCountedAt = f.Cursor;
                    StepClears++;
                    V2Log.Event("v2.trail.stepClear", bot, new { leader = Round(input.LeaderPlanar), leaderDy = Round(input.LeaderDy), sinceCrossed = Math.Round(now - f.LastCrossedAt, 2), cursor = f.Cursor });
                }
            }
            if (order.Kind == TrailOrderKind.Leader) Follows++;
            if (d.Action != f.LastAction || (owed?.EpisodeId ?? -1) != f.LastEpisode)
            {
                f.LastAction = d.Action;
                f.LastEpisode = owed?.EpisodeId ?? -1;
                V2Log.Event("v2.trail.decision", bot, new
                {
                    action = d.Action.ToString(), reason = d.Reason, order = order.Kind.ToString(), cursor = f.Cursor, leaderSeq,
                    owed = owed?.EpisodeId, kind = owed?.Kind, refused, leader = Round(input.LeaderPlanar), leaderDy = Round(input.LeaderDy), fromAgent,
                    standIn = standIn ? Vec(V(target)) : null   // RC172a2: the player off the NavMesh: walk to the last breadcrumb on it
                });
            }
            return order;
        }

        internal static int LeaderOffMaps;   // RC173l
        internal static int StepClears;      // RC259: followers that stopped beside the player right after a crossing and were asked to step clear
        internal static int PatchedSteps;    // RC260: owed walk steps over a NavMesh patch, walked as plain NavMesh
        private static readonly HashSet<int> PatchedLogged = new HashSet<int>();

        /// <summary>RC173l: the leader is off the map - the follower stops (logged once per stretch).</summary>
        private static TrailOrder LeaderGone(BotOwner bot, Follower f, Vector3 leader, Vector3 ground)
        {
            if (!f.LeaderOffMap)
            {
                f.LeaderOffMap = true;
                LeaderOffMaps++;
                V2Log.Event("v2.trail.leaderOffMap", bot, new { leaderY = Math.Round(leader.y, 2), groundY = Math.Round(ground.y, 2), ground = Vec(V(ground)) });
            }
            return new TrailOrder { Kind = TrailOrderKind.Stop, Reason = "leaderOffMap" };
        }

        /// <summary>RC173l: the player's newest grounded breadcrumb on the NavMesh (the way on for a follower that landed lower).</summary>
        internal static bool LeaderGround(out Vector3 point)
        {
            point = default(Vector3);
            try
            {
                Refresh();
                int i = TrailPolicy.LeaderStandIn(Points);
                if (i < 0) return false;
                point = PrivateLinkPublisher.U(Points[i].Pos);
                return true;
            }
            catch { return false; }
        }

        private static TrailOrder LeaderOrder(Vector3 body, Vector3 leader, string reason, bool standIn = false)
        {
            // RC172a2: at the stand-in point (the player off the NavMesh) the follower waits there
            if (standIn ? TrailPolicy.Arrived(Planar(body, leader), leader.y - body.y)
                        : Planar(body, leader) <= TrailPolicy.StopNearLeaderMetres && Mathf.Abs(leader.y - body.y) <= TrailPolicy.StopNearLeaderVertical)
                return new TrailOrder { Kind = TrailOrderKind.Stop, Reason = standIn ? reason + ":standIn" : reason };
            if (!NavMesh.SamplePosition(leader, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                return new TrailOrder { Kind = TrailOrderKind.None, Reason = "leaderOffNavMesh" };
            return new TrailOrder { Kind = TrailOrderKind.Leader, Target = hit.position, Reason = reason };
        }

        // ---------------- the agent's side: results and the next step of a chain ----------------

        /// <summary>
        /// RC172c: an agent finished a temporary trail edge (crossed, partial or failed; never a test-forced failure): Core v2's
        /// learning store keeps the demonstration it crossed (CandidateStore). A lane back to the NavMesh is no demonstration.
        /// </summary>
        /// <summary>RC256: the record key (ExperienceKey) of a temporary trail edge's source record, or null.</summary>
        internal static string RecordKey(TraversalEdge edge)
            => edge != null && Sources.TryGetValue(edge.Id, out Dictionary<string, object> link) && link != null ? MiniJson.Str(link, "ExperienceKey") : null;

        internal static void NoteCandidate(BotOwner bot, TraversalEdge edge, string outcome)
        {
            if (edge == null || !TrailEdges.IsTrail(edge.Id) || TrailEdges.IsLane(edge.Id)) return;
            Sources.TryGetValue(edge.Id, out Dictionary<string, object> link);
            global::BotTraversal.CoreV2.Host.CandidateStore.Note(bot, link, edge, outcome);
        }

        /// <summary>The agent finished the trail step (before it hands the bot back or goes on): the cursor moves past it.</summary>
        internal static void NoteCrossed(BotOwner bot, int edgeId, float now)
        {
            if (!TryActive(bot, edgeId, out Follower f)) return;
            Crossed++;
            f.LastCrossedAt = now;   // RC259
            f.Cursor = Math.Max(f.Cursor, f.ActiveEndSeq);
            f.WalkedTo = f.ActiveEndSeq;   // RC196: the lane back of a chain starts here (TrailPolicy.WalkedFrom)
            if (f.ActiveEpisode >= 0) f.CrossedEpisodes.Add(f.ActiveEpisode);   // RC173h
            V2Log.Event("v2.trail.result", bot, new
            {
                episode = f.ActiveEpisode, edgeId, source = f.ActiveSource, outcome = "crossed", seconds = Math.Round(now - f.ActiveSince, 2),
                sinceDemo = Math.Round(now - f.ActiveDemoAt, 2), chainStep = f.ChainSteps, cursor = f.Cursor
            });
            ClearActive(f);
        }

        /// <summary>
        /// RC173h: another follower holds this demonstration as its trail step, or crossed it. RC173y rule 2: or chased it over
        /// the links (TrailPolicy.TeammateTookLinks); <paramref name="chased"/>: only by a chase.
        /// </summary>
        private static bool TeammateCrosses(Follower f, TrailEpisode ep, out string who, out bool chased)
        {
            who = null; chased = false;
            if (ep == null) return false;
            string chaser = null;
            foreach (KeyValuePair<string, Follower> kv in Followers)
            {
                Follower o = kv.Value;
                if (o == f) continue;
                bool holds = o.ActiveEpisode == ep.EpisodeId, crossed = o.CrossedEpisodes.Contains(ep.EpisodeId), chasedIt = o.ChasedEpisodes.Contains(ep.EpisodeId);
                if (!TrailPolicy.TeammateTookLinks(holds, crossed, chasedIt)) continue;
                if (holds || crossed) { who = o.Id; chased = false; return true; }
                if (chaser == null) chaser = o.Id;
            }
            if (chaser == null) return false;
            who = chaser; chased = true;
            return true;
        }

        /// <summary>
        /// RC173h: the follower was teleported (not by Core v2): it stands near the player now, so everything owed behind it
        /// is passed - the cursor moves to the player's newest breadcrumb and the held step is let go without a failure
        /// (called before the agent is ended, so its reset finds no active step to count against the demonstration).
        /// </summary>
        internal static void NoteTeleported(BotOwner bot)
        {
            if (bot?.ProfileId == null || !Followers.TryGetValue(bot.ProfileId, out Follower f)) return;
            Refresh();
            int from = f.Cursor;
            f.Cursor = Math.Max(f.Cursor, NewestSeq);
            int active = f.ActiveEpisode;
            f.ActiveEdgeId = -1; f.ActiveEpisode = -1; f.ActiveEndSeq = 0; f.ActiveSource = null;
            f.ChainSteps = 0;
            f.ApproachEpisode = 0;   // RC200
            Teleported++;
            V2Log.Event("v2.trail.teleported", bot, new { cursorFrom = from, cursorTo = f.Cursor, activeEpisode = active >= 0 ? (int?)active : null });
        }

        /// <summary>
        /// RC172a3: the agent crossed a link found on the bot's own route (not a trail step). When it is the same crossing as
        /// an owed demonstration the cursor moves past that demonstration, as if the trail had handed it.
        /// </summary>
        internal static void NoteRouteCrossed(BotOwner bot, TraversalEdge edge, float now)
        {
            if (edge == null || bot?.ProfileId == null || !Followers.TryGetValue(bot.ProfileId, out Follower f)) return;
            Refresh();
            int leaderSeq = NewestSeq;
            int i = TrailPolicy.RouteCredit(Episodes, f.Cursor, leaderSeq, ep =>
            {
                EdgeKind kind = LegacyLearningImporter.ParseKind(ep.Kind);
                if (kind == EdgeKind.Unknown) return false;
                V3 entry = TrailEdges.End(ep.HasSettledStart, ep.Entry, ep.RawStart), exit = TrailEdges.End(ep.HasSettledEnd, ep.Exit, ep.RawEnd);
                return TrailEdges.SameCrossing(edge.Class, edge.Entry, edge.Exit, PublishPolicy.ClassOf(kind), entry, exit) ||
                       TrailEdges.SameWay(edge.Class, edge.Entry, edge.Exit, PublishPolicy.ClassOf(kind), entry, exit);   // RC173h
            });
            if (i < 0) return;
            TrailEpisode e = Episodes[i];
            int from = f.Cursor;
            f.Cursor = Math.Max(f.Cursor, e.EndSeq);
            f.LastCrossedEpisode = e.EpisodeId;
            f.CrossedEpisodes.Add(e.EpisodeId);   // RC173h
            RouteCredits++;
            V2Log.Event("v2.trail.routeCrossed", bot, new
            {
                episode = e.EpisodeId, legacyEdge = e.EdgeId, kind = e.Kind, edgeId = edge.Id, cursorFrom = from, cursorTo = f.Cursor,
                sinceDemo = Math.Round(now - e.At, 2)
            });
        }

        /// <summary>
        /// RC173e: the body landed where a later step of the crossed step's chain ended (TrailPolicy.ChainLandedAt): the steps in
        /// between are done - the cursor moves past that step, as if the trail had handed them all.
        /// </summary>
        private static void SkipLandedSteps(BotOwner bot, Follower f, Vector3 body, float now)
        {
            int ci = IndexOf(f.LastCrossedEpisode);
            int li = TrailPolicy.ChainLandedAt(Episodes, ci, V(body));
            if (li < 0) return;
            TrailEpisode e = Episodes[li];
            int from = f.Cursor;
            f.Cursor = Math.Max(f.Cursor, e.EndSeq);
            f.LastCrossedEpisode = e.EpisodeId;
            ChainLandings++;
            V2Log.Event("v2.trail.landedAhead", bot, new
            {
                after = ci >= 0 ? Episodes[ci].EpisodeId : -1, episode = e.EpisodeId, legacyEdge = e.EdgeId, kind = e.Kind, chainId = e.ChainId,
                cursorFrom = from, cursorTo = f.Cursor, body = Vec(V(body)), sinceDemo = Math.Round(now - e.At, 2)
            });
        }

        /// <summary>
        /// RC173k: the owed Walk steps up to a later step whose start the body already stands at are done
        /// (TrailPolicy.StandsAtLaterStart): the cursor moves past them. True when it moved.
        /// </summary>
        private static bool PassDoneWalks(BotOwner bot, Follower f, int index, Vector3 body, int leaderSeq, float now)
        {
            int li = TrailPolicy.StandsAtLaterStart(Episodes, index, V(body), leaderSeq, IsWalkStep, OpenOnNavMesh, out int to);
            if (li < 0 || to <= f.Cursor) return false;
            int from = f.Cursor;
            f.Cursor = to;
            LaterStarts++;
            TrailEpisode passed = Episodes[index], later = Episodes[li];
            V3 start = TrailPolicy.StartOf(later);
            V2Log.Event("v2.trail.atLaterStart", bot, new
            {
                passed = passed.EpisodeId, passedKind = passed.Kind, later = later.EpisodeId, laterKind = later.Kind, legacyEdge = later.EdgeId,
                cursorFrom = from, cursorTo = f.Cursor, toStart = Math.Round(TrailPolicy.Planar(start, V(body)), 2),
                dy = Math.Round(start.Y - body.y, 2), sinceDemo = Math.Round(now - passed.At, 2)
            });
            return true;
        }

        private static bool IsWalkStep(TrailEpisode e)
        {
            EdgeKind kind = LegacyLearningImporter.ParseKind(e.Kind);
            return kind != EdgeKind.Unknown && PublishPolicy.ClassOf(kind) == EdgeClass.Walk;
        }

        /// <summary>RC173k: both points on the NavMesh (0.5 m) and nothing between them on it.</summary>
        private static bool OpenOnNavMesh(V3 a, V3 b)
        {
            try
            {
                if (!NavMesh.SamplePosition(PrivateLinkPublisher.U(a), out NavMeshHit ha, 0.5f, NavMesh.AllAreas)) return false;
                if (!NavMesh.SamplePosition(PrivateLinkPublisher.U(b), out NavMeshHit hb, 0.5f, NavMesh.AllAreas)) return false;
                return !NavMesh.Raycast(ha.position, hb.position, out _, NavMesh.AllAreas);
            }
            catch { return false; }
        }

        /// <summary>
        /// RC173e: a Drop trail step landed under its settle window where a later step of its chain ended (DropPolicy's lower
        /// landing): the crossing is done there.
        /// </summary>
        internal static bool LandedAhead(BotOwner bot, int edgeId, Vector3 body)
        {
            if (!TryActive(bot, edgeId, out Follower f) || f.ActiveEpisode <= 0) return false;
            Refresh();
            if (TrailPolicy.ChainLandedAt(Episodes, IndexOf(f.ActiveEpisode), V(body)) >= 0) return true;
            // RC207: or on the player's own way on after the step (below its settle point, where the player walked on)
            return TrailPolicy.WalkedOnAt(Points, f.ActiveEndSeq, TrailPolicy.NextStartAfter(Episodes, f.ActiveEndSeq), V(body)) >= 0;
        }

        /// <summary>
        /// RC207: right after a crossing the body stands on the player's breadcrumbs past the cursor (TrailPolicy.WalkedOnAt):
        /// the trail goes on from that breadcrumb - nothing behind it is walked again. True when the cursor moved.
        /// </summary>
        private static bool SkipWalkedOn(BotOwner bot, Follower f, Vector3 body, float now)
        {
            int stop = TrailPolicy.NextStartAfter(Episodes, f.Cursor);
            int at = TrailPolicy.WalkedOnAt(Points, f.Cursor, stop, V(body));
            if (at <= f.Cursor) return false;
            int from = f.Cursor;
            f.Cursor = at;
            WalkedOnSkips++;
            V2Log.Event("v2.trail.walkedOn", bot, new { cursorFrom = from, cursorTo = at, nextStart = stop, body = Vec(V(body)), after = f.LastCrossedEpisode });
            return true;
        }

        private static int IndexOf(int episodeId)
        {
            if (episodeId <= 0) return -1;
            for (int i = 0; i < Episodes.Count; i++) if (Episodes[i].EpisodeId == episodeId) return i;
            return -1;
        }

        /// <summary>RC172a3: retire an owed demonstration that is not worth following (the cursor moves past it).</summary>
        /// <summary>
        /// RC260: an owed walk step over a walk link built into the NavMesh (Topology.WalkPatches) is no step: the plain
        /// NavMesh walks it, so the cursor moves past it and the follower follows on (logged once per step).
        /// </summary>
        private static bool RetirePatched(BotOwner bot, Follower f, int index)
        {
            TrailEpisode e = Episodes[index];
            if (!PatchedStep(e)) return false;
            int from = f.Cursor;
            f.Cursor = Math.Max(f.Cursor, e.EndSeq);
            PatchedSteps++;
            if (PatchedLogged.Add(e.EpisodeId))
                V2Log.Event("v2.trail.navPatched", bot, new { episode = e.EpisodeId, legacyEdge = e.EdgeId, kind = e.Kind, cursorFrom = from, cursorTo = f.Cursor });
            return f.Cursor > from;
        }

        /// <summary>RC260: a standing walk step whose ends a NavMesh patch carries (either way).</summary>
        private static bool PatchedStep(TrailEpisode e)
        {
            if (global::BotTraversal.CoreV2.Topology.WalkPatches.Count == 0) return false;
            EdgeKind kind = LegacyLearningImporter.ParseKind(e.Kind);
            if (kind == EdgeKind.Unknown || PublishPolicy.ClassOf(kind) != EdgeClass.Walk) return false;
            if (PosturePolicy.Crouched(TrailPolicy.LowestPose(Points, e.StartSeq, e.EndSeq))) return false;
            V3 entry = TrailEdges.End(e.HasSettledStart, e.Entry, e.RawStart), exit = TrailEdges.End(e.HasSettledEnd, e.Exit, e.RawEnd);
            return global::BotTraversal.CoreV2.Topology.WalkPatches.Covers(EdgeClass.Walk, entry, exit);
        }

        private static bool RetireFutile(BotOwner bot, Follower f, int index)
        {
            string why = TrailPolicy.Futile(Episodes, index);
            if (why == null) return false;
            TrailEpisode e = Episodes[index];
            if (TrailPolicy.SpanRule(why))
            {
                // RC193b: a short step the plain NavMesh does not join is the only way on - it is followed, not retired
                int join = PlainJoin(e, out float plainLength, out float straight);
                why = TrailPolicy.Futile(Episodes, index, join);
                if (why == null)
                {
                    FutileKept++;
                    if (FutileKeptLogged.Add(e.EpisodeId))
                        V2Log.Event("v2.trail.futileKept", bot, new
                        {
                            episode = e.EpisodeId, legacyEdge = e.EdgeId, kind = e.Kind, span = Round((e.RawEnd - e.RawStart).PlanarLength),
                            rise = Math.Round(e.RawEnd.Y - e.RawStart.Y, 2), plain = Round(plainLength), straight = Round(straight)
                        });
                    return false;
                }
            }
            int from = f.Cursor;
            f.Cursor = Math.Max(f.Cursor, e.EndSeq);
            Futiles++;
            V2Log.Event("v2.trail.futile", bot, new
            {
                episode = e.EpisodeId, legacyEdge = e.EdgeId, kind = e.Kind, reason = why, cursorFrom = from, cursorTo = f.Cursor,
                span = Round((e.RawEnd - e.RawStart).PlanarLength), rise = Math.Round(e.RawEnd.Y - e.RawStart.Y, 2)
            });
            return f.Cursor > from;
        }

        /// <summary>The trail step failed or was given up (released before or during the crossing).</summary>
        internal static void NoteFailed(BotOwner bot, int edgeId, string reason, bool attempted, float now)
        {
            if (!TryActive(bot, edgeId, out Follower f)) return;
            if (attempted) Failed++; else Abandoned++;
            int approachOf = f.ApproachEpisode;   // RC241
            f.ApproachEpisode = 0;   // RC200: the step behind a failed approach lane is decided again (chased: one lane per step)
            // RC241: a lane given back in a fight is not spent - the step gets its lane again once the fight is over
            bool laneKept = FightTraversalPolicy.KeepsLane(reason, attempted, PitTrailDriver.Fighting(bot, now), approachOf) && f.ApproachTried.Remove(approachOf);
            if (laneKept) FightLanesKept++;
            int n = 0;
            bool repeat = false;   // RC196
            // RC240: in a fight a step the own logic took, a staging route that failed or a refusal is set aside (it stays owed)
            bool counted = f.ActiveEpisode <= 0 || FightTraversalPolicy.Counts(reason, attempted, PitTrailDriver.Fighting(bot, now));   // a lane back: as before
            // RC254: a step given back to the own logic before its crossing began is set aside once (OwnAiGiveBackPolicy)
            bool ownAiSetAside = false;
            if (counted && f.ActiveEpisode > 0)
            {
                f.OwnAiSetAsides.TryGetValue(f.ActiveEpisode, out int before);
                if (OwnAiGiveBackPolicy.SetsAside(reason, attempted, before))
                {
                    f.OwnAiSetAsides[f.ActiveEpisode] = before + 1;
                    OwnAiSetAside++;
                    counted = false;
                    ownAiSetAside = true;
                }
            }
            if (!counted)
            {
                if (!ownAiSetAside) FightSetAside++;
                f.Failures.TryGetValue(f.ActiveEpisode, out n);
            }
            else if (f.ActiveEpisode > 0)
            {
                f.Failures.TryGetValue(f.ActiveEpisode, out n);
                repeat = TrailPolicy.RepeatOfFailure(attempted, f.ActiveEpisode == f.LastFailedEpisode, now - f.LastFailedAt);
                if (repeat) RepeatFailures++;
                else
                {
                    f.Failures[f.ActiveEpisode] = ++n;
                    f.LastFailedEpisode = f.ActiveEpisode; f.LastFailedAt = now;
                }
            }
            else f.Cursor = Math.Max(f.Cursor, f.ActiveEndSeq);   // a lane back to the NavMesh is not retried
            V2Log.Event("v2.trail.result", bot, new
            {
                episode = f.ActiveEpisode, edgeId, source = f.ActiveSource, outcome = attempted ? "failed" : "abandoned", reason,
                seconds = Math.Round(now - f.ActiveSince, 2), failures = n, givesUp = counted && n >= TrailPolicy.MaxFailuresPerEpisode, chainStep = f.ChainSteps,
                repeat,   // RC196: the same failure again (not counted)
                fightSetAside = !counted && !ownAiSetAside,   // RC240
                ownAiSetAside,   // RC254
                laneKept   // RC241
            });
            ClearActive(f);
        }

        /// <summary>
        /// Right after a trail step crossed: the next owed step when it starts within 2 m, the trail back to the NavMesh when
        /// the body stands off it, or null (hand the bot back). <paramref name="gap"/> is the time since the last executor
        /// completed (the chain's handoff delay).
        /// </summary>
        internal static TraversalEdge NextStep(BotOwner bot, Vector3 body, bool bodyOnNavMesh, float gap, float now, out string step, int handedOverTo = -1)
        {
            step = "rejoin";
            int laneDropped = 0;   // RC172c3
            if (bot?.ProfileId == null || !Followers.TryGetValue(bot.ProfileId, out Follower f)) return null;
            Refresh();
            int leaderSeq = NewestSeq;
            int walked = TrailPolicy.WalkedFrom(f.Cursor, f.WalkedTo);   // RC196: where the body walked to
            f.WalkedTo = -1;
            int beforeSkip = f.Cursor;
            SkipLandedSteps(bot, f, body, now);   // RC173e: landed past steps of the chain - they are done
            SkipWalkedOn(bot, f, body, now);   // RC207: landed on the player's own way on - go on from there
            if (f.Cursor != beforeSkip) walked = f.Cursor;   // RC196: the body landed at that step's end
            int previousEpisode = f.LastCrossedEpisode;
            int ni = TrailPolicy.NextOwedAfter(Episodes, f.Cursor, leaderSeq, previousEpisode);
            while (ni >= 0 && RetireFutile(bot, f, ni)) ni = TrailPolicy.NextOwedAfter(Episodes, f.Cursor, leaderSeq, previousEpisode);   // RC172a3
            if (ni >= 0 && PassDoneWalks(bot, f, ni, body, leaderSeq, now)) { walked = f.Cursor; ni = TrailPolicy.NextOwedAfter(Episodes, f.Cursor, leaderSeq, previousEpisode); }   // RC173k; RC196: the body stands there
            bool approach = false;
            if (f.ApproachEpisode > 0)
            {
                // RC200: the approach lane just ended at this step's staging point (the cursor may already stand past its start)
                int ai = EpisodeIndex(f.ApproachEpisode);
                f.ApproachEpisode = 0;
                if (ai >= 0 && TrailPolicy.Owed(Episodes[ai], f.Cursor, leaderSeq)) { ni = ai; approach = true; }
            }
            TrailEpisode next = ni >= 0 ? Episodes[ni] : null;
            TraversalEdge edge = null;
            string source = null, refused = null;
            float nextPlanar = float.PositiveInfinity, nextDy = 0f;
            if (next != null)
            {
                edge = Resolve(bot, f, next, body, false, float.NaN, float.NaN, out source, out refused);   // RC173f: a held step measures its own plain path
                if (edge != null) { Vector3 entry = PrivateLinkPublisher.U(edge.Entry); nextPlanar = Planar(body, entry); nextDy = entry.y - body.y; }
            }
            // RC173h: the Walk handed over to this run-up step up to 4.5 m before it: go on to it from here
            bool handedOver = edge != null && next != null && handedOverTo >= 0 && next.EpisodeId == handedOverTo;
            ChainStep s = RollingStartPolicy.HandoffChains(handedOver, nextPlanar, nextDy) ? ChainStep.Next : TrailPolicy.AfterCrossing(bodyOnNavMesh, edge != null, nextPlanar, nextDy);
            if (s == ChainStep.Next)
            {
                step = "next";
                Activate(f, next, edge, source, now);
                f.ChainSteps++;
                ChainNext++;
                if (approach) ApproachChained++;   // RC200
                ChainGaps.Add(gap);
            }
            else if (s == ChainStep.LaneBack)
            {
                if (TrailPolicy.LaneBack(Points, V(body), walked, next != null ? next.StartSeq : 0, Scratch, out int endSeq, out laneDropped))   // RC172c3: points passed dropped; RC196: from the walked point
                {
                    step = "laneBack";
                    if (walked < f.Cursor) LanesFromWalked++;   // RC196: past a retired step the body never walked
                    edge = TrailEdges.Lane(TrailEdges.LaneIdBase + ++laneIds, Scratch, TrailPolicy.LowestPose(Points, walked + 1, endSeq));   // RC193a: crouched where the player was
                    if (edge != null && edge.Crouch) CrouchLanes++;
                    if (edge != null && EdgeValidator.PrepareTrail(edge, body, out _, out _) == null)
                    {
                        if (laneDropped > 0) LanePointsDropped += laneDropped;   // RC172c3
                        f.ActiveEdgeId = edge.Id; f.ActiveEpisode = -1; f.ActiveEndSeq = endSeq; f.ActiveSource = "lane"; f.ActiveSince = now;
                        f.ChainSteps++;
                        ChainLanes++;
                        ChainGaps.Add(gap);
                    }
                    else { edge = null; step = "laneRefused"; ChainLaneMisses++; }
                }
                else { edge = null; step = "noLane"; ChainLaneMisses++; }
            }
            else edge = null;
            V2Log.Event("v2.trail.chain", bot, new
            {
                step, after = previousEpisode, next = next?.EpisodeId, kind = next?.Kind, edgeId = edge?.Id, source = edge == null ? null : f.ActiveSource,
                refused, gap = Math.Round(gap, 3), bodyOnNavMesh, nextDistance = Round(nextPlanar), nextDy = Math.Round(nextDy, 2), lane = edge != null && TrailEdges.IsLane(edge.Id) ? edge.Lane.Count : 0,
                laneDropped,   // RC172c3: breadcrumbs the body already stood past
                laneFrom = walked,   // RC196: the lane back's first breadcrumb is after this one (the cursor may be past it: a retired step)
                approach,   // RC200: the step behind an approach lane

                chainSteps = f.ChainSteps, cursor = f.Cursor
            });
            if (edge == null) f.ChainSteps = 0;
            return edge;
        }

        // ---------------- edges ----------------

        /// <summary>
        /// The edge of an owed demonstration, ready to cross: the published link of the same crossing, else the temporary
        /// edge (built once per demonstration). Null when it cannot be crossed (reason in <paramref name="refused"/>).
        /// <paramref name="chainFrom"/>: the step continues a chain from the body there (its staging point is the body).
        /// </summary>
        private static TraversalEdge Resolve(BotOwner bot, Follower f, TrailEpisode ep, Vector3? chainFrom,
                                             bool plainComplete, float plainLength, float trailLength, out string source, out string refused)
        {
            source = null; refused = null;
            if (f.Failures.TryGetValue(ep.EpisodeId, out int failures) && failures >= TrailPolicy.MaxFailuresPerEpisode) { refused = "failedTwice"; return null; }
            if (LeaderCapture.Held(ep) && !HeldCrossable(bot, f, ep, chainFrom, plainComplete, plainLength, trailLength)) { refused = "learningAuditHeld"; return null; }
            if (PatchedStep(ep)) { refused = global::BotTraversal.CoreV2.Topology.WalkPatchPolicy.PatchedReason; return null; }   // RC260: plain NavMesh now
            EdgeKind kind = LegacyLearningImporter.ParseKind(ep.Kind);
            if (kind == EdgeKind.Unknown) { refused = "unknownKind"; return null; }
            EdgeClass cls = PublishPolicy.ClassOf(kind);
            // RC172a3: a crouch passage is usable under the crouch cooldown slot as well (LinkRules.Selectable, as for routes)
            bool crouch = kind == EdgeKind.WalkThrough && PosturePolicy.Crouched(TrailPolicy.LowestPose(Points, ep.StartSeq, ep.EndSeq));
            float demoPose = TrailPolicy.DemoPose(Points, ep);   // RC193a
            bool crouchDrop = cls == EdgeClass.Drop && PosturePolicy.Crouched(demoPose);   // RC193a: a published Drop is crossed standing
            if (!LinkRules.Selectable(AgentHost.UsableClassMaskOf(bot), cls, crouch)) { refused = "classCooling"; return null; }
            V3 entry = TrailEdges.End(ep.HasSettledStart, ep.Entry, ep.RawStart), exit = TrailEdges.End(ep.HasSettledEnd, ep.Exit, ep.RawEnd);
            PrivateLinkPublisher.All(Published);
            foreach (TraversalEdge p in Published)
            {
                if (!TrailEdges.SameCrossing(p.Class, p.Entry, p.Exit, cls, entry, exit))
                {
                    if (TrailEdges.SamePlaceReversed(p.Class, p.Entry, p.Exit, cls, entry, exit)) NoteReversed(bot, ep, p, entry, exit);   // RC201
                    continue;
                }
                if (p.Crouch && AgentHost.CrouchOffAreas != 0) continue;
                if (crouchDrop && p.Class == EdgeClass.Drop && !p.Crouch) { StandingDropsPassed++; continue; }   // RC193a: the crouched temporary edge instead
                source = "published";
                return p;   // its own staging / settle; a chain step starts it from the body (the agent's side)
            }
            // RC173h: a proven published link of another physical class across the same way (the wagon door: the player's
            // DropDown #305 and Vault #126) is crossed instead of a fresh temporary edge
            TraversalEdge way = null;
            float wayGap = float.PositiveInfinity;
            foreach (TraversalEdge p in Published)
            {
                if (!TrailEdges.StandIn(p.Class, p.Entry, p.Exit, p.Legs != null, cls, entry, exit) || p.NativeSuccesses <= 0) continue;   // RC188: no leg chain, not behind
                if (p.Crouch && AgentHost.CrouchOffAreas != 0) continue;
                if (crouchDrop && p.Class == EdgeClass.Drop && !p.Crouch) continue;   // RC193a
                if (!LinkRules.Selectable(AgentHost.UsableClassMaskOf(bot), p.Class, p.Crouch)) continue;
                float gap = (p.Entry - entry).PlanarLength;
                if (way == null || TrailEdges.BetterSameWay(p.NativeSuccesses, gap, way.NativeSuccesses, wayGap)) { way = p; wayGap = gap; }
            }
            if (way != null)
            {
                SameWayMatches++;
                if (SameWayLogged.Add(ep.EpisodeId))
                    V2Log.Event("v2.trail.sameWay", bot, new
                    {
                        episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, edgeId = way.Id, cls = way.Class.ToString(),
                        native = way.NativeSuccesses, entryGap = Round(wayGap), exitGap = Round((way.Exit - exit).PlanarLength)
                    });
                source = "published";
                return way;
            }
            if (Refused.TryGetValue(ep.EpisodeId, out refused)) return null;
            if (!Temporary.TryGetValue(ep.EpisodeId, out TraversalEdge e))
            {
                Scratch.Clear();
                foreach (TrailPoint p in Points) if (p.Seq >= ep.StartSeq && p.Seq <= ep.EndSeq) Scratch.Add(p.Pos);
                object record = LeaderCapture.Record(ep);
                e = TrailEdges.FromEpisode(ep, record, new List<V3>(Scratch), demoPose, out refused);   // RC193a: a Drop's run-in pose too
                if (e == null) { Refuse(bot, ep, refused, record != null); return null; }
                if (e.Crouch && e.Class == EdgeClass.Drop) CrouchDrops++;   // RC193a
                Temporary[ep.EpisodeId] = e;
                Sources[e.Id] = CandidateBook.LinkOf(record as Dictionary<string, object>, e.Entry, e.Exit, new List<V3>(Scratch), e.Crouch ? e.RequiredPose : e.Pose);   // RC172c
                TemporaryBuilt++;
            }
            Vector3? approach = chainFrom ?? ApproachPoint(ep, PrivateLinkPublisher.U(e.Entry));
            refused = EdgeValidator.PrepareTrail(e, approach, out bool entryOn, out bool exitOn);
            if (refused != null) { if (!chainFrom.HasValue) Refuse(bot, ep, refused, true); return null; }
            AttachRunIn(e, ep);   // RC195: after the staging point (it depends on where the step starts)
            source = "temporary";
            V2Log.Event("v2.trail.edge", bot, new
            {
                episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, edgeId = e.Id, cls = e.Class.ToString(), entryOnNavMesh = entryOn, exitOnNavMesh = exitOn,
                chain = chainFrom.HasValue, crouch = e.Crouch, pose = Math.Round(e.RequiredPose, 2), lane = e.Lane != null ? e.Lane.Count : 0,
                runIn = e.RunIn != null ? e.RunIn.Count : 0, crouchAt = e.HasRunInCrouch ? Vec(e.RunInCrouchAt) : null,   // RC195
                vault = e.Vault != null, jump = e.Jump != null, staging = Vec(e.StagingIn), settle = Vec(e.SettleOut), entry = Vec(e.Entry), exit = Vec(e.Exit)
            });
            return e;
        }

        /// <summary>
        /// RC201: a published link at the step's place that runs the other way (TrailEdges.SameCrossing) is passed over: the
        /// step is crossed the way the player went (another published link that way, else its own temporary edge). Logged
        /// once per step (v2.trail.reversed).
        /// </summary>
        private static void NoteReversed(BotOwner bot, TrailEpisode ep, TraversalEdge p, V3 entry, V3 exit)
        {
            ReversedSkipped++;
            if (!ReversedLogged.Add(ep.EpisodeId)) return;
            ReversedSteps++;
            V2Log.Event("v2.trail.reversed", bot, new
            {
                episode = ep.EpisodeId, kind = ep.Kind, edgeId = p.Id, cls = p.Class.ToString(),
                entry = Vec(entry), exit = Vec(exit), linkEntry = Vec(p.Entry), linkExit = Vec(p.Exit)
            });
        }

        /// <summary>
        /// RC173f: a held record is crossed where the plain NavMesh does not walk it (TrailPolicy.HoldRefuses). An owed step
        /// already measured the plain path to the player; a chain step measures the body to the step's exit (held steps only).
        /// </summary>
        private static bool HeldCrossable(BotOwner bot, Follower f, TrailEpisode ep, Vector3? chainFrom, bool plainComplete, float plainLength, float trailLength)
        {
            if (chainFrom.HasValue)
            {
                Vector3 exit = PrivateLinkPublisher.U(TrailEdges.End(ep.HasSettledEnd, ep.Exit, ep.RawEnd));
                Plain(chainFrom.Value, exit, out plainComplete, out plainLength);
                trailLength = TrailFrom(chainFrom.Value, f.Cursor, ep.EndSeq, exit);
            }
            if (TrailPolicy.HoldRefuses(true, plainComplete, plainLength, trailLength)) { HeldRefusals++; return false; }
            if (f.HeldCrossed.Add(ep.EpisodeId))
            {
                HeldCrossings++;
                V2Log.Event("v2.trail.heldCrossed", bot, new
                {
                    episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, chain = chainFrom.HasValue,
                    plain = new { complete = plainComplete, length = Round(plainLength), trail = Round(trailLength) }
                });
            }
            return true;
        }

        private static void Refuse(BotOwner bot, TrailEpisode ep, string reason, bool record)
        {
            if (Refused.ContainsKey(ep.EpisodeId)) return;
            Refused[ep.EpisodeId] = reason;
            TemporaryRefused++;
            V2Log.Event("v2.trail.refused", bot, new { episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, reason, record });
        }

        /// <summary>
        /// RC195: a temporary Drop's run-in (TrailPolicy.DropRunIn / RunInLane) from its staging point, and for a crouched one
        /// the breadcrumb where the player's last crouched stretch began (TrailPolicy.CrouchFrom). The edge object is shared by
        /// the followers; the agent copies both when it takes the step (AssignTrail), as it does the staging point.
        /// </summary>
        private static void AttachRunIn(TraversalEdge e, TrailEpisode ep)
        {
            e.RunIn = null; e.HasRunInCrouch = false;
            if (e.Class != EdgeClass.Drop) return;
            List<TrailPoint> run = TrailPolicy.DropRunIn(Points, ep.StartSeq, e.StagingIn);
            List<V3> lane = TrailPolicy.RunInLane(e.StagingIn, run, e.Entry);
            if (lane == null) return;
            e.RunIn = lane;
            DropRunIns++;
            if (!e.Crouch) return;
            int k = TrailPolicy.CrouchFrom(run);
            if (k <= 0) return;   // crouched all the way: from the staging point, as before
            e.HasRunInCrouch = true; e.RunInCrouchAt = run[k].Pos;
            DropCrouchesDeferred++;
        }

        /// <summary>The last breadcrumb on the NavMesh before the demonstration, within 4 m of its entry (an entry off the NavMesh).</summary>
        private static Vector3? ApproachPoint(TrailEpisode ep, Vector3 entry)
        {
            for (int i = Points.Count - 1; i >= 0; i--)
            {
                TrailPoint p = Points[i];
                if (p.Seq > ep.StartSeq) continue;
                if (Planar(PrivateLinkPublisher.U(p.Pos), entry) > 4f) break;
                if (Mathf.Abs(p.Pos.Y - entry.y) > TrailPolicy.ReachVertical) continue;   // RC172a2: not from the ground below a raised entry
                if (p.OnNavMesh && p.Grounded && NavMesh.SamplePosition(PrivateLinkPublisher.U(p.Pos), out NavMeshHit hit, 0.6f, NavMesh.AllAreas)) return hit.position;
            }
            return null;   // PrepareTrail: an entry on the NavMesh stands behind it; off it, refused
        }

        private static void Activate(Follower f, TrailEpisode ep, TraversalEdge e, string source, float now)
        {
            f.ActiveEdgeId = e.Id; f.ActiveEpisode = ep.EpisodeId; f.ActiveEndSeq = ep.EndSeq; f.ActiveSource = source;
            f.ActiveSince = now; f.ActiveDemoAt = ep.At;
            f.ApproachEpisode = 0;   // RC200: another step took over; nothing waits behind an approach lane
            f.NextRecheckAt = now + StepRecheckPolicy.IntervalSeconds;   // RC256: just decided
        }

        internal static object StepRecheckSummary() => new { checks = StepRechecks, skipped = StepRecheckSkips };   // RC256

        /// <summary>
        /// RC256 (StepRecheckPolicy): the active trail step measured again while the body walks to its staging point. When
        /// the plain NavMesh walk to the player is shorter now (the decision's own skip rule, the teammate rule included),
        /// the owed stretch is retired as a skip and the step is no longer this follower's (never a failure): the reason,
        /// else null.
        /// </summary>
        internal static string RecheckActive(BotOwner bot, Player leader, int edgeId, float toStaging, bool fighting, float now)
        {
            if (bot?.ProfileId == null || leader == null || !Followers.TryGetValue(bot.ProfileId, out Follower f)) return null;
            if (f.ActiveEdgeId != edgeId || edgeId < 0 || f.ActiveEpisode <= 0 || f.ActiveSource == ApproachSource) return null;
            if (!StepRecheckPolicy.Due(now, f.NextRecheckAt, toStaging, fighting)) return null;
            f.NextRecheckAt = now + StepRecheckPolicy.IntervalSeconds;
            Refresh();
            int ei = EpisodeIndex(f.ActiveEpisode);
            if (ei < 0) return null;
            TrailEpisode owed = Episodes[ei];
            Vector3 body = bot.Position, lp = leader.Position;
            int leaderSeq = NewestSeq;
            StepRechecks++;
            Plain(body, lp, out bool plainComplete, out float plainLength);
            float fromCursor = TrailFrom(body, f.Cursor, leaderSeq, lp);
            float trailLength = TrailPolicy.TrailWay(fromCursor, ViaStep(body, owed.StartSeq, leaderSeq, lp));
            if (TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength))
            {
                float stepWay = ViaStepEnd(body, owed, leaderSeq, lp);   // RC248: the way past the step on the NavMesh
                if (TrailPolicy.Finite(stepWay) && stepWay < trailLength) trailLength = stepWay;
            }
            bool teammate = TeammateCrosses(f, owed, out string teammateId, out _);
            if (!TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength, teammate)) return null;
            int retireTo = TrailPolicy.RetireTo(leaderSeq, LeaderCapture.OpenFromSequence);
            if (retireTo < leaderSeq) RetiresHeldOpen++;
            int from = f.Cursor;
            f.Cursor = Math.Max(f.Cursor, retireTo);
            StepRecheckSkips++; Skips++;
            V2Log.Event("v2.trail.stepRecheck", bot, new
            {
                episode = owed.EpisodeId, legacyEdge = owed.EdgeId, kind = owed.Kind, edgeId, source = f.ActiveSource,
                activeFor = Math.Round(now - f.ActiveSince, 2), toStaging = Round(toStaging), cursorFrom = from, cursorTo = f.Cursor,
                plain = new { complete = plainComplete, length = Round(plainLength), trail = Round(trailLength) }, teammate = teammateId
            });
            f.ActiveEdgeId = -1; f.ActiveEpisode = -1; f.ActiveEndSeq = 0; f.ActiveSource = null; f.ApproachEpisode = 0;
            return StepRecheckPolicy.Reason;
        }

        /// <summary>
        /// RC200: the approach lane is the active step (no demonstration of its own: a failure moves the cursor no further
        /// than just before the step it leads into); the step itself follows from the lane's end (NextStep).
        /// </summary>
        private static void ActivateApproach(Follower f, TrailEpisode step, TraversalEdge lane, float now)
        {
            f.ActiveEdgeId = lane.Id; f.ActiveEpisode = -1; f.ActiveEndSeq = Math.Max(0, step.StartSeq - 1); f.ActiveSource = ApproachSource;
            f.ActiveSince = now; f.ActiveDemoAt = step.At;
            f.ApproachEpisode = step.EpisodeId;
        }

        /// <summary>
        /// RC200: the lane along the player's breadcrumbs from the first one the plain NavMesh reaches from the body to the
        /// unreachable step's staging point (TrailPolicy.ApproachLane), validated as a trail edge; null when there is none
        /// (the step is chased, as before). One per owed step.
        /// </summary>
        private static TraversalEdge ApproachLane(BotOwner bot, Follower f, TrailEpisode step, TraversalEdge stepEdge, Vector3 body, out int fromSeq)
        {
            fromSeq = -1;
            if (step == null || stepEdge == null) return null;
            if (!f.ApproachTried.Add(step.EpisodeId)) { ApproachLaneRepeats++; return null; }
            bool found = TrailPolicy.ApproachLane(Points, Episodes, step, stepEdge.StagingIn, p => PlainReaches(body, PrivateLinkPublisher.U(p)), ApproachScratch, out fromSeq, out int checks);
            TraversalEdge lane = null;
            string outcome = "noReachableBreadcrumb";
            if (found)
            {
                lane = TrailEdges.Lane(TrailEdges.LaneIdBase + ++laneIds, ApproachScratch, TrailPolicy.LowestPose(Points, fromSeq, step.StartSeq));
                if (lane != null && EdgeValidator.PrepareTrail(lane, PrivateLinkPublisher.U(ApproachScratch[0]), out _, out _) == null)
                {
                    lane.SettleOut = lane.Exit;   // the lane ends at the step's staging point: nothing beyond it
                    return lane;
                }
                lane = null; outcome = "laneRefused";
            }
            ApproachLaneMisses++;
            LogApproach(bot, f, step, stepEdge, null, body, fromSeq, checks, outcome);
            return null;
        }

        /// <summary>RC200: the plain NavMesh walks the body to the point (complete, at most 30 m).</summary>
        private static bool PlainReaches(Vector3 body, Vector3 point)
        {
            Plain(body, point, out bool complete, out float length);
            return complete && length <= ApproachReachMaxMetres;
        }

        internal const float ApproachReachMaxMetres = 30f;   // RC200

        private static int EpisodeIndex(int episodeId)
        {
            for (int i = 0; i < Episodes.Count; i++) if (Episodes[i].EpisodeId == episodeId) return i;
            return -1;
        }

        private static void LogApproach(BotOwner bot, Follower f, TrailEpisode step, TraversalEdge stepEdge, TraversalEdge lane, Vector3 body, int fromSeq, int checks, string outcome)
        {
            V2Log.Event("v2.trail.approachLane", bot, new
            {
                outcome, episode = step?.EpisodeId, kind = step?.Kind, stepEdgeId = stepEdge?.Id, edgeId = lane?.Id,
                fromSeq = fromSeq >= 0 ? (int?)fromSeq : null, toSeq = step?.StartSeq, checks = checks >= 0 ? (int?)checks : null,
                points = lane?.Lane?.Count ?? 0, length = lane?.Lane != null ? Round(WalkLane.PlanarLength(lane.Lane)) : null,
                staging = lane != null ? Vec(lane.StagingIn) : null, stepStaging = stepEdge != null ? Vec(stepEdge.StagingIn) : null,
                body = Vec(V(body)), cursor = f.Cursor
            });
        }

        /// <summary>
        /// RC173g: the trail's next owed step after the active one, when it needs a run-up (Vault / Climb / Jump): its raw
        /// ends, for the Walk step before it to hand over just before its start (RollingStartPolicy.HandoffApplies).
        /// </summary>
        internal static bool PeekRunUp(BotOwner bot, int edgeId, out V3 rawStart, out V3 rawEnd, out bool jump, out int episode)
            => PeekRunUp(bot, edgeId, out rawStart, out rawEnd, out jump, out episode, out _);

        /// <summary>RC173p: also the link the step was demonstrated on (its id; -1: none), for the gait into it.</summary>
        internal static bool PeekRunUp(BotOwner bot, int edgeId, out V3 rawStart, out V3 rawEnd, out bool jump, out int episode, out int linkId)
        {
            rawStart = rawEnd = default(V3); jump = false; episode = -1; linkId = -1;
            if (!TryActive(bot, edgeId, out Follower f)) return false;
            Refresh();
            int ni = TrailPolicy.NextOwedAfter(Episodes, Math.Max(f.Cursor, f.ActiveEndSeq), NewestSeq, f.ActiveEpisode);
            if (ni < 0) return false;
            TrailEpisode ep = Episodes[ni];
            if (f.Failures.TryGetValue(ep.EpisodeId, out int n) && n >= TrailPolicy.MaxFailuresPerEpisode) return false;
            EdgeKind kind = LegacyLearningImporter.ParseKind(ep.Kind);
            if (kind == EdgeKind.Unknown) return false;
            EdgeClass cls = PublishPolicy.ClassOf(kind);
            if (cls != EdgeClass.VaultClimb && cls != EdgeClass.Jump) return false;
            rawStart = ep.RawStart; rawEnd = ep.RawEnd; jump = cls == EdgeClass.Jump; episode = ep.EpisodeId; linkId = ep.EdgeId;
            return true;
        }

        internal static int StandIns;   // RC173n

        /// <summary>
        /// RC173n: the follower's active step goes on over a stand-in link (a Jump that cannot run up, crossed by the Vault /
        /// Climb beside it that lands in the same place): the step's crossing is credited from that link.
        /// </summary>
        internal static bool SwapActive(BotOwner bot, int fromEdgeId, int toEdgeId)
        {
            if (toEdgeId < 0 || !TryActive(bot, fromEdgeId, out Follower f)) return false;
            f.ActiveEdgeId = toEdgeId;
            StandIns++;
            return true;
        }

        private static bool TryActive(BotOwner bot, int edgeId, out Follower f)
        {
            f = null;
            return bot?.ProfileId != null && Followers.TryGetValue(bot.ProfileId, out f) && f.ActiveEdgeId == edgeId && edgeId >= 0;
        }

        private static void ClearActive(Follower f)
        {
            f.LastCrossedEpisode = f.ActiveEpisode;
            f.ActiveEdgeId = -1; f.ActiveEpisode = -1; f.ActiveEndSeq = 0; f.ActiveSource = null;
        }

        // ---------------- measures ----------------

        /// <summary>RC172a2: an entry off the plain NavMesh (on a box, a van's floor).</summary>
        private static bool EntryOffNavMesh(TrailEpisode e)
        {
            Vector3 entry = PrivateLinkPublisher.U(e.Entry);
            return !(NavMesh.SamplePosition(entry, out NavMeshHit hit, 0.6f, PlainAreas) && Mathf.Abs(hit.position.y - entry.y) <= TrailPolicy.LeaderOnNavMeshVertical
                     && Planar(hit.position, entry) <= 0.5f);
        }

        /// <summary>RC172a2: the player on the plain NavMesh, or the newest breadcrumb on it (the player on a box, in the van).</summary>
        private static Vector3 LeaderTarget(Vector3 lp, out bool standIn)
        {
            standIn = false;
            if (NavMesh.SamplePosition(lp, out NavMeshHit hit, 0.6f, PlainAreas) && Mathf.Abs(hit.position.y - lp.y) <= TrailPolicy.LeaderOnNavMeshVertical) return lp;
            int i = TrailPolicy.LeaderStandIn(Points);
            if (i < 0) return lp;
            Vector3 p = PrivateLinkPublisher.U(Points[i].Pos);
            if (NavMesh.SamplePosition(p, out NavMeshHit at, 0.6f, PlainAreas)) p = at.position;
            standIn = true;
            return p;
        }

        /// <summary>
        /// RC172b3: the body and the staging point are both on the plain NavMesh and no complete plain path joins them (another
        /// floor, the top of a box). Unknown (a sample missed) is not unreachable.
        /// </summary>
        /// <summary>RC194 v2.trail.headGaveWay: the chain head's staging was out of reach, the owed step itself is crossed.</summary>
        private static void LogHeadGaveWay(BotOwner bot, Follower f, TrailEpisode head, TrailEpisode owed, TraversalEdge edge)
        {
            HeadsGaveWay++;
            long key = ((long)(bot.ProfileId?.GetHashCode() ?? 0) << 32) ^ (uint)owed.EpisodeId;
            if (!HeadGaveWayLogged.Add(key)) return;
            V2Log.Event("v2.trail.headGaveWay", bot, new
            {
                head = head?.EpisodeId, headKind = head?.Kind, episode = owed.EpisodeId, kind = owed.Kind, edgeId = edge.Id,
                cls = edge.Class.ToString(), crouch = edge.Crouch, cursor = f.Cursor, lastCrossed = f.LastCrossedEpisode,
                staging = Vec(edge.StagingIn)
            });
        }

        private static bool StagingUnreachable(Vector3 body, Vector3 staging) => StagingUnreachable(body, staging, float.NaN);

        /// <summary>
        /// RC206: with the trail's own way from the body to the step (trail, metres; NaN: not judged), a staging point the
        /// plain NavMesh reaches only by a long detour (TrailPolicy.StagingDetour) is out of reach too, and the RC200 approach
        /// lane / RC204 step before / chase take it on.
        /// </summary>
        private static bool StagingUnreachable(Vector3 body, Vector3 staging, float trail)
        {
            try
            {
                bool a = NavMesh.SamplePosition(body, out NavMeshHit ha, 1.5f, PlainAreas);
                bool b = NavMesh.SamplePosition(staging, out NavMeshHit hb, 1.0f, PlainAreas) && TrailPolicy.Reaches(Planar(hb.position, staging), hb.position.y - staging.y);
                bool complete = false;
                float length = float.PositiveInfinity;
                if (a && b)
                    using (NavQueryObserver.Scope(0))
                    {
                        complete = NavMesh.CalculatePath(ha.position, hb.position, PlainAreas, PlainPath) && PlainPath.status == NavMeshPathStatus.PathComplete;
                        if (complete)
                        {
                            Vector3[] c = PlainPath.corners;
                            length = 0f;
                            for (int i = 1; i < c.Length; i++) length += Vector3.Distance(c[i - 1], c[i]);
                        }
                    }
                if (TrailPolicy.StagingUnreachable(a, b, complete)) return true;
                if (!float.IsNaN(trail) && TrailPolicy.StagingDetour(complete, length, Vector3.Distance(body, staging), trail)) { StagingDetours++; return true; }
                return false;
            }
            catch { return false; }
        }

        /// <summary>RC206: the trail's way from the body to a breadcrumb: to the first trail point at the cursor, then along the trail.</summary>
        private static float TrailTo(Vector3 body, int cursor, int toSeq)
        {
            foreach (TrailPoint p in Points)
                if (p.Seq >= cursor) return Vector3.Distance(body, PrivateLinkPublisher.U(p.Pos)) + TrailPolicy.TrailLength(Points, cursor, toSeq);
            return 0f;
        }

        /// <summary>
        /// RC176a v2.trail.onMeshDetour: walks the breadcrumbs from the cursor to the leader pair by pair (at most 48) and
        /// reports the first pair the plain NavMesh does not join, with the area (and its cost) the plain sample lands in.
        /// Diagnostics only: the decision is unchanged.
        /// </summary>
        private static void LogOnMeshDetour(BotOwner bot, int cursor, int leaderSeq, float plainLength, float walked)
        {
            OnMeshDetours++;
            object gap = null;
            int pairs = 0, onMesh = 0, points = 0;
            TrailPoint prev = default(TrailPoint);
            bool havePrev = false;
            try
            {
                foreach (TrailPoint p in Points)
                {
                    if (p.Seq < cursor || p.Seq > leaderSeq) continue;
                    points++;
                    if (p.OnNavMesh) onMesh++;
                    if (havePrev && gap == null && pairs < TrailPolicy.OnMeshGapMaxPairs)
                    {
                        pairs++;
                        Vector3 a = PrivateLinkPublisher.U(prev.Pos), b = PrivateLinkPublisher.U(p.Pos);
                        bool sa = NavMesh.SamplePosition(a, out NavMeshHit ha, 1.0f, PlainAreas), sb = NavMesh.SamplePosition(b, out NavMeshHit hb, 1.0f, PlainAreas);
                        bool complete = false; float length = float.PositiveInfinity;
                        if (sa && sb)
                            using (NavQueryObserver.Scope(0))
                                if (NavMesh.CalculatePath(ha.position, hb.position, PlainAreas, PlainPath))
                                {
                                    complete = PlainPath.status == NavMeshPathStatus.PathComplete;
                                    Vector3[] c = PlainPath.corners;
                                    length = 0f;
                                    for (int i = 1; i < c.Length; i++) length += Vector3.Distance(c[i - 1], c[i]);
                                }
                        float straight = Vector3.Distance(a, b);
                        if (sa && sb && TrailPolicy.OnMeshGap(complete, length, straight))
                        {
                            OnMeshGaps++;
                            gap = new
                            {
                                seqFrom = prev.Seq, seqTo = p.Seq, from = Vec(prev.Pos), to = Vec(p.Pos), onNavMeshFrom = prev.OnNavMesh, onNavMeshTo = p.OnNavMesh,
                                straight = Round(straight), complete, length = Round(length),
                                areaFrom = AreaOf(ha.mask), areaTo = AreaOf(hb.mask), costFrom = Round(AreaCost(ha.mask)), costTo = Round(AreaCost(hb.mask))
                            };
                        }
                    }
                    prev = p; havePrev = true;
                }
            }
            catch { }
            V2Log.Event("v2.trail.onMeshDetour", bot, new
            {
                plain = Round(plainLength), trail = Round(walked), cursor, leaderSeq, points, onNavMesh = onMesh, pairsChecked = pairs, gap
            });
        }

        private static int AreaOf(int mask)
        {
            for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) return i;
            return -1;
        }

        private static float AreaCost(int mask)
        {
            int area = AreaOf(mask);
            try { return area >= 0 ? NavMesh.GetAreaCost(area) : float.NaN; } catch { return float.NaN; }
        }

        /// <summary>RC193b: does the plain NavMesh join this demonstration's two ends (TrailPolicy.PlainJoins)? Once per episode.</summary>
        private static int PlainJoin(TrailEpisode e, out float plainLength, out float straight)
        {
            plainLength = float.NaN; straight = float.NaN;
            Vector3 a = PrivateLinkPublisher.U(TrailEdges.End(e.HasSettledStart, e.Entry, e.RawStart));
            Vector3 b = PrivateLinkPublisher.U(TrailEdges.End(e.HasSettledEnd, e.Exit, e.RawEnd));
            straight = Vector3.Distance(a, b);
            if (PlainJoinOf.TryGetValue(e.EpisodeId, out int cached)) return cached;
            bool ends = false, complete = false;
            float length = float.PositiveInfinity;
            try
            {
                ends = NavMesh.SamplePosition(a, out NavMeshHit ha, 1.5f, PlainAreas) && TrailPolicy.Reaches(Planar(ha.position, a), ha.position.y - a.y) &&
                       NavMesh.SamplePosition(b, out NavMeshHit hb, 1.5f, PlainAreas) && TrailPolicy.Reaches(Planar(hb.position, b), hb.position.y - b.y);
                if (ends) Plain(a, b, out complete, out length);
            }
            catch { ends = false; }
            plainLength = complete ? length : float.NaN;
            int join = TrailPolicy.PlainJoins(ends, complete, length, straight);
            PlainJoinOf[e.EpisodeId] = join;
            return join;
        }

        private static void Plain(Vector3 from, Vector3 to, out bool complete, out float length)
        {
            complete = false; length = float.PositiveInfinity;
            try
            {
                if (!NavMesh.SamplePosition(from, out NavMeshHit a, 1.5f, PlainAreas) || !NavMesh.SamplePosition(to, out NavMeshHit b, 2.5f, PlainAreas)) return;
                if (!TrailPolicy.Reaches(Planar(b.position, to), b.position.y - to.y)) return;   // RC172a2: the target snapped elsewhere
                using (NavQueryObserver.Scope(0))
                {
                    if (!NavMesh.CalculatePath(a.position, b.position, PlainAreas, PlainPath) || PlainPath.status != NavMeshPathStatus.PathComplete) return;
                    Vector3[] c = PlainPath.corners;
                    float l = 0f;
                    for (int i = 1; i < c.Length; i++) l += Vector3.Distance(c[i - 1], c[i]);
                    complete = true; length = l;
                }
            }
            catch { }
        }

        /// <summary>Body to the cursor's breadcrumb, the trail to the newest one, then to the leader.</summary>
        private static float TrailFrom(Vector3 body, int cursor, int leaderSeq, Vector3 leader)
        {
            float length = 0f;
            bool first = true;
            V3 last = default(V3);
            foreach (TrailPoint p in Points)
            {
                if (p.Seq < cursor) continue;
                if (first) { length += Vector3.Distance(body, PrivateLinkPublisher.U(p.Pos)); first = false; }
                break;
            }
            length += TrailPolicy.TrailLength(Points, cursor, leaderSeq);
            if (Points.Count > 0) { last = Points[Points.Count - 1].Pos; length += Vector3.Distance(PrivateLinkPublisher.U(last), leader); }
            return length;
        }

        /// <summary>
        /// RC180 (TrailPolicy.TrailWay): the NavMesh walk from the body to the trail point where the step begins plus the trail
        /// from there to the leader; infinite when that walk is not complete (the step's own entry rules still apply).
        /// </summary>
        private static float ViaStep(Vector3 body, int stepSeq, int leaderSeq, Vector3 leader)
        {
            foreach (TrailPoint p in Points)
            {
                if (p.Seq < stepSeq) continue;
                Plain(body, PrivateLinkPublisher.U(p.Pos), out bool complete, out float walk);
                if (!complete || !TrailPolicy.Finite(walk)) return float.PositiveInfinity;
                float rest = TrailPolicy.TrailLength(Points, p.Seq, leaderSeq);
                if (Points.Count > 0) rest += Vector3.Distance(PrivateLinkPublisher.U(Points[Points.Count - 1].Pos), leader);
                ViaStepChecks++;
                return walk + rest;
            }
            return float.PositiveInfinity;
        }

        /// <summary>
        /// RC248 (TrailPolicy.RestPastStep): the NavMesh walk from the body to the step's start, the breadcrumbs over the step,
        /// then the shorter of the breadcrumbs on to the player and the NavMesh walk from the step's end (from the first of the
        /// breadcrumbs after it that the NavMesh reaches); infinite when the walk to the step's start is not complete.
        /// </summary>
        private static float ViaStepEnd(Vector3 body, TrailEpisode step, int leaderSeq, Vector3 leader)
        {
            int startSeq = -1;
            V3 startPos = default(V3);
            foreach (TrailPoint p in Points) if (p.Seq >= step.StartSeq) { startSeq = p.Seq; startPos = p.Pos; break; }
            if (startSeq < 0) return float.PositiveInfinity;
            Plain(body, PrivateLinkPublisher.U(startPos), out bool complete, out float walk);
            if (!complete || !TrailPolicy.Finite(walk)) return float.PositiveInfinity;
            float tail = Points.Count > 0 ? Vector3.Distance(PrivateLinkPublisher.U(Points[Points.Count - 1].Pos), leader) : 0f;
            float alongTrail = TrailPolicy.TrailLength(Points, startSeq, leaderSeq) + tail;
            float best = alongTrail;
            int tries = 0;
            foreach (TrailPoint p in Points)
            {
                if (p.Seq < step.EndSeq) continue;
                if (++tries > TrailPolicy.StepExitTries) break;
                Plain(PrivateLinkPublisher.U(p.Pos), leader, out bool exitComplete, out float exitWalk);
                if (!exitComplete) continue;
                best = TrailPolicy.RestPastStep(alongTrail, TrailPolicy.TrailLength(Points, startSeq, p.Seq), exitWalk);
                break;
            }
            return walk + best;
        }

        private static int CountOwed(int cursor, int leaderSeq)
        {
            int n = 0;
            foreach (TrailEpisode e in Episodes) if (TrailPolicy.Owed(e, cursor, leaderSeq)) n++;
            return n;
        }

        /// <summary>RC172b2: only a dead follower stops its trail (combat no longer does: the player's request, raid 20261117-150620).</summary>
        private static bool Suspended(BotOwner bot)
        {
            try { return bot.IsDead; } catch { return false; }
        }

        /// <summary>v2.trail.summary every 60 s while a follow run exists.</summary>
        internal static void Summary(float now)
        {
            if (now < nextSummaryAt || (Followers.Count == 0 && Decisions == 0)) return;
            nextSummaryAt = now + 60f;
            V2Log.Event("v2.trail.summary", null, new
            {
                followers = Followers.Count, decisions = Decisions,
                crosses = new { total = Crosses, published = CrossesPublished, temporary = CrossesTemporary },
                skips = Skips, chases = Chases, stops = Stops, follows = Follows, plainChecks = PlainChecks, plainPartialChases = PlainPartialChases, viaStepChecks = ViaStepChecks, viaStepShorter = ViaStepShorter, stepWay = new { checks = StepWayChecks, kept = StepWayKept },   // RC248
                stagingRefusals = StagingRefusals, stagingDetours = StagingDetours, retiresHeldOpen = RetiresHeldOpen, walkedOn = WalkedOnSkips,
                results = new { crossed = Crossed, failed = Failed, abandoned = Abandoned, fightSetAside = FightSetAside },   // RC240: fightSetAside
                fight = new { holds = FightHolds, lanesKept = FightLanesKept, lanesDeferred = FightLanesDeferred },   // RC241
                chain = new { next = ChainNext, lanes = ChainLanes, laneMisses = ChainLaneMisses, lanePointsDropped = LanePointsDropped, gapP90 = Math.Round(AgentHost.P90(ChainGaps), 3), gapSamples = ChainGaps.Count },
                temporary = new { built = TemporaryBuilt, refused = TemporaryRefused },
                futile = Futiles, routeCredits = RouteCredits,   // RC172a3
                futileKept = FutileKept, crouchDrops = CrouchDrops, crouchLanes = CrouchLanes, standingDropsPassed = StandingDropsPassed,   // RC193
                headsGaveWay = HeadsGaveWay,   // RC194
                dropRunIns = DropRunIns, dropCrouchesDeferred = DropCrouchesDeferred,   // RC195
                lanesFromWalked = LanesFromWalked, repeatFailures = RepeatFailures,   // RC196
                approach = new { lanes = ApproachLanes, misses = ApproachLaneMisses, repeats = ApproachLaneRepeats, chained = ApproachChained },   // RC200
                stepBeforeOwed = StepBeforeOwed,   // RC204
                reversed = new { skipped = ReversedSkipped, steps = ReversedSteps },   // RC201
                teleported = Teleported, teammateHolds = TeammateHolds, sameWayMatches = SameWayMatches,   // RC173h
                teammateChaseHolds = TeammateChaseHolds,   // RC173y rule 2
                held = new { crossed = HeldCrossings, refused = HeldRefusals },   // RC173f
                laterStarts = LaterStarts,   // RC173k
                leaderOffMap = LeaderOffMaps,   // RC173l
                onMeshDetour = new { logged = OnMeshDetours, gaps = OnMeshGaps },   // RC176a
                demoLagMedian = Math.Round(Median(DemoLags), 2), demoLagSamples = DemoLags.Count
            });
        }

        private static float Median(List<float> v)
        {
            if (v.Count == 0) return -1f;
            var c = new List<float>(v);
            c.Sort();
            return c[c.Count / 2];
        }

        private static float Planar(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);
        private static object Vec(V3 v) => new { x = Math.Round(v.X, 2), y = Math.Round(v.Y, 2), z = Math.Round(v.Z, 2) };
        private static double? Round(float v) => float.IsNaN(v) || float.IsInfinity(v) ? (double?)null : Math.Round(v, 1);
    }
}
