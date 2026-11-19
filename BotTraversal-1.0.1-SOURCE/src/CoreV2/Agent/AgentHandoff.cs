#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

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
        private static readonly List<TraversalEdge> HandoffLinks = new List<TraversalEdge>(64);

        private void ArmRunUpHandoff()
        {
            if (exec.HandoffArmed || edgeClass != EdgeClass.Walk) return;
            Vector3 end = exec.End, wdir = exec.EndDirection;
            if (wdir.sqrMagnitude < 0.5f) return;
            if (Planned)
            {
                if (!TrailHost.PeekRunUp(Bot, EdgeId, out V3 rs, out V3 re, out bool isJump, out int episode)) return;
                if (TryHandoff(end, wdir, rs, re, isJump, -episode, null)) AgentHost.RunUpHandoffsArmed++;
                return;
            }
            PrivateLinkPublisher.All(HandoffLinks);
            foreach (TraversalEdge e in HandoffLinks)
            {
                if (e == null || e.Id == EdgeId) continue;
                if (e.Class == EdgeClass.VaultClimb && e.Vault != null)
                { if (TryHandoff(end, wdir, e.Vault.RawStart, e.Vault.RawEnd, false, e.Id, OnHandoffNavMesh)) { AgentHost.RunUpHandoffsArmed++; return; } }
                else if (e.Class == EdgeClass.Jump && e.Jump != null)
                { if (TryHandoff(end, wdir, e.Jump.RawStart, e.Jump.RawEnd, true, e.Id, OnHandoffNavMesh)) { AgentHost.RunUpHandoffsArmed++; return; } }
            }
        }

        private static bool OnHandoffNavMesh(Vector3 p) => OnPlainNavMesh(p, 0.35f, 0.4f);

        private bool TryHandoff(Vector3 end, Vector3 wdir, V3 rawStart, V3 rawEnd, bool isJump, int target, Func<Vector3, bool> accept)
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
            exec.ArmHandoff(target, s, d, ahead, accept);
            return true;
        }

        /// <summary>RC173g: the lead-in walk back faces the link when it is short and behind it (FacingPolicy.LeadInFacesLink).</summary>
        private bool LeadInFacesLink(Vector3 leadInPoint, Vector3 linkDir, float left)
        {
            Vector3 to = leadInPoint - Bot.Position;
            return FacingPolicy.LeadInFacesLink(to.x, to.z, linkDir.x, linkDir.z, left);
        }
    }
}
