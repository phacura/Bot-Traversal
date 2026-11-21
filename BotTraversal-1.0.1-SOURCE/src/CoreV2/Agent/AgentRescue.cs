#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC174 (architecture 8.1): what is in front of a body, along the way it goes - EFT's own collision layers
    /// (LayersMaskController.HighPolyWithTerrainMask, read at run time) and the plain NavMesh. Rays only; no hard-coded
    /// place, object or version. Main thread.
    /// </summary>
    internal static class ObstacleProbe
    {
        internal const float Reach = 2f;
        internal const float TopFrom = 2.1f;          // above the feet: the down-rays for the top start here
        internal const float ThicknessStep = 0.1f, ThicknessMax = 1.5f;
        internal const float LandingPast = 0.6f;
        internal const float BehindMax = 1.5f;
        internal const float HeadroomMax = 2.5f;
        internal const float NavMeshSample = 0.6f;
        private static readonly float[] FaceHeights = { 0.5f, 0.25f, 0.9f };
        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        internal static ObstacleMeasure Measure(Vector3 feet, Vector3 way)
        {
            var m = new ObstacleMeasure
            {
                FaceDistance = float.NaN, Height = float.NaN, Thickness = float.NaN, LandingDy = float.NaN, Headroom = float.NaN, RoomBehind = float.NaN,
                FacePoint = Nan, TopPoint = Nan, Landing = Nan, Body = V(feet)
            };
            way.y = 0f;
            if (way.sqrMagnitude < 1e-4f) { m.Detail = "noWay"; return m; }
            way.Normalize();
            m.Axis = V(way);
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            try
            {
                m.RoomBehind = Physics.Raycast(feet + Vector3.up * 0.5f, -way, out RaycastHit back, BehindMax, mask, QueryTriggerInteraction.Ignore) ? back.distance : BehindMax;
                RaycastHit face = default(RaycastHit);
                bool hit = false;
                foreach (float h in FaceHeights)
                {
                    if (!Physics.Raycast(feet + Vector3.up * h, way, out RaycastHit r, Reach, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (r.normal.y > 0.7f) continue;   // a floor or a ramp, not a face
                    if (!hit || r.distance < face.distance) { face = r; hit = true; }
                }
                m.Hit = hit;
                if (!hit)
                {
                    m.Height = 0f;
                    Vector3 ahead = feet + way * 1f;
                    if (Down(ahead, feet.y + 1f, 3f, mask, out Vector3 ground)) Landing(ref m, ground, feet);
                    else m.Detail = "noGroundAhead";
                    m.Headroom = Physics.Raycast(feet + Vector3.up * 0.1f + way * 1f, Vector3.up, out RaycastHit upNo, HeadroomMax, mask, QueryTriggerInteraction.Ignore) ? upNo.distance : HeadroomMax;
                    return m;
                }
                m.Collider = face.collider != null ? face.collider.name : null;
                m.FaceDistance = Planar(face.point - feet);
                Vector3 facePoint = face.point; facePoint.y = feet.y;
                m.FacePoint = V(facePoint);
                // the top: down-rays from above, stepping along the way until the surface falls away
                float topY = float.NaN, along = 0f;
                Vector3 topPoint = default(Vector3);
                for (float d = 0.05f; d <= ThicknessMax + 1e-3f; d += ThicknessStep)
                {
                    Vector3 at = facePoint + way * d;
                    if (!Down(at, feet.y + TopFrom, TopFrom + 0.2f, mask, out Vector3 surface)) break;
                    if (float.IsNaN(topY)) { topY = surface.y; topPoint = surface; along = d; continue; }
                    if (surface.y < topY - 0.25f) break;   // past the top
                    if (surface.y > topY) { topY = surface.y; topPoint = surface; }
                    along = d;
                }
                if (float.IsNaN(topY)) { m.Detail = "noTop"; return m; }
                m.Height = topY - feet.y;
                m.Thickness = along;
                m.TopPoint = V(topPoint);
                m.TopOnNavMesh = OnNavMesh(topPoint);
                m.Headroom = Physics.Raycast(topPoint + Vector3.up * 0.05f, Vector3.up, out RaycastHit up, HeadroomMax, mask, QueryTriggerInteraction.Ignore) ? up.distance : HeadroomMax;
                Vector3 past = facePoint + way * (along + LandingPast);
                if (Down(past, topY + 1f, m.Height + 4f, mask, out Vector3 land)) Landing(ref m, land, feet);
                else m.Detail = "noLanding";
            }
            catch (Exception ex) { m.Detail = "exception:" + ex.GetType().Name; }
            return m;
        }

        private static void Landing(ref ObstacleMeasure m, Vector3 ground, Vector3 feet)
        {
            m.Landing = V(ground);
            m.LandingDy = ground.y - feet.y;
            m.LandingOnNavMesh = OnNavMesh(ground);
        }

        private static bool Down(Vector3 at, float fromY, float length, int mask, out Vector3 point)
        {
            point = default(Vector3);
            Vector3 from = new Vector3(at.x, fromY, at.z);
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit r, length, mask, QueryTriggerInteraction.Ignore)) return false;
            point = r.point;
            return true;
        }

        private static bool OnNavMesh(Vector3 p)
        {
            try { return NavMesh.SamplePosition(p, out NavMeshHit hit, NavMeshSample, PlainAreas) && Mathf.Abs(hit.position.y - p.y) <= 0.4f; }
            catch { return false; }
        }

        private static float Planar(Vector3 v) { v.y = 0f; return v.magnitude; }
        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);
        private static readonly V3 Nan = new V3(float.NaN, float.NaN, float.NaN);
    }

    /// <summary>
    /// RC174: the ladder's ZeroShotRescue (an attempted crossing) and RescueSearch (no attempt) for a PIT follower or a test
    /// bot (FailureLadder: RescueAllowed). The obstacle in front of the body is measured once per failure, the generalizer
    /// plans the native action its shape calls for from the template library, and the plan becomes a temporary edge this
    /// agent alone crosses (RescueEdges, never published, on no path). Its crossing ends like any other; one native
    /// success is noted in Core v2's learning store as a candidate.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private TraversalEdge rescueEdge;
        private RescuePlan rescuePlan;
        private ObstacleMeasure rescueMeasure;
        private float rescueProbedFor = float.NaN;
        private int rescueProbedEdge = -1;
        private bool rescueInTicket, rescueCounted;

        /// <summary>The current crossing is a zero-shot rescue's edge.</summary>
        internal bool Rescuing => rescueEdge != null && ReferenceEquals(edge, rescueEdge);

        /// <summary>The rescue preconditions of one failure (measured once: the same failure reuses its plan).</summary>
        private void RescuePreconditions(ref FailureLadder.Input pre, FailureReport report, Vector3 body)
        {
            pre.HasRescueCandidate = false;
            pre.RescueSuccessEstimate = 0f;
            if (!pre.RescueAllowed || FinishOnly || Rescuing || edge == null) return;   // a failing rescue is not rescued again
            if (!(rescueProbedFor == report.At && rescueProbedEdge == report.EdgeId))
            {
                rescueProbedFor = report.At; rescueProbedEdge = report.EdgeId;
                Vector3 way = settle - staging;
                rescueMeasure = ObstacleProbe.Measure(body, way);
                rescuePlan = Generalizer.Plan(in rescueMeasure, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors);
                AgentHost.RescueProbes++;
                if (rescuePlan.Ok) AgentHost.RescuePlanned++; else AgentHost.NoteRescueRefused(rescuePlan.Refused);
                Runtime.WriteDiagnosticsV2Event("v2.rescue", Bot, new
                {
                    phase = "plan", edgeId = report.EdgeId, kind = edge?.Kind.ToString(), failure = report.Class.ToString(), detail = report.Detail,
                    ok = rescuePlan.Ok, refused = rescuePlan.Refused, strategy = rescuePlan.Strategy, template = rescuePlan.TemplateKey,
                    score = Math.Round(rescuePlan.Score, 3), estimate = Math.Round(rescuePlan.Estimate, 3), similarity = Math.Round(rescuePlan.Similarity, 3), feasibility = rescuePlan.Feasibility,
                    measure = MeasureTrace(rescueMeasure), body = Body()
                });
            }
            pre.HasRescueCandidate = rescuePlan.Ok;
            pre.RescueSuccessEstimate = rescuePlan.Ok ? rescuePlan.Score : 0f;
        }

        private static object MeasureTrace(ObstacleMeasure m) => new
        {
            hit = m.Hit, face = R(m.FaceDistance), height = R(m.Height), thickness = R(m.Thickness), landingDy = R(m.LandingDy),
            headroom = R(m.Headroom), behind = R(m.RoomBehind), landingOnNavMesh = m.LandingOnNavMesh, topOnNavMesh = m.TopOnNavMesh,
            collider = m.Collider, detail = m.Detail, signature = ObstacleSignature.Of(in m).ToString()
        };

        private static double? R(float v) => float.IsNaN(v) || float.IsInfinity(v) ? (double?)null : Math.Round(v, 2);

        /// <summary>The rescue step: the plan's edge, then the approach to it (a Vault / Climb at its run-in point).</summary>
        private bool StartRescue(float now, out string why)
        {
            why = null;
            if (!rescuePlan.Ok) { why = "noRescueCandidate"; return false; }
            TraversalEdge e = RescueEdges.Build(in rescueMeasure, in rescuePlan, RescueEdges.IdBase + ++AgentHost.RescueIds, out why);
            if (e == null) { AgentHost.NoteRescueRefused("build:" + why); return false; }
            string prep = EdgeValidator.PrepareTrail(e, null, out bool entryOn, out bool exitOn);
            if (prep == "entryOffNavMesh" && BotMoverAdapter.TryPosition(Bot, out Vector3 bodyNow)) prep = EdgeValidator.PrepareTrail(e, bodyNow, out entryOn, out exitOn);
            if (prep != null) { why = "prepare:" + prep; AgentHost.NoteRescueRefused(why); return false; }
            int from = EdgeId;
            if (!SwitchToAlternate(e, "zeroShot:" + ticket.Step, now)) { why = "switchRefused"; return false; }
            rescueEdge = e;
            rescueInTicket = true; rescueCounted = false;
            rescuePlan.Ok = false;   // one rescue per failure
            AgentHost.RescueStarted++;
            Runtime.WriteDiagnosticsV2Event("v2.rescue", Bot, new
            {
                phase = "start", edgeId = e.Id, from, step = ticket.Step.ToString(), kind = e.Kind.ToString(), cls = e.Class.ToString(),
                template = rescuePlan.TemplateKey, score = Math.Round(rescuePlan.Score, 3), entryOnNavMesh = entryOn, exitOnNavMesh = exitOn,
                staging = V(staging), settle = V(settle), planned = Planned,
                vault = e.Vault != null ? new { strategy = e.Vault.Strategy, height = Math.Round(e.Vault.Height, 2), length = Math.Round(e.Vault.Length, 2), speed = Math.Round(e.Vault.DemonstratedSpeed, 2) } : null
            });
            Vector3? runIn = edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : null;
            EnterApproach(now, runIn, 0f);
            approachEndsAtVia = runIn.HasValue;
            return true;
        }

        /// <summary>The rescue edge's crossing ended (crossed / partial / failed): counted and logged.</summary>
        private void RescueResult(string outcome, float now)
        {
            if (!Rescuing || rescueCounted) return;
            rescueCounted = true;
            if (outcome == "crossed") AgentHost.RescueCrossed++;
            else if (outcome == "partial") AgentHost.RescuePartial++;
            else AgentHost.RescueFailed++;
            Runtime.WriteDiagnosticsV2Event("v2.rescue", Bot, new
            {
                phase = "result", edgeId = EdgeId, kind = edge?.Kind.ToString(), outcome, seconds = executeStartedAt >= 0f ? Math.Round(now - executeStartedAt, 2) : -1, body = Body()
            });
        }

        /// <summary>A ticket that ran a rescue ended (the rescue's own crossing is followed by Rescuing).</summary>
        private void RescueTicketEnded(string outcome) => rescueInTicket = false;

        /// <summary>The last step teleports this bot: after a rescue it is counted (the acceptance: rescues without one).</summary>
        private void RescueTeleportCheck()
        {
            if (Rescuing || rescueInTicket) AgentHost.RescueThenTeleported++;
        }

        /// <summary>The rescue's record for Core v2's learning store (its own: no trail source).</summary>
        private void NoteRescueCandidate(string outcome)
        {
            AgentHost.RescueCandidateNotes++;
            global::BotTraversal.CoreV2.Host.CandidateStore.Note(Bot, RescueEdges.Record(edge), edge, outcome);
        }

        private void ClearRescue()
        {
            rescueEdge = null;
            rescueProbedFor = float.NaN; rescueProbedEdge = -1;
            rescuePlan = default(RescuePlan);
        }
    }
}
