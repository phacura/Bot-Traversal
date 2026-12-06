#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC171 phases of one Jump crossing. LeadIn: walk back to the run-up point (too close to the takeoff point, past it
    /// or off the line). RunUp: run along the line into the takeoff window in the learned gait. Triggered: TryJump was
    /// called, waiting for EFT's Jump state (or the body leaving the ground). Airborne: EFT carries the body (the agent
    /// holds forward input along the jump direction, as the player did). Landing: grounded again, waiting for a stable
    /// landing. Settling: walk on to the settle point.
    /// </summary>
    internal enum JumpPhase { LeadIn, RunUp, Triggered, Airborne, Landing, Settling }

    /// <summary>
    /// RC171 pure rules of the Jump executor (offline-tested). The numbers are the legacy follower's
    /// (docs/CoreV2-JumpContract_zh-TW.md section 3): takeoff at most 0.16 m past the raw start and not earlier than
    /// clamp(speed x 0.10 s, 0.10, 0.42) m before it, lateral within 0.36 m, body facing within dot 0.955 and moving
    /// within dot 0.94 of the jump direction, at least 1.10 m/s, grounded, CanJump, in Run or Sprint (Sprint for a
    /// Sprint-demonstrated jump), not in Transition. Then MovementContext.TryJump once; EFT's Jump state within 0.65 s.
    /// No Unity types.
    /// </summary>
    internal static class JumpPolicy
    {
        // takeoff window (legacy LearningV350JumpTakeoffHorizon*, LearningV352JumpTakeoffCorridor*, RollingTraversalMinSpeed)
        internal const float HorizonSeconds = 0.10f, HorizonMinMetres = 0.10f, HorizonMaxMetres = 0.42f;
        internal const float MaxOvershoot = 0.16f;
        internal const float MaxLateral = 0.36f;
        internal const float MinFacingDot = 0.955f;
        internal const float MinHeadingDot = 0.94f;
        internal const float MinSpeed = 1.10f;
        internal const float StateWaitSeconds = 0.65f;          // ProbeJumpStateEnterTimeout
        // run-up (new in Core v2: BotMover is paused while the agent holds the body, so the agent runs the run-up)
        internal const float RunUpRunMetres = 1.6f, RunUpSprintMetres = 2.4f;
        internal const float LeadInArriveMetres = 0.3f, LeadInLateral = 0.5f, LeadInSpeed = 0.6f;
        internal const float RunUpLookahead = 0.8f, RunSpeed = 1.0f;
        internal const float SprintWaitSeconds = 1.5f;          // a Sprint jump whose run-up never reaches the Sprint state: not attempted
        internal const float EntryNoProgressSeconds = 1.2f, EntryTimeoutSeconds = 5.0f;
        internal const int MaxCorrections = 2;
        internal const float ProgressEpsilon = 0.04f;
        // after the takeoff
        internal const float AirborneMaxSeconds = 3.0f;
        internal const float FellBelowMetres = 1.0f;            // landed this far below the landing point and the settle point: fell short (into the gap)
        internal const float CrossedFraction = 0.5f;            // landed at least half the jump forward of the takeoff point
        internal const float LandingMaxSeconds = 3.0f;
        internal const float SettleMetres = 0.6f, SettleMaxRise = 1.0f, SettleNoProgressSeconds = 1.2f;
        // RC171b (raid 20261116-103339): #89, a Sprint jump taken over 1-2 m before the takeoff, walked back 2.4 m and
        // ran up from a standstill: it never reached the Sprint state (sprintSeconds 0), overshot twice and timed out.
        // The Sprint jumps that crossed (#88, #90) began the run-up ~3.5 m back at 2.5 m/s and were sprinting after 0.55 s.
        internal const float StandingRunUpSprintMetres = 4.0f, StandingRunUpRunMetres = 1.6f;
        internal const float RunUpPerCorrectionSprint = 1.0f, RunUpPerCorrectionRun = 0.8f;
        internal const float MaxRunUpSprintMetres = 6.0f, MaxRunUpRunMetres = 3.2f;
        internal const float MovingAlongSpeed = 2.0f;            // already running along the line: the short run-up is enough
        internal const float FarBackLateralSlope = 0.3f, MaxLeadInLateral = 1.5f;
        internal const float MaxJumpTakeoverMetres = 5.0f, TakeoverMarginMetres = 0.5f;
        internal const float MaxExecuteSeconds = 24f;            // was 18: the longer run-up and a reset entry budget per correction
        // RC171b: #104 (Run, 4.34 m) came down twice 1.71 m forward 0.64 m ABOVE the takeoff point (landDrop -1.12): a
        // raised surface between the two sides, not a fall into the gap. The crossing goes on to the settle point.
        internal const float RaisedLandingRise = 0.3f, RaisedLandingForward = 0.8f;
        // RC171c (raid 20261116-122626): #89 runs up a ramp (WalkThrough #197, 40 native successes, ends at its takeoff
        // point); the NavMesh behind the takeoff point is only ~3 m (the ramp itself is a learned lane), so the run-up was
        // cut to 2.9 m, and the body, turning 180 degrees after the walk back (1.3 - 2.8 s), never reached the Sprint state
        // within 1.5 s (jumpCannotSprint x7). A learned Walk lane ending at the takeoff point along the jump line is run-up
        // room too; the Sprint wait counts from when the body faces the line; a body still not sprinting near the takeoff
        // point runs up again from further back (a correction) instead of failing.
        internal const float LaneExitGap = 0.75f, LaneExitRise = 0.6f, LaneAxisDot = 0.9f, LaneMaxLateral = 0.6f, LaneClearance = 0.3f;
        internal const float SprintFacingDot = 0.7f, SprintLateMetres = 0.5f, SprintGiveUpSeconds = 4.0f;
        // RC171c: the pipe #102 (Run, span 4.54) came down 1.33 m forward at the landing height on the far side of a narrow
        // pipe (the player jumped much further than needed): jumpLandedShort, and the arbiter walked it back to the entry
        // (3 of 3). A short landing whose NavMesh line to the settle point is clear is across. #101 stood still on rubble
        // for the whole 3 s landing window: the body now walks on while the landing settles and is judged sooner.
        internal const float FarSideMaxDy = 0.6f;
        internal const float RaisedReadySeconds = 0.1f, GroundedReadySeconds = 0.6f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>How far before the raw start the takeoff may come at this speed (legacy V4.49 physical trigger horizon).</summary>
        internal static float TakeoffLead(float speed)
        {
            float s = Finite(speed) ? Math.Max(0f, speed) : 0f;
            float d = s * HorizonSeconds;
            return d < HorizonMinMetres ? HorizonMinMetres : d > HorizonMaxMetres ? HorizonMaxMetres : d;
        }

        /// <summary>Run-up length before the takeoff point: a Sprint jump needs more room to reach the Sprint state.</summary>
        internal static float RunUpMetres(bool sprint) => sprint ? RunUpSprintMetres : RunUpRunMetres;

        /// <summary>One frame of the body at the takeoff, relative to the raw start and the jump direction.</summary>
        internal struct Takeoff
        {
            public float Forward;       // along the jump direction (negative: before the raw start)
            public float Lateral;       // across it (absolute)
            public float FacingDot;     // body forward . jump direction
            public float HeadingDot;    // planar velocity direction . jump direction (-1 when not moving)
            public float Speed;         // planar m/s
            // RC232: the signed lateral (left of the line positive), the heading's signed share across the line, and the jump's
            // span: where the body comes down across the line (LandingLateral). Span 0: not checked.
            public float SignedLateral, HeadingCross, Span;
            public bool Grounded, CanJump, Transition, RunState, SprintState;
        }

        /// <summary>Null when the body may jump this frame; else the first rule it fails (logged as "blocks").</summary>
        internal static string Block(bool sprintJump, in Takeoff t)
        {
            if (!t.Grounded) return "airborne";
            if (t.Transition) return "transition";
            if (t.Forward > MaxOvershoot) return "overshot";
            if (t.Forward < -TakeoffLead(t.Speed)) return "early";
            if (!(t.Lateral <= MaxLateral)) return "lateral";
            if (!(t.FacingDot >= MinFacingDot)) return "facing";
            if (!(t.HeadingDot >= MinHeadingDot)) return "heading";
            if (!(t.Speed >= MinSpeed)) return "speed";
            if (sprintJump ? !t.SprintState : !(t.RunState || t.SprintState)) return "gait";
            if (!t.CanJump) return "canJump";
            return null;
        }

        /// <summary>
        /// RC232 (raid 20261206-223711, a 1.1 m temporary Jump): three followers took off with the same heading dot 0.941 (just
        /// over MinHeadingDot); the one 0.12 m off the line drifting further out fell short into the gap (1.71 m down), the one
        /// on the line heading straight crossed. A body that leaves the ground at an angle comes down that far across the line:
        /// the predicted landing lateral is lateral + span x tan(heading angle), signed; it must stay within MaxLateral too.
        /// </summary>
        internal static float LandingLateral(float signedLateral, float headingDot, float headingCross, float span)
        {
            if (!Finite(signedLateral)) return float.PositiveInfinity;
            if (!Finite(span) || span <= 0f) return Math.Abs(signedLateral);
            if (!Finite(headingDot) || !Finite(headingCross) || headingDot <= 1e-3f) return float.PositiveInfinity;
            return Math.Abs(signedLateral + span * headingCross / headingDot);
        }

        /// <summary>RC232: the landing is on the line (LandingLateral within MaxLateral).</summary>
        internal static bool LandsOnLine(in Takeoff t)
            => t.Span <= 0f || LandingLateral(t.SignedLateral, t.HeadingDot, t.HeadingCross, t.Span) <= MaxLateral;

        /// <summary>Past the takeoff point without jumping (legacy MissedJumpWindow): back to the run-up point.</summary>
        internal static bool Overshot(float forward) => forward > MaxOvershoot;

        /// <summary>Walk back to the run-up point first: past or too close to the takeoff point, or well off the line.</summary>
        internal static bool NeedsLeadIn(float forward, float lateral, bool sprint)
            => forward > -(RunUpMetres(sprint) - 0.4f) || Math.Abs(lateral) > LeadInLateral;

        /// <summary>
        /// RC171b: the run-up from a standstill (and after each overshoot, one metre / 0.8 m more): a Sprint jump needs
        /// room to reach the Sprint state before the takeoff window.
        /// </summary>
        internal static float StandingRunUpMetres(bool sprint, int corrections)
        {
            int c = Math.Max(0, corrections);
            return sprint ? Math.Min(MaxRunUpSprintMetres, StandingRunUpSprintMetres + RunUpPerCorrectionSprint * c)
                          : Math.Min(MaxRunUpRunMetres, StandingRunUpRunMetres + RunUpPerCorrectionRun * c);
        }

        /// <summary>
        /// RC171b: the run-up this entry uses. A body already running along the line (at least 2 m/s) far enough back keeps
        /// the short run-up (RC171); one that must walk back, stands, or overshot before takes the standing run-up.
        /// </summary>
        internal static float RunUpFor(bool sprint, int corrections, float forward, float lateral, float speedAlong)
        {
            if (corrections <= 0 && Finite(speedAlong) && speedAlong >= MovingAlongSpeed && !NeedsLeadIn(forward, lateral, sprint))
                return RunUpMetres(sprint);
            return StandingRunUpMetres(sprint, corrections);
        }

        /// <summary>
        /// RC171b: NeedsLeadIn for a given run-up length. Further back than the run-up the lateral slack grows (the run-up's
        /// pure pursuit straightens the line before the takeoff window), at most 1.5 m.
        /// </summary>
        internal static bool NeedsLeadIn(float forward, float lateral, float runUpMetres)
        {
            if (!Finite(forward) || !Finite(lateral)) return true;
            float slack = Math.Min(MaxLeadInLateral - LeadInLateral, Math.Max(0f, (-forward - runUpMetres) * FarBackLateralSlope));
            return forward > -(runUpMetres - 0.4f) || Math.Abs(lateral) > LeadInLateral + slack;
        }

        /// <summary>
        /// RC171b: the Jump takeover radius around the staging point: the body is taken over at least the standing run-up
        /// (plus 0.5 m) before the takeoff point, so it does not walk back (the staging point is often only 0.7 m before it).
        /// Never below the Walk radius, at most 5 m.
        /// </summary>
        internal static float TakeoverRadius(float walkRadius, bool sprint, float stagingToRawStart)
        {
            float w = Finite(walkRadius) ? walkRadius : 0f;
            float s = Finite(stagingToRawStart) ? Math.Max(0f, stagingToRawStart) : 0f;
            float need = Math.Min(MaxJumpTakeoverMetres, StandingRunUpMetres(sprint, 0) + TakeoverMarginMetres - s);
            return Math.Max(w, need);
        }

        /// <summary>Time allowed to reach the takeoff: 5 s plus the walk back to the run-up point at 1 m/s.</summary>
        internal static float EntryBudget(float leadInMetres) => EntryTimeoutSeconds + (Finite(leadInMetres) ? Math.Max(0f, leadInMetres) : 0f);

        /// <summary>After TryJump: started (EFT's Jump state, or the body left the ground), pending, or EFT did not take it.</summary>
        internal static string AfterTrigger(float sinceTrigger, bool jumpState, bool grounded)
        {
            if (jumpState || !grounded) return "started";
            return sinceTrigger > StateWaitSeconds ? "jumpNoState" : null;
        }

        /// <summary>
        /// Where the body came down once the landing is stable: null (go on to settle) or the failure. Below the landing
        /// point and the settle point by more than a metre: it fell short into whatever it jumped over. Less than half
        /// the jump forward of the takeoff point: it did not get across.
        /// </summary>
        internal static string Landed(float forwardOfRawStart, float jumpSpan, float bodyY, float rawEndY, float settleY)
        {
            float floor = Math.Min(rawEndY, settleY) - FellBelowMetres;
            if (Finite(bodyY) && bodyY < floor) return "jumpFellShort";
            float need = CrossedFraction * (Finite(jumpSpan) ? Math.Max(0f, jumpSpan) : 0f);
            if (!(forwardOfRawStart >= need)) return "jumpLandedShort";
            return null;
        }

        /// <summary>RC171b: came down at least 0.8 m forward on something 0.3 m or more above the takeoff point.</summary>
        internal static bool RaisedLanding(float forwardOfRawStart, float bodyY, float rawStartY)
            => Finite(forwardOfRawStart) && Finite(bodyY) && Finite(rawStartY) &&
               bodyY >= rawStartY + RaisedLandingRise && forwardOfRawStart >= RaisedLandingForward;

        /// <summary>
        /// RC171b: Landed, except that a short landing on a raised surface (RaisedLanding) is no failure: the body goes on to
        /// the settle point (whose own no-progress rule ends it if that surface is a dead end).
        /// </summary>
        internal static string Landed(float forwardOfRawStart, float jumpSpan, float bodyY, float rawEndY, float settleY, float rawStartY)
        {
            string verdict = Landed(forwardOfRawStart, jumpSpan, bodyY, rawEndY, settleY);
            if (verdict == "jumpLandedShort" && RaisedLanding(forwardOfRawStart, bodyY, rawStartY)) return null;
            return verdict;
        }

        /// <summary>
        /// RC171c: the run-up room a learned Walk lane gives behind the takeoff point (0: not a run-up lane). The lane ends
        /// within 0.75 m (and 0.6 m of height) of the takeoff point, runs along the jump direction (dot 0.9), stays within
        /// 0.6 m of the jump line; the room reaches back to its entry (entryForward: negative behind the takeoff point),
        /// less 0.3 m.
        /// </summary>
        internal static float LaneRoom(float exitGap, float exitRise, float axisDot, float entryForward, float maxLateral)
        {
            if (!(exitGap <= LaneExitGap) || !(Math.Abs(exitRise) <= LaneExitRise) || !(axisDot >= LaneAxisDot) ||
                !(maxLateral <= LaneMaxLateral) || !Finite(entryForward)) return 0f;
            return Math.Max(0f, -entryForward - LaneClearance);
        }

        /// <summary>
        /// RC171c: a Sprint run-up that has not reached the Sprint state. sinceFacing: seconds since the body first faced
        /// the line (negative: not yet). Null: run on. "correct": within the takeoff lead + 0.5 m of the takeoff point and
        /// never sprinting - run up again from further back (while corrections are left). "canSprintFalse": EFT refuses
        /// sprinting for 1.5 s. "noSprintState": corrections exhausted, or 4 s facing the line without sprinting.
        /// </summary>
        internal static string SprintLate(float forward, float speed, float sinceFacing, float sprintSeconds, bool canSprint, int corrections)
        {
            if (sprintSeconds > 0f || !(sinceFacing >= 0f)) return null;
            if (!canSprint && sinceFacing > SprintWaitSeconds) return "canSprintFalse";
            if (Finite(forward) && forward > -(TakeoffLead(speed) + SprintLateMetres))
                return corrections < MaxCorrections ? "correct" : "noSprintState";
            if (sinceFacing > SprintGiveUpSeconds) return "noSprintState";
            return null;
        }

        /// <summary>
        /// RC171c: a jumpLandedShort that is across after all: at least 0.8 m forward of the takeoff point, standing on the
        /// NavMesh (within 0.6 m of height), with a clear NavMesh line to the settle point (no obstacle left between).
        /// </summary>
        internal static bool FarSide(float forwardOfRawStart, float bodyToNavMeshDy, bool lineToSettleClear)
            => lineToSettleClear && Finite(forwardOfRawStart) && forwardOfRawStart >= RaisedLandingForward &&
               Finite(bodyToNavMeshDy) && Math.Abs(bodyToNavMeshDy) <= FarSideMaxDy;

        /// <summary>
        /// RC171c: when the landing is judged, groundedSeconds after the body touched down for good (any vertical speed: it
        /// walks on meanwhile). A raised landing at once (0.1 s), a still body after 0.3 s, any grounded body after 0.6 s.
        /// </summary>
        internal static bool LandingReady(float groundedSeconds, bool slow, bool raised)
        {
            if (!Finite(groundedSeconds) || groundedSeconds < 0f) return false;
            if (raised && groundedSeconds >= RaisedReadySeconds) return true;
            if (slow && groundedSeconds >= DropPolicy.LandingStableSeconds) return true;
            return groundedSeconds >= GroundedReadySeconds;
        }

        internal static bool Settled(float planarToSettle, float dy) => planarToSettle <= SettleMetres && Math.Abs(dy) <= SettleMaxRise;

        // ---------------- RC173j: no circling at the landing, the approach ends at the run-up point ----------------

        /// <summary>
        /// RC173j: while the landing settles the body walks toward the settle point only from outside the settle radius;
        /// inside it, it walks on along the jump line (a point it has reached is never circled - DropDown #72's 2.5 s circles).
        /// </summary>
        internal static bool LandingWalksToSettle(float planarToSettle) => Finite(planarToSettle) && planarToSettle > SettleMetres;

        // Raid 20261119-214635, Jump #1000008 (staging point = takeoff point): both followers waited in line, were admitted and
        // walked to the staging point - the takeoff itself - then the run-up walked them 1.6 m back (a turn round) and ran in
        // again. A Vault / Climb has been approached at its run-in point since RC172b3; a Jump is now approached at its
        // standing run-up point, far enough back that an arrival anywhere within the 0.45 m approach radius needs no walk-back.
        internal const float RunUpApproachMargin = 0.1f;

        /// <summary>
        /// RC173j: how far before the takeoff point the admitted approach ends: the standing run-up, minus the 0.4 m the
        /// lead-in rule allows, plus the approach arrival radius and a margin (Run 1.75 m, Sprint 4.15 m).
        /// </summary>
        internal static float RunUpApproachMetres(bool sprint)
            => StandingRunUpMetres(sprint, 0) - 0.4f + AgentStateMachine.ApproachArriveMetres + RunUpApproachMargin;

        /// <summary>
        /// RC173j: the approach point on the jump line (raw start -> raw end, else staging -> settle) behind the takeoff point,
        /// or false when the staging point already lies that far back (it is the run-up point itself). Height: the staging point's.
        /// </summary>
        internal static bool RunUpApproachPoint(Knowledge.V3 rawStart, Knowledge.V3 rawEnd, Knowledge.V3 staging, Knowledge.V3 settle, bool sprint, out Knowledge.V3 point)
        {
            point = staging;
            float dx = rawEnd.X - rawStart.X, dz = rawEnd.Z - rawStart.Z;
            if (dx * dx + dz * dz < 0.09f) { dx = settle.X - staging.X; dz = settle.Z - staging.Z; }
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-3f || float.IsNaN(len)) return false;
            dx /= len; dz /= len;
            float back = RunUpApproachMetres(sprint);
            float stagingForward = (staging.X - rawStart.X) * dx + (staging.Z - rawStart.Z) * dz;
            if (stagingForward <= -back) return false;
            point = new Knowledge.V3(rawStart.X - dx * back, staging.Y, rawStart.Z - dz * back);
            return true;
        }

        /// <summary>The failures that are no attempt (TryJump never took the body off the ground): the arbiter's entry steps.</summary>
        internal static bool IsNoAttempt(string reason)
            => reason == "jumpEntryNotAcquired" || reason == "jumpTakeoffMissed" || reason == "jumpCannotSprint" || reason == "jumpBodyBusy" ||
               reason == "jumpDataMissing" || (reason != null && reason.StartsWith("jumpRefused", StringComparison.Ordinal));
    }
}
