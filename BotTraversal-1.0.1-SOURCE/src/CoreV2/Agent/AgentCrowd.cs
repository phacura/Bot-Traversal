#nullable disable
using System;
using UnityEngine;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC169: the agent side of PortalAdmission and the wait spots (architecture 6.1, 6.2). Within
    /// <see cref="AdmissionCheckMetres"/> of the staging point a tracking bot joins the link's line. A bot that is not
    /// first in line, or whose link is still crossed (the previous bot not yet 1 m past the settle point), goes to
    /// Queue: it takes the bot over, walks to its wait spot behind the staging point and stops there (the only reason
    /// to write a zero input, ArrivedAtWaitSpot). Admitted, it approaches the staging point and crosses. The line is
    /// held until the body is 1 m past the settle point; a body that never gets there frees it after
    /// <see cref="PortalHoldAfterCrossingSeconds"/>.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        internal const float AdmissionCheckMetres = 4f;
        internal const float PortalHoldAfterCrossingSeconds = 6f;
        internal const float StagingBlockMetres = 0.8f;
        private const float WaitInPlaceMetres = 2.5f;
        private const float WaitMoveStallSeconds = 1.5f;

        // the line
        private int portalEdge = -1;
        private Vector3 portalStaging, portalSettle;
        private float portalLeaveBy = float.MaxValue;
        private int queueIndex;

        // queue
        private float queueEnteredAt, queueProgressAt;
        private int queueBestIndex, queueEntryIndex;
        private int spotIndex = -1;
        private Vector3? waitSpot;
        private bool waitArrived;
        private float waitBest, waitProgressAt, nextStopAt;

        // approach
        private Vector3? approachVia;
        private float arriveMetres, approachBest, approachProgressAt;

        /// <summary>Tracking near the staging point: join the line; at the takeover ask for the crossing.</summary>
        private void AdmitTracking(ref AgentStateMachine.Input input, float now, bool takeover)
        {
            // RC169c: only from the entry level (raid 20261113-110528: a bot below a drop joined its line first)
            if (!takeover && (Planar(Bot.Position, staging) > AdmissionCheckMetres || Math.Abs(Bot.Position.y - staging.y) > WalkPolicy.StagingMatchVertical)) return;
            JoinPortal();
            AdmissionResult entry = PortalAdmission.RequestEntry(EdgeId, Id, now, out queueIndex);
            input.EntryDenied = entry != AdmissionResult.Granted;
            if (input.EntryDenied || !takeover) return;
            AdmissionResult crossing = PortalAdmission.RequestCrossing(EdgeId, Id, edgeClass, FollowSpacing, StagingBlocked(), now, out queueIndex);
            input.CrossingDenied = crossing != AdmissionResult.Granted;
        }

        private bool FollowSpacing => edgeClass == EdgeClass.Walk;

        private void JoinPortal()
        {
            if (portalEdge == EdgeId) return;
            if (portalEdge >= 0) PortalAdmission.Leave(portalEdge, Id, "otherLink");
            portalEdge = EdgeId; portalStaging = staging; portalSettle = settle; portalLeaveBy = float.MaxValue;
        }

        private void LeavePortal(string reason)
        {
            if (portalEdge < 0) return;
            PortalAdmission.Leave(portalEdge, Id, reason);
            portalEdge = -1;
        }

        /// <summary>Report where the body is to the line it holds; leave once it is clear or held too long.</summary>
        private void TickPortal(float now)
        {
            if (portalEdge < 0) return;
            if (!PortalAdmission.Holds(portalEdge, Id)) { portalEdge = -1; return; }
            bool current = portalEdge == EdgeId;
            if (current && (State == AgentState.Execute || State == AgentState.Tracking || State == AgentState.Queue || State == AgentState.Approach)) return; // reported by those states
            if (!current && now > portalLeaveBy) { LeavePortal("holdExpired"); return; }
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return;
            Vector3 axis = portalSettle - portalStaging; axis.y = 0f;
            if (axis.sqrMagnitude < 1e-4f) { LeavePortal("noAxis"); return; }
            axis.Normalize();
            Vector3 rel = p - portalSettle; rel.y = 0f;
            float past = Vector3.Dot(rel, axis);
            float along = Vector3.Dot(p - portalStaging, axis);
            // RC169b: a body still between the ends counts as crossing (a Walk follower may not walk into it, raid
            // 20261113-095714 #161); an unstick drives the body inside the lane either way, so it holds the whole link;
            // a body that left the lane sideways or backwards is clear at once.
            bool inside = WaitSpotPolicy.InsideLane(K(p), K(portalStaging), K(portalSettle));
            PortalZone zone = PortalAdmissionPolicy.BodyZone(inside, past);
            if (current && State == AgentState.Recover) { zone = PortalZone.Crossing; along = 0f; inside = true; }
            PortalAdmission.ReportZone(portalEdge, Id, zone, PortalAdmissionPolicy.ClearancePast(inside, past), along, now);
            if (!PortalAdmission.Holds(portalEdge, Id))
            {
                AgentHost.LinesCleared++;
                portalEdge = -1;
            }
        }

        private static V3 K(Vector3 v) => new V3(v.x, v.y, v.z);

        /// <summary>A non-holder body standing on the staging point blocks the first in line (RC163: wait, not fail).</summary>
        private float StagingBlocked()
        {
            float ahead = AgentHost.BodyNear(Bot, staging, StagingBlockMetres);
            return ahead <= StagingBlockMetres ? 0f : float.PositiveInfinity;
        }

        // ---------------- Queue ----------------

        private void EnterQueue(string reason, float now)
        {
            if (!EnsureLease(now)) return;
            JoinPortal();
            queueEnteredAt = now; queueProgressAt = now; queueBestIndex = queueIndex; queueEntryIndex = queueIndex;
            spotIndex = -1; waitSpot = null; waitArrived = false; nextStopAt = 0f;
            AgentHost.Queued++;
            Runtime.WriteDiagnosticsV2Event("v2.agent.queue", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), reason, index = queueIndex,
                holders = PortalAdmission.HolderCount(EdgeId), distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2)
            });
            Enter(AgentState.Queue, now, Planar(Bot.Position, staging));
        }

        private void TickQueue(ref AgentStateMachine.Input input, float now)
        {
            input.HasCrossing = EdgeId >= 0 && PrivateLinkPublisher.TryGetEdge(EdgeId, out _) && !FinishOnly;
            if (!input.HasCrossing) return;
            // RC169b: a new destination whose route no longer runs over this link ends the wait (not during a step).
            input.PathChanged = !ticket.Valid && !detourAfterApproach && RouteLeftLink();
            if (input.PathChanged) return;
            // RC169b: the hard limit grows with the place in line at entry (the fourth waits for three crossings).
            input.QueueExtraSeconds = AgentStateMachine.QueueExtraFor(queueEntryIndex);
            AdmissionResult entry = PortalAdmission.RequestEntry(EdgeId, Id, now, out queueIndex);
            if (queueIndex < queueBestIndex) { queueBestIndex = queueIndex; queueProgressAt = now; }
            input.EntryDenied = entry != AdmissionResult.Granted;
            if (!input.EntryDenied)
            {
                AdmissionResult crossing = PortalAdmission.RequestCrossing(EdgeId, Id, edgeClass, FollowSpacing, StagingBlocked(), now, out queueIndex);
                input.CrossingDenied = crossing != AdmissionResult.Granted;
                if (crossing == AdmissionResult.WaitForExitClear) queueProgressAt = now;   // the line moves: someone is crossing
            }
            input.SinceQueueProgress = now - queueProgressAt;
            if (input.EntryDenied || input.CrossingDenied) MoveToWaitSpot(now);
        }

        /// <summary>Walk to this bot's wait spot (forward only - never back and forth) and stop there.</summary>
        private void MoveToWaitSpot(float now)
        {
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return;
            if (queueIndex != spotIndex)
            {
                spotIndex = queueIndex;
                float mine = Planar(p, staging);
                if (queueIndex == 0 && mine <= WaitInPlaceMetres && !WaitSpotPlanner.IsInsideAnyPortalLane(p))
                {
                    waitSpot = null; waitArrived = true;        // first in line, already at the entry: wait here
                }
                else if (WaitSpotPlanner.TryGetWaitSpot(edge, queueIndex, out Vector3 spot, out string refused))
                {
                    if (!waitSpot.HasValue && !waitArrived || Planar(spot, staging) < mine - 0.3f)
                    {
                        waitSpot = spot; waitArrived = false; waitBest = Planar(p, spot); waitProgressAt = now;
                        Runtime.WriteDiagnosticsV2Event("v2.agent.waitSpot", Bot, new { edgeId = EdgeId, index = queueIndex, spot = V(spot), distance = Math.Round(waitBest, 2) });
                    }
                }
                else
                {
                    if (!waitSpot.HasValue) waitArrived = true; // no good spot: wait where the bot is
                    Runtime.WriteDiagnosticsV2Event("v2.agent.waitSpot", Bot, new { edgeId = EdgeId, index = queueIndex, refused });
                }
            }
            if (waitSpot.HasValue && !waitArrived)
            {
                float d = Planar(p, waitSpot.Value);
                if (d < waitBest - 0.2f) { waitBest = d; waitProgressAt = now; }
                if (d <= WaitSpotPolicy.ArriveMetres || now - waitProgressAt > WaitMoveStallSeconds) waitArrived = true;
                else
                {
                    Vector3 to = waitSpot.Value - p;
                    MotionDriver.Move(lease, to);
                    MotionDriver.Face(lease, to);
                    return;
                }
            }
            // Arrived (or waiting in place): the one allowed zero input, re-sent while the body still drifts.
            if (now >= nextStopAt)
            {
                nextStopAt = now + 0.5f;
                if (MotionDriver.Stop(lease, StopIntent.ArrivedAtWaitSpot)) AgentHost.WaitStops++;
                Vector3 look = staging - p;
                if (look.sqrMagnitude > 1e-4f) MotionDriver.Face(lease, look);
            }
        }

        // ---------------- Approach ----------------

        /// <summary>Walk to the staging point (through <paramref name="via"/> first, e.g. 1 m behind it for a restage).</summary>
        private void EnterApproach(float now, Vector3? via, float arrive)
        {
            approachVia = via;
            arriveMetres = arrive;
            Vector3 p = BotMoverAdapter.TryPosition(Bot, out Vector3 body) ? body : staging;
            approachBest = ApproachDistance(p);
            approachProgressAt = now;
            JoinPortal();
            Enter(AgentState.Approach, now, approachBest);
        }

        private float ApproachDistance(Vector3 p)
            => approachVia.HasValue ? Planar(p, approachVia.Value) + Planar(approachVia.Value, staging) : Planar(p, staging);

        private void TickApproach(ref AgentStateMachine.Input input, float now)
        {
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return;
            // RC169b: an admitted approach (no recovery step) ends when the new route no longer runs over the link.
            if (!ticket.Valid && !detourAfterApproach && EdgeId >= 0 && RouteLeftLink()) { input.PathChanged = true; return; }
            if (approachVia.HasValue && Planar(p, approachVia.Value) <= AgentStateMachine.ApproachArriveMetres)
            {
                approachVia = null;
                approachBest = Planar(p, staging);
                approachProgressAt = now;
            }
            float d = ApproachDistance(p);
            if (d < approachBest - AgentStateMachine.ApproachProgressMetres) { approachBest = d; approachProgressAt = now; }
            Vector3 target = approachVia ?? staging;
            Vector3 to = target - p;
            // RC163: a body in the way is a wait, not a failure (the Approach budget still bounds it).
            if (AgentHost.BodyAhead(Bot, p, to, PortalAdmissionPolicy.BlockedMetres) <= PortalAdmissionPolicy.BlockedMetres) approachProgressAt = now;
            input.DistanceToStaging = d;
            input.SinceApproachProgress = now - approachProgressAt;
            input.ArriveMetres = arriveMetres;
            float arrive = arriveMetres > 0f ? arriveMetres : AgentStateMachine.ApproachArriveMetres;
            if (d <= arrive && !detourAfterApproach && EdgeId >= 0)
            {
                AdmissionResult crossing = PortalAdmission.RequestCrossing(EdgeId, Id, edgeClass, FollowSpacing, float.PositiveInfinity, now, out queueIndex);
                input.CrossingDenied = crossing != AdmissionResult.Granted;
            }
            else if (EdgeId >= 0) PortalAdmission.RequestEntry(EdgeId, Id, now, out queueIndex); // stay in line
            if (to.sqrMagnitude > 1e-4f) { MotionDriver.Move(lease, to); MotionDriver.Face(lease, to); }
        }
    }
}
