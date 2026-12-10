#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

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
    /// RC169g: the walks to the wait spot and back to the staging point follow NavMesh corners (<see cref="NavRoute"/>),
    /// never one straight line, and the wait spot comes from the bot's own arrival route first (raid 20261113-163008,
    /// #153: all 4 queued bots stalled behind a wall 1.5 m from the staging point).
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        internal const float AdmissionCheckMetres = 4f;
        internal const float PortalHoldAfterCrossingSeconds = 6f;
        internal const float StagingBlockMetres = 0.8f;
        internal const float LegacyOccupantMetres = 1.2f;   // RC172b
        // RC172b3: WaitInPlaceMetres moved to WaitSpotPolicy
        private const float WaitMoveStallSeconds = 1.5f;

        // the line
        private int portalEdge = -1;
        private int portalLine = -1;   // RC172c5: the admission line (PrivateLinkPublisher.AdmissionLine: same-place links share one)
        private Vector3 portalStaging, portalSettle;
        private float portalLeaveBy = float.MaxValue;
        private int queueIndex;

        // queue
        private float queueEnteredAt, queueProgressAt;
        private int queueBestIndex, queueEntryIndex;
        private float queueCrossingWait, queueTickAt = -1f;   // RC173m: this wait's seconds behind a crossing bot
        private int spotIndex = -1;
        private Vector3? waitSpot;
        private bool waitArrived;
        private float waitBest, waitProgressAt, nextStopAt;

        // approach
        private Vector3? approachVia;
        private bool approachEndsAtVia;   // RC172b3: a Vault / Climb's run-in point: the approach ends there (Execute runs in)
        private float arriveMetres, approachBest, approachProgressAt;
        private float approachBestStraight;   // RC173x rule 1: the straight-distance best (ApproachProgressPolicy)

        // RC250: the staging point occupied by a body standing still (StagingOccupiedPolicy)
        private float occupiedSeconds, occupiedTickAt = -1f;
        private bool occupiedNoted;
        private Vector3? occupierAt;

        // RC169g: the route off the lane (to the wait spot, to the staging point / restage point)
        private readonly NavRoute offLane = new NavRoute();
        private static readonly NavMeshPath RoutePath = new NavMeshPath();
        private string waitSource;

        /// <summary>Tracking near the staging point: join the line; at the takeover ask for the crossing.</summary>
        private void AdmitTracking(ref AgentStateMachine.Input input, float now, bool takeover)
        {
            // RC169c: only from the entry level (raid 20261113-110528: a bot below a drop joined its line first)
            if (!takeover && (Planar(Bot.Position, staging) > AdmissionCheckMetres || Math.Abs(Bot.Position.y - staging.y) > WalkPolicy.StagingMatchVertical)) return;
            JoinPortal();
            AdmissionResult entry = PortalAdmission.RequestEntry(Line, Id, now, ToStaging(), out queueIndex);
            input.EntryDenied = entry != AdmissionResult.Granted;
            if (input.EntryDenied || !takeover) return;
            if (HoldAtEntry(out int ahead)) { PortalAdmission.MarkHeld(Line, now); input.CrossingDenied = true; return; }   // RC173n rule 3, RC173o rule 2, RC173r rule 2
            AdmissionResult crossing = PortalAdmission.RequestCrossing(Line, Id, edgeClass, FollowSpacing, FollowAlong, StagingBlocked(), now, ToStaging(), out queueIndex);
            input.CrossingDenied = crossing != AdmissionResult.Granted;
        }

        /// <summary>
        /// RC173i: a chain step's entry - the same two requests as at a takeover (the line, then the crossing). False: the
        /// link is someone else's now (<paramref name="denied"/>: entry / crossing), the step waits in the queue.
        /// </summary>
        private bool ChainAdmitted(float now, out string denied)
        {
            JoinPortal();
            AdmissionResult entry = PortalAdmission.RequestEntry(Line, Id, now, ToStaging(), out queueIndex);
            // RC173n rule 3: the step's exit is in a Jump run-up another bot holds - the step waits in the queue
            if (entry == AdmissionResult.Granted && HoldAtEntry(out int ahead)) { PortalAdmission.MarkHeld(Line, now); denied = exitHeldFor == EdgeId ? "exitOccupied" : "runUpAhead"; return false; }   // RC173o rule 2, RC173r rule 2
            AdmissionResult crossing = entry == AdmissionResult.Granted
                ? PortalAdmission.RequestCrossing(Line, Id, edgeClass, FollowSpacing, FollowAlong, StagingBlocked(), now, ToStaging(), out queueIndex)
                : entry;
            denied = PortalAdmissionPolicy.ChainDenied(entry == AdmissionResult.Granted, crossing == AdmissionResult.Granted);
            return denied == null;
        }

        private bool FollowSpacing => RunUpPolicy.FollowSpacing(edgeClass == EdgeClass.Walk, edgeClass == EdgeClass.Walk && ExitInRunUp());   // RC173n rule 3

        // ---------------- RC173n: run-up clearance (RunUpPolicy) ----------------

        private readonly V3[] runUpLane = new V3[3];   // this Jump's run-up zone (takeoff, settle, (back, 0, 0))
        private int runUpFor = int.MinValue, exitRunUpFor = int.MinValue, runUpHoldFor = -1;
        private bool hasRunUp, holderRunningIn, leavingRunUp;
        private readonly List<TraversalEdge> exitRunUpLinks = new List<TraversalEdge>();
        private static readonly List<KeyValuePair<float, TraversalEdge>> AheadLinks = new List<KeyValuePair<float, TraversalEdge>>();

        private static V3 TakeoffOf(TraversalEdge e) => e.Jump != null && !float.IsNaN(e.Jump.RawStart.X) ? e.Jump.RawStart : e.Entry;

        /// <summary>Rule 1: this link's own run-up zone (a Jump only), found once per link.</summary>
        private bool OwnRunUpLane()
        {
            if (runUpFor == EdgeId) return hasRunUp;
            runUpFor = EdgeId;
            hasRunUp = edgeClass == EdgeClass.Jump && edge != null;
            if (hasRunUp)
            {
                runUpLane[0] = TakeoffOf(edge); runUpLane[1] = edge.SettleOut;
                runUpLane[2] = new V3(RunUpPolicy.JumpZoneBack(edge.Jump == null || edge.Jump.Sprint), 0f, 0f);
            }
            return hasRunUp;
        }

        /// <summary>Rule 3: the Jump links whose run-up zone this link's exit lies in (found once per link).</summary>
        private bool ExitInRunUp()
        {
            if (exitRunUpFor == EdgeId) return exitRunUpLinks.Count > 0;
            exitRunUpFor = EdgeId;
            exitRunUpLinks.Clear();
            if (edge == null || edgeClass == EdgeClass.Jump) return false;
            try
            {
                PrivateLinkPublisher.Nearest(settle, LinkRules.ClassMask(EdgeClass.Jump), 4, AheadLinks);
                foreach (var kv in AheadLinks)
                {
                    TraversalEdge m = kv.Value;
                    if (m == null || m.Id == EdgeId || kv.Key > RunUpPolicy.AheadSearchMetres) continue;
                    if (RunUpPolicy.InZone(K(settle), TakeoffOf(m), m.SettleOut, RunUpPolicy.JumpZoneBack(m.Jump == null || m.Jump.Sprint))) exitRunUpLinks.Add(m);
                }
            }
            catch { exitRunUpLinks.Clear(); }
            return exitRunUpLinks.Count > 0;
        }

        /// <summary>RC173s: Core v2 bots other than <paramref name="except"/> that hold this line for this very link (a Jump, not its stand-in).</summary>
        private static int HoldersOn(int line, int edgeId, string except)
        {
            int n = 0;
            foreach (TraversalAgent o in AgentHost.AllAgents)
                if (o != null && o.EdgeId == edgeId && o.Id != except && PortalAdmission.Holds(line, o.Id)) n++;
            return n;
        }

        /// <summary>Rule 3: a Jump whose run-up this link's exit lies in holds another bot in its line now.</summary>
        private bool RunUpAhead(out int aheadEdge)
        {
            aheadEdge = -1;
            if (!ExitInRunUp()) return false;
            foreach (TraversalEdge m in exitRunUpLinks)
            {
                int line = PrivateLinkPublisher.AdmissionLine(m);
                if (line < 0) line = m.Id;
                // RC173s: only bots on the Jump itself run up (a line shared with its stand-in also holds the bots vaulting beside it)
                int others = HoldersOn(line, m.Id, Id);
                int all = PortalAdmission.HolderCount(line) - (PortalAdmission.Holds(line, Id) ? 1 : 0);
                if (others == 0 && all > 0 && line != Line) AgentHost.StandInHoldsSkipped++;
                if (RunUpPolicy.HoldForRunUpAhead(line == Line, others, true)) { aheadEdge = m.Id; return true; }
            }
            return false;
        }

        /// <summary>
        /// RC173n rule 3 and RC173r rule 2: hold this link at its entry - its exit lies in a Jump run-up another bot holds, or a
        /// teammate waits on its exit (WalkThrough #1000030 -> DropDown #1000031: Chris walked the ramp onto Leon).
        /// </summary>
        private bool HoldAtEntry(out int aheadEdge)
        {
            if (RunUpAhead(out aheadEdge)) { NoteRunUpHold(aheadEdge); return true; }
            if (!ExitOccupied(out aheadEdge, out string waiter)) return false;
            if (exitHeldFor != EdgeId)
            {
                exitHeldFor = EdgeId;
                AgentHost.ExitHolds++;
                V2Log.Event("v2.agent.exitHold", Bot, new { edgeId = EdgeId, kind = edge?.Kind.ToString(), waiterEdge = aheadEdge, waiter, distanceToStaging = Math.Round(ToStaging(), 2) });
            }
            return true;
        }

        private int exitHeldFor = -1;   // RC173r: the link whose exit hold was counted

        /// <summary>RC173r rule 2: another Core v2 bot waits in another line on this link's exit (not a reverse link).</summary>
        private bool ExitOccupied(out int waiterEdge, out string waiter)
        {
            waiterEdge = -1; waiter = null;
            if (EdgeId < 0 || edge == null || AgentHost.Count < 2) return false;
            int line = Line;
            foreach (TraversalAgent o in AgentHost.AllAgents)
            {
                if (o == null || ReferenceEquals(o, this) || o.EdgeId < 0 || o.Bot == null || o.State != AgentState.Queue) continue;
                if (!BotMoverAdapter.TryPosition(o.Bot, out Vector3 p)) continue;
                if (EntryWayPolicy.ExitOccupied(true, o.Line == line, Planar(p, settle), p.y - settle.y, Planar(o.settle, staging)))
                {
                    waiterEdge = o.EdgeId; waiter = o.Id;
                    return true;
                }
            }
            return false;
        }

        private void NoteRunUpHold(int aheadEdge)
        {
            if (runUpHoldFor == EdgeId) return;
            runUpHoldFor = EdgeId;
            AgentHost.RunUpHolds++;
            V2Log.Event("v2.agent.runUpHold", Bot, new { edgeId = EdgeId, kind = edge?.Kind.ToString(), ahead = aheadEdge, distanceToStaging = Math.Round(ToStaging(), 2) });
        }

        /// <summary>Rule 2: the lane a wait spot must stay out of - another link's lead-in, or past this Jump's run-up when not next.</summary>
        private V3[] WaitAvoid()
        {
            if (inOtherLane && !inOwnLeadIn) return avoidLane;
            if (OwnRunUpLane() && (queueIndex >= 1 || holderRunningIn)) return runUpLane;
            return inOtherLane ? avoidLane : null;
        }

        private V3[] RetreatLane() => WaitAvoid() ?? (OwnRunUpLane() ? runUpLane : avoidLane);

        /// <summary>RC172c3: a Vault's next follower may cross once the one crossing is over the obstacle.</summary>
        private float FollowAlong => PortalAdmissionPolicy.FollowAlong(edgeClass, edge?.Vault != null && edge.Vault.Climb);

        /// <summary>RC172b3: the body's planar distance to the staging point for the line (PortalAdmissionPolicy.Ahead: closer first).</summary>
        private float ToStaging() => BotMoverAdapter.TryPosition(Bot, out Vector3 p) ? Planar(p, staging) : float.NaN;

        /// <summary>
        /// RC172c5: the line this bot asks in for its current link (the shared line of a same-place link), found once per
        /// link - also after a stale holder was dropped from the line, the bot comes back to the shared line.
        /// </summary>
        private int Line
        {
            get
            {
                if (lineFor != EdgeId)
                {
                    lineFor = EdgeId;
                    int found = PrivateLinkPublisher.AdmissionLine(edge);
                    lineId = found >= 0 ? found : EdgeId;
                }
                return lineId;
            }
        }
        private int lineFor = int.MinValue, lineId = -1;

        private void JoinPortal()
        {
            if (portalEdge == EdgeId) return;
            int line = Line;                                                    // RC172c5
            if (line != EdgeId) AgentHost.SharedLineJoins++;
            if (portalEdge >= 0 && portalLine != line) PortalAdmission.Leave(portalLine, Id, "otherLink");   // RC172c5: the same line keeps its place
            portalEdge = EdgeId; portalLine = line; portalStaging = staging; portalSettle = settle; portalLeaveBy = float.MaxValue;
        }

        private void LeavePortal(string reason)
        {
            if (portalEdge < 0) return;
            PortalAdmission.Leave(portalLine, Id, reason);
            portalEdge = -1;
        }

        /// <summary>Report where the body is to the line it holds; leave once it is clear or held too long.</summary>
        private void TickPortal(float now)
        {
            if (portalEdge < 0) return;
            if (!PortalAdmission.Holds(portalLine, Id)) { portalEdge = -1; return; }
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
            PortalAdmission.ReportZone(portalLine, Id, zone, PortalAdmissionPolicy.ClearancePast(inside, past), along, now);
            if (!PortalAdmission.Holds(portalLine, Id))
            {
                AgentHost.LinesCleared++;
                portalEdge = -1;
            }
        }

        private static V3 K(Vector3 v) => new V3(v.x, v.y, v.z);

        /// <summary>A non-holder body standing on the staging point blocks the first in line (RC163: wait, not fail).</summary>
        private float StagingBlocked()
        {
            // RC172b: in a mixed raid a legacy follower crossing this passage held it like a body at the staging point;
            // RC191: the legacy core no longer runs, so no raid is mixed (AgentHost.LegacyOccupied stays 0)
            // RC173r rule 1 (DropDown #1000031): a body behind this bot along the link's direction does not block it
            float ahead = AgentHost.BodyOnWay(Bot, staging, StagingBlockMetres, settle - staging, out _, out bool behind);
            if (behind && ahead > StagingBlockMetres && behindNotedFor != EdgeId)
            {
                behindNotedFor = EdgeId;
                AgentHost.BehindBodiesIgnored++;
                V2Log.Event("v2.agent.behindIgnored", Bot, new { edgeId = EdgeId, kind = edge?.Kind.ToString(), index = queueIndex, distanceToStaging = Math.Round(ToStaging(), 2) });
            }
            return ahead <= StagingBlockMetres ? 0f : float.PositiveInfinity;
        }

        // ---------------- Queue ----------------

        private void EnterQueue(string reason, float now)
        {
            if (!EnsureLease(now)) return;
            JoinPortal();
            // RC173o rule 1 (Climb #1000041 / #1000046): a bot back in line holds no crossing - the first in line no longer waits for it
            bool returned = PortalAdmission.ReturnGrant(Line, Id);
            queueEnteredAt = now; queueProgressAt = now; queueBestIndex = queueIndex; queueEntryIndex = queueIndex;
            queueCrossingWait = 0f; queueTickAt = -1f;   // RC173m
            ResetOccupied();   // RC250
            lineMovingNoted = false;   // RC173o
            bodyBlockedSince = -1f;   // RC173q
            if (returned) AgentHost.QueueGrantsReturned++;
            spotIndex = -1; waitSpot = null; waitArrived = false; nextStopAt = 0f;
            movedUp = false;   // RC197
            AgentHost.Queued++;
            V2Log.Event("v2.agent.queue", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), reason, index = queueIndex,
                line = Line, holders = PortalAdmission.HolderCount(Line), distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2),
                grantReturned = returned   // RC173o
            });
            Enter(AgentState.Queue, now, Planar(Bot.Position, staging));
        }

        private bool lineMovingNoted;   // RC173o: counted once per wait

        private void ResetOccupied() { occupiedSeconds = 0f; occupiedTickAt = -1f; occupiedNoted = false; occupierAt = null; }

        /// <summary>
        /// RC250: a body standing still within StagingOccupiedPolicy.Metres of the staging point, not behind this bot along the
        /// link, occupies it: the input says so (a wait, never a failure), the first time is logged, and a teammate standing
        /// there is reported for a step aside (MakeWay).
        /// </summary>
        private bool TickOccupied(ref AgentStateMachine.Input input, float now)
        {
            // only a trail step (a teammate on the player's way): a bot's own fight route keeps its approach limits (a body there may be an enemy)
            if (!Planned) return false;
            float d = AgentHost.StillBodyOnWay(Bot, staging, StagingOccupiedPolicy.Metres, settle - staging, out string by, out float speed, out Vector3 at);
            bool occupied = StagingOccupiedPolicy.Occupied(d, speed);
            if (occupied && occupiedTickAt >= 0f && now > occupiedTickAt) occupiedSeconds += Math.Min(0.5f, now - occupiedTickAt);
            occupiedTickAt = now;
            input.StagingOccupied = occupied;
            input.OccupiedSeconds = occupiedSeconds;
            if (!occupied) { occupierAt = null; return false; }
            occupierAt = at;
            if (!occupiedNoted)
            {
                occupiedNoted = true;
                AgentHost.StagingOccupiedWaits++;
                V2Log.Event("v2.agent.stagingOccupied", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), state = State.ToString(), planned = Planned, by = AgentHost.NicknameOf(by),
                    bodyMetres = Math.Round(d, 2), distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2)
                });
            }
            global::BotTraversal.CoreV2.Crowd.MakeWay.Note(by, Bot, EdgeId, edge?.Kind.ToString(), staging, settle, occupiedSeconds, now);
            return true;
        }
        private float bodyBlockedSince = -1f;   // RC173q
        private int behindNotedFor = -1;   // RC173r: the link whose behind-body crossing was counted

        /// <summary>RC173q: seconds since this bot's line last moved while it waits (NaN: not waiting in a line).</summary>
        internal float SinceLineMoved(float now) => State == AgentState.Queue ? now - queueProgressAt : float.NaN;

        /// <summary>
        /// RC173q rule 1 (Vault #1000006, DropDown #1000033): first in line and body-blocked at the staging point by a teammate
        /// waiting behind in the same line (a chain step's staging point can lie on the other's wait spot): that body goes first.
        /// </summary>
        private bool TryGiveTurn(float now)
        {
            if (bodyBlockedSince < 0f) bodyBlockedSince = now;
            AgentHost.BodyOnWay(Bot, staging, StagingBlockMetres, settle - staging, out string blocker, out _);   // RC173r rule 1: never a body behind
            bool waits = PortalAdmission.WaitsInLine(Line, blocker);
            if (!QueueTurnPolicy.GivesTurn(true, waits, PortalAdmission.TurnGivenBy(Line, blocker, Id), now - bodyBlockedSince)) return false;
            if (!PortalAdmission.GiveTurn(Line, Id, blocker)) return false;
            bodyBlockedSince = -1f;
            AgentHost.QueueTurnsGiven++;
            V2Log.Event("v2.agent.queueTurn", Bot, new
            {
                edgeId = EdgeId, kind = edge?.Kind.ToString(), line = Line, to = blocker, index = queueIndex,
                distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2)
            });
            return true;
        }

        private void TickQueue(ref AgentStateMachine.Input input, float now)
        {
            input.HasCrossing = EdgeId >= 0 && EdgeLive() && !FinishOnly;   // RC172a: or the trail's current step
            if (!input.HasCrossing) return;
            // RC169b: a new destination whose route no longer runs over this link ends the wait (not during a step).
            input.PathChanged = !ticket.Valid && !detourAfterApproach && RouteLeftLink();
            if (input.PathChanged) return;
            // RC169b: the hard limit grows with the place in line at entry (the fourth waits for three crossings).
            input.QueueExtraSeconds = AgentStateMachine.QueueExtraFor(queueEntryIndex);
            AdmissionResult entry = PortalAdmission.RequestEntry(Line, Id, now, ToStaging(), out queueIndex);
            if (queueIndex < queueBestIndex) { queueBestIndex = queueIndex; queueProgressAt = now; }
            input.EntryDenied = entry != AdmissionResult.Granted;
            if (!input.EntryDenied)
            {
                bool runUpAhead = HoldAtEntry(out int ahead);   // RC173n rule 3 / RC173r rule 2: the exit is in a held Jump run-up or a teammate waits on it - wait here
                if (runUpAhead) PortalAdmission.MarkHeld(Line, now);   // RC173o rule 2: the line behind sees it
                AdmissionResult crossing = runUpAhead ? AdmissionResult.WaitForExitClear
                    : PortalAdmission.RequestCrossing(Line, Id, edgeClass, FollowSpacing, FollowAlong, StagingBlocked(), now, ToStaging(), out queueIndex);
                input.CrossingDenied = crossing != AdmissionResult.Granted;
                if (crossing == AdmissionResult.WaitBodyBlocked) { if (TryGiveTurn(now)) queueProgressAt = now; }   // RC173q rule 1
                else bodyBlockedSince = -1f;
                if (crossing == AdmissionResult.WaitForExitClear)
                {
                    queueProgressAt = now;   // the line moves: someone is crossing
                    if (queueTickAt >= 0f && now > queueTickAt) { float dt = Math.Min(0.5f, now - queueTickAt); queueCrossingWait += dt; AgentHost.QueueCrossingWaitSeconds += dt; }   // RC173m
                }
            }
            else if (QueueGrantPolicy.LineMoving(PortalAdmission.CrossingHolder(Line, Id) != null, PortalAdmission.SinceHeld(Line, now)))
            {
                // RC173o rule 2 (#1000065): behind others, the line moves while another bot crosses or the head is held for a run-up
                queueProgressAt = now;
                if (!lineMovingNoted) { lineMovingNoted = true; AgentHost.QueueLineMoving++; }
                if (queueTickAt >= 0f && now > queueTickAt) { float dt = Math.Min(0.5f, now - queueTickAt); queueCrossingWait += dt; AgentHost.QueueCrossingWaitSeconds += dt; }
            }
            if (!input.EntryDenied && TickOccupied(ref input, now)) queueProgressAt = now;   // RC250: first in line, the staging point occupied: a wait
            input.SinceQueueProgress = now - queueProgressAt;
            input.QueueCrossingWaitSeconds = queueCrossingWait;   // RC173m
            queueTickAt = now;
            if (input.EntryDenied || input.CrossingDenied) MoveToWaitSpot(now);
        }

        // RC173: the waiter is in the lead-in lane of another link of its line that another bot is crossing
        private bool inOtherLane;
        private bool inOwnLeadIn;     // RC173i: ... of its own link, while the holder still runs in
        private readonly V3[] avoidLane = new V3[3];   // RC173i: that lane for the wait-spot planner (staging, settle, (back, 0, 0))

        private bool InOtherCrossingLane(Vector3 p)
        {
            inOwnLeadIn = false;
            holderRunningIn = false;   // RC173n
            holderSameLink = false; holderAlongNow = float.NaN;   // RC197
            string other = PortalAdmission.CrossingHolder(Line, Id);
            if (other == null || !AgentHost.CrossingLane(other, out Vector3 s, out Vector3 e, out EdgeClass cls, out Vector3 holder)) return false;
            // RC173i: the same link counts too while the holder has not passed its staging point; the back length follows
            // the holder's class (a Jump runs up from the rolling hand-over point)
            bool sameLink = Planar(s, staging) < 0.05f && Planar(e, settle) < 0.05f;
            float holderAlong = WaitSpotPolicy.Along(K(holder), K(s), K(e));
            holderSameLink = sameLink; holderAlongNow = holderAlong; holderClassNow = cls;   // RC197: for the move-up
            if (!WaitSpotPolicy.LeadInMatters(sameLink, holderAlong)) { behindHolder = false; return false; }
            holderRunningIn = true;   // RC173n: another bot of the line runs in (or runs up) now
            float back = WaitSpotPolicy.LeadInBackFor(cls);
            avoidLane[0] = K(s); avoidLane[1] = K(e); avoidLane[2] = new V3(back, 0f, 0f);
            bool inside = WaitSpotPolicy.InLeadInLane(K(p), K(s), K(e), back);
            // RC173y rule 1: behind a Walk / Drop holder the waiter is not in its way (no step back out of the lane)
            bool behind = inside && !WaitSpotPolicy.LeadInMatters(sameLink, holderAlong, WaitSpotPolicy.Along(K(p), K(s), K(e)), cls);
            if (behind && !behindHolder) AgentHost.WaitsBehindHolder++;
            behindHolder = behind;
            if (behind) return false;
            inOwnLeadIn = inside && sameLink;
            return inside;
        }

        private bool behindHolder;   // RC173y rule 1: counted once per stretch

        // RC197: the holder of this line as InOtherCrossingLane saw it this tick, and whether this stretch in line moved up already
        private bool holderSameLink, movedUp;
        private float holderAlongNow = float.NaN;
        private EdgeClass holderClassNow;

        /// <summary>
        /// RC197 (WaitSpotPolicy.MoveUp): the first in line walks up to the spot before the staging point while the teammate
        /// crossing the same Walk / Drop is clear of it - once per stretch in line, never into a lane it must stay out of.
        /// </summary>
        private void TryMoveUp(Vector3 p, float now)
        {
            if (movedUp || inOtherLane || leavingRunUp) return;
            float mine = Planar(p, staging);
            // RC198: every teammate holding the crossing (WaitSpotPolicy.AheadAlong), a short corridor's end enough
            float corridor = Planar(staging, settle);
            bool sameLink = AheadOnThisLink(corridor, out EdgeClass aheadClass, out float aheadAlong);
            holderAlongNow = aheadAlong; holderClassNow = aheadClass;
            if (!WaitSpotPolicy.MoveUp(queueIndex, sameLink, aheadClass, aheadAlong, corridor, WaitSpotPolicy.Along(K(p), K(staging), K(settle)), mine)) return;
            movedUp = true;
            if (WaitSpotPlanner.TryMoveUp(staging, settle, out Vector3 up, out string refused) && Planar(up, staging) < mine - WaitSpotPolicy.MoveUpGainMetres)
            {
                waitSpot = up; waitArrived = false; waitSource = "moveUp";
                PlanRoute(p, up);
                waitBest = RouteLeft(p, up); waitProgressAt = now;
                AgentHost.MoveUps++;
                V2Log.Event("v2.agent.moveUp", Bot, new
                {
                    edgeId = EdgeId, cls = edgeClass.ToString(), from = Math.Round(mine, 2), spot = V(up), toStaging = Math.Round(Planar(up, staging), 2),
                    holderAlong = Math.Round(holderAlongNow, 2), holderClass = holderClassNow.ToString()
                });
            }
            else
            {
                AgentHost.MoveUpsRefused++;
                V2Log.Event("v2.agent.moveUp", Bot, new { edgeId = EdgeId, cls = edgeClass.ToString(), from = Math.Round(mine, 2), refused = refused ?? "noGain" });
            }
        }

        private static readonly List<string> AheadIds = new List<string>(4);
        private static readonly List<bool> AheadExit = new List<bool>(4), AheadPending = new List<bool>(4);
        private static readonly List<float> AheadAlongs = new List<float>(4);

        /// <summary>
        /// RC198: the teammates holding this line's crossing are all on this link (an exit holder counts as on it), with the
        /// class of the one crossing and the least progress of them (WaitSpotPolicy.AheadAlong; NaN = not now).
        /// </summary>
        private bool AheadOnThisLink(float corridor, out EdgeClass cls, out float along)
        {
            cls = edgeClass; along = float.NaN;
            PortalAdmission.OtherHolders(Line, Id, AheadIds, AheadExit, AheadPending);
            if (AheadIds.Count == 0) return false;
            AheadAlongs.Clear();
            for (int i = 0; i < AheadIds.Count; i++)
            {
                float a = float.NaN;
                if (!AheadExit[i] && AgentHost.CrossingLane(AheadIds[i], out Vector3 s, out Vector3 e, out EdgeClass c, out Vector3 body))
                {
                    if (Planar(s, staging) >= 0.05f || Planar(e, settle) >= 0.05f) return false;   // another link of a shared line
                    if (!WaitSpotPolicy.HolderOnlyForward(c)) cls = c;
                    a = WaitSpotPolicy.Along(K(body), K(s), K(e));
                }
                AheadAlongs.Add(a);
            }
            along = WaitSpotPolicy.AheadAlong(AheadExit, AheadPending, AheadAlongs, corridor);
            return true;
        }

        /// <summary>Walk to this bot's wait spot (forward only - never back and forth) and stop there.</summary>
        private void MoveToWaitSpot(float now)
        {
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return;
            // RC173: re-checked every tick - never in the lead-in lane of another link of this line that a bot is crossing now
            bool otherLane = InOtherCrossingLane(p);
            if (otherLane != inOtherLane)
            {
                inOtherLane = otherLane;
                if (otherLane) { spotIndex = int.MinValue; if (inOwnLeadIn) AgentHost.WaitsOutOfOwnLeadIn++; else AgentHost.WaitsOutOfOtherLane++; }   // plan the wait again, out of that lane
            }
            // RC173n rule 2: never in this Jump's own run-up zone unless it goes next and nobody runs in
            bool leaveRunUp = OwnRunUpLane() && !RunUpPolicy.MayWaitHere(RunUpPolicy.InZone(K(p), runUpLane[0], runUpLane[1], runUpLane[2].X), queueIndex, holderRunningIn);
            if (leaveRunUp != leavingRunUp)
            {
                leavingRunUp = leaveRunUp;
                if (leaveRunUp) { spotIndex = int.MinValue; AgentHost.RunUpWaitsOut++; }
            }
            if (queueIndex != spotIndex)
            {
                spotIndex = queueIndex;
                float mine = Planar(p, staging);
                // RC172c5: never in its own link's run-in (the crossing bot runs in there)
                bool ownRunIn = WaitSpotPolicy.InOwnRunIn(K(p), K(staging), K(settle));
                if (ownRunIn) AgentHost.WaitsOutOfRunIn++;
                ownRunIn |= inOtherLane;   // RC173: nor in another crossing link's lead-in lane
                ownRunIn |= leavingRunUp;  // RC173n: nor in this Jump's run-up when not next
                // RC172b3: WaitSpotPolicy.WaitInPlace - the first in line waits where it is (lanes too), a later one when it is clear
                if (WaitSpotPolicy.WaitInPlace(queueIndex, mine, queueIndex > 0 && WaitSpotPlanner.IsInsideAnyPortalLane(p), ownRunIn))
                {
                    if (!waitArrived || waitSpot.HasValue) AgentHost.WaitsInPlace++;
                    waitSpot = null; waitArrived = true;        // already where it may wait: no walk back
                    V2Log.Event("v2.agent.waitSpot", Bot, new { edgeId = EdgeId, index = queueIndex, inPlace = true, distanceToStaging = Math.Round(mine, 2) });
                }
                else if (WaitSpotPlanner.TryGetWaitSpot(edge, queueIndex, ArrivalRoute(), WaitAvoid(), out Vector3 spot, out string source, out string refused))   // RC173i: out of that lane; RC173n: past the run-up
                {
                    if (!waitSpot.HasValue && !waitArrived || ownRunIn || Planar(spot, staging) < mine - 0.3f)   // RC172c5: out of the run-in
                    {
                        waitSpot = spot; waitArrived = false; waitSource = source;
                        PlanRoute(p, spot);                                     // RC169g: along the NavMesh, not one straight line
                        waitBest = RouteLeft(p, spot); waitProgressAt = now;
                        V2Log.Event("v2.agent.waitSpot", Bot, new
                        {
                            edgeId = EdgeId, index = queueIndex, spot = V(spot), distance = Math.Round(Planar(p, spot), 2),
                            source, refused, route = RouteInfo(p), ownRunIn, ownLeadIn = inOwnLeadIn   // RC172c5, RC173i
                        });
                    }
                }
                else if ((leavingRunUp || inOtherLane) && WaitSpotPlanner.TryRetreat(p, RetreatLane(), out Vector3 back, out string retreatRefused))
                {
                    // RC173n rule 2: no spot past the lane - step back or aside out of it, never wait in it
                    waitSpot = back; waitArrived = false; waitSource = "retreat";
                    PlanRoute(p, back);
                    waitBest = RouteLeft(p, back); waitProgressAt = now;
                    AgentHost.RunUpRetreats++;
                    V2Log.Event("v2.agent.waitSpot", Bot, new
                    {
                        edgeId = EdgeId, index = queueIndex, spot = V(back), distance = Math.Round(Planar(p, back), 2), source = "retreat",
                        refused, route = RouteInfo(p), runUp = leavingRunUp, otherLane = inOtherLane
                    });
                }
                else
                {
                    if (!waitSpot.HasValue) waitArrived = true; // no good spot: wait where the bot is
                    V2Log.Event("v2.agent.waitSpot", Bot, new { edgeId = EdgeId, index = queueIndex, refused });
                }
            }
            TryMoveUp(p, now);   // RC197
            if (waitSpot.HasValue && !waitArrived)
            {
                float d = Planar(p, waitSpot.Value);
                float left = RouteLeft(p, waitSpot.Value);                     // RC169g: progress along the route
                if (left < waitBest - 0.2f) { waitBest = left; waitProgressAt = now; }
                if (d <= WaitSpotPolicy.ArriveMetres || now - waitProgressAt > WaitMoveStallSeconds) waitArrived = true;
                else
                {
                    Vector3 to = RouteTarget(p, waitSpot.Value) - p;
                    WalkTheApproach(to, left, false);                           // RC172c4: no sprint past the wait spot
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
                // RC173: a waiting body does not keep sprinting (raid 20261118-184301: Ghost drifted into Jump #20's run-up)
                if (MotionDriver.ReleaseSprint(lease)) AgentHost.WaitSprintReleases++;
                // RC172c4: close to the staging point the waiting bot looks along the link (it runs in from here)
                Vector3 look = staging - p;
                if (FacingPolicy.WaitFacesLink(Planar(p, staging))) { Vector3 along = settle - staging; along.y = 0f; if (along.sqrMagnitude > 1e-4f) look = along; }
                if (look.sqrMagnitude > 1e-4f) MotionDriver.Face(lease, look);
            }
        }

        // ---------------- Approach ----------------

        /// <summary>Walk to the staging point (through <paramref name="via"/> first, e.g. 1 m behind it for a restage).</summary>
        private void EnterApproach(float now, Vector3? via, float arrive)
        {
            approachVia = via;
            approachEndsAtVia = false;   // RC172b3: set by the caller for a run-in point
            approachFacedLink = false;   // RC172c2
            approachSprintReleases = 0;   // RC172c4
            startedInside = false;   // RC173j
            aheadAtLipNoted = dropStillNoted = false;   // RC232
            insideOffLineNoted = false;   // RC199
            if (State != AgentState.Queue) ResetOccupied();   // RC250: from the line the wait goes on
            arriveMetres = arrive;
            Vector3 p = BotMoverAdapter.TryPosition(Bot, out Vector3 body) ? body : staging;
            PlanRoute(p, via ?? staging);                                       // RC169g
            approachBest = ApproachLeft(p);
            approachBestStraight = ApproachDistance(p);   // RC173x rule 1
            approachProgressAt = now;
            JoinPortal();
            Enter(AgentState.Approach, now, approachBest);
        }

        private float ApproachDistance(Vector3 p)
            => approachVia.HasValue ? Planar(p, approachVia.Value) + (approachEndsAtVia ? 0f : Planar(approachVia.Value, staging)) : Planar(p, staging);

        /// <summary>RC169g: metres left along the route (then via to staging): the Approach progress measure.</summary>
        private float ApproachLeft(Vector3 p)
            => RouteLeft(p, approachVia ?? staging) + (approachVia.HasValue && !approachEndsAtVia ? Planar(approachVia.Value, staging) : 0f);

        private void TickApproach(ref AgentStateMachine.Input input, float now)
        {
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 p)) return;
            // RC169b: an admitted approach (no recovery step) ends when the new route no longer runs over the link.
            if (!ticket.Valid && !detourAfterApproach && EdgeId >= 0 && RouteLeftLink()) { input.PathChanged = true; return; }
            if (approachVia.HasValue && !approachEndsAtVia && Planar(p, approachVia.Value) <= AgentStateMachine.ApproachArriveMetres)
            {
                approachVia = null;
                PlanRoute(p, staging);                                          // RC169g
                approachBest = ApproachLeft(p);
                approachBestStraight = ApproachDistance(p);                     // RC173x rule 1
                approachProgressAt = now;
            }
            float d = ApproachDistance(p);                                      // straight: the arrival test
            float left = ApproachLeft(p);                                       // RC169g: along the route: the progress test
            // RC173x rule 1: a new best of either measure is progress (a corner overshot by the sprint stop is not a stall)
            var gain = ApproachProgressPolicy.Step(ref approachBest, left, ref approachBestStraight, d);
            if (gain != ApproachProgressPolicy.Gain.None) approachProgressAt = now;
            if (ApproachProgressPolicy.StraightOnly(gain)) AgentHost.ApproachStraightProgress++;
            Vector3 target = RouteTarget(p, approachVia ?? staging);
            Vector3 to = target - p;
            // RC163: a body in the way is a wait, not a failure (the Approach budget still bounds it).
            if (AgentHost.BodyAhead(Bot, p, to, PortalAdmissionPolicy.BlockedMetres) <= PortalAdmissionPolicy.BlockedMetres) approachProgressAt = now;
            // RC250: a body standing on the staging point: a wait (no stall, the limit grows by the time occupied); stand short of it
            bool occupiedHold = false;
            if (EdgeId >= 0 && !detourAfterApproach && TickOccupied(ref input, now))
            {
                approachProgressAt = now;
                occupiedHold = occupierAt.HasValue && !StagingOccupiedPolicy.WalksOn(true, Planar(p, occupierAt.Value));
            }
            input.DistanceToStaging = d;
            input.SinceApproachProgress = now - approachProgressAt;
            // RC172c6: the grant went to a bot closer to the staging point: stop walking in, wait in line
            if (EdgeId >= 0 && !detourAfterApproach && PortalAdmission.TakeYielded(Line, Id))
            {
                input.GrantYielded = true;
                AgentHost.GrantsYieldedToCloser++;
                V2Log.Event("v2.agent.yield", Bot, new { edgeId = EdgeId, line = Line, distanceToStaging = Math.Round(Planar(p, staging), 2) });
                return;
            }
            input.ArriveMetres = arriveMetres;
            float arrive = arriveMetres > 0f ? arriveMetres : AgentStateMachine.ApproachArriveMetres;
            // RC173j: a waiting body that slid over a Drop's lip is inside the drop: it arrives where it is (DropDown #239)
            bool dropInPlace = false;   // RC232 rule C: the Drop starts where the body stands
            if (edgeClass == EdgeClass.Drop && !detourAfterApproach && EdgeId >= 0 && !approachVia.HasValue && BodyInsideDrop(p))
            {
                dropInPlace = true;
                if (!startedInside) { startedInside = true; AgentHost.DropsStartedInside++; }
                d = 0f;
                input.DistanceToStaging = 0f;
            }
            // RC173s rule 6: a body past the staging point on the Drop's own line, still on top, starts there (DropDown #1000039: three
            // bots slid 0.65 m on while waiting and were walked back 0.25 m before every drop)
            if (edgeClass == EdgeClass.Drop && !detourAfterApproach && EdgeId >= 0 && !approachVia.HasValue && d > arrive && BodyAheadOnDrop(p))
            {
                dropInPlace = true;
                if (!startedInside) { startedInside = true; AgentHost.DropAheadStarts++; }
                d = 0f;
                input.DistanceToStaging = 0f;
            }
            // RC173s rule 5: a body on the jump line between its approach point and the takeoff point runs up from there
            if (edgeClass == EdgeClass.Jump && !detourAfterApproach && EdgeId >= 0 && d > arrive && BodyInJumpRange(p))
            {
                if (!startedInside) { startedInside = true; AgentHost.JumpInPlaceStarts++; }
                d = 0f;
                input.DistanceToStaging = 0f;
            }
            // RC173m: a body already inside the Walk passage starts where it is (WalkThrough #222: walked back to the staging point, stalled)
            if (edgeClass == EdgeClass.Walk && !detourAfterApproach && EdgeId >= 0 && !approachVia.HasValue && BodyInsideWalk(p))
            {
                if (!startedInside) { startedInside = true; AgentHost.WalksStartedInside++; }
                d = 0f;
                input.DistanceToStaging = 0f;
            }
            if (d <= arrive && !detourAfterApproach && EdgeId >= 0)
            {
                if (HoldAtEntry(out int ahead)) { PortalAdmission.MarkHeld(Line, now); input.CrossingDenied = true; }   // RC173n rule 3, RC173o rule 2, RC173r rule 2
                else
                {
                    AdmissionResult crossing = PortalAdmission.RequestCrossing(Line, Id, edgeClass, FollowSpacing, FollowAlong, float.PositiveInfinity, now, ToStaging(), out queueIndex);
                    input.CrossingDenied = crossing != AdmissionResult.Granted;
                }
            }
            else if (EdgeId >= 0) PortalAdmission.RequestEntry(Line, Id, now, ToStaging(), out queueIndex); // stay in line
            if (dropInPlace)
            {
                // RC232 rule C: no step toward the staging point behind it - the body faces the drop and the executor walks it on
                Vector3 drop = settle - staging; drop.y = 0f;
                if (drop.sqrMagnitude > 1e-4f) MotionDriver.Face(lease, drop);
                if (!dropStillNoted) { dropStillNoted = true; AgentHost.DropInPlaceStill++; }
            }
            else if (occupiedHold)
            {
                // RC250: the body on the staging point is near: stand and look along the link until it is free
                MotionDriver.Stop(lease, StopIntent.ArrivedAtWaitSpot);
                Vector3 link = settle - staging; link.y = 0f;
                if (link.sqrMagnitude > 1e-4f) MotionDriver.Face(lease, link);
            }
            else if (to.sqrMagnitude > 1e-4f)
            {
                MotionDriver.Move(lease, to);
                // RC172c2: a short step back to the staging / run-in point, and the last metres, face the link (raid
                // 20261117-231236, car roof: the waiting bot walked 1.3 m back facing away, then turned 179 degrees)
                Vector3 link = settle - staging; link.y = 0f;
                bool facesLink = FacingPolicy.ApproachFacesLink(to.x, to.z, link.x, link.z, left);
                if (facesLink && !approachFacedLink) { approachFacedLink = true; AgentHost.ApproachesFacingLink++; }
                WalkTheApproach(to, left, facesLink);                           // RC172c4
                MotionDriver.Face(lease, facesLink ? link : to);
            }
        }

        /// <summary>
        /// RC173m: WalkPolicy.InsideWalk on the passage (staging, the learned lane, settle), with no wall at chest height between
        /// the body and its nearest lane point (a body beside the passage on the far side of a fence is not inside).
        /// </summary>
        private bool BodyInsideWalk(Vector3 p)
        {
            try
            {
                WalkPolicy.Project(p.x, p.z, staging.x, staging.z, settle.x, settle.z, out float along, out _, out float length);
                if (!(along >= WalkPolicy.InsideWalkMinAlong) || !(along <= length - WalkPolicy.InsideWalkEndMargin)) return false;
                insideLane.Clear();
                insideLane.Add(K(staging));
                if (edge?.Lane != null) insideLane.AddRange(edge.Lane);
                insideLane.Add(K(settle));
                float lane = WalkPolicy.LaneDistance(insideLane, K(p), out V3 q);
                if (!WalkPolicy.InsideWalk(along, length, lane, p.y - q.Y)) return false;
                Vector3 up = Vector3.up * 1.2f, a = p + up, b = new Vector3(q.X, q.Y, q.Z) + up, dir = b - a;
                float len = dir.magnitude;
                return len < 0.05f || !Physics.SphereCast(a, 0.2f, dir / len, out _, len, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
            }
            catch { return false; }
        }

        private readonly List<V3> insideLane = new List<V3>();

        /// <summary>RC173j: this approach found the body already inside the Drop (reported on v2.agent.crossing).</summary>
        private bool startedInside;

        /// <summary>
        /// RC173j: DropPolicy.InsideDrop on the staging -> settle line. RC199: and on the drop's own path (staging, the run-in,
        /// settle) - a body beside it on the floor below is not inside (counted once per approach).
        /// </summary>
        private bool BodyInsideDrop(Vector3 p)
        {
            WalkPolicy.Project(p.x, p.z, staging.x, staging.z, settle.x, settle.z, out float along, out _, out float length);
            if (!DropPolicy.InsideDrop(along, length, p.y - staging.y)) return false;
            insideLane.Clear();
            insideLane.Add(K(staging));
            if (dropRunIn != null) insideLane.AddRange(dropRunIn);   // the run-in the Drop executor follows (RC195)
            insideLane.Add(K(settle));
            float lane = WalkPolicy.LaneDistance(insideLane, K(p));
            if (DropPolicy.InsideDrop(along, length, p.y - staging.y, lane)) return true;
            if (!insideOffLineNoted) { insideOffLineNoted = true; AgentHost.DropInsideOffLine++; }
            return false;
        }

        /// <summary>RC199: this approach found a body below the lip but off the drop's path (counted once).</summary>
        private bool insideOffLineNoted;

        /// <summary>RC232 rule C: this approach started a Drop at the lip's height (counted once).</summary>
        private bool aheadAtLipNoted, dropStillNoted;

        /// <summary>RC173s rule 6: ForwardStartPolicy.DropAhead on staging -> settle.</summary>
        private bool BodyAheadOnDrop(Vector3 p)
        {
            WalkPolicy.Project(p.x, p.z, staging.x, staging.z, settle.x, settle.z, out float along, out float lateral, out float length);
            float dyLip = edge != null && !float.IsNaN(edge.Entry.Y) ? p.y - edge.Entry.Y : float.NaN;   // RC232 rule C
            bool ahead = ForwardStartPolicy.DropAhead(along, lateral, p.y - staging.y, dyLip, length);
            if (ahead && !ForwardStartPolicy.DropAhead(along, lateral, p.y - staging.y, length) && !aheadAtLipNoted) { aheadAtLipNoted = true; AgentHost.DropAheadAtLip++; }
            return ahead;
        }

        /// <summary>
        /// RC173s rule 5: JumpForwardPolicy.StartsInPlace on the jump line (raw start -> raw end, else staging -> settle), within
        /// the Jump's run-up approach distance and on the takeoff level (0.8 m).
        /// </summary>
        private bool BodyInJumpRange(Vector3 p)
        {
            var data = edge?.Jump;
            if (data == null) return false;
            Vector3 rawStart = PrivateLinkPublisher.U(data.RawStart), rawEnd = PrivateLinkPublisher.U(data.RawEnd);
            Vector3 dir = rawEnd - rawStart; dir.y = 0f;
            if (dir.sqrMagnitude < 0.09f) { dir = settle - staging; dir.y = 0f; }
            if (dir.sqrMagnitude < 1e-6f || Mathf.Abs(p.y - rawStart.y) > 0.8f) return false;
            dir.Normalize();
            Vector3 r = p - rawStart; r.y = 0f;
            float forward = Vector3.Dot(r, dir), lateral = Vector3.Dot(r, new Vector3(-dir.z, 0f, dir.x));
            return JumpForwardPolicy.StartsInPlace(forward, lateral, JumpPolicy.RunUpApproachMetres(data.Sprint));
        }

        /// <summary>
        /// RC173j: a Jump is approached at its run-up point (JumpPolicy.RunUpApproachPoint) when that point is on the plain
        /// NavMesh near the jump line, at most the hand-over height room from the staging point, joined to it by a short plain
        /// path and with an open NavMesh line to the takeoff point; otherwise null (the staging point, as before).
        /// </summary>
        private Vector3? JumpRunUpPoint()
        {
            try
            {
                var data = edge?.Jump;
                if (data == null) return null;
                Vector3 rawStart = PrivateLinkPublisher.U(data.RawStart), rawEnd = PrivateLinkPublisher.U(data.RawEnd);
                if (!JumpPolicy.RunUpApproachPoint(K(rawStart), K(rawEnd), K(staging), K(settle), data.Sprint, out V3 point)) return null;
                Vector3? full = RunUpPointAt(point, JumpPolicy.RunUpApproachMetres(data.Sprint), rawStart);
                if (full.HasValue) return full;
                // RC173s rule 5: no usable run-up point (a ramp lane, a wall) - the approach still ends before the takeoff point
                // (JumpForwardPolicy.ShortApproachMetres), never on or past it, so the run-up never starts with a walk back
                Vector3 dir = rawEnd - rawStart; dir.y = 0f;
                if (dir.sqrMagnitude < 0.09f) { dir = settle - staging; dir.y = 0f; }
                if (dir.sqrMagnitude < 1e-6f) return null;
                dir.Normalize();
                float stagingForward = Vector3.Dot(staging - rawStart, dir);
                if (stagingForward <= -JumpForwardPolicy.ShortApproachMetres) return null;   // the staging point is that far back already
                Vector3 shortPoint = rawStart - dir * JumpForwardPolicy.ShortApproachMetres;
                Vector3? near = RunUpPointAt(new V3(shortPoint.x, staging.y, shortPoint.z), JumpForwardPolicy.ShortApproachMetres, rawStart);
                if (near.HasValue) AgentHost.JumpShortApproaches++;
                return near;
            }
            catch { return null; }
        }

        /// <summary>RC173j / RC173s: a run-up approach point checked on the plain NavMesh (height, a short path from the staging point, an open line to the takeoff).</summary>
        private Vector3? RunUpPointAt(V3 point, float back, Vector3 rawStart)
        {
            try
            {
                Vector3 c = new Vector3(point.X, point.Y, point.Z);
                int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
                if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 0.6f, plain)) return null;
                if (Math.Abs(hit.position.y - staging.y) > RollingStartPolicy.HandoffVerticalAt(-back) || Planar(hit.position, c) > 0.3f) return null;
                if (!NavMesh.SamplePosition(rawStart, out NavMeshHit takeoff, 0.6f, plain)) return null;
                if (NavMesh.Raycast(hit.position, takeoff.position, out _, plain)) return null;   // the run-up line is not open
                float path = WaitSpotPlanner.PlainPathLength(staging, hit.position);
                if (float.IsNaN(path) || path > back + 1.5f) return null;
                return hit.position;
            }
            catch { return null; }
        }

        private bool approachFacedLink;   // RC172c2: reported on v2.agent.crossing
        private int approachSprintReleases;   // RC172c4: reported on v2.agent.crossing

        /// <summary>
        /// RC172c4: an Approach / wait-spot walk releases sprint by FacingPolicy.ApproachReleasesSprint (raid 20261118-111031:
        /// a sprinting body ran 9 m past a box Climb's staging point; a sprinting run-in had its ClimbUp refused).
        /// </summary>
        private void WalkTheApproach(Vector3 to, float left, bool facesLink)
        {
            Vector3 fwd = Bot?.GetPlayer?.MovementContext != null ? Bot.GetPlayer.MovementContext.PlayerRealForward : Vector3.zero;
            fwd.y = 0f; to.y = 0f;
            float cos = fwd.sqrMagnitude > 1e-6f && to.sqrMagnitude > 1e-6f ? Vector3.Dot(fwd.normalized, to.normalized) : float.NaN;
            if (!FacingPolicy.ApproachReleasesSprint(left, cos, facesLink)) return;
            if (MotionDriver.ReleaseSprint(lease)) { approachSprintReleases++; AgentHost.ApproachSprintReleases++; }
        }

        /// <summary>
        /// RC172b3 (raid 20261117-202849, car roof 340 s): a Climb's staging point is about its raw start, so an approach
        /// that ended there left no run-up and the executor's LeadIn walked the body 1.2 m back before running in. The
        /// approach ends at the run-in point instead (VaultClimbPolicy.RunInPoint), when it is on the plain NavMesh, on the
        /// staging point's floor and joined to it by a short plain path; otherwise null (the staging point, as before).
        /// </summary>
        private Vector3? VaultRunInPoint()
        {
            try
            {
                var data = edge?.Vault;
                if (data == null) return null;
                Vector3 rawStart = PrivateLinkPublisher.U(data.RawStart), rawEnd = PrivateLinkPublisher.U(data.RawEnd);
                if (!VaultClimbPolicy.RunInPoint(K(rawStart), K(rawEnd), K(staging), K(settle), out V3 point)) return null;
                Vector3 c = new Vector3(point.X, point.Y, point.Z);
                int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
                if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 0.4f, plain)) return null;
                if (Math.Abs(hit.position.y - staging.y) > 0.5f || Planar(hit.position, c) > 0.3f) return null;
                float path = WaitSpotPlanner.PlainPathLength(staging, hit.position);
                if (float.IsNaN(path) || path > VaultClimbPolicy.LeadInMetres + 1.0f) return null;
                return hit.position;
            }
            catch { return null; }
        }

        // ---------------- RC169g: the route off the lane ----------------

        /// <summary>
        /// The plain-NavMesh route (links excluded) from the body to <paramref name="to"/>; one straight line only when
        /// there is no complete path (counted, and named in the logs).
        /// </summary>
        private bool PlanRoute(Vector3 from, Vector3 to)
        {
            var points = new List<V3>();
            bool navMesh = false;
            try
            {
                int plain = PlainAreas;
                Vector3 a = NavMesh.SamplePosition(from, out NavMeshHit ha, 1.0f, plain) ? ha.position : from;
                Vector3 b = NavMesh.SamplePosition(to, out NavMeshHit hb, 0.6f, plain) ? hb.position : to;
                if (NavMesh.CalculatePath(a, b, plain, RoutePath) && RoutePath.status == NavMeshPathStatus.PathComplete && RoutePath.corners.Length >= 2)
                {
                    Vector3[] c = RoutePath.corners;
                    points.Add(K(from));
                    for (int i = 1; i < c.Length - 1; i++) points.Add(K(c[i]));
                    points.Add(K(to));
                    navMesh = true;
                }
            }
            catch { navMesh = false; }
            if (!navMesh) { points.Clear(); points.Add(K(from)); points.Add(K(to)); }
            offLane.Set(points, navMesh);
            if (navMesh) AgentHost.RoutesNavMesh++; else AgentHost.RoutesStraight++;
            return navMesh;
        }

        private Vector3 RouteTarget(Vector3 p, Vector3 fallback)
        {
            if (!offLane.Valid) return fallback;
            V3 t = offLane.Target(p.x, p.z);
            return new Vector3(t.X, t.Y, t.Z);
        }

        private float RouteLeft(Vector3 p, Vector3 fallback) => offLane.Valid ? offLane.Remaining(p.x, p.z) : Planar(p, fallback);

        /// <summary>The bot's own route up to the staging point (BotMover corners before the link), ending at staging.</summary>
        private List<V3> ArrivalRoute()
        {
            if (pathCorners == null || startIndex < 0 || startIndex >= pathCorners.Length) return null;
            var line = new List<V3>(startIndex + 2);
            for (int i = 0; i <= startIndex; i++) line.Add(K(pathCorners[i]));
            V3 s = K(staging);
            if ((s - line[line.Count - 1]).PlanarLength > 0.15f) line.Add(s); else line[line.Count - 1] = s;
            return line.Count >= 2 ? line : null;
        }

        private object RouteInfo(Vector3 p) => new
        {
            navMesh = offLane.FromNavMesh, corners = offLane.Count, next = offLane.Index,
            length = Math.Round(offLane.Length, 2), left = offLane.Valid ? Math.Round(offLane.Remaining(p.x, p.z), 2) : -1
        };

        /// <summary>RC169g: where a failed Queue / Approach was going and how (v2.agent.failure approach).</summary>
        private object ApproachTrace()
        {
            Vector3 p = BotMoverAdapter.TryPosition(Bot, out Vector3 body) ? body : staging;
            return new
            {
                target = State == AgentState.Queue ? "waitSpot" : approachVia.HasValue ? "via" : "staging",
                toStaging = Math.Round(Planar(p, staging), 2), best = Math.Round(approachBest, 2),
                waitSpot = waitSpot.HasValue ? V(waitSpot.Value) : null, waitSource,
                route = RouteInfo(p)
            };
        }
    }
}
