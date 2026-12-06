#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC170 Vault / Climb executor (docs/CoreV2-VaultClimbContract_zh-TW.md section 5). Ported from the legacy native
    /// obstacle executor: walk along the travel line into the learned raw start (back to the run-in point first when
    /// the body is too close, past it or off the line), acquire the entry by the legacy tolerances (VaultClimbPolicy),
    /// then start EFT's own action once with the learned NativeVaultParameters (MotionDriver.InjectVault, no
    /// TryVaulting), write nothing while EFT moves the body, wait for a stable landing and walk on to the settle point.
    /// Not ported: assisted replay of the demonstration, the native-jump and forward-hop fallbacks (contract section 4).
    /// Like the other executors it reports a direction (and a speed cap); the agent writes through MotionDriver.
    /// </summary>
    internal sealed class VaultClimbExecutor
    {
        private Vector3 rawStart, rawEnd, dir, staging, settle, leadIn;
        private VaultData data;
        private bool climb;
        private float lateralTolerance, length;
        private float phaseStartedAt, entryStartedAt, entryBudget, lastProgressAt, bestForward, runInForward0, stableSince = -1f;
        private float injectedAt, stateSince, landingSince = -1f, groundedStableSince = -1f, bodyBest, bodyProgressAt, settleBest, settleProgressAt;
        private bool bodyMoved;
        private Vector3 triggerPos;

        internal VaultPhase Phase;
        internal bool Climb => climb;
        internal bool Injected, SawState, InjectNow;
        internal int Corrections;
        internal string FailureReason, Completion, EntryBlock, StateName, InjectError;
        internal readonly Dictionary<string, int> Blocks = new Dictionary<string, int>();
        internal float Along, Lateral, Forward, Heading;
        internal float LateralTolerance => lateralTolerance;
        internal float SpeedCap = float.NaN;
        // entry sample at the injection (G6; legacy learningV365ActuatorExecutionAlignmentSample)
        internal float AtDistance, AtForward, AtLateral, AtHeading, AtSpeed, AtGain;
        internal string AtState;
        internal bool AtSprinting;
        internal float StateSeconds, LandForward, LandToSettle = -1f;
        internal bool Dismounted;          // RC170c: walked off the top of the obstacle to the settle point
        internal float ToRunIn;            // RC170c: lead-in distance left to the run-in point (facing rule)
        internal float LandRise;
        // RC170f: the landing window (frames, grounded frames, fastest vertical speed) and the timeout that went on to settle
        internal int LandingFrames, LandingGroundedFrames;
        internal float LandingMaxVerticalSpeed;
        internal bool LandingUnsteady;
        // obstacle check before the run-in (new, log only): what a sweep along the travel line hits
        internal string ObstacleHit;
        internal bool ObstacleMatches;
        internal float ObstacleAt = -1f;

        internal float Length => length;
        internal Vector3 Direction => dir;
        internal Vector3 RawStart => rawStart;
        /// <summary>Progress for the arbiter's body side: 0 until something was injected (the body is on the entry side).</summary>
        internal float Fraction => !Injected || length < 1e-3f ? 0f : Mathf.Clamp01(Along / length);
        /// <summary>The engine action may own the body: no input, no forced test failure.</summary>
        internal bool NativeActive => Phase == VaultPhase.Injected || Phase == VaultPhase.InState || Phase == VaultPhase.Landing;

        internal bool Begin(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player, float now)
        {
            data = edge?.Vault;
            staging = stagingPoint; settle = settlePoint;
            FailureReason = null; Completion = null; EntryBlock = null; StateName = null; InjectError = null;
            Blocks.Clear();
            Injected = SawState = InjectNow = false; bodyMoved = false;
            Corrections = 0; SpeedCap = float.NaN; StateSeconds = 0f; LandToSettle = -1f; Dismounted = false; LandRise = 0f;
            LandForward = 0f; LandingFrames = LandingGroundedFrames = 0; LandingMaxVerticalSpeed = 0f; LandingUnsteady = false;   // RC170f: LandForward was kept from the last link
            ObstacleHit = null; ObstacleMatches = false; ObstacleAt = -1f;
            lastHoldAt = -1f; DoorHeldSeconds = 0f;   // RC170d
            verticalSpeed.Reset(); LandedAtSettle = false;   // RC173j
            Vector3 pos = player.Position;
            length = Planar(staging, settle);
            if (data == null || !VaultClimbPolicy.ParametersValid(data.Height, data.Length))
            {
                FailureReason = "vaultParametersInvalid";
                Phase = VaultPhase.RunIn;
                return false;
            }
            climb = data.Climb;
            rawStart = U(data.RawStart); rawEnd = U(data.RawEnd);
            dir = rawEnd - rawStart; dir.y = 0f;
            if (dir.sqrMagnitude < 0.09f) { dir = settle - staging; dir.y = 0f; }
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            float half = VaultClimbPolicy.HalfWidth(data.ObstacleSize.X, data.ObstacleSize.Z, dir.x, dir.z);
            lateralTolerance = VaultClimbPolicy.LateralTolerance(climb, half);
            // RC172a2: the lead-in ends where the surface behind the raw start ends (a Climb from the top of a box)
            RoomBehind = MeasureRoomBehind(player);
            LeadInLength = VaultClimbPolicy.LeadInFor(climb, RoomBehind);
            Standing = VaultClimbPolicy.StandingStart(LeadInLength);
            if (!climb && LeadInLength < VaultClimbPolicy.LeadInMetres) AgentHost.VaultShortLeadIns++;   // RC230: a Vault off a narrow top
            TurnInPlace = false; TurnedSeconds = 0f; turnSince = -1f;
            leadIn = rawStart - dir * (Standing ? VaultClimbPolicy.StandPointMetres : LeadInLength);
            // only the height comes from the NavMesh: a sampled point off the line would start the run-in off it, and the
            // staging point (about the raw start itself) leaves no room to run in
            if (!Standing && NavMesh.SamplePosition(leadIn, out NavMeshHit hit, 0.6f, NavMesh.AllAreas & ~Topology.LinkRules.AllAreasMask)) leadIn.y = hit.position.y;
            entryStartedAt = now;
            Measure(pos);
            Heading = HeadingOf(player);   // RC172c2: the crossing trace showed the last link's heading
            ActionEndHeading = float.NaN;
            LandedUngrounded = false;   // RC172c3
            entryBudget = VaultClimbPolicy.EntryBudget(Planar(pos, leadIn)) + (Standing ? VaultClimbPolicy.TurnInPlaceMaxSeconds : 0f);
            // RC173f: a body already running along the line goes straight into the run-in (no turn-round walk-back)
            Vector3 v0 = player.Velocity; v0.y = 0f;
            SpeedAlong = Vector3.Dot(v0, dir);
            Rolling = RollingStartPolicy.Vault(Forward, Lateral, Heading, SpeedAlong, LeadInLength);
            RollingMissed = false;
            Enter(!Rolling && VaultClimbPolicy.NeedsLeadIn(Forward, Lateral, LeadInLength) ? VaultPhase.LeadIn : VaultPhase.RunIn, pos, now);
            if (Rolling) runInForward0 = RollingStartPolicy.VaultRunInForward0(Forward);   // the motion already seen is the forward evidence
            CheckObstacle(player);
            return true;
        }

        private void Enter(VaultPhase p, Vector3 pos, float now)
        {
            Phase = p;
            phaseStartedAt = now; lastProgressAt = now; stableSince = -1f;
            bestForward = Forward;
            runInForward0 = Forward;
            if (p == VaultPhase.LeadIn) bestForward = -Planar(pos, leadIn);   // progress: the distance to the run-in point falls
        }

        /// <summary>Where the body is relative to the raw start and the travel line.</summary>
        private void Measure(Vector3 pos)
        {
            Vector3 r = pos - rawStart; r.y = 0f;
            Forward = Vector3.Dot(r, dir);
            Lateral = Vector3.Dot(r, new Vector3(-dir.z, 0f, dir.x));
            Vector3 s = pos - staging; s.y = 0f;
            Along = Vector3.Dot(s, length > 1e-3f ? (settle - staging).normalized : dir);
        }

        /// <summary>One frame. Running with a direction (or zero while the engine action owns the body), Completed or Failed.</summary>
        internal ExecutorStatus Tick(BotOwner bot, Player player, float now, bool blockedByBody, out Vector3 direction)
        {
            direction = Vector3.zero;
            InjectNow = false;
            SpeedCap = float.NaN;
            if (FailureReason != null) return ExecutorStatus.Failed;
            Vector3 pos = player.Position;
            Measure(pos);
            float vy = verticalSpeed.Update(pos.y, now);   // RC173j: measured, not EFT's Velocity.y
            MovementContext mc = player.MovementContext;
            bool grounded = mc != null && mc.IsGrounded;
            EPlayerState state = player.CurrentStateName;
            Heading = HeadingOf(player);
            switch (Phase)
            {
                case VaultPhase.LeadIn:
                {
                    if (EntryTimedOut(now)) return Fail("vaultEntryNotAcquired", "entryTimeout");
                    float d = Planar(pos, leadIn);
                    ToRunIn = d;
                    if (-d >= bestForward + VaultClimbPolicy.ProgressEpsilon) { bestForward = -d; lastProgressAt = now; }
                    if (d <= VaultClimbPolicy.LeadInArriveMetres || (!VaultClimbPolicy.NeedsLeadIn(Forward, Lateral, LeadInLength) && (Standing || Forward <= -LeadInLength + 0.3f)))
                    {
                        Enter(VaultPhase.RunIn, pos, now);
                        return ExecutorStatus.Running;
                    }
                    if (now - lastProgressAt > (blockedByBody ? DropPolicy.BlockedNoProgressSeconds : VaultClimbPolicy.EntryNoProgressSeconds))
                        return Fail("vaultEntryNotAcquired", "leadInStalled");
                    direction = leadIn - pos; direction.y = 0f;
                    SpeedCap = VaultClimbPolicy.UnalignedSpeed;
                    return ExecutorStatus.Running;
                }
                case VaultPhase.RunIn:
                {
                    if (EntryTimedOut(now)) return Fail("vaultEntryNotAcquired", "entryTimeout");
                    // RC172a2: a standing Climb turns in place first (no input: walking while turning took it off the box)
                    TurnInPlace = VaultClimbPolicy.TurnInPlace(climb, LeadInLength, Heading);
                    if (TurnInPlace)
                    {
                        if (turnSince < 0f) turnSince = now;
                        TurnedSeconds = now - turnSince;
                        if (TurnedSeconds > VaultClimbPolicy.TurnInPlaceMaxSeconds) return Fail("vaultEntryNotAcquired", "turnInPlaceTimeout");
                        lastProgressAt = now; stableSince = -1f; runInForward0 = Forward;
                        EntryBlock = "turnInPlace";
                        return ExecutorStatus.Running;
                    }
                    var e = new VaultClimbPolicy.Entry
                    {
                        Distance = Planar(pos, rawStart), Forward = Forward, Lateral = Mathf.Abs(Lateral), Heading = Heading,
                        Rise = pos.y - rawStart.y, ForwardGain = Forward - runInForward0,
                        Grounded = grounded, Transition = state == EPlayerState.Transition,
                        RunState = state == EPlayerState.Run || state == EPlayerState.Sprint,
                        Sprinting = MotionDriver.IsSprinting(bot)
                    };
                    string block = VaultClimbPolicy.Block(climb, e, lateralTolerance);
                    if (block == null)
                    {
                        if (stableSince < 0f) stableSince = now;
                        if (now - stableSince >= VaultClimbPolicy.StableSeconds)
                        {
                            // legacy ValidateProbePreconditions: no injection while the hands or the body are busy
                            string busy = BodyBusy(bot, player);
                            if (busy != null) return Fail("vaultBodyBusy", busy);
                            AtDistance = e.Distance; AtForward = e.Forward; AtLateral = e.Lateral; AtHeading = e.Heading; AtGain = e.ForwardGain;
                            AtState = state.ToString(); AtSprinting = e.Sprinting; AtSpeed = PlanarSpeed(player);
                            InjectNow = true;          // the agent injects through MotionDriver and calls Injection()
                            return ExecutorStatus.Running;
                        }
                    }
                    else
                    {
                        stableSince = -1f;
                        EntryBlock = block;
                        Blocks[block] = Blocks.TryGetValue(block, out int n) ? n + 1 : 1;
                    }
                    if (VaultClimbPolicy.Overshot(Forward))
                    {
                        // past the raw start without the entry: back to the run-in point, at most twice (legacy correction cycles)
                        // RC173f: a rolling start's first miss walks back as before, without using up a correction
                        if (RollingStartPolicy.FreeMiss(Rolling, RollingMissed)) RollingMissed = true;
                        else if (++Corrections > VaultClimbPolicy.MaxCorrections) return Fail("vaultEntryNotAcquired", "overshot:" + block);
                        Enter(VaultPhase.LeadIn, pos, now);
                        return ExecutorStatus.Running;
                    }
                    if (Forward >= bestForward + VaultClimbPolicy.ProgressEpsilon) { bestForward = Forward; lastProgressAt = now; }
                    if (now - lastProgressAt > (blockedByBody ? DropPolicy.BlockedNoProgressSeconds : VaultClimbPolicy.EntryNoProgressSeconds))
                        return Fail("vaultEntryNotAcquired", "runInStalled:" + block);
                    // pure pursuit on the travel line through the raw start; slower while not yet aligned
                    Vector3 target = rawStart + dir * (Forward + VaultClimbPolicy.RunInLookahead);
                    direction = target - pos; direction.y = 0f;
                    SpeedCap = VaultClimbPolicy.RunInSpeed(Heading);
                    return ExecutorStatus.Running;
                }
                case VaultPhase.Injected:
                {
                    if (MotionDriver.IsActionState(state)) { SawState = true; StateName = state.ToString(); stateSince = now; Phase = VaultPhase.InState; return ExecutorStatus.Running; }
                    Vector3 t = pos - triggerPos; t.y = 0f;
                    float f = Vector3.Dot(t, dir);
                    if (f >= bodyBest + VaultClimbPolicy.ProgressEpsilon) { bodyBest = f; bodyProgressAt = now; }
                    if (bodyBest >= VaultClimbPolicy.ForwardEvidence) bodyMoved = true;
                    string after = VaultClimbPolicy.AfterInjection(now - injectedAt, false, bodyMoved, now - bodyProgressAt);
                    if (after != null) return Fail(after, null);
                    return ExecutorStatus.Running;
                }
                case VaultPhase.InState:
                {
                    if (MotionDriver.IsActionState(state)) { StateName = state.ToString(); if (now - stateSince > VaultClimbPolicy.InStateMaxSeconds) return Fail("vaultStateTimeout", null); return ExecutorStatus.Running; }
                    StateSeconds = now - stateSince;
                    ActionEndHeading = Heading;   // RC172c2: how far off the travel line EFT's action left the body
                    Phase = VaultPhase.Landing; landingSince = now; groundedStableSince = -1f;
                    return ExecutorStatus.Running;
                }
                case VaultPhase.Landing:
                {
                    LandingFrames++;
                    if (grounded) LandingGroundedFrames++;
                    if (!float.IsNaN(vy)) LandingMaxVerticalSpeed = Mathf.Max(LandingMaxVerticalSpeed, Mathf.Abs(vy));
                    if (now - landingSince > VaultClimbPolicy.LandingMaxSeconds)
                    {
                        // RC170f: no stable landing seen (rubble): settle from where the body stands if that is a landing
                        // RC173j: the measured vertical speed (EFT's Velocity.y is not it for a bot)
                        if (!VaultClimbPolicy.LandingTimeoutSettles(Forward, pos.y, settle.y, float.IsNaN(vy) ? 0f : vy)) return Fail("landingInvalid", null);
                        LandingUnsteady = true; LandForward = Forward; AgentHost.LandingsUnsteady++;
                        Phase = VaultPhase.Settling; settleBest = -Planar(pos, settle); settleProgressAt = now;
                        direction = settle - pos; direction.y = 0f;
                        return ExecutorStatus.Running;
                    }
                    bool slow = VerticalSpeedPolicy.Steady(vy, PlanarSpeed(player), DropPolicy.LandingMaxVerticalSpeed);   // RC173j
                    // RC173j: the action left the body at the settle point: crossed now (Climb #1000050 stood 0.75 - 0.85 s here)
                    if (VaultClimbPolicy.LandsAtSettle(Forward, Planar(pos, settle), pos.y - settle.y, vy))
                    {
                        LandedAtSettle = true; LandForward = Forward; LandToSettle = Planar(pos, settle); AgentHost.LandingsAtSettle++;
                        if (!grounded) { LandedUngrounded = true; AgentHost.LandingsUngrounded++; }
                        Completion = "landedAtSettle";
                        return ExecutorStatus.Completed;
                    }
                    // RC170c: up on the obstacle after a Climb: walk on and step down to the settle point
                    if (VaultClimbPolicy.Dismount(now - landingSince, float.IsNaN(vy) ? 0f : vy, Forward, pos.y - settle.y, Planar(pos, settle)))
                    {
                        Dismounted = true; LandForward = Forward; LandRise = pos.y - settle.y; AgentHost.ClimbDismounts++;
                        Phase = VaultPhase.Settling; settleBest = -Planar(pos, settle); settleProgressAt = now;
                        direction = settle - pos; direction.y = 0f;
                        return ExecutorStatus.Running;
                    }
                    // RC172c3: a body resting by the settle point counts though EFT says it is not grounded (the car roof)
                    bool rests = VaultClimbPolicy.Rests(grounded, Planar(pos, settle), pos.y - settle.y);
                    if (!rests || !slow) { groundedStableSince = -1f; return ExecutorStatus.Running; }
                    if (groundedStableSince < 0f) groundedStableSince = now;
                    if (now - groundedStableSince < VaultClimbPolicy.LandingStableFor(grounded)) return ExecutorStatus.Running;   // RC173j: 0.1 s grounded
                    LandForward = Forward;
                    if (!grounded) { LandedUngrounded = true; AgentHost.LandingsUngrounded++; }   // RC172c3
                    string landed = VaultClimbPolicy.Landed(Forward, pos.y, settle.y);
                    if (landed != null) return Fail(landed, null);
                    Phase = VaultPhase.Settling; settleBest = -Planar(pos, settle); settleProgressAt = now;
                    return ExecutorStatus.Running;
                }
                default:   // Settling
                {
                    float d = Planar(pos, settle);
                    LandToSettle = d;
                    if (VaultClimbPolicy.Settled(d, pos.y - settle.y)) { Completion = "settle"; return ExecutorStatus.Completed; }
                    if (-d >= settleBest + WalkPolicy.ProgressStepMetres) { settleBest = -d; settleProgressAt = now; }
                    if (now - settleProgressAt > (blockedByBody ? DropPolicy.BlockedNoProgressSeconds : VaultClimbPolicy.SettleNoProgressSeconds))
                    {
                        // over the obstacle, on plain NavMesh with a short path on: crossed (as the Walk exit side, RC169e)
                        if (ExitSide(pos, d)) { Completion = "exitSide"; return ExecutorStatus.Completed; }
                        return Fail("noProgress", null);
                    }
                    direction = settle - pos; direction.y = 0f;
                    return ExecutorStatus.Running;
                }
            }
        }

        /// <summary>The agent's injection result.</summary>
        internal void Injection(bool ok, string error, Vector3 pos, float now)
        {
            if (!ok) { InjectError = error; FailureReason = "vaultInjectFailed"; return; }
            Injected = true;
            injectedAt = now; triggerPos = pos; bodyBest = 0f; bodyProgressAt = now; bodyMoved = false;
            Phase = VaultPhase.Injected;
        }

        /// <summary>Degrees between the body's forward and the travel line (180 when nothing could be read).</summary>
        private float HeadingOf(Player player)
        {
            MovementContext mc = player?.MovementContext;
            Vector3 fwd = mc != null ? mc.PlayerRealForward : (player != null ? player.LookDirection : Vector3.zero); fwd.y = 0f;
            return fwd.sqrMagnitude > 1e-4f ? Vector3.Angle(fwd.normalized, dir) : 180f;
        }

        /// <summary>RC173j: the body's vertical speed from its height; the action left the body at the settle point.</summary>
        private readonly VerticalSpeedMeter verticalSpeed = new VerticalSpeedMeter();
        internal bool LandedAtSettle;

        /// <summary>RC172c3: the landing was taken as resting by the settle point while EFT said not grounded.</summary>
        internal bool LandedUngrounded;

        /// <summary>RC172c2: the heading when EFT's action state ended (NaN before).</summary>
        internal float ActionEndHeading = float.NaN;

        private bool EntryTimedOut(float now) => now - entryStartedAt > entryBudget;

        private ExecutorStatus Fail(string reason, string detail)
        {
            FailureReason = reason;
            if (detail != null) EntryBlock = detail;
            return ExecutorStatus.Failed;
        }

        // RC172a2: the confined start
        internal float RoomBehind = float.NaN, LeadInLength = VaultClimbPolicy.LeadInMetres, TurnedSeconds;
        internal bool Standing, TurnInPlace;
        private float turnSince = -1f;

        // RC173f: the rolling start (RollingStartPolicy): the velocity along the line at the takeover, whether the run-in
        // started rolling, and whether that rolling start missed (walked back once, no correction used)
        internal float SpeedAlong;
        internal bool Rolling, RollingMissed;
        internal Vector3 LeadInPoint => leadIn;   // RC173g: the walk back faces the link (FacingPolicy.LeadInFacesLink)
        private static readonly float[] GroundBehind = new float[(int)(VaultClimbPolicy.LeadInMetres / VaultClimbPolicy.RoomStepMetres) + 2];

        /// <summary>RC172a2: ground heights every 0.15 m behind the raw start (down from 0.5 m above it), as far as the surface goes.</summary>
        private float MeasureRoomBehind(Player player)
        {
            try
            {
                Transform self = player?.Transform?.Original;
                int count = GroundBehind.Length;
                for (int i = 0; i < count; i++)
                {
                    Vector3 at = rawStart - dir * ((i + 1) * VaultClimbPolicy.RoomStepMetres) + Vector3.up * 0.5f;
                    GroundBehind[i] = float.NaN;
                    int n = Physics.RaycastNonAlloc(at, Vector3.down, Hits, 1.5f, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
                    float best = float.MaxValue;
                    for (int k = 0; k < n; k++)
                    {
                        Collider c = Hits[k].collider;
                        if (c == null || (self != null && c.transform.IsChildOf(self))) continue;
                        if (Hits[k].distance < best) { best = Hits[k].distance; GroundBehind[i] = Hits[k].point.y; }
                    }
                }
                return VaultClimbPolicy.RoomBehind(rawStart.y, GroundBehind, count);
            }
            catch { return float.NaN; }
        }

        private static readonly NavMeshPath ExitPath = new NavMeshPath();

        private bool ExitSide(Vector3 pos, float planarToSettle)
        {
            if (Forward < Vector3.Dot(rawEnd - rawStart, dir) - 0.1f) return false;
            int plain = NavMesh.AllAreas & ~Topology.LinkRules.AllAreasMask;
            if (!NavMesh.SamplePosition(pos, out NavMeshHit hit, 0.6f, plain) || Mathf.Abs(hit.position.y - pos.y) > 0.6f) return false;
            if (!NavMesh.CalculatePath(hit.position, settle, plain, ExitPath) || ExitPath.status != NavMeshPathStatus.PathComplete) return false;
            float path = 0f;
            var c = ExitPath.corners;
            for (int i = 1; i < c.Length; i++) path += Vector3.Distance(c[i - 1], c[i]);
            return path <= Mathf.Max(WalkPolicy.ExitSideMinPathMetres, 1.5f * planarToSettle + 1f);
        }

        /// <summary>New in Core v2 (not a legacy rule), log only: does a sweep along the travel line hit the recorded obstacle?</summary>
        private void CheckObstacle(Player player)
        {
            try
            {
                Vector3 from = rawStart - dir * 0.3f;
                Vector3 bottom = from + Vector3.up * 0.25f, top = from + Vector3.up * 1.6f;
                int n = Physics.CapsuleCastNonAlloc(bottom, top, 0.2f, dir, Hits, 1.5f, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
                Transform self = player.Transform?.Original;
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    Collider c = Hits[i].collider;
                    if (c == null || (self != null && c.transform.IsChildOf(self))) continue;
                    if (Hits[i].distance < best) { best = Hits[i].distance; ObstacleHit = c.name; }
                }
                if (ObstacleHit != null) { ObstacleAt = best; ObstacleMatches = data.ObstacleName != null && ObstacleHit == data.ObstacleName; }
            }
            catch { ObstacleHit = null; }
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        // ---------------- RC170d: a door on the travel line ----------------

        internal const float DoorLineMetres = 3.0f;   // from the run-in point over the raw start and the obstacle

        /// <summary>
        /// RC170d: the nearest door whose collider a sweep along the travel line hits (the leaf of a shut door, or the
        /// frame of an open one), before anything is injected. Raid 20261114-100923, #122: a vault through a small gate
        /// (Outside_Door_Metal_20_R_210-100); after the first crossing the leaf stood shut in the line ("..._door_"
        /// hit instead of the frame) and the next two vaults bounced back (vaultBackOnEntrySide, 120 s cooldown).
        /// </summary>
        internal EFT.Interactive.Door FindDoorOnLine(Player player, bool afterInjection = false)
        {
            if (Injected && !afterInjection) return null;
            try
            {
                Vector3 from = leadIn; from.y = Mathf.Max(leadIn.y, rawStart.y);
                Vector3 bottom = from + Vector3.up * 0.35f, top = from + Vector3.up * 1.6f;
                float reach = Planar(leadIn, rawStart) + DoorLineMetres;
                int n = Physics.CapsuleCastNonAlloc(bottom, top, 0.25f, dir, Hits, reach, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
                Transform self = player?.Transform?.Original;
                EFT.Interactive.Door best = null;
                float bestAt = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    Collider c = Hits[i].collider;
                    if (c == null || (self != null && c.transform.IsChildOf(self)) || Hits[i].distance >= bestAt) continue;
                    var d = c.GetComponentInParent<EFT.Interactive.Door>();
                    if (d == null) continue;
                    best = d; bestAt = Hits[i].distance;
                }
                // RC170e: an open gate's frame is hit, not its leaf (the frame is not under the Door): the door links
                // whose closed leaf lies on the line (raid 20261114-112235, #122 open at the takeover: no door seen)
                if (best == null) best = DoorLinkIndex.OnLine(from, dir, reach);
                return best;
            }
            catch { return null; }
        }

        private float lastHoldAt = -1f;
        internal float DoorHeldSeconds;

        /// <summary>RC170d: the body waits at a door: the entry clock, the progress clock and the stable-entry timer stand still.</summary>
        internal void HoldForDoor(float now)
        {
            if (lastHoldAt >= 0f && now - lastHoldAt < 0.5f) { float dt = now - lastHoldAt; entryStartedAt += dt; DoorHeldSeconds += dt; }
            lastHoldAt = now;
            lastProgressAt = now;
            stableSince = -1f;
            if (Phase == VaultPhase.RunIn) runInForward0 = Forward;   // the run-in starts again from where the body stood
        }

        /// <summary>RC170: the legacy pre-start gates that Core v2 does not already hold (combat suspends the agent): null when free.</summary>
        internal static string BodyBusy(BotOwner bot, Player player)   // RC171: the Jump executor's takeoff too
        {
            try
            {
                if (MotionDriver.IsActionState(player.CurrentStateName)) return "alreadyInAction";
                if (bot.DoorOpener?.Interacting == true) return "door";
                if (bot.Medecine?.FirstAid?.Using == true || bot.Medecine?.SurgicalKit?.Using == true) return "healing";
                if (player.HandsController is Player.GrenadeHandsController) return "grenade";
            }
            catch { }
            return null;
        }

        private static float Planar(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }
        private static float PlanarSpeed(Player p) { Vector3 v = p.Velocity; v.y = 0f; return v.magnitude; }
        private static Vector3 U(V3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
