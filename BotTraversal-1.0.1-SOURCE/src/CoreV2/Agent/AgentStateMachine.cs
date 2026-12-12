#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    internal enum AgentState { Idle, Tracking, Queue, Approach, Align, Execute, Exit, Rejoin, Recover, Suspended }

    internal enum SuspendReason { None, Combat, Medical, PlayerCommand, Hold, Dead, CoreDisabled, Asleep }   // RC219: Asleep (the body was put to sleep by another mod)

    internal enum ExecutorStatus { NotStarted, Running, Completed, Failed }

    internal enum StopIntent { None, ArrivedAtWaitSpot, PlayerCommand, Combat, Medical, Dead, DoorInteraction, NativeAction, PostureChange, TurnInPlace }   // RC169c: DoorInteraction; RC170: NativeAction (Vault / Climb injection); RC171h: PostureChange (the crouch entry gate waits for the body to go down); RC172a2: TurnInPlace (a standing Climb turns before it climbs)

    /// <summary>
    /// RC168 pure state machine of one traversal agent (interfaces doc 5). The host gathers the input each frame;
    /// this only decides the next state, why, and whether the step is a failure for the ladder. Every state but
    /// Idle has a time limit (<see cref="Budget"/>), so an agent can never hold a bot forever.
    /// RC168 uses Idle -> Tracking -> Execute -> Exit -> Rejoin -> Idle; Recover and Approach carry the simple
    /// failure ladder (re-approach once, then detour). RC169 adds Queue (the link is held by another bot: wait at
    /// a wait spot, Approach when admitted), the Approach progress check (0.3 m every 0.75 s) and the Drop budget;
    /// failures go to the FailureArbiter. Align arrives with RC170.
    /// </summary>
    internal static class AgentStateMachine
    {
        internal struct Input
        {
            public AgentState State;
            public float Now, StateEnteredAt;
            public EdgeClass EdgeClass;
            public float LearnedDuration, CorridorLength;
            public float DistanceAtStateEntry;      // to the staging point, when the state began
            public float DistanceToStaging, TakeoverRadius;
            public bool EntryLineBlocked;           // RC170c: geometry between the body and the staging point: BotMover walks on first
            public bool HasCrossing, PathStillContainsCrossing, MoverPastStaging;
            public bool MoverNearStaging;           // RC172b3: a trail step's staging point is near (WalkPolicy.PlannedNear)
            public bool MoverStranded;              // RC172b3: a trail step's mover stands still on another floor (WalkPolicy.Stranded)
            public bool MoverStoppedShort;          // RC172b2: a trail step's mover stands still short of the staging point (WalkPolicy.StoppedShort)
            public ExecutorStatus Executor;
            public string ExecutorFailure;
            public bool Grounded;
            public float GroundedStableFor;
            public bool ConsumerWroteInput;
            public bool RejoinExhausted;            // every resume strategy was tried
            public SuspendReason Suspend;
            // RC169
            public bool EntryDenied;                // another bot is ahead in the link's line (PortalAdmission)
            public bool CrossingDenied;             // the link is still crossed / not clear (wait, never a failure)
            public float SinceQueueProgress;        // seconds since the place in line last improved
            public float SinceApproachProgress;     // seconds since the distance to staging last fell by 0.3 m
            public float ArriveMetres;              // 0: ApproachArriveMetres (Restage widens it 1.5x)
            public bool RecoverActive;              // an arbiter step drives the body (unstick to the nearer end)
            public bool PathChanged;                // RC169b: the mover's new route no longer runs over the link (Queue/Approach)
            public float QueueExtraSeconds;         // RC169b: added to the hard queue limit for a later place in line
            public float QueueCrossingWaitSeconds;  // RC173m: seconds of this wait while another bot was crossing the link
            public float DoorHoldSeconds;           // RC169c: seconds the body stood at a door during this Execute
            public bool GrantYielded;               // RC172c6: the grant went to a bot closer to the staging point: wait in line
            public bool OwnAiTook;                  // RC173w rule 2: the follower's own AI drives the body before a trail step's crossing (OwnAiReleasePolicy)
            public bool OwnAiDriving;               // RC173w rule 2: it drives now (not yet TakeSeconds): an Approach stall / timeout waits for the release
            public bool StagingOccupied;            // RC250: a body stands still on the staging point (StagingOccupiedPolicy): a wait, never a failure
            public float OccupiedSeconds;           // RC250: seconds of this wait the staging point was occupied
            public bool ExitOccupied;               // RC259: a body stands still at the far end (ExitClearPolicy): the crossing waits, never a failure
            public bool PlayerInWay;                // RC259: the player touched this waiting trail step (ExitClearPolicy): back to its place in line
            public float ExitWaitSeconds;           // RC259: seconds of this step's wait held by the far end / the player (added to the hard queue limit)
        }

        internal struct Decision
        {
            public AgentState Next;
            public string Reason;
            public bool Failure;                    // hand to the failure ladder
            public string FailureReason;
        }

        internal const float ExitSettleSeconds = 0.1f;

        /// <summary>
        /// RC173i (raid 20261119-200217, Climb #1000040 then the drop off the box): the Climb executor accepted the landing
        /// resting by the settle point while EFT said "not grounded" (VaultClimbPolicy.Rests); Exit then waited for EFT's
        /// grounded flag and the next chain step started 0.53 / 0.57 s later - the bot stood on top before dropping. Exit
        /// takes the same rest rule: grounded, or resting by the settle point and not moving up or down faster than
        /// DropPolicy.LandingMaxVerticalSpeed.
        /// </summary>
        internal static bool ExitSteady(bool grounded, bool restsBySettle, float verticalSpeed)
            => ExitSteady(grounded, restsBySettle, verticalSpeed, 0f);

        /// <summary>
        /// RC173j: the vertical speed is the body's measured one (VerticalSpeedMeter; EFT's Velocity.y read +4 .. +7 m/s on the
        /// ground in raid 20261119-214635 and the RC173i rule never passed), with the slope allowance for a body that walks on.
        /// </summary>
        internal static bool ExitSteady(bool grounded, bool restsBySettle, float verticalSpeed, float planarSpeed)
            => grounded || restsBySettle && VerticalSpeedPolicy.Steady(verticalSpeed, planarSpeed, DropPolicy.LandingMaxVerticalSpeed);
        internal const float ApproachArriveMetres = 0.45f;
        internal const float QueueSoftSeconds = 6f;           // no progress in line: route around (arbiter)
        internal const float QueueHardSeconds = 10f;
        internal const float ApproachProgressMetres = 0.3f;
        internal const float ApproachProgressSeconds = 0.75f;
        internal const float QueuePerPlaceSeconds = 4f;       // RC169b: about one Drop cycle (approach, fall, clearance)
        internal const float QueueMaxExtraSeconds = 20f;

        /// <summary>RC169b: extra hard-limit seconds for the place in line the bot joined at (0 for the first).</summary>
        // RC173m (raid 20261120-121921, Jump #89): Ghost waited at the staging point while Knight crossed for 13 s (a walk-back
        // run-up); the 10 s hard limit ran out behind a crossing that was moving, and the ladder then teleported Ghost. The time
        // another bot is crossing the link does not count toward the hard limit (at most 20 s of it: the crossing's own budget
        // and ladder bound it).
        internal const float QueueCrossingDiscountMaxSeconds = 20f;

        /// <summary>RC173m: the queue time the hard limit reads - the wait without the time another bot was crossing (at most 20 s off).</summary>
        internal static float QueueHardElapsed(float elapsed, float crossingWaitSeconds)
            => elapsed - Math.Max(0f, Math.Min(QueueCrossingDiscountMaxSeconds, float.IsNaN(crossingWaitSeconds) ? 0f : crossingWaitSeconds));

        internal static float QueueExtraFor(int indexAtEntry) => Math.Min(QueueMaxExtraSeconds, QueuePerPlaceSeconds * Math.Max(0, indexAtEntry));

        internal static Decision Decide(in Input i)
        {
            float elapsed = i.Now - i.StateEnteredAt;
            // RC168b: a bot in the corridor (Execute, Exit, Approach) is off the NavMesh; giving it back there left
            // it stuck in the ground (RC168 raid). Only death releases it at once; any other suspension waits until
            // the crossing ends (every one of these states is bounded by its budget).
            if (i.Suspend != SuspendReason.None && i.State != AgentState.Idle && SuspendReleasesNow(i.State, i.Suspend))
                return Go(AgentState.Idle, "suspended:" + i.Suspend);
            switch (i.State)
            {
                case AgentState.Idle:
                    // A suspended bot (combat, medical...) never starts tracking a link.
                    return i.HasCrossing && i.Suspend == SuspendReason.None ? Go(AgentState.Tracking, "crossingFound") : Stay(i.State);

                case AgentState.Tracking:
                    if (!i.HasCrossing || !i.PathStillContainsCrossing) return Go(AgentState.Idle, "pathChanged");
                    if (i.OwnAiTook) return Go(AgentState.Idle, OwnAiReleasePolicy.Reason);   // RC173w rule 2: never a failure
                    if (i.EntryDenied) return Go(AgentState.Queue, "queued");
                    if (i.MoverPastStaging) return i.CrossingDenied || i.ExitOccupied ? Go(AgentState.Queue, "waitForCrossing") : Go(AgentState.Execute, "moverPassedStaging");   // RC259
                    if (i.DistanceToStaging <= i.TakeoverRadius && !i.EntryLineBlocked) return i.CrossingDenied || i.ExitOccupied ? Go(AgentState.Queue, "waitForCrossing") : Go(AgentState.Execute, "enteredTakeoverRadius");   // RC259
                    // RC172b2: the agent walks a trail step's stalled bot to the staging point (Approach routes around a wall)
                    if (i.MoverStoppedShort) return i.CrossingDenied ? Go(AgentState.Queue, "waitForCrossing") : Go(AgentState.Approach, "moverStoppedShort");
                    if (i.MoverStranded) return Go(AgentState.Idle, "stagingUnreachable");   // RC172b3
                    if (i.MoverNearStaging) return i.CrossingDenied ? Go(AgentState.Queue, "waitForCrossing") : Go(AgentState.Approach, "plannedNear");   // RC172b3
                    if (elapsed > Budget(AgentState.Tracking, i.EdgeClass, i.LearnedDuration, i.CorridorLength, i.DistanceAtStateEntry))
                        return Go(AgentState.Idle, "trackingTimeout");
                    return Stay(i.State);

                case AgentState.Queue:
                    // RC169: wait for the line; admitted -> Approach. Blocked or still crossed is never a failure;
                    // only a line that does not move (soft) or a wait that is too long (hard) goes to the arbiter.
                    if (!i.HasCrossing || i.PathChanged) return Go(AgentState.Idle, "pathChanged");
                    if (i.OwnAiTook) return Go(AgentState.Idle, OwnAiReleasePolicy.Reason);   // RC173w rule 2
                    if (!i.EntryDenied && !i.CrossingDenied && !i.ExitOccupied && !i.PlayerInWay) return Go(AgentState.Approach, "admitted");   // RC259
                    // RC250: a body stands on the staging point: wait (the step stays owed), given back uncounted after the wait
                    if (i.StagingOccupied) return StagingOccupiedPolicy.GivesUp(true, i.OccupiedSeconds) ? Go(AgentState.Idle, StagingOccupiedPolicy.Reason) : Stay(i.State);
                    // RC259: the far end occupied (at most ExitClearPolicy.MaxExitWaitSeconds) or holding back for the player: a wait
                    if (i.ExitOccupied || i.PlayerInWay) return Stay(i.State);
                    // RC169b: a later place in line gets one crossing cycle more per bot ahead of it
                    if (QueueHardElapsed(elapsed, i.QueueCrossingWaitSeconds) > QueueHardSeconds + Math.Max(0f, Math.Min(QueueMaxExtraSeconds, i.QueueExtraSeconds)) + StagingOccupiedPolicy.ExtraSeconds(i.OccupiedSeconds) + Math.Max(0f, i.ExitWaitSeconds)) return Fail(AgentState.Recover, "queueTimeout");   // RC173m; RC250; RC259
                    if (i.SinceQueueProgress > QueueSoftSeconds) return Fail(AgentState.Recover, "queueStalled");
                    return Stay(i.State);

                case AgentState.Approach:
                    if (i.PathChanged) return Go(AgentState.Idle, "pathChanged");    // RC169b: still before the staging point
                    if (i.OwnAiTook) return Go(AgentState.Idle, OwnAiReleasePolicy.Reason);   // RC173w rule 2: before the stall / timeout checks
                    if (i.GrantYielded) return Go(AgentState.Queue, "yielded");      // RC172c6: the closer bot goes first
                    if (i.PlayerInWay) return Go(AgentState.Queue, global::BotTraversal.CoreV2.Crowd.ExitClearPolicy.PlayerWayReason);   // RC259: back to the place in line
                    if (i.DistanceToStaging <= (i.ArriveMetres > 0f ? i.ArriveMetres : ApproachArriveMetres))
                    {
                        if (i.Suspend != SuspendReason.None) return Go(AgentState.Idle, "suspended:" + i.Suspend);
                        if (i.EntryDenied || i.CrossingDenied || i.ExitOccupied) return Go(AgentState.Queue, "waitForCrossing");   // RC259
                        return Go(AgentState.Execute, "reapproached");
                    }
                    if (i.OwnAiDriving) return Stay(i.State);   // RC173w rule 2: not the agent's stall - given back within OwnAiReleasePolicy.TakeSeconds
                    // RC250: a body stands on the staging point: wait (the step stays owed), given back uncounted after the wait
                    if (i.StagingOccupied) return StagingOccupiedPolicy.GivesUp(true, i.OccupiedSeconds) ? Go(AgentState.Idle, StagingOccupiedPolicy.Reason) : Stay(i.State);
                    if (elapsed > Budget(AgentState.Approach, i.EdgeClass, i.LearnedDuration, i.CorridorLength, i.DistanceAtStateEntry) + StagingOccupiedPolicy.ExtraSeconds(i.OccupiedSeconds))
                        return Fail(AgentState.Recover, "approachTimeout");
                    if (i.SinceApproachProgress > ApproachProgressSeconds) return Fail(AgentState.Recover, "approachStalled");
                    return Stay(i.State);

                case AgentState.Execute:
                    if (i.Executor == ExecutorStatus.Completed) return Go(AgentState.Exit, "executorCompleted");
                    if (i.Executor == ExecutorStatus.Failed) return Fail(AgentState.Recover, string.IsNullOrEmpty(i.ExecutorFailure) ? "executorFailed" : i.ExecutorFailure);
                    // RC169c: time spent at a door (opening it) is added to the budget, at most DoorPolicy.MaxHoldSeconds
                    if (elapsed > Budget(AgentState.Execute, i.EdgeClass, i.LearnedDuration, i.CorridorLength, i.DistanceAtStateEntry) +
                                  Math.Min(DoorPolicy.MaxHoldSeconds, Math.Max(0f, i.DoorHoldSeconds)))
                        return Fail(AgentState.Recover, "executeTimeout");
                    return Stay(i.State);

                case AgentState.Exit:
                    if (i.Grounded && i.GroundedStableFor >= ExitSettleSeconds) return Go(AgentState.Rejoin, "settled");
                    if (elapsed > Budget(AgentState.Exit, i.EdgeClass, i.LearnedDuration, i.CorridorLength, i.DistanceAtStateEntry))
                        return Go(AgentState.Rejoin, "exitTimeout");
                    return Stay(i.State);

                case AgentState.Rejoin:
                    if (i.ConsumerWroteInput) return Go(AgentState.Idle, "rejoined");
                    if (i.RejoinExhausted) return Go(AgentState.Idle, "rejoinExhausted");
                    if (elapsed > Budget(AgentState.Rejoin, i.EdgeClass, i.LearnedDuration, i.CorridorLength, i.DistanceAtStateEntry))
                        return Go(AgentState.Idle, "rejoinTimeout");
                    return Stay(i.State);

                case AgentState.Recover:
                    // RC169: the arbiter's step that drives the body (unstick) stays here within the 8 s guarantee;
                    // the host ends it earlier by the step's own deadline. Otherwise Recover only hands back.
                    if (i.RecoverActive)
                        return elapsed > Budget(AgentState.Recover, i.EdgeClass, i.LearnedDuration, i.CorridorLength, i.DistanceAtStateEntry)
                            ? Go(AgentState.Idle, "recoverTimeout") : Stay(i.State);
                    return Go(AgentState.Idle, "ladderApplied");

                default:
                    // Align and Suspended are not used yet (RC170): never hold a bot in them.
                    return Go(AgentState.Idle, "unsupportedState");
            }
        }

        /// <summary>RC168b: the agent drives the body between the corridor ends (it may stand off the NavMesh).</summary>
        // RC169: Recover too (an unstick walks a body that may stand off the NavMesh between the link ends).
        internal static bool HoldsBody(AgentState s) => s == AgentState.Execute || s == AgentState.Exit || s == AgentState.Approach || s == AgentState.Recover;

        /// <summary>RC168b: a suspension gives the bot back at once, unless that would leave it in the corridor.</summary>
        internal static bool SuspendReleasesNow(AgentState s, SuspendReason why)
            => why != SuspendReason.None && (why == SuspendReason.Dead || !HoldsBody(s));

        /// <summary>
        /// RC219: the suspension of a living bot. A body whose game object is switched off was put to sleep by another mod (an AI
        /// limiter moves it by its position while asleep): no crossing starts on it and one not yet holding it is given back;
        /// one holding it waits out its budget like any other suspension (the sleep guard wakes such a body).
        /// </summary>
        internal static SuspendReason SuspendFor(bool dead, bool bodyActive)
            => dead ? SuspendReason.Dead : !bodyActive ? SuspendReason.Asleep : SuspendReason.None;

        /// <summary>Time limit of each state in seconds (offline-tested table).</summary>
        internal static float Budget(AgentState state, EdgeClass edgeClass, float learnedDuration, float corridorLength, float distance)
        {
            float d = Finite(distance) ? Math.Max(0f, distance) : 0f;
            float len = Finite(corridorLength) ? Math.Max(0f, corridorLength) : 0f;
            float learned = Finite(learnedDuration) && learnedDuration > 0f ? learnedDuration : 1f;
            switch (state)
            {
                case AgentState.Idle: return float.PositiveInfinity;
                case AgentState.Tracking: return Clamp(10f + d / 1.2f, 10f, 90f);
                case AgentState.Queue: return QueueHardSeconds;
                case AgentState.Approach: return Clamp(2f + d / 1.0f, 3f, 8f);
                case AgentState.Align: return 2f;
                case AgentState.Execute:
                    if (edgeClass == EdgeClass.Walk) return Clamp(Math.Max(len / 1.0f + 2f, learned * 2f + 1f), 3f, 25f);
                    // RC169: Drop = max(2 x learned, walk the span at 1 m/s + 1 s, class minimum 2.5 s).
                    if (edgeClass == EdgeClass.Drop) return Clamp(Math.Max(Math.Max(learned * 2f, len / 1.0f + 1f), DropPolicy.MinimumExecuteSeconds), DropPolicy.MinimumExecuteSeconds, 12f);
                    // RC170: Vault / Climb = the entry acquisition (4 s plus the walk back to the run-in point), the action
                    // (2 x learned + 1 s), landing and the walk to the settle point; the executor's own limits end it first.
                    if (edgeClass == EdgeClass.VaultClimb)
                        return Clamp(VaultClimbPolicy.EntryBudget(VaultClimbPolicy.LeadInMetres + 1.5f) + learned * 2f + 1f + VaultClimbPolicy.LandingMaxSeconds + len / 1.0f, 8f, 18f);
                    // RC171: Jump = reaching the takeoff (5 s plus the walk back to the run-up point), the jump (2 x learned + 1 s),
                    // the landing window and the walk to the settle point; the executor's own limits end it first.
                    // RC171b: the standing Sprint run-up, up to 24 s (each correction restarts the entry budget)
                    return Clamp(JumpPolicy.EntryBudget(JumpPolicy.StandingRunUpSprintMetres + 1.5f) + learned * 2f + 1f + JumpPolicy.LandingMaxSeconds + len / 1.0f, 8f, JumpPolicy.MaxExecuteSeconds);
                case AgentState.Exit: return 1.0f;
                case AgentState.Rejoin: return 1.0f;
                case AgentState.Recover: return Arbitration.FailureLadder.GuaranteeSeconds;
                default: return 1.0f;
            }
        }

        private static Decision Stay(AgentState s) => new Decision { Next = s, Reason = null };
        private static Decision Go(AgentState s, string why) => new Decision { Next = s, Reason = why };
        private static Decision Fail(AgentState s, string why) => new Decision { Next = s, Reason = why, Failure = true, FailureReason = why };
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
