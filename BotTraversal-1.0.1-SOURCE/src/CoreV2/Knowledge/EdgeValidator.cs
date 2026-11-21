#nullable disable
using System.Collections.Generic;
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
            e.ReasonDetail = null;
            e.EntrySnap = e.ExitSnap = new V3(float.NaN, float.NaN, float.NaN);   // RC174: the NavMesh watch's ends of this raid
            string gate = PublishPolicy.Eligibility(e);
            if (gate != null) { e.Reason = gate; return; }
            // RC171d: a WalkThrough / DropDown demonstration that teaches nothing is not published (LearningIntakePolicy).
            // RC171h: a crouch passage a standing body does not fit is published as a crouch link (LinkRules.AreaCrouch,
            // the Walk executor holds its pose); RC171d - RC171g left it to the legacy follower (crouchRequired).
            e.Crouch = false; e.RequiredPose = 1f; e.CrouchDetail = null;
            if (e.Chain == null && LearningIntakePolicy.Audited(e.Kind.ToString()))
            {
                bool raw = !float.IsNaN(e.RawStart.X) && !float.IsNaN(e.RawEnd.X);
                List<Vector3> lane = null;   // RC171f: the body along the walked lane (WalkLane: entry, samples, exit)
                if (e.Kind == EdgeKind.WalkThrough && e.Lane != null && e.Lane.Count >= 2)
                {
                    lane = new List<Vector3>(e.Lane.Count);
                    foreach (V3 q in e.Lane) lane.Add(PrivateLinkPublisher.U(q));
                }
                AuditResult audit = LearningAudit.Judge(e.Kind.ToString(), PrivateLinkPublisher.U(raw ? e.RawStart : e.Entry),
                    PrivateLinkPublisher.U(raw ? e.RawEnd : e.Exit), e.Pose, e.ApproachMode, e.ApproachSpeed, lane);
                if (audit.Verdict != null) { e.Reason = "learningAudit"; e.ReasonDetail = audit.Verdict + ": " + audit.Detail(); return; }
                if (LearningIntakePolicy.CoreV2CannotCrouch(e.Kind.ToString(), e.Pose, audit.BodyBlocked))
                { e.Crouch = true; e.RequiredPose = Agent.PosturePolicy.Normalize(e.Pose); e.CrouchDetail = audit.Detail(); }
            }
            Vector3 entry = PrivateLinkPublisher.U(e.Entry), exit = PrivateLinkPublisher.U(e.Exit);
            Vector3 axis = new Vector3(e.Axis.X, 0f, e.Axis.Z);
            if (axis.sqrMagnitude < 0.25f) { e.Reason = "noAxis"; return; }
            axis.Normalize();
            if (!NavMesh.SamplePosition(entry, out NavMeshHit entryHit, EndpointSample, NavMesh.AllAreas) || Mathf.Abs(entryHit.position.y - entry.y) > MaxStepY)
            { e.Reason = "entryOffNavMesh"; e.ReasonDetail = OffDetail(entry); return; }
            if (!NavMesh.SamplePosition(exit, out NavMeshHit exitHit, EndpointSample, NavMesh.AllAreas) || Mathf.Abs(exitHit.position.y - exit.y) > MaxStepY)
            { e.Reason = "exitOffNavMesh"; e.ReasonDetail = OffDetail(exit); return; }
            e.EntrySnap = new V3(entryHit.position.x, entryHit.position.y, entryHit.position.z);   // RC174 (NavMeshWatch)
            e.ExitSnap = new V3(exitHit.position.x, exitHit.position.y, exitHit.position.z);
            if (!TryStand(entryHit.position, -axis, PublishPolicy.StagingBack(e.Class), out Vector3 staging, out string stagingDetail))
            { e.Reason = "stagingBlocked"; e.ReasonDetail = stagingDetail; return; }
            if (!TryStand(exitHit.position, axis, PublishPolicy.SettleAhead(e.Class), out Vector3 settle, out string settleDetail))
            { e.Reason = "settleBlocked"; e.ReasonDetail = settleDetail; return; }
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
            { e.Reason = "nativeAlreadyConnected"; e.ReasonDetail = "path " + e.BaselinePathLength.ToString("0.0") + " m <= " + (straight * 1.25f + 1f).ToString("0.0") + " m"; return; }
            e.Publishable = true;
            e.Reason = "ok";
        }

        /// <summary>
        /// RC172a: the staging and settle points of a temporary (trail) edge. Unlike a link, either end may stand off the
        /// NavMesh: an entry off it starts from <paramref name="approach"/> (the last breadcrumb on the NavMesh before the
        /// demonstration, or the body when the step continues a chain), an exit off it settles on the exit itself (the
        /// agent then walks the trail back to the NavMesh before it hands the bot back). Null when ready, else why not.
        /// </summary>
        internal static string PrepareTrail(TraversalEdge e, Vector3? approach, out bool entryOnNavMesh, out bool exitOnNavMesh)
        {
            entryOnNavMesh = exitOnNavMesh = false;
            Vector3 entry = PrivateLinkPublisher.U(e.Entry), exit = PrivateLinkPublisher.U(e.Exit);
            Vector3 axis = new Vector3(e.Axis.X, 0f, e.Axis.Z);
            if (axis.sqrMagnitude < 0.25f) return "noAxis";
            axis.Normalize();
            Vector3 staging;
            entryOnNavMesh = NavMesh.SamplePosition(entry, out NavMeshHit entryHit, EndpointSample, NavMesh.AllAreas) && Mathf.Abs(entryHit.position.y - entry.y) <= MaxStepY;
            if (approach.HasValue) staging = approach.Value;
            else if (entryOnNavMesh && TryStand(entryHit.position, -axis, PublishPolicy.StagingBack(e.Class), out Vector3 stand, out _)) staging = stand;
            else if (entryOnNavMesh) staging = entryHit.position;
            else return "entryOffNavMesh";
            exitOnNavMesh = NavMesh.SamplePosition(exit, out NavMeshHit exitHit, EndpointSample, NavMesh.AllAreas) && Mathf.Abs(exitHit.position.y - exit.y) <= MaxStepY;
            Vector3 settle = exit;
            if (exitOnNavMesh) settle = TryStand(exitHit.position, axis, PublishPolicy.SettleAhead(e.Class), out Vector3 ahead, out _) ? ahead : exitHit.position;
            e.StagingIn = new V3(staging.x, staging.y, staging.z);
            e.SettleOut = new V3(settle.x, settle.y, settle.z);
            e.Validated = true;
            e.Reason = "trail";
            return null;
        }

        /// <summary>RC169e: the nearest NavMesh within 2 m of an endpoint that failed (height difference), for link.edges.</summary>
        private static string OffDetail(Vector3 p)
        {
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas)) return "no NavMesh within 2 m";
            return "nearest NavMesh " + Vector3.Distance(hit.position, p).ToString("0.00") + " m, dy " + (hit.position.y - p.y).ToString("0.00");
        }

        private static readonly float[] StandFactors = { 1f, 0.6f, 0.35f };

        /// <summary>A standable NavMesh point along dir (trying shorter distances), reachable in a straight line.
        /// RC169e: detail lists why each distance failed (noNavMesh / step dy / rayBlocked at m).</summary>
        private static bool TryStand(Vector3 from, Vector3 dir, float distance, out Vector3 point, out string detail)
        {
            point = default;
            var why = new System.Text.StringBuilder();
            foreach (float f in StandFactors)
            {
                float d = distance * f;
                if (why.Length > 0) why.Append("; ");
                why.Append(d.ToString("0.00")).Append(" m ");
                Vector3 raw = from + dir * d;
                if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, StandSample, NavMesh.AllAreas)) { why.Append("noNavMesh"); continue; }
                float dy = hit.position.y - from.y;
                if (Mathf.Abs(dy) > MaxStepY) { why.Append("step ").Append(dy.ToString("0.00")); continue; }
                if (NavMesh.Raycast(from, hit.position, out NavMeshHit ray, NavMesh.AllAreas))
                { why.Append("rayBlocked at ").Append(Vector3.Distance(from, ray.position).ToString("0.00")); continue; }
                point = hit.position;
                detail = null;
                return true;
            }
            detail = why.ToString();
            return false;
        }
    }
}
