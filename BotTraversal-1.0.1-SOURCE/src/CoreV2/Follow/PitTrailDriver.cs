#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC172b (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.2 - 3.4): Core v2's PIT followers follow the player's trail. PIT
    /// keeps following its own way; BT routes the follower only for a step of the trail (to its staging point, then the
    /// agent crosses) or a chase over the links, and while that BT route or the agent holds the bot, PIT's follow paths
    /// are refused (TestBotMotionGuard). Healing, a PIT command, busy hands: no BT route (PitFollowerPolicy).
    /// The trail rules are RC172a's (TrailHost / TrailPolicy), the same as the F12 test bots' FollowPlayer mode.
    /// RC172b2 (raid 20261117-150620, the player's request): a fight no longer stops the trail (the player hides behind a
    /// van: the teammates come along), and the follower's own moves in a fight or under a PIT command may run over the links
    /// (<see cref="OwnPathAreas"/>, PitOwnPathScope). The links are bound to the follower while a BT route is held or issued
    /// (<see cref="LinksBound"/>): the chase was issued before its hold was set and its own route counted as a leak, which
    /// turned the links off for the whole raid. When BT's route ends the mover is given a fresh plain route or stopped
    /// (PitFollowerPolicy.AfterRoute), never left on BT's old target.
    /// </summary>
    internal static class PitTrailDriver
    {
        private sealed class Run
        {
            internal BotOwner Bot;
            internal string Hold;              // null: PIT follows; "staging": to a trail step; "chase": to the player over the links
            internal float HoldSince;
            internal TraversalEdge Pending;    // a step the agent could not take yet
            internal Vector3 Target;
            internal float NextAt;
            internal string PolicyHold;        // why BT holds off now (PitFollowerPolicy), or null
            internal float PolicySince;
            internal int Issues, Releases, Refused;
            // RC172b2
            internal bool Issuing;             // a BT route is being issued (the links are bound to it already)
            internal bool OwnLinks;            // its own moves may run over the links (a fight, a PIT command)
            internal float OwnLinksUntil;      // a path planned in the fight stays its own a little after it
            internal string Combat;            // PitFollowerPolicy.CombatReason, or null
            internal float CombatSince;
            internal float CombatEndedAt = -100f;   // RC240: when the last fight ended (FightTraversalPolicy.FightGraceSeconds)
            // RC172b3: no link cooldown after a leak (LinksCoolUntil is gone); the follower is put back on the NavMesh if it left it
            internal string RescuePending;     // a leak (or another problem) asks for the nearest-NavMesh check once the agent lets go
            internal int Leaks;
            internal string HandBackPending;   // BT's route ended while the agent held the bot: given back once it is idle
            internal float LastHandBackAt = -1f;
            internal float IntendedStopAt = -1f;   // RC203: a nearLeader Stop beside a standing player (PitFollowerPolicy.IntendedStop)
            internal int PendingTries;
            internal float PendingSince;       // RC181: when the step became owed to the agent
            internal bool OwnAiWaiting;        // RC181: the agent refuses it while the own AI drives; it stays owed
            internal AfterFight After;         // RC244: the watch from a fight's end until the follower follows again
            internal int Refusals;             // RC250: staging routes the own logic refused in a row (RouteRefusalPolicy)
            internal float RefusedSince = -1f; // RC250: the refusal spell's start (-1: none)
            internal string RefusedLogic;      // RC250: the own logic when the route was refused
            internal string HeldLogicNote;     // RC252: the logic change last held back (counted once)
            internal float LastRefusalTryAt = -100f;   // RC252: the last refused try (RouteRefusalPolicy.MinLogicRetrySeconds)
            internal float LostSince = -1f;    // RC252: BT's held route gone since (RouteLostPolicy; -1: not lost)
            internal int LostReissues;         // RC252: routes issued again in the window
            internal float LostWindowStart;    // RC252: the window's start
            internal bool LostReissued;        // RC252: the last lost route was issued again (its recovery is counted)
            internal string LostCause;         // RC256: what the held route suffers now (RouteLostPolicy.Reason or RouteReplacedPolicy.Cause)
            internal float PathEndKeptAt;      // RC268: next time RouteEndKept may count (once a second)
            internal int DestIssues = -1;      // RC256: the route issue whose destination is IssuedDest (-1: not seen yet)
            internal Vector3 IssuedDest;       // RC256: where the mover's path led right after BT's own issue (a partial path ends short)
            internal bool AfterChaseWanted;    // RC252: an after-fight chase is asked for (AfterFightChasePolicy)
            internal bool AfterChaseActive;    // RC252: BT's chase is an after-fight chase
        }

        /// <summary>RC244: one after-fight watch (FightTraversalPolicy.AfterFightEnd).</summary>
        private sealed class AfterFight
        {
            internal float Since, NextSampleAt, FightSeconds, LeaderStartDistance, LeaderMaxDistance;
            internal float StillSeconds;   // RC246: samples where the body stood (RC244's seconds count the own logic, moving or not)
            internal Vector3 BodyStart, LeaderStart, LastBody;
            internal string FirstLogic;
            internal readonly Dictionary<string, float> Logics = new Dictionary<string, float>(StringComparer.Ordinal);
        }

        internal static int AfterFights, AfterFightsHeld, AfterFightsHeldLeaderAway;   // RC244
        internal static float AfterFightHeldSeconds;   // RC244: seconds of the watches held while the player left
        internal static float AfterFightStillSeconds;   // RC246: of them, the seconds the body stood
        private static readonly Dictionary<string, int> AfterFightEnds = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> AfterFightLogics = new Dictionary<string, float>(StringComparer.Ordinal);

        internal const float StagingIdleSeconds = 1f;    // a staging walk the agent is not on (it took the step at once, or refused it)
        internal const float ChaseHoldSeconds = 12f;
        // RC172b3: LeakCoolSeconds (60 s without links after a leak) is gone - the user: a cooldown must never make the mod stop
        internal const int PendingAssignTries = 2;       // RC172b2: an agent that refuses a trail step twice: the step is abandoned
        internal const float OwnLinksGraceSeconds = 5f;  // RC172b2: BotMover may re-set a fight's path after the fight

        private static readonly Dictionary<string, Run> Runs = new Dictionary<string, Run>(StringComparer.Ordinal);
        private static readonly List<string> Gone = new List<string>();
        private static float nextSummaryAt;

        internal static int Begun, Issues, StagingIssues, ChaseIssues, Releases, MoverStops, GuardRefused, PolicyHolds, RoutesEndedByHold;
        internal static int LivenessKicks, LivenessTeleports;
        internal static int HandBacks, HandBackStops, HandBacksFailed, CombatRoutes, CombatSpells, FollowerLeaks, AssignRefusals, OwnPathScopes;   // RC172b2
        internal static int ColumnHandBackStops;   // RC265: hand-back routes turned into a stop while the follower waits behind a teammate
        internal static int NearLeaderRoutes, NearLeaderRoutesFailed;   // RC202: nearLeader hand-backs with the player 4 - 5 m away and moving
        internal static int IntendedStops;   // RC203: nearLeader Stops beside a standing player (not a brake in the hand-over)
        internal static int Rescues, LivenessNearestNavMesh;   // RC172b3
        internal static readonly Dictionary<string, int> HoldReasons = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, int> CombatReasons = new Dictionary<string, int>(StringComparer.Ordinal);   // RC172b2
        private static readonly NavMeshPath HandBackPath = new NavMeshPath();
        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        internal static bool Any => Runs.Count > 0;

        internal static void ResetRaid()
        {
            PatrolStopGuard.ResetRaid();   // RC173d
            Runs.Clear(); HoldReasons.Clear(); CombatReasons.Clear(); nextSummaryAt = 0f;
            Begun = Issues = StagingIssues = ChaseIssues = Releases = MoverStops = GuardRefused = PolicyHolds = RoutesEndedByHold = 0;
            LivenessKicks = LivenessTeleports = 0;
            HandBacks = HandBackStops = HandBacksFailed = CombatRoutes = CombatSpells = FollowerLeaks = AssignRefusals = OwnPathScopes = ColumnHandBackStops = 0;   // RC265: ColumnHandBackStops
            FightRouteScopes = FightRouteTakeovers = FightRouteCrossed = FightRouteFailed = 0;   // RC242
            FightRouteEnds = 0;   // RC244
            AfterFights = AfterFightsHeld = AfterFightsHeldLeaderAway = 0; AfterFightHeldSeconds = 0f; AfterFightEnds.Clear(); AfterFightLogics.Clear();   // RC244
            NearLeaderRoutes = NearLeaderRoutesFailed = 0;   // RC202
            IntendedStops = 0;   // RC203
            Rescues = LivenessNearestNavMesh = 0;   // RC172b3
            Medicals.Clear(); MedicalStaleHolds = 0;   // RC180
            OwnAiWaits = 0;   // RC181
            FightRetries = 0;   // RC240
            RouteRefusals = RouteRefusalSpells = RefusalFightEndRetries = RefusalLogicRetries = 0; RouteRefusalSeconds = 0f;   // RC250
            global::BotTraversal.CoreV2.Crowd.MakeWay.ResetRaid();   // RC250
            RouteLostReissues = RouteLostRecovered = RouteLostGiveBacks = 0; RouteLostKinds.Clear();   // RC252
            RouteReplacedSpells = RouteReplacedReissues = RouteReplacedGiveBacks = 0;   // RC256
            RouteEndKept = 0;   // RC268
            AfterFightChaseWants = AfterFightChases = 0; AfterFightChaseEnds.Clear();   // RC252
            BrainScopes = 0; BrainScopeQueries = 0; RefusalLogicRetriesHeld = 0; AnyOwnThinking = false;   // RC252
            AfterFightStillSeconds = 0f;   // RC246
            LinkShortcuts.ResetRaid();   // RC246
            FollowerDoors.ResetRaid();   // RC209
        }

        /// <summary>RC240: the Core v2 follower fights now or just did (FightTraversalPolicy.Fighting); false for any other bot.</summary>
        internal static bool Fighting(BotOwner bot, float now)
            => bot?.ProfileId != null && Runs.Count > 0 && Runs.TryGetValue(bot.ProfileId, out Run r) && FightTraversalPolicy.Fighting(r.Combat, now - r.CombatEndedAt);

        internal static int FightRetries;   // RC240: staging routes that failed in a fight (set aside, asked again after RetrySeconds)
        internal static int RouteRefusals, RouteRefusalSpells, RefusalFightEndRetries, RefusalLogicRetries;   // RC250
        internal static float RouteRefusalSeconds;   // RC250: seconds of the refusal spells that ended
        private static readonly NavMeshPath RefusalPath = new NavMeshPath();   // RC250
        internal static int RouteLostReissues, RouteLostRecovered, RouteLostGiveBacks;   // RC252
        internal static int RouteReplacedSpells, RouteReplacedReissues, RouteReplacedGiveBacks;   // RC256: the path led elsewhere (RouteReplacedPolicy)
        internal static int RouteEndKept;   // RC268: seconds a route was kept because its path ends at the target (the next waypoint was elsewhere)
        private static readonly Dictionary<string, int> RouteLostKinds = new Dictionary<string, int>(StringComparer.Ordinal);   // RC252: by the own logic
        internal static int AfterFightChaseWants, AfterFightChases;   // RC252
        private static readonly Dictionary<string, int> AfterFightChaseEnds = new Dictionary<string, int>(StringComparer.Ordinal);   // RC252
        internal static int BrainScopes;   // RC252: own thinking ticks of a follower whose own moves may cross links (OwnBrainScope)
        internal static long BrainScopeQueries;   // RC252: path queries made inside them
        internal static int RefusalLogicRetriesHeld;   // RC252: own-logic changes that came too soon after the last refused try
        internal static bool AnyOwnThinking;   // RC252: a follower's own thinking may see the links now (refreshed each tick)

        /// <summary>This Core v2 follower is driven here (its trail and BT route).</summary>
        internal static bool Tracks(BotOwner bot) => bot?.ProfileId != null && Runs.Count > 0 && Runs.ContainsKey(bot.ProfileId);

        /// <summary>A BT route holds this follower (a trail step's staging walk, or a chase over the links; RC172b2: or is being issued).</summary>
        internal static bool Holds(BotOwner bot) => bot?.ProfileId != null && Runs.Count > 0 && Runs.TryGetValue(bot.ProfileId, out Run r) && (r.Hold != null || r.Issuing);

        /// <summary>RC246: why BT holds off this follower now (healing, a PIT command, an API suppress), or null.</summary>
        internal static string PolicyHoldOf(BotOwner bot) => bot?.ProfileId != null && Runs.Count > 0 && Runs.TryGetValue(bot.ProfileId, out Run r) ? r.PolicyHold : null;

        /// <summary>
        /// PIT's follow paths and stops are refused: a BT route, or the agent holds the bot. RC172b2: not while the agent only
        /// watches a link on the bot's own route (a fight may still change its mind; the agent then lets the link go).
        /// </summary>
        internal static bool Guards(BotOwner bot)
            => Tracks(bot) && (Holds(bot) || MotionDriver.IsLeased(bot) || (AgentHost.IsBusy(bot) && !AgentHost.TracksOwnPath(bot)));

        /// <summary>
        /// RC172b2: the links are bound to this follower (AgentHost.VisibleAreas, the leak check): a BT route held or being
        /// issued, or its own moves in a fight / under a PIT command - never while its links cool after a leak.
        /// </summary>
        internal static bool LinksBound(BotOwner bot)
        {
            if (bot?.ProfileId == null || Runs.Count == 0 || !Runs.TryGetValue(bot.ProfileId, out Run r)) return false;
            float now = Time.time;
            // RC172b3: no cooling after a leak. The agent's own work (it watches or crosses a link of the bot's route) and a fight's path just after it stay bound
            return r.Hold != null || r.Issuing || r.OwnLinks || now < r.OwnLinksUntil || AgentHost.IsBusy(bot);
        }

        /// <summary>
        /// RC172b2: the link areas the follower's own GoToPoint may plan over (PitOwnPathScope): in a fight or under a PIT
        /// command, with no BT route; 0 otherwise (PIT's plain following never sees a link: the trail decides those).
        /// </summary>
        /// <summary>RC242: the follower's own moves may cross links now (a fight or a command, no BT route) - its own logic's route is read.</summary>
        internal static bool OwnRouteLinks(BotOwner bot)
            => bot?.ProfileId != null && Runs.Count > 0 && Runs.TryGetValue(bot.ProfileId, out Run r) && r.OwnLinks && r.Hold == null && !r.Issuing;

        internal static int FightRouteScopes, FightRouteTakeovers, FightRouteCrossed, FightRouteFailed, FightRouteEnds;   // RC242; RC244: ended before the crossing

        /// <summary>
        /// RC252: the follower whose own thinking (the game's brain agent) <paramref name="agent"/> is, when its own moves may
        /// cross links now; null otherwise (OwnBrainScope opens the link areas for the queries made while it thinks).
        /// </summary>
        internal static BotOwner OwnThinker(object agent)
        {
            if (!AnyOwnThinking || agent == null || Runs.Count == 0) return null;
            foreach (Run r in Runs.Values)
            {
                BotOwner b = r.Bot;
                if (b == null || !r.OwnLinks || r.Hold != null || r.Issuing) continue;
                object own;
                try { own = b.Brain?.Agent; } catch { continue; }
                if (ReferenceEquals(own, agent)) return b;
            }
            return null;
        }

        internal static int OwnPathAreas(BotOwner bot)
        {
            if (bot?.ProfileId == null || Runs.Count == 0 || !Runs.TryGetValue(bot.ProfileId, out Run r)) return 0;
            if (!r.OwnLinks || r.Hold != null || r.Issuing) return 0;
            return AgentHost.VisibleAreas(bot, false);
        }

        internal static void NoteRefused(BotOwner bot)
        {
            GuardRefused++;
            if (bot?.ProfileId != null && Runs.TryGetValue(bot.ProfileId, out Run r)) r.Refused++;
        }

        /// <summary>The Core v2 followers (AgentHost gives each one an agent).</summary>
        internal static void AddFollowers(List<BotOwner> into)
        {
            foreach (Run r in Runs.Values) if (r.Bot != null && !r.Bot.IsDead) into.Add(r.Bot);
        }

        internal static void Tick(List<BotOwner> followers, Player leader, float now)
        {
            try
            {
                FollowerOwnership.Tick(now);   // RC172b2: waiting owner events, an F12 change applied in the raid
                if (followers == null) return;
                bool leaderUp = LeaderPresence.Alive(leader);   // RC214: a leader that is down leads no trail
                bool on = CoreSelector.Scope != CoreScope.Off && FollowerOwnership.AnyV2 && leaderUp;
                Gone.Clear();
                AnyOwnThinking = false;   // RC252: set again below by each run whose own moves may cross links
                foreach (var kv in Runs)
                    if (!on || kv.Value.Bot == null || kv.Value.Bot.IsDead || !FollowerOwnership.IsV2(kv.Value.Bot)) Gone.Add(kv.Key);
                foreach (string id in Gone) if (Runs.TryGetValue(id, out Run g)) Drop(g.Bot, on ? "notOwned" : leader != null && !leaderUp ? "leaderDown" : "off");
                if (!on) return;
                for (int i = 0; i < followers.Count; i++)
                {
                    BotOwner bot = followers[i];
                    if (bot == null || bot.IsDead || string.IsNullOrEmpty(bot.ProfileId) || !FollowerOwnership.IsV2(bot)) continue;
                    if (!Runs.TryGetValue(bot.ProfileId, out Run r)) r = Begin(bot, now);
                    // design review 5 risk 4 (legacy work on a Core v2 follower handed it back): RC191, the legacy core no longer runs
                    TickRun(r, leader, now);
                    if (r.OwnLinks && r.Hold == null) AnyOwnThinking = true;   // RC252
                    FollowerDoors.Tick(bot, now);   // RC209: the open door at its hand stays open (EFT's door opener would close it)
                }
                global::BotTraversal.CoreV2.Crowd.MakeWay.Tick(followers, now);   // RC250: a teammate parked on a staging point another bot waits for
                Summary(now);
                TrailHost.Summary(now);   // RC172c4: the trail summary for PIT followers too (only the F12 test bots wrote it)
            }
            catch (Exception ex) { V2Log.Warning("[BT] Core v2 PIT followers: " + ex.Message); }
        }

        private static Run Begin(BotOwner bot, float now)
        {
            var r = new Run { Bot = bot, NextAt = now };
            Runs[bot.ProfileId] = r;
            TrailHost.Begin(bot);
            Begun++;
            V2Log.Event("v2.pit.begin", bot, new { trailNewest = LeaderCapture.NewestSequence, mode = FollowerOwnership.RaidMode.ToString() });
            return r;
        }

        /// <summary>RC173h: the follower was teleported (TeleportGuard): a staging / chase route it held from the old place is let go.</summary>
        internal static void NoteTeleported(BotOwner bot)
        {
            string id = bot?.ProfileId;
            if (id == null || !Runs.TryGetValue(id, out Run r) || r.Hold == null) return;
            Release(r, "teleported", Time.time, true);
        }

        /// <summary>The follower leaves Core v2's driving (owner change, death, Core v2 off): BT's route is given back.</summary>
        internal static void Drop(BotOwner bot, string why)
        {
            string id = bot?.ProfileId;
            if (id == null || !Runs.TryGetValue(id, out Run r)) return;
            Release(r, why, Time.time, true);   // RC172b2: the run ends now (no hand-back waits for a gone run)
            if (r.After != null) EndAfterFight(r, null, "gone", Time.time);   // RC244
            LinkShortcuts.End(bot, "gone", Time.time);   // RC246
            LinkShortcuts.Drop(bot);
            Runs.Remove(id);
            TrailHost.End(id);
        }

        internal static int OwnAiWaits;   // RC181

        /// <summary>RC181: an own-AI wait ends (the step taken, given up, held or released).</summary>
        private static void EndOwnAiWait(Run r, string how, float now)
        {
            if (!r.OwnAiWaiting) return;
            r.OwnAiWaiting = false;
            V2Log.Event("v2.pit.ownAiWait", r.Bot, new { phase = "end", how, seconds = Math.Round(now - r.PendingSince, 2), edgeId = r.Pending?.Id });
        }

        private static void BeginAfterFight(Run r, Player leader, float fightSeconds, float now)
        {
            if (r.After != null) EndAfterFight(r, leader, "fightAgain", now);
            float d = leader != null ? Vector3.Distance(r.Bot.Position, leader.Position) : 0f;
            r.After = new AfterFight
            {
                Since = now, NextSampleAt = now, FightSeconds = fightSeconds, BodyStart = r.Bot.Position, LastBody = r.Bot.Position,
                LeaderStart = leader != null ? leader.Position : r.Bot.Position, LeaderStartDistance = d, LeaderMaxDistance = d,
                FirstLogic = OwnLogic.Of(r.Bot)
            };
            AfterFights++;
        }

        /// <summary>RC244: the after-fight watch, sampled every half second (the active logic, the distance to the player).</summary>
        private static void TickAfterFight(Run r, Player leader, string hold, float now)
        {
            AfterFight a = r.After;
            if (now < a.NextSampleAt) return;
            a.NextSampleAt = now + FightTraversalPolicy.AfterFightSampleSeconds;
            string logic = OwnLogic.Of(r.Bot);
            bool known = logic != OwnLogicPolicy.Unknown, follows = logic == OwnLogicPolicy.Follow;
            if (!follows) { a.Logics.TryGetValue(logic, out float t); a.Logics[logic] = t + FightTraversalPolicy.AfterFightSampleSeconds; }
            if (leader != null) a.LeaderMaxDistance = Math.Max(a.LeaderMaxDistance, Vector3.Distance(r.Bot.Position, leader.Position));
            if (FightTraversalPolicy.StoodStill(Planar(r.Bot.Position, a.LastBody))) a.StillSeconds += FightTraversalPolicy.AfterFightSampleSeconds;   // RC246
            a.LastBody = r.Bot.Position;
            string end = FightTraversalPolicy.AfterFightEnd(now - a.Since, false, r.Combat != null, hold, known, follows,
                r.Hold != null || AgentHost.IsBusy(r.Bot), Planar(r.Bot.Position, a.BodyStart));
            if (end != null) { EndAfterFight(r, leader, end, now); return; }
            // RC252: the own logic stood while the player walked on: BT chases the follower to the player (AfterFightChasePolicy)
            if (!r.AfterChaseWanted && leader != null && AfterFightChasePolicy.Chases(now - a.Since,
                    FightTraversalPolicy.Fighting(r.Combat, now - r.CombatEndedAt), hold, r.Hold != null || AgentHost.IsBusy(r.Bot), follows,
                    a.StillSeconds, Planar(leader.Position, a.LeaderStart), Vector3.Distance(r.Bot.Position, leader.Position), MovingLeaderFollow.MovingFollowDistance))
            {
                r.AfterChaseWanted = true; r.NextAt = now; AfterFightChaseWants++;
                NoteAfterChase(r, leader, "want", now);
            }
        }

        /// <summary>RC252: an after-fight chase's phase (want, start, notIssued, end) with the watch's numbers.</summary>
        private static void NoteAfterChase(Run r, Player leader, string phase, float now)
        {
            AfterFight a = r.After;
            V2Log.Event("v2.pit.afterFightChase", r.Bot, new
            {
                phase, watch = a != null ? Math.Round(now - a.Since, 1) : -1.0, still = a != null ? Math.Round(a.StillSeconds, 1) : -1.0,
                leader = leader != null ? Math.Round(Vector3.Distance(r.Bot.Position, leader.Position), 1) : -1.0,
                leaderMoved = a != null && leader != null ? Math.Round(Planar(leader.Position, a.LeaderStart), 1) : -1.0,
                logic = OwnLogic.Of(r.Bot), btRoute = r.Hold, agent = AgentHost.StateOf(r.Bot)
            });
        }

        private static void EndAfterFight(Run r, Player leader, string end, float now)
        {
            AfterFight a = r.After;
            r.After = null;
            if (a == null) return;
            if (r.Hold == null) r.AfterChaseWanted = false;   // RC252: a chase not yet issued is not asked for past its watch
            float seconds = now - a.Since;
            float leaderMoved = leader != null ? Planar(leader.Position, a.LeaderStart) : 0f;
            bool held = seconds >= FightTraversalPolicy.AfterFightHeldSeconds;
            bool away = FightTraversalPolicy.HeldWhileLeaderLeft(seconds, leaderMoved, a.LeaderMaxDistance, MovingLeaderFollow.MovingFollowDistance);
            AfterFightEnds.TryGetValue(end, out int n); AfterFightEnds[end] = n + 1;
            if (held) AfterFightsHeld++;
            if (away)
            {
                AfterFightsHeldLeaderAway++; AfterFightHeldSeconds += seconds; AfterFightStillSeconds += a.StillSeconds;   // RC246
                foreach (var kv in a.Logics) { AfterFightLogics.TryGetValue(kv.Key, out float t); AfterFightLogics[kv.Key] = t + kv.Value; }
            }
            V2Log.Event("v2.pit.afterFight", r.Bot, new
            {
                end, seconds = Math.Round(seconds, 2), fightSeconds = Math.Round(a.FightSeconds, 1), held, leaderAway = away,
                leaderMoved = Math.Round(leaderMoved, 1), leaderStart = Math.Round(a.LeaderStartDistance, 1), leaderMax = Math.Round(a.LeaderMaxDistance, 1),
                bodyMoved = Math.Round(Planar(r.Bot.Position, a.BodyStart), 1), stillSeconds = Math.Round(a.StillSeconds, 1), firstLogic = a.FirstLogic, logics = a.Logics,   // RC246 stillSeconds
                btRoute = r.Hold, agent = AgentHost.StateOf(r.Bot)
            });
        }

        private static void TickRun(Run r, Player leader, float now)
        {
            BotOwner bot = r.Bot;
            bool busy = AgentHost.IsBusy(bot);
            PitFollowerState st = Read(bot);
            // RC173k: TraversalApi.Suppress holds the follower like a PIT command (no BT route; a crossing under way is finished)
            string hold = PitFollowerPolicy.ApiHold(global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId), AgentHost.HoldsBody(bot)) ?? PitFollowerPolicy.HoldReason(st, busy);
            string combat = PitFollowerPolicy.CombatReason(st);
            r.OwnLinks = PitFollowerPolicy.OwnPathLinks(st);   // RC172b2
            if (r.OwnLinks) r.OwnLinksUntil = now + OwnLinksGraceSeconds;
            else if (!PitFollowerPolicy.KeepsOwnLinkGrace(hold, r.OwnLinks)) r.OwnLinksUntil = 0f;   // RC179
            if (combat != r.Combat)
            {
                // RC172b2: a fight is not a hold; it is logged (the trail and the crossings go on)
                if (combat != null && r.Combat == null)
                {
                    CombatSpells++;
                    CombatReasons.TryGetValue(combat, out int c); CombatReasons[combat] = c + 1;
                }
                V2Log.Event("v2.pit.combat", bot, new
                {
                    reason = combat ?? r.Combat, phase = combat != null ? (r.Combat != null ? "change" : "start") : "end",
                    seconds = r.Combat != null ? Math.Round(now - r.CombatSince, 1) : 0.0,
                    btRoute = r.Hold, agent = AgentHost.StateOf(bot), ownLinks = r.OwnLinks
                });
                float fightSeconds = now - r.CombatSince;   // RC246: read before the start time is reset (RC244 logged 0.0)
                if (combat == null || r.Combat == null) r.CombatSince = now;
                if (combat == null) r.CombatEndedAt = now;   // RC240
                if (combat == null && RouteRefusalPolicy.RetryNow(r.RefusedSince >= 0f, true, false)) { r.NextAt = now; RefusalFightEndRetries++; }   // RC250: at once
                if (combat == null && r.Combat != null) BeginAfterFight(r, leader, fightSeconds, now);   // RC244
                r.Combat = combat;
            }
            if (r.After != null) TickAfterFight(r, leader, hold, now);   // RC244
            if (r.RefusedSince >= 0f && now < r.NextAt)
            {
                // RC250: the own logic that refused the route changed: the route is asked again at once
                string logic = OwnLogic.Of(bot);
                bool changed = !string.Equals(logic, r.RefusedLogic, StringComparison.Ordinal);
                // RC252: not sooner than RouteRefusalPolicy.MinLogicRetrySeconds after the last try (the own logic flickers)
                if (RouteRefusalPolicy.RetryNow(true, false, changed, now - r.LastRefusalTryAt)) { r.NextAt = now; r.RefusedLogic = logic; RefusalLogicRetries++; }
                else if (changed && !string.Equals(logic, r.HeldLogicNote, StringComparison.Ordinal)) { r.HeldLogicNote = logic; RefusalLogicRetriesHeld++; }
            }
            if (hold != r.PolicyHold)
            {
                if (hold != null)
                {
                    PolicyHolds++;
                    HoldReasons.TryGetValue(Head(hold), out int n); HoldReasons[Head(hold)] = n + 1;
                }
                V2Log.Event("v2.pit.hold", bot, new
                {
                    reason = hold ?? r.PolicyHold, phase = hold != null ? "start" : "end",
                    seconds = r.PolicyHold != null ? Math.Round(now - r.PolicySince, 1) : 0.0,
                    btRoute = r.Hold, agent = AgentHost.StateOf(bot)
                });
                r.PolicyHold = hold; r.PolicySince = now;
            }
            // RC172b3: after a leak, once the agent lets the body go: back onto the nearest NavMesh if it left it, then on
            if (r.RescuePending != null && !AgentHost.HoldsBody(bot)) Rescue(r, now);
            // RC172b2: BT's route ended while the agent held the bot: the mover is given back now
            if (r.HandBackPending != null && !busy && r.Hold == null) ApplyHandBack(r, r.HandBackPending, now);
            if (PitFollowerPolicy.EndsRoute(hold))
            {
                // no new BT route; a corridor in progress is finished by the agent (FinishOnly), the rest is PIT's.
                // RC172b2: only a trail step is ended - a crossing on the bot's own route (a PIT command's walk) goes on.
                // RC179: a hold that lets no own moves cross links (healing) ends the agent's other work too (a committed crossing finishes).
                if (r.Hold != null) { RoutesEndedByHold++; Release(r, "hold:" + hold, now); }
                if (busy && PitFollowerPolicy.HoldEndsAgentWork(hold, r.OwnLinks, AgentHost.OnTrailStep(bot))) AgentHost.EndFor(bot, "pitHold:" + hold);
                EndOwnAiWait(r, "hold:" + hold, now);
                r.Pending = null; r.PendingTries = 0;
                return;
            }
            // RC252: BT's held route thrown away by someone else's stop (RouteLostPolicy): issued again, or given back
            if (r.Hold != null && TickRouteLost(r, now)) return;
            else if (r.Hold == null) { r.LostSince = -1f; r.LostReissued = false; }
            // RC256: the owed step measured again on the way to its staging point (StepRecheckPolicy): skipped, never counted
            if (r.Hold == "staging" && leader != null && AgentHost.TrailStepAhead(bot, out int stepEdge, out float toStaging))
            {
                string skipped = TrailHost.RecheckActive(bot, leader, stepEdge, toStaging, r.Combat != null, now);
                if (skipped != null)
                {
                    AgentHost.EndFor(bot, skipped);
                    Release(r, skipped, now, true);
                    r.Pending = null; r.PendingTries = 0;
                    r.NextAt = now;
                    return;
                }
            }
            if (r.Pending != null && !busy)
            {
                if (AgentHost.AssignTrail(bot, r.Pending, now)) { EndOwnAiWait(r, "taken", now); r.Pending = null; r.PendingTries = 0; }
                else if (PitFollowerPolicy.RefusalWaits(AgentHost.AssignRefusalOf(bot), now - r.PendingSince, FightTraversalPolicy.RefusalWaitSeconds(FightTraversalPolicy.Fighting(r.Combat, now - r.CombatEndedAt))))   // RC240: longer in a fight
                {
                    // RC181: the own AI still drives (a heal just over): the step stays owed, nothing is decided meanwhile
                    if (!r.OwnAiWaiting)
                    {
                        r.OwnAiWaiting = true; OwnAiWaits++;
                        V2Log.Event("v2.pit.ownAiWait", bot, new { phase = "start", edgeId = r.Pending.Id, kind = r.Pending.Kind.ToString(), logic = OwnLogic.Of(bot), owedFor = Math.Round(now - r.PendingSince, 2) });
                    }
                    return;
                }
                else if (++r.PendingTries >= PendingAssignTries)
                {
                    // RC172b2: an agent that will not take the step (finishing, cooling) - the step is given up, not left owed
                    AssignRefusals++;
                    EndOwnAiWait(r, "givenUp", now);
                    TrailHost.NoteFailed(bot, r.Pending.Id, "agentRefused", false, now);
                    r.Pending = null; r.PendingTries = 0;
                    Release(r, "agentRefused", now);
                }
                busy = AgentHost.IsBusy(bot);
            }
            if (busy) return;
            // the agent took the step at once (Approach): idle again without asking for the next one, it is over
            if (r.Pending == null)
            {
                if (r.Hold == "staging" && now - r.HoldSince > StagingIdleSeconds) Release(r, "agentIdle", now);
                else if (r.Hold == "chase" && now - r.HoldSince > ChaseHoldSeconds) Release(r, "chaseDone", now);
            }
            if (now < r.NextAt) return;
            r.NextAt = now + TrailPolicy.DecisionInterval(UnityEngine.Random.value);
            Decide(r, leader, now, false);
        }

        /// <summary>RC172b: the trail's order for a Core v2 PIT follower; true when BT routes it.</summary>
        private static bool Decide(Run r, Player leader, float now, bool fromAgent)
        {
            if (leader == null) return false;
            BotOwner bot = r.Bot;
            TrailOrder order = TrailHost.Decide(bot, leader, now, fromAgent);
            if (order.Kind != TrailOrderKind.Staging) EndRefusal(r, "orderChanged", now);   // RC250
            switch (order.Kind)
            {
                case TrailOrderKind.Staging:
                {
                    string error, status;
                    r.Issuing = true;   // RC172b2: bound before the route is set (the leak check runs inside GoToPoint)
                    try { error = Issue(bot, order.Target, 0, out status); }
                    finally { r.Issuing = false; }
                    if (error == null && status == NavMeshPathStatus.PathPartial.ToString()) error = "partial";
                    // RC250: turned down while the plain NavMesh joins the body and the staging point: the own logic refused it
                    if (error == "pathInvalid" && RouteRefusalPolicy.Refused(true, PlainJoins(bot.Position, order.Target))) error = RouteRefusalPolicy.Reason;
                    if (error != null)
                    {
                        TrailHost.NoteFailed(bot, order.Edge.Id, "stagingRoute:" + error, false, now);   // RC240: set aside, not counted, in a fight; RC250: a refusal always
                        Release(r, "stagingRoute:" + error, now, fromAgent);
                        if (error == RouteRefusalPolicy.Reason) NoteRefused(r, order.Edge, now);   // RC250: backs off, no 2 s retry
                        else if (FightTraversalPolicy.Fighting(r.Combat, now - r.CombatEndedAt))
                        {
                            // RC240: the fight moves the body; the step stays owed and is asked again a little later
                            FightRetries++;
                            r.NextAt = Math.Max(r.NextAt, now + FightTraversalPolicy.RetrySeconds);
                        }
                        return false;
                    }
                    EndRefusal(r, "accepted", now);   // RC250
                    Hold(r, "staging", order.Target, now);
                    StagingIssues++;
                    r.PendingTries = 0;
                    if (fromAgent || !AgentHost.AssignTrail(bot, order.Edge, now)) { r.Pending = order.Edge; r.PendingSince = now; }   // RC181: since when it is owed
                    return true;
                }
                case TrailOrderKind.Leader:
                {
                    // the plain way to the player is PIT's own follow; a chase (the owed step unusable, RC172b2: or the plain
                    // NavMesh does not reach the player) goes over the links
                    // RC246: a link shortcut is this chase too; one that no longer saves enough is ended (never kept as a plain chase)
                    bool shortcut = string.Equals(order.Reason, LinkShortcutPolicy.Reason, StringComparison.Ordinal);
                    if (!shortcut && LinkShortcuts.Active(bot) && r.Hold == "chase") { Release(r, "shortcut:" + (LinkShortcuts.LastRefusalOf(bot) ?? order.Reason ?? "ended"), now, fromAgent); return false; }
                    // RC252: an after-fight chase (AfterFightChasePolicy) - the own logic stood while the player walked on
                    bool afterChase = r.AfterChaseWanted && !shortcut && r.Hold == null;
                    bool chase = string.Equals(order.Reason, "chase", StringComparison.Ordinal) || string.Equals(order.Reason, "plainPartial", StringComparison.Ordinal) || shortcut || r.Hold == "chase" || afterChase;
                    r.AfterChaseWanted = false;
                    if (!chase) { Release(r, order.Reason ?? "leader", now, fromAgent); return false; }
                    // RC172b3: no "chase:linksCooling" - a leak never takes the links away
                    string error = null, status = null;
                    int areas;
                    // RC172b2 (raid 20261117-150620): the route is bound to the follower while it is issued - its hold was set
                    // after the GoToPoint, so its own chase counted as a leak and turned the links off for the raid
                    r.Issuing = true;
                    try
                    {
                        areas = AgentHost.VisibleAreas(bot, false);
                        if (areas != 0 || afterChase) error = Issue(bot, order.Target, areas, out status);   // RC252: an after-fight chase goes on the plain NavMesh too
                    }
                    finally { r.Issuing = false; }
                    if (areas == 0 && !afterChase) { Release(r, "chase:noLinks", now, fromAgent); return false; }
                    if (error != null) { if (afterChase) NoteAfterChase(r, leader, "notIssued:" + error, now); Release(r, "chase:" + error, now, fromAgent); return false; }
                    if (afterChase) { AfterFightChases++; r.AfterChaseActive = true; NoteAfterChase(r, leader, "start", now); }
                    if (r.Hold != "chase") { Hold(r, "chase", order.Target, now); ChaseIssues++; }
                    else { r.Target = order.Target; r.Issues++; Issues++; }
                    return true;
                }
                default:
                    // RC241: a step held in a fight keeps whatever the follower does now (its own fight); nothing is handed back
                    if (string.Equals(order.Reason, FightTraversalPolicy.HoldReason, StringComparison.Ordinal)) return false;
                    Release(r, order.Reason ?? order.Kind.ToString(), now, fromAgent);
                    return false;
            }
        }

        private static void Hold(Run r, string kind, Vector3 target, float now)
        {
            r.Hold = kind; r.HoldSince = now; r.Target = target;
            r.Issues++; Issues++;
            r.HandBackPending = null;   // RC172b2: a new BT route replaces a hand-back that was waiting
            if (r.Combat != null) CombatRoutes++;
            V2Log.Event("v2.pit.route", r.Bot, new
            {
                kind, target = V(target), distance = Math.Round(Vector3.Distance(r.Bot.Position, target), 1), combat = r.Combat
            });
        }

        /// <summary>
        /// BT's route ends: PIT follows again. RC172b2: the mover is given a fresh plain route or stopped
        /// (<see cref="ApplyHandBack"/>) - at once when <paramref name="immediate"/> (the agent asks for its next target) or
        /// the agent is idle, else once the agent lets the bot go; <paramref name="defer"/>: always on a later tick (inside
        /// a mover call).
        /// </summary>
        private static void Release(Run r, string why, float now, bool immediate = false, bool defer = false)
        {
            if (r != null) LinkShortcuts.End(r.Bot, why, now);   // RC246: a shortcut ends with its route (also one that was never issued)
            if (r == null || r.Hold == null) return;
            string kind = r.Hold;
            if (r.AfterChaseActive)
            {
                // RC252: an after-fight chase ends with its route
                r.AfterChaseActive = false;
                AfterFightChaseEnds.TryGetValue(why ?? "?", out int ce); AfterFightChaseEnds[why ?? "?"] = ce + 1;
                NoteAfterChase(r, null, "end:" + why, now);
            }
            EndOwnAiWait(r, "released:" + why, now);
            r.Hold = null; r.Pending = null; r.PendingTries = 0;
            r.Releases++; Releases++;
            bool later = defer || !immediate && AgentHost.IsBusy(r.Bot);
            V2Log.Event("v2.pit.release", r.Bot, new
            {
                kind, why, held = Math.Round(now - r.HoldSince, 1), handBack = later ? "pending" : "now", refused = r.Refused
            });
            if (later) r.HandBackPending = why;
            else ApplyHandBack(r, why, now);
        }

        /// <summary>
        /// RC172b2: the mover after BT's route (PitFollowerPolicy.AfterRoute): nothing (teleported, dead), stopped, or a plain
        /// route to 2.5 m short of the player - BotMover never keeps BT's old target (the bot walked back into the van).
        /// </summary>
        private static void ApplyHandBack(Run r, string why, float now)
        {
            r.HandBackPending = null;
            r.LastHandBackAt = now;
            BotOwner bot = r.Bot;
            if (bot == null || bot.IsDead) return;
            Player leader = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
            float planar = leader != null ? Planar(bot.Position, leader.Position) : float.PositiveInfinity;
            float leaderSpeed = MovingLeaderFollow.LeaderSpeed;   // RC202
            HandBackMode mode = PitFollowerPolicy.AfterRoute(why, planar, r.Combat != null, leaderSpeed);
            // RC265: a follower waiting behind a teammate in a narrow way is not routed on toward the player through it
            if (mode == HandBackMode.Route && global::BotTraversal.CoreV2.Crowd.ColumnHold.IsHeld(bot)) { mode = HandBackMode.Stop; ColumnHandBackStops++; }
            bool nearRoute = mode == HandBackMode.Route && PitFollowerPolicy.AfterRoute(why, planar, r.Combat != null) == HandBackMode.Stop;   // RC202
            string status = null;
            if (mode == HandBackMode.Route && !HandBackRoute(r, leader, out status))
            {
                mode = HandBackMode.Stop; HandBacksFailed++;
                if (nearRoute) NearLeaderRoutesFailed++;   // RC202
            }
            else if (nearRoute) NearLeaderRoutes++;   // RC202
            if (mode == HandBackMode.Stop)
            {
                try { using (TestBotMotionGuard.Issue()) bot.Mover?.Stop(); MoverStops++; HandBackStops++; } catch { status = "stopException"; }
            }
            else if (mode == HandBackMode.Route) HandBacks++;
            bool intendedStop = r.Combat == null && PitFollowerPolicy.IntendedStop(why, mode, leaderSpeed);   // RC203
            r.IntendedStopAt = intendedStop ? now : -1f;
            if (intendedStop) IntendedStops++;
            V2Log.Event("v2.pit.handback", bot, new
            {
                why, mode = mode.ToString(), leader = Math.Round(planar, 1), status, combat = r.Combat, agent = AgentHost.StateOf(bot),
                leaderSpeed = Math.Round(leaderSpeed, 2), nearRoute,   // RC202
                intendedStop   // RC203
            });
        }

        private static bool HandBackRoute(Run r, Player leader, out string status)
        {
            status = null;
            if (leader == null) { status = "noLeader"; return false; }
            try
            {
                BotOwner bot = r.Bot;
                if (!NavMesh.SamplePosition(bot.Position, out NavMeshHit a, 1.5f, PlainAreas) || !NavMesh.SamplePosition(leader.Position, out NavMeshHit b, 2.5f, PlainAreas))
                { status = "offNavMesh"; return false; }
                using (NavQueryObserver.Scope(0))
                    if (!NavMesh.CalculatePath(a.position, b.position, PlainAreas, HandBackPath)) { status = "noPath"; return false; }
                if (HandBackPath.status != NavMeshPathStatus.PathComplete) { status = HandBackPath.status.ToString(); return false; }
                Vector3[] c = HandBackPath.corners;
                var corners = new List<V3>(c.Length);
                for (int i = 0; i < c.Length; i++) corners.Add(new V3(c[i].x, c[i].y, c[i].z));
                V3? t = TrailPolicy.PointBeforeEnd(corners, PitFollowerPolicy.HandBackShortOfLeaderMetres);
                if (!t.HasValue) { status = "noCorners"; return false; }
                Vector3 target = PrivateLinkPublisher.U(t.Value);
                if (Planar(bot.Position, target) < 1f) { status = "atTarget"; return false; }
                string error;
                r.Issuing = true;
                try { error = Issue(bot, target, 0, out status); }
                finally { r.Issuing = false; }
                if (error != null) { status = error; return false; }
                return true;
            }
            catch (Exception ex) { status = "exception:" + ex.GetType().Name; return false; }
        }

        /// <summary>
        /// The agent asks for the next target after a crossing: the trail's next step, else PIT follows (RC172b2: from a fresh
        /// route, never BT's old one). A crossing on the bot's own route with no BT route behind it (a fight) is not ours:
        /// false, the agent re-issues the bot's own destination.
        /// </summary>
        /// <summary>RC203: this bot's last hand-back was an intended stop beside a standing player, within the window.</summary>
        internal static bool StoppedBesideStillLeader(BotOwner bot, float now)
            => bot?.ProfileId != null && Runs.TryGetValue(bot.ProfileId, out Run r) && PitFollowerPolicy.WithinIntendedStop(r.IntendedStopAt, now);

        internal static bool Reissue(BotOwner bot, bool planned)
        {
            if (bot?.ProfileId == null || !Runs.TryGetValue(bot.ProfileId, out Run r)) return false;
            if (!planned && r.Hold == null && r.HandBackPending == null) return false;
            Player leader = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
            float now = Time.time;
            if (r.PolicyHold == null && Decide(r, leader, now, true)) return true;
            if (r.Hold != null) Release(r, "rejoin", now, true);
            else if (r.HandBackPending != null) ApplyHandBack(r, r.HandBackPending, now);
            else if (r.LastHandBackAt != now) ApplyHandBack(r, "rejoin", now);
            r.NextAt = Mathf.Min(r.NextAt, now + 0.5f);
            return true;
        }

        /// <summary>
        /// RC172b2: a path with links this follower may not use reached its mover. BT's route ends and the mover gets a plain
        /// route on the next tick (this runs inside the mover's SetCurPath). RC172b3: no cooldown and no limit - the problem is
        /// logged, the body is put back on the nearest NavMesh if it left it (Rescue), and the links stay bound: the trail and
        /// the agent go on at once (raid 20261117-202849, the user: record the problem, teleport to the nearest NavMesh and
        /// keep following the player through the links).
        /// </summary>
        internal static void NoteLeak(BotOwner bot, string reason)
        {
            if (bot?.ProfileId == null || !Runs.TryGetValue(bot.ProfileId, out Run r)) return;
            float now = Time.time;
            FollowerLeaks++;
            r.Leaks++;
            r.RescuePending = reason ?? "leak";
            V2Log.Event("v2.pit.leak", bot, new
            {
                reason, action = "rescueAndContinue", coolSeconds = 0, btRoute = r.Hold, issuing = r.Issuing, ownLinks = r.OwnLinks, combat = r.Combat,
                agent = AgentHost.StateOf(bot), leaks = FollowerLeaks, followerLeaks = r.Leaks
            });
            if (r.Hold != null) Release(r, "leak", now, false, true);
            else r.HandBackPending = "leak";
        }

        /// <summary>
        /// RC172b3: the nearest-NavMesh check after a leak. A body off the plain NavMesh (on a link, stuck in geometry) is
        /// teleported to the nearest plain NavMesh point within PitFollowerPolicy.RescueSearchMetres; a body on it stays.
        /// Either way the follower goes on with the trail and the links (no cooldown).
        /// </summary>
        private static void Rescue(Run r, float now)
        {
            string why = r.RescuePending;
            r.RescuePending = null;
            BotOwner bot = r.Bot;
            if (bot == null || bot.IsDead || bot.GetPlayer == null) return;
            Vector3 from = bot.Position;
            bool sampled = false;
            Vector3 spot = from;
            try
            {
                if (NavMesh.SamplePosition(from, out NavMeshHit hit, PitFollowerPolicy.RescueSearchMetres, PlainAreas)) { sampled = true; spot = hit.position; }
            }
            catch { sampled = false; }
            float gap = sampled ? Planar(from, spot) : float.NaN, dy = sampled ? Mathf.Abs(from.y - spot.y) : float.NaN;
            string action = PitFollowerPolicy.Rescue(sampled, gap, dy);
            string outcome = action;
            if (action == PitFollowerPolicy.RescueTeleport)
                outcome = TeleportTo(bot, spot, ref Rescues);
            V2Log.Event("v2.pit.rescue", bot, new
            {
                reason = why, action, outcome, from = V(from), to = sampled ? V(spot) : null,
                gap = sampled ? Math.Round(gap, 2) : -1, dy = sampled ? Math.Round(dy, 2) : -1, agent = AgentHost.StateOf(bot), btRoute = r.Hold
            });
        }

        /// <summary>RC172b3: the follower's teleport (PIT's grace first, then BotMover; the motion guard lets it through).</summary>
        private static string TeleportTo(BotOwner bot, Vector3 spot, ref int counter)
        {
            try
            {
                if (PitFollowers.TeleportStabilizing(bot)) return "teleportActive";
                if (bot.Mover == null) return "noMover";
                using (TestBotMotionGuard.Issue())
                {
                    bot.Mover.Stop();
                    PitFollowers.BeginTeleportGrace(bot, spot);
                    bot.Mover.Teleport(spot);
                }
                counter++;
                return "teleported";
            }
            catch (Exception ex) { return "exception:" + ex.GetType().Name; }
        }

        /// <summary>
        /// RC252: BT's held route (a staging walk or a chase) was thrown away - the mover has no path and the body stands -
        /// while nobody else is meant to drive it (RouteLostPolicy): issued again, at most twice in the window, then given back
        /// to the own logic (the step stays owed, asked again later). True when the route was given back (the tick ends).
        /// </summary>
        private static bool TickRouteLost(Run r, float now)
        {
            BotOwner bot = r.Bot;
            bool hasPath = false, moving = false, endKnown = false;
            Vector3 destination = Vector3.zero, waypoint = Vector3.zero;
            try
            {
                hasPath = bot.Mover != null && bot.Mover.HasPathAndNoComplete; moving = bot.Mover != null && bot.Mover.IsMoving;
                if (hasPath)
                {
                    waypoint = bot.Mover.RealDestPoint;   // RC256: where the mover walks to now (RC268: its next waypoint)
                    // RC268: where the mover's path ends (RouteReplacedPolicy.JudgedDistance)
                    var pc = bot.Mover.ActualPathController;
                    object end = pc != null && pc.HavePath ? (object)pc.TargetPoint : null;
                    if (end is Vector3 ev && !float.IsNaN(ev.x) && !float.IsInfinity(ev.x)) { destination = ev; endKnown = true; }
                    else destination = waypoint;
                }
            }
            catch { hasPath = false; }
            bool agentDrives = AgentHost.HoldsBody(bot) || MotionDriver.IsLeased(bot) || AgentHost.Waits(bot);
            bool waited = r.OwnAiWaiting || r.Issuing || r.PolicyHold != null;
            float distance = Planar(bot.Position, r.Target);
            bool lost = RouteLostPolicy.Lost(true, hasPath, moving, agentDrives, waited, distance);
            // RC256: or the path leads somewhere else after a fight, while the own logic only follows (RouteReplacedPolicy)
            // the destination right after BT's own issue (outside a fight) is BT's too: a partial path ends short of the target
            if (hasPath && r.Combat == null && r.DestIssues != r.Issues) { r.IssuedDest = destination; r.DestIssues = r.Issues; }
            float waypointToTarget = hasPath ? Planar(waypoint, r.Target) : float.NaN;
            float destinationToTarget = hasPath ? RouteReplacedPolicy.JudgedDistance(endKnown, Planar(destination, r.Target), waypointToTarget) : float.NaN;
            if (hasPath && r.DestIssues == r.Issues) destinationToTarget = Math.Min(destinationToTarget, Planar(destination, r.IssuedDest));
            // RC268: the waypoint alone would have called the route replaced, the path's end is Bot Traversal's target
            if (hasPath && endKnown && r.Combat == null && waypointToTarget > RouteReplacedPolicy.ReplacedMetres && destinationToTarget <= RouteReplacedPolicy.ReplacedMetres &&
                now >= r.PathEndKeptAt) { RouteEndKept++; r.PathEndKeptAt = now + 1f; }
            string logic = null;
            bool replaced = false;
            if (!lost && hasPath && r.Combat == null && destinationToTarget > RouteReplacedPolicy.ReplacedMetres)
            {
                logic = OwnLogic.Of(bot);   // asked only when the path leads elsewhere
                replaced = RouteReplacedPolicy.Replaced(true, hasPath, destinationToTarget, distance, agentDrives, waited, r.Combat != null, !OwnLogicPolicy.OwnAi(logic));
            }
            string cause = lost ? RouteLostPolicy.Reason : replaced ? RouteReplacedPolicy.Cause : null;
            if (cause == null)
            {
                if (r.LostReissued && hasPath) RouteLostRecovered++;
                if (hasPath || moving) r.LostReissued = false;
                r.LostSince = -1f; r.LostCause = null;
                return false;
            }
            if (r.LostSince < 0f || !string.Equals(r.LostCause, cause, StringComparison.Ordinal)) { r.LostSince = now; r.LostCause = cause; }
            int inWindow = RouteLostPolicy.InWindow(r.LostReissues, now - r.LostWindowStart);
            if (inWindow == 0) r.LostReissues = 0;
            float lostFor = now - r.LostSince;
            string act = replaced ? RouteReplacedPolicy.Act(lostFor, inWindow) : RouteLostPolicy.Act(lostFor, inWindow);
            if (act == null) return false;
            string kind = r.Hold, error = null, status = null;
            if (logic == null) logic = OwnLogic.Of(bot);
            RouteLostKinds.TryGetValue(logic ?? "?", out int lk); RouteLostKinds[logic ?? "?"] = lk + 1;
            if (replaced) RouteReplacedSpells++;   // RC256
            object movedTo = replaced ? V(destination) : null;
            if (act == RouteLostPolicy.Reissue)
            {
                if (r.LostReissues == 0) r.LostWindowStart = now;
                r.LostReissues++; RouteLostReissues++;
                if (replaced) RouteReplacedReissues++;   // RC256
                int areas = kind == "chase" ? AgentHost.VisibleAreas(bot, false) : 0;
                r.Issuing = true;
                try { error = Issue(bot, r.Target, areas, out status); }
                finally { r.Issuing = false; }
                V2Log.Event("v2.pit.routeLost", bot, new
                {
                    phase = RouteLostPolicy.Reissue, cause, kind, seconds = Math.Round(lostFor, 2), distance = Math.Round(distance, 1), reissues = r.LostReissues,
                    logic, agent = AgentHost.StateOf(bot), status, error, combat = r.Combat,
                    moverTo = movedTo, moverOff = replaced ? Math.Round(destinationToTarget, 1) : (double?)null   // RC256
                });
                r.LostSince = -1f; r.LostCause = null;
                r.DestIssues = -1;   // RC256: the destination of this issue is read again on the next tick
                r.LostReissued = error == null;
                if (error == null) return false;
            }
            RouteLostGiveBacks++;
            if (replaced) RouteReplacedGiveBacks++;   // RC256
            V2Log.Event("v2.pit.routeLost", bot, new
            {
                phase = RouteLostPolicy.GiveBack, cause, kind, seconds = Math.Round(lostFor, 2), distance = Math.Round(distance, 1), reissues = r.LostReissues,
                logic, agent = AgentHost.StateOf(bot), error, combat = r.Combat, waitSeconds = RouteLostPolicy.GiveBackWaitSeconds,
                moverTo = movedTo   // RC256
            });
            if (AgentHost.OnTrailStep(bot)) AgentHost.EndFor(bot, RouteLostPolicy.Reason);   // the agent's result: released:routeLost (set aside)
            Release(r, RouteLostPolicy.Reason, now, true);
            r.NextAt = Math.Max(r.NextAt, now + RouteLostPolicy.GiveBackWaitSeconds);
            r.LostSince = -1f; r.LostReissues = 0; r.LostReissued = false;
            return true;
        }

        /// <summary>
        /// RC250: a staging route the own logic refused (RouteRefusalPolicy): counted, logged at the spell's start, and the
        /// next try backed off (2, 4, 8 s).
        /// </summary>
        private static void NoteRefused(Run r, TraversalEdge e, float now)
        {
            r.Refusals++; RouteRefusals++;
            r.LastRefusalTryAt = now;   // RC252
            if (r.RefusedSince < 0f)
            {
                r.RefusedSince = now; RouteRefusalSpells++;
                r.RefusedLogic = OwnLogic.Of(r.Bot);
                V2Log.Event("v2.pit.routeRefused", r.Bot, new
                {
                    phase = "start", edgeId = e?.Id, kind = e?.Kind.ToString(), logic = r.RefusedLogic, combat = r.Combat,
                    distance = e != null ? Math.Round(Vector3.Distance(r.Bot.Position, PrivateLinkPublisher.U(e.StagingIn)), 1) : -1.0
                });
            }
            r.NextAt = Math.Max(r.NextAt, now + RouteRefusalPolicy.Backoff(r.Refusals));
        }

        /// <summary>RC250: a refusal spell ends (the route was taken, or the trail asks something else).</summary>
        private static void EndRefusal(Run r, string how, float now)
        {
            if (r.RefusedSince < 0f) return;
            RouteRefusalSeconds += now - r.RefusedSince;
            V2Log.Event("v2.pit.routeRefused", r.Bot, new { phase = "end", how, refusals = r.Refusals, seconds = Math.Round(now - r.RefusedSince, 1), logic = r.RefusedLogic, combat = r.Combat });
            r.RefusedSince = -1f; r.Refusals = 0; r.RefusedLogic = null;
        }

        /// <summary>RC250: the plain NavMesh joins the two points (a route the game turned down was then refused, not missing).</summary>
        private static bool PlainJoins(Vector3 from, Vector3 to)
        {
            try
            {
                if (!NavMesh.SamplePosition(from, out NavMeshHit a, 1f, PlainAreas) || !NavMesh.SamplePosition(to, out NavMeshHit b, 1f, PlainAreas)) return false;
                return NavMesh.CalculatePath(a.position, b.position, PlainAreas, RefusalPath) && RefusalPath.status == NavMeshPathStatus.PathComplete;
            }
            catch { return false; }
        }

        private static string Issue(BotOwner bot, Vector3 target, int areas, out string status)
        {
            status = null;
            try
            {
                // RC250: mustHaveWay off - a route the game cannot find returns invalid and never teleports the body to a cover point
                using (TestBotMotionGuard.Issue())
                using (NavQueryObserver.Scope(areas))
                    status = bot.GoToPoint(target, true, -1f, false, false, true, false, true).ToString();   // PIT 1.1.2 follows with GoToPoint too
                return status == NavMeshPathStatus.PathInvalid.ToString() ? "pathInvalid" : null;
            }
            catch (Exception e) { return "issueException:" + e.GetType().Name; }
        }

        private static PitFollowerState Read(BotOwner bot)
        {
            var s = new PitFollowerState();
            try
            {
                Player p = bot.GetPlayer;
                s.Alive = !bot.IsDead && p != null && p.HealthController != null && p.HealthController.IsAlive;
                s.Enemy = bot.Memory != null && bot.Memory.HaveEnemy;
                s.UnderFire = bot.Memory != null && bot.Memory.IsUnderFire;
                var g = bot.WeaponManager?.Grenades;
                s.Grenade = g != null && (g.ThrowindNow || g.ReadyToThrow);
                s.SurvivalThreat = PitEnvironment.TryGetImmediateSurvivalThreat(bot, out _);
                s.Medical = MedicalHolds(bot, PitMedical.IsUsingMedical(bot), Time.time);   // RC180: a stale medical hands controller holds no longer
                var mc = p?.MovementContext;
                s.Overridden = mc != null && (mc.OverridenState != null || mc.OverridenControlsState != null);
                s.Teleporting = PitFollowers.TeleportStabilizing(bot);
                s.Command = PitEnvironment.GetExternalCommand(bot.ProfileId);
                if (PitCommandPolicy.IsKnown(s.Command)) s.CommandName = ((PitCommand)s.Command).ToString();
            }
            catch { }
            return s;
        }

        // ---------------- RC180: medical hands that no longer hold the follower ----------------
        private sealed class MedicalSeen { public float Since; public Vector3 At; public float Moved; public bool Stale; }
        private static readonly Dictionary<string, MedicalSeen> Medicals = new Dictionary<string, MedicalSeen>(StringComparer.Ordinal);
        internal static int MedicalStaleHolds;

        /// <summary>RC180 (PitFollowerPolicy.MedicalStale): the medical hands hold the follower until they are stale.</summary>
        private static bool MedicalHolds(BotOwner bot, bool medicalHands, float now)
        {
            string id = bot?.ProfileId;
            if (id == null) return medicalHands;
            if (!medicalHands) { Medicals.Remove(id); return false; }
            Vector3 at = bot.Position;
            if (!Medicals.TryGetValue(id, out MedicalSeen m)) { Medicals[id] = new MedicalSeen { Since = now, At = at }; return true; }
            m.Moved = Mathf.Max(m.Moved, Vector3.Distance(m.At, at));
            if (!m.Stale && PitFollowerPolicy.MedicalStale(now - m.Since, m.Moved))
            {
                m.Stale = true;
                MedicalStaleHolds++;
                V2Log.Event("v2.pit.medicalStale", bot, new
                {
                    seconds = Math.Round(now - m.Since, 1), moved = Math.Round(m.Moved, 1),
                    hands = bot.GetPlayer?.HandsController?.GetType().Name, note = "RC180: the medical hands stay, the body is walked: no longer a healing hold"
                });
            }
            return !m.Stale;
        }

        private static string Head(string reason)
        {
            int c = reason.IndexOf(':');
            return c > 0 ? reason.Substring(0, c) : reason;
        }

        private static float Planar(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }

        // ---------------- RC160 moving-leader chase and RC164 eight-second guarantee for Core v2 followers ----------------

        internal static bool MovingFollowEligible(BotOwner bot) => MovingFollowEligible(bot, false);

        /// <summary>RC209: <paramref name="groundAgnostic"/> - the ground is the caller's (MovingLeaderFollowPolicy.Input.Airborne).</summary>
        internal static bool MovingFollowEligible(BotOwner bot, bool groundAgnostic)
        {
            if (!Tracks(bot)) return false;
            Runs.TryGetValue(bot.ProfileId, out Run r);
            bool grounded = groundAgnostic || bot.GetPlayer?.MovementContext?.IsGrounded == true;
            PitFollowerState st = Read(bot);
            return PitFollowerPolicy.MovingFollowEligible(PitFollowerPolicy.HoldReason(st, false), PitFollowerPolicy.CombatReason(st), r?.Hold != null, AgentHost.IsBusy(bot), grounded);
        }

        /// <summary>RC209: why a follower is not eligible for the moving-leader chase (the first factor), for the log; null when it is.</summary>
        internal static string MovingFollowIneligibleWhy(BotOwner bot)
        {
            if (bot == null) return "noBot";
            if (!Tracks(bot)) return "notTracked";
            Runs.TryGetValue(bot.ProfileId, out Run r);
            PitFollowerState st = Read(bot);
            string hold = PitFollowerPolicy.HoldReason(st, false);
            if (hold != null) return "hold:" + hold;
            string combat = PitFollowerPolicy.CombatReason(st);
            if (combat != null) return "combat:" + combat;
            if (r?.Hold != null) return "btRoute";
            if (AgentHost.IsBusy(bot)) return "agent:" + AgentHost.StateOf(bot);
            return null;
        }

        /// <summary>
        /// RC173d: a patrol-status stop may be refused for this follower (PatrolStopPolicy): tracked here, no hold, not
        /// fighting, a mover path, running, and the player moving at least 5 m away.
        /// </summary>
        internal static bool PatrolStopRefusable(BotOwner bot)
        {
            if (!Tracks(bot)) return false;
            Player p = bot.GetPlayer;
            var boss = bot.BotFollower?.BossToFollow;
            if (p == null || boss == null) return false;
            PitFollowerState st = Read(bot);
            Vector3 v = p.Velocity; v.y = 0f;
            return PatrolStopPolicy.Refuse(true, true, PitFollowerPolicy.HoldReason(st, AgentHost.IsBusy(bot)), PitFollowerPolicy.CombatReason(st),
                                           bot.Mover != null && bot.Mover.HasPathAndNoComplete, v.magnitude, Vector3.Distance(bot.Position, boss.Position),
                                           MovingLeaderFollow.LeaderSpeed);
        }

        /// <summary>RC161's work-ahead for a Core v2 follower: a BT route, or a demonstration it still owes.</summary>
        internal static bool WorkAhead(BotOwner bot) => Holds(bot) || TrailHost.HasOwed(bot);

        internal static LivenessPolicy.Exemption LivenessExemption(BotOwner bot, out string why)
        {
            bool busy = AgentHost.IsBusy(bot);
            PitFollowerState st = Read(bot);
            // RC173k: TraversalApi.Suppress holds the follower like a PIT command (no BT route; a crossing under way is finished)
            string hold = PitFollowerPolicy.ApiHold(global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId), AgentHost.HoldsBody(bot)) ?? PitFollowerPolicy.HoldReason(st, busy);
            string combat = PitFollowerPolicy.CombatReason(st);   // RC172b2: a fight is no hold, but it moves the bot
            why = hold ?? (combat != null ? "combat:" + combat : busy ? "coreV2Agent:" + AgentHost.StateOf(bot) : "none");
            bool waits = AgentHost.Waits(bot);
            int ex = PitFollowerPolicy.LivenessExemption(hold, combat, busy, waits, AgentHost.SinceLineMoved(bot, Time.time));   // RC173q rule 2
            if (ex == 2 && hold == null && combat == null) { why = "coreV2Agent:lineMoving"; AgentHost.WatchdogLineHoldTicks++; }
            if (ex == 0)
            {
                // RC173v rule 1: the follower's own AI (a fight's linger or hold, SAIN, an EFT node) runs, not PIT's follow: a soft wait
                string own = OwnLogic.Of(bot);
                ex = OwnLogicPolicy.WithOwnLogic(ex, own);
                if (ex == 1) { why = "ownLogic:" + own; OwnLogic.WatchdogSoft++; }
            }
            switch (ex)
            {
                case 2: return LivenessPolicy.Exemption.Hard;
                case 1: return LivenessPolicy.Exemption.Soft;
                default: return LivenessPolicy.Exemption.None;
            }
        }

        internal static bool TryGetLivenessTarget(BotOwner bot, out Vector3 target)
        {
            target = default(Vector3);
            if (bot?.ProfileId == null || !Runs.TryGetValue(bot.ProfileId, out Run r) || r.Hold == null) return false;
            target = r.Target;
            return true;
        }

        /// <summary>Stage 1 for a Core v2 follower: the agent is ended (a corridor is finished first) and BT's route given back.</summary>
        internal static string LivenessKick(BotOwner bot, string reason)
        {
            LivenessKicks++;
            bool busy = AgentHost.IsBusy(bot);
            if (busy) AgentHost.EndFor(bot, "livenessKick");
            bool held = Holds(bot);
            if (held && Runs.TryGetValue(bot.ProfileId, out Run r)) Release(r, "livenessKick", Time.time);
            if (!busy && !held) return FollowerDoors.Assist(bot) ?? "nothingHeld";   // RC209: under PIT's own follow, the shut door at its hand is opened
            return busy ? (held ? "agentEndedRouteReleased" : "agentEnded") : held ? "routeReleased" : "nothingHeld";
        }

        /// <summary>
        /// Stage 2 for a Core v2 follower: the agent ended, BT's route given back, a safe spot near the player. RC172b3: a body
        /// off the plain NavMesh goes to the nearest NavMesh point instead (the user: the nearest NavMesh, then on through the
        /// links); only a body stuck on the NavMesh itself is still moved near the player.
        /// </summary>
        internal static string LivenessTeleport(BotOwner bot, string reason)
        {
            try
            {
                Player leader = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
                if (bot == null || bot.IsDead) return "notAlive";
                if (leader == null) return "noLeader";
                if (PitFollowers.TeleportStabilizing(bot)) return "teleportActive";
                if (bot.Mover == null) return "noMover";
                if (AgentHost.HoldsBody(bot)) { AgentHost.EndFor(bot, "livenessTeleport"); return "agentFinishing"; }
                Vector3 spot;
                bool nearest = false;
                Vector3 from = bot.Position;
                if (NavMesh.SamplePosition(from, out NavMeshHit hit, PitFollowerPolicy.RescueSearchMetres, PlainAreas) &&
                    PitFollowerPolicy.Rescue(true, Planar(from, hit.position), Mathf.Abs(from.y - hit.position.y)) == PitFollowerPolicy.RescueTeleport)
                { spot = hit.position; nearest = true; }   // RC172b3
                else if (!SafeSpots.TryFindNearDestination(bot, leader.Position, out spot)) return "noSafeSpot";
                AgentHost.EndFor(bot, "livenessTeleport");
                if (Runs.TryGetValue(bot.ProfileId, out Run r)) Release(r, "livenessTeleport", Time.time);
                using (TestBotMotionGuard.Issue())
                {
                    bot.Mover?.Stop();
                    PitFollowers.BeginTeleportGrace(bot, spot);
                    bot.Mover.Teleport(spot);
                }
                LivenessTeleports++;
                if (nearest) { LivenessNearestNavMesh++; return "teleportedNearestNavMesh"; }
                return "teleported";
            }
            catch (Exception ex) { return "exception:" + ex.GetType().Name; }
        }

        internal static object Describe(BotOwner bot)
        {
            Runs.TryGetValue(bot?.ProfileId ?? string.Empty, out Run r);
            return new
            {
                core = "coreV2", btRoute = r?.Hold, policyHold = r?.PolicyHold, agent = AgentHost.StateOf(bot), owed = TrailHost.HasOwed(bot),
                combat = r?.Combat, ownLinks = r?.OwnLinks, leaks = r?.Leaks, rescuePending = r?.RescuePending, handBackPending = r?.HandBackPending   // RC172b2; RC172b3: no cooling
            };
        }

        internal static void Summary(float now)
        {
            if (now < nextSummaryAt || Runs.Count == 0) return;
            nextSummaryAt = now + 60f;
            V2Log.Event("v2.pit.summary", null, new
            {
                followers = Runs.Count, mode = FollowerOwnership.RaidMode.ToString(), v2 = FollowerOwnership.V2Count, legacy = FollowerOwnership.LegacyCount,
                conflicts = FollowerOwnership.Conflicts, switches = FollowerOwnership.Switches, switchesWaiting = FollowerOwnership.SwitchesWaiting, issues = Issues, staging = StagingIssues, chase = ChaseIssues, releases = Releases,
                moverStops = MoverStops, guardRefused = GuardRefused, policyHolds = PolicyHolds, routesEndedByHold = RoutesEndedByHold,
                holdReasons = HoldReasons, livenessKicks = LivenessKicks, livenessTeleports = LivenessTeleports,
                legacyOccupied = AgentHost.LegacyOccupied,
                // RC172b2
                handBacks = HandBacks, handBackStops = HandBackStops, handBacksFailed = HandBacksFailed, combatRoutes = CombatRoutes,
                combatSpells = CombatSpells, combatReasons = CombatReasons, followerLeaks = FollowerLeaks, assignRefusals = AssignRefusals,
                ownPathScopes = OwnPathScopes,
                rc242 = new { ownRouteScopes = FightRouteScopes, takeovers = FightRouteTakeovers, crossed = FightRouteCrossed, failed = FightRouteFailed, endedBefore = FightRouteEnds },   // RC242: the own logic's route over the links; RC244: ended before the crossing
                rc244 = new { afterFights = AfterFights, held = AfterFightsHeld, heldLeaderAway = AfterFightsHeldLeaderAway, heldSeconds = Math.Round(AfterFightHeldSeconds, 1), ends = AfterFightEnds, logics = AfterFightLogics },   // RC244
                rc246 = new { shortcuts = LinkShortcuts.Summary(), afterFightStillSeconds = Math.Round(AfterFightStillSeconds, 1) },   // RC246
                nearLeaderRoutes = NearLeaderRoutes, nearLeaderRoutesFailed = NearLeaderRoutesFailed,   // RC202
                intendedStops = IntendedStops,   // RC203
                rescues = Rescues, livenessNearestNavMesh = LivenessNearestNavMesh,   // RC172b3
                patrolStops = PatrolStopGuard.Summary(),   // RC173d
                medicalStale = MedicalStaleHolds,   // RC180
                ownAiWaits = OwnAiWaits,   // RC181
                rc250 = new
                {
                    routeRefusals = RouteRefusals, refusalSpells = RouteRefusalSpells, refusalSeconds = Math.Round(RouteRefusalSeconds, 1),
                    fightEndRetries = RefusalFightEndRetries, logicRetries = RefusalLogicRetries,
                    stagingOccupied = AgentHost.StagingOccupiedWaits, occupiedGivenBack = AgentHost.StagingOccupiedReleases,
                    makeWay = global::BotTraversal.CoreV2.Crowd.MakeWay.Summary()
                },
                rc252 = new
                {
                    routeLost = new { reissues = RouteLostReissues, recovered = RouteLostRecovered, givenBack = RouteLostGiveBacks, logics = RouteLostKinds },
                    afterFightChase = new { wants = AfterFightChaseWants, started = AfterFightChases, ends = AfterFightChaseEnds },
                    brainScopes = BrainScopes, brainQueries = BrainScopeQueries, brainScopeInstalled = OwnBrainScope.Installed,
                    logicRetriesHeld = RefusalLogicRetriesHeld
                },
                rc256 = new
                {
                    routeReplaced = new { spells = RouteReplacedSpells, reissues = RouteReplacedReissues, givenBack = RouteReplacedGiveBacks, endKept = RouteEndKept },   // RC268: endKept
                    stepRechecks = TrailHost.StepRecheckSummary()
                }
            });
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
