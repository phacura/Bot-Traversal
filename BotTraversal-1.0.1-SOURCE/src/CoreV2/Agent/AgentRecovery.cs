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
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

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
                : FailureLadder.SideOf(edgeClass, Fraction, edgeClass == EdgeClass.Drop && DropWentDown(), edgeClass == EdgeClass.Drop && drop.Airborne);   // RC173o
            if (edgeClass == EdgeClass.Drop && cls == FailureClass.Attempted && drop.Airborne && side == BodySide.ExitSide) AgentHost.DropAirborneExitSides++;   // RC173o
            var report = new FailureReport { Class = cls, Cause = cause, EdgeId = EdgeId, Side = side, At = now, Detail = reason };
            V2Log.Event("v2.agent.failure", Bot, new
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
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("arbiter.pre");   // RC175: raid 20261121-233414 - 8.7 ms "rescue.before"
            ticket = FailureArbiter.Report(Id, report, pre, Goal());
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("arbiter.report");
            LogDecision(RecoveryStep.None, false, reason, now);
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("arbiter.event");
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
            climbs = exec.Climbs, rise = Math.Round(exec.MaxY - exec.StartY, 2),   // RC203: climb progress and how far the body rose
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
            RescueTicketEnded(outcome);   // RC174
            float seconds = now - ticket.FailedAt;
            bool within = seconds <= FailureLadder.GuaranteeSeconds + 0.05f;
            AgentHost.ArbiterResults++;
            if (!within) AgentHost.ArbiterLate++;
            V2Log.Event("v2.arbiter.result", Bot, new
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
                V2Log.Event("v2.arbiter.refresh", Bot, new { edgeId = ticket.EdgeId, step = ticket.Step.ToString(), generation = ticket.Generation });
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
                        V2Log.Event("v2.agent.resume", Bot, new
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
                case RecoveryStep.RestartFromStart:
                {
                    // RC196: back to the staging point, then the whole step again (a Drop's run-in, a Walk's lane from its start)
                    if (!EnsureLease(now)) { StepOutcome(false, "leaseRefused", now); return; }
                    AgentHost.Restarts++;
                    AgentHost.Reapproaches++;
                    V2Log.Event("v2.agent.restart", Bot, new
                    {
                        edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), cause = ticket.Failure.Detail, side = ticket.Failure.Side.ToString(),
                        along = Math.Round(Along, 2), corridor = Math.Round(Length, 2), toStaging = Math.Round(Planar(Bot.Position, staging), 2), body = Body(),
                        trail = Planned
                    });
                    EnterApproach(now, null, 0f);
                    return;
                }
                case RecoveryStep.AlternateTemplate:
                {
                    TraversalEdge alt = FindAlternate();
                    if (alt == null || !SwitchToAlternate(alt, "ladder", now)) { StepOutcome(false, "alternateGone", now); return; }
                    Vector3? runIn = edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : null;   // RC173n: a Vault / Climb at its run-in point
                    EnterApproach(now, runIn, 0f);
                    approachEndsAtVia = runIn.HasValue;
                    return;
                }
                case RecoveryStep.RouteAround:
                {
                    bool routed = Detour("routeAround:" + ticket.Failure.Detail, now, FailureLadder.CooldownSeconds(RecoveryStep.RouteAround));
                    if (routed && FailureLadder.FellOffLane(edgeClass, ticket.Failure.Detail)) AgentHost.FellOffRoutedOn++;   // RC204
                    if (routed) FinishTicket("routedAround", now); else StepOutcome(false, "reissueFailed", now);
                    return;
                }
                case RecoveryStep.ReturnAndRouteAround:
                {
                    float cooldown = FailureLadder.CooldownSeconds(RecoveryStep.ReturnAndRouteAround);
                    // RC171h: crouch links apart. RC172a3: not for a trail step's own edge
                    if (global::BotTraversal.CoreV2.Follow.TrailPolicy.FailureCoolsClass(EdgeId, PitFollowers.IsPit(Bot)) && CooldownUntil[CooldownSlot] < now + cooldown) CooldownUntil[CooldownSlot] = now + cooldown;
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
                    RescueTeleportCheck();   // RC174
                    bool moved = TeleportToNearerEnd(out Vector3 to, out string end);
                    LastTeleportAt = now;   // RC172c5
                    AgentHost.Teleports++;
                    if (FailureLadder.FellOffLane(edgeClass, ticket.Failure.Detail)) AgentHost.FellOffTeleported++;   // RC204
                    if (moved && end == TeleportPolicy.FarEnd) AgentHost.TrailTeleportsAcross++;   // RC196
                    V2Log.Event("v2.agent.teleport", Bot, new { edgeId = EdgeId, moved, to = moved ? V(to) : null, end });   // RC196: end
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
                        global::BotTraversal.CoreV2.Host.GeneralBots.Quarantine(RouteEdgeId, staging);   // RC175a: a leg chain's link
                        V2Log.Event("v2.stranded", Bot, new
                        {
                            edgeId = EdgeId, kind = edge?.Kind.ToString(), detail = ticket.Failure.Detail, bodyOffNavMesh = off,
                            role = Bot?.Profile?.Info?.Settings?.Role.ToString(), quarantinedForGeneralBots = true
                        });
                    }
                    Detour("unreachable:" + ticket.Failure.Detail, now, FailureLadder.CooldownSeconds(RecoveryStep.ReleaseUnreachable));
                    FinishTicket("releasedUnreachable", now);
                    return;
                case RecoveryStep.ZeroShotRescue:
                case RecoveryStep.RescueSearch:
                {
                    // RC174: the generalizer's plan for the measured obstacle, crossed as a temporary edge (AgentRescue)
                    if (!StartRescue(now, out string why)) StepOutcome(false, "rescue:" + why, now);
                    return;
                }
                default:
                    StepOutcome(false, "unknownStep", now);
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
            // RC254: toward the settle point the body arrives only at its floor (RecoveryEndPolicy) - under it, it routes on from here
            if (recoverToSettle && d <= RecoverArriveMetres && grounded && RecoveryEndPolicy.UnderSettle(edgeClass, p.y, target.y))
            {
                recoverTarget = null;
                AgentHost.RecoverBelowExit++;
                V2Log.Event("v2.agent.belowExit", Bot, new { edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), below = Math.Round(target.y - p.y, 2), detail = ticket.Valid ? ticket.Failure.Detail : null, body = Body() });
                bool routed = Detour(RecoveryEndPolicy.BelowExit + ":" + (ticket.Valid ? ticket.Failure.Detail : ""), now, FailureLadder.ReturnRouteCooldownSeconds);
                if (ticket.Valid) { if (routed) FinishTicket(RecoveryEndPolicy.BelowExit + "RoutedAround", now); else StepOutcome(false, "reissueFailed", now); }
                return false;
            }
            if (RecoveryEndPolicy.Arrived(d, RecoverArriveMetres, grounded, recoverToSettle, edgeClass, p.y, target.y))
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
            pre.IsFollower = PitFollowers.IsPit(Bot);   // RC172b: Core v2's PIT followers too
            pre.MayTeleport = global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(General, TestBotRoster.IsTest(Bot));   // RC173: never a general bot
            pre.BodyOffNavMesh = !OnPlainNavMesh(body, 0.35f, 0.4f);
            pre.HasRoomToRestage = edge != null && RestagePoint(out _);
            // RC168b: a finishing agent never walks the link again.
            pre.EntryStillValid = !FinishOnly && EdgeId >= 0 && EdgeLive() && now >= CooldownUntil[CooldownSlot];   // RC172a: EdgeLive
            pre.PathExistsWithoutEdge = PathWithoutLinks(body);
            pre.HasAlternateTemplate = !FinishOnly && edge != null && FindAlternate() != null;
            pre.RescueAllowed = pre.IsFollower || pre.MayTeleport;
            pre.RescueFirst = RescueProbePolicy.RescueFirst(TestToolsHost.RescueFirstOn, TestBotRoster.IsTest(Bot), report.Detail);   // RC174a: F12 test tools 18
            RescuePreconditions(ref pre, report, body);   // RC174: the obstacle measured, the generalizer's plan (AgentRescue)
            pre.BodyInLane = BodyInLaneNow();   // RC172b3
            pre.RunUpFailed = RunUpPolicy.RunUpFailure(edgeClass, report.Detail);   // RC173n
            pre.CauseIsTransient = FailureLadder.IsTransient(report.Cause, blockedNow) || FailureLadder.ResumesInLane(edgeClass, report.Cause, pre.BodyInLane);
            // RC196: a Walk / Drop stall that never reached the far side is walked again from the staging point once
            pre.StalledBeforeFar = FailureLadder.StalledBeforeFar(edgeClass, report.Class, report.Cause, report.Side, edgeClass == EdgeClass.Drop && DropWentDown());
            pre.AlreadyRestarted = FailureArbiter.AlreadyRestarted(Id, report.EdgeId, now);
            pre.AlreadyRestaged = FailureArbiter.AlreadyRestaged(Id, report.EdgeId, now);
            pre.AlreadyRetried = FailureArbiter.AlreadyRetried(Id, report.EdgeId, now);
            pre.SettleReachableOnNavMesh = edge != null && OnPlainNavMesh(settle, 0.6f, 1.0f) && Planar(body, settle) <= 3f;
            // RC173l: a Drop that fell further than its settle point, onto the plain NavMesh, from where the way on is open
            pre.LandedLowerOnWay = edgeClass == EdgeClass.Drop && report.Side == BodySide.ExitSide && alive &&
                                   DropPolicy.LowerOnTheWay(OnPlainNavMesh(body, 0.35f, 0.4f), settle.y - body.y, WayOnFrom(body, pre.IsFollower, pre.PathExistsWithoutEdge));
            if (pre.LandedLowerOnWay && !pre.SettleReachableOnNavMesh) AgentHost.LowerLandingsOnWay++;
            // RC204: a Walk that fell off its lane goes on from the floor it landed on (FailureLadder.FellOffLane / ShortWayOn)
            pre.FellOffLane = FailureLadder.FellOffLane(edgeClass, report.Detail);
            // RC209: a body below a staging point it cannot walk to (FailureLadder.BelowStagingPoint) - NoAttempt failures only
            pre.BelowStaging = report.Class == FailureClass.NoAttempt && alive && edge != null && BelowUnwalkableStaging(body);
            if (pre.BelowStaging) AgentHost.BelowStagingFailures++;
            pre.WayOnShort = (pre.FellOffLane || pre.BelowStaging) && alive && ShortWayOnFrom(body, pre.IsFollower);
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

        /// <summary>RC209: the staging point stands above the body, near it, and is not walked to from there (FailureLadder.BelowStagingPoint).</summary>
        private bool BelowUnwalkableStaging(Vector3 body)
        {
            float planar = Planar(body, staging);
            float above = staging.y - body.y;
            if (!(above > FailureLadder.BelowStagingMetres) || planar > FailureLadder.BelowStagingPlanarMetres) return false;
            bool walkable = OnPlainNavMesh(staging, 0.35f, 0.4f) && FailureLadder.ShortWayOn(WaitSpotPlanner.PlainPathLength(body, staging), planar);
            return FailureLadder.BelowStagingPoint(above, planar, walkable);
        }

        /// <summary>
        /// RC204: a short plain way on from where the body stands: a follower - to the player's newest point on the NavMesh;
        /// any other bot - to its destination (FailureLadder.ShortWayOn).
        /// </summary>
        private bool ShortWayOnFrom(Vector3 body, bool follower)
        {
            Vector3 to;
            if (follower) { if (!global::BotTraversal.CoreV2.Follow.TrailHost.LeaderGround(out to)) return false; }
            else if (destination.HasValue) to = destination.Value;
            else return false;
            return FailureLadder.ShortWayOn(WaitSpotPlanner.PlainPathLength(body, to), Planar(body, to));
        }

        /// <summary>RC204: the alternate link's staging point is reached on foot from the body (FailureLadder.AlternateOnFoot).</summary>
        private bool AlternateOnFoot(TraversalEdge e)
        {
            if (e == null || !AgentHost.Alive(Bot) || !BotMoverAdapter.TryPosition(Bot, out Vector3 body)) return true;
            Vector3 s = PrivateLinkPublisher.U(e.StagingIn);
            float planar = Planar(body, s);
            float path = planar <= 0.6f ? planar : WaitSpotPlanner.PlainPathLength(body, s);
            if (FailureLadder.AlternateOnFoot(path, planar, s.y - body.y)) return true;
            AgentHost.AlternatesOffFloor++;
            return false;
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
            if (edgeClass == EdgeClass.Jump) return FindRunUpStandIn();   // RC173n
            PrivateLinkPublisher.Nearest(staging, edgeClass, 6, Alternates);
            foreach (var kv in Alternates)
            {
                TraversalEdge e = kv.Value;
                if (e.Id == EdgeId || kv.Key > AlternateMetres) continue;
                if (Planar(PrivateLinkPublisher.U(e.SettleOut), settle) > AlternateMetres) continue;
                if (!AlternateOnFoot(e)) continue;   // RC204
                return e;
            }
            return null;
        }

        private static readonly EdgeClass[] NoRunUpClasses = { EdgeClass.VaultClimb, EdgeClass.Walk, EdgeClass.Drop };

        /// <summary>
        /// RC173n (RunUpPolicy rule 4): a published link this bot may use that needs no run-up, entered within 3 m of the Jump's
        /// takeoff point and landing where the Jump lands (RunUpPolicy.AlternateFits: 3 m / 1.2 m, or a plain walk of 8 m on).
        /// </summary>
        private TraversalEdge FindRunUpStandIn()
        {
            try
            {
                Vector3 takeoff = PrivateLinkPublisher.U(edge.Jump != null && !float.IsNaN(edge.Jump.RawStart.X) ? edge.Jump.RawStart : edge.Entry);
                Vector3 jumpSettle = PrivateLinkPublisher.U(edge.SettleOut);
                int mask = 0;
                foreach (EdgeClass c in NoRunUpClasses) mask |= LinkRules.ClassMask(c);
                mask &= AgentHost.UsableClassMaskOf(Bot);
                if (mask == 0) return null;
                PrivateLinkPublisher.Nearest(takeoff, mask, 8, Alternates);
                Vector3 jumpExit = PrivateLinkPublisher.U(edge.Exit);
                bool jumpLandsOnNavMesh = global::BotTraversal.CoreV2.Host.CoreV2Host.ExitOnNavMesh(edge);   // RC230
                foreach (var kv in Alternates)
                {
                    TraversalEdge e = kv.Value;
                    if (e == null || e.Id == EdgeId || e.Disabled || !RunUpPolicy.NeedsNoRunUp(e.Class)) continue;
                    float entryGap = Planar(PrivateLinkPublisher.U(e.Entry), takeoff);
                    if (!(entryGap <= RunUpPolicy.AlternateEntryMetres)) continue;
                    Vector3 es = PrivateLinkPublisher.U(e.SettleOut);
                    if (!StandInCrosses(e, es, takeoff, jumpSettle, jumpExit, jumpLandsOnNavMesh)) continue;   // RC230: a stand-in crosses what the Jump crosses
                    float settleGap = Planar(es, jumpSettle), dy = es.y - jumpSettle.y, walkOn = float.NaN;
                    if (!RunUpPolicy.AlternateFits(entryGap, settleGap, dy, float.NaN))
                    {
                        float path = WaitSpotPlanner.PlainPathLength(es, jumpSettle);
                        if (NavRoute.Reachable(path, settleGap)) walkOn = path;
                    }
                    if (RunUpPolicy.AlternateFits(entryGap, settleGap, dy, walkOn) && AlternateOnFoot(e)) return e;   // RC204
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// RC230 (RunUpPolicy.StandInMovesOn): the stand-in does not end at the Jump's takeoff point (a back-step), and when the
        /// Jump lands off the NavMesh it lands where the Jump lands (its settle at the Jump's settle, or its exit at the Jump's exit).
        /// </summary>
        private static bool StandInCrosses(TraversalEdge e, Vector3 es, Vector3 takeoff, Vector3 jumpSettle, Vector3 jumpExit, bool jumpLandsOnNavMesh)
        {
            Vector3 ex = PrivateLinkPublisher.U(e.Exit);
            float settleToTakeoff = Planar(es, takeoff), settleToTakeoffDy = es.y - takeoff.y;
            float settleGap = Planar(es, jumpSettle), settleDy = es.y - jumpSettle.y;
            float exitGap = Planar(ex, jumpExit), exitDy = ex.y - jumpExit.y;
            if (RunUpPolicy.StandInMovesOn(settleToTakeoff, settleToTakeoffDy, jumpLandsOnNavMesh, settleGap, settleDy) ||
                RunUpPolicy.StandInMovesOn(settleToTakeoff, settleToTakeoffDy, jumpLandsOnNavMesh, exitGap, exitDy)) return true;
            if (!RunUpPolicy.StandInMovesOn(settleToTakeoff, settleToTakeoffDy, true, float.NaN, float.NaN)) AgentHost.StandInsBackStepRefused++;
            else AgentHost.StandInsOffNavMeshRefused++;
            return false;
        }

        /// <summary>
        /// RC173n: this crossing goes on over another link (the ladder's AlternateTemplate, or a Jump line split): the line,
        /// the ends and a trail step move with it (TrailHost.SwapActive).
        /// </summary>
        private bool SwitchToAlternate(TraversalEdge alt, string reason, float now)
        {
            if (alt == null || alt.Legs != null || ChainLinkId >= 0 || !EnsureLease(now)) return false;   // RC175a: no alternate into or out of a leg chain
            if (Rescuing) RescueResult("failed", now);   // RC174: the rescue is given up for another edge
            int from = EdgeId;
            EdgeClass fromClass = edgeClass;
            bool wasPlanned = Planned;
            LeavePortal("alternate");
            EdgeId = alt.Id; edge = alt; edgeClass = alt.Class;
            staging = PrivateLinkPublisher.U(alt.StagingIn); settle = PrivateLinkPublisher.U(alt.SettleOut);
            ClearDropRunIn();   // RC195: another link, not the player's run-in
            pathCorners = null;     // the mover's path ran over the other link: rejoin re-issues the destination
            bool trail = false;
            if (wasPlanned) { plannedEdge = alt; trail = global::BotTraversal.CoreV2.Follow.TrailHost.SwapActive(Bot, from, alt.Id); }
            alternateSwitches++;
            AgentHost.Alternates++;
            if (fromClass == EdgeClass.Jump) { AgentHost.RunUpStandIns++; standInFor = from; }   // RC173s: the route over the Jump stays this crossing's
            V2Log.Event("v2.agent.alternate", Bot, new { from, to = alt.Id, kind = alt.Kind.ToString(), staging = V(staging), reason, trail });
            return true;
        }

        /// <summary>RC173n: Jump line split - a Jump waiter behind others takes the free stand-in link (RunUpPolicy.SplitLine).</summary>
        private bool TrySplitLine(float now, float speed)
        {
            if (edgeClass != EdgeClass.Jump || ticket.Valid || FinishOnly || queueIndex < 1 || now < nextSplitCheckAt) return false;
            nextSplitCheckAt = now + 0.5f;
            if (alternateSwitches >= RunUpPolicy.AlternatesPerCrossing || now - queueEnteredAt < RunUpPolicy.LineSplitWaitSeconds) return false;
            TraversalEdge alt = FindRunUpStandIn();
            if (alt == null) return false;
            int altLine = PrivateLinkPublisher.AdmissionLine(alt);
            if (altLine < 0) altLine = alt.Id;
            if (!RunUpPolicy.SplitLine(edgeClass, queueIndex, now - queueEnteredAt, PortalAdmission.HolderCount(altLine) == 0, alternateSwitches)) return false;
            if (!SwitchToAlternate(alt, "lineSplit", now)) return false;
            AgentHost.LineSplits++;
            Transition(new AgentStateMachine.Decision { Next = AgentState.Approach, Reason = "lineSplit" }, now, speed);
            return true;
        }

        private float nextSplitCheckAt;
        private int alternateSwitches;   // RC173n: per crossing (reset in ClearCrossing)

        /// <summary>RC172b3: a Walk crossing whose body is inside the lane (FailureLadder.InLane on the lane follower's projection).</summary>
        private bool BodyInLaneNow()
            => edgeClass == EdgeClass.Walk && edge != null && (State == AgentState.Execute || State == AgentState.Exit) &&
               FailureLadder.InLane(exec.Along, exec.Lateral, exec.Length);

        /// <summary>RC173o: the body went down this drop (the executor saw it, or it stands below the lip now).</summary>
        private bool DropWentDown()
            => DropPolicy.WentDown(drop.Descended, staging.y, BotMoverAdapter.TryPosition(Bot, out Vector3 p) ? p.y : float.NaN, settle.y);

        private bool NearerEndIsSettle()
        {
            if (edgeClass == EdgeClass.Drop) return DropWentDown();   // RC173o: or below the lip now
            return BotMoverAdapter.TryPosition(Bot, out Vector3 p) && Planar(p, settle) < Planar(p, staging);
        }

        /// <summary>
        /// The last step for a stranded test bot: back onto the NavMesh at the nearer end (assisted, never native). RC196: a
        /// PIT follower's trail step goes to its far end (TeleportPolicy.ToFarEnd) - the way the player went.
        /// </summary>
        private bool TeleportToNearerEnd(out Vector3 to, out string endName)
        {
            to = default(Vector3);
            endName = null;
            try
            {
                bool far = TeleportPolicy.ToFarEnd(PitFollowers.IsPit(Bot), Planned, !OnPlainNavMesh(staging, 0.35f, 0.4f));   // RC196; RC209: a staging point off the NavMesh
                bool toSettle = far || NearerEndIsSettle();
                endName = far ? TeleportPolicy.FarEnd : toSettle ? "settle" : "staging";
                Vector3 end = toSettle ? settle : staging;
                if (!NavMesh.SamplePosition(end, out NavMeshHit hit, 1.5f, PlainAreas)) return false;
                to = hit.position;
                // RC173o (DropDown #1000031): a body that went down the drop is never put back up the floor it fell from
                if (edgeClass == EdgeClass.Drop && BotMoverAdapter.TryPosition(Bot, out Vector3 body) &&
                    DropPolicy.TeleportBackUp(DropWentDown(), to.y, body.y) &&
                    NavMesh.SamplePosition(body, out NavMeshHit below, 1.5f, PlainAreas) && below.position.y <= body.y + DropPolicy.NoClimbBackMetres)
                {
                    to = below.position;
                    AgentHost.DropTeleportsKeptBelow++;
                }
                using (TeleportGuard.Own())   // RC173h: Core v2's own teleport (the guard re-anchors BotMover, nothing more)
                {
                    PitFollowers.BeginTeleportGrace(Bot, to);   // RC172b: PIT hears of it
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
            V2Log.Event("v2.arbiter.decision", Bot, new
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
