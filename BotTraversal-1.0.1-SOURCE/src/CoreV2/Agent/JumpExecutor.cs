#nullable disable
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC171 Jump executor (docs/CoreV2-JumpContract_zh-TW.md section 5). Ported from the legacy native Jump: run along
    /// the travel line into the learned takeoff point (RawStart) in the demonstrated gait (back to the run-up point
    /// first when the body is too close, past it or off the line), call EFT's own MovementContext.TryJump once inside
    /// the legacy takeoff window (JumpPolicy), hold forward input along the jump direction while EFT carries the body
    /// (EFT keeps the takeoff direction; the input only keeps its speed, as the player held forward), wait for a stable
    /// landing and walk on to the settle point.
    /// Not ported: the legacy V4.29 atomic admission, the cold Run trial and the JumpLanding repair (Core v2 has its
    /// lease and arbiter), the fallback to Vault (contract section 4).
    /// RC173s (JumpForwardPolicy): forward only - the body is never walked back to a run-up point; it runs forward from
    /// where it stands and jumps in the window (a Sprint jump in the Run state at RunTakeoffSpeed, or at any run speed with
    /// no stand-in link); a missed window or a body past the takeoff point is the arbiter's (a stand-in first).
    /// Like the other executors it reports a direction, a speed cap and the gait; the agent writes through MotionDriver.
    /// </summary>
    internal sealed class JumpExecutor
    {
        private Vector3 rawStart, rawEnd, dir, staging, settle, leadIn;
        private JumpData data;
        private bool sprintJump;
        private float length, span, runUp;
        private float entryStartedAt, entryBudget, lastProgressAt, bestForward, runUpStartedAt, sprintAskedAt = -1f;
        private float triggeredAt, airborneAt, landingSince = -1f, groundedStableSince = -1f, settleBest, settleProgressAt;

        internal JumpPhase Phase;
        internal bool Sprint => sprintJump;
        internal bool Triggered, Started, JumpNow, WantsSprint;
        internal int Corrections;
        internal string FailureReason, Completion, TakeoffBlock, Refused;
        internal readonly Dictionary<string, int> Blocks = new Dictionary<string, int>();
        internal float Along, Lateral, Forward, FacingDot, HeadingDot, Speed;
        internal float HeadingCross;   // RC232: the planar heading's share across the jump line (left positive)
        internal float AtLanding;      // RC232: the predicted landing lateral at the takeoff (JumpPolicy.LandingLateral)
        internal float SpeedCap = float.NaN;
        // takeoff sample (G6; legacy learningV414JumpTakeoffCapabilitySnapshot / learningV354JumpRollingActuatorLeadTriggered)
        internal float AtForward, AtLateral, AtFacing, AtHeading, AtSpeed, AtLead, AtDistance;
        internal string AtState;
        internal bool AtSprinting;
        internal float StateLatency = -1f, AirSeconds, LandForward, LandDrop, LandToSettle = -1f, MaxHeight;
        internal bool SawJumpState, LandingUnsteady;
        internal float ToRunUp;            // lead-in distance left to the run-up point (facing rule)
        internal float SprintSeconds;      // run-up time spent in the Sprint state
        internal float RunUp => runUp;     // RC171b: the run-up length of the current entry
        internal float StartSpeedAlong;    // RC171b: speed along the jump line when taken over
        internal bool RunUpShortened;      // RC171b: the NavMesh behind the takeoff point is shorter than the run-up
        internal bool Rolling, RollingMissed;   // RC173f: the run-up started rolling; that rolling start missed once (no correction used)
        internal Vector3 LeadInPoint => leadIn;   // RC173g: the walk back faces the link (FacingPolicy.LeadInFacesLink)
        internal bool RaisedLanding;       // RC171b: came down on a raised surface between the two sides
        internal int RunUpLane = -1;       // RC171c: the learned Walk lane (a ramp) the run-up extends onto (-1: none)
        internal bool FarSide;             // RC171c: a short landing on the far side (NavMesh line to the settle point clear)
        internal int SprintCorrections;    // RC171c: run-ups started again because the body was not sprinting near the takeoff (RC173s: always 0)
        internal bool StandIn;             // RC173s: a stand-in link needs no run-up here (the agent's FindRunUpStandIn)
        internal float DemonstratedSpeed;  // RC173s: the player's approach speed (RunTakeoffSpeed)
        internal string OutOfRange;        // RC173s: why the body cannot run up forward from where it stands (null: in range)
        internal bool RunTakeoff;          // RC173s: a Sprint jump that took off in the Run state (JumpForwardPolicy rule 2)
        internal bool TakeoffSkipped;       // RC203: the takeoff window passed between two ticks (JumpForwardPolicy.TakeoffSkipped)
        internal float MissedFrom = float.NaN, MissedTick = float.NaN;   // RC203 trace: the forward a tick before the miss, the tick's time
        private float lastRunUpForward = float.NaN, lastRunUpAt = -1f;   // RC203

        internal float Length => length;
        internal float Span => span;
        internal Vector3 Direction => dir;
        /// <summary>Progress for the arbiter's body side: 0 until the body left the ground (it is on the takeoff side).</summary>
        internal float Fraction => !Started || length < 1e-3f ? 0f : Mathf.Clamp01(Along / length);
        /// <summary>EFT carries the body (no forced test failure).</summary>
        internal bool NativeActive => Phase == JumpPhase.Triggered || Phase == JumpPhase.Airborne;
        /// <summary>The body is in the run-up, facing the jump direction.</summary>
        internal bool FacesJump => Phase == JumpPhase.RunUp || Phase == JumpPhase.Triggered || Phase == JumpPhase.Airborne;

        internal bool Begin(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player, float now, bool standIn = false)
        {
            data = edge?.Jump;
            staging = stagingPoint; settle = settlePoint;
            FailureReason = null; Completion = null; TakeoffBlock = null; Refused = null;
            Blocks.Clear();
            TakeoffSkipped = false; MissedFrom = MissedTick = float.NaN; lastRunUpForward = float.NaN; lastRunUpAt = -1f;   // RC203
            Triggered = Started = JumpNow = WantsSprint = false;
            SawJumpState = LandingUnsteady = false;
            Corrections = 0; SpeedCap = float.NaN; StateLatency = -1f; AirSeconds = 0f; LandForward = 0f; LandDrop = 0f; LandToSettle = -1f; MaxHeight = 0f;
            ToRunUp = 0f; SprintSeconds = 0f; sprintAskedAt = -1f; runUp = 0f; StartSpeedAlong = 0f; RunUpShortened = RaisedLanding = false;
            RunUpLane = -1; FarSide = false; SprintCorrections = 0;   // RC171c
            StandIn = standIn; DemonstratedSpeed = 0f; OutOfRange = null; RunTakeoff = false;   // RC173s
            verticalSpeed.Reset();   // RC173j
            AtLanding = 0f;   // RC232
            AtForward = AtLateral = AtFacing = AtHeading = AtSpeed = AtLead = AtDistance = 0f; AtState = null; AtSprinting = false;
            Vector3 pos = player.Position;
            length = Planar(staging, settle);
            if (data == null)
            {
                FailureReason = "jumpDataMissing";
                Phase = JumpPhase.RunUp;
                return false;
            }
            Setup(edge, player);
            // RC173s rule 1: no lead-in behind the body - the run-up is the room ahead of it (RC171b's standing run-up and
            // RC171c's ramp lane walked Knight back down #197 up to 6 m, three times)
            runUp = Mathf.Max(0f, -Forward);
            leadIn = pos;
            entryStartedAt = now;
            entryBudget = JumpPolicy.EntryBudget(0f);
            // RC173f: a body already running along the line in the jump's gait (logged; every start is a run-up now)
            EPlayerState state0 = player.CurrentStateName;
            Rolling = RollingStartPolicy.Jump(sprintJump, Forward, Lateral, FacingDot, HeadingDot, StartSpeedAlong,
                                              state0 == EPlayerState.Run, state0 == EPlayerState.Sprint, JumpPolicy.RunUpFor(sprintJump, 0, Forward, Lateral, StartSpeedAlong));
            RollingMissed = false;
            OutOfRange = JumpForwardPolicy.OutOfRange(sprintJump, Forward, Lateral, StartSpeedAlong, state0 == EPlayerState.Sprint, DemonstratedSpeed);
            Enter(JumpPhase.RunUp, pos, now);
            // RC173s rule 3: past the takeoff point is no takeoff from here - the arbiter's (a stand-in first), never a walk back
            if (OutOfRange == JumpForwardPolicy.PastTakeoff) Fail("jumpTakeoffMissed", JumpForwardPolicy.PastTakeoff);
            return true;
        }

        /// <summary>RC173s: the jump line, the body's place on it and its motion, without starting (the agent asks Range first).</summary>
        private void Setup(TraversalEdge edge, Player player)
        {
            sprintJump = data.Sprint;
            DemonstratedSpeed = data.ApproachSpeed;
            rawStart = U(data.RawStart); rawEnd = U(data.RawEnd);
            dir = rawEnd - rawStart; dir.y = 0f;
            if (dir.sqrMagnitude < 0.09f) { dir = U(edge.Axis); dir.y = 0f; }
            if (dir.sqrMagnitude < 1e-6f) { dir = settle - staging; dir.y = 0f; }
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            span = Vector3.Dot(rawEnd - rawStart, dir);
            Measure(player);
            Vector3 v = player.Velocity; v.y = 0f;
            StartSpeedAlong = Vector3.Dot(v, dir);
        }

        /// <summary>
        /// RC173s rule 3: null when the body can run forward from where it stands into this jump's takeoff, else why not
        /// (JumpForwardPolicy.OutOfRange). Changes nothing the next Begin does not set again.
        /// </summary>
        internal string Range(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player)
        {
            data = edge?.Jump;
            if (data == null || player == null) return null;
            staging = stagingPoint; settle = settlePoint;
            length = Planar(staging, settle);
            Setup(edge, player);
            EPlayerState state = player.CurrentStateName;
            return JumpForwardPolicy.OutOfRange(sprintJump, Forward, Lateral, StartSpeedAlong, state == EPlayerState.Sprint, DemonstratedSpeed);
        }

        // RC173s: PlaceLeadIn / LaneRoom / RunUpAgain are gone - the executor never places a run-up point behind the body
        // (JumpForwardPolicy rule 1); the RC171b / RC171c run-up lengths stay in JumpPolicy for the approach point and the range.

        /// <summary>
        /// RC171c: a jumpLandedShort on the far side of the obstacle (a narrow pipe the player jumped well past) is across:
        /// the body stands on the NavMesh at least 0.8 m forward and the NavMesh line from it to the settle point is clear.
        /// </summary>
        private string Across(string verdict, Vector3 pos)
        {
            if (verdict != "jumpLandedShort") return verdict;
            int mask = NavMesh.AllAreas & ~Topology.LinkRules.AllAreasMask;
            if (!NavMesh.SamplePosition(pos, out NavMeshHit body, 0.8f, mask)) return verdict;
            Vector3 to = settle;
            if (NavMesh.SamplePosition(settle, out NavMeshHit s, 0.8f, mask)) to = s.position;
            bool clear = !NavMesh.Raycast(body.position, to, out NavMeshHit _, mask);
            if (!JumpPolicy.FarSide(Forward, body.position.y - pos.y, clear)) return verdict;
            FarSide = true;
            return null;
        }

        private void Enter(JumpPhase p, Vector3 pos, float now)
        {
            Phase = p;
            lastProgressAt = now;
            bestForward = Forward;
            if (p == JumpPhase.LeadIn) bestForward = -Planar(pos, leadIn);   // progress: the distance to the run-up point falls
            if (p == JumpPhase.RunUp) { runUpStartedAt = now; sprintAskedAt = -1f; }
        }

        /// <summary>Where the body is relative to the takeoff point and the jump line, and how it moves.</summary>
        private void Measure(Player player)
        {
            Vector3 pos = player.Position;
            Vector3 r = pos - rawStart; r.y = 0f;
            Forward = Vector3.Dot(r, dir);
            Lateral = Vector3.Dot(r, new Vector3(-dir.z, 0f, dir.x));
            Vector3 s = pos - staging; s.y = 0f;
            Along = Vector3.Dot(s, length > 1e-3f ? (settle - staging).normalized : dir);
            MovementContext mc = player.MovementContext;
            Vector3 fwd = mc != null ? mc.PlayerRealForward : player.LookDirection; fwd.y = 0f;
            FacingDot = fwd.sqrMagnitude > 1e-4f ? Vector3.Dot(fwd.normalized, dir) : -1f;
            Vector3 v = player.Velocity; v.y = 0f;
            Speed = v.magnitude;
            HeadingDot = Speed > 0.05f ? Vector3.Dot(v / Speed, dir) : -1f;
            HeadingCross = Speed > 0.05f ? Vector3.Dot(v / Speed, new Vector3(-dir.z, 0f, dir.x)) : 0f;   // RC232
        }

        /// <summary>One frame. Running with a direction (RC171c: also while landing), Completed or Failed.</summary>
        internal ExecutorStatus Tick(BotOwner bot, Player player, float now, bool blockedByBody, out Vector3 direction)
        {
            direction = Vector3.zero;
            JumpNow = false;
            WantsSprint = false;
            SpeedCap = float.NaN;
            if (FailureReason != null) return ExecutorStatus.Failed;
            Vector3 pos = player.Position;
            Measure(player);
            float measuredVy = verticalSpeed.Update(pos.y, now);   // RC173j: measured, not EFT's Velocity.y
            MovementContext mc = player.MovementContext;
            bool grounded = mc != null && mc.IsGrounded;
            EPlayerState state = player.CurrentStateName;
            switch (Phase)
            {
                case JumpPhase.LeadIn:
                    // RC173s rule 1: never entered (forward only); a stale phase runs up from where the body stands
                    Enter(JumpPhase.RunUp, pos, now);
                    return ExecutorStatus.Running;
                case JumpPhase.RunUp:
                {
                    if (EntryTimedOut(now)) return Fail("jumpEntryNotAcquired", "entryTimeout");
                    if (sprintJump)
                    {
                        // RC173s rule 2: sprint is asked for all the way; a run-up that never reaches the Sprint state is not run
                        // again from further back (RC171c's SprintLate correction) - the takeoff gait decides (Run at RunTakeoffSpeed)
                        WantsSprint = true;
                        if (sprintAskedAt < 0f && FacingDot >= JumpPolicy.SprintFacingDot) sprintAskedAt = now;
                        if (state == EPlayerState.Sprint) SprintSeconds += Time.deltaTime;
                    }
                    var t = new JumpPolicy.Takeoff
                    {
                        Forward = Forward, Lateral = Mathf.Abs(Lateral), FacingDot = FacingDot, HeadingDot = HeadingDot, Speed = Speed,
                        SignedLateral = Lateral, HeadingCross = HeadingCross, Span = span,   // RC232
                        Grounded = grounded, CanJump = mc != null && mc.CanJump, Transition = state == EPlayerState.Transition,
                        RunState = state == EPlayerState.Run, SprintState = state == EPlayerState.Sprint
                    };
                    string block = JumpForwardPolicy.Block(sprintJump, t, DemonstratedSpeed, StandIn);   // RC173s rule 2
                    if (block == null)
                    {
                        // legacy ValidateProbePreconditions: no takeoff while the hands or the body are busy
                        string busy = VaultClimbExecutor.BodyBusy(bot, player);
                        if (busy != null) return Fail("jumpBodyBusy", busy);
                        AtForward = Forward; AtLateral = t.Lateral; AtFacing = FacingDot; AtHeading = HeadingDot; AtSpeed = Speed;
                        AtLanding = JumpPolicy.LandingLateral(Lateral, HeadingDot, HeadingCross, span);   // RC232
                        AtLead = JumpPolicy.TakeoffLead(Speed); AtDistance = Planar(pos, rawStart);
                        AtState = state.ToString(); AtSprinting = MotionDriver.IsSprinting(bot);
                        RunTakeoff = sprintJump && state != EPlayerState.Sprint;   // RC173s rule 2
                        JumpNow = true;            // the agent calls TryJump through MotionDriver and reports Takeoff()
                        direction = dir;
                        SpeedCap = JumpPolicy.RunSpeed;
                        WantsSprint = sprintJump;
                        return ExecutorStatus.Running;
                    }
                    TakeoffBlock = block;
                    Blocks[block] = Blocks.TryGetValue(block, out int n) ? n + 1 : 1;
                    if (n == 0 && block == JumpForwardPolicy.LandingLateral) AgentHost.JumpLandingLateralHeld++;   // RC232: once per crossing
                    // RC173s rule 4: past the takeoff window without jumping (legacy MissedJumpWindow) is the arbiter's - a stand-in
                    // link first - never a walk back to a run-up point (RC171b - RC173f walked back up to twice, 6 m)
                    if (JumpForwardPolicy.Missed(Forward))
                    {
                        // RC203: the forward a tick before, and whether the whole window passed between the two ticks
                        MissedFrom = lastRunUpForward; MissedTick = lastRunUpAt >= 0f ? now - lastRunUpAt : float.NaN;
                        TakeoffSkipped = JumpForwardPolicy.TakeoffSkipped(lastRunUpForward, Forward, Speed);
                        if (TakeoffSkipped) AgentHost.JumpTakeoffsSkipped++;
                        return Fail("jumpTakeoffMissed", "overshot:" + block);
                    }
                    lastRunUpForward = Forward; lastRunUpAt = now;   // RC203
                    if (Forward >= bestForward + JumpPolicy.ProgressEpsilon) { bestForward = Forward; lastProgressAt = now; }
                    if (now - lastProgressAt > (blockedByBody ? DropPolicy.BlockedNoProgressSeconds : JumpPolicy.EntryNoProgressSeconds))
                        return Fail("jumpEntryNotAcquired", "runUpStalled:" + block);
                    // pure pursuit on the jump line through the takeoff point, at full speed (the gait decides how fast)
                    Vector3 target = rawStart + dir * (Forward + JumpPolicy.RunUpLookahead);
                    direction = target - pos; direction.y = 0f;
                    SpeedCap = JumpPolicy.RunSpeed;
                    return ExecutorStatus.Running;
                }
                case JumpPhase.Triggered:
                {
                    bool jumpState = state == EPlayerState.Jump;
                    string after = JumpPolicy.AfterTrigger(now - triggeredAt, jumpState, grounded);
                    if (after == "started")
                    {
                        Started = true; SawJumpState = jumpState; StateLatency = now - triggeredAt;
                        Phase = JumpPhase.Airborne; airborneAt = now;
                    }
                    else if (after != null) return Fail(after, null);
                    // the run-up goes on through EFT's lift delay (legacy: the mover's locomotion carries through the takeoff)
                    direction = dir;
                    SpeedCap = JumpPolicy.RunSpeed;
                    WantsSprint = sprintJump;
                    return ExecutorStatus.Running;
                }
                case JumpPhase.Airborne:
                {
                    bool jumpState = state == EPlayerState.Jump;
                    if (jumpState) SawJumpState = true;
                    AirSeconds = now - airborneAt;
                    MaxHeight = Mathf.Max(MaxHeight, pos.y - rawStart.y);
                    if (AirSeconds > JumpPolicy.AirborneMaxSeconds) return Fail("airborneTimeout", null);
                    if (grounded && !jumpState && AirSeconds > 0.1f)
                    {
                        Phase = JumpPhase.Landing; landingSince = now; groundedStableSince = -1f;
                        return ExecutorStatus.Running;
                    }
                    // EFT keeps the takeoff direction; forward input keeps the takeoff speed (AIR_CONTROL_SAME_DIR), as the player held forward
                    direction = dir;
                    return ExecutorStatus.Running;
                }
                case JumpPhase.Landing:
                {
                    float vy = float.IsNaN(measuredVy) ? 0f : measuredVy;   // RC173j
                    // RC171c: walk on toward the settle point while the landing settles (the player held forward): the body no
                    // longer stands still on a raised surface or rubble for up to 3 s (#101)
                    // RC173j: within the settle radius it walks on along the jump line - it never circles the settle point
                    direction = JumpPolicy.LandingWalksToSettle(Planar(pos, settle)) ? settle - pos : dir; direction.y = 0f;
                    if (now - landingSince > JumpPolicy.LandingMaxSeconds)
                    {
                        // no stable landing seen (rubble): settle from where the body stands if that is a landing
                        if (Across(JumpPolicy.Landed(Forward, span, pos.y, rawEnd.y, settle.y, rawStart.y), pos) != null || Mathf.Abs(vy) > VaultClimbPolicy.DismountMaxVerticalSpeed)
                            return Fail("landingInvalid", null);
                        LandingUnsteady = true;
                        Land(pos, now);
                        return ExecutorStatus.Running;
                    }
                    if (!grounded) { groundedStableSince = -1f; return ExecutorStatus.Running; }
                    if (groundedStableSince < 0f) groundedStableSince = now;
                    bool slow = VerticalSpeedPolicy.Steady(measuredVy, Speed, DropPolicy.LandingMaxVerticalSpeed);   // RC173j
                    if (!JumpPolicy.LandingReady(now - groundedStableSince, slow, JumpPolicy.RaisedLanding(Forward, pos.y, rawStart.y)))
                        return ExecutorStatus.Running;
                    // RC171b: raised landing; RC171c: a short landing on the far side is across
                    string landed = Across(JumpPolicy.Landed(Forward, span, pos.y, rawEnd.y, settle.y, rawStart.y), pos);
                    LandForward = Forward; LandDrop = rawEnd.y - pos.y;
                    if (landed != null) return Fail(landed, null);
                    Land(pos, now);
                    return ExecutorStatus.Running;
                }
                default:   // Settling
                {
                    float d = Planar(pos, settle);
                    LandToSettle = d;
                    if (JumpPolicy.Settled(d, pos.y - settle.y)) { Completion = "settle"; return ExecutorStatus.Completed; }
                    if (-d >= settleBest + WalkPolicy.ProgressStepMetres) { settleBest = -d; settleProgressAt = now; }
                    if (now - settleProgressAt > (blockedByBody ? DropPolicy.BlockedNoProgressSeconds : JumpPolicy.SettleNoProgressSeconds))
                        return Fail("noProgress", null);
                    direction = settle - pos; direction.y = 0f;
                    return ExecutorStatus.Running;
                }
            }
        }

        /// <summary>RC173j: the body's vertical speed from its height (reset at every Begin).</summary>
        private readonly VerticalSpeedMeter verticalSpeed = new VerticalSpeedMeter();

        private void Land(Vector3 pos, float now)
        {
            if (!FarSide && JumpPolicy.Landed(Forward, span, pos.y, rawEnd.y, settle.y) != null) RaisedLanding = true;   // RC171b
            LandForward = Forward; LandDrop = rawEnd.y - pos.y;
            Phase = JumpPhase.Settling; settleBest = -Planar(pos, settle); settleProgressAt = now;
        }

        /// <summary>The agent's TryJump result: refused (EFT's stamina or body condition) or called.</summary>
        internal void Takeoff(bool called, string refused, float now)
        {
            if (!called) { Refused = refused; FailureReason = "jumpRefused:" + (refused ?? "unknown"); return; }
            Triggered = true;
            triggeredAt = now;
            Phase = JumpPhase.Triggered;
        }

        private bool EntryTimedOut(float now) => now - entryStartedAt > entryBudget;

        private ExecutorStatus Fail(string reason, string detail)
        {
            FailureReason = reason;
            if (detail != null) TakeoffBlock = detail;
            return ExecutorStatus.Failed;
        }

        private static float Planar(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }
        private static Vector3 U(V3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
