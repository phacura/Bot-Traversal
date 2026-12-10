#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC172a: a crossing handed to the agent by the leader's trail (TrailHost) instead of found on the mover's path. BT
    /// sent the mover to the edge's staging point on the plain NavMesh; the agent tracks it there and takes over as for a
    /// link. The edge is a published link or a temporary edge of this trail (never published, so it is on no path):
    /// "still on the path" means "still the trail's current step". At the Exit -> Rejoin boundary the trail is told the
    /// step crossed and may hand the next one (a chain within 2 m, or the trail walked back to the NavMesh): the agent
    /// keeps the bot and starts it at once.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private TraversalEdge plannedEdge;

        /// <summary>The current crossing came from the trail (and is still the same edge).</summary>
        internal bool Planned => plannedEdge != null && edge != null && ReferenceEquals(edge, plannedEdge);

        /// <summary>RC181: why the last AssignTrail refused (null: it took the step).</summary>
        internal string LastAssignRefusal;

        internal bool AssignTrail(TraversalEdge e, float now)
        {
            // RC181: why a step was refused (PitFollowerPolicy.RefusalWaits: the bot's own AI is waited for, the step stays owed)
            LastAssignRefusal = e == null ? "noStep" : State != AgentState.Idle ? "notIdle" : FinishOnly ? "finishing" : SuspendNow() != SuspendReason.None ? "suspended" : null;
            if (LastAssignRefusal != null) return false;
            // RC173w rule 2: no trail step while the follower's own AI drives the body (it would only be given back)
            // RC175b: not for a bot a BT test run drives (its own logic is what the run overrides)
            bool ownAi = OwnLogicPolicy.OwnAi(OwnLogic.Of(Bot)), runDrives = TestBotTargets.GuardsRun(Bot.ProfileId);
            if (OwnAiReleasePolicy.RefusesAssign(ownAi, runDrives)) { AgentHost.OwnAiAssignRefused++; LastAssignRefusal = PitFollowerPolicy.OwnAiRefusal; return false; }
            if (ownAi) AgentHost.OwnAiRunDriven++;
            plannedEdge = null;   // RC172a2: the last step was reported when it ended; ClearCrossing must not fail the new one ("cleared", 693.7 s)
            ClearCrossing();
            EdgeId = e.Id; edge = e; edgeClass = e.Class; plannedEdge = e;
            chainStep = false;   // RC240: a step taken from the trail, not handed on from the last one
            if (AgentRoute.TryGet(Bot, General, out object p, out Vector3[] corners, out _))   // RC173b
            {
                path = p; pathCorners = corners;
                startIndex = corners != null ? corners.Length - 1 : -1;
            }
            staging = PrivateLinkPublisher.U(e.StagingIn); settle = PrivateLinkPublisher.U(e.SettleOut);
            TakeDropRunIn(e);   // RC195
            destination = null; attempts = 0; trigger = "trail"; executeStartedAt = -1f; detourAfterApproach = false;
            crossingStartedAt = now;
            trackingStillSince = -1f;   // RC172b2
            Enter(AgentState.Tracking, now, Planar(Bot.Position, staging));
            AgentHost.TrailAssigned++;
            V2Log.Event("v2.agent.trail", Bot, new
            {
                edgeId = EdgeId, kind = e.Kind.ToString(), cls = edgeClass.ToString(), temporary = TrailEdges.IsTrail(EdgeId),
                distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2), staging = V(staging), settle = V(settle), body = Body()
            });
            return true;
        }

        /// <summary>
        /// RC195: the run-in of a temporary Drop as the trail resolved the step for this bot (TrailHost.AttachRunIn), copied
        /// (the edge object is shared by the followers); none for any other step.
        /// </summary>
        private void TakeDropRunIn(TraversalEdge e)
        {
            dropRunIn = e != null && e.Class == EdgeClass.Drop && e.RunIn != null ? new List<V3>(e.RunIn) : null;
            dropHasCrouch = dropRunIn != null && e.HasRunInCrouch;
            dropCrouchAt = dropHasCrouch ? e.RunInCrouchAt : default(V3);
        }

        /// <summary>The crossing still exists: the published link, or the trail's current step.</summary>
        private bool EdgeLive() => Planned ? TrailHost.StillWanted(Bot, EdgeId) : Rescuing || PrivateLinkPublisher.TryGetEdge(RouteEdgeId, out _);   // RC174: a rescue's edge is the agent's own; RC175a: a leg chain's link

        /// <summary>A trail step ended without crossing (released, routed around, dropped): the trail counts it.</summary>
        private void TrailFailed(string reason, float now)
        {
            if (plannedEdge == null || EdgeId < 0) return;
            TrailHost.NoteFailed(Bot, EdgeId, reason, executeStartedAt >= 0f, now);
        }

        /// <summary>
        /// At the Exit -> Rejoin boundary of a trail step: the trail is told it crossed, then the next step of a chain (or
        /// the trail walked back to the NavMesh) starts at once, the bot still held. False: rejoin as usual.
        /// </summary>
        private bool ContinueTrail(float now, float speed)
        {
            if (!Planned)
            {
                TrailHost.NoteRouteCrossed(Bot, edge, now);   // RC172a3: a crossing on the route can stand for an owed step
                if (ContinueLeg(now, speed)) return true;     // RC175a: the next leg of a leg chain, the bot still held
                return ContinueRoute(now, speed);             // RC173t rule 2
            }
            float gap = State == AgentState.Exit ? now - StateEnteredAt : 0f;
            TrailHost.NoteCrossed(Bot, EdgeId, now);
            if (!lease.Valid || FinishOnly || ticket.Valid || !AgentHost.Alive(Bot) || SuspendNow() != SuspendReason.None) return false;
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 body)) return false;
            bool onNavMesh = OnPlainNavMesh(body, 0.35f, 0.4f);
            // RC173h: a Walk that handed over to the next run-up step goes on to it from the hand-over point
            int handedOverTo = edgeClass == EdgeClass.Walk && exec.Completion == "handoff" && exec.HandoffEdge < 0 ? -exec.HandoffEdge : -1;
            TraversalEdge next = TrailHost.NextStep(Bot, body, onNavMesh, gap, now, out string step, handedOverTo);
            if (next == null) return false;
            ChainCrossed(now, step, gap);
            LeavePortal("trailChain");
            EdgeId = next.Id; edge = next; edgeClass = next.Class; plannedEdge = next;
            chainStep = true;   // RC240: the body was handed on from the step it just crossed (the middle of a chain)
            staging = body; settle = PrivateLinkPublisher.U(next.SettleOut);
            TakeDropRunIn(next);   // RC195: the chain step was resolved from the body (TrailHost.NextStep)
            executeStartedAt = -1f; attempts = 0; partial = false; forced = null; forcedEpisode = false; detourAfterApproach = false; blockedNow = false;
            ResetPosture();
            AgentHost.TrailChained++;
            // RC173i: a chain step asks the link's line like any other entry; a link another bot is crossing is waited for in
            // the queue (raid 20261119-200217: 21 chain steps went straight in - Ghost into Vault #126 0.2 s after Chris began
            // it, both bots onto DropDown #72's landing, where their bodies bounced until both timed out)
            if (!ChainAdmitted(now, out string denied))
            {
                AgentHost.ChainQueued++;
                V2Log.Event("v2.trail.chainQueued", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), step, line = Line, denied,
                    holder = PortalAdmission.CrossingHolder(Line, Id)
                });
                Transition(new AgentStateMachine.Decision { Next = AgentState.Queue, Reason = "trailChainQueued" }, now, speed);
                return State == AgentState.Queue;
            }
            Transition(new AgentStateMachine.Decision { Next = AgentState.Execute, Reason = "trailChain:" + step }, now, speed);
            return State == AgentState.Execute;
        }

        // RC232 rule A: when the off-NavMesh hold began (-1: none) and when the trail was last asked
        private float offMeshHoldSince = -1f, offMeshAskedAt = -1f;

        /// <summary>RC232 rule A: still holding, and not yet time to ask the trail again (nothing else would release the body).</summary>
        private bool OffMeshHoldWaits(float now)
        {
            if (offMeshHoldSince < 0f) return false;
            if (!lease.Valid || FinishOnly || ticket.Valid || !AgentHost.Alive(Bot) || SuspendNow() != SuspendReason.None) return false;
            return OffMeshHoldPolicy.Waits(now - offMeshHoldSince, now - offMeshAskedAt);
        }

        /// <summary>
        /// RC232 rule A (OffMeshHoldPolicy): a trail step ended off the plain NavMesh and the trail had nothing to go on with:
        /// the body stays held where it stands (Exit, zero input) and the trail is asked again a second later. False: hand back.
        /// </summary>
        private bool HoldOffMesh(float now)
        {
            bool releasable = lease.Valid && !FinishOnly && !ticket.Valid && AgentHost.Alive(Bot) && SuspendNow() == SuspendReason.None;
            bool known = BotMoverAdapter.TryPosition(Bot, out Vector3 body);
            bool onNavMesh = !known || OnPlainNavMesh(body, 0.35f, 0.4f);
            string end = OffMeshHoldPolicy.Ends(Planned, onNavMesh, releasable, offMeshHoldSince >= 0f ? now - offMeshHoldSince : 0f);
            if (end != null) { EndOffMeshHold(end, now); return false; }
            if (offMeshHoldSince < 0f)
            {
                offMeshHoldSince = now;
                AgentHost.OffMeshHolds++;
                V2Log.Event("v2.agent.offMeshHold", Bot, new { edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), maxSeconds = OffMeshHoldPolicy.MaxSeconds, body = Body() });
            }
            offMeshAskedAt = now;
            Enter(AgentState.Exit, now, 0f);
            return true;
        }

        /// <summary>RC232 rule A: the hold ends (logged and counted once); nothing when no hold runs.</summary>
        private void EndOffMeshHold(string reason, float now)
        {
            if (offMeshHoldSince < 0f) return;
            float held = now - offMeshHoldSince;
            offMeshHoldSince = offMeshAskedAt = -1f;
            switch (reason)
            {
                case OffMeshHoldPolicy.Chained: AgentHost.OffMeshHoldsChained++; break;
                case OffMeshHoldPolicy.OnNavMesh: AgentHost.OffMeshHoldsOnNavMesh++; break;
                case OffMeshHoldPolicy.Timeout: AgentHost.OffMeshHoldsTimedOut++; break;
                default: AgentHost.OffMeshHoldsReleased++; break;
            }
            V2Log.Event("v2.agent.offMeshHoldEnd", Bot, new { edgeId = EdgeId, reason, seconds = Math.Round(held, 2), body = Body() });
        }

        /// <summary>RC175a: a published leg chain (LegChainPolicy) starts with its first leg; any other link ends a chain.</summary>
        private void BeginLegChain(TraversalEdge link)
        {
            EndLegChain();
            if (link?.Legs == null || link.Legs.Count < 2) return;
            TraversalEdge first = link.Legs[0];
            chainLink = link; ChainLinkId = link.Id; chainLeg = 0;
            EdgeId = first.Id; edge = first; edgeClass = first.Class;
            settle = PrivateLinkPublisher.U(first.SettleOut);   // staging stays the link's (on the NavMesh)
            AgentHost.LegChainsStarted++;
        }

        private void EndLegChain() { chainLink = null; ChainLinkId = -1; chainLeg = -1; PortalAdmission.ReleaseMiddle(Id); }   // RC209: its middle holds end

        /// <summary>
        /// RC175a: at the Exit -> Rejoin boundary of a leg that is not the chain's last, the next leg starts at once from the body
        /// (the leg ended off the NavMesh: no rejoin there). The result of each leg is written and counted as its own crossing.
        /// </summary>
        private bool ContinueLeg(float now, float speed)
        {
            if (chainLink == null || chainLeg < 0 || chainLeg + 1 >= chainLink.Legs.Count) return false;
            if (!ReferenceEquals(edge, chainLink.Legs[chainLeg])) { EndLegChain(); return false; }
            if (!lease.Valid || FinishOnly || ticket.Valid || !AgentHost.Alive(Bot) || SuspendNow() != SuspendReason.None) return false;
            if (!PrivateLinkPublisher.TryGetEdge(ChainLinkId, out _)) return false;
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 body)) return false;
            // RC254: the next leg starts at the end of this one, never from a floor under it (RecoveryEndPolicy)
            if (RecoveryEndPolicy.NextLegFromBelow(edgeClass, body.y, settle.y))
            {
                AgentHost.LegsFromBelow++;
                V2Log.Event("v2.agent.legFromBelow", Bot, new { edgeId = EdgeId, chainLink = ChainLinkId, leg = chainLeg, below = Math.Round(settle.y - body.y, 2), body = Body() });
                EndLegChain();
                return false;
            }
            float gap = State == AgentState.Exit ? now - StateEnteredAt : 0f;
            TraversalEdge next = chainLink.Legs[chainLeg + 1];
            ChainCrossed(now, "leg" + (chainLeg + 1), gap);
            int legLine = portalEdge >= 0 ? portalLine : Line;   // RC209: the line of the leg just crossed
            LeavePortal("legChain");
            // RC209: a leg that ended off the plain NavMesh keeps its line held while this bot stands on its end (no next bot drops onto it)
            if (PortalAdmissionPolicy.HoldsMiddle(true, OnPlainNavMesh(body, RunUpPolicy.RetreatBodyFloorMetres, RunUpPolicy.RetreatBodyFloorMetres)))
            {
                PortalAdmission.HoldMiddle(legLine, Id, now);
                V2Log.Event("v2.trail.middleHold", Bot, new { line = legLine, leg = chainLeg + 1, chainLink = ChainLinkId, seconds = PortalAdmissionPolicy.MiddleHoldSeconds, body = new[] { Math.Round(body.x, 2), Math.Round(body.y, 2), Math.Round(body.z, 2) } });
            }
            chainLeg++;
            EdgeId = next.Id; edge = next; edgeClass = next.Class;
            staging = body; settle = PrivateLinkPublisher.U(next.SettleOut);
            ClearDropRunIn();   // RC195: a leg has no run-in
            executeStartedAt = -1f; attempts = 0; partial = false; forced = null; forcedEpisode = false; detourAfterApproach = false; blockedNow = false;
            standInFor = -1;
            ResetPosture();
            AgentHost.LegsChained++;
            if (!ChainAdmitted(now, out string denied))
            {
                AgentHost.ChainQueued++;
                V2Log.Event("v2.trail.chainQueued", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), step = "leg" + chainLeg, line = Line, denied,
                    holder = PortalAdmission.CrossingHolder(Line, Id), chainLink = ChainLinkId
                });
                Transition(new AgentStateMachine.Decision { Next = AgentState.Queue, Reason = "legChainQueued" }, now, speed);
                return State == AgentState.Queue;
            }
            Transition(new AgentStateMachine.Decision { Next = AgentState.Execute, Reason = "legChain" }, now, speed);
            return State == AgentState.Execute;
        }

        /// <summary>The result of a chain step that hands straight on to the next one (no rejoin in between).</summary>
        private void ChainCrossed(float now, string step, float gap)
        {
            ApiEnd(true);   // RC173k
            AgentHost.Crossed++;
            if (edgeClass == EdgeClass.Drop) AgentHost.DropsCrossed++;
            if (edgeClass == EdgeClass.Drop && drop.BackStep >= DropPolicy.BackStepMetres) AgentHost.DropBackSteps++;   // RC232 rule C
            if (edgeClass == EdgeClass.Drop && drop.Completion != null) AgentHost.DropsLandedBelow++;   // RC173e
            if (edgeClass == EdgeClass.Drop && drop.StalledLanding) AgentHost.DropStalledLandings++;   // RC199
            if (edgeClass == EdgeClass.Drop && drop.Level) AgentHost.DropLevelArrivals++;   // RC208
            if (edgeClass == EdgeClass.VaultClimb) { if (vault.Climb) AgentHost.ClimbsCrossed++; else AgentHost.VaultsCrossed++; }
            if (edgeClass == EdgeClass.Jump) AgentHost.JumpsCrossed++;
            if (edgeClass == EdgeClass.Walk && exec.Completion == "handoff") AgentHost.RunUpHandoffs++;   // RC173g
            if (postureBeganAt >= 0f) { AgentHost.PostureCrossed++; if (postureForced) AgentHost.PostureForcedCrossed++; }
            LastCrossedEdge = EdgeId; LastCrossedChain = ChainLinkId; LastCrossedAt = now;
            if (LegChainPolicy.IsGapLeg(EdgeId)) AgentHost.GapLegsCrossed++;   // RC210
            V2Log.Event("v2.agent.result", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), outcome = "crossed", attempts,
                seconds = executeStartedAt >= 0f ? Math.Round(now - executeStartedAt, 2) : -1, trigger,
                chained = step, chainGap = Math.Round(gap, 3), temporary = TrailEdges.IsTrail(EdgeId), chainLink = ChainLinkId >= 0 ? (int?)ChainLinkId : null,   // RC175a
                completion = edgeClass == EdgeClass.Drop ? null : edgeClass == EdgeClass.VaultClimb ? vault.Completion : edgeClass == EdgeClass.Jump ? jump.Completion : exec.Completion,
                vault = edgeClass == EdgeClass.VaultClimb ? VaultTrace() : null, jump = edgeClass == EdgeClass.Jump ? JumpTrace() : null, posture = PostureTrace(),
                landing = edgeClass == EdgeClass.Drop ? drop.Completion : null,   // RC173e
                handoff = edgeClass == EdgeClass.Walk && exec.HandoffArmed ? (object)exec.HandoffEdge : null,   // RC173g
                ladder = FailureArbiter.StepsOf(Id), body = Body(), navMesh = Gap(), turned = TurnTrace()   // RC173j
            });
            TestBotTargets.NoteCrossing(Bot, EdgeId, edge?.Kind.ToString(), "crossed");
            NoteOutcome("crossed", executeStartedAt >= 0f ? now - executeStartedAt : float.NaN);   // RC175c the time
            FailureArbiter.EndEpisode(Id);
        }
    }
}
