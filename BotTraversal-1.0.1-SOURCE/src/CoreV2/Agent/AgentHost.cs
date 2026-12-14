#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC168: the first Core v2 agents. With F12 "07 Core v2 Scope" = TestBotsOnly, every F12 test bot driven by
    /// BotMover may see the Walk links (WalkThrough, PhysicalCorridor) in the queries BT makes for it. When its
    /// mover's path runs over such a link, its agent tracks the link, takes the bot over near the staging point,
    /// walks the corridor (WalkExecutor through MotionDriver, BotMover paused by the anti-snap patches), and
    /// hands the bot back by advancing the mover's corner index (or re-issuing the destination).
    /// PIT followers, ORBIT-driven bots and every other bot are untouched.
    /// RC169: test bots also see the Drop links (DropDown, DropExecutor); a link held by another bot is queued for
    /// (PortalAdmission, wait spots); every failure goes to the FailureArbiter (8-second guarantee).
    /// </summary>
    internal static class AgentHost
    {
        private static readonly Dictionary<string, TraversalAgent> Agents = new Dictionary<string, TraversalAgent>(StringComparer.Ordinal);
        private static readonly HashSet<BotMover> Suppressed = new HashSet<BotMover>();
        private static readonly List<BotOwner> Roster = new List<BotOwner>();
        private static readonly List<string> Gone = new List<string>();
        private static float lastTickAt = -10f, nextSummaryAt;
        private static float lastAgentTickAt = -10f;   // RC172b2: agents tick with the links off too (trail steps); the tick-gap reset reads this
        private static bool linksWereOn;               // RC172b2: the links going off ends link-route work once, not every frame
        internal static int TicksWithoutLinks, LinksOffResets, StoppedShortAdmissions;   // RC172b2
        private static bool ticking;
        private static string pendingReset;

        internal static int Started, Crossed, Failed, Detours, Reapproaches, RejoinTimeouts, Brakes, AdvanceCornerResumes, ReissueResumes;
        internal static int Relinks, RelinkMisses, SnapBacks;   // RC168d
        internal static int RunUpHandoffs, RunUpHandoffsArmed;   // RC173g: walks handed over before a run-up link (completed / armed)
        internal static int TakeoversDeferredBlocked, ClimbDismounts;   // RC170c
        internal static int LandingsUnsteady;                          // RC170f: landing window ran out on rubble, settled from there
        internal static int LandingsUngrounded;                        // RC172c3
        internal static int Partials, DropsCrossed, Alternates, Teleports, Unreachable, Queued, WaitStops, LinesCleared;   // RC169
        // RC174 zero-shot rescue (AgentRescue): probes, plans, starts and results, teleports after a rescue, candidate notes
        internal static int RescueIds, RescueProbes, RescuePlanned, RescueStarted, RescueCrossed, RescuePartial, RescueFailed, RescueThenTeleported, RescueCandidateNotes;
        internal static readonly global::BotTraversal.CoreV2.Knowledge.RescueMemory RescueFailures = new global::BotTraversal.CoreV2.Knowledge.RescueMemory();   // RC174b
        internal static int RescueRepeatsRefused;   // RC174b
        private static bool finalSummary;           // RC174b
        internal static readonly Dictionary<string, int> RescueRefusals = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static void NoteRescueRefused(string why)
        {
            string k = string.IsNullOrEmpty(why) ? "unknown" : why;
            RescueRefusals.TryGetValue(k, out int n);
            RescueRefusals[k] = n + 1;
        }
        internal static int DropsLandedBelow;   // RC173e: Drop crossings that ended on the floor below the settle point
        internal static int WaitsInPlace, LaneResumes, PostureRegates, StagingUnreachable, PlannedNearAdmissions, RunInApproaches;   // RC172b3
        internal static int ApproachesFacingLink;   // RC172c2
        internal static int ApproachSprintReleases;   // RC172c4: an Approach / wait-spot walk that turned sprint off
        internal static int SharedLineJoins, WaitsOutOfRunIn, TeleportScansExempt;   // RC172c5
        internal static int GrantsYieldedToCloser;   // RC172c6: Approaches that gave their grant to a closer bot
        internal static int StagingOccupiedWaits, StagingOccupiedReleases;   // RC250: waits for a body on the staging point; steps given back after the wait
        internal static int ExitOccupiedWaits, ExitOccupiedWentOn, PlayerWayBacks;   // RC259: waits for a body at the far end; crossings that went on after the wait; steps that gave way to the player
        internal static int WalksStartedInside, RecoveryRequeues;   // RC173m: approaches inside a Walk lane, retries that ended in the line
        internal static int RunUpHolds, RunUpWaitsOut, RunUpRetreats, RunUpStandIns, LineSplits;   // RC173n: run-up clearance (RunUpPolicy)
        internal static int QueueGrantsReturned, QueueLineMoving, DropAirborneExitSides, DropTeleportsKeptBelow;   // RC173o
        internal static int Restarts, TrailTeleportsAcross;   // RC196: stalls walked again from the start; followers' trail-step teleports to the far end
        internal static int MoveUps, MoveUpsRefused;   // RC197: the first in line walked up to the staging point behind a Walk / Drop holder
        internal static int DropLevelArrivals;   // RC208: Drop crossings finished on the settle floor with nothing to fall
        internal static int BelowStagingFailures;   // RC209: failures with the body below a staging point it cannot walk to
        internal static int DropStalledLandings, DropInsideOffLine;   // RC199: Drop landings completed where the body stopped; bodies below the lip off the drop's path
        internal static int IntendedStops, WalkClimbs, JumpTakeoffsSkipped;   // RC203: stops beside a standing player; Walk climb progress; takeoff windows passed between two ticks
        internal static int AlternatesOffFloor, WalkFellOff, FellOffRoutedOn, FellOffTeleported;   // RC204: alternates refused off the body's floor; Walks that fell off the lane and how they went on
        internal static int PassageSprints, RunInBrakes;   // RC173p: passages run at a sprint into a Sprint jump / braked into a Vault or Climb
        internal static int QueueTurnsGiven, WatchdogLineHoldTicks;   // RC173q: turns given to a blocking teammate / watchdog ticks that left a moving line to the agent
        internal static int BehindBodiesIgnored, ExitHolds;   // RC173r: crossings that did not wait for a body behind them / links held while a teammate waited on the exit
        // RC173s (JumpForwardPolicy / ForwardStartPolicy): Jumps out of range that took their stand-in at once, Sprint jumps taken off
        // in the Run state, Jump approaches ended where the body stood, short Jump approach points, Drops started past the staging
        // point, stand-in crossings kept when the route still ran over the Jump, run-up holds skipped for bots on the stand-in
        internal static int JumpStandInsFirst, JumpRunTakeoffs, JumpInPlaceStarts, JumpShortApproaches, DropAheadStarts, StandInRoutesKept, StandInHoldsSkipped;
        // RC173t: step-back vertices dropped from composed Walk lanes (rule 1); route Walks that handed over straight into their
        // published run-up link / hand-overs that rejoined instead (rule 2)
        internal static int LaneBacktracksDropped, RouteChained, RouteChainsRefused;
        // RC230: Jump stand-ins refused as back-steps (they end at the takeoff) / for a Jump landing off the NavMesh (not at its
        // landing); Vault run-ins shortened to the measured room behind (a narrow top)
        internal static int StandInsBackStepRefused, StandInsOffNavMeshRefused, VaultShortLeadIns;
        // RC232: off-NavMesh holds after a trail step (started / chained on / ended on the NavMesh / timed out / released), Jumps held
        // for a landing off the line, Drops started where the body stood (past the staging point at the lip's height), Drop back-steps
        internal static int OffMeshHolds, OffMeshHoldsChained, OffMeshHoldsOnNavMesh, OffMeshHoldsTimedOut, OffMeshHoldsReleased;
        internal static int JumpLandingLateralHeld, DropAheadAtLip, DropInPlaceStill, DropBackSteps;
        internal static int LegChainsStarted, LegsChained;   // RC175a
        internal static int GapLegsCrossed;   // RC210: a chain's walk gaps crossed
        internal static int GapStartGates, GapCrouchLate;   // RC213: gap walks gated at the tested line's start / gone down at their crouch point
        internal static float QueueCrossingWaitSeconds;              // RC173m: queue seconds behind a crossing bot (not counted toward the hard limit)
        internal static int DropSprintReleases, DropLandedStops, LowerLandingsOnWay;   // RC173l: Drop walked off, landed body stood past the settle point, lower landing finished on the way
        internal static int RecoverBelowExit, LegsFromBelow;   // RC254: unstick steps that ended under the settle point (RecoveryEndPolicy), chain legs not started from under a leg end
        internal static int WaitsOutOfOtherLane, WaitSprintReleases;   // RC173: a waiter left another crossing link's lead-in lane / stopped sprinting
        internal static int WaitsOutOfOwnLeadIn;   // RC173i: a waiter left the lead-in of its own link while a teammate ran in
        internal static int LegacyOccupied;   // RC172b: entries held back by a legacy follower's crossing
        internal static int VaultsCrossed, ClimbsCrossed, VaultNoState, VaultEntryFailures, WalkPrecisionReleases;   // RC170
        internal static int QueuePathChanged;   // RC169b
        internal static int AsleepSuspends;   // RC219: times an agent found its body asleep (put to sleep by another mod)
        internal static int OwnAiReleases;   // RC173w rule 2: trail steps given back while the follower's own AI drove the body
        internal static int FightKeeps;      // RC240: trail steps the agent kept against the own logic (a fight near the step, a chain's middle)
        internal static readonly Dictionary<string, int> FightKeepWhy = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, int> FightKeepEnds = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static int OwnAiAssignRefused;   // RC173w rule 2: trail steps not handed while it did
        internal static int OwnAiRunDriven;       // RC175b: trail steps handed to a test bot a BT run drives while its own AI ran
        internal static int ApproachStraightProgress;   // RC173x rule 1: Approach progress seen on the straight distance only
        internal static int WaitsBehindHolder;   // RC173y rule 1: waiters left where they stood, behind a Walk / Drop holder in its lead-in lane
        private static readonly HashSet<EdgeClass> executedClasses = new HashSet<EdgeClass>();   // RC173y rule 3: for the whole game session

        /// <summary>RC173y rule 3: the first Execute of this class since the game started (the JIT compiles its code then).</summary>
        internal static bool FirstExecuteOf(EdgeClass cls) => executedClasses.Add(cls);
        private static readonly HashSet<EdgeClass> resultClasses = new HashSet<EdgeClass>();   // RC173z1 rule 2: for the whole game session

        /// <summary>RC173z1 rule 2: the first crossing result of this class since the game started (raid 20261121-174655: 17.2 ms).</summary>
        internal static bool FirstResultOf(EdgeClass cls) => resultClasses.Add(cls);
        internal static int RoutesNavMesh, RoutesStraight;   // RC169g: Queue / Approach routes along NavMesh corners, or straight (no path)
        internal static int LookBacks;          // RC169c
        internal static int OrbitRouteTakeovers;   // RC173b: crossings found on ORBIT's own route
        internal static int SainRouteTakeovers;   // RC221: crossings found on SAIN's own route
        internal static int DoorOpens, DoorLocked, DoorTimeouts;   // RC169c
        internal static int DoorClosingWaits, DoorFaced, DoorFaceTimeouts, DoorInteractStates, LedgerForcedSkipped;   // RC170e
        internal static int DoorStillWaits, DoorMoverPauses;   // RC170h
        internal static int DoorHandsWaits, DoorHandRearms, DoorSprintKeptOff;   // RC170i
        internal static int DoorHandForces, DoorHandForceFaults;   // RC170j
        internal static int JumpsCrossed, JumpTakeoffs, JumpEntryFailures, JumpNoState, JumpFellShort;   // RC171
        internal static int ArbiterDecisions, ArbiterResults, ArbiterLate;                                                  // RC169
        internal static int PostureHolds, PostureForcedHolds, PostureReached, PostureNotReached, PostureLost, PostureReleased, PostureCrossed, PostureForcedCrossed;   // RC171h
        internal static readonly List<float> PostureReachSeconds = new List<float>();                                     // RC171h
        internal static int TrailAssigned, TrailChained;                                                                  // RC172a
        internal static int ChainQueued;   // RC173i: chain steps that waited in the line
        // RC173j: Vault / Climb landings taken at the settle point, Drop approaches that found the body already inside the drop,
        // Jump approaches that ended at the run-up point, short hairpins taken out of Walk lanes, crossings whose body turned round
        internal static int LandingsAtSettle, DropsStartedInside, RunUpApproaches, LaneHairpinsRemoved, CrossingsCircled;

        /// <summary>RC169: link classes with an executor (Walk, Drop) as link areas. RC170: Vault / Climb too. RC171: Jump.</summary>
        // RC171h: + the crouch Walk links (the Walk executor with a posture hold).
        internal const int ExecutorAreasMask = (1 << LinkRules.AreaWalk) | (1 << LinkRules.AreaDrop) | (1 << LinkRules.AreaVaultClimb) | (1 << LinkRules.AreaJump) | (1 << LinkRules.AreaCrouch);

        /// <summary>RC171h: the crouch links are off for everyone (no pose guard, or a pose writer went past it this raid).</summary>
        internal static int CrouchOffAreas => MotionDriver.CrouchHidden || !PoseGuard.Installed ? 1 << LinkRules.AreaCrouch : 0;
        internal static readonly List<float> RejoinLatencies = new List<float>();

        internal static int Count => Agents.Count;

        /// <summary>RC173r: every agent (read only; nothing is added or removed while an agent ticks).</summary>
        internal static Dictionary<string, TraversalAgent>.ValueCollection AllAgents => Agents.Values;

        /// <summary>Links are published, the gate is armed and the agents ran in the last second.</summary>
        internal static bool LinksLive =>
            CoreSelector.Scope != CoreScope.Off && PrivateLinkPublisher.Count > 0 && !PrivateLinkPublisher.Disabled &&
            NavQueryObserver.BtAreaMask != 0 && Time.time - lastTickAt < 1f;

        /// <summary>Link areas this bot may see in BT's queries for it (0 for everyone but eligible test bots).</summary>
        internal static int VisibleAreas(BotOwner bot, bool orbitDriven)
        {
            if (orbitDriven || !LinksLive || !CoreSelector.IsV2(bot)) return 0;
            // RC168e: links are bound to the bot's own F12 target run; RC172b: or to a Core v2 PIT follower's BT chase route.
            // RC172b2: LinksBound - the BT route (also while it is being issued), or the follower's own moves in combat / under
            // a PIT command; never while its links cool after a leak.
            bool general = false;
            if (!TestBotTargets.Holds(bot) && !global::BotTraversal.CoreV2.Follow.PitTrailDriver.LinksBound(bot))
            {
                if (!GeneralBots.Holds(bot)) return 0;   // RC173: a general bot's own moves (07 = AllNonPit)
                general = true;
            }
            return AreasFor(bot);
        }

        /// <summary>
        /// RC246: the link areas a Core v2 PIT follower's link shortcut would plan over (the same areas its chase is issued
        /// with), asked before any BT route binds the links to it; 0 when the links are off.
        /// </summary>
        internal static int ShortcutAreas(BotOwner bot)
        {
            if (!LinksLive || bot == null || !CoreSelector.IsV2(bot)) return 0;
            return AreasFor(bot);
        }

        private static int AreasFor(BotOwner bot)
        {
            int cooling = CrouchOffAreas;   // RC171h
            // RC173b: general bots see the crouch links too (RC173 hid them): the pose guard refuses BotOwner / BotMover pose writes
            // while BT holds the crouch, SAIN's movement and ORBIT's movement update are paused, and a lost pose hides crouch links
            // for the raid (CrouchOffAreas). The user after raid 20261118-200545: crouch must work in the release build.
            if (Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a))
            {
                if (a.FinishOnly) return 0;
                cooling |= ExecutorAreasMask & ~AreasOfClasses(a.UsableClassMask(Time.time));
            }
            // RC169: Walk and Drop (the classes with an executor), a class cooling down after a failure hidden. RC170: VaultClimb.
            return LinkRules.VisibleAreas(false, true, ExecutorAreasMask, LinkRules.AllAreasMask, cooling);
        }

        /// <summary>RC171h: LinkRules.AreasOfClassMask (the crouch area with the Walk and the crouch bit).</summary>
        internal static int AreasOfClasses(int classMask) => LinkRules.AreasOfClassMask(classMask);

        /// <summary>RC172a: hand a crossing of the leader's trail to this bot's agent (idle agents only).</summary>
        internal static bool AssignTrail(BotOwner bot, TraversalEdge e, float now)
            => bot != null && e != null && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.AssignTrail(e, now);

        /// <summary>RC181: why this bot's agent refused its last trail step ("noAgent" without an agent).</summary>
        internal static string AssignRefusalOf(BotOwner bot)
            => bot != null && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) ? a.LastAssignRefusal : "noAgent";

        /// <summary>RC172a: the link classes this bot's agent may use now (all executor classes without an agent).</summary>
        internal static int UsableClassMaskOf(BotOwner bot)
            => bot != null && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) ? a.UsableClassMask(Time.time)
               : (1 << (int)EdgeClass.Walk) | (1 << (int)EdgeClass.Drop) | (1 << (int)EdgeClass.VaultClimb) | (1 << (int)EdgeClass.Jump) | LinkRules.CrouchClassBit;

        /// <summary>BotMover output is paused while an agent drives this bot (the five anti-snap patches).</summary>
        internal static bool OwnsMover(BotMover mover) => Suppressed.Count > 0 && mover != null && Suppressed.Contains(mover);

        internal static void Suppress(BotOwner bot, bool on)
        {
            BotMover m = bot?.Mover;
            if (m == null) return;
            if (on) Suppressed.Add(m); else Suppressed.Remove(m);
        }

        /// <summary>Leak exemption: a path handed to this bot's mover may use these links.</summary>
        internal static bool MayFollow(BotOwner bot, List<int> linkIds)
        {
            if (bot == null || linkIds == null || linkIds.Count == 0) return false;
            int visible = VisibleAreas(bot, false);
            float now = Time.time;
            foreach (int id in linkIds)
            {
                // RC172b2: a link this bot's own agent is crossing (or just crossed) is its own, whatever it may see now: BotMover
                // re-sets the old path at the hand-over (Relink) after BT's route was given back
                if (CrossedByAgent(bot, id, now)) continue;
                if (visible == 0 || !PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge e) || (visible & (1 << LinkRules.AreaOf(e.Class, e.Crouch))) == 0) return false;   // RC171h
            }
            return true;
        }

        /// <summary>Leak exemption: this bot's agent executed (or is executing) the link.</summary>
        internal static bool CrossedByAgent(BotOwner bot, int edgeId, float now)
        {
            if (bot == null || Agents.Count == 0 || !Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a)) return false;
            if ((a.EdgeId == edgeId || a.ChainLinkId == edgeId) && (a.State == AgentState.Execute || a.State == AgentState.Exit || a.State == AgentState.Approach || a.State == AgentState.Rejoin || a.State == AgentState.Recover)) return true;
            return (a.LastCrossedEdge == edgeId || a.LastCrossedChain == edgeId) && now - a.LastCrossedAt < 30f;   // RC175a: or the leg chain
        }

        /// <summary>
        /// RC168b physical-leak exemption. A Core v2 test bot may see every Walk link in BT's queries for it, so its
        /// body passing between the ends of any Walk link is not a leak - links sharing nearly the same ends (#155
        /// and #157 on bigmap) made the agent's own crossing of #157 look like a leak of #155 and revoked all links.
        /// Leaks are about bots that must not see links; every other bot is still checked.
        /// </summary>
        internal static bool PhysicalExempt(BotOwner bot, int edgeId, float since, float now)
        {
            if (bot == null) return false;
            if (CrossedByAgent(bot, edgeId, now)) return true;
            if (DroveSince(bot, since)) return true; // RC168e
            return CoreSelector.IsV2(bot) && PrivateLinkPublisher.TryGetEdge(edgeId, out TraversalEdge e) && e.Class == EdgeClass.Walk;
        }

        /// <summary>RC168e: grace after a crossing ended, for a physical-scan window that began just before it.</summary>
        internal const float DroveGraceSeconds = 2f;

        /// <summary>
        /// RC168e: this bot's agent drove its body at some time since <paramref name="since"/> (any link, any class).
        /// Raid 20261112-211018 bigmap: the agent walked WalkThrough #154; on the way the body passed both ends of
        /// DropDown #48 (no NavMesh path between them) in 0.5 s, the scan called it a physical leak and revoked every
        /// link. The body's move is explained by the agent's own crossing, whichever link's ends it passes.
        /// </summary>
        internal static bool DroveSince(BotOwner bot, float since)
        {
            if (bot == null || Agents.Count == 0 || !Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a)) return false;
            if (a.State != AgentState.Idle && a.State != AgentState.Tracking) return true;
            if (a.LastCrossedAt >= since - DroveGraceSeconds) return true;
            // RC172c5 (raid 20261118-115843): the arbiter teleported a follower to a settle point; the body passing from a
            // start to an end of a link was the teleport, not a leak (it counted a "physical" leak and a rescue)
            if (a.LastTeleportAt >= since - DroveGraceSeconds) { TeleportScansExempt++; return true; }
            return false;
        }

        private static readonly List<KeyValuePair<string, string>> PendingEnds = new List<KeyValuePair<string, string>>();

        /// <summary>
        /// RC168e: end one bot's agent (a leak by that test bot ends its test run, not the raid's links). A bot in a
        /// corridor finishes it first; the other agents are untouched. Inside an agent's own call it waits for the tick.
        /// </summary>
        internal static void EndFor(BotOwner bot, string reason)
        {
            string id = bot?.ProfileId;
            if (id == null || !Agents.ContainsKey(id)) return;
            if (ticking) { PendingEnds.Add(new KeyValuePair<string, string>(id, reason)); return; }
            End(id, reason, Time.time);
        }

        private static void End(string id, string reason, float now)
        {
            if (!Agents.TryGetValue(id, out TraversalAgent a)) return;
            try
            {
                if (Alive(a.Bot) && (a.FinishOnly || a.HoldsBody)) { if (!a.FinishOnly) a.BeginFinish(reason, now); return; }
                a.Reset(reason, now);
            }
            catch (Exception ex) { AgentFault(a, ex, now); }
            Agents.Remove(id);
        }

        /// <summary>RC173: the link this bot's agent works on (its staging and settle points), for another line member's wait.</summary>
        internal static bool CrossingLane(string botId, out Vector3 staging, out Vector3 settle)
        {
            staging = settle = default(Vector3);
            if (botId == null || Agents.Count == 0 || !Agents.TryGetValue(botId, out TraversalAgent a) || a.EdgeId < 0 || a.State == AgentState.Idle) return false;
            staging = a.StagingPoint; settle = a.SettlePoint;
            return true;
        }

        /// <summary>RC173i: the crossing lane with the holder's link class and where its body is (for the lead-in length).</summary>
        internal static bool CrossingLane(string botId, out Vector3 staging, out Vector3 settle, out EdgeClass cls, out Vector3 body)
        {
            cls = EdgeClass.Walk; body = default(Vector3);
            if (!CrossingLane(botId, out staging, out settle)) return false;
            TraversalAgent a = Agents[botId];
            cls = a.CrossingClass;
            if (!BotMoverAdapter.TryPosition(a.Bot, out body)) body = staging;
            return true;
        }

        /// <summary>RC168f: this bot's agent holds its body (lease in Approach..Rejoin).</summary>
        internal static bool HoldsBody(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.HoldsBody;

        /// <summary>RC198: this bot's agent is on the link itself (Align, Execute or Exit): its body may be off the NavMesh.</summary>
        internal static bool OnLink(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.HoldsBody &&
               (a.State == AgentState.Align || a.State == AgentState.Execute || a.State == AgentState.Exit);

        /// <summary>RC173c: the agent holds a general bot's body (the look guard refuses other look writers for it).</summary>
        internal static bool HoldsGeneralBody(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.HoldsBody && a.General;

        /// <summary>RC173w rule 4: did the route the agent's last idle scan saw run over this link (null: no scan kept).</summary>
        private static bool? LastScanUsed(TraversalAgent a, int edgeId)
        {
            Vector3[] c = a?.LastScannedCorners;
            if (c == null || c.Length < 2) return null;
            var used = new List<int>(2);
            PrivateLinkPublisher.LinksUsed(c, used);
            return used.Contains(edgeId);
        }

        /// <summary>
        /// RC173v rule 4: what a general bot's agent knew when its body crossed a link alone (raid 20261121-103534: three
        /// leaks with nothing to tell a missed scan from the bot's own vault / drop): agent state, seconds since its last idle
        /// scan, metres to the player, whose route it had and whether that route ran over the link.
        /// </summary>
        internal static object LeakContext(BotOwner bot, int edgeId, float now)
        {
            try
            {
                Agents.TryGetValue(bot?.ProfileId ?? string.Empty, out TraversalAgent a);
                bool route = AgentRoute.TryGet(bot, true, out object r, out Vector3[] corners, out int index);
                var used = new List<int>(2);
                if (route) PrivateLinkPublisher.LinksUsed(corners, used);
                float toPlayer = AgentScheduler.DistanceToPlayer(bot);
                return new
                {
                    agent = a != null ? a.State.ToString() : "none",
                    sinceScan = a != null ? Math.Round(now - a.LastIdleTickAt, 2) : -1.0,
                    playerMetres = float.IsNaN(toPlayer) ? -1.0 : Math.Round(toPlayer, 1),
                    route = !route ? "none" : AgentRoute.ExternalRoute(r) ? "external" : AgentRoute.SainRoute(r) ? "sain" : AgentRoute.OrbitRoute(r) ? "orbit" : "botMover",   // RC221: sain
                    routeUsesLink = used.Contains(edgeId), corners = corners?.Length ?? 0, logic = OwnLogic.Of(bot),
                    lastScanUsedLink = LastScanUsed(a, edgeId)   // RC173w rule 4
                };
            }
            catch { return null; }
        }

        /// <summary>RC168f diagnostics: the agent's state for this bot, or null without an agent.</summary>
        internal static string StateOf(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) ? a.State + (a.EdgeId >= 0 ? " #" + a.EdgeId : "") : null;

        /// <summary>RC169: the agent holds this bot still on purpose (waiting in line, or a recovery step).</summary>
        internal static bool Waits(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) &&
               (a.State == AgentState.Queue || a.State == AgentState.Recover);

        internal static bool IsBusy(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.State != AgentState.Idle;

        /// <summary>RC172b2: this bot's agent works on a step of the leader's trail (planned by BT).</summary>
        internal static bool OnTrailStep(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.State != AgentState.Idle && a.Planned;

        /// <summary>
        /// RC256: this bot's agent is on its way to a trail step (tracked, queued for or approached; nothing taken over yet):
        /// the step's link and the planar distance from the body to its staging point.
        /// </summary>
        internal static bool TrailStepAhead(BotOwner bot, out int edgeId, out float toStaging)
        {
            edgeId = -1; toStaging = float.NaN;
            if (bot == null || Agents.Count == 0 || !Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a)) return false;
            if (!OwnAiReleasePolicy.Watches(a.Planned, a.State) || a.HoldsBody) return false;
            edgeId = a.EdgeId;
            Vector3 d = a.StagingPoint - bot.Position; d.y = 0f;
            toStaging = d.magnitude;
            return edgeId >= 0;
        }

        /// <summary>
        /// RC172b2: this bot's agent only watches a link on the bot's own route (Tracking, not a trail step). The bot's own
        /// moves (a fight) may still replace that route: the agent then lets the link go (pathChanged).
        /// </summary>
        internal static bool TracksOwnPath(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.State == AgentState.Tracking && !a.Planned;

        /// <summary>
        /// RC169h: the F12 link sweep starts every attempt fresh. This idle test bot's class cooldowns (a failure hides the
        /// class for 30 s) and the arbiter's ladder of the last attempt are cleared. False when the agent is not idle.
        /// </summary>
        internal static bool ResetForSweep(BotOwner bot)
        {
            if (bot == null) return false;
            FailureArbiter.EndEpisode(bot.ProfileId);
            if (Agents.Count == 0 || !Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) || a.State != AgentState.Idle) return false;
            for (int i = 0; i < a.CooldownUntil.Length; i++) a.CooldownUntil[i] = 0f;
            a.EndSnapWatch();   // RC170c: the sweep's own placement is not a BotMover snap-back
            a.ForgetScan();     // RC170d
            return true;
        }

        /// <summary>RC170d: the link the bot's agent holds (any state but Idle), or -1.</summary>
        internal static int BusyEdge(BotOwner bot)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) && a.State != AgentState.Idle ? a.EdgeId : -1;

        /// <summary>RC170d: the next idle scan reads the bot's path even if path, corners and index look unchanged.</summary>
        /// <summary>RC170h: the F12 sweep teleported the bot: the look-back watch of its last crossing no longer applies.</summary>
        internal static void ForgetLookBack(BotOwner bot)
        {
            if (bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a)) a.ForgetLookBack();
        }

        internal static void ForgetScan(BotOwner bot)
        {
            if (bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a)) a.ForgetScan();
        }

        /// <summary>RC170c: the link classes the sweep plans a route with (a run's areas, before the run holds them).</summary>
        internal static int SweepPlanAreas() => LinksLive ? LinkRules.VisibleAreas(false, true, ExecutorAreasMask, LinkRules.AllAreasMask, CrouchOffAreas) : 0;

        internal static void Tick(float now)
        {
            try
            {
                if (CoreSelector.Scope == CoreScope.Off)
                {
                    // RC168b: no new crossings, but a bot in a corridor is walked to its end first (soft reset).
                    if (Agents.Count > 0) { ResetAll("scopeOff"); TickAgents(now, false); }
                    global::BotTraversal.Api.ExternalMovers.Tick(null);   // RC173l: a suspended external mover is handed back
                    MotionDriver.Tick();
                    lastTickAt = lastAgentTickAt = -10f;
                    linksWereOn = false;
                    return;
                }
                // RC172b2 (raid 20261117-150620): a leak revoked the links and every later trail step was refused - the agents
                // stopped ticking, the follower was routed to the staging point every 1.2 s and teleported 8 s later, box after
                // box. A trail step needs no NavMesh link (the agent walks the demonstration), so the agents keep running with
                // the links off; only what rides on the links stops: their scan finds no link, VisibleAreas is 0 (LinksLive).
                bool linksOn = PrivateLinkPublisher.Count > 0 && !PrivateLinkPublisher.Disabled && NavQueryObserver.BtAreaMask != 0;
                if (linksWereOn && !linksOn && Agents.Count > 0) { LinksOffResets++; ResetAll("linksOff"); }
                linksWereOn = linksOn;
                if (now - lastAgentTickAt > 0.5f && Agents.Count > 0) ResetAll("tickGap");
                lastAgentTickAt = now;
                lastTickAt = linksOn ? now : -10f;
                if (!linksOn) TicksWithoutLinks++;
                TestBotRoster.Snapshot(Roster);
                global::BotTraversal.CoreV2.Follow.PitTrailDriver.AddFollowers(Roster);   // RC172b: Core v2's PIT followers
                GeneralBots.AddTo(Roster);                                               // RC173: the general bots (07 = AllNonPit)
                foreach (BotOwner bot in Roster)
                {
                    if (!CoreSelector.IsV2(bot) || string.IsNullOrEmpty(bot.ProfileId)) continue;
                    // RC173k: TraversalApi.Suppress - nothing new for this bot; a crossing under way is finished first
                    if (global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId) != null)
                    {
                        if (Agents.ContainsKey(bot.ProfileId) && !HoldsBody(bot)) { global::BotTraversal.Api.ApiRegistry.Refusals++; EndFor(bot, "apiSuppressed"); }
                        continue;
                    }
                    if (!Agents.ContainsKey(bot.ProfileId)) Agents[bot.ProfileId] = new TraversalAgent(bot);
                }
                TickAgents(now, true);
                global::BotTraversal.Api.ExternalMovers.Tick(Roster);   // RC173l: Suspend / Resume the movers registered through TraversalApi
                PortalAdmission.Tick(now);     // RC169: holders that stopped reporting leave their lines
                MotionDriver.Tick();
                if (now >= nextSummaryAt) { nextSummaryAt = now + 60f; Summary(); }
            }
            catch (Exception ex)
            {
                Fault("[BT] Core v2 agents: ", ex);
            }
        }

        internal static int Faults;
        private static string lastFaultStack;

        /// <summary>
        /// RC168d: an exception outside one agent's own tick. Hard reset, which can no longer throw (each agent
        /// is released inside its own try and the table is cleared regardless), and the stack is logged once
        /// per distinct one (RC168c raid: the same NullReferenceException 19,750 times, every frame).
        /// </summary>
        private static void Fault(string where, Exception ex)
        {
            ticking = false;
            pendingReset = null;
            pendingHard = false;
            Faults++;
            string stack = ex.ToString();
            if (stack != lastFaultStack) { lastFaultStack = stack; V2Log.Warning(where + stack); }
            try { ResetAll("exception:" + ex.GetType().Name, true); }
            catch { Agents.Clear(); Suppressed.Clear(); }
        }

        /// <summary>
        /// RC168b: called every frame the follower branch does not run (no followers, traversal off). Agents can
        /// no longer start crossings; one that holds a bot in a corridor still walks it to the end.
        /// </summary>
        internal static void TickDetached(float now)
        {
            if (Agents.Count == 0) { MotionDriver.Tick(); return; }
            try
            {
                ResetAll("coreDetached");
                TickAgents(now, false);
                MotionDriver.Tick();
            }
            catch (Exception ex)
            {
                Fault("[BT] Core v2 agents (detached): ", ex);
            }
            lastTickAt = lastAgentTickAt = -10f;
        }

        private static void TickAgents(float now, bool live)
        {
            Gone.Clear();
            AgentScheduler.BeginFrame();   // RC173u
            ticking = true;
            foreach (var kv in Agents)
            {
                TraversalAgent a = kv.Value;
                // RC168d: one agent's exception removes that agent only (released in its own try); the rest tick on.
                try
                {
                    // RC214: an agent made for a led follower whose leader is now down finishes the crossing it holds, or ends
                    // now; the bot then gets a general agent (it is a general bot while it is not led)
                    if (a.LedAtStart && !a.FinishOnly && Alive(a.Bot) && LeaderPresencePolicy.RoleChanged(true, PitFollowers.IsPit(a.Bot)))
                    {
                        string act = LeaderPresencePolicy.OnRoleChange(a.HoldsBody, a.FinishOnly);
                        LeaderPresence.NoteRoleChange(a.Bot, act, a.EdgeId, a.State.ToString());
                        if (act == LeaderPresencePolicy.Finish) a.BeginFinish("leaderDown", now);
                        else { a.Reset("leaderDown", now); Gone.Add(kv.Key); continue; }
                    }
                    // A finishing agent keeps its bot even after the scope was switched off (it is no longer "v2").
                    if (!Alive(a.Bot) || (!a.FinishOnly && !CoreSelector.IsV2(a.Bot)))
                    {
                        a.Reset("botGone", now);
                        Gone.Add(kv.Key);
                        continue;
                    }
                    if (!live && !a.FinishOnly) continue;
                    // RC173: an idle general agent scans its bot's route every 0.1 s, not every frame (up to 16 of them)
                    // RC173u (AgentScheduler): 0.1 / 0.25 / 0.5 s by its distance to the player, at most 8 scans and 0.6 ms a frame
                    bool idleScan = a.State == AgentState.Idle && a.General;
                    if (idleScan)
                    {
                        // RC173v rule 2: within 20 m of a published link the bot scans every 0.1 s wherever the player is
                        float toPlayer = AgentScheduler.DistanceToPlayer(a.Bot), interval = AgentSchedulerPolicy.IdleInterval(true, toPlayer);
                        if (interval > AgentSchedulerPolicy.NearIdleSeconds && AgentSchedulerPolicy.Due(now, a.LastIdleTickAt, AgentSchedulerPolicy.NearIdleSeconds) &&
                            !AgentSchedulerPolicy.Due(now, a.LastIdleTickAt, interval))
                        {
                            interval = AgentSchedulerPolicy.IdleInterval(true, toPlayer, AgentScheduler.DistanceToLink(a.Bot));
                            if (interval <= AgentSchedulerPolicy.NearIdleSeconds) AgentScheduler.NearLinkScans++;
                        }
                        if (!AgentSchedulerPolicy.Due(now, a.LastIdleTickAt, interval))
                        { GeneralBots.IdleTicksSkipped++; continue; }
                        if (!AgentScheduler.TakeIdleSlot()) continue;
                        a.LastIdleTickAt = now;
                    }
                    long tickStart = AgentScheduler.Start();
                    a.Tick(now);
                    AgentScheduler.Note(tickStart, idleScan, a.State, a.EdgeId);   // RC173v rule 3: with the link
                    if (a.FinishOnly && a.State == AgentState.Idle) { a.Reset("finished", now); Gone.Add(kv.Key); FinishedAfterReset++; }
                }
                catch (Exception ex)
                {
                    AgentFault(a, ex, now);
                    Gone.Add(kv.Key);
                }
            }
            ticking = false;
            foreach (string id in Gone) Agents.Remove(id);
            if (PendingEnds.Count > 0) { foreach (var kv in PendingEnds) End(kv.Key, kv.Value, now); PendingEnds.Clear(); } // RC168e
            if (pendingReset != null) { string why = pendingReset; bool hard = pendingHard; pendingReset = null; pendingHard = false; ResetAll(why, hard); }
        }

        private static readonly List<KeyValuePair<string, TraversalAgent>> Keep = new List<KeyValuePair<string, TraversalAgent>>();
        private static readonly HashSet<int> KeepLeases = new HashSet<int>();
        private static bool pendingHard;
        internal static int FinishedAfterReset;

        /// <summary>
        /// Soft reset (leak, links off, scope change, tick gap): agents that hold a bot in a corridor finish the
        /// crossing (RC168b - releasing there left the bot off the NavMesh, stuck in the ground); all others
        /// release now. Hard reset (raid end, exception): every agent releases now.
        /// </summary>
        internal static void ResetAll(string reason) => ResetAll(reason, false);

        internal static void ResetAll(string reason, bool hard)
        {
            if (ticking) { pendingReset = pendingReset ?? reason; pendingHard |= hard; return; } // a leak found inside an agent's own call
            float now = Time.time;
            Keep.Clear();
            KeepLeases.Clear();
            foreach (var kv in Agents)
            {
                TraversalAgent a = kv.Value;
                try
                {
                    if (!hard && Alive(a.Bot) && (a.FinishOnly || a.HoldsBody))
                    {
                        if (!a.FinishOnly) a.BeginFinish(reason, now);
                        Keep.Add(kv);
                        if (a.LeaseBotId != 0) KeepLeases.Add(a.LeaseBotId);
                        continue;
                    }
                    a.Reset(reason, now);
                }
                catch (Exception ex) { AgentFault(a, ex, now); } // RC168d: dropped, never kept
            }
            Agents.Clear();
            Suppressed.Clear();
            MotionDriver.ReleaseAllExcept(KeepLeases);
            foreach (var kv in Keep)
            {
                Agents[kv.Key] = kv.Value;
                if (kv.Value.HoldsBody) Suppress(kv.Value.Bot, true);
            }
            Keep.Clear();
        }

        /// <summary>RC168d: alive and with a body (a removed bot's BotOwner can outlive its transform).</summary>
        internal static bool Alive(BotOwner bot)
        {
            try { return bot != null && !bot.IsDead && bot.GetPlayer != null && bot.Transform != null && bot.Transform.Original != null; }
            catch { return false; }
        }

        internal static int AgentFaults;

        /// <summary>RC168d: one agent threw. Release what it holds without touching the body, log the stack once.</summary>
        private static void AgentFault(TraversalAgent a, Exception ex, float now)
        {
            AgentFaults++;
            string stack = ex.ToString();
            if (stack != lastFaultStack) { lastFaultStack = stack; V2Log.Warning("[BT] Core v2 agent dropped: " + stack); }
            try { a.Drop("exception:" + ex.GetType().Name, now); } catch { }
        }

        internal static void ResetRaid()
        {
            ResetAll("raidReset", true);
            PendingEnds.Clear();
            FinishedAfterReset = 0;
            MotionDriver.ResetRaid();
            Started = Crossed = Failed = Detours = Reapproaches = RejoinTimeouts = Brakes = AdvanceCornerResumes = ReissueResumes = 0;
            OrbitRouteTakeovers = 0;   // RC173b
            SainRouteTakeovers = 0;   // RC221
            TakeoverEnds.ResetRaid();   // RC222
            LookGuard.ResetRaid();     // RC173c
            Relinks = RelinkMisses = SnapBacks = Faults = AgentFaults = 0;
            RunUpHandoffs = RunUpHandoffsArmed = 0;   // RC173g
            DropsLandedBelow = 0;   // RC173e
            Partials = DropsCrossed = Alternates = Teleports = Unreachable = Queued = WaitStops = LinesCleared = QueuePathChanged = LookBacks = DoorOpens = DoorLocked = DoorTimeouts = 0;
            WaitsInPlace = LaneResumes = PostureRegates = StagingUnreachable = PlannedNearAdmissions = RunInApproaches = 0;   // RC172b3
            ApproachesFacingLink = 0;   // RC172c2
            ApproachSprintReleases = 0;   // RC172c4
            SharedLineJoins = WaitsOutOfRunIn = TeleportScansExempt = 0;   // RC172c5
            GrantsYieldedToCloser = 0;   // RC172c6
            StagingOccupiedWaits = StagingOccupiedReleases = 0;   // RC250
            ExitOccupiedWaits = ExitOccupiedWentOn = PlayerWayBacks = 0;   // RC259
            WaitsOutOfOtherLane = WaitSprintReleases = WaitsOutOfOwnLeadIn = 0;   // RC173, RC173i
            DropSprintReleases = DropLandedStops = LowerLandingsOnWay = 0;   // RC173l
            RecoverBelowExit = LegsFromBelow = 0;   // RC254
            WalksStartedInside = RecoveryRequeues = 0; QueueCrossingWaitSeconds = 0f;   // RC173m
            RunUpHolds = RunUpWaitsOut = RunUpRetreats = RunUpStandIns = LineSplits = 0; global::BotTraversal.CoreV2.Follow.TrailHost.StandIns = 0;   // RC173n
            QueueGrantsReturned = QueueLineMoving = DropAirborneExitSides = DropTeleportsKeptBelow = 0;   // RC173o
            Restarts = TrailTeleportsAcross = 0;   // RC196
            MoveUps = MoveUpsRefused = 0;   // RC197
            DropStalledLandings = DropInsideOffLine = 0;   // RC199
            DropLevelArrivals = 0;   // RC208
            BelowStagingFailures = 0;   // RC209
            PassageSprints = RunInBrakes = 0;   // RC173p
            IntendedStops = WalkClimbs = JumpTakeoffsSkipped = 0;   // RC203
            AlternatesOffFloor = WalkFellOff = FellOffRoutedOn = FellOffTeleported = 0;   // RC204
            QueueTurnsGiven = WatchdogLineHoldTicks = 0;   // RC173q
            BehindBodiesIgnored = ExitHolds = 0;   // RC173r
            JumpStandInsFirst = JumpRunTakeoffs = JumpInPlaceStarts = JumpShortApproaches = DropAheadStarts = StandInRoutesKept = StandInHoldsSkipped = 0;   // RC173s
            LaneBacktracksDropped = RouteChained = RouteChainsRefused = 0;   // RC173t
            StandInsBackStepRefused = StandInsOffNavMeshRefused = VaultShortLeadIns = 0;   // RC230
            OffMeshHolds = OffMeshHoldsChained = OffMeshHoldsOnNavMesh = OffMeshHoldsTimedOut = OffMeshHoldsReleased = 0;   // RC232
            JumpLandingLateralHeld = DropAheadAtLip = DropInPlaceStill = DropBackSteps = 0;   // RC232
            LegChainsStarted = LegsChained = 0;   // RC175a
            GapLegsCrossed = 0;   // RC210
            GapStartGates = GapCrouchLate = 0;   // RC213
            AgentScheduler.ResetRaid();   // RC173u
            OwnLogic.ResetRaid();   // RC173v
            OwnAiReleases = OwnAiAssignRefused = 0;   // RC173w
            FightKeeps = 0; FightKeepWhy.Clear(); FightKeepEnds.Clear();   // RC240
            AsleepSuspends = 0;   // RC219
            OwnAiRunDriven = 0;   // RC175b
            ApproachStraightProgress = 0;   // RC173x
            WaitsBehindHolder = 0;   // RC173y
            RescueProbes = RescuePlanned = RescueStarted = RescueCrossed = RescuePartial = RescueFailed = RescueThenTeleported = RescueCandidateNotes = 0; RescueRefusals.Clear();   // RC174 (RescueIds runs on)
            RescueFailures.Clear(); RescueRepeatsRefused = 0; ObstacleProbe.TopFromFace = 0;   // RC174b
            ObstacleProbe.LandingsFurther = 0;   // RC175e
            global::BotTraversal.CoreV2.TestTools.TestBotSpawner.ResetStages();   // RC174c
            global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Reset();   // RC175
            VaultsCrossed = ClimbsCrossed = VaultNoState = VaultEntryFailures = WalkPrecisionReleases = 0;   // RC170
            DoorClosingWaits = DoorFaced = DoorFaceTimeouts = DoorInteractStates = LedgerForcedSkipped = 0; DoorLinkIndex.ResetRaid();   // RC170e
            DoorStillWaits = DoorMoverPauses = 0;   // RC170h
            DoorHandsWaits = DoorHandRearms = DoorSprintKeptOff = 0;   // RC170i
            DoorHandForces = DoorHandForceFaults = 0;   // RC170j
            JumpsCrossed = JumpTakeoffs = JumpEntryFailures = JumpNoState = JumpFellShort = 0;   // RC171
            TakeoversDeferredBlocked = ClimbDismounts = 0;                                                    // RC170c
            LandingsUnsteady = 0;                                                                              // RC170f
            LandingsUngrounded = 0;                                                                            // RC172c3
            RoutesNavMesh = RoutesStraight = 0;
            ArbiterDecisions = ArbiterResults = ArbiterLate = 0;
            PostureHolds = PostureForcedHolds = PostureReached = PostureNotReached = PostureLost = PostureReleased = PostureCrossed = PostureForcedCrossed = 0;   // RC171h
            PostureReachSeconds.Clear();
            TrailAssigned = TrailChained = 0;   // RC172a
            ChainQueued = 0;   // RC173i
            LandingsAtSettle = DropsStartedInside = RunUpApproaches = LaneHairpinsRemoved = CrossingsCircled = 0;   // RC173j
            global::BotTraversal.CoreV2.Follow.TrailHost.ResetRaid();
            TeleportGuard.ResetRaid();   // RC173h
            PortalAdmission.Reset();
            FailureArbiter.Reset();
            WaitSpotPlanner.ResetRaid();
            RejoinLatencies.Clear();
            lastTickAt = lastAgentTickAt = -10f;
            linksWereOn = false;
            TicksWithoutLinks = LinksOffResets = StoppedShortAdmissions = 0;   // RC172b2
            nextSummaryAt = 0f;
        }

        /// <summary>
        /// RC174b (raid 20261121-214917: the last summary was 50 s before the raid end, so it said 18 rescues where the events had
        /// 21): one more summary when the diagnostics file closes (before the raid's counters are reset).
        /// </summary>
        internal static void FinalSummary()
        {
            finalSummary = true;
            try { Summary(); } catch { }
            finally { finalSummary = false; }
        }

        private static void Summary()
        {
            // RC173b: under AllNonPit always (raid 20261118-201457 had no crossing, so the general counters were never written)
            if (!GeneralBots.On && Started == 0 && Failed == 0 && Faults == 0 && AgentFaults == 0 && Queued == 0 && ArbiterDecisions == 0) return;
            V2Log.Event("v2.agent.summary", null, new
            {
                scope = CoreSelector.Scope.ToString(), agents = Agents.Count, started = Started, crossed = Crossed, failed = Failed,
                reapproaches = Reapproaches, detours = Detours, rejoinTimeouts = RejoinTimeouts, brakes = Brakes,
                resumes = new { advanceCorner = AdvanceCornerResumes, reissue = ReissueResumes },
                rejoinP90 = Math.Round(P90(RejoinLatencies), 3), rejoinSamples = RejoinLatencies.Count,
                zeroInputViolations = MotionDriver.ZeroInputViolations, carryFrames = MotionDriver.CarryFrames,
                finishedAfterReset = FinishedAfterReset,
                relinks = Relinks, relinkMisses = RelinkMisses, snapBacks = SnapBacks, faults = Faults, agentFaults = AgentFaults,
                runUpHandoffs = new { armed = RunUpHandoffsArmed, handedOver = RunUpHandoffs },   // RC173g
                teleportGuard = TeleportGuard.Summary(), culling = CullingExemption.Summary(),   // RC173h
                guardRefused = TestBotMotionGuard.Refused,
                // RC169
                lookBacks = LookBacks,   // RC169c
                doors = new { opens = DoorOpens, locked = DoorLocked, timeouts = DoorTimeouts, keptOpen = DoorLinkIndex.Stamps, closingWaits = DoorClosingWaits, faced = DoorFaced, faceTimeouts = DoorFaceTimeouts, interactStates = DoorInteractStates, linkFallbacks = DoorLinkIndex.LineFallbacks, stillWaits = DoorStillWaits, moverPauses = DoorMoverPauses, handsWaits = DoorHandsWaits, handRearms = DoorHandRearms, sprintKeptOff = DoorSprintKeptOff, handForces = DoorHandForces, handForceFaults = DoorHandForceFaults },   // RC170e, RC170h, RC170i, RC170j
                hygiene = global::BotTraversal.CoreV2.Host.CoreV2Host.HygieneSummary(), ledgerForcedSkipped = LedgerForcedSkipped,   // RC170e
                drops = DropsCrossed, dropsLandedBelow = DropsLandedBelow, vaults = VaultsCrossed, climbs = ClimbsCrossed, vaultNoState = VaultNoState, vaultEntryFailures = VaultEntryFailures, vaultInjections = MotionDriver.Injections, vaultInjectionFaults = MotionDriver.InjectionFaults, sprintReleases = MotionDriver.SprintReleases, walkPrecisionReleases = WalkPrecisionReleases,   // RC170
                jumps = new { crossed = JumpsCrossed, takeoffs = JumpTakeoffs, entryFailures = JumpEntryFailures, noState = JumpNoState, fellShort = JumpFellShort, calls = MotionDriver.JumpCalls, refusals = MotionDriver.JumpRefusals, sprintRequests = MotionDriver.SprintRequests },   // RC171
                takeoversDeferredBlocked = TakeoversDeferredBlocked, climbDismounts = ClimbDismounts, landingsUnsteady = LandingsUnsteady, landingsUngrounded = LandingsUngrounded, vaultFollowGrants = PortalAdmission.VaultFollowGrants, bodyTurns = MotionDriver.BodyTurns, bodyTurnDegrees = Math.Round(MotionDriver.BodyTurnDegrees, 0),   // RC170c
                orbitSleep = global::BotTraversal.CoreV2.Host.OrbitSleepGuard.Summary(),   // RC170c
                general = GeneralBots.Summary(), moverAdapters = MoverAdapters.Summary(),   // RC173
                lookGuard = LookGuard.Summary(),   // RC173c
                motionQuality = Diagnostics.MotionQuality.Summary(),   // RC173i
                rc173j = new { landingsAtSettle = LandingsAtSettle, dropsStartedInside = DropsStartedInside, runUpApproaches = RunUpApproaches,
                               laneHairpinsRemoved = LaneHairpinsRemoved, crossingsCircled = CrossingsCircled },   // RC173j
                api = global::BotTraversal.Api.ApiRegistry.Summary(),   // RC173k: TraversalApi subscribers, events, suppressions
                laterStarts = global::BotTraversal.CoreV2.Follow.TrailHost.LaterStarts,   // RC173k
                rc173l = new { dropSprintReleases = DropSprintReleases, dropLandedStops = DropLandedStops, lowerLandingsOnWay = LowerLandingsOnWay,
                               leaderOffMap = global::BotTraversal.CoreV2.Follow.TrailHost.LeaderOffMaps, movers = global::BotTraversal.Api.ExternalMovers.Summary() },   // RC173l
                rc254 = new { recoverBelowExit = RecoverBelowExit, legsFromBelow = LegsFromBelow, ownAiSetAside = global::BotTraversal.CoreV2.Follow.TrailHost.OwnAiSetAside },   // RC254
                scheduler = AgentScheduler.Summary(),   // RC173u
                ownLogic = OwnLogic.Summary(),   // RC173v rule 1
                rc175e = new { nativeLimits = global::BotTraversal.CoreV2.Host.NativeMoveLimitsReader.Summary(), landingsFurther = ObstacleProbe.LandingsFurther },   // RC175e (discovery: rc175.discovery.knownShown / climbsOver)
                rc175c = new { orbitReissues = global::BotTraversal.CoreV2.TestTools.TestBotTargets.OrbitReissues, pacedEdges = global::BotTraversal.CoreV2.Host.CoreV2Host.PacedEdges,
                               crouchPace = PosturePolicy.CrouchMetresPerSecond },   // RC175c (the discovery follow-ups: rc175.discovery.followUps)
                rc175b = new { ownAiRunDriven = OwnAiRunDriven, orbitControl = global::BotTraversal.CoreV2.Host.OrbitControlGuard.Summary(),
                               spawnReadiness = global::BotTraversal.CoreV2.TestTools.TestBotSpawner.ReadinessSummary() },   // RC175b
                rc175a = new { legChainsStarted = LegChainsStarted, legsChained = LegsChained, legChains = global::BotTraversal.CoreV2.Host.CoreV2Host.LegChainSummary(),
                               spawn = global::BotTraversal.CoreV2.TestTools.TestBotSpawner.SpawnDataSummary() },   // RC175a
                rc175 = new { discovery = global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Summary(), spawnTimeouts = global::BotTraversal.CoreV2.TestTools.TestBotSpawner.TimeoutSummary() },   // RC175
                rc174c = new { spawnStages = global::BotTraversal.CoreV2.TestTools.TestBotSpawner.StageSummary() },   // RC174c
                rc174b = new { final = finalSummary, topFromFace = ObstacleProbe.TopFromFace, repeatsRefused = RescueRepeatsRefused, failedPlans = RescueFailures.Count },   // RC174b
                rc174a = new
                {
                    probeFrom = "entry", rescueFirst = global::BotTraversal.CoreV2.TestTools.TestToolsHost.RescueFirstOn,
                    warm = new { ms = Math.Round(ObstacleProbe.WarmMs, 2), detail = ObstacleProbe.WarmDetail, heading = ObstacleProbe.WarmHeading }   // RC174c: heading
                },
                rc174 = new
                {
                    rescue = new { probes = RescueProbes, planned = RescuePlanned, started = RescueStarted, crossed = RescueCrossed, partial = RescuePartial,
                                   failed = RescueFailed, teleportedAfter = RescueThenTeleported, candidateNotes = RescueCandidateNotes, refused = RescueRefusals },
                    templates = global::BotTraversal.CoreV2.Host.TemplateStore.Summary(),
                    navMesh = global::BotTraversal.CoreV2.Host.NavMeshWatch.Summary()
                },
                rc173z1 = new
                {
                    stores = global::BotTraversal.CoreV2.Host.StoreWriter.Summary(),   // RC173z1 rule 1
                    jit = global::BotTraversal.CoreV2.Host.JitWarmup.Summary()        // RC173z1 rule 2
                },
                rc173z = new
                {
                    turnsCarried = PortalAdmission.TurnsCarried, flipHolds = PortalAdmission.FlipHolds, maxTransfers = PortalAdmission.MaxTransfers,   // RC173z rules 1 / 2
                    doorIndex = new { builtAtStart = DoorLinkIndex.BuiltAtStart, builds = DoorLinkIndex.Builds, lazyScans = DoorLinkIndex.LazyScans, pruned = DoorLinkIndex.Pruned, links = DoorLinkIndex.Count, ms = Math.Round(DoorLinkIndex.BuildMs, 1) }   // RC173z rule 3
                },
                // RC191 (retirement plan section 4): what moved out of the legacy core - the crowd rules on PIT's own writes, the PIT
                // Follow hook of the moving-leader chase and the black box snapshots
                rc191 = new
                {
                    crowdTargets = global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.Targets, goToPointRefused = global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.GoToPointRefusals,
                    pitFollowWays = global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.PitFollowWays, pitFollowWaysRefused = global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.PitFollowWaysRefused,
                    followHook = global::BotTraversal.CoreV2.Follow.PitFollowHook.Active, followCalls = global::BotTraversal.CoreV2.Follow.PitFollowHook.Calls,
                    followApplied = global::BotTraversal.CoreV2.Follow.PitFollowHook.Applied, followErrors = global::BotTraversal.CoreV2.Follow.PitFollowHook.Errors,
                    snapshots = global::BotTraversal.CoreV2.Diagnostics.FollowerSnapshots.Written, snapshotErrors = global::BotTraversal.CoreV2.Diagnostics.FollowerSnapshots.Errors
                },
                rc173y = new { waitsBehindHolder = WaitsBehindHolder, teammateChaseHolds = global::BotTraversal.CoreV2.Follow.TrailHost.TeammateChaseHolds },   // RC173y rules 1 / 2
                rc173x = new { approachStraightProgress = ApproachStraightProgress, groupOverlapMoves = YieldController.GroupOverlapMoves },   // RC173x rules 1 / 2
                rc184 = new { yieldOwn = YieldReadiness.OwnAnswered, yieldLegacyAsked = YieldReadiness.LegacyAsked, pitContract = global::BotTraversal.CoreV2.Host.PitContract.Status, pitF4 = global::BotTraversal.CoreV2.Host.PitContract.ManualRegroups },   // item 13 A / C
                rc173w = new { ownAiReleases = OwnAiReleases, ownAiAssignRefused = OwnAiAssignRefused, crowdRefusals = YieldController.CoreV2CrowdRefusals, restThroughPlayer = YieldController.RestThroughPlayerRefusals, typeLookup = global::BotTraversal.CoreV2.Host.TypeLookup.Summary() },   // RC173w rules 1 / 2
                rc196 = new { restarts = Restarts, trailTeleportsAcross = TrailTeleportsAcross },   // RC196
                rc197 = new
                {
                    moveUps = MoveUps, moveUpsRefused = MoveUpsRefused, moveUpSpots = WaitSpotPlanner.MoveUpsPlanned, moveUpSpotsRefused = WaitSpotPlanner.MoveUpsRefused,
                    startGapP90 = Math.Round(PortalAdmission.StartGapP90(), 2), startGapSamples = PortalAdmission.StartGapSeconds.Count   // link free -> the waiting bot's start
                },   // RC197
                rc198 = new { targetsDeferred = TestBotTargets.TargetsDeferred, deferredSent = TestBotTargets.DeferredSent },
                rc199 = new { dropStalledLandings = DropStalledLandings, dropInsideOffLine = DropInsideOffLine },   // RC199: Drop landings stopped on the far side, inside-the-drop refused off its path   // RC198: test-tool targets held while the agent was on the link
                rc173t = new { laneBacktracksDropped = LaneBacktracksDropped, routeChained = RouteChained, routeChainsRefused = RouteChainsRefused },   // RC173t
                rc173s = new { jumpStandInsFirst = JumpStandInsFirst, jumpRunTakeoffs = JumpRunTakeoffs, jumpInPlaceStarts = JumpInPlaceStarts, jumpShortApproaches = JumpShortApproaches,
                               dropAheadStarts = DropAheadStarts, standInRoutesKept = StandInRoutesKept, standInHoldsSkipped = StandInHoldsSkipped },   // RC173s
                rc173r = new { behindBodiesIgnored = BehindBodiesIgnored, exitHolds = ExitHolds, sprintGuard = SprintGuard.Summary() },   // RC173r
                rc173q = new { turnsGiven = QueueTurnsGiven, admissionTurnsGiven = PortalAdmission.TurnsGiven, watchdogLineHoldTicks = WatchdogLineHoldTicks },   // RC173q
                rc173p = new { passageSprints = PassageSprints, runInBrakes = RunInBrakes },   // RC173p
                rc203 = new { intendedStops = IntendedStops, walkClimbs = WalkClimbs, jumpTakeoffsSkipped = JumpTakeoffsSkipped },   // RC203
                rc208 = new { dropLevelArrivals = DropLevelArrivals, chaseContactsSkipped = YieldController.ChaseContactsSkipped,
                              staleRefreshSeconds = global::BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy.StaleRefreshSeconds },   // RC208
                rc209 = new { chainsAlreadyJoined = PrivateLinkPublisher.ChainsAlreadyJoined, middleHolds = PortalAdmission.MiddleHolds, middleWaits = PortalAdmission.MiddleWaits,
                              retreatsOffNavMesh = WaitSpotPlanner.RetreatsOffNavMesh, belowStaging = BelowStagingFailures,
                              airborneHolds = global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.AirborneHolds,
                              doorsKeptOpen = global::BotTraversal.CoreV2.Follow.FollowerDoors.KeptOpen, doorsAssisted = global::BotTraversal.CoreV2.Follow.FollowerDoors.Assisted,
                              doorAssistsRefused = global::BotTraversal.CoreV2.Follow.FollowerDoors.AssistRefused },   // RC209
                rc210 = new { gaps = global::BotTraversal.CoreV2.Host.CoreV2Host.GapSummary(), gapLegsCrossed = GapLegsCrossed },   // RC210
                rc211 = new { bent = global::BotTraversal.CoreV2.Host.CoreV2Host.GapsBent, strides = global::BotTraversal.CoreV2.Host.CoreV2Host.GapStrides, tailChains = global::BotTraversal.CoreV2.Host.CoreV2Host.TailChains },   // RC211
                rc212 = new { endsStood = global::BotTraversal.CoreV2.Host.CoreV2Host.GapEndsStood },   // RC212
                rc213 = new { startGates = GapStartGates, crouchLate = GapCrouchLate, crouchFromLegs = global::BotTraversal.CoreV2.Host.CoreV2Host.CrouchFromLegs },   // RC213
                rc214 = LeaderPresence.Summary(),   // RC214: the leader's state, followers handed to the general bots
                rc215 = RemoteLearning.Summary(),   // RC215: Fika multiplayer learning
                rc237 = VaultNotice.Summary(),   // RC237: the game's vault notice for the vaults Bot Traversal starts (multiplayer observers)
                rc240 = new { fightKeeps = FightKeeps, why = new Dictionary<string, int>(FightKeepWhy), ends = new Dictionary<string, int>(FightKeepEnds),
                              fightSetAside = global::BotTraversal.CoreV2.Follow.TrailHost.FightSetAside, fightRetries = global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRetries },   // RC240: steps kept in a fight, set aside, retried
                rc238 = VaultNotice.SenderSummary(),   // RC238: the version of the notice that told, and the vault speed set before it
                rc220 = global::BotTraversal.CoreV2.Host.FallSpots.Summary(),   // RC220: fall spots cut out of the NavMesh
                rc219 = new { outOfMap = global::BotTraversal.CoreV2.Host.OutOfMapRescue.Summary(), asleepSuspends = AsleepSuspends },   // RC219: bodies back from outside the map, sleeping bodies left alone
                rc217 = HeldBodyGuard.Summary(),   // RC217: other mods' writes to a held body, ORBIT's support watch paused
                rc204 = new { alternatesOffFloor = AlternatesOffFloor, fellOffLane = WalkFellOff, fellOffRoutedOn = FellOffRoutedOn, fellOffTeleported = FellOffTeleported,
                              stepBeforeOwed = global::BotTraversal.CoreV2.Follow.TrailHost.StepBeforeOwed },   // RC204
                rc173o = new { grantsReturned = QueueGrantsReturned, admissionGrantsReturned = PortalAdmission.GrantsReturned, lineMoving = QueueLineMoving, dropAirborneExitSides = DropAirborneExitSides, dropTeleportsKeptBelow = DropTeleportsKeptBelow },   // RC173o
                rc173n = new { runUpHolds = RunUpHolds, runUpWaitsOut = RunUpWaitsOut, runUpRetreats = RunUpRetreats, retreatsRefused = WaitSpotPlanner.RetreatsRefused, retreatsOffNavMesh = WaitSpotPlanner.RetreatsOffNavMesh, runUpStandIns = RunUpStandIns, lineSplits = LineSplits, trailStandIns = global::BotTraversal.CoreV2.Follow.TrailHost.StandIns },   // RC173n
                rc173m = new { walksStartedInside = WalksStartedInside, recoveryRequeues = RecoveryRequeues, queueCrossingWaitSeconds = Math.Round(QueueCrossingWaitSeconds, 1) },   // RC173m
                orbitRouteTakeovers = OrbitRouteTakeovers,   // RC173b
                sainRouteTakeovers = SainRouteTakeovers,   // RC221
                rc221 = global::BotTraversal.CoreV2.Routing.SainRoutes.Summary(),   // RC221: SAIN's own routes
                rc222 = new { takeoverEnds = TakeoverEnds.Summary(), sainTurnHooks = MoverAdapters.SainTurnHooks, sainTurnSkips = MoverAdapters.SainTurnSkips },   // RC222
                rc223 = global::BotTraversal.CoreV2.Host.SleepingBodies.Summary(),   // RC223: leaks a sleeping body explains
                rc225 = global::BotTraversal.CoreV2.Host.OutOfMapRescue.ReturnedSummary(),   // RC225: falls another mover put back, their exits
                rc226 = new { moved = global::BotTraversal.CoreV2.Host.OutOfMapRescue.MovedSummary(), fallSpots = global::BotTraversal.CoreV2.Host.FallSpots.Rc226Summary() },   // RC226: bodies moved out of the map are not falls; unchecked cuts, older spot files
                rc269 = new { clipSpots = global::BotTraversal.CoreV2.Host.ClipSpots.Summary() },   // RC269: followers inside something solid on the NavMesh, spots cut out of it (RC270: or bodies lifted onto it)
                rc268 = new
                {
                    routeEndKept = global::BotTraversal.CoreV2.Follow.PitTrailDriver.RouteEndKept,
                    routeReplaced = global::BotTraversal.CoreV2.Follow.PitTrailDriver.RouteReplacedSpells,
                    obstacleLinks = global::BotTraversal.CoreV2.Topology.WalkPatches.ObstacleRefusals,
                    sidesCapped = global::BotTraversal.CoreV2.Topology.WalkPatches.SidesCapped
                },   // RC268: routes judged by the path's end; walk lanes over a vault's obstacle stay links; patch and bridge sides at most 0.6 m
                rc267 = new
                {
                    restops = global::BotTraversal.CoreV2.Crowd.ColumnHold.Restops,
                    throughRefused = global::BotTraversal.CoreV2.Crowd.ColumnHold.ThroughRefused,
                    pathQueries = global::BotTraversal.CoreV2.Crowd.ColumnHold.PathQueries,
                    restWayRefusals = global::BotTraversal.CoreV2.Crowd.YieldController.RestWayRefusals,
                    deepFlightLeads = global::BotTraversal.CoreV2.Crowd.YieldController.DeepFlightLeads
                },   // RC267: the player is on a way within 1 m; waits not walked on through the one ahead; rests look at the way walked; deeper flight walk-aheads
                rc266 = new
                {
                    perchSaves = global::BotTraversal.CoreV2.Crowd.YieldReadiness.PerchSaves,
                    playerHolds = global::BotTraversal.CoreV2.Crowd.ColumnHold.PlayerHolds
                },   // RC266: bodies standing on stairs that EFT called airborne may yield; followers wait before the player in a narrow way
                rc265 = new
                {
                    column = global::BotTraversal.CoreV2.Crowd.ColumnHold.Summary(),
                    chainRecruits = global::BotTraversal.CoreV2.Crowd.YieldController.ChainRecruits,
                    handBackStops = global::BotTraversal.CoreV2.Follow.PitTrailDriver.ColumnHandBackStops
                },   // RC265: teammates wait behind a teammate in a narrow way; the line behind a yield moves with it
                rc264 = new
                {
                    yield = global::BotTraversal.CoreV2.Crowd.YieldController.StepSummary(),
                    moverSnaps = TeleportGuard.MoverSnaps, respotsSkipped = TeleportGuard.RespotsSkipped
                },   // RC264: yields walked along their line, stair flights walked in one go, the game's mover snaps left alone
                rc263 = new
                {
                    doorsBeside = global::BotTraversal.CoreV2.Topology.WalkPatches.DoorsBeside, doorsCrossed = global::BotTraversal.CoreV2.Topology.WalkPatches.DoorsCrossed
                },   // RC263: a walk lane is kept off the NavMesh only by a door it passes through
                rc262 = new
                {
                    bridged = global::BotTraversal.CoreV2.Topology.WalkPatches.Bridged, bridges = global::BotTraversal.CoreV2.Topology.WalkPatches.Bridges,
                    narrowed = global::BotTraversal.CoreV2.Topology.WalkPatches.Narrowed, notTried = global::BotTraversal.CoreV2.Topology.WalkPatches.NotTried.Count,
                    testDoorWaits = global::BotTraversal.CoreV2.TestTools.TestBotTargets.DoorWaitsTotal
                },   // RC262: stair cracks bridged, narrow lanes patched with a fitted radius, test bots wait through door interactions
                rc261 = new { spawnEntries = global::BotTraversal.CoreV2.TestTools.SpawnEntryGuard.Summary() },   // RC261: the game's spawn calls skipped by F12 01b
                rc260 = new
                {
                    navPatches = global::BotTraversal.CoreV2.Topology.WalkPatches.Summary(),
                    trailSteps = global::BotTraversal.CoreV2.Follow.TrailHost.PatchedSteps,
                    demos = global::BotTraversal.CoreV2.Host.LiveDemonstrations.PatchedDemos
                },   // RC260: proven walk links built into the NavMesh; owed steps and demonstrations over them are plain walking
                rc259 = new
                {
                    exitOccupied = new { waits = ExitOccupiedWaits, wentOn = ExitOccupiedWentOn }, playerWayBacks = PlayerWayBacks,
                    stepClears = global::BotTraversal.CoreV2.Follow.TrailHost.StepClears, clear = YieldController.ClearSummary()
                },   // RC259: link exits kept clear, waiting steps give way to the player (RC260: the door leaf log removed)
                rc258 = new { linkYields = YieldController.LinkSummary() },   // RC258: collision yields over published walk links (RC260: the door state log removed)
                rc228 = new { watchdog = global::BotTraversal.CoreV2.Arbitration.LivenessWatchdog.Rc228Summary() },   // RC228: no soft-cap teleport loop for a follower's own logic
                rc232 = new
                {
                    offMeshHolds = OffMeshHolds, chained = OffMeshHoldsChained, onNavMesh = OffMeshHoldsOnNavMesh, timedOut = OffMeshHoldsTimedOut, released = OffMeshHoldsReleased,
                    jumpLandingLateralHeld = JumpLandingLateralHeld, dropAheadAtLip = DropAheadAtLip, dropInPlaceStill = DropInPlaceStill, dropBackSteps = DropBackSteps
                },   // RC232: off-NavMesh hold, Jump landing on the line, Drops without a back-step
                rc230 = new { standInsBackStepRefused = StandInsBackStepRefused, standInsOffNavMeshRefused = StandInsOffNavMeshRefused, vaultShortLeadIns = VaultShortLeadIns, gapPlanar = global::BotTraversal.CoreV2.Knowledge.LegChainPolicy.GapPlanar },   // RC230: stand-ins cross, longer gap legs, short Vault run-ins
                partials = Partials, alternates = Alternates, teleports = Teleports, unreachable = Unreachable,
                // RC171h: the crouch gait (holds started by agents / reached / gate timeouts / lost while walking / given back
                // at the exit / crossings walked crouched) and the pose guard (restores of every hold, refusals by writer)
                posture = new
                {
                    holds = PostureHolds, forcedHolds = PostureForcedHolds, reached = PostureReached, notReached = PostureNotReached, lost = PostureLost,
                    released = PostureReleased, crossed = PostureCrossed, forcedCrossed = PostureForcedCrossed,
                    reachP90 = Math.Round(P90(PostureReachSeconds), 3), reachSamples = PostureReachSeconds.Count,
                    guardHolds = MotionDriver.PoseHoldsStarted, restores = MotionDriver.PoseRestores, droppedDead = MotionDriver.PoseHoldsDropped,
                    refusals = MotionDriver.PoseGuardRefusals, layRefusals = MotionDriver.PoseLayRefusals, refusedBy = MotionDriver.PoseRefusalSources(),
                    bypasses = MotionDriver.PoseBypasses, crouchHidden = MotionDriver.CrouchHidden, guardPatches = PoseGuard.Patched
                },
                arbiter = new { decisions = ArbiterDecisions, results = ArbiterResults, late = ArbiterLate, staleReissues = FailureArbiter.StaleReissues },
                trail = new { assigned = TrailAssigned, chained = TrailChained, chainQueued = ChainQueued, stoppedShort = StoppedShortAdmissions },   // RC172a; RC172b2 stoppedShort
                stagingOccupied = new { waits = StagingOccupiedWaits, givenBack = StagingOccupiedReleases },   // RC250
                continuity = new { laneResumes = LaneResumes, postureRegates = PostureRegates, stagingUnreachable = StagingUnreachable,
                                   plannedNear = PlannedNearAdmissions, runInApproaches = RunInApproaches,   // RC172b3
                                   approachesFacingLink = ApproachesFacingLink, approachSprintReleases = ApproachSprintReleases },   // RC172c2; RC172c4
                linksOff = new { ticks = TicksWithoutLinks, resets = LinksOffResets },   // RC172b2: agents running with the links off
                admission = new { queued = Queued, granted = PortalAdmission.Granted, waitP90 = Math.Round(PortalAdmission.WaitP90(), 2), waitSamples = PortalAdmission.WaitSeconds.Count,
                                  gapP90 = Math.Round(PortalAdmission.GapP90(), 2), gapSamples = PortalAdmission.GapSeconds.Count,   // RC169b handoff gap
                                  queuePathChanged = QueuePathChanged,
                                  waitStops = WaitStops, waitsInPlace = WaitsInPlace, sharedLineJoins = SharedLineJoins, waitsOutOfRunIn = WaitsOutOfRunIn, teleportScansExempt = TeleportScansExempt, grantsYielded = PortalAdmission.GrantsYielded, approachesYielded = GrantsYieldedToCloser, waitsOutOfOtherLane = WaitsOutOfOtherLane, waitSprintReleases = WaitSprintReleases, cleared = LinesCleared,   /* RC172c5 */ dropped = PortalAdmission.Dropped, waitSpots = WaitSpotPlanner.Planned, waitSpotsRefused = WaitSpotPlanner.Refused,
                                  // RC169g: where wait spots came from, spots refused as a detour, and how Queue / Approach walked
                                  waitSpotsArrival = WaitSpotPlanner.FromArrival, waitSpotsAxis = WaitSpotPlanner.FromAxis, waitSpotsUnreachable = WaitSpotPlanner.Unreachable, waitSpotsLeadIn = WaitSpotPlanner.LeadInRefused, waitsOutOfOwnLeadIn = WaitsOutOfOwnLeadIn,   /* RC173i */
                                  routesNavMesh = RoutesNavMesh, routesStraight = RoutesStraight }
            });
        }

        /// <summary>
        /// RC169: the nearest other body in front of <paramref name="from"/> along <paramref name="direction"/> (planar,
        /// within 0.7 m of the line, about the same floor), up to <paramref name="maxMetres"/>; +inf when none.
        /// Every alive player counts (the player, PIT followers, bots).
        /// </summary>
        internal static float BodyAhead(BotOwner self, Vector3 from, Vector3 direction, float maxMetres)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) return float.PositiveInfinity;
            direction.Normalize();
            float best = float.PositiveInfinity;
            try
            {
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players == null) return best;
                Player me = self?.GetPlayer;
                foreach (Player other in players)
                {
                    if (other == null || ReferenceEquals(other, me)) continue;
                    Vector3 rel = other.Position - from;
                    if (Mathf.Abs(rel.y) > 1.5f) continue;
                    rel.y = 0f;
                    float along = Vector3.Dot(rel, direction);
                    if (along <= 0f || along > maxMetres) continue;
                    float lateral = (rel - direction * along).magnitude;
                    if (lateral <= 0.7f && along < best) best = along;
                }
            }
            catch { }
            return best;
        }

        /// <summary>RC169: planar distance of the nearest other body within <paramref name="radius"/> of a point; +inf when none.</summary>
        /// <summary>RC173q: the profile id of the nearest other body within <paramref name="radius"/> of the point (null: none).</summary>
        internal static string BodyNearId(BotOwner self, Vector3 point, float radius)
        {
            string id = null;
            float best = float.PositiveInfinity;
            try
            {
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players == null) return null;
                Player me = self?.GetPlayer;
                foreach (Player other in players)
                {
                    if (other == null || ReferenceEquals(other, me)) continue;
                    Vector3 rel = other.Position - point;
                    if (Mathf.Abs(rel.y) > 1.5f) continue;
                    rel.y = 0f;
                    float d = rel.magnitude;
                    if (d <= radius && d < best) { best = d; id = other.ProfileId; }
                }
            }
            catch { }
            return id;
        }

        /// <summary>RC173q rule 2: seconds since this bot's line last moved while its agent waits in it (NaN: not waiting).</summary>
        internal static float SinceLineMoved(BotOwner bot, float now)
            => bot != null && Agents.Count > 0 && Agents.TryGetValue(bot.ProfileId ?? string.Empty, out TraversalAgent a) ? a.SinceLineMoved(now) : float.NaN;

        /// <summary>
        /// RC173r rule 1: the nearest other body within <paramref name="radius"/> of the staging point that stands on this bot's
        /// way - not behind it along the link's planar direction (EntryWayPolicy.OnTheWay). behindIgnored: a body was there
        /// but behind the bot.
        /// </summary>
        internal static float BodyOnWay(BotOwner self, Vector3 point, float radius, Vector3 axis, out string id, out bool behindIgnored)
        {
            id = null; behindIgnored = false;
            float best = float.PositiveInfinity;
            try
            {
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players == null) return best;
                Player me = self?.GetPlayer;
                axis.y = 0f;
                bool hasAxis = axis.sqrMagnitude > 1e-4f;
                if (hasAxis) axis.Normalize();
                float selfAlong = me != null && hasAxis ? EntryWayPolicy.Along(me.Position.x, me.Position.z, point.x, point.z, axis.x, axis.z) : float.NaN;
                foreach (Player other in players)
                {
                    if (other == null || ReferenceEquals(other, me)) continue;
                    Vector3 rel = other.Position - point;
                    if (Mathf.Abs(rel.y) > 1.5f) continue;
                    rel.y = 0f;
                    float d = rel.magnitude;
                    if (d > radius) continue;
                    float along = hasAxis ? EntryWayPolicy.Along(other.Position.x, other.Position.z, point.x, point.z, axis.x, axis.z) : float.NaN;
                    if (!EntryWayPolicy.OnTheWay(along, selfAlong)) { behindIgnored = true; continue; }
                    if (d < best) { best = d; id = other.ProfileId; }
                }
            }
            catch { }
            return best;
        }

        /// <summary>
        /// RC250: as <see cref="BodyOnWay"/> (never a body behind along <paramref name="axis"/>), with the nearest body's planar
        /// speed and position (StagingOccupiedPolicy: a body standing still on the staging point occupies it).
        /// </summary>
        internal static float StillBodyOnWay(BotOwner self, Vector3 point, float radius, Vector3 axis, out string id, out float speed, out Vector3 at)
        {
            id = null; speed = float.NaN; at = point;
            float best = float.PositiveInfinity;
            try
            {
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players == null) return best;
                Player me = self?.GetPlayer;
                axis.y = 0f;
                bool hasAxis = axis.sqrMagnitude > 1e-4f;
                if (hasAxis) axis.Normalize();
                float selfAlong = me != null && hasAxis ? EntryWayPolicy.Along(me.Position.x, me.Position.z, point.x, point.z, axis.x, axis.z) : float.NaN;
                foreach (Player other in players)
                {
                    if (other == null || ReferenceEquals(other, me)) continue;
                    Vector3 rel = other.Position - point;
                    if (Mathf.Abs(rel.y) > 1.5f) continue;
                    rel.y = 0f;
                    float d = rel.magnitude;
                    if (d > radius || d >= best) continue;
                    float along = hasAxis ? EntryWayPolicy.Along(other.Position.x, other.Position.z, point.x, point.z, axis.x, axis.z) : float.NaN;
                    if (!EntryWayPolicy.OnTheWay(along, selfAlong)) continue;
                    Vector3 v = other.Velocity; v.y = 0f;
                    best = d; id = other.ProfileId; speed = v.magnitude; at = other.Position;
                }
            }
            catch { }
            return best;
        }

        /// <summary>RC250: the nickname of a living body by its profile id (for the log), or null.</summary>
        internal static string NicknameOf(string profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return null;
            try
            {
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players != null) foreach (Player p in players) if (p != null && p.ProfileId == profileId) return p.Profile?.Info?.Nickname;
            }
            catch { }
            return null;
        }

        internal static float BodyNear(BotOwner self, Vector3 point, float radius)
        {
            float best = float.PositiveInfinity;
            try
            {
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players == null) return best;
                Player me = self?.GetPlayer;
                foreach (Player other in players)
                {
                    if (other == null || ReferenceEquals(other, me)) continue;
                    Vector3 rel = other.Position - point;
                    if (Mathf.Abs(rel.y) > 1.5f) continue;
                    rel.y = 0f;
                    float d = rel.magnitude;
                    if (d <= radius && d < best) best = d;
                }
            }
            catch { }
            return best;
        }

        internal static float P90(List<float> values)
        {
            if (values == null || values.Count == 0) return -1f;
            var copy = new List<float>(values);
            copy.Sort();
            int i = (int)Math.Ceiling(0.9 * copy.Count) - 1;
            return copy[Math.Max(0, Math.Min(copy.Count - 1, i))];
        }
    }

    /// <summary>One agent per Core v2 bot. The decisions are AgentStateMachine's; this only wires them.</summary>
    internal sealed partial class TraversalAgent
    {
        internal readonly BotOwner Bot;
        internal AgentState State = AgentState.Idle;
        internal float StateEnteredAt, DistanceAtStateEntry;
        /// <summary>RC169: per-class link cooldown (a link area can only be hidden from a bot as a whole class).</summary>
        internal readonly float[] CooldownUntil = new float[LinkRules.CooldownSlots];   // RC171h: + the crouch Walk links
        internal int LastCrossedEdge = -1;
        internal float LastCrossedAt = -100f;
        internal float LastTeleportAt = -100f;   // RC172c5: the physical scan does not read a teleport as a leak

        // the crossing
        internal int EdgeId = -1;
        // RC175a: a leg-chain link (LegChainPolicy) being crossed leg by leg: the published link (its id is on the route) and
        // the leg now under way (EdgeId / edge are the leg's); -1 / null otherwise
        internal int ChainLinkId = -1;
        private int chainLeg = -1;
        private TraversalEdge chainLink;
        internal int LastCrossedChain = -1;
        /// <summary>The id the mover's route carries for this crossing: the leg chain's link, else the edge's own.</summary>
        private int RouteEdgeId => ChainLinkId >= 0 ? ChainLinkId : EdgeId;
        private TraversalEdge edge;
        private EdgeClass edgeClass = EdgeClass.Walk;
        private object path;   // RC173b: BotMover's AbstractBotPath, or ORBIT's movement state (AgentRoute)
        private Vector3[] pathCorners;
        private int startIndex = -1;
        private Vector3 staging, settle;
        // RC195: a temporary Drop's run-in and crouch point, copied when the trail step is taken (the edge object is shared)
        private List<V3> dropRunIn;
        private bool dropHasCrouch;
        private V3 dropCrouchAt;
        private Vector3? destination;
        private float executeStartedAt = -1f, attemptStartedAt, crossingStartedAt;
        private Vector3 executeFrom;   // RC256: where the body began the crossing (LandingStore)
        private bool executeFromKnown;
        private int attempts;
        private string trigger;
        private readonly WalkExecutor exec = new WalkExecutor();
        private readonly DropExecutor drop = new DropExecutor();      // RC169
        private Func<Vector3, float, float, bool> lowerLanding;      // RC173e: cached LowerLandingOk
        private readonly VaultClimbExecutor vault = new VaultClimbExecutor();   // RC170
        private MotionLease lease;
        private bool detourAfterApproach;
        private bool partial;                                         // RC169: finished by TreatAsPartial / unstick
        private bool blockedNow;                                      // RC169: another body in front during Execute
        private FailureCause? forced;                                 // RC169 test tool
        private bool forcedEpisode;                                   // RC170e: this crossing carried a forced failure

        // rejoin
        private ResumeStrategy strategy;
        private float rejoinStartedAt, strategyStartedAt, speedBefore, minSpeed, consumerWroteAt;
        private bool consumerWrote, rejoinExhausted;
        private bool relinked;          // RC168d
        private float relinkGap = -1f;
        private string strategiesTried;

        private float groundedSince = -1f, nextScanAt;
        /// <summary>RC173j: the body's vertical speed from its height (the Exit rule).</summary>
        private readonly VerticalSpeedMeter bodyVerticalSpeed = new VerticalSpeedMeter();
        /// <summary>RC173j: how far the body's movement turned one way during this crossing (Execute and Exit).</summary>
        // RC173k: TraversalApi events, raised once per crossing (a retry of the same crossing does not raise Started again)
        private bool apiStarted;
        private global::BotTraversal.Api.TraversalInfo apiInfo;

        private void ApiStart()
        {
            if (apiStarted) return;
            apiStarted = true;
            float planar = new Vector2(settle.x - staging.x, settle.z - staging.z).magnitude;
            apiInfo = new global::BotTraversal.Api.TraversalInfo
            {
                Kind = edge != null ? edge.Kind.ToString() : edgeClass.ToString(), Entry = staging, Exit = settle, LinkId = EdgeId,
                ExpectedSeconds = global::BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(edgeClass, planar)
            };
            global::BotTraversal.Api.ApiRegistry.RaiseStarted(Bot, apiInfo);
        }

        private void ApiEnd(bool ok)
        {
            if (!apiStarted) return;
            apiStarted = false;
            global::BotTraversal.Api.ApiRegistry.RaiseEnded(Bot, apiInfo, ok);
        }

        private static bool ActionState(Player p) { try { return MotionDriver.IsActionState(p.CurrentStateName); } catch { return false; } }   // RC173k
        private readonly Diagnostics.MotionQualityPolicy.TurnMeter crossingTurn = new Diagnostics.MotionQualityPolicy.TurnMeter();

        /// <summary>RC173j: the crossing's turn for its result line (a circle or a turn round counted once).</summary>
        private object TurnTrace()
        {
            bool circled = Diagnostics.MotionQualityPolicy.Circled(crossingTurn.MaxAbs);
            if (circled) AgentHost.CrossingsCircled++;
            return new { max = Math.Round(crossingTurn.MaxAbs, 0), net = Math.Round(crossingTurn.Net, 0), circled };
        }
        private float trackingStillSince = -1f;     // RC172b2: since when the Tracking body stands still (WalkPolicy.StoppedShort)
        private const float StillSpeed = 0.25f;
        private object lastScannedPath;   // RC173b
        private int lastScannedIndex = -2;
        private Vector3[] lastScannedCorners;   // RC170d: BotMover may reuse the path object for a new corner list
        internal Vector3[] LastScannedCorners => lastScannedCorners;   // RC173w rule 4: the route the last idle scan saw (leak context)
        private float ownAiSince = -1f;   // RC173w rule 2
        internal string OwnAiLogic;       // RC173w rule 2: the logic that took the body (v2.agent.ownAi)
        private bool chainStep;           // RC240: this trail step was handed on from the last one (the middle of a chain)
        private string fightKept;         // RC240: why the agent keeps the step the own logic would take (FightTraversalPolicy.Keeps)
        private float fightKeptSince = -1f;

        /// <summary>
        /// RC173w rule 2: true once the follower's own AI (OwnLogicPolicy.OwnAi) has driven the body for
        /// OwnAiReleasePolicy.TakeSeconds while this agent only tracks, queues for or approaches a trail step.
        /// </summary>
        private bool OwnAiTakes(float now)
        {
            if (!OwnAiReleasePolicy.Watches(Planned, State)) { ownAiSince = -1f; EndFightKeep("ended", now); return false; }
            if (!OwnAiReleasePolicy.Applies(TestBotTargets.GuardsRun(Bot.ProfileId))) { ownAiSince = -1f; EndFightKeep("ended", now); return false; }   // RC175b
            string logic = global::BotTraversal.CoreV2.Follow.OwnLogic.Of(Bot);
            if (!global::BotTraversal.CoreV2.Follow.OwnLogicPolicy.OwnAi(logic)) { ownAiSince = -1f; EndFightKeep("ownLogicGone", now); return false; }
            if (ownAiSince < 0f) ownAiSince = now;
            // RC240: a fight keeps a near step, and the middle of a chain is never given to an own logic that cannot walk it
            bool fighting = global::BotTraversal.CoreV2.Follow.PitTrailDriver.Fighting(Bot, now);
            float toStaging = Planar(Bot.Position, staging);
            bool off = !chainStep && BotMoverAdapter.TryPosition(Bot, out Vector3 at) && !OnPlainNavMesh(at, 0.35f, 0.4f);
            string keep = global::BotTraversal.CoreV2.Follow.FightTraversalPolicy.Keeps(fighting, State, toStaging, chainStep, off, now - ownAiSince);
            if (keep != null)
            {
                if (fightKept == null)
                {
                    fightKept = keep; fightKeptSince = now; AgentHost.FightKeeps++;
                    AgentHost.FightKeepWhy.TryGetValue(keep, out int k); AgentHost.FightKeepWhy[keep] = k + 1;
                    V2Log.Event("v2.agent.fightKeep", Bot, new
                    {
                        phase = "start", why = keep, edgeId = EdgeId, kind = edge?.Kind.ToString(), state = State.ToString(), logic, fighting,
                        distanceToStaging = Math.Round(toStaging, 2), body = Body()
                    });
                }
                return false;
            }
            EndFightKeep("givenBack", now);
            if (!OwnAiReleasePolicy.Releases(now - ownAiSince)) return false;
            OwnAiLogic = logic;
            return true;
        }

        /// <summary>RC240: the agent no longer keeps the step against the own logic (crossed, given back, or the own logic gone).</summary>
        private void EndFightKeep(string how, float now)
        {
            if (fightKept == null) return;
            AgentHost.FightKeepEnds.TryGetValue(how, out int n); AgentHost.FightKeepEnds[how] = n + 1;
            V2Log.Event("v2.agent.fightKeep", Bot, new
            {
                phase = "end", why = fightKept, how, edgeId = EdgeId, state = State.ToString(), seconds = Math.Round(now - fightKeptSince, 2)
            });
            fightKept = null; fightKeptSince = -1f;
        }

        internal void ForgetScan() { lastScannedPath = null; lastScannedIndex = -2; lastScannedCorners = null; nextScanAt = 0f; }
        internal void ForgetLookBack() { lookWatchUntil = -1f; }   // RC170h

        internal TraversalAgent(BotOwner bot) { Bot = bot; LedAtStart = PitFollowers.IsPit(bot); }

        /// <summary>RC214: the agent was made for a follower the player leads (its role is fixed for the agent's life).</summary>
        internal readonly bool LedAtStart;

        // RC168b: after a soft reset the agent only finishes the crossing it holds, then leaves.
        internal bool FinishOnly { get; private set; }
        internal bool HoldsBody => lease.Valid && AgentStateMachine.HoldsBody(State);
        internal int LeaseBotId => lease.Valid ? lease.BotInstanceId : 0;
        private string Id => Bot.ProfileId ?? string.Empty;

        // RC173: a general bot's agent (07 = AllNonPit; not a PIT follower, not a test bot) - fixed for the agent's life
        private int generalKnown;
        internal bool General { get { if (generalKnown == 0) generalKnown = GeneralBots.Tracks(Bot) ? 1 : 2; return generalKnown == 1; } }

        // RC242: a follower's own fight route (FightTraversalPolicy.ReadsOwnRoute) - read while its own moves may cross links,
        // and to the end of a crossing taken over on it
        private bool fightRoute;
        private bool ReadsOwnRoute => global::BotTraversal.CoreV2.Follow.FightTraversalPolicy.ReadsOwnRoute(General,
            !General && global::BotTraversal.CoreV2.Follow.PitTrailDriver.OwnRouteLinks(Bot), fightRoute && AgentRoute.SainRoute(path));

        /// <summary>RC244: a takeover on a follower's own fight route that ended before its crossing (why, and whether the fight still ran).</summary>
        private void NoteFightRouteEnd(AgentState from, string reason, float now)
        {
            global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRouteEnds++;
            V2Log.Event("v2.pit.fightLinkEnd", Bot, new
            {
                edgeId = EdgeId, from = from.ToString(), reason, seconds = Math.Round(now - crossingStartedAt, 2),
                distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2),
                ownLinks = global::BotTraversal.CoreV2.Follow.PitTrailDriver.OwnRouteLinks(Bot),
                fighting = global::BotTraversal.CoreV2.Follow.PitTrailDriver.Fighting(Bot, now),
                logic = global::BotTraversal.CoreV2.Follow.OwnLogic.Of(Bot)
            });
        }

        private void NoteFightRoute(TraversalEdge e, float now)
        {
            global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRouteTakeovers++;
            V2Log.Event("v2.pit.fightLink", Bot, new
            {
                edgeId = e.Id, kind = e.Kind.ToString(), cls = e.Class.ToString(), distanceToStaging = Math.Round(Planar(Bot.Position, PrivateLinkPublisher.U(e.StagingIn)), 2),
                logic = global::BotTraversal.CoreV2.Follow.OwnLogic.Of(Bot), body = Body()
            });
        }
        internal float LastIdleTickAt = -10f;
        internal Vector3 StagingPoint => staging;
        internal Vector3 SettlePoint => settle;
        internal EdgeClass CrossingClass => edgeClass;   // RC173i

        /// <summary>RC169: link classes this agent may use now (executors exist for Walk and Drop), cooldowns removed.</summary>
        internal int UsableClassMask(float now)
        {
            int mask = 0;
            if (now >= CooldownUntil[(int)EdgeClass.Walk]) mask |= 1 << (int)EdgeClass.Walk;
            if (now >= CooldownUntil[(int)EdgeClass.Drop]) mask |= 1 << (int)EdgeClass.Drop;
            if (now >= CooldownUntil[(int)EdgeClass.VaultClimb]) mask |= 1 << (int)EdgeClass.VaultClimb;   // RC170
            if (now >= CooldownUntil[(int)EdgeClass.Jump]) mask |= 1 << (int)EdgeClass.Jump;               // RC171
            if (now >= CooldownUntil[LinkRules.CrouchCooldownSlot] && AgentHost.CrouchOffAreas == 0) mask |= LinkRules.CrouchClassBit;   // RC171h
            return mask;
        }

        internal void BeginFinish(string reason, float now)
        {
            FinishOnly = true;
            V2Log.Event("v2.agent.finishing", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), reason, state = State.ToString(),
                along = Math.Round(Along, 2), corridor = Math.Round(Length, 2), body = Body(), navMesh = Gap()
            });
        }

        private float Along => edgeClass == EdgeClass.Drop ? drop.Along : edgeClass == EdgeClass.VaultClimb ? vault.Along : edgeClass == EdgeClass.Jump ? jump.Along : exec.Along;
        private float Length => edgeClass == EdgeClass.Drop ? drop.Length : edgeClass == EdgeClass.VaultClimb ? vault.Length : edgeClass == EdgeClass.Jump ? jump.Length : exec.Length;
        private float Fraction => edgeClass == EdgeClass.Drop ? drop.Fraction : edgeClass == EdgeClass.VaultClimb ? vault.Fraction : edgeClass == EdgeClass.Jump ? jump.Fraction : exec.Fraction;

        internal void Tick(float now)
        {
            WatchSnap(now);
            Player player = Bot.GetPlayer;
            TickPostureHold(now);   // RC171h: the crouch hold of Approach / Execute / Recover
            AgentScheduler.Section("watch");   // RC173x rule 4: where the slowest tick's time went
            var input = new AgentStateMachine.Input
            {
                State = State, Now = now, StateEnteredAt = StateEnteredAt, EdgeClass = edge != null ? edgeClass : EdgeClass.Walk,
                LearnedDuration = edge != null ? edge.LearnedDuration : 1f,
                // RC169f: a Walk follows its lane and may first walk to the lane's start; the time limit allows for both
                // RC171h: a crouch walk is slower and may wait at its gate (PosturePolicy.BudgetLength)
                CorridorLength = edge == null ? 0f : edgeClass == EdgeClass.Walk ? PostureBudget(WalkLane.WalkSpan(Planar(staging, settle), edge.Lane)) : Planar(staging, settle),
                DistanceAtStateEntry = DistanceAtStateEntry,
                Suspend = SuspendNow()
            };
            bool grounded = player.MovementContext != null && player.MovementContext.IsGrounded;
            // RC173i: in Exit a body resting by the settle point (the executor's own landing rule) is as good as grounded -
            // on a box top EFT's grounded flag flickers and the next chain step waited 0.53 - 0.57 s (raid 20261119-200217)
            // RC173j: the measured vertical speed (EFT's Velocity.y is not it for a bot), with the slope allowance
            float measuredVy = bodyVerticalSpeed.Update(player.Position.y, now);
            if (State == AgentState.Exit)
                grounded = AgentStateMachine.ExitSteady(grounded, VaultClimbPolicy.Rests(false, Planar(player.Position, settle), player.Position.y - settle.y), measuredVy, PlanarSpeed(player));
            if (grounded) { if (groundedSince < 0f) groundedSince = now; } else groundedSince = -1f;
            input.Grounded = grounded;
            input.GroundedStableFor = grounded ? now - groundedSince : 0f;
            float speed = PlanarSpeed(player);
            if (State == AgentState.Execute || State == AgentState.Exit) crossingTurn.Add(player.Velocity.x, player.Velocity.z, ActionState(player));   // RC173j; RC173k: not the action animation
            AgentScheduler.Section("body");   // RC173x rule 4
            TickPortal(now);                       // RC169: the body is reported to the link's line until 1 m past settle
            AgentScheduler.Section("portal");   // RC173x rule 4
            if (now < lookWatchUntil && (State == AgentState.Idle || State == AgentState.Tracking)) WatchLookBack(now);   // RC169c
            if (TickTicket(now)) return;           // RC169: a recovery step ran out of time; the arbiter chose the next one
            if (State == AgentState.Queue && TrySplitLine(now, speed)) return;   // RC173n: a Jump waiter takes the free stand-in link

            switch (State)
            {
                case AgentState.Idle:
                    if (now >= nextScanAt)
                    {
                        nextScanAt = now + 0.2f;
                        input.HasCrossing = Scan(now);
                        if (input.HasCrossing && input.Suspend != SuspendReason.None) { ClearCrossing(); input.HasCrossing = false; }
                    }
                    break;
                case AgentState.Tracking:
                {
                    input.HasCrossing = EdgeId >= 0;
                    input.PathStillContainsCrossing = StillOnPath(out bool pastStaging);
                    input.MoverPastStaging = pastStaging;
                    input.DistanceToStaging = WalkPolicy.StagingDistance(Planar(Bot.Position, staging), Bot.Position.y - staging.y);
                    input.TakeoverRadius = WalkPolicy.TakeoverRadius(speed);
                    // RC171b: a Jump is taken over a standing run-up before its takeoff point (raid 20261116-103339 #89)
                    if (edgeClass == EdgeClass.Jump && edge?.Jump != null)
                        input.TakeoverRadius = JumpPolicy.TakeoverRadius(input.TakeoverRadius, edge.Jump.Sprint,
                            Planar(staging, new Vector3(edge.Jump.RawStart.X, edge.Jump.RawStart.Y, edge.Jump.RawStart.Z)));
                    // RC170c: within the radius but a wall between the body and the staging point (raid 20261113-214038:
                    // #154 taken over 1.56 m away on the far side of a concrete fence, then walked into it head-on)
                    input.EntryLineBlocked = !pastStaging && input.DistanceToStaging <= input.TakeoverRadius && EntryLineBlocked();
                    if (input.EntryLineBlocked) NoteEntryLineBlocked(now);
                    // RC172b2: a trail step's mover that stopped short of the staging point
                    if (speed >= StillSpeed || trackingStillSince < 0f) trackingStillSince = speed >= StillSpeed ? -1f : now;
                    input.MoverStoppedShort = !pastStaging && trackingStillSince >= 0f &&
                        WalkPolicy.StoppedShort(Planned, now - trackingStillSince, input.DistanceToStaging);
                    // RC172b3: still on another floor than the staging point: the step is let go now, not after the budget
                    input.MoverStranded = !pastStaging && trackingStillSince >= 0f &&
                        WalkPolicy.Stranded(Planned, now - trackingStillSince, Planar(Bot.Position, staging), Bot.Position.y - staging.y);
                    if (input.MoverStranded) AgentHost.StagingUnreachable++;
                    // RC172b3: a near trail step is walked by the agent at once (no wait for BT's route to stop short)
                    input.MoverNearStaging = !pastStaging && WalkPolicy.PlannedNear(Planned, input.DistanceToStaging);
                    if (input.HasCrossing && input.PathStillContainsCrossing)
                        AdmitTracking(ref input, now, pastStaging || input.MoverStoppedShort || input.MoverNearStaging || (input.DistanceToStaging <= input.TakeoverRadius && !input.EntryLineBlocked));
                    break;
                }
                case AgentState.Queue:
                    TickQueue(ref input, now);
                    break;
                case AgentState.Approach:
                    TickApproach(ref input, now);
                    break;
                case AgentState.Execute:
                {
                    blockedNow = AgentHost.BodyAhead(Bot, Bot.Position, settle - staging, PortalAdmissionPolicy.BlockedMetres) <= PortalAdmissionPolicy.BlockedMetres;
                    ExecutorStatus status;
                    Vector3 dir;
                    bool doorHolding = false;
                    if (edgeClass == EdgeClass.Drop)
                    {
                        status = drop.Tick(player, now, blockedNow, lowerLanding ?? (lowerLanding = LowerLandingOk), out dir);   // RC173e
                        input.ExecutorFailure = drop.FailureReason;
                    }
                    else if (edgeClass == EdgeClass.VaultClimb)
                    {
                        // RC170d: a shut door on the travel line is opened before the run-in goes on (the Walk door rule)
                        DoorAction door = TickDoor(player, now, out string doorFailure);
                        if (doorFailure != null) { status = ExecutorStatus.Failed; dir = Vector3.zero; input.ExecutorFailure = doorFailure; }
                        else if (DoorPolicy.Holds(door)) { vault.HoldForDoor(now); status = ExecutorStatus.Running; dir = Vector3.zero; doorHolding = true; }
                        else
                        {
                            status = TickVault(player, now, out dir);   // RC170
                            input.ExecutorFailure = vault.FailureReason;
                        }
                        input.DoorHoldSeconds = doorHoldSeconds;
                    }
                    else if (edgeClass == EdgeClass.Jump)
                    {
                        // RC171: no door rule (a jump line passes no door); EFT's jump once inside the legacy takeoff window
                        status = TickJump(player, now, out dir);
                        input.ExecutorFailure = jump.FailureReason;
                    }
                    else
                    {
                        // RC169c: a shut door in the corridor is opened first; the body waits for it (RC169d: walks to the handle first)
                        DoorAction door = TickDoor(player, now, out string doorFailure);
                        if (doorFailure != null) { status = ExecutorStatus.Failed; dir = Vector3.zero; input.ExecutorFailure = doorFailure; }
                        else if (DoorPolicy.Holds(door)) { exec.HoldProgress(now); status = ExecutorStatus.Running; dir = Vector3.zero; doorHolding = true; }
                        else
                        {
                            exec.BlockedByBody = blockedNow;
                            if (Planned && !exec.HandoffArmed && now >= handoffScanAt) { handoffScanAt = now + 0.25f; ArmRunUpHandoff(); }   // RC173g: the leader's next step may come later
                            status = exec.Tick(player, now, out dir);
                            input.ExecutorFailure = exec.FailureReason;
                            if (TickPostureGate(now, ref status, ref input)) dir = Vector3.zero;   // RC171h: the crouch gate
                        }
                        input.DoorHoldSeconds = doorHoldSeconds;
                    }
                    AgentScheduler.Section("executor");   // RC173x rule 4: the Drop / Vault / Jump / Walk executor (with EFT's action calls)
                    // RC169 test tool: an armed attempted failure fires at its point of the crossing.
                    // RC170: never while EFT's Vault / Climb action may own the body.
                    if (forced.HasValue && status != ExecutorStatus.Failed && !(edgeClass == EdgeClass.VaultClimb && vault.NativeActive) && !(edgeClass == EdgeClass.Jump && jump.Started) &&   // RC171: not once the body left the ground
                        TestFailureInjector.ShouldFire(forced.Value, edgeClass == EdgeClass.Drop, now - attemptStartedAt, Fraction,
                            drop.Descended, drop.Phase == DropPhase.Landed, status == ExecutorStatus.Completed))
                    {
                        status = ExecutorStatus.Failed;
                        input.ExecutorFailure = "forced:" + forced.Value;
                        forced = null;
                    }
                    input.Executor = status;
                    float minWalk = edgeClass == EdgeClass.Drop && grounded ? DropPolicy.WalkOffMinSpeed : 0.7f;
                    float maxWalk = float.NaN;
                    Vector3 face = dir;
                    bool walkPrecision = false;   // RC173p
                    if (edgeClass == EdgeClass.Walk && status == ExecutorStatus.Running && !doorHolding && !postureWaiting && exec.Precision(player, dir, speed))
                    {
                        // RC170: the legacy WalkThrough precision gait (WalkPolicy.Precision): walk, sprint released, at most 0.65
                        if (MotionDriver.ReleaseSprint(lease)) { exec.SprintReleased = true; AgentHost.WalkPrecisionReleases++; }
                        exec.PrecisionSeconds += Time.deltaTime;
                        maxWalk = WalkPolicy.PrecisionSpeed;
                        walkPrecision = true;
                    }
                    if (edgeClass == EdgeClass.Walk && status == ExecutorStatus.Running && !doorHolding && !postureWaiting)
                    {
                        // RC173p: the gait into the run-up link this passage hands over to (HandoffGaitPolicy)
                        var gait = HandoffGaitPolicy.Of(exec.HandoffArmed, exec.HandoffSprintJump, exec.HandoffRunIn, exec.HandoffForward, walkPrecision,
                                                        PostureHolds && !postureDone && postureBeganAt >= 0f);
                        if (gait == HandoffGaitPolicy.Gait.Sprint)
                        {
                            MotionDriver.RequestSprint(lease);
                            if (handoffGaitAt != attemptStartedAt) { handoffGaitAt = attemptStartedAt; AgentHost.PassageSprints++; }
                        }
                        else if (gait == HandoffGaitPolicy.Gait.Brake)
                        {
                            MotionDriver.ReleaseSprint(lease);
                            maxWalk = float.IsNaN(maxWalk) ? HandoffGaitPolicy.RunInBrakeSpeed : Math.Min(maxWalk, HandoffGaitPolicy.RunInBrakeSpeed);
                            if (handoffGaitAt != attemptStartedAt) { handoffGaitAt = attemptStartedAt; AgentHost.RunInBrakes++; }
                        }
                    }
                    if (PosturePolicy.Holdable(edgeClass)) maxWalk = PostureSpeedCap(maxWalk);   // RC171h: crouched, at most 0.8 (RC193a: a Drop too)
                    bool preciseFacing = false;
                    if (edgeClass == EdgeClass.VaultClimb)
                    {
                        maxWalk = vault.SpeedCap;
                        // RC170c: the run-in faces the obstacle; the lead-in walks facing where it goes and faces the
                        // obstacle only for its last metres (RC170 walked backwards / sideways the whole lead-in)
                        if (vault.Phase == VaultPhase.RunIn || (vault.Phase == VaultPhase.LeadIn && LeadInFacesLink(vault.LeadInPoint, vault.Direction, vault.ToRunIn)))   // RC173g
                        { face = vault.Direction; preciseFacing = true; }
                        // RC172c2: on top, by the settle point, the way there flips about: keep the travel direction
                        else if (vault.Phase == VaultPhase.Settling && FacingPolicy.SettleKeepsTravel(Planar(player.Position, settle)))
                            face = vault.Direction;
                    }
                    if (edgeClass == EdgeClass.Jump)
                    {
                        // RC171: the run-up at full speed (the gait decides how fast), the walk back at the lead-in speed; the
                        // run-up faces the jump direction, the walk back faces where it goes until its last metres
                        if (!float.IsNaN(jump.SpeedCap)) { maxWalk = jump.SpeedCap; minWalk = jump.SpeedCap; }
                        if (jump.FacesJump || (jump.Phase == JumpPhase.LeadIn && LeadInFacesLink(jump.LeadInPoint, jump.Direction, jump.ToRunUp)))   // RC173g
                        { face = jump.Direction; preciseFacing = true; }
                    }
                    bool still = (edgeClass == EdgeClass.VaultClimb && (vault.NativeActive || dir.sqrMagnitude < 1e-6f)) ||   // RC170: EFT's action owns the body
                                 (edgeClass == EdgeClass.Jump && dir.sqrMagnitude < 1e-6f) ||                                    // RC171: landing
                                 (edgeClass == EdgeClass.Walk && postureWaiting) ||                                              // RC171h: stopped at the crouch gate
                                 (edgeClass == EdgeClass.Drop && dir.sqrMagnitude < 1e-6f);                                      // RC173l: landed past the settle point, standing
                    // RC173l: a Drop is walked off, never sprinted (DropDown #1000017: in at 5.45 m/s, 4.5 m past the settle point, off the next ledge)
                    if (edgeClass == EdgeClass.Drop && status == ExecutorStatus.Running && MotionDriver.ReleaseSprint(lease)) { drop.SprintReleases++; AgentHost.DropSprintReleases++; }
                    if (doorHolding && status == ExecutorStatus.Running) DriveAtDoor(now);   // RC169d: approach the handle, or hands off
                    else if (status == ExecutorStatus.Running && still)
                    {
                        if (edgeClass == EdgeClass.VaultClimb && vault.TurnInPlace && !vault.NativeActive) TurnInPlaceTick(now);   // RC172a2
                        else HoldTravelLook(now);   // RC172c2: the look stays on the travel line while EFT's action / the flight owns the body
                    }
                    else if (status == ExecutorStatus.Running && !MotionDriver.Move(lease, dir, minWalk, maxWalk))
                    {
                        input.Executor = ExecutorStatus.Failed;
                        input.ExecutorFailure = "motionRejected";
                    }
                    else if (status == ExecutorStatus.Running)
                    {
                        MotionDriver.Face(lease, face);
                        TurnFacing(face, preciseFacing, now);   // RC170c: the body turns even where the steering is someone else's
                    }
                    if (EdgeId >= 0) PortalAdmission.ReportZone(Line, Id, PortalZone.Crossing, -Length, Along, now);   // RC172c5: the shared line
                    break;
                }
                case AgentState.Exit:
                {
                    if (offMeshHoldSince >= 0f) { MotionDriver.Stop(lease, StopIntent.ArrivedAtWaitSpot); break; }   // RC232 rule A: held still
                    Vector3 axis = settle - staging;
                    if (axis.sqrMagnitude > 1e-4f) MotionDriver.Move(lease, axis);
                    break;
                }
                case AgentState.Rejoin:
                    if (speed < minSpeed) minSpeed = speed;
                    if (!consumerWrote && AgentRoute.ConsumerWrote(Bot, path, strategyStartedAt)) { consumerWrote = true; consumerWroteAt = now; }   // RC173b: or ORBIT's update
                    if (!consumerWrote && now - strategyStartedAt > WalkPolicy.AdvanceCornerWaitSeconds)
                        ApplyStrategy(WalkPolicy.NextResume(strategy), now);
                    input.ConsumerWroteInput = consumerWrote;
                    input.RejoinExhausted = rejoinExhausted;
                    break;
                case AgentState.Recover:
                    input.RecoverActive = TickRecover(now);
                    // RC169b: the unstick reached its end and already moved on (Exit, or routed around). Deciding on the
                    // stale Recover input released the body held in Exit ("ladderApplied", raid 20261113-095714) and
                    // the mover walked the old route back to the same link.
                    if (State != AgentState.Recover) return;
                    break;
            }
            AgentScheduler.Section("state");   // RC173x rule 4: the state's own work (the rest of the tick is "decide")

            TickExitClear(ref input, now);   // RC259: the far end occupied / the player touching a waiting step (ExitClearPolicy)
            input.OwnAiTook = OwnAiTakes(now);   // RC173w rule 2
            input.OwnAiDriving = ownAiSince >= 0f && fightKept == null;   // RC240: a kept step is the agent's (its stall and time limits apply)
            AgentStateMachine.Decision d = AgentStateMachine.Decide(input);
            AgentScheduler.Section("decision");   // RC173y rule 3: the state machine alone (the transition follows)
            if (d.Reason == OwnAiReleasePolicy.Reason && d.Next == AgentState.Idle)
            {
                AgentHost.OwnAiReleases++;
                V2Log.Event("v2.agent.ownAi", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), state = State.ToString(), logic = OwnAiLogic,
                    seconds = Math.Round(now - ownAiSince, 2), distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2), body = Body()
                });
                ownAiSince = -1f;
            }
            if (d.Next != State || d.Failure) Transition(d, now, speed);
        }

        /// <summary>
        /// RC172b2: only death suspends a crossing. Combat no longer does (the player's request after raid 20261117-150620:
        /// teammates come along over a van while the player fights from behind it; a test bot's run crosses in a fight too).
        /// </summary>
        private SuspendReason SuspendNow()
        {
            try
            {
                if (Bot.IsDead) return SuspendReason.Dead;
                // RC219: a body put to sleep by another mod (its game object switched off) starts no crossing
                SuspendReason why = AgentStateMachine.SuspendFor(false, BodyAwake());
                if (why == SuspendReason.Asleep && !asleepSeen) { asleepSeen = true; AgentHost.AsleepSuspends++; }
                else if (why != SuspendReason.Asleep) asleepSeen = false;
                return why;
            }
            catch { }
            return SuspendReason.None;
        }

        private bool asleepSeen;

        private bool BodyAwake()
        {
            Player p = Bot.GetPlayer;
            return p == null || p.gameObject == null || p.gameObject.activeInHierarchy;
        }

        // ---------------- path ----------------

        private bool Scan(float now)
        {
            int usable = UsableClassMask(now);
            if (usable == 0) return false;
            if (!AgentRoute.TryGet(Bot, General, ReadsOwnRoute, out object p, out Vector3[] corners, out int index)) { lastScannedPath = null; lastScannedCorners = null; return false; }   // RC173b; RC242
            if (ReferenceEquals(p, lastScannedPath) && ReferenceEquals(corners, lastScannedCorners) && index == lastScannedIndex) return false;
            lastScannedPath = p; lastScannedIndex = index; lastScannedCorners = corners;
            int at = PrivateLinkPublisher.FindPair(corners, index, usable, out int id);
            if (at < 0 || !PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge e)) return false;
            if (General && GeneralBots.IsQuarantined(id)) { GeneralBots.QuarantineRefusals++; return false; }   // RC173: it stranded a general bot this raid
            if (General) GeneralBots.Takeovers++;   // RC173b
            fightRoute = !General && !Planned && AgentRoute.SainRoute(p);   // RC242: a follower's own fight route over a link
            if (fightRoute) NoteFightRoute(e, now);
            EdgeId = id; edge = e; edgeClass = e.Class; path = p; pathCorners = corners; startIndex = at;
            staging = PrivateLinkPublisher.U(e.StagingIn); settle = PrivateLinkPublisher.U(e.SettleOut);
            ClearDropRunIn();   // RC195: a published link has none
            BeginLegChain(e);   // RC175a: a leg chain starts with its first leg (the link's staging, the leg's settle)
            destination = AgentRoute.Destination(Bot, p, corners);   // RC173b
            if (AgentRoute.OrbitRoute(p)) AgentHost.OrbitRouteTakeovers++;
            else if (AgentRoute.SainRoute(p)) AgentHost.SainRouteTakeovers++;   // RC221
            else if (p is global::BotTraversal.Api.ExternalRoute er) global::BotTraversal.Api.ExternalMovers.NoteTakeover(er);   // RC173l
            attempts = 0; trigger = null; executeStartedAt = -1f; detourAfterApproach = false;
            return true;
        }

        /// <summary>
        /// RC222: a general bot's takeover ended before its crossing started (raid 20261205-140439: 13 of 14 takeovers on SAIN's
        /// route ended so, with no trace). Counted by reason and route; the first ones of the raid are written as events.
        /// </summary>
        private void NoteTakeoverEnd(AgentState from, string reason, float now)
        {
            try
            {
                if (fightRoute && executeStartedAt < 0f) NoteFightRouteEnd(from, reason, now);   // RC244
                if (!TakeoverEndPolicy.Counts(General, executeStartedAt >= 0f, from.ToString())) return;
                bool routeNow = AgentRoute.TryGet(Bot, General, ReadsOwnRoute, out object p, out Vector3[] corners, out int index);
                bool onRoute = routeNow && PrivateLinkPublisher.FindPair(corners, index, edgeClass, out int id) >= 0 && id == RouteEdgeId;
                string kind = TakeoverEndPolicy.Route(path != null, AgentRoute.ExternalRoute(path), AgentRoute.SainRoute(path), AgentRoute.OrbitRoute(path));
                TakeoverEnds.Note(Bot, EdgeId, from.ToString(), reason, kind, Planar(Bot.Position, staging), now - crossingStartedAt,
                    SainRoutes.Drives(Bot), routeNow, onRoute);
            }
            catch { }
        }

        /// <summary>The mover still follows a path over this link (re-anchors when it re-pathed over the same link).</summary>
        private bool StillOnPath(out bool pastStaging)
        {
            pastStaging = false;
            if (Planned) return TrailHost.StillWanted(Bot, EdgeId);   // RC172a: on no path; the trail's current step
            if (Rescuing) return true;   // RC174: a rescue's edge is on no path either; the agent holds it
            if (!AgentRoute.TryGet(Bot, General, ReadsOwnRoute, out object p, out Vector3[] corners, out int index)) return false;   // RC173b; RC242
            if (!ReferenceEquals(p, path) || !ReferenceEquals(corners, pathCorners))
            {
                int at = PrivateLinkPublisher.FindPair(corners, index, edgeClass, out int id);
                if (at < 0 || id != RouteEdgeId) return false;   // RC175a: a leg chain's link
                path = p; pathCorners = corners; startIndex = at;
                destination = AgentRoute.Destination(Bot, p, corners) ?? destination;
            }
            if (index > startIndex + 1) return false;      // the mover is already past the link
            pastStaging = index > startIndex;
            return true;
        }

        /// <summary>
        /// RC169b: while queued or approaching, the mover was given a new route that no longer runs over this link (a
        /// new destination). Raid 20261113-095714: a re-targeted bot kept its place in line and still crossed #41. A
        /// re-path over the same link re-anchors; no route at all is not a change (the lease may hold the mover).
        /// </summary>
        private bool RouteLeftLink()
        {
            if (Planned) return !TrailHost.StillWanted(Bot, EdgeId);   // RC172a
            if (Rescuing) return false;   // RC174
            if (!AgentRoute.TryGet(Bot, General, ReadsOwnRoute, out object p, out Vector3[] corners, out int index)) return false;   // RC173b; RC242
            if (ReferenceEquals(p, path) && ReferenceEquals(corners, pathCorners)) return false;
            int at = PrivateLinkPublisher.FindPair(corners, index, edgeClass, out int id);
            // RC173s: the route over the Jump a stand-in link replaced is still this crossing (raid 20261120-211118: Knight's route
            // kept #89, so every switch to Vault #126 ended at once in "pathChanged" and Knight went back to #89, three times)
            if (at < 0 && standInFor >= 0) at = PrivateLinkPublisher.FindPair(corners, index, EdgeClass.Jump, out id);
            if (at >= 0 && id != RouteEdgeId && id == standInFor) { if (!ReferenceEquals(corners, pathCorners)) AgentHost.StandInRoutesKept++; path = p; pathCorners = corners; return false; }
            if (at < 0 || id != RouteEdgeId) return true;   // RC175a: a leg chain's link
            path = p; pathCorners = corners; startIndex = at;
            destination = AgentRoute.Destination(Bot, p, corners) ?? destination;
            return false;
        }

        // ---------------- transitions ----------------

        private void Transition(AgentStateMachine.Decision d, float now, float speed)
        {
            AgentState from = State;
            if (d.Failure) { Failure(d.FailureReason, now); return; }
            switch (d.Next)
            {
                case AgentState.Tracking:
                    crossingStartedAt = now;
                    trackingStillSince = -1f;   // RC172b2
                    Enter(AgentState.Tracking, now, Planar(Bot.Position, staging));
                    return;
                case AgentState.Queue:
                    EnterQueue(d.Reason, now);
                    return;
                case AgentState.Approach:
                    // RC169: admitted from the line (the crossing is reserved for this bot).
                    if (!EnsureLease(now)) return;
                    bool stoppedShort = from == AgentState.Tracking && (d.Reason == "moverStoppedShort" || d.Reason == "plannedNear");   // RC172b2; RC172b3
                    if (stoppedShort && d.Reason == "plannedNear") AgentHost.PlannedNearAdmissions++;
                    else if (stoppedShort) AgentHost.StoppedShortAdmissions++;
                    // RC172b3: a Vault / Climb is approached at its run-in point (the run-up on the way in, not walked back to)
                    // RC173j: a Jump at its run-up point (raid 20261119-214635 #1000008: approached the takeoff point, walked 1.6 m back)
                    Vector3? runIn = edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : edgeClass == EdgeClass.Jump ? JumpRunUpPoint() : null;
                    EnterApproach(now, runIn, 0f);
                    approachEndsAtVia = runIn.HasValue;
                    if (runIn.HasValue) { AgentHost.RunInApproaches++; if (edgeClass == EdgeClass.Jump) AgentHost.RunUpApproaches++; }
                    V2Log.Event("v2.agent.admitted", Bot, new
                    {
                        edgeId = EdgeId, kind = edge?.Kind.ToString(), reason = d.Reason, planned = Planned,   // RC172b2
                        waited = stoppedShort ? 0.0 : Math.Round(now - queueEnteredAt, 2),
                        distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2),
                        route = RouteInfo(Bot.Position)   // RC169g: the NavMesh route back to the staging point
                    });
                    return;
                case AgentState.Execute:
                {
                    // Back at the staging point after a failure: route around from the NavMesh, not mid-corridor.
                    if (detourAfterApproach) { ReturnDetour(now); return; }
                    if (!EnsureLease(now)) return;
                    // RC173s rule 3: a Jump this body cannot run up forward from here goes over its stand-in link at once (no walk back)
                    if (edgeClass == EdgeClass.Jump && TakeStandInFirst(now)) return;
                    AgentScheduler.Section("enter.lease");   // RC173y rule 3: where the first Vault's 91 ms went
                    if (AgentHost.FirstExecuteOf(edgeClass)) AgentScheduler.NoteFirstUse();
                    // RC169 test tool: an armed failure is taken at the takeover; a no-attempt one fires here.
                    if (!forced.HasValue && TestBotRoster.IsTest(Bot) && TestFailureInjector.TryTake(out FailureCause f))
                    {
                        if (FailureLadder.ClassOf(f) == FailureClass.NoAttempt) { Failure("forced:" + f, now); return; }
                        forced = f;
                        forcedEpisode = true;   // RC170e: a test-forced failure is not a link verdict (outcome ledger)
                    }
                    attempts++;
                    trigger = d.Reason;
                    attemptStartedAt = now;
                    if (executeStartedAt < 0f) { executeStartedAt = now; executeFromKnown = BotMoverAdapter.TryPosition(Bot, out executeFrom); crossingTurn.Reset(); AgentHost.Started++; if (General) GeneralBots.AgentsStarted++; }   // RC173b
                    ResetFacing();   // RC170c
                    if (edgeClass == EdgeClass.Drop) drop.Begin(staging, settle, dropRunIn, dropHasCrouch, dropCrouchAt, Bot.Position, now);   // RC195: the run-in
                    else if (edgeClass == EdgeClass.VaultClimb) vault.Begin(edge, staging, settle, Bot.GetPlayer, now);   // RC170
                    else if (edgeClass == EdgeClass.Jump) jump.Begin(edge, staging, settle, Bot.GetPlayer, now, jumpHasStandIn);   // RC171; RC173s: forward only
                    else
                    {
                        if (postureEdge != EdgeId) ChoosePosture(now);                              // RC171h
                        exec.Pose = PostureHolds && !postureDone ? postureRequired : PosturePolicy.Standing;   // RC171h: the crouch capsule
                        exec.Begin(staging, settle, LegChainPolicy.WalkLine(edge), LegChainPolicy.IsGapLeg(edge), edge != null && edge.HasCrouchFrom,
                                   edge != null ? edge.CrouchFrom : default(V3), Bot.Position, now, Bot.GetPlayer);   // RC169f: the learned lane; RC213: a gap leg's tested line
                        handoffScanAt = now + 0.25f; ArmRunUpHandoff();                              // RC173g
                        BeginPostureGate();                                                         // RC171h
                        exec.SpeedAtBegin = speed; exec.SprintAtBegin = MotionDriver.IsSprinting(Bot);   // RC170
                    }
                    AgentScheduler.Section("enter.begin");   // RC173y rule 3: the executor's Begin
                    ResetDoor();   // RC169c
                    if (EdgeId >= 0) PortalAdmission.Start(Line, Id);   // RC172c6: begun - the grant is no longer given up
                    if (ticket.Valid) StepOutcome(true, "reExecuting", now);
                    ApiStart();   // RC173k: TraversalApi.TraversalStarted
                    AgentScheduler.Section("enter.api");   // RC173y rule 3: the TraversalApi listeners (other mods' code)
                    V2Log.Event("v2.agent.crossing", Bot, new
                    {
                        edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), attempt = attempts, trigger = d.Reason,
                        planned = Planned,   // RC172b2: a trail step (else the bot's own route: a fight, a chase)
                        startedInside = startedInside,   // RC173j / RC173m: the approach found the body already inside the Drop / Walk passage
                        distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2), speed = Math.Round(speed, 2),
                        corridor = Math.Round(Length, 2), drop = edgeClass == EdgeClass.Drop ? Math.Round(staging.y - settle.y, 2) : 0,
                        sprinting = MotionDriver.IsSprinting(Bot),   // RC170
                        vault = edgeClass == EdgeClass.VaultClimb ? VaultBegin() : null,   // RC170
                        jump = edgeClass == EdgeClass.Jump ? JumpBegin() : null,           // RC171
                        posture = PostureTrace(),                                          // RC171h
                        trackedSeconds = Math.Round(now - crossingStartedAt, 2), forced = forced?.ToString(),
                        staging = V(staging), settle = V(settle), body = Body(),
                        approachFacedLink = from == AgentState.Approach && approachFacedLink,   // RC172c2: the approach backed up / lined up facing the link
                        approachSprintReleases = from == AgentState.Approach || from == AgentState.Queue ? approachSprintReleases : 0,   // RC172c4: sprint turned off on the way in
                        // RC169f: the lane the Walk executor follows and whether the body must first reach its start
                        runIn = edgeClass == EdgeClass.Drop ? DropRunInTrace() : null,   // RC195
                        lane = edgeClass != EdgeClass.Walk ? null : new
                        {
                            points = exec.LanePoints, learned = edge?.Lane != null ? edge.Lane.Count : 0, length = Math.Round(exec.Length, 2),
                            skippedBehind = exec.SkippedBehind,   // RC172b3
                            hairpinsRemoved = exec.HairpinsRemoved,   // RC173j
                            backtracksDropped = exec.BacktracksDropped,   // RC173t rule 1
                            entryGate = exec.EntryGateAtBegin, entryDistance = Math.Round(exec.EntryDistanceAtBegin, 2), firstGate = exec.GateVertex,
                            blockedSegment = exec.LaneBlockedSegment, blockedAt = Math.Round(exec.LaneBlockedAt, 2), blocker = exec.LaneBlocker,
                            startGate = exec.StartGate, crouchArc = float.IsNaN(exec.CrouchArc) ? (double?)null : Math.Round(exec.CrouchArc, 2)   // RC213
                        }
                    });
                    AgentScheduler.Section("enter.event");   // RC173y rule 3: the v2.agent.crossing payload
                    Enter(AgentState.Execute, now, Planar(Bot.Position, staging));
                    return;
                }
                case AgentState.Exit:
                    EndPostureHold("pastExit");   // RC171h: the walk is past the exit; stand again
                    Enter(AgentState.Exit, now, 0f);
                    return;
                case AgentState.Rejoin:
                    if (OffMeshHoldWaits(now)) { Enter(AgentState.Exit, now, 0f); return; }   // RC232 rule A: between two asks of the trail
                    if (ContinueTrail(now, speed)) { EndOffMeshHold(OffMeshHoldPolicy.Chained, now); return; }   // RC172a: the next trail step within 2 m (or back to the NavMesh), bot still held
                    if (HoldOffMesh(now)) return;   // RC232 rule A: off the NavMesh with nothing to go on with: held where it stands
                    speedBefore = speed; minSpeed = speed;
                    LastCrossedEdge = EdgeId; LastCrossedChain = ChainLinkId; LastCrossedAt = now;
                    // RC168d: re-anchor BotMover at the body first, or its first frame back pulls the bot to the
                    // point before the corridor (method_12 / FindBetterPosition use the stale link).
                    relinked = BotMoverAdapter.Relink(Bot, out relinkGap);
                    if (relinked) AgentHost.Relinks++; else AgentHost.RelinkMisses++;
                    EndPostureHold("rejoin");   // RC171h
                    AgentHost.Suppress(Bot, false);
                    MotionDriver.Release(lease, true);
                    lease = default(MotionLease);
                    BeginSnapWatch(now, relinked, relinkGap);
                    rejoinStartedAt = now; consumerWrote = false; consumerWroteAt = -1f; rejoinExhausted = false; strategiesTried = string.Empty;
                    bool samePath = AgentRoute.TryGet(Bot, General, ReadsOwnRoute, out object p, out Vector3[] corners, out _) &&   // RC173b; RC242
                                    ReferenceEquals(p, path) && ReferenceEquals(corners, pathCorners);
                    if (ticket.Valid) StepOutcome(true, partial ? "partialSettled" : "settled", now);
                    Enter(AgentState.Rejoin, now, 0f);
                    // RC172a: a trail step's path ended at its staging point: the follow run is asked for the next target
                    ApplyStrategy(Planned ? ResumeStrategy.ReissueDestination : WalkPolicy.FirstResume(samePath, samePath, corners != null ? corners.Length : 0, startIndex + 1), now);
                    return;
                case AgentState.Idle:
                    NoteTakeoverEnd(from, d.Reason, now);   // RC222: a general takeover that ends before its crossing starts
                    if (from == AgentState.Rejoin) { Crossed(d.Reason, now); return; }
                    if (from == AgentState.Tracking && d.Reason == "pathChanged") { LeavePortal("pathChanged"); ClearCrossing(); Enter(AgentState.Idle, now, 0f); return; }
                    if ((from == AgentState.Queue || from == AgentState.Approach) && d.Reason == "pathChanged") AgentHost.QueuePathChanged++;   // RC169b
                    if (d.Reason == StagingOccupiedPolicy.Reason) AgentHost.StagingOccupiedReleases++;   // RC250: given back uncounted
                    Release(d.Reason, now, false);
                    return;
                default:
                    Enter(d.Next, now, 0f);
                    return;
            }
        }

        private void ApplyStrategy(ResumeStrategy s, float now)
        {
            while (true)
            {
                strategy = s;
                strategyStartedAt = now;
                strategiesTried += (strategiesTried.Length > 0 ? ">" : "") + s;
                switch (s)
                {
                    case ResumeStrategy.AdvanceCorner:
                        if (AgentRoute.AdvanceCorner(Bot, path, pathCorners, startIndex)) { AgentHost.AdvanceCornerResumes++; return; }   // RC173b: startIndex + 2 (BotMover or ORBIT)
                        s = WalkPolicy.NextResume(s);
                        continue;
                    case ResumeStrategy.ReissueDestination:
                        BotMoverAdapter.MarkNotMoving(Bot);
                        if (Reissue()) { AgentHost.ReissueResumes++; return; }
                        s = WalkPolicy.NextResume(s);
                        continue;
                    default:
                        rejoinExhausted = true;
                        return;
                }
            }
        }

        /// <summary>Ask the consumer for its destination again (the test tool's own call, or BotMover's target).</summary>
        private bool Reissue()
        {
            if (TestBotTargets.Reissue(Bot)) return true;
            if (global::BotTraversal.CoreV2.Follow.PitTrailDriver.Reissue(Bot, Planned)) return true;   // RC172b: the trail's next step, else PIT follows (RC172b2: a fresh route)
            // RC173b: ORBIT owns this general bot's destination and re-plans by itself; BotMover is not asked (it would fight ORBIT)
            // RC173l: a mover registered through TraversalApi is resumed toward its destination (ExternalMovers.Tick)
            if (General && path is global::BotTraversal.Api.ExternalRoute er) return global::BotTraversal.Api.ExternalMovers.Reissue(Bot, er);
            // RC221: SAIN owns this general bot's destination as well and re-plans by itself (now over the links)
            if ((General || fightRoute) && AgentRoute.SainRoute(path)) { SainRoutes.ReissuesLeftToSain++; return true; }   // RC242: a follower's fight route too
            if (General && AgentRoute.OrbitRoute(path)) { OrbitRoutes.ReissuesLeftToOrbit++; return true; }
            if (!destination.HasValue) return false;
            try
            {
                using (TestBotMotionGuard.Issue())
                using (NavQueryObserver.Scope(AgentHost.VisibleAreas(Bot, false)))
                    // RC169c: force - the same target without it keeps the old path (BotPathController.IsSameWay)
                    return Bot.GoToPoint(destination.Value, true, -1f, false, false, true, false, true) != UnityEngine.AI.NavMeshPathStatus.PathInvalid;
            }
            catch { return false; }
        }

        // RC169c: the link just crossed, watched for a short while after the crossing
        private float lookWatchUntil = -1f;
        private int lookEdge = -1;
        private Vector3 lookStaging, lookSettle;

        /// <summary>
        /// RC169c: right after a crossing, if the mover's next corner lies back across that link (its entry, or the
        /// top of a drop), ask for the destination again with a new path, once. Raid 20261113-110528: after an
        /// alternate link the mover kept its old path to the first link's top; the bot turned back under the ledge
        /// and was re-anchored by BotMover until the stuck tool teleported it up.
        /// </summary>
        private void WatchLookBack(float now)
        {
            if (!AgentRoute.TryGet(Bot, General, ReadsOwnRoute, out _, out Vector3[] corners, out int index) || corners == null || index < 0 || index >= corners.Length) return;   // RC173b; RC242
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 body)) return;
            Vector3 next = corners[index];
            if (!WalkPolicy.IsLookBack(next.x, next.y, next.z, body.y, lookStaging.x, lookStaging.z, lookSettle.x, lookSettle.z)) return;
            lookWatchUntil = -1f;
            AgentHost.LookBacks++;
            AgentState was = State;
            if (State == AgentState.Tracking) { LeavePortal("lookBack"); ClearCrossing(); Enter(AgentState.Idle, now, 0f); }
            BotMoverAdapter.MarkNotMoving(Bot);
            bool reissued = Reissue();
            V2Log.Event("v2.agent.lookBack", Bot, new
            {
                edgeId = lookEdge, state = was.ToString(), index, corners = corners.Length, next = V(next), body = V(body), reissued
            });
        }

        /// <summary>RC170e: the crossing result into Core v2's own outcome ledger (never a test-forced failure, never without an Execute).</summary>
        private void NoteOutcome(string outcome, float seconds = float.NaN)   // RC175c: a crossing's time
        {
            RescueResult(outcome, Time.time);   // RC174: a rescue's result (counted once)
            if (edge == null || executeStartedAt < 0f) return;
            if (forcedEpisode) { AgentHost.LedgerForcedSkipped++; return; }
            if (RescueEdges.IsRescue(edge.Id)) { NoteRescueCandidate(outcome); return; }   // RC174: its own record, one success a candidate
            // RC172a: a temporary trail edge has no link key across raids; RC172c: Core v2's learning store keeps it instead
            if (TrailEdges.IsTrail(edge.Id)) { NoteLanding(outcome, TrailHost.RecordKey(edge)); TrailHost.NoteCandidate(Bot, edge, outcome); return; }
            if (LegChainPolicy.IsGapLeg(edge.Id)) return;   // RC210: a chain's walk gap has no record of its own
            if (!LegChainPolicy.IsLegChain(edge.Id)) NoteLanding(outcome, edge.Key);   // RC256
            global::BotTraversal.CoreV2.Follow.LinkShortcuts.NoteOutcome(Bot, edge.Id, outcome);   // RC246: a link failed this raid carries no shortcut
            global::BotTraversal.CoreV2.Host.OutcomeLedgerStore.Note(edge.Key, edge.Kind.ToString(), outcome, seconds);
            global::BotTraversal.CoreV2.Host.TrialLinks.NoteOutcome(edge, Bot, outcome, General);   // RC181: a trial link's proof, or off for the raid
        }

        /// <summary>RC256: where the body began and ended a crossing that crossed, under its record's key (LandingStore).</summary>
        private void NoteLanding(string outcome, string key)
        {
            if (outcome != "crossed" || string.IsNullOrEmpty(key) || edge == null) return;
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 land)) return;
            global::BotTraversal.CoreV2.Host.LandingStore.Note(key, edge.Entry, edge.Exit, executeFrom, executeFromKnown, land);
        }

        private void Crossed(string reason, float now)
        {
            if (AgentHost.FirstResultOf(edgeClass)) AgentScheduler.NoteFirstUse();   // RC173z1 rule 2
            AgentScheduler.Section("transition");   // RC173z1 rule 2: from the decision to the result (the result's parts are named below)
            ApiEnd(!partial);   // RC173k: TraversalApi.TraversalEnded
            AgentScheduler.Section("result.api");   // RC173z1 rule 2: the API subscribers
            lookWatchUntil = now + WalkPolicy.LookBackWatchSeconds; lookEdge = EdgeId; lookStaging = staging; lookSettle = settle;   // RC169c
            float latency = consumerWrote ? consumerWroteAt - rejoinStartedAt : -1f;
            bool slowed = WalkPolicy.IsBrake(speedBefore, minSpeed);
            // RC203: a nearLeader Stop beside a standing player is the hand-back's own result, not a brake in the hand-over
            bool intendedStop = slowed && Planned && global::BotTraversal.CoreV2.Follow.PitTrailDriver.StoppedBesideStillLeader(Bot, now);
            bool brake = slowed && !intendedStop;
            if (intendedStop) AgentHost.IntendedStops++;
            if (partial) AgentHost.Partials++; else AgentHost.Crossed++;
            if (!partial && General) GeneralBots.AgentsCrossed++;   // RC173b
            if (fightRoute) { if (partial) global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRouteFailed++; else global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRouteCrossed++; }   // RC242
            if (!partial && edgeClass == EdgeClass.Drop) AgentHost.DropsCrossed++;
            if (!partial && edgeClass == EdgeClass.Drop && drop.Completion != null) AgentHost.DropsLandedBelow++;   // RC173e
            if (edgeClass == EdgeClass.Drop && drop.LandedStopFrames > 0) AgentHost.DropLandedStops++;   // RC173l
            if (!partial && edgeClass == EdgeClass.Drop && drop.StalledLanding) AgentHost.DropStalledLandings++;   // RC199
            if (!partial && edgeClass == EdgeClass.Drop && drop.Level) AgentHost.DropLevelArrivals++;   // RC208
            if (edgeClass == EdgeClass.Drop && drop.BackStep >= DropPolicy.BackStepMetres) AgentHost.DropBackSteps++;   // RC232 rule C
            if (!partial && edgeClass == EdgeClass.VaultClimb) { if (vault.Climb) AgentHost.ClimbsCrossed++; else AgentHost.VaultsCrossed++; }   // RC170
            if (!partial && edgeClass == EdgeClass.Jump) AgentHost.JumpsCrossed++;   // RC171
            if (!partial && edgeClass == EdgeClass.Walk && exec.Completion == "handoff") AgentHost.RunUpHandoffs++;   // RC173g
            if (!partial && postureBeganAt >= 0f) { AgentHost.PostureCrossed++; if (postureForced) AgentHost.PostureForcedCrossed++; }   // RC171h
            if (latency >= 0f) AgentHost.RejoinLatencies.Add(latency); else AgentHost.RejoinTimeouts++;
            if (brake) AgentHost.Brakes++;
            V2Log.Event("v2.agent.result", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), outcome = partial ? "partial" : "crossed", attempts,
                seconds = Math.Round(rejoinStartedAt - executeStartedAt, 2), trigger,
                rejoin = new { reason, strategies = strategiesTried, latency = Math.Round(latency, 3), speedBefore = Math.Round(speedBefore, 2), minSpeed = Math.Round(minSpeed, 2), brake,
                    intendedStop },   // RC203
                walls = new { slides = exec.Slides, overlapsIgnored = exec.OverlapsIgnored, headOn = exec.WallClips,
                    climbs = exec.Climbs,   // RC203
                    outwardRefused = exec.OutwardRefused, maxLateral = Math.Round(exec.MaxLateral, 2),      // RC169e
                    lanePoints = exec.LanePoints, gatesPassed = exec.GatesPassed, entryGate = exec.EntryGateAtBegin },   // RC169f
                completion = edgeClass == EdgeClass.Drop ? null : edgeClass == EdgeClass.VaultClimb ? vault.Completion : edgeClass == EdgeClass.Jump ? jump.Completion : exec.Completion,   // RC169e, RC171
                handoff = edgeClass == EdgeClass.Walk && exec.HandoffArmed ? (object)exec.HandoffEdge : null,   // RC173g: the run-up link (negative: trail episode)
                gait = edgeClass == EdgeClass.Walk ? new { precisionSeconds = Math.Round(exec.PrecisionSeconds, 2), sprintReleased = exec.SprintReleased, sprintAtTakeover = exec.SprintAtBegin, speedAtTakeover = Math.Round(exec.SpeedAtBegin, 2) } : null,   // RC170
                vault = edgeClass == EdgeClass.VaultClimb ? VaultTrace() : null,                             // RC170
                jump = edgeClass == EdgeClass.Jump ? JumpTrace() : null,                                     // RC171
                posture = PostureTrace(),                                                                    // RC171h
                drop = edgeClass == EdgeClass.Drop ? new { fall = Math.Round(drop.Fall, 2), airborne = Math.Round(drop.AirborneSeconds, 2), sprintReleases = drop.SprintReleases, landedStopFrames = drop.LandedStopFrames, backStep = Math.Round(drop.BackStep, 2), runIn = drop.LanePoints, crouchDue = drop.CrouchDue, stalledLanding = drop.StalledLanding, level = drop.Level } : null,   // RC173l; RC195 runIn / crouchDue; RC199 stalledLanding; RC208 level
                landing = edgeClass == EdgeClass.Drop ? drop.Completion : null,                              // RC173e
                ladder = FailureArbiter.StepsOf(Id),
                finishOnly = FinishOnly, body = Body(), navMesh = Gap(), turned = TurnTrace(),   // RC173j
                relink = new { ok = relinked, gap = Math.Round(relinkGap, 2) }
            });
            AgentScheduler.Section("result.event");   // RC173z1 rule 2: the counters and the v2.agent.result event
            TestBotTargets.NoteCrossing(Bot, EdgeId, edge?.Kind.ToString(), partial ? "partial" : "crossed");
            NoteOutcome(partial ? "partial" : "crossed", partial ? float.NaN : rejoinStartedAt - executeStartedAt);   // RC170e; RC175c the time
            AgentScheduler.Section("result.ledger");   // RC173z1 rule 2: the test targets and the outcome ledger
            FailureArbiter.EndEpisode(Id);
            portalLeaveBy = now + PortalHoldAfterCrossingSeconds;   // the line is held until the body is 1 m past settle
            ClearCrossing();
            Enter(AgentState.Idle, now, 0f);
        }

        /// <summary>
        /// RC169 route around (the arbiter's RouteAround / ReturnAndRouteAround / ReleaseUnreachable, and the last step
        /// after a teleport): the link's class is hidden from this bot for the cooldown and the destination is issued
        /// again on the plain NavMesh. Returns whether the bot has a route again.
        /// </summary>
        private bool Detour(string reason, float now, float cooldownSeconds)
        {
            ApiEnd(false);   // RC173k
            AgentHost.Failed++;
            if (General) GeneralBots.AgentsFailed++;   // RC173b
            if (fightRoute) global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRouteFailed++;   // RC242
            AgentHost.Detours++;
            TrailFailed("detour:" + reason, now);   // RC172a
            float until = now + cooldownSeconds;
            // RC171h: a crouch link cools down apart. RC172a3: a trail step's own edge does not cool its class (the trail counts it)
            if (TrailPolicy.FailureCoolsClass(EdgeId, PitFollowers.IsPit(Bot)) && CooldownUntil[CooldownSlot] < until) CooldownUntil[CooldownSlot] = until;
            if (lease.Valid && AgentHost.Alive(Bot)) BotMoverAdapter.Relink(Bot, out _); // RC168d
            AgentHost.Suppress(Bot, false);
            if (lease.Valid) MotionDriver.Release(lease, false);
            lease = default(MotionLease);
            LeavePortal("detour");
            V2Log.Event("v2.agent.result", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), outcome = "failed", reason, attempts,
                seconds = executeStartedAt >= 0f ? Math.Round(now - executeStartedAt, 2) : -1,
                ladder = FailureArbiter.StepsOf(Id), cooldownSeconds = Math.Round(cooldownSeconds, 0), posture = PostureTrace(),   // RC171h
                walls = new { slides = exec.Slides, overlapsIgnored = exec.OverlapsIgnored, headOn = exec.WallClips },
                turned = executeStartedAt >= 0f ? TurnTrace() : null   // RC173j
            });
            if (EdgeId >= 0) TestBotTargets.NoteCrossing(Bot, EdgeId, edge?.Kind.ToString(), "failed:" + reason);
            NoteOutcome("failed");   // RC170e
            BotMoverAdapter.MarkNotMoving(Bot);
            if (General && path is global::BotTraversal.Api.ExternalRoute) global::BotTraversal.Api.ExternalMovers.NoteDetour(Bot);   // RC173l: a full mover repaths
            bool reissued = Reissue();   // the link class is hidden now: a plain NavMesh route
            if (!reissued) V2Log.Event("v2.agent.release", Bot, new { edgeId = EdgeId, reason = "detourReissueFailed" });
            ClearCrossing();
            Enter(AgentState.Idle, now, 0f);
            return reissued;
        }

        private void Release(string reason, float now, bool carry)
        {
            bool held = lease.Valid || State == AgentState.Execute || State == AgentState.Exit || State == AgentState.Approach || State == AgentState.Recover || State == AgentState.Queue;
            if (lease.Valid && edgeClass == EdgeClass.VaultClimb && vault.Phase == VaultPhase.Injected) MotionDriver.ClearVault(lease);   // RC170: no stale DoVault
            if (held && AgentHost.Alive(Bot)) BotMoverAdapter.Relink(Bot, out _); // RC168d: no pull back to the pre-corridor link
            AgentHost.Suppress(Bot, false);
            if (lease.Valid) MotionDriver.Release(lease, carry);
            lease = default(MotionLease);
            if (EdgeId >= 0 || held)
                V2Log.Event("v2.agent.release", Bot, new { edgeId = EdgeId, reason, state = State.ToString(), held, body = Body(), navMesh = Gap() });
            if (ticket.Valid) FinishTicket("released:" + reason, now);
            TrailFailed("released:" + reason, now);   // RC172a
            LeavePortal(reason);
            ClearCrossing();
            Enter(AgentState.Idle, now, 0f);
        }

        internal void Reset(string reason, float now)
        {
            ApiEnd(false);   // RC173k: a crossing that ends without a result (raid end, links off) ends for the API too
            lookWatchUntil = -1f;   // RC169c
            if (State != AgentState.Idle || lease.Valid) Release(reason, now, false);
            AgentHost.Suppress(Bot, false);
            PortalAdmission.LeaveAll(Id);
            portalEdge = -1;
            FailureArbiter.EndEpisode(Id);
            ticket = default(RecoveryTicket);
        }

        /// <summary>RC168d: after an exception: give back the lease and the suppression, nothing that reads the body.</summary>
        internal void Drop(string reason, float now)
        {
            try { AgentHost.Suppress(Bot, false); } catch { }
            try { if (lease.Valid) MotionDriver.Release(lease, false); } catch { }
            lease = default(MotionLease);
            try { V2Log.Event("v2.agent.release", null, new { edgeId = EdgeId, reason, state = State.ToString(), held = true, dropped = true }); } catch { }
            try { PortalAdmission.LeaveAll(Id); FailureArbiter.EndEpisode(Id); } catch { }
            portalEdge = -1;
            ticket = default(RecoveryTicket);
            ClearCrossing();
            snapWatchUntil = -1f;
            Enter(AgentState.Idle, now, 0f);
        }

        // ---------------- RC168d: snap-back watch ----------------

        internal const float SnapWatchSeconds = 2f;
        internal const float SnapJumpMetres = 1f;
        private float snapWatchUntil = -1f, handoverAt;
        private Vector3 snapLast, snapSettle, snapStaging;
        private int snapEdge = -1;
        private bool snapRelinked;
        private float snapRelinkGap;

        /// <summary>
        /// For SnapWatchSeconds after a handover, a one-tick jump of more than SnapJumpMetres (no bot walks 1 m
        /// in a frame) is a snap by BotMover; logged with where it went and BotMover's link state.
        /// </summary>
        internal void WatchSnap(float now)
        {
            if (snapWatchUntil < 0f) return;
            if (now > snapWatchUntil || !BotMoverAdapter.TryPosition(Bot, out Vector3 p)) { snapWatchUntil = -1f; return; }
            // RC173h: a teleport (F4) inside the watch is no BotMover snap (raid 20261119-172209: all three "snapBacks" were F4)
            if (TeleportGuard.SinceTeleport(Bot, now) <= SnapWatchSeconds) { snapWatchUntil = -1f; return; }
            float jump = Vector3.Distance(p, snapLast);
            if (jump > SnapJumpMetres)
            {
                AgentHost.SnapBacks++;
                bool backToStaging = Planar(p, snapStaging) < Planar(snapLast, snapStaging) && Planar(p, snapSettle) > Planar(snapLast, snapSettle);
                V2Log.Event("v2.agent.snapBack", Bot, new
                {
                    edgeId = snapEdge, from = V(snapLast), to = V(p), jump = Math.Round(jump, 2), towardStaging = backToStaging,
                    sinceHandover = Math.Round(now - handoverAt, 2), relinked = snapRelinked, relinkGap = Math.Round(snapRelinkGap, 2),
                    mover = BotMoverAdapter.LinkState(Bot), navMesh = NavGap(p)
                });
                snapWatchUntil = -1f;
                return;
            }
            snapLast = p;
        }

        internal void EndSnapWatch() => snapWatchUntil = -1f;

        private void BeginSnapWatch(float now, bool relinked, float gap)
        {
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return;
            snapLast = p; snapSettle = settle; snapStaging = staging; snapEdge = EdgeId;
            snapRelinked = relinked; snapRelinkGap = gap; handoverAt = now;
            snapWatchUntil = now + SnapWatchSeconds;
        }

        /// <summary>RC195: no run-in (a published link, an alternate, the end of a crossing).</summary>
        private void ClearDropRunIn() { dropRunIn = null; dropHasCrouch = false; dropCrouchAt = default(V3); }

        /// <summary>RC195: v2.agent.crossing "runIn" of a Drop (null without one).</summary>
        private object DropRunInTrace()
        {
            if (drop.LanePoints == 0) return null;
            return new
            {
                points = drop.LanePoints, length = Math.Round(drop.Length, 2), backtracksDropped = drop.BacktracksDropped,
                entryGate = drop.EntryGateAtBegin, entryDistance = Math.Round(drop.EntryDistanceAtBegin, 2),
                crouchArc = float.IsNaN(drop.CrouchArc) ? (double?)null : Math.Round(drop.CrouchArc, 2), crouchDue = drop.CrouchDue
            };
        }

        private void ClearCrossing()
        {
            ClearDropRunIn();   // RC195
            EndOffMeshHold(OffMeshHoldPolicy.Released, Time.time);   // RC232 rule A: a hold never outlives its crossing
            EndFightKeep("ended", Time.time);   // RC240: a keep never outlives its step
            chainStep = false;   // RC240
            fightRoute = false;   // RC242
            TrailFailed("cleared", Time.time);   // RC172a: a step still active here was given up (a crossed one was noted first)
            plannedEdge = null;
            EdgeId = -1; edge = null; path = null; pathCorners = null; startIndex = -1; destination = null;
            executeStartedAt = -1f; attempts = 0; detourAfterApproach = false;
            requeues = 0;   // RC173m
            alternateSwitches = 0; runUpHoldFor = -1; leavingRunUp = false;   // RC173n
            standInFor = -1; jumpHasStandIn = false;   // RC173s
            EndLegChain();   // RC175a
            lastScannedPath = null; lastScannedIndex = -2; lastScannedCorners = null;
            partial = false; forced = null; forcedEpisode = false; blockedNow = false;
            approachVia = null; arriveMetres = 0f; approachEndsAtVia = false;
            waitSpot = null; spotIndex = -1;
            movedUp = false;   // RC197
            recoverTarget = null;
            ClearRescue();   // RC174
            ResetPosture();   // RC171h (the hold itself ends with the lease)
        }

        private void Enter(AgentState s, float now, float distance)
        {
            State = s;
            StateEnteredAt = now;
            DistanceAtStateEntry = distance;
        }

        /// <summary>RC169: the agent holds the bot (lease, BotMover paused) - for Queue, Approach and recovery.</summary>
        private bool EnsureLease(float now)
        {
            if (!lease.Valid && !MotionDriver.TryAcquire(Bot, this, out lease)) { Release("leaseRefused", now, false); return false; }
            AgentHost.Suppress(Bot, true);
            return true;
        }

        // ---------------- helpers ----------------

        private static float Planar(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static float PlanarSpeed(Player p)
        {
            Vector3 v = p.Velocity;
            v.y = 0f;
            return v.magnitude;
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };

        // RC168d: diagnostics never read a destroyed body (RC168c: Release threw on a removed bot every frame).
        private object Body() => BotMoverAdapter.TryPosition(Bot, out Vector3 p) ? V(p) : null;
        private object Gap() => BotMoverAdapter.TryPosition(Bot, out Vector3 p) ? NavGap(p) : null;
        /// <summary>RC168b diagnostics: where the nearest NavMesh is relative to the body (dy &gt; 0: body above it).</summary>
        private static object NavGap(Vector3 body)
        {
            try
            {
                if (!UnityEngine.AI.NavMesh.SamplePosition(body, out UnityEngine.AI.NavMeshHit hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) return null;
                return new { dy = Math.Round(body.y - hit.position.y, 2), planar = Math.Round(Planar(body, hit.position), 2) };
            }
            catch { return null; }
        }
    }
}
