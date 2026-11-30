#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Arbitration
{
    /// <summary>RC169: did the bot enter Execute before it failed (architecture 5.1 A / B)?</summary>
    internal enum FailureClass { NoAttempt, Attempted }

    internal enum FailureCause
    {
        // NoAttempt
        ApproachStalled, AlignTimeout, QueueTimeout, EntryInvalid, BodyBlocked, ExecutorRefusedBegin,
        // Attempted
        ExecuteStalled, EngineRejected, FellShort, OffCourse, LandingInvalid
    }

    /// <summary>Where the body was when an attempted crossing failed.</summary>
    internal enum BodySide { EntrySide, Middle, ExitSide }

    internal enum RecoveryStep
    {
        None,
        // NoAttempt
        Restage, RetrySame, RouteAround, RescueSearch,
        // Attempted
        TreatAsPartial, UnstickToNearestEnd, RetryTransient, AlternateTemplate, ZeroShotRescue, ReturnAndRouteAround,
        // last step
        Teleport, ReleaseUnreachable,
        // RC196: Attempted - a stall before the far side, walked again from the staging point (after RetryTransient)
        RestartFromStart
    }

    internal struct FailureReport
    {
        public FailureClass Class;
        public FailureCause Cause;
        public int EdgeId;
        public BodySide Side;
        public float At;
        public string Detail;
    }

    /// <summary>
    /// RC169 pure failure ladder (architecture 5.1, interfaces doc 7). Decides the next recovery step from the failure,
    /// the step that just failed and preconditions the host measured. Every step whose precondition does not hold is
    /// skipped (and named in SkippedBecause); every step's budget is cut to the time left before the final deadline
    /// (failure + 8 s), and at the deadline the last step is chosen, so a ladder always ends in a definite result
    /// (moving on a valid path again, teleported, or released with a cooldown) within 8 s. Offline-tested with a
    /// simulated clock over every failure sequence.
    /// </summary>
    internal static class FailureLadder
    {
        internal const float GuaranteeSeconds = 8f;
        internal const float RestageBackMetres = 1.0f;
        internal const float RestageToleranceScale = 1.5f;
        internal const float RouteAroundCooldownSeconds = 30f;
        internal const float ReturnRouteCooldownSeconds = 120f;
        internal const float UnreachableCooldownSeconds = 120f;
        internal const float RescueMinSuccessEstimate = 0.6f;

        internal struct Input
        {
            public FailureReport Failure;
            public RecoveryStep Previous;
            public bool PreviousSucceeded;
            public float Now, FinalDeadline;
            public bool IsFollower;                 // PIT follower: the last step teleports (Recovery)
            public bool MayTeleport;                // RC169: test bots too - assisted, never a native success
            public bool BodyOffNavMesh;             // the last step puts a stranded body back on the NavMesh
            // preconditions (measured by the host)
            public bool HasRoomToRestage, EntryStillValid, PathExistsWithoutEdge;
            public bool HasAlternateTemplate, HasRescueCandidate, RescueAllowed;
            public float RescueSuccessEstimate;
            public bool CauseIsTransient, AlreadyRetried, AlreadyRestaged;
            public bool SettleReachableOnNavMesh;
            public bool LandedLowerOnWay;           // RC173l: a Drop that fell further, onto the plain NavMesh, with the way on open
            public EdgeClass EdgeClass;
            public bool BodyInLane;                 // RC172b3: a Walk body inside its lane past the entry (InLane)
            public bool RunUpFailed;                // RC173n: a Jump that could not run up (RunUpPolicy.RunUpFailure)
            public bool RescueFirst;                // RC174a: F12 test tools 18 - a test bot's test-forced failure (RescueProbePolicy.RescueFirst)
            public bool StalledBeforeFar;           // RC196: StalledBeforeFar (a Walk / Drop stall that never reached the far side)
            public bool AlreadyRestarted;           // RC196: RestartFromStart ran in this failure episode
            public bool FellOffLane;                // RC204: a Walk body on a floor below its lane (WalkPolicy.FellOffLane)
            public bool WayOnShort;                 // RC204: the plain way on from the body is short (ShortWayOn)
            public bool BelowStaging;               // RC209: the body stands below a staging point it cannot walk to (BelowStagingPoint)
        }

        internal struct Decision
        {
            public RecoveryStep Step;
            public float BudgetSeconds;
            public string SkippedBecause;          // "Restage:noRoom,RetrySame:alreadyRetried" ...
            public bool Final;                      // the step is a definite result by itself
            public bool Resolved;                   // the previous step succeeded: the ticket closes
        }

        private static readonly RecoveryStep[] NoAttemptOrder = { RecoveryStep.Restage, RecoveryStep.RetrySame, RecoveryStep.RouteAround, RecoveryStep.RescueSearch };
        // RC196: RestartFromStart right after RetryTransient (a stall before the far side is walked again from the start)
        private static readonly RecoveryStep[] AttemptedOrder = { RecoveryStep.RetryTransient, RecoveryStep.RestartFromStart, RecoveryStep.AlternateTemplate, RecoveryStep.ZeroShotRescue, RecoveryStep.ReturnAndRouteAround };

        internal static Decision Next(in Input i)
        {
            if (i.Previous != RecoveryStep.None && i.PreviousSucceeded)
                return new Decision { Step = RecoveryStep.None, Resolved = true };
            if (IsFinal(i.Previous))
                return new Decision { Step = RecoveryStep.None, Resolved = true }; // a last step is a result by itself
            float left = i.FinalDeadline - i.Now;
            if (!(left > 0f)) return Last(i, "deadline");

            string skipped = null;
            if (i.Failure.Class == FailureClass.Attempted)
            {
                // RC204: a body that fell off its lane onto a floor below never walks back to a staging point up there, nor
                // takes another link up there: on along a short plain way (RouteAround), else the last step at once
                if (i.FellOffLane)
                {
                    if (i.Previous != RecoveryStep.None) return Last(i, i.Previous + ":failed");
                    if (i.WayOnShort) return Step(RecoveryStep.RouteAround, left, skipped);
                    return Last(i, Add(skipped, RecoveryStep.RouteAround, "wayOnLong"));
                }
                // RC172b3: a Walk body inside its lane resumes forward from where it is (one RetryTransient) before any step
                // that walks it back to the entry (AlternateTemplate's staging, UnstickToNearestEnd toward the entry).
                if (i.Previous == RecoveryStep.None && ResumeFirst(i)) return Step(RecoveryStep.RetryTransient, left, skipped);
                // Where the body is decides first (only for the first decision of the failure).
                if (i.Previous == RecoveryStep.None)
                {
                    if (i.Failure.Side == BodySide.ExitSide)
                    {
                        if (i.SettleReachableOnNavMesh) return Step(RecoveryStep.TreatAsPartial, left, skipped);
                        // RC173l: landed lower on the way on (DropDown #1000017: walked back toward the staging point above, then teleported up)
                        if (i.LandedLowerOnWay) return Step(RecoveryStep.TreatAsPartial, left, skipped);
                        skipped = Add(skipped, RecoveryStep.TreatAsPartial, "settleUnreachable");
                        return Step(RecoveryStep.UnstickToNearestEnd, left, skipped);
                    }
                    if (i.Failure.Side == BodySide.Middle) return Step(RecoveryStep.UnstickToNearestEnd, left, skipped);
                }
                else if (i.Previous == RecoveryStep.TreatAsPartial || i.Previous == RecoveryStep.UnstickToNearestEnd)
                {
                    // Still stranded between the ends after walking toward one: the last step puts it back.
                    return Last(i, i.Previous + ":failed");
                }
                // RC174a: a test-forced failure on the entry side goes to the zero-shot rescue first (F12 test tools 18), then on
                // down the ladder as usual; the body's side above still decides first
                if (i.Previous == RecoveryStep.None && i.RescueFirst)
                {
                    string first = Precondition(i, RecoveryStep.ZeroShotRescue);
                    if (first == null) return Step(RecoveryStep.ZeroShotRescue, left, skipped);
                    skipped = Add(skipped, RecoveryStep.ZeroShotRescue, first);
                }
                return Walk(i, AttemptedOrder, left, skipped);
            }
            // RC209 (raid 20261129-214646, Interchange, 763.96 / 773.5 s): Ghost and Leon stood 0.6 m below leg 2's staging point
            // (an off-NavMesh trailer bed) in the pocket beside it; RetrySame walked into the step again and RouteAround then
            // walked a 194 m plain path for a player 20 m away. A body below a staging point it cannot walk to neither walks
            // there again (Restage, RetrySame) nor takes a long way round: on along a short plain way, else the last step.
            if (i.Previous == RecoveryStep.None && i.BelowStaging)
            {
                skipped = Add(Add(skipped, RecoveryStep.Restage, BelowStagingReason), RecoveryStep.RetrySame, BelowStagingReason);
                if (i.WayOnShort && Precondition(i, RecoveryStep.RouteAround) == null) return Step(RecoveryStep.RouteAround, left, skipped);
                return Last(i, Add(skipped, RecoveryStep.RouteAround, "wayOnLong"));
            }
            // RC174a: the same for a failure without an attempt (RescueSearch is the last step of its order)
            if (i.Previous == RecoveryStep.None && i.RescueFirst)
            {
                string first = Precondition(i, RecoveryStep.RescueSearch);
                if (first == null) return Step(RecoveryStep.RescueSearch, left, skipped);
                skipped = Add(skipped, RecoveryStep.RescueSearch, first);
            }
            // RC173n (raid 20261120-133137, Jump #89 / #88): a Jump that could not run up - crowded, no sprint, missed takeoff,
            // a stalled line - takes a link beside it that needs no run-up first (Vault #126 by #89, Climb #31 by #88); the
            // Restage / RetrySame steps would run up again through the same bodies
            if (i.Previous == RecoveryStep.None && i.RunUpFailed)
            {
                string why = Precondition(i, RecoveryStep.AlternateTemplate);
                if (why == null) return Step(RecoveryStep.AlternateTemplate, left, skipped);
                skipped = Add(skipped, RecoveryStep.AlternateTemplate, why);
            }
            return Walk(i, NoAttemptOrder, left, skipped);
        }

        private static Decision Walk(in Input i, RecoveryStep[] order, float left, string skipped)
        {
            int from = 0;
            int at = Array.IndexOf(order, i.Previous);
            if (at >= 0) from = at + 1;
            for (int k = from; k < order.Length; k++)
            {
                string why = Precondition(i, order[k]);
                if (why == null) return Step(order[k], left, skipped);
                skipped = Add(skipped, order[k], why);
            }
            return Last(i, skipped);
        }

        /// <summary>Null when the step may run, otherwise why it is skipped.</summary>
        internal static string Precondition(in Input i, RecoveryStep s)
        {
            switch (s)
            {
                case RecoveryStep.Restage:
                    if (i.AlreadyRestaged) return "alreadyRestaged";
                    if (!i.HasRoomToRestage) return "noRoomBehindStaging";
                    if (!i.EntryStillValid) return "entryInvalid";
                    return null;
                case RecoveryStep.RetrySame:
                case RecoveryStep.RetryTransient:
                    if (i.AlreadyRetried) return "alreadyRetried";
                    if (!i.EntryStillValid) return "entryInvalid";
                    if (s == RecoveryStep.RetryTransient && !i.CauseIsTransient) return "notTransient";
                    return null;
                case RecoveryStep.RestartFromStart:
                    // RC196: once per failure episode, only for a stall that never reached the far side
                    if (i.AlreadyRestarted) return "alreadyRestarted";
                    if (!i.StalledBeforeFar) return "notStalledBeforeFar";
                    if (!i.EntryStillValid) return "entryInvalid";
                    return null;
                case RecoveryStep.RouteAround:
                    return i.PathExistsWithoutEdge ? null : "noPathWithoutEdge";
                case RecoveryStep.ReturnAndRouteAround:
                    // RC172b3: a follower inside a Walk lane is not walked back out of it (the last step puts it on the NavMesh)
                    if (i.IsFollower && i.BodyInLane && i.EdgeClass == EdgeClass.Walk) return "bodyInLane";
                    return i.PathExistsWithoutEdge ? null : "noPathWithoutEdge";
                case RecoveryStep.RescueSearch:
                    if (!i.RescueAllowed) return "rescueNotAllowed";
                    return i.HasRescueCandidate ? null : "noRescueCandidate";
                case RecoveryStep.AlternateTemplate:
                    // RC172b3 (raid 20261117-202849, 323.7 s): the alternate's staging point is back at the entry - a body inside
                    // the van walked out again ("approachStalled") and turned around
                    if (i.BodyInLane && i.EdgeClass == EdgeClass.Walk) return "bodyInLane";
                    return i.HasAlternateTemplate ? null : "noAlternateEdge";
                case RecoveryStep.ZeroShotRescue:
                    if (!i.RescueAllowed) return "rescueNotAllowed";
                    if (i.EdgeClass != EdgeClass.Walk && i.EdgeClass != EdgeClass.VaultClimb) return "classNotRescuable";
                    if (!i.HasRescueCandidate) return "noRescueCandidate";
                    return i.RescueSuccessEstimate >= RescueMinSuccessEstimate ? null : "rescueEstimateLow";
                default:
                    return null;
            }
        }

        /// <summary>Seconds a step may take (architecture 5.1); 0 = immediate.</summary>
        internal static float StepBudget(RecoveryStep s)
        {
            switch (s)
            {
                case RecoveryStep.Restage: return 2f;
                case RecoveryStep.RetrySame: return 3f;
                case RecoveryStep.RescueSearch: return 2f;
                case RecoveryStep.TreatAsPartial: return 1.5f;
                case RecoveryStep.UnstickToNearestEnd: return 2f;
                case RecoveryStep.RetryTransient: return 3f;
                case RecoveryStep.RestartFromStart: return 3f;   // RC196: the walk back to the staging point (as RetrySame)
                case RecoveryStep.AlternateTemplate: return 3f;
                case RecoveryStep.ZeroShotRescue: return 3f;
                case RecoveryStep.ReturnAndRouteAround: return 2f;
                default: return 0f;     // RouteAround, Teleport, ReleaseUnreachable: immediate
            }
        }

        /// <summary>Per-class link cooldown the step leaves behind for the bot (seconds).</summary>
        internal static float CooldownSeconds(RecoveryStep s)
        {
            switch (s)
            {
                case RecoveryStep.RouteAround: return RouteAroundCooldownSeconds;
                case RecoveryStep.ReturnAndRouteAround: return ReturnRouteCooldownSeconds;
                case RecoveryStep.ReleaseUnreachable: return UnreachableCooldownSeconds;
                case RecoveryStep.Teleport: return RouteAroundCooldownSeconds;
                default: return 0f;
            }
        }

        internal static bool IsFinal(RecoveryStep s) => s == RecoveryStep.Teleport || s == RecoveryStep.ReleaseUnreachable;

        // RC173m (raid 20261120-121921): Knight's RetrySame at WalkThrough #222 gave the grant to a closer teammate (RC172c6) and
        // waited third in line; Ghost's RetrySame at Jump #89 stood at the staging point behind a crossing teammate. Both steps ran
        // out of time while the bot waited for its turn, and the last step teleported them. A retry that reaches the line is a
        // result: the bot waits like any other in line (the queue's own limits watch it), twice per crossing at most.
        internal const int MaxRequeuesPerCrossing = 2;

        /// <summary>RC173m: a Restage / RetrySame / RetryTransient whose bot now waits in the link's line ends there ("requeued").</summary>
        internal static bool EndsInLine(RecoveryStep step, bool waitingInLine, int requeuesThisCrossing)
            => waitingInLine && requeuesThisCrossing < MaxRequeuesPerCrossing &&
               (step == RecoveryStep.Restage || step == RecoveryStep.RetrySame || step == RecoveryStep.RetryTransient ||
                step == RecoveryStep.AlternateTemplate ||   // RC173n: the stand-in link's line is a result too
                step == RecoveryStep.RestartFromStart);     // RC196

        /// <summary>Steps that are a definite result as soon as they are applied (no budget to wait for).</summary>
        internal static bool IsImmediate(RecoveryStep s) => StepBudget(s) <= 0f;

        /// <summary>
        /// The last step: a PIT follower is teleported (Recovery). Any other bot is released with "unreachable" and a
        /// cooldown - unless its body is stranded off the NavMesh and it may be teleported (test bots), then it is put
        /// back at the nearer end first.
        /// </summary>
        internal static RecoveryStep LastStep(bool isFollower, bool mayTeleport, bool bodyOffNavMesh)
            => isFollower || (mayTeleport && bodyOffNavMesh) ? RecoveryStep.Teleport : RecoveryStep.ReleaseUnreachable;

        /// <summary>Body side from the progress along the link (fraction 0..1) and, for a drop, whether it descended.</summary>
        internal static BodySide SideOf(EdgeClass c, float fraction, bool descended, bool airborne)
        {
            if (float.IsNaN(fraction)) fraction = 0f;
            if (c == EdgeClass.Drop)
            {
                // RC173o (raid 20261120-143844, DropDown #1000031): a body that fell 3.2 m to the floor below read "airborne" on the
                // failing frame (sliding on); called Middle, it walked toward the staging point 3 m up and was teleported back up,
                // where its two teammates had landed and gone on. Below the lip it is on the exit side, airborne or not.
                if (airborne) return descended ? BodySide.ExitSide : BodySide.Middle;
                return descended ? BodySide.ExitSide : BodySide.EntrySide;
            }
            if (fraction <= 0.15f) return BodySide.EntrySide;
            if (fraction >= 0.85f) return BodySide.ExitSide;
            return BodySide.Middle;
        }

        internal static FailureClass ClassOf(FailureCause c)
            => c == FailureCause.ApproachStalled || c == FailureCause.AlignTimeout || c == FailureCause.QueueTimeout ||
               c == FailureCause.EntryInvalid || c == FailureCause.BodyBlocked || c == FailureCause.ExecutorRefusedBegin
                ? FailureClass.NoAttempt : FailureClass.Attempted;

        /// <summary>Executor / state-machine failure names to causes.</summary>
        internal static FailureCause CauseOf(string reason)
        {
            string r = reason ?? string.Empty;
            if (r.StartsWith("forced:", StringComparison.Ordinal) &&
                Enum.TryParse(r.Substring(7), false, out FailureCause forced)) return forced;
            if (r.StartsWith("jumpRefused", StringComparison.Ordinal)) return FailureCause.EngineRejected;   // RC171: stamina / body condition
            switch (r)
            {
                case "approachTimeout":
                case "approachStalled": return FailureCause.ApproachStalled;
                case "queueTimeout":
                case "queueStalled": return FailureCause.QueueTimeout;
                case "entryInvalid":
                case "leaseRefused": return FailureCause.EntryInvalid;
                case "bodyBlocked": return FailureCause.BodyBlocked;
                case "motionRejected": return FailureCause.EngineRejected;
                case "lateralDrift": return FailureCause.OffCourse;
                case "fellBelowCorridor":
                case "fellOffLane":   // RC204
                case "landingInvalid":
                case "airborneTimeout": return FailureCause.LandingInvalid;
                case "fellShort": return FailureCause.FellShort;
                case "doorLocked": return FailureCause.ExecuteStalled;          // RC169c: not transient: alternate / route around
                // RC169d: EFT did not finish the door interaction in time (raid 20261113-124940: the door opened soon
                // after); one retry over the same link first instead of hiding the class for 120 s
                case "doorTimeout":
                case "doorInteractFailed": return FailureCause.EngineRejected;
                // RC170 Vault / Climb: no entry acquired or no usable parameters (nothing injected); EFT did not take the
                // injected action (one retry); the action ended on the entry side or off the landing.
                case "vaultEntryNotAcquired": return FailureCause.EntryInvalid;
                case "vaultParametersInvalid": return FailureCause.ExecutorRefusedBegin;
                case "vaultNoState":
                case "vaultInjectFailed": return FailureCause.EngineRejected;
                case "vaultBackOnEntrySide": return FailureCause.FellShort;
                case "vaultStateTimeout": return FailureCause.ExecuteStalled;
                // RC171 Jump: the takeoff never came (entry, missed window, no sprint, busy body) or EFT did not take the
                // jump (one retry); the body came down short of the far side.
                case "jumpEntryNotAcquired":
                case "jumpTakeoffMissed": return FailureCause.EntryInvalid;
                case "jumpCannotSprint":
                case "jumpDataMissing": return FailureCause.ExecutorRefusedBegin;
                case "jumpNoState": return FailureCause.EngineRejected;
                // RC171h crouch passage: the body did not go down at the gate (nothing walked: no attempt); the pose rose
                // while walking (the passage was not walked as learned)
                case "postureNotReached": return FailureCause.EntryInvalid;
                case "postureLost": return FailureCause.ExecuteStalled;
                case "jumpFellShort":
                case "jumpLandedShort": return FailureCause.FellShort;
                default: return FailureCause.ExecuteStalled; // noProgress, executeTimeout, executorFailed
            }
        }

        internal const float LaneResumeMinAlong = 0.3f, LaneResumeMaxLateral = 1.0f;   // RC172b3

        /// <summary>RC172b3: a Walk body that is inside its lane (past the entry, near the lane line, before its end).</summary>
        internal static bool InLane(float along, float lateral, float length)
            => !float.IsNaN(along) && !float.IsNaN(lateral) && along >= LaneResumeMinAlong && along <= length && Math.Abs(lateral) <= LaneResumeMaxLateral;

        /// <summary>
        /// RC172b3: a Walk failure inside the lane that walking on may fix (stalled, blocked, the engine refused the input):
        /// resume forward from where the body is, not from the staging point.
        /// </summary>
        internal static bool ResumesInLane(EdgeClass c, FailureCause cause, bool bodyInLane)
            => c == EdgeClass.Walk && bodyInLane &&
               (cause == FailureCause.ExecuteStalled || cause == FailureCause.BodyBlocked || cause == FailureCause.EngineRejected);

        /// <summary>RC172b3: the first step of an attempted failure is the in-lane resume (not on the exit side: that is done).</summary>
        internal static bool ResumeFirst(in Input i)
            => i.Failure.Side != BodySide.ExitSide && ResumesInLane(i.EdgeClass, i.Failure.Cause, i.BodyInLane) && Precondition(i, RecoveryStep.RetryTransient) == null;

        // RC196 (raid 20261125-212139, the pipe and the window sill): a short dip in the pipe top before its lip. Chris's
        // temporary DropDown #1000031 ran in at 2.7 m/s, sank into the dip (y 9.25, the lip 9.40) and stopped against the lip
        // 1.3 m along its 2.6 m run-in, still on the pipe (fall 0.01 m); Ghost's lane #2000016 stopped in the same dip. A Drop
        // stall is no transient cause, so Chris went straight to the last step; Ghost's in-lane resume pushed on from inside
        // the dip and stopped again. Knight crossed the same run-in from the same staging point a few seconds before, and the
        // same straight lane was crossed seven times of eight: the dip stops a bot now and then, not always. A Walk or Drop
        // that stalled before its far side (never fell, never reached the exit side) is walked once more from its staging
        // point - after the in-lane resume, before the alternates and the last step.

        /// <summary>
        /// RC196: an attempted Walk / Drop failure that stalled (ExecuteStalled) on the entry side or in the middle, and - for
        /// a Drop - without going down. Such a body still stands on the floor it set out from: walking the step again from its
        /// staging point is a fresh try.
        /// </summary>
        internal static bool StalledBeforeFar(EdgeClass c, FailureClass cls, FailureCause cause, BodySide side, bool wentDown)
            => (c == EdgeClass.Walk || c == EdgeClass.Drop) && cls == FailureClass.Attempted && cause == FailureCause.ExecuteStalled &&
               side != BodySide.ExitSide && !wentDown;

        /// <summary>Causes worth one more try with the same action (blocked, engine refused the input).</summary>
        internal static bool IsTransient(FailureCause c, bool blockedByBody)
            => c == FailureCause.BodyBlocked || c == FailureCause.EngineRejected || (c == FailureCause.ExecuteStalled && blockedByBody);

        // RC204 (Interchange raid 20261129-134933): from the ground the fallen body stood on, the plain way to the player ran
        // 188 - 196 m round the block for a player 15 - 20 m away. A way on is short within ShortWayOnScale x the straight
        // distance + ShortWayOnSlackMetres.
        internal const float ShortWayOnScale = 2.5f, ShortWayOnSlackMetres = 10f;

        /// <summary>
        /// RC209: the body stands more than <see cref="BelowStagingMetres"/> below the staging point, within
        /// <see cref="BelowStagingPlanarMetres"/> of it, and the staging point cannot be walked to from there (off the plain
        /// NavMesh, or no short plain path - ShortWayOn).
        /// </summary>
        internal const float BelowStagingMetres = 0.4f, BelowStagingPlanarMetres = 2.5f;
        internal const string BelowStagingReason = "bodyBelowStaging";

        internal static bool BelowStagingPoint(float stagingAboveBody, float planarToStaging, bool stagingWalkable)
            => !float.IsNaN(stagingAboveBody) && !float.IsNaN(planarToStaging) &&
               stagingAboveBody > BelowStagingMetres && planarToStaging <= BelowStagingPlanarMetres && !stagingWalkable;

        /// <summary>RC204: the failure is a Walk that fell off its lane (WalkPolicy.FellOffLane).</summary>
        internal static bool FellOffLane(EdgeClass c, string detail) => c == EdgeClass.Walk && detail == "fellOffLane";

        /// <summary>RC204: a complete plain path no longer than ShortWayOnScale x the straight distance + ShortWayOnSlackMetres.</summary>
        internal static bool ShortWayOn(float pathLength, float straight)
        {
            if (float.IsNaN(pathLength) || float.IsNaN(straight) || float.IsInfinity(pathLength) || pathLength < 0f || straight < 0f) return false;
            return pathLength <= straight * ShortWayOnScale + ShortWayOnSlackMetres;
        }

        // RC204 (Interchange raid 20261129-134933, eight times): the ladder's alternate and a Jump's stand-in were links whose
        // staging point stood on the floor above the body (0.6 - 1.2 m up) and the plain way there ran 190 m round; the
        // approach stalled and the follower was teleported, or walked the 196 m. An alternate is taken only where its staging
        // point is reached on foot: a plain path no longer than AlternateDetourScale x the straight distance +
        // AlternateDetourSlackMetres, or - without a plain path from the body (inside a link) - within AlternateLevelDy and
        // AlternateNearMetres of it.
        internal const float AlternateDetourScale = 2f, AlternateDetourSlackMetres = 8f, AlternateLevelDy = 0.5f, AlternateNearMetres = 4f;

        /// <summary>RC204: the alternate's staging point is reached on foot from the body (on the same floor).</summary>
        internal static bool AlternateOnFoot(float plainPath, float planar, float dy)
        {
            if (float.IsNaN(planar) || float.IsInfinity(planar) || planar < 0f) return false;
            if (!float.IsNaN(plainPath) && !float.IsInfinity(plainPath) && plainPath >= 0f)
                return plainPath <= planar * AlternateDetourScale + AlternateDetourSlackMetres;
            return !float.IsNaN(dy) && Math.Abs(dy) <= AlternateLevelDy && planar <= AlternateNearMetres;
        }

        private static Decision Step(RecoveryStep s, float left, string skipped)
            => new Decision { Step = s, BudgetSeconds = Math.Min(StepBudget(s), left), SkippedBecause = skipped };

        private static Decision Last(in Input i, string skipped)
        {
            RecoveryStep s = LastStep(i.IsFollower, i.MayTeleport, i.BodyOffNavMesh);
            return new Decision { Step = s, BudgetSeconds = 0f, SkippedBecause = skipped, Final = true };
        }

        private static string Add(string list, RecoveryStep s, string why) => (list == null ? "" : list + ",") + s + ":" + why;
    }

    /// <summary>
    /// RC169 recovery tickets (architecture 5.2): one ticket per bot; a new ticket voids the old one (generation).
    /// A ticket is valid for 5 s from its issue and only while the goal it was computed for has not moved 5 m;
    /// a stale ticket is re-issued from the current goal (never an old target). Pure - no Unity types.
    /// </summary>
    internal static class TicketPolicy
    {
        internal const float ValiditySeconds = 5f;
        internal const float GoalMoveMetres = 5f;

        internal static bool IsStale(float issuedAt, float now, V3 goalAtIssue, V3 goalNow)
        {
            if (now - issuedAt > ValiditySeconds) return true;
            if (float.IsNaN(goalAtIssue.X) || float.IsNaN(goalNow.X)) return false;
            V3 d = goalNow - goalAtIssue;
            return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z) > GoalMoveMetres;
        }
    }
}
