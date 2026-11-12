#nullable disable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC169 wait spots behind a link's staging point (architecture 6.2). Candidates come from WaitSpotPolicy; each
    /// must be on the plain NavMesh, outside every published link's lane (staging to 1 m past settle) and away from a
    /// drop. Wait spots are off the corridor from the start (no entry back-off, the RC162 lesson). Arriving at a
    /// wait spot is the only reason Core v2 may write a zero input (StopIntent.ArrivedAtWaitSpot).
    /// </summary>
    internal static class WaitSpotPlanner
    {
        private const int ExtraCandidates = 3;
        private const float NearDropMetres = 0.6f;
        private const float DropHeightMetres = 0.8f;
        private static readonly List<KeyValuePair<float, TraversalEdge>> Near = new List<KeyValuePair<float, TraversalEdge>>();
        internal static int Planned, Refused;

        /// <summary>The queueIndex-th wait spot of a link (k = 0 is the first behind the staging point).</summary>
        internal static bool TryGetWaitSpot(TraversalEdge edge, int queueIndex, out Vector3 spot, out string refused)
        {
            spot = default(Vector3);
            refused = null;
            if (edge == null) { refused = "noEdge"; return false; }
            V3 axis = edge.SettleOut - edge.StagingIn;
            if (axis.PlanarLength < 1e-3f) axis = edge.Axis;
            for (int k = queueIndex; k <= queueIndex + ExtraCandidates; k++)
            {
                V3 c = WaitSpotPolicy.Spot(edge.StagingIn, axis, k);
                string why = Check(new Vector3(c.X, c.Y, c.Z), out Vector3 onMesh);
                if (why == null) { spot = onMesh; Planned++; return true; }
                refused = (refused == null ? "" : refused + ",") + "k" + k + ":" + why;
            }
            Refused++;
            return false;
        }

        /// <summary>Null when the point is a good place to stand and wait, otherwise why not.</summary>
        internal static string Check(Vector3 candidate, out Vector3 onMesh)
        {
            onMesh = candidate;
            int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.6f, plain)) return "offNavMesh";
            onMesh = hit.position;
            if (Mathf.Abs(onMesh.y - candidate.y) > 1.0f) return "otherFloor";
            if (IsInsideAnyPortalLane(onMesh)) return "inLinkLane";
            if (NearDrop(onMesh, plain)) return "nearDrop";
            return null;
        }

        /// <summary>Inside any published link's entry/crossing/exit lane (also for collision yield).</summary>
        internal static bool IsInsideAnyPortalLane(Vector3 p)
        {
            var v = new V3(p.x, p.y, p.z);
            PrivateLinkPublisher.Nearest(p, EdgeClass.Walk, 6, Near);
            foreach (var kv in Near) if (kv.Key < 20f && WaitSpotPolicy.InsideLane(v, kv.Value.StagingIn, kv.Value.SettleOut)) return true;
            PrivateLinkPublisher.Nearest(p, EdgeClass.Drop, 6, Near);
            foreach (var kv in Near) if (kv.Key < 20f && WaitSpotPolicy.InsideLane(v, kv.Value.StagingIn, kv.Value.SettleOut)) return true;
            return false;
        }

        /// <summary>The NavMesh around the point falls away by more than DropHeightMetres within NearDropMetres.</summary>
        private static bool NearDrop(Vector3 p, int areas)
        {
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                Vector3 probe = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * NearDropMetres;
                if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.5f, areas)) continue;
                if (p.y - hit.position.y > DropHeightMetres) return true;
            }
            return false;
        }

        internal static void ResetRaid() { Planned = 0; Refused = 0; }
    }
}
