#nullable disable
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC166 main-thread geometry check for one imported edge: entry and exit on the NavMesh, a staging
    /// point behind the entry and a settle point past the exit that are on the NavMesh and reachable in a
    /// straight line, and the plain NavMesh path between them (BT areas hidden) as the baseline. An edge
    /// whose plain NavMesh is already about as short is not published (nothing to gain).
    /// </summary>
    internal static class EdgeValidator
    {
        private const float EndpointSample = 0.6f;
        private const float StandSample = 0.5f;
        private const float MaxStepY = 0.6f;
        private static readonly NavMeshPath Path = new NavMeshPath();

        internal static void Validate(TraversalEdge e)
        {
            e.Validated = true;
            e.Publishable = false;
            string gate = PublishPolicy.Eligibility(e);
            if (gate != null) { e.Reason = gate; return; }
            Vector3 entry = PrivateLinkPublisher.U(e.Entry), exit = PrivateLinkPublisher.U(e.Exit);
            Vector3 axis = new Vector3(e.Axis.X, 0f, e.Axis.Z);
            if (axis.sqrMagnitude < 0.25f) { e.Reason = "noAxis"; return; }
            axis.Normalize();
            if (!NavMesh.SamplePosition(entry, out NavMeshHit entryHit, EndpointSample, NavMesh.AllAreas) || Mathf.Abs(entryHit.position.y - entry.y) > MaxStepY)
            { e.Reason = "entryOffNavMesh"; return; }
            if (!NavMesh.SamplePosition(exit, out NavMeshHit exitHit, EndpointSample, NavMesh.AllAreas) || Mathf.Abs(exitHit.position.y - exit.y) > MaxStepY)
            { e.Reason = "exitOffNavMesh"; return; }
            if (!TryStand(entryHit.position, -axis, PublishPolicy.StagingBack(e.Class), out Vector3 staging)) { e.Reason = "stagingBlocked"; return; }
            if (!TryStand(exitHit.position, axis, PublishPolicy.SettleAhead(e.Class), out Vector3 settle)) { e.Reason = "settleBlocked"; return; }
            e.StagingIn = new V3(staging.x, staging.y, staging.z);
            e.SettleOut = new V3(settle.x, settle.y, settle.z);

            float straight = Vector3.Distance(staging, settle);
            using (NavQueryObserver.Scope(0))
            {
                if (NavMesh.CalculatePath(staging, settle, NavMesh.AllAreas, Path) && Path.status == NavMeshPathStatus.PathComplete)
                {
                    float length = 0f;
                    var c = Path.corners;
                    for (int i = 1; i < c.Length; i++) length += Vector3.Distance(c[i - 1], c[i]);
                    e.BaselinePathLength = length;
                    e.BaselineStatus = "PathComplete";
                }
                else
                {
                    e.BaselinePathLength = float.PositiveInfinity;
                    e.BaselineStatus = Path.status.ToString();
                }
            }
            if (!float.IsInfinity(e.BaselinePathLength) && e.BaselinePathLength <= straight * 1.25f + 1f)
            { e.Reason = "nativeAlreadyConnected"; return; }
            e.Publishable = true;
            e.Reason = "ok";
        }

        /// <summary>A standable NavMesh point along dir (trying shorter distances), reachable in a straight line.</summary>
        private static bool TryStand(Vector3 from, Vector3 dir, float distance, out Vector3 point)
        {
            point = default;
            foreach (float f in new[] { 1f, 0.6f, 0.35f })
            {
                Vector3 raw = from + dir * (distance * f);
                if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, StandSample, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - from.y) > MaxStepY) continue;
                if (NavMesh.Raycast(from, hit.position, out _, NavMesh.AllAreas)) continue;
                point = hit.position;
                return true;
            }
            return false;
        }
    }
}
