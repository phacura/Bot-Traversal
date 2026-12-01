#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Traversal;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC168 Walk executor (WalkThrough and PhysicalCorridor): steer along the published link from its staging
    /// point to its settle point with pure pursuit, sliding along walls the body grazes. Ported from the RC161
    /// legacy WalkThrough rules (TryConstrainCapabilityWalkThroughTarget): a sweep that starts inside a thin
    /// collider is re-swept with a narrower capsule (initial overlap), an oblique wall turns the step into a
    /// slide along the wall tangent. It only reports a direction; the agent writes it through MotionDriver.
    /// RC169f: the path is the learned lane (staging, the edge's lane, settle; LanePolicy), not one straight line:
    /// the body first reaches the lane's start unless it already stands in the lane mouth, and a sharp lane vertex
    /// is a gate it must reach before turning (raid 20261113-151137, #153: the straight line led the body up the
    /// wrong side of a concrete fence 7 of 8 times; the legacy follower on the recorded lane crossed 4 of 4).
    /// </summary>
    internal sealed class WalkExecutor
    {
        private Vector3 start, end;
        private Lane lane;
        private readonly LaneFollower follower = new LaneFollower();   // RC169f: entry and gates (pure)
        private float bestAlong, lastAdvanceAt, length;
        private float bestY, laneTop;          // RC203: the best height so far and the lane's top (WalkPolicy.Climbed)
        private float laneLow;                 // RC204: the lane's lowest point (WalkPolicy.FellOffLane)
        internal int Climbs;                   // RC203: no-progress clock restarts by a climb
        internal float StartY, MaxY;           // RC203 trace: the body's height at Begin and the highest seen
        internal int Slides, OverlapsIgnored, WallClips;
        internal float Along, Lateral;
        internal int SkippedBehind;   // RC172b3: learned lane points behind the body at Begin (dropped)
        internal int HairpinsRemoved;   // RC173j: short hairpins taken out of the composed lane at Begin
        internal int BacktracksDropped;   // RC173t rule 1: step-back vertices taken out of the composed lane at Begin
        internal bool BlockedByBody;      // RC169: set by the agent each tick (another bot in front)
        internal string FailureReason;
        internal EFT.Interactive.Door HitDoor;   // RC169c: the door whose collider the last blocked sweep hit
        // RC169e trace (v2.agent.failure walk / v2.agent.result): how far off the line the body went, slides refused
        // because they led further out, the last wall hit, and how the walk completed ("line" or "exitSide").
        internal float MaxLateral;
        internal int OutwardRefused, SlidesLeft, SlidesRight;
        internal bool HasHit;
        internal Vector3 LastHitPoint, LastHitNormal;
        internal string LastHitName;
        internal string Completion;
        internal float ExitSidePath = -1f;
        // RC169f trace
        internal int LanePoints => lane != null ? lane.Count : 0;
        internal int LaneSegment;
        internal int GatesPassed => follower.GatesPassed;
        internal bool EntryPending => follower.EntryPending;
        internal int GateVertex => follower.GateVertex;
        internal float EntryDistanceAtBegin => follower.EntryDistanceAtBegin;
        internal bool EntryGateAtBegin => follower.EntryGateAtBegin;
        // RC169f lane check (diagnostic): the first lane segment a capsule sweep finds blocked by solid geometry, or -1.
        // The legacy executor does the same before it walks ("walkThroughHardValidationFailed: polyline segment 0
        // failed: solid world geometry blocks ... Fence_concrete_01"); here it is only logged for now.
        internal int LaneBlockedSegment = -1;
        internal float LaneBlockedAt;
        internal string LaneBlocker;
        private Vector3 axis;
        private static readonly NavMeshPath ExitPath = new NavMeshPath();

        /// <summary>
        /// RC173j: the straight way between two lane points is open: an unbroken NavMesh line (any area: the passage itself
        /// may be a link's ground) and no wall at chest height between them. Unknown (no NavMesh near): not open.
        /// </summary>
        private static bool ShortcutOpen(float[] a, float[] b)
        {
            try
            {
                Vector3 pa = new Vector3(a[0], a[1], a[2]), pb = new Vector3(b[0], b[1], b[2]);
                if (!NavMesh.SamplePosition(pa, out NavMeshHit ha, 0.5f, NavMesh.AllAreas) || !NavMesh.SamplePosition(pb, out NavMeshHit hb, 0.5f, NavMesh.AllAreas)) return false;
                if (NavMesh.Raycast(ha.position, hb.position, out _, NavMesh.AllAreas)) return false;
                Vector3 up = Vector3.up * 1.2f, d = (pb + up) - (pa + up);
                float len = d.magnitude;
                if (len < 1e-3f) return true;
                return !Physics.SphereCast(pa + up, 0.25f, d / len, out _, len, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
            }
            catch { return false; }
        }

        internal float Length => length;

        /// <summary>RC171h: the pose this walk holds (set by the agent before Begin; 1 = standing). Crouched: the wall
        /// checks and the lane check use the crouched body (legacy GetCapabilityCorridorCapsule).</summary>
        internal float Pose = PosturePolicy.Standing;
        private bool crouchCapsule;
        private float capBottom, capTop, capRadius;

        /// <summary>RC171h: lane arc of the passage's start (the learned entry; a straight walk: the staging distance).</summary>
        internal float LaneStartArc => lane == null ? 0f : lane.Count > 2 ? lane.Arc[1] : Mathf.Min(1f, length);
        internal float Fraction => length > 1e-3f ? Mathf.Clamp01(Along / length) : 1f;

        internal void Begin(Vector3 staging, Vector3 settle, Vector3 position, float now) => Begin(staging, settle, null, position, now, null);

        /// <summary>RC169f: laneOfEdge is the edge's learned lane (entry .. exit), or null for a straight walk.</summary>
        internal void Begin(Vector3 staging, Vector3 settle, List<V3> laneOfEdge, Vector3 position, float now, Player player)
            => Begin(staging, settle, laneOfEdge, false, false, default(V3), position, now, player);

        // RC213: a gap leg's walk (LegChainPolicy.WalkLine): the tested line's first point is a gate, and a crouched gap goes down
        // near where a standing body first hits (CrouchDue), standing before
        internal bool StartGate;
        private float crouchArc = float.NaN;
        internal float CrouchArc => crouchArc;
        internal bool CrouchDue = true;

        /// <param name="gateStart">RC213: laneOfEdge is a tested line whose first point the body must reach (LanePolicy.GateStart).</param>
        /// <param name="hasCrouch">RC213: the walk goes down near <paramref name="crouchAt"/> (PosturePolicy.CrouchLeadArc), standing before.</param>
        internal void Begin(Vector3 staging, Vector3 settle, List<V3> laneOfEdge, bool gateStart, bool hasCrouch, V3 crouchAt, Vector3 position, float now, Player player)
        {
            start = staging; end = settle;
            var points = new List<float[]> { new[] { staging.x, staging.y, staging.z } };
            if (laneOfEdge != null) foreach (V3 p in laneOfEdge) points.Add(new[] { p.X, p.Y, p.Z });
            points.Add(new[] { settle.x, settle.y, settle.z });
            points = LanePolicy.SkipBehind(points, position.x, position.y, position.z, out int skipped);   // RC172b3: never back into the lane
            SkippedBehind = skipped;
            points = LanePolicy.DropBacktracks(points, out int backtracks);   // RC173t rule 1: no step back inside the lane
            BacktracksDropped = backtracks;
            if (backtracks > 0) AgentHost.LaneBacktracksDropped += backtracks;
            points = LanePolicy.RemoveHairpins(points, ShortcutOpen, out int hairpins);   // RC173j: no turn round on a rough lane
            HairpinsRemoved = hairpins;
            if (hairpins > 0) AgentHost.LaneHairpinsRemoved += hairpins;
            lane = LanePolicy.Create(points);
            StartGate = gateStart && LanePolicy.GateStart(lane, skipped);   // RC213: before the follower reads the gates
            if (StartGate) AgentHost.GapStartGates++;
            length = lane.Total;
            LanePolicy.Projection p0 = follower.Begin(lane, position.x, position.z);
            crouchArc = hasCrouch ? PosturePolicy.CrouchLeadArc(DropRunInPolicy.CrouchArc(lane, crouchAt.X, crouchAt.Z)) : float.NaN;   // RC213
            CrouchDue = !hasCrouch || DropRunInPolicy.CrouchDue(follower.EntryPending, p0.Arc, crouchArc);
            bestAlong = follower.Progress(position.x, position.z, p0.Arc);
            lastAdvanceAt = now;
            bestY = StartY = MaxY = position.y; laneTop = WalkPolicy.LaneTop(lane.Y); Climbs = 0;   // RC203
            laneLow = WalkPolicy.LaneLow(lane.Y);   // RC204
            Slides = OverlapsIgnored = WallClips = 0;
            FailureReason = null;
            HitDoor = null;
            MaxLateral = 0f; OutwardRefused = SlidesLeft = SlidesRight = 0;
            HasHit = false; LastHitName = null; Completion = null; ExitSidePath = -1f;
            handoffArmed = false; HandoffEdge = -1; handoffAccept = null;   // RC173g
            HandoffSprintJump = HandoffRunIn = false; HandoffForward = float.NaN;   // RC173p
            LaneSegment = 0;
            Along = p0.Arc; Lateral = p0.Lateral;
            PrecisionSeconds = 0f; SprintReleased = false;   // RC170 (SpeedAtBegin / SprintAtBegin: set by the agent)
            CrouchCapsule(player);   // RC171h
            CheckLane(player);
        }

        /// <summary>RC169f: sweep a narrow capsule along every lane segment once; note the first one solid geometry blocks.</summary>
        private void CheckLane(Player player)
        {
            LaneBlockedSegment = -1; LaneBlockedAt = 0f; LaneBlocker = null;
            if (player == null || lane == null) return;
            try
            {
                const float radius = 0.22f;
                for (int i = 0; i < lane.Count - 1; i++)
                {
                    Vector3 a = new Vector3(lane.X[i], lane.Y[i], lane.Z[i]), b = new Vector3(lane.X[i + 1], lane.Y[i + 1], lane.Z[i + 1]);
                    Vector3 d = b - a;
                    float len = d.magnitude;
                    if (len < 0.05f) continue;
                    Vector3 dir = d / len;
                    // RC171h: a crouch walk sweeps the crouched body (its top below a standing head)
                    float top = crouchCapsule ? Mathf.Max(radius + 0.35f, capTop) : 1.45f - radius;
                    if (!Sweep(player, a + Vector3.up * (radius + 0.35f), a + Vector3.up * top, radius, dir, len, out RaycastHit hit)) continue;
                    if (hit.distance <= 0.001f) continue;   // starts inside a thin collider: not a verdict
                    Vector3 planar = new Vector3(dir.x, 0f, dir.z);
                    if (planar.sqrMagnitude < 1e-6f) continue;
                    planar.Normalize();
                    if (!WalkPolicy.WallBlocks(true, hit.normal.y, -Vector3.Dot(planar, hit.normal), hit.distance)) continue;
                    LaneBlockedSegment = i; LaneBlockedAt = hit.distance;
                    LaneBlocker = hit.collider != null ? hit.collider.name : null;
                    return;
                }
            }
            catch { LaneBlockedSegment = -1; }
        }

        // RC170: precision gait (WalkPolicy.Precision) bookkeeping for v2.agent.result / failure
        internal float PrecisionSeconds;
        internal bool SprintReleased;
        internal float SpeedAtBegin = -1f;
        internal bool SprintAtBegin;

        /// <summary>
        /// RC170: is this frame in the legacy precision gait? Off the lane, facing more than ~20 degrees away from the
        /// direction to walk, or a lane bend (or, while walking to the lane's start, the turn into the lane) within
        /// braking distance of the body's speed.
        /// </summary>
        internal bool Precision(Player player, Vector3 direction, float planarSpeed)
        {
            if (lane == null || player?.MovementContext == null) return false;
            Vector3 pos = player.Position;
            Vector3 fwd = player.MovementContext.PlayerRealForward; fwd.y = 0f;
            Vector3 dir = direction; dir.y = 0f;
            float headingDot = fwd.sqrMagnitude > 1e-4f && dir.sqrMagnitude > 1e-4f ? Vector3.Dot(fwd.normalized, dir.normalized) : 1f;
            float side, distanceToTurn, turnDot;
            if (follower.EntryPending)
            {
                // walking to the lane's start: the turn into the lane is the bend
                side = 0f;
                distanceToTurn = follower.DistanceToStart(pos.x, pos.z);
                Vector2 toStart = new Vector2(lane.X[0] - pos.x, lane.Z[0] - pos.z), first = new Vector2(lane.X[1] - lane.X[0], lane.Z[1] - lane.Z[0]);
                turnDot = toStart.sqrMagnitude > 1e-4f && first.sqrMagnitude > 1e-4f ? Vector2.Dot(toStart.normalized, first.normalized) : 1f;
            }
            else
            {
                side = Mathf.Abs(Lateral);
                distanceToTurn = WalkPolicy.NextTurn(lane.X, lane.Z, lane.Arc, Along, out turnDot);
            }
            return WalkPolicy.Precision(side, headingDot, distanceToTurn, turnDot, planarSpeed);
        }

        // RC173g: the hand-over before a run-up link this walk ends past (RollingStartPolicy.HandoffApplies)
        private bool handoffArmed;
        private Vector3 handoffStart, handoffDir;
        private float handoffAhead;
        private Func<Vector3, bool> handoffAccept;
        internal int HandoffEdge = -1;   // the run-up link (published id) or the trail episode (negative: -episode)
        internal bool HandoffSprintJump, HandoffRunIn;   // RC173p: the link is a Sprint jump / a Vault or Climb (HandoffGaitPolicy)
        internal float HandoffForward = float.NaN;       // RC173p: the body along the link's direction from its raw start
        internal bool HandoffArmed => handoffArmed;
        internal Vector3 End => end;

        /// <summary>RC173g: the walk's last direction (its lane's last segment; staging -> settle for a straight walk).</summary>
        internal Vector3 EndDirection
        {
            get
            {
                Vector3 d = lane != null && lane.Count >= 2
                    ? new Vector3(lane.X[lane.Count - 1] - lane.X[lane.Count - 2], 0f, lane.Z[lane.Count - 1] - lane.Z[lane.Count - 2])
                    : new Vector3(end.x - start.x, 0f, end.z - start.z);
                return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero;
            }
        }

        internal void ArmHandoff(int target, Vector3 rawStart, Vector3 dir, float ahead, Func<Vector3, bool> accept)
            => ArmHandoff(target, rawStart, dir, ahead, accept, false, false);

        /// <summary>RC173p: with what the run-up link is (a Sprint jump, a Vault / Climb run-in) for the passage's gait.</summary>
        internal void ArmHandoff(int target, Vector3 rawStart, Vector3 dir, float ahead, Func<Vector3, bool> accept, bool sprintJump, bool runIn)
        {
            HandoffSprintJump = sprintJump; HandoffRunIn = runIn; HandoffForward = float.NaN;
            handoffArmed = true; HandoffEdge = target; handoffStart = rawStart; handoffDir = dir; handoffAhead = ahead; handoffAccept = accept;
        }

        /// <summary>RC169c: the body stands at a door on purpose; this is not a lack of progress.</summary>
        internal void HoldProgress(float now) => lastAdvanceAt = now;

        /// <summary>Direction to walk this frame. Completed / Failed end the walk.</summary>
        internal ExecutorStatus Tick(Player player, float now, out Vector3 direction)
        {
            direction = Vector3.zero;
            Vector3 pos = player.Position;
            LanePolicy.Projection proj = follower.Locate(pos.x, pos.z);
            float along = proj.Arc, lateral = proj.Lateral;
            Along = along; Lateral = lateral; LaneSegment = proj.Segment;
            if (!CrouchDue && DropRunInPolicy.CrouchDue(follower.EntryPending, along, crouchArc)) CrouchDue = true;   // RC213
            axis = new Vector3(proj.AxisX, 0f, proj.AxisZ);
            float absLateral = follower.EntryPending ? 0f : Mathf.Abs(lateral);   // off the lane on purpose while walking to its start
            if (absLateral > MaxLateral) MaxLateral = absLateral;
            float toEnd = new Vector2(end.x - pos.x, end.z - pos.z).magnitude;
            if (handoffArmed && !follower.EntryPending)
            {
                // RC173g: before the run-up link this walk ends past: complete here, the link starts rolling
                Vector3 r = pos - handoffStart; r.y = 0f;
                float hf = Vector3.Dot(r, handoffDir), hl = Vector3.Dot(r, new Vector3(-handoffDir.z, 0f, handoffDir.x));
                HandoffForward = hf;   // RC173p
                if (RollingStartPolicy.HandoffReached(hf, hl, pos.y - handoffStart.y, handoffAhead) && (handoffAccept == null || handoffAccept(pos)))
                { Completion = "handoff"; return ExecutorStatus.Completed; }
            }
            if (toEnd <= WalkPolicy.CompleteMetres || (follower.Open && WalkPolicy.IsComplete(toEnd, along, length, absLateral)))
            { Completion = "line"; return ExecutorStatus.Completed; }
            float progress = follower.Progress(pos.x, pos.z, along);
            if (WalkPolicy.Advanced(bestAlong, progress)) { bestAlong = progress; lastAdvanceAt = now; }
            else if (WalkPolicy.Climbed(bestY, pos.y, laneTop)) { bestY = pos.y; lastAdvanceAt = now; Climbs++; AgentHost.WalkClimbs++; }   // RC203
            if (pos.y > MaxY) MaxY = pos.y;   // RC203 trace
            LanePolicy.PointAt(lane, Mathf.Clamp(along, 0f, length), out _, out float corridorY, out _);
            bool grounded = player.MovementContext != null && player.MovementContext.IsGrounded;   // RC204
            bool fellOff = WalkPolicy.FellOffLane(grounded, follower.EntryPending, corridorY - pos.y, laneLow, StartY, pos.y);
            if (fellOff) AgentHost.WalkFellOff++;   // RC204
            string failure = fellOff ? WalkPolicy.FellOffLaneReason : WalkPolicy.Failure(now, lastAdvanceAt, absLateral, corridorY - pos.y,
                BlockedByBody ? WalkPolicy.BlockedNoProgressSeconds : WalkPolicy.NoProgressSeconds);
            if (failure != null && WalkPolicy.ExitSideCandidate(failure) && OnExitSide(pos, along, toEnd))
            { Completion = "exitSide"; return ExecutorStatus.Completed; }   // RC169e
            if (failure != null) { FailureReason = failure; return ExecutorStatus.Failed; }

            Vector3 target = Target(pos, along, WalkPolicy.LookaheadMetres);
            Vector3 delta = target - pos;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-4f) delta = axis.sqrMagnitude > 0f ? axis : (end - pos);
            delta.y = 0f;
            direction = Constrain(player, pos, delta);
            return ExecutorStatus.Running;
        }

        /// <summary>The lane point to steer at (LaneFollower.Target), at the body's height.</summary>
        private Vector3 Target(Vector3 pos, float along, float lookahead)
        {
            follower.Target(along, lookahead, out float x, out float z);
            return new Vector3(x, pos.y, z);
        }

        /// <summary>Wall check of the next step; returns the planar direction to walk.</summary>
        private Vector3 Constrain(Player player, Vector3 pos, Vector3 delta)
        {
            float distance = Mathf.Min(1.0f, delta.magnitude);
            Vector3 dir = delta.normalized;
            Capsule(pos, out Vector3 bottom, out Vector3 top, out float radius);
            if (!Sweep(player, bottom, top, radius, dir, distance, out RaycastHit hit)) return dir;
            float facing = Vector3.Dot(dir, hit.normal);
            bool blocked = WalkPolicy.WallBlocks(true, hit.normal.y, -facing, hit.distance);
            if (blocked && TraversalRecoveryPolicy.IsInitialOverlap(hit.distance, facing))
            {
                float narrow = Mathf.Max(0.18f, radius * 0.7f);
                bool narrowHit = Sweep(player, bottom, top, narrow, dir, distance, out RaycastHit n);
                bool narrowOverlap = narrowHit && TraversalRecoveryPolicy.IsInitialOverlap(n.distance, Vector3.Dot(dir, n.normal));
                bool narrowBlocked = narrowHit && !narrowOverlap &&
                    WalkPolicy.WallBlocks(true, n.normal.y, -Vector3.Dot(dir, n.normal), n.distance);
                OverlapsIgnored++;
                if (narrowOverlap || !narrowBlocked) return dir;
                hit = n;
            }
            else if (!blocked) return dir;
            NoteDoor(hit.collider);
            HasHit = true; LastHitPoint = hit.point; LastHitNormal = hit.normal;
            try { LastHitName = hit.collider != null ? hit.collider.name : null; } catch { LastHitName = null; }
            float available = Mathf.Max(0f, hit.distance - 0.03f);
            if (available > TraversalRecoveryPolicy.MinUsefulSlideMeters) return dir; // the wall is still ahead; walk on
            if (TraversalRecoveryPolicy.TrySlideDirection(dir.x, dir.z, hit.normal.x, hit.normal.z, out float sx, out float sz, out float tangent))
            {
                var slide = new Vector3(sx, 0f, sz);
                float budget = TraversalRecoveryPolicy.SlideBudget(distance, tangent);
                bool slideHit = Sweep(player, bottom, top, Mathf.Max(0.18f, radius * 0.7f), slide, budget, out RaycastHit s);
                bool slideBlocked = slideHit && WalkPolicy.WallBlocks(true, s.normal.y, -Vector3.Dot(slide, s.normal), s.distance);
                float slideAvailable = slideBlocked ? Mathf.Max(0f, s.distance - 0.03f) : budget;
                if (slideAvailable > TraversalRecoveryPolicy.MinUsefulSlideMeters)
                {
                    // RC169e: never slide further out once the body is SlideLateralMetres off the lane; steer back to it.
                    // RC169f: measured from the lane segment the body is on; not while the body still walks to the lane's start.
                    float laneLateral = follower.EntryPending ? 0f : Lateral;
                    if (WalkPolicy.SlideOutward(laneLateral, axis.x, axis.z, slide.x, slide.z)) { OutwardRefused++; return Recentre(pos, dir); }
                    Slides++;
                    if (WalkPolicy.LateralRate(axis.x, axis.z, slide.x, slide.z) >= 0f) SlidesLeft++; else SlidesRight++;
                    return slide;
                }
            }
            // Head-on contact: keep pushing along the corridor; the CharacterController owns real collision and
            // the no-progress rule ends a walk that cannot pass.
            WallClips++;
            return dir;
        }

        /// <summary>RC169e: toward the lane a short way ahead (more inward than the pursuit target).</summary>
        private Vector3 Recentre(Vector3 pos, Vector3 fallback)
        {
            if (length < 1e-3f || lane == null) return fallback;
            Vector3 d = Target(pos, Along, WalkPolicy.RecentreLookaheadMetres) - pos;
            d.y = 0f;
            return d.sqrMagnitude > 1e-4f ? d.normalized : fallback;
        }

        /// <summary>RC169e: the body stands on plain NavMesh (links hidden) with a short path to the settle point.</summary>
        private bool OnExitSide(Vector3 pos, float along, float planarToEnd)
        {
            if (length < 1e-3f || along / length < WalkPolicy.ExitSideFraction) return false;
            int plain = NavMesh.AllAreas & ~Topology.LinkRules.AllAreasMask;
            if (!NavMesh.SamplePosition(pos, out NavMeshHit hit, 0.6f, plain) || Mathf.Abs(hit.position.y - pos.y) > 0.6f) return false;
            if (!NavMesh.CalculatePath(hit.position, end, plain, ExitPath) || ExitPath.status != NavMeshPathStatus.PathComplete) return false;
            float path = 0f;
            var c = ExitPath.corners;
            for (int i = 1; i < c.Length; i++) path += Vector3.Distance(c[i - 1], c[i]);
            ExitSidePath = path;
            return WalkPolicy.ExitSideReached(along, length, path, planarToEnd);
        }

        private void NoteDoor(Collider c)
        {
            try { if (c != null) { var d = c.GetComponentInParent<EFT.Interactive.Door>(); if (d != null) HitDoor = d; } } catch { }
        }

        /// <summary>
        /// RC171h: the crouched body for this walk's sweeps: EFT's capsule of the held pose (MovementContext
        /// .CalculatePoseLevelValues, the legacy query capsule), its bottom kept above a step; the fixed crouch values when
        /// the body cannot be read.
        /// </summary>
        private void CrouchCapsule(Player player)
        {
            crouchCapsule = PosturePolicy.Holds(Pose);
            if (!crouchCapsule) return;
            float height = float.NaN, centerY = float.NaN, bodyRadius = float.NaN, skin = float.NaN;
            try
            {
                var cc = player?.CharacterController;
                if (cc != null)
                {
                    MovementContext.CalculatePoseLevelValues(PosturePolicy.Normalize(Pose), cc.center, cc.skinWidth, false, out height, out Vector3 center);
                    centerY = center.y; bodyRadius = cc.radius; skin = cc.skinWidth;
                }
            }
            catch { height = float.NaN; }
            PosturePolicy.SweepCapsule(height, centerY, bodyRadius, skin, out capBottom, out capTop, out capRadius);
        }

        private void Capsule(Vector3 pos, out Vector3 bottom, out Vector3 top, out float radius)
        {
            if (crouchCapsule)
            {
                radius = capRadius;
                bottom = pos + Vector3.up * capBottom;
                top = pos + Vector3.up * capTop;
                return;
            }
            radius = 0.3f;
            bottom = pos + Vector3.up * (radius + 0.3f);   // above a step
            top = pos + Vector3.up * (1.55f - radius);
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>Nearest non-self hit of a capsule sweep against level geometry.</summary>
        private static bool Sweep(Player player, Vector3 bottom, Vector3 top, float radius, Vector3 dir, float distance, out RaycastHit nearest)
        {
            nearest = default(RaycastHit);
            if (distance <= 0f) return false;
            int n = Physics.CapsuleCastNonAlloc(bottom, top, radius, dir, Hits, distance, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
            bool found = false;
            float best = float.MaxValue;
            Transform self = player.Transform?.Original;
            for (int i = 0; i < n; i++)
            {
                Collider c = Hits[i].collider;
                if (c == null) continue;
                if (self != null && c.transform.IsChildOf(self)) continue;
                if (Hits[i].distance < best) { best = Hits[i].distance; nearest = Hits[i]; found = true; }
            }
            return found;
        }
    }
}
