#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173g wiring of the run-up hand-over (the rules are RollingStartPolicy's): a Walk whose end lies past the start of a
    /// run-up link (Vault / Climb / Jump) on the same way completes just before that start, so the link begins rolling
    /// instead of walking back and turning round. A trail step looks at the trail's next owed step; the bot's own route
    /// looks at the published run-up links (and hands over only on plain NavMesh, so the route resumes from there).
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private float handoffScanAt;
        private float handoffGaitAt = float.NaN;   // RC173p: the attempt whose hand-over gait was counted (its start)
        private static readonly List<TraversalEdge> HandoffLinks = new List<TraversalEdge>(64);

        private void ArmRunUpHandoff()
        {
            if (exec.HandoffArmed || edgeClass != EdgeClass.Walk || ChainLinkId >= 0) return;   // RC175a: a leg ends where the next leg starts
            Vector3 end = exec.End, wdir = exec.EndDirection;
            if (wdir.sqrMagnitude < 0.5f) return;
            if (Planned)
            {
                if (!TrailHost.PeekRunUp(Bot, EdgeId, out V3 rs, out V3 re, out bool isJump, out int episode, out int linkId)) return;
                if (TryHandoff(end, wdir, rs, re, isJump, -episode, null, SprintJumpOf(isJump, linkId))) AgentHost.RunUpHandoffsArmed++;
                return;
            }
            PrivateLinkPublisher.All(HandoffLinks);
            foreach (TraversalEdge e in HandoffLinks)
            {
                if (e == null || e.Id == EdgeId) continue;
                if (e.Class == EdgeClass.VaultClimb && e.Vault != null)
                { if (TryHandoff(end, wdir, e.Vault.RawStart, e.Vault.RawEnd, false, e.Id, OnHandoffNavMesh, false)) { AgentHost.RunUpHandoffsArmed++; return; } }
                else if (e.Class == EdgeClass.Jump && e.Jump != null)
                { if (TryHandoff(end, wdir, e.Jump.RawStart, e.Jump.RawEnd, true, e.Id, OnHandoffNavMesh, e.Jump.Sprint)) { AgentHost.RunUpHandoffsArmed++; return; } }
            }
        }

        private static bool OnHandoffNavMesh(Vector3 p) => OnPlainNavMesh(p, 0.35f, 0.4f);

        /// <summary>RC173p: a trail Jump step runs up at a sprint unless the link it was demonstrated on says Run.</summary>
        private static bool SprintJumpOf(bool isJump, int linkId)
            => isJump && !(linkId >= 0 && PrivateLinkPublisher.TryGetEdge(linkId, out TraversalEdge le) && le?.Jump != null && !le.Jump.Sprint);

        private bool TryHandoff(Vector3 end, Vector3 wdir, V3 rawStart, V3 rawEnd, bool isJump, int target, Func<Vector3, bool> accept, bool sprintJump)
        {
            if (!RollingStartPolicy.Finite(rawStart.X) || !RollingStartPolicy.Finite(rawEnd.X)) return false;
            var s = new Vector3(rawStart.X, rawStart.Y, rawStart.Z);
            var d = new Vector3(rawEnd.X - rawStart.X, 0f, rawEnd.Z - rawStart.Z);
            if (d.sqrMagnitude < 0.01f) return false;
            d.Normalize();
            Vector3 r = end - s; r.y = 0f;
            float fwd = Vector3.Dot(r, d), lat = Vector3.Dot(r, new Vector3(-d.z, 0f, d.x));
            float ahead = RollingStartPolicy.HandoffAhead(isJump);
            if (!RollingStartPolicy.HandoffApplies(fwd, lat, end.y - s.y, Vector3.Dot(wdir, d), ahead)) return false;
            // RC173h: a Jump hands over up to 4.5 m before its takeoff - only where the run-up line to the takeoff is open NavMesh
            Func<Vector3, bool> take = accept;
            if (isJump) take = p => (accept == null || accept(p)) && RunUpLineOpen(p, s);
            exec.ArmHandoff(target, s, d, ahead, take, isJump && sprintJump, !isJump);   // RC173p: the gait into the link
            return true;
        }

        /// <summary>RC173h: the straight line from the body to the takeoff point runs on the NavMesh (no wall, no gap before it).</summary>
        private static bool RunUpLineOpen(Vector3 p, Vector3 takeoff)
        {
            int mask = UnityEngine.AI.NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            if (!UnityEngine.AI.NavMesh.SamplePosition(p, out UnityEngine.AI.NavMeshHit a, 0.6f, mask)) return false;
            Vector3 s = UnityEngine.AI.NavMesh.SamplePosition(takeoff, out UnityEngine.AI.NavMeshHit b, 0.8f, mask) ? b.position : takeoff;
            if (!UnityEngine.AI.NavMesh.Raycast(a.position, s, out UnityEngine.AI.NavMeshHit h, mask)) return true;
            Vector3 left = s - h.position; left.y = 0f;
            return left.magnitude <= 0.6f;   // the NavMesh ends just at the takeoff edge
        }

        /// <summary>
        /// RC173t rule 2 (RollingStartPolicy.RouteChains): at the Exit -> Rejoin boundary of a Walk on the bot's own route that
        /// handed over to a published run-up link, that link starts at once from the hand-over point, the bot still held (no
        /// BotMover frame in between to snap the body back). False: rejoin as usual.
        /// </summary>
        private bool ContinueRoute(float now, float speed)
        {
            bool handedOver = edgeClass == EdgeClass.Walk && exec.Completion == "handoff";
            if (!handedOver || exec.HandoffEdge < 0) return false;
            if (!lease.Valid || FinishOnly || ticket.Valid || !AgentHost.Alive(Bot) || SuspendNow() != SuspendReason.None) return false;
            if (!PrivateLinkPublisher.TryGetEdge(exec.HandoffEdge, out TraversalEdge next) || next == null) return false;
            if (General && GeneralBots.IsQuarantined(next.Id)) return false;
            if (!AgentRoute.TryGet(Bot, General, out object p, out Vector3[] corners, out int index)) return false;
            if (!BotMoverAdapter.TryPosition(Bot, out Vector3 body)) return false;
            int from = ReferenceEquals(corners, pathCorners) ? Math.Max(index, startIndex + 1) : index;
            int at = PrivateLinkPublisher.FindPair(corners, from, next.Class, out int id);
            V3 start = next.Class == EdgeClass.Jump && next.Jump != null ? next.Jump.RawStart : next.Class == EdgeClass.VaultClimb && next.Vault != null ? next.Vault.RawStart : next.Entry;
            float planar = float.IsNaN(start.X) ? float.NaN : new Vector2(start.X - body.x, start.Z - body.z).magnitude;
            float dy = float.IsNaN(start.Y) ? float.NaN : start.Y - body.y;
            if (!RollingStartPolicy.RouteChains(handedOver, exec.HandoffEdge, at, id, planar, dy)) { AgentHost.RouteChainsRefused++; return false; }
            ChainCrossed(now, "routeHandoff", 0f);
            LeavePortal("routeChain");
            EdgeId = next.Id; edge = next; edgeClass = next.Class;
            path = p; pathCorners = corners; startIndex = at;
            destination = AgentRoute.Destination(Bot, p, corners) ?? destination;
            staging = body; settle = PrivateLinkPublisher.U(next.SettleOut);
            ClearDropRunIn();   // RC195: a route link has no run-in
            BeginLegChain(next);   // RC175a: a run-up into a leg chain's first leg
            staging = body;
            executeStartedAt = -1f; attempts = 0; partial = false; forced = null; forcedEpisode = false; detourAfterApproach = false; blockedNow = false;
            standInFor = -1;
            ResetPosture();
            AgentHost.RouteChained++;
            if (!ChainAdmitted(now, out string denied))
            {
                AgentHost.ChainQueued++;
                V2Log.Event("v2.trail.chainQueued", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), cls = edgeClass.ToString(), step = "routeHandoff", line = Line, denied,
                    holder = PortalAdmission.CrossingHolder(Line, Id)
                });
                Transition(new AgentStateMachine.Decision { Next = AgentState.Queue, Reason = "routeChainQueued" }, now, speed);
                return State == AgentState.Queue;
            }
            Transition(new AgentStateMachine.Decision { Next = AgentState.Execute, Reason = "routeChain" }, now, speed);
            return State == AgentState.Execute;
        }

        /// <summary>RC173g: the lead-in walk back faces the link when it is short and behind it (FacingPolicy.LeadInFacesLink).</summary>
        private bool LeadInFacesLink(Vector3 leadInPoint, Vector3 linkDir, float left)
        {
            Vector3 to = leadInPoint - Bot.Position;
            return FacingPolicy.LeadInFacesLink(to.x, to.z, linkDir.x, linkDir.z, left);
        }
    }
}
