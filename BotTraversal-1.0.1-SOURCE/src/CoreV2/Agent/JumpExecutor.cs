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
        internal int SprintCorrections;    // RC171c: run-ups started again because the body was not sprinting near the takeoff
        private readonly List<TraversalEdge> laneScratch = new List<TraversalEdge>(4);
        private Vector3 laneEntry, laneExit;

        internal float Length => length;
        internal float Span => span;
        internal Vector3 Direction => dir;
        /// <summary>Progress for the arbiter's body side: 0 until the body left the ground (it is on the takeoff side).</summary>
        internal float Fraction => !Started || length < 1e-3f ? 0f : Mathf.Clamp01(Along / length);
        /// <summary>EFT carries the body (no forced test failure).</summary>
        internal bool NativeActive => Phase == JumpPhase.Triggered || Phase == JumpPhase.Airborne;
        /// <summary>The body is in the run-up, facing the jump direction.</summary>
        internal bool FacesJump => Phase == JumpPhase.RunUp || Phase == JumpPhase.Triggered || Phase == JumpPhase.Airborne;

        internal bool Begin(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player, float now)
        {
            data = edge?.Jump;
            staging = stagingPoint; settle = settlePoint;
            FailureReason = null; Completion = null; TakeoffBlock = null; Refused = null;
            Blocks.Clear();
            Triggered = Started = JumpNow = WantsSprint = false;
            SawJumpState = LandingUnsteady = false;
            Corrections = 0; SpeedCap = float.NaN; StateLatency = -1f; AirSeconds = 0f; LandForward = 0f; LandDrop = 0f; LandToSettle = -1f; MaxHeight = 0f;
            ToRunUp = 0f; SprintSeconds = 0f; sprintAskedAt = -1f; runUp = 0f; StartSpeedAlong = 0f; RunUpShortened = RaisedLanding = false;
            RunUpLane = -1; FarSide = false; SprintCorrections = 0;   // RC171c
            verticalSpeed.Reset();   // RC173j
            AtForward = AtLateral = AtFacing = AtHeading = AtSpeed = AtLead = AtDistance = 0f; AtState = null; AtSprinting = false;
            Vector3 pos = player.Position;
            length = Planar(staging, settle);
            if (data == null)
            {
                FailureReason = "jumpDataMissing";
                Phase = JumpPhase.RunUp;
                return false;
            }
            sprintJump = data.Sprint;
            rawStart = U(data.RawStart); rawEnd = U(data.RawEnd);
            dir = rawEnd - rawStart; dir.y = 0f;
            if (dir.sqrMagnitude < 0.09f) { dir = U(edge.Axis); dir.y = 0f; }
            if (dir.sqrMagnitude < 1e-6f) { dir = settle - staging; dir.y = 0f; }
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            span = Vector3.Dot(rawEnd - rawStart, dir);
            Measure(player);
            Vector3 v = player.Velocity; v.y = 0f;
            StartSpeedAlong = Vector3.Dot(v, dir);
            // RC171b: the standing run-up unless the body already runs along the line far enough back
            PlaceLeadIn(JumpPolicy.RunUpFor(sprintJump, 0, Forward, Lateral, StartSpeedAlong));
            entryStartedAt = now;
            entryBudget = JumpPolicy.EntryBudget(Planar(pos, leadIn));
            // RC173f: a body already running along the line in the jump's gait goes straight into the run-up
            EPlayerState state0 = player.CurrentStateName;
            Rolling = RollingStartPolicy.Jump(sprintJump, Forward, Lateral, FacingDot, HeadingDot, StartSpeedAlong,
                                              state0 == EPlayerState.Run, state0 == EPlayerState.Sprint, runUp);
            RollingMissed = false;
            Enter(!Rolling && JumpPolicy.NeedsLeadIn(Forward, Lateral, runUp) ? JumpPhase.LeadIn : JumpPhase.RunUp, pos, now);
            return true;
        }

        /// <summary>
        /// RC171b: the run-up point on the jump line behind the takeoff point. Shortened (to the RC171 run-up at least) where
        /// the NavMesh behind the takeoff point ends sooner (a wall); only the height comes from the NavMesh.
        /// RC171c: a learned Walk lane ending at the takeoff point along the jump line (a ramp, #197 into #89) is run-up
        /// room too: the run-up may reach back onto it (its height then comes from the lane).
        /// </summary>
        private void PlaceLeadIn(float metres)
        {
            runUp = metres;
            RunUpLane = -1;
            int mask = NavMesh.AllAreas & ~Topology.LinkRules.AllAreasMask;
            Vector3 from = rawStart;
            float navRoom = float.PositiveInfinity;
            if (NavMesh.SamplePosition(rawStart, out NavMeshHit start, 0.6f, mask)) from = start.position;
            if (NavMesh.Raycast(from, from - dir * metres, out NavMeshHit edgeHit, mask))
            {
                float room = Planar(from, edgeHit.position) - 0.3f;
                navRoom = room;
                float lane = LaneRoom();   // RC171c
                if (lane <= room) RunUpLane = -1;
                float shortened = Mathf.Max(JumpPolicy.RunUpMetres(sprintJump), Mathf.Max(room, lane));
                if (shortened < metres) { runUp = shortened; RunUpShortened = true; }
            }
            leadIn = rawStart - dir * runUp;
            if (RunUpLane >= 0 && runUp > navRoom)
            {
                float t = Mathf.InverseLerp(ForwardOf(laneEntry), ForwardOf(laneExit), -runUp);
                leadIn.y = Mathf.Lerp(laneEntry.y, laneExit.y, t);
            }
            else if (NavMesh.SamplePosition(leadIn, out NavMeshHit hit, 0.6f, mask)) leadIn.y = hit.position.y;
        }

        /// <summary>RC171c: the run-up room of the best learned Walk lane into the takeoff point (0: none); sets RunUpLane.</summary>
        private float LaneRoom()
        {
            RunUpLane = -1;
            Topology.PrivateLinkPublisher.WalksEndingNear(rawStart, JumpPolicy.LaneExitGap, laneScratch);
            float best = 0f;
            foreach (var e in laneScratch)
            {
                Vector3 a = U(e.Entry), b = U(e.Exit);
                Vector3 axis = b - a; axis.y = 0f;
                if (axis.sqrMagnitude < 0.25f) continue;
                float lateral = Mathf.Max(Mathf.Abs(LateralOf(a)), Mathf.Abs(LateralOf(b)));
                if (e.Lane != null) foreach (var v in e.Lane) lateral = Mathf.Max(lateral, Mathf.Abs(LateralOf(U(v))));
                float room = JumpPolicy.LaneRoom(Planar(b, rawStart), b.y - rawStart.y, Vector3.Dot(axis.normalized, dir), ForwardOf(a), lateral);
                if (room > best) { best = room; RunUpLane = e.Id; laneEntry = a; laneExit = b; }
            }
            return best;
        }

        private float ForwardOf(Vector3 p) { Vector3 r = p - rawStart; r.y = 0f; return Vector3.Dot(r, dir); }
        private float LateralOf(Vector3 p) { Vector3 r = p - rawStart; r.y = 0f; return Vector3.Dot(r, new Vector3(-dir.z, 0f, dir.x)); }

        /// <summary>RC171c: run up again from further back (a Sprint run-up that never sprinted near the takeoff point).</summary>
        private void RunUpAgain(Vector3 pos, float now)
        {
            PlaceLeadIn(JumpPolicy.StandingRunUpMetres(sprintJump, Corrections));
            entryStartedAt = now;
            entryBudget = JumpPolicy.EntryBudget(Planar(pos, leadIn));
            Enter(JumpPhase.LeadIn, pos, now);
        }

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
                {
                    if (EntryTimedOut(now)) return Fail("jumpEntryNotAcquired", "entryTimeout");
                    float d = Planar(pos, leadIn);
                    ToRunUp = d;
                    if (-d >= bestForward + JumpPolicy.ProgressEpsilon) { bestForward = -d; lastProgressAt = now; }
                    if (d <= JumpPolicy.LeadInArriveMetres || !JumpPolicy.NeedsLeadIn(Forward, Lateral, runUp))
                    {
                        Enter(JumpPhase.RunUp, pos, now);
                        return ExecutorStatus.Running;
                    }
                    if (now - lastProgressAt > (blockedByBody ? DropPolicy.BlockedNoProgressSeconds : JumpPolicy.EntryNoProgressSeconds))
                        return Fail("jumpEntryNotAcquired", "leadInStalled");
                    direction = leadIn - pos; direction.y = 0f;
                    SpeedCap = JumpPolicy.LeadInSpeed;
                    return ExecutorStatus.Running;
                }
                case JumpPhase.RunUp:
                {
                    if (EntryTimedOut(now)) return Fail("jumpEntryNotAcquired", "entryTimeout");
                    if (sprintJump)
                    {
                        WantsSprint = true;
                        // RC171c: the Sprint wait counts from when the body faces along the line (#89: the turn after the walk
                        // back took 1.3 - 2.8 s of the 1.5 s); a body not sprinting near the takeoff point runs up again
                        if (sprintAskedAt < 0f && FacingDot >= JumpPolicy.SprintFacingDot) sprintAskedAt = now;
                        if (state == EPlayerState.Sprint) SprintSeconds += Time.deltaTime;
                        string late = JumpPolicy.SprintLate(Forward, Speed, sprintAskedAt < 0f ? -1f : now - sprintAskedAt, SprintSeconds,
                                                            mc == null || mc.CanSprint, Corrections);
                        if (late == "correct")
                        {
                            Corrections++; SprintCorrections++;
                            RunUpAgain(pos, now);
                            return ExecutorStatus.Running;
                        }
                        if (late != null) return Fail("jumpCannotSprint", late);
                    }
                    var t = new JumpPolicy.Takeoff
                    {
                        Forward = Forward, Lateral = Mathf.Abs(Lateral), FacingDot = FacingDot, HeadingDot = HeadingDot, Speed = Speed,
                        Grounded = grounded, CanJump = mc != null && mc.CanJump, Transition = state == EPlayerState.Transition,
                        RunState = state == EPlayerState.Run, SprintState = state == EPlayerState.Sprint
                    };
                    string block = JumpPolicy.Block(sprintJump, t);
                    if (block == null)
                    {
                        // legacy ValidateProbePreconditions: no takeoff while the hands or the body are busy
                        string busy = VaultClimbExecutor.BodyBusy(bot, player);
                        if (busy != null) return Fail("jumpBodyBusy", busy);
                        AtForward = Forward; AtLateral = t.Lateral; AtFacing = FacingDot; AtHeading = HeadingDot; AtSpeed = Speed;
                        AtLead = JumpPolicy.TakeoffLead(Speed); AtDistance = Planar(pos, rawStart);
                        AtState = state.ToString(); AtSprinting = MotionDriver.IsSprinting(bot);
                        JumpNow = true;            // the agent calls TryJump through MotionDriver and reports Takeoff()
                        direction = dir;
                        SpeedCap = JumpPolicy.RunSpeed;
                        WantsSprint = sprintJump;
                        return ExecutorStatus.Running;
                    }
                    TakeoffBlock = block;
                    Blocks[block] = Blocks.TryGetValue(block, out int n) ? n + 1 : 1;
                    if (JumpPolicy.Overshot(Forward))
                    {
                        // past the takeoff point without jumping (legacy MissedJumpWindow): back to the run-up point, at most twice
                        // RC173f: a rolling start's first miss walks back to the standing run-up, without using up a correction
                        if (RollingStartPolicy.FreeMiss(Rolling, RollingMissed)) RollingMissed = true;
                        else if (++Corrections > JumpPolicy.MaxCorrections) return Fail("jumpTakeoffMissed", "overshot:" + block);
                        // RC171b: each correction runs up from further back, with a fresh entry budget
                        PlaceLeadIn(JumpPolicy.StandingRunUpMetres(sprintJump, Corrections));
                        entryStartedAt = now;
                        entryBudget = JumpPolicy.EntryBudget(Planar(pos, leadIn));
                        Enter(JumpPhase.LeadIn, pos, now);
                        return ExecutorStatus.Running;
                    }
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
