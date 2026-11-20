#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC169: the agent side of the FailureArbiter. A failure is reported with the preconditions measured here (room
    /// behind the staging point, entry still valid, a plain-NavMesh route without the link, an alternate edge, the
    /// settle point on the NavMesh...). The arbiter's ticket names the step; this file applies it and reports its
    /// outcome. Every decision is written as v2.arbiter.decision, every end as v2.arbiter.result (seconds since the
    /// failure; the guarantee is 8 s).
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private RecoveryTicket ticket;
        private Vector3? recoverTarget;
        private bool recoverToSettle;
        private float recoverBest, recoverProgressAt;
        private static readonly NavMeshPath ScratchPath = new NavMeshPath();
        private static readonly List<KeyValuePair<float, TraversalEdge>> Alternates = new List<KeyValuePair<float, TraversalEdge>>();
        private const float AlternateMetres = 3f;
        private const float RecoverArriveMetres = 0.6f;

        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        /// <summary>A failure of the current crossing: report it and apply the arbiter's first step.</summary>
        private void Failure(string reason, float now)
        {
            FailureCause cause = FailureLadder.CauseOf(reason);
            bool inside = State == AgentState.Execute || State == AgentState.Exit;
            FailureClass cls = reason != null && reason.StartsWith("forced:", StringComparison.Ordinal)
                ? FailureLadder.ClassOf(cause)
                : inside && !(edgeClass == EdgeClass.VaultClimb && VaultClimbPolicy.IsNoAttempt(reason)) &&
                  !(edgeClass == EdgeClass.Jump && JumpPolicy.IsNoAttempt(reason)) &&
                  !PosturePolicy.IsNoAttempt(reason) ? FailureClass.Attempted : FailureClass.NoAttempt;   // RC170: nothing injected; RC171: no takeoff; RC171h: never went down
            if (inside && edgeClass == EdgeClass.Jump)
            {
                // RC171 counters (summary "jumps")
                if (JumpPolicy.IsNoAttempt(reason)) AgentHost.JumpEntryFailures++;
                else if (reason == "jumpNoState") AgentHost.JumpNoState++;
                else if (reason == "jumpFellShort" || reason == "jumpLandedShort") AgentHost.JumpFellShort++;
            }
            BodySide side = cls == FailureClass.NoAttempt ? BodySide.EntrySide
                : FailureLadder.SideOf(edgeClass, Fraction, edgeClass == EdgeClass.Drop && drop.Descended, edgeClass == EdgeClass.Drop && drop.Airborne);
            var report = new FailureReport { Class = cls, Cause = cause, EdgeId = EdgeId, Side = side, At = now, Detail = reason };
            Runtime.WriteDiagnosticsV2Event("v2.agent.failure", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), reason, failure = cls.ToString(), cause = cause.ToString(),
                side = side.ToString(), attempt = attempts, state = State.ToString(), blocked = blockedNow, step = ticket.Valid ? ticket.Step.ToString() : null,
                along = Math.Round(Along, 2), corridor = Math.Round(Length, 2), body = Body(),
                walk = !inside || edgeClass != EdgeClass.Walk ? null : WalkTrace(),   // RC169e: only for a failure inside the crossing
                posture = PostureTrace(),                                             // RC171h: null without a posture hold
                vault = inside && edgeClass == EdgeClass.VaultClimb ? VaultTrace() : null,   // RC170 (G6)
                jump = inside && edgeClass == EdgeClass.Jump ? JumpTrace() : null,           // RC171 (G6)
                approach = State == AgentState.Approach || State == AgentState.Queue ? ApproachTrace() : null,   // RC169g
                drop = inside && edgeClass == EdgeClass.Drop ? new { phase = drop.Phase.ToString(), fall = Math.Round(drop.Fall, 2), airborne = Math.Round(drop.AirborneSeconds, 2), lateral = Math.Round(drop.Lateral, 2) } : null
            });
            // A failure while a recovery step runs (the restage approach stalled, the retry waited too long...) is
            // that step failing: the same ticket goes on, under the first failure's 8-second deadline.
            if (ticket.Valid && ticket.EdgeId == EdgeId) { StepOutcome(false, reason, now); return; }
            if (ticket.Valid) FinishTicket("superseded:" + reason, now);
            FailureLadder.Input pre = Preconditions(report, now);
            ticket = FailureArbiter.Report(Id, report, pre, Goal());
            LogDecision(RecoveryStep.None, false, reason, now);
            ApplyStep(now);
        }

        /// <summary>RC169e: the Walk executor's trace for a failure (lateral, slides, the last wall hit, exit-side path).</summary>
        private object WalkTrace() => new
        {
            lateral = Math.Round(exec.Lateral, 2), maxLateral = Math.Round(exec.MaxLateral, 2),
            slides = exec.Slides, left = exec.SlidesLeft, right = exec.SlidesRight, outwardRefused = exec.OutwardRefused,
            headOn = exec.WallClips, overlapsIgnored = exec.OverlapsIgnored,
            hit = exec.HasHit ? new
            {
                point = new[] { Math.Round(exec.LastHitPoint.x, 2), Math.Round(exec.LastHitPoint.y, 2), Math.Round(exec.LastHitPoint.z, 2) },
                normal = new[] { Math.Round(exec.LastHitNormal.x, 2), Math.Round(exec.LastHitNormal.y, 2), Math.Round(exec.LastHitNormal.z, 2) },
                collider = exec.LastHitName
            } : null,
            exitSidePath = exec.ExitSidePath >= 0f ? Math.Round(exec.ExitSidePath, 2) : -1,
            // RC169f: where on the lane the walk stopped
            lane = new { points = exec.LanePoints, segment = exec.LaneSegment, gatesPassed = exec.GatesPassed, nextGate = exec.GateVertex,
                entryPending = exec.EntryPending, entryGate = exec.EntryGateAtBegin, entryDistance = Math.Round(exec.EntryDistanceAtBegin, 2) }
        };

        /// <summary>The current step ended: the next one, or the end of the ticket.</summary>
        private void StepOutcome(bool ok, string why, float now)
        {
            if (!ticket.Valid) return;
            RecoveryTicket old = ticket;
            RecoveryTicket next = FailureArbiter.Advance(Id, old, ok, Preconditions(old.Failure, now), Goal(), now);
            if (!next.Valid) { FinishTicket((ok ? "" : "failed:") + why, now); return; }
            ticket = next;
            LogDecision(old.Step, ok, why, now);
            ApplyStep(now);
        }

        /// <summary>A definite result (re-executing, crossed, routed around, teleported, released): the ticket ends.</summary>
        private void FinishTicket(string outcome, float now)
        {
            if (!ticket.Valid) return;
            float seconds = now - ticket.FailedAt;
            bool within = seconds <= FailureLadder.GuaranteeSeconds + 0.05f;
            AgentHost.ArbiterResults++;
            if (!within) AgentHost.ArbiterLate++;
            Runtime.WriteDiagnosticsV2Event("v2.arbiter.result", Bot, new
            {
                edgeId = ticket.EdgeId, outcome, step = ticket.Step.ToString(), seconds = Math.Round(seconds, 2), withinGuarantee = within,
                failure = new { cls = ticket.Failure.Class.ToString(), cause = ticket.Failure.Cause.ToString(), detail = ticket.Failure.Detail },
                ladder = FailureArbiter.StepsOf(Id), body = Body()
            });
            FailureArbiter.Cancel(Id, outcome);
            ticket = default(RecoveryTicket);
        }

        /// <summary>A step past its own deadline failed; a stale ticket (5 s, goal moved 5 m) is re-issued.</summary>
        /// <summary>RC173m: recovery steps of this crossing that ended in the line (FailureLadder.EndsInLine).</summary>
        private int requeues;

        private bool TickTicket(float now)
        {
            if (!ticket.Valid) return false;
            if (!FailureArbiter.IsCurrent(Id, ticket)) { ticket = default(RecoveryTicket); return false; }
            if (State == AgentState.Idle) { FinishTicket("idle", now); return false; }
            // RC173m: the retry reached the line (gave way to a closer teammate, or waits behind a crossing one): no failure any more
            if (FailureLadder.EndsInLine(ticket.Step, State == AgentState.Queue, requeues))
            {
                requeues++;
                AgentHost.RecoveryRequeues++;
                FinishTicket("requeued", now);
                return false;
            }
            if (now >= ticket.StepDeadline && !FailureLadder.IsImmediate(ticket.Step))
            {
                StepOutcome(false, "stepTimeout", now);
                return true;
            }
            RecoveryTicket refreshed = FailureArbiter.Refresh(Id, ticket, Goal(), now);
            if (refreshed.Generation != ticket.Generation)
            {
                ticket = refreshed;
                Runtime.WriteDiagnosticsV2Event("v2.arbiter.refresh", Bot, new { edgeId = ticket.EdgeId, step = ticket.Step.ToString(), generation = ticket.Generation });
            }
            return false;
        }

        private void ApplyStep(float now)
        {
            if (!ticket.Valid) return;
            switch (ticket.Step)
            {
                case RecoveryStep.Restage:
                {
                    // Back 1 m behind the staging point (on the NavMesh), then approach again with a 1.5x tolerance.
                    if (!RestagePoint(out Vector3 back) || !EnsureLease(now)) { StepOutcome(false, "restageUnavailable", now); return; }
                    AgentHost.Reapproaches++;
                    EnterApproach(now, back, AgentStateMachine.ApproachArriveMetres * FailureLadder.RestageToleranceScale);
                    return;
                }
                case RecoveryStep.RetrySame:
                case RecoveryStep.RetryTransient:
                    if (!EnsureLease(now)) { StepOutcome(false, "leaseRefused", now); return; }
                    if (ticket.Step == RecoveryStep.RetryTransient && BodyInLaneNow())
                    {
                        // RC172b3: walk on from where the body is (the lane follower projects it), never back to the entry
                        AgentHost.LaneResumes++;
                        Runtime.WriteDiagnosticsV2Event("v2.agent.resume", Bot, new
                        {
                            edgeId = EdgeId, kind = edge?.Kind.ToString(), cause = ticket.Failure.Detail, along = Math.Round(exec.Along, 2),
                            lateral = Math.Round(exec.Lateral, 2), corridor = Math.Round(Length, 2), body = Body()
                        });
                        Transition(new AgentStateMachine.Decision { Next = AgentState.Execute, Reason = "resumeInLane" }, now, PlanarSpeed(Bot.GetPlayer));
                        return;
                    }
                    AgentHost.Reapproaches++;
                    EnterApproach(now, null, 0f);
                    return;
                case RecoveryStep.AlternateTemplate:
                {
                    TraversalEdge alt = FindAlternate();
                    if (alt == null || !EnsureLease(now)) { StepOutcome(false, "alternateGone", now); return; }
                    int from = EdgeId;
                    LeavePortal("alternate");
                    EdgeId = alt.Id; edge = alt; edgeClass = alt.Class;
                    staging = PrivateLinkPublisher.U(alt.StagingIn); settle = PrivateLinkPublisher.U(alt.SettleOut);
                    pathCorners = null;     // the mover's path ran over the other link: rejoin re-issues the destination
                    AgentHost.Alternates++;
                    Runtime.WriteDiagnosticsV2Event("v2.agent.alternate", Bot, new { from, to = alt.Id, kind = alt.Kind.ToString(), staging = V(staging) });
                    EnterApproach(now, null, 0f);
                    return;
                }
                case RecoveryStep.RouteAround:
                {
                    bool routed = Detour("routeAround:" + ticket.Failure.Detail, now, FailureLadder.CooldownSeconds(RecoveryStep.RouteAround));
                    if (routed) FinishTicket("routedAround", now); else StepOutcome(false, "reissueFailed", now);
                    return;
                }
                case RecoveryStep.ReturnAndRouteAround:
                {
                    float cooldown = FailureLadder.CooldownSeconds(RecoveryStep.ReturnAndRouteAround);
                    // RC171h: crouch links apart. RC172a3: not for a trail step's own edge
                    if (global::BotTraversal.CoreV2.Follow.TrailPolicy.FailureCoolsClass(EdgeId, Core.BossPlayers.IsPitFollower(Bot)) && CooldownUntil[CooldownSlot] < now + cooldown) CooldownUntil[CooldownSlot] = now + cooldown;
                    // Walk back to the staging point first (still on the NavMesh), then route around from there.
                    if (lease.Valid && AgentHost.Alive(Bot) && Planar(Bot.Position, staging) > AgentStateMachine.ApproachArriveMetres)
                    {
                        detourAfterApproach = true;
                        EnterApproach(now, null, 0f);
                        return;
                    }
                    ReturnDetour(now);
                    return;
                }
                case RecoveryStep.TreatAsPartial:
                    partial = true;
                    if (!EnsureLease(now)) { StepOutcome(false, "leaseRefused", now); return; }
                    Enter(AgentState.Exit, now, 0f);
                    return;
                case RecoveryStep.UnstickToNearestEnd:
                {
                    if (!EnsureLease(now)) { StepOutcome(false, "leaseRefused", now); return; }
                    recoverToSettle = NearerEndIsSettle();
                    recoverTarget = recoverToSettle ? settle : staging;
                    recoverBest = Planar(Bot.Position, recoverTarget.Value);
                    recoverProgressAt = now;
                    Enter(AgentState.Recover, now, recoverBest);
                    return;
                }
                case RecoveryStep.Teleport:
                {
                    bool moved = TeleportToNearerEnd(out Vector3 to);
                    LastTeleportAt = now;   // RC172c5
                    AgentHost.Teleports++;
                    Runtime.WriteDiagnosticsV2Event("v2.agent.teleport", Bot, new { edgeId = EdgeId, moved, to = moved ? V(to) : null });
                    Detour("teleport:" + ticket.Failure.Detail, now, FailureLadder.CooldownSeconds(RecoveryStep.Teleport));
                    FinishTicket(moved ? "teleported" : "teleportFailedReleased", now);
                    return;
                }
                case RecoveryStep.ReleaseUnreachable:
                    AgentHost.Unreachable++;
                    // RC173: a general bot is never teleported; the link that left it unreachable is avoided by the general bots for the raid
                    if (global::BotTraversal.CoreV2.Host.GeneralBotPolicy.Quarantines(General, true))
                    {
                        bool off = AgentHost.Alive(Bot) && !OnPlainNavMesh(Bot.Position, 0.35f, 0.4f);
                        global::BotTraversal.CoreV2.Host.GeneralBots.Quarantine(EdgeId, staging);
                        Runtime.WriteDiagnosticsV2Event("v2.stranded", Bot, new
                        {
                            edgeId = EdgeId, kind = edge?.Kind.ToString(), detail = ticket.Failure.Detail, bodyOffNavMesh = off,
                            role = Bot?.Profile?.Info?.Settings?.Role.ToString(), quarantinedForGeneralBots = true
                        });
                    }
                    Detour("unreachable:" + ticket.Failure.Detail, now, FailureLadder.CooldownSeconds(RecoveryStep.ReleaseUnreachable));
                    FinishTicket("releasedUnreachable", now);
                    return;
                default:
                    // RescueSearch / ZeroShotRescue are skipped by their preconditions until the rescue search exists.
                    StepOutcome(false, "notImplemented", now);
                    return;
            }
        }

        /// <summary>ReturnAndRouteAround reached the staging point (or had nothing to walk back): route around now.</summary>
        private void ReturnDetour(float now)
        {
            bool routed = Detour((lastDetourReason ?? "returnedToStaging"), now, FailureLadder.CooldownSeconds(RecoveryStep.ReturnAndRouteAround));
            if (!ticket.Valid) return;
            if (routed) FinishTicket("returnedAndRoutedAround", now); else StepOutcome(false, "reissueFailed", now);
        }

        private string lastDetourReason => ticket.Valid ? "returnAndRouteAround:" + ticket.Failure.Detail : null;

        /// <summary>Unstick: walk toward the nearer end; true while the step still drives the body.</summary>
        private bool TickRecover(float now)
        {
            if (!recoverTarget.HasValue || !lease.Valid) return false;
            Vector3 target = recoverTarget.Value;
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return false;
            float d = Planar(p, target);
            bool grounded = Bot.GetPlayer?.MovementContext != null && Bot.GetPlayer.MovementContext.IsGrounded;
            if (d <= RecoverArriveMetres && grounded)
            {
                recoverTarget = null;
                if (recoverToSettle)
                {
                    partial = true;
                    Enter(AgentState.Exit, now, 0f);
                    StepOutcome(true, "unstuckToExit", now);
                }
                else
                {
                    // Back on the entry side: route around from the NavMesh (the link stays cooled down).
                    bool routed = Detour("unstuckToEntry:" + (ticket.Valid ? ticket.Failure.Detail : ""), now, FailureLadder.ReturnRouteCooldownSeconds);
                    if (ticket.Valid) { if (routed) FinishTicket("unstuckAndRoutedAround", now); else StepOutcome(false, "reissueFailed", now); }
                }
                return false;
            }
            if (d < recoverBest - 0.1f) { recoverBest = d; recoverProgressAt = now; }
            Vector3 to = target - p;
            if (to.sqrMagnitude > 1e-4f) { MotionDriver.Move(lease, to); MotionDriver.Face(lease, to); }
            return true;
        }

        // ---------------- preconditions (main thread, Unity) ----------------

        private FailureLadder.Input Preconditions(FailureReport report, float now)
        {
            var pre = new FailureLadder.Input { EdgeClass = edgeClass };
            bool alive = AgentHost.Alive(Bot);
            Vector3 body = alive && BotMoverAdapter.TryPosition(Bot, out Vector3 b) ? b : staging;
            pre.IsFollower = Core.BossPlayers.IsPitFollower(Bot);   // RC172b: Core v2's PIT followers too
            pre.MayTeleport = global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(General, TestBotRoster.IsTest(Bot));   // RC173: never a general bot
            pre.BodyOffNavMesh = !OnPlainNavMesh(body, 0.35f, 0.4f);
            pre.HasRoomToRestage = edge != null && RestagePoint(out _);
            // RC168b: a finishing agent never walks the link again.
            pre.EntryStillValid = !FinishOnly && EdgeId >= 0 && EdgeLive() && now >= CooldownUntil[CooldownSlot];   // RC172a: EdgeLive
            pre.PathExistsWithoutEdge = PathWithoutLinks(body);
            pre.HasAlternateTemplate = !FinishOnly && edge != null && FindAlternate() != null;
            pre.RescueAllowed = pre.IsFollower || pre.MayTeleport;
            pre.HasRescueCandidate = false;          // the rescue search (architecture 8) is not part of RC169
            pre.RescueSuccessEstimate = 0f;
            pre.BodyInLane = BodyInLaneNow();   // RC172b3
            pre.CauseIsTransient = FailureLadder.IsTransient(report.Cause, blockedNow) || FailureLadder.ResumesInLane(edgeClass, report.Cause, pre.BodyInLane);
            pre.AlreadyRestaged = FailureArbiter.AlreadyRestaged(Id, report.EdgeId, now);
            pre.AlreadyRetried = FailureArbiter.AlreadyRetried(Id, report.EdgeId, now);
            pre.SettleReachableOnNavMesh = edge != null && OnPlainNavMesh(settle, 0.6f, 1.0f) && Planar(body, settle) <= 3f;
            // RC173l: a Drop that fell further than its settle point, onto the plain NavMesh, from where the way on is open
            pre.LandedLowerOnWay = edgeClass == EdgeClass.Drop && report.Side == BodySide.ExitSide && alive &&
                                   DropPolicy.LowerOnTheWay(OnPlainNavMesh(body, 0.35f, 0.4f), settle.y - body.y, WayOnFrom(body, pre.IsFollower, pre.PathExistsWithoutEdge));
            if (pre.LandedLowerOnWay && !pre.SettleReachableOnNavMesh) AgentHost.LowerLandingsOnWay++;
            return pre;
        }

        /// <summary>
        /// RC173e: a Drop landed under the settle window stands on the floor further down - where a later step of the player's
        /// chain ended (a trail step), or on the plain NavMesh within the landing corridor (DropPolicy.LowerLandingAccepted).
        /// </summary>
        private bool LowerLandingOk(Vector3 body, float lateral, float length)
        {
            bool chainEnd = global::BotTraversal.CoreV2.Follow.TrailEdges.IsTrail(EdgeId) && global::BotTraversal.CoreV2.Follow.TrailHost.LandedAhead(Bot, EdgeId, body);
            return DropPolicy.LowerLandingAccepted(chainEnd, chainEnd || OnPlainNavMesh(body, 0.35f, 0.4f), settle.y - body.y, lateral, length);
        }

        private static bool OnPlainNavMesh(Vector3 p, float radius, float maxDy)
        {
            try { return NavMesh.SamplePosition(p, out NavMeshHit hit, radius, PlainAreas) && Mathf.Abs(hit.position.y - p.y) <= maxDy; }
            catch { return false; }
        }

        /// <summary>
        /// 1 m behind the staging point along the link axis, on the plain NavMesh. RC169g: and reached from the staging
        /// point without a detour (a point behind a wall is no room to restage).
        /// </summary>
        private bool RestagePoint(out Vector3 point)
        {
            point = staging;
            Vector3 axis = settle - staging; axis.y = 0f;
            if (axis.sqrMagnitude < 1e-4f) return false;
            Vector3 back = staging - axis.normalized * FailureLadder.RestageBackMetres;
            if (!NavMesh.SamplePosition(back, out NavMeshHit hit, 0.5f, PlainAreas) || Mathf.Abs(hit.position.y - staging.y) > 1f) return false;
            if (WaitSpotPlanner.Reach(staging, hit.position) != null) return false;
            point = hit.position;
            return true;
        }

        /// <summary>
        /// RC173l: the way on from where the body stands: a follower - a plain path to the player's newest point on the NavMesh;
        /// any other bot - a plain path to its destination (PathWithoutLinks).
        /// </summary>
        private bool WayOnFrom(Vector3 body, bool follower, bool pathToDestination)
        {
            if (!follower) return pathToDestination;
            if (!global::BotTraversal.CoreV2.Follow.TrailHost.LeaderGround(out Vector3 leader)) return false;
            try
            {
                Vector3 from = NavMesh.SamplePosition(body, out NavMeshHit hit, 1f, PlainAreas) ? hit.position : body;
                return NavMesh.CalculatePath(from, leader, PlainAreas, ScratchPath) && ScratchPath.status == NavMeshPathStatus.PathComplete;
            }
            catch { return false; }
        }

        /// <summary>A plain-NavMesh route from the body to the destination (the link not used).</summary>
        private bool PathWithoutLinks(Vector3 body)
        {
            if (!destination.HasValue) return false;
            try
            {
                Vector3 from = NavMesh.SamplePosition(body, out NavMeshHit hit, 2f, PlainAreas) ? hit.position : staging;
                return NavMesh.CalculatePath(from, destination.Value, PlainAreas, ScratchPath) && ScratchPath.status == NavMeshPathStatus.PathComplete;
            }
            catch { return false; }
        }

        /// <summary>Another published edge of the same class over the same obstacle: start and end within 3 m.</summary>
        private TraversalEdge FindAlternate()
        {
            if (edge == null) return null;
            PrivateLinkPublisher.Nearest(staging, edgeClass, 6, Alternates);
            foreach (var kv in Alternates)
            {
                TraversalEdge e = kv.Value;
                if (e.Id == EdgeId || kv.Key > AlternateMetres) continue;
                if (Planar(PrivateLinkPublisher.U(e.SettleOut), settle) > AlternateMetres) continue;
                return e;
            }
            return null;
        }

        /// <summary>RC172b3: a Walk crossing whose body is inside the lane (FailureLadder.InLane on the lane follower's projection).</summary>
        private bool BodyInLaneNow()
            => edgeClass == EdgeClass.Walk && edge != null && (State == AgentState.Execute || State == AgentState.Exit) &&
               FailureLadder.InLane(exec.Along, exec.Lateral, exec.Length);

        private bool NearerEndIsSettle()
        {
            if (edgeClass == EdgeClass.Drop) return drop.Descended;
            return BotMoverAdapter.TryPosition(Bot, out Vector3 p) && Planar(p, settle) < Planar(p, staging);
        }

        /// <summary>The last step for a stranded test bot: back onto the NavMesh at the nearer end (assisted, never native).</summary>
        private bool TeleportToNearerEnd(out Vector3 to)
        {
            to = default(Vector3);
            try
            {
                Vector3 end = NearerEndIsSettle() ? settle : staging;
                if (!NavMesh.SamplePosition(end, out NavMeshHit hit, 1.5f, PlainAreas)) return false;
                to = hit.position;
                using (TeleportGuard.Own())   // RC173h: Core v2's own teleport (the guard re-anchors BotMover, nothing more)
                {
                    Core.BossPlayers.GetFollowerByProfileId(Bot.ProfileId)?.BeginTeleportGrace(to);   // RC172b: PIT hears of it
                    Bot.Mover.Teleport(to);
                }
                return true;
            }
            catch { return false; }
        }

        private V3 Goal() => destination.HasValue ? new V3(destination.Value.x, destination.Value.y, destination.Value.z) : new V3(float.NaN, float.NaN, float.NaN);

        private void LogDecision(RecoveryStep previous, bool previousSucceeded, string why, float now)
        {
            if (!ticket.Valid) return;
            AgentHost.ArbiterDecisions++;
            Runtime.WriteDiagnosticsV2Event("v2.arbiter.decision", Bot, new
            {
                edgeId = ticket.EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), generation = ticket.Generation,
                failure = new { cls = ticket.Failure.Class.ToString(), cause = ticket.Failure.Cause.ToString(), side = ticket.Failure.Side.ToString(), detail = ticket.Failure.Detail },
                previous = previous.ToString(), previousSucceeded, why,
                step = ticket.Step.ToString(), budget = Math.Round(ticket.StepDeadline - now, 2), skipped = ticket.SkippedBecause, final = ticket.Final,
                sinceFailure = Math.Round(now - ticket.FailedAt, 2), deadlineIn = Math.Round(ticket.FinalDeadline - now, 2),
                ladder = FailureArbiter.StepsOf(Id), body = Body()
            });
        }
    }
}
