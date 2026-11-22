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
        private static readonly List<RaycastHit> FaceHits = new List<RaycastHit>(24);   // RC174b
        internal static int TopFromFace;   // RC174b: tops taken from the rising rays (a thin face)
        internal static int LandingsFurther;   // RC175e: landings taken past the first point tried (ObstacleTopPolicy.PickLanding)
        private static readonly int LandingTries = ObstacleTopPolicy.LandingPasts.Length;
        private static readonly Vector3[] LandPoints = new Vector3[LandingTries];
        private static readonly bool[] LandFound = new bool[LandingTries], LandOk = new bool[LandingTries], LandNav = new bool[LandingTries];
        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        internal static ObstacleMeasure Measure(Vector3 feet, Vector3 way) => Measure(feet, way, Reach);

        /// <summary>RC174a: the rays reach <paramref name="reach"/> along the way (RescueProbePolicy.Reach from an edge's entry).</summary>
        internal static ObstacleMeasure Measure(Vector3 feet, Vector3 way, float reach)
        {
            if (!(reach > 0f)) reach = Reach;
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
                float faceLat = 0f;
                Vector3 side = new Vector3(-way.z, 0f, way.x);
                FaceHits.Clear();
                // RC174b: 7 heights on the edge's line and 0.2 m either side (raid 20261121-214917: Vault #146 no face with 3 rays)
                foreach (float lat in ObstacleTopPolicy.Laterals)
                    foreach (float h in ObstacleTopPolicy.FaceHeights)
                    {
                        if (!Physics.Raycast(feet + side * lat + Vector3.up * h, way, out RaycastHit r, reach, mask, QueryTriggerInteraction.Ignore)) continue;
                        if (r.normal.y > 0.7f) continue;   // a floor or a ramp, not a face
                        FaceHits.Add(r);
                        if (!hit || r.distance < face.distance) { face = r; hit = true; faceLat = lat; }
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
                m.ColliderId = face.collider != null ? face.collider.GetInstanceID() : 0;   // RC175b
                m.FaceNormal = V(face.normal);   // RC175c
                m.FaceDistance = Planar(face.point - feet);
                Vector3 facePoint = face.point; facePoint.y = feet.y;
                m.FacePoint = V(facePoint);
                float faceTopY = float.NaN;   // RC174b: the highest point a ray hit on this face
                foreach (RaycastHit r in FaceHits)
                    if (r.distance <= face.distance + ObstacleTopPolicy.SameFace && (float.IsNaN(faceTopY) || r.point.y > faceTopY)) faceTopY = r.point.y;
                // the top: down-rays from above, stepping along the way until the surface falls away (RC174b: from 1 cm past the face)
                float topY = float.NaN, along = 0f;
                Vector3 topPoint = default(Vector3);
                for (int i = 0; ; i++)
                {
                    float d = ObstacleTopPolicy.TopStep(i);
                    if (d > ThicknessMax + 1e-3f) break;
                    Vector3 at = facePoint + way * d;
                    if (!Down(at, feet.y + TopFrom, TopFrom + 0.2f, mask, out Vector3 surface)) break;
                    if (float.IsNaN(topY)) { topY = surface.y; topPoint = surface; along = d; continue; }
                    if (surface.y < topY - 0.25f) break;   // past the top
                    if (surface.y > topY) { topY = surface.y; topPoint = surface; }
                    along = d;
                }
                if (ObstacleTopPolicy.TopMissed(topY, faceTopY))
                {
                    // RC174b: the down-rays went past a thin face (raid 20261121-214917: a 5 cm sheet measured 0.18 m below the entry)
                    // - the top is where the rays rising up the face stop hitting it
                    float top = faceTopY;
                    Vector3 origin = feet + side * faceLat;
                    for (float y = faceTopY - feet.y + ObstacleTopPolicy.RiseStep; y <= TopFrom; y += ObstacleTopPolicy.RiseStep)
                    {
                        if (Physics.Raycast(origin + Vector3.up * y, way, out RaycastHit rise, face.distance + ObstacleTopPolicy.SameFace + 0.05f, mask, QueryTriggerInteraction.Ignore) &&
                            rise.normal.y <= 0.7f) top = rise.point.y;
                        else break;
                    }
                    topY = top; along = ThicknessStep * 0.5f;
                    topPoint = facePoint + way * 0.02f; topPoint.y = top;
                    m.Detail = "topFromFace";
                    TopFromFace++;
                }
                if (float.IsNaN(topY)) { m.Detail = "noTop"; return m; }
                m.Height = topY - feet.y;
                m.Thickness = along;
                m.TopPoint = V(topPoint);
                m.TopOnNavMesh = OnNavMesh(topPoint);
                m.Headroom = Physics.Raycast(topPoint + Vector3.up * 0.05f, Vector3.up, out RaycastHit up, HeadroomMax, mask, QueryTriggerInteraction.Ignore) ? up.distance : HeadroomMax;
                // RC175e: the landing at 0.6 m past the top, then 0.3, 0.9 and 1.2 m - the first on the NavMesh and not above
                // the top by more than ObstacleTopPolicy.OverheadAbove (ObstacleTopPolicy.PickLanding)
                for (int i = 0; i < LandingTries; i++)
                {
                    LandFound[i] = LandOk[i] = LandNav[i] = false;
                }
                for (int i = 0; i < LandingTries; i++)
                {
                    Vector3 past = facePoint + way * (along + ObstacleTopPolicy.LandingPasts[i]);
                    if (!Down(past, topY + 1f, m.Height + 4f, mask, out LandPoints[i])) continue;
                    LandFound[i] = true;
                    LandOk[i] = ObstacleTopPolicy.Landable(topY, LandPoints[i].y);
                    LandNav[i] = LandOk[i] && OnNavMesh(LandPoints[i]);
                    if (LandNav[i]) break;
                }
                int pick = ObstacleTopPolicy.PickLanding(LandFound, LandOk, LandNav);
                if (pick >= 0)
                {
                    Landing(ref m, LandPoints[pick], feet);
                    m.LandingTry = pick;
                    if (pick > 0) LandingsFurther++;
                }
                else m.Detail = "noLanding";
            }
            catch (Exception ex) { m.Detail = "exception:" + ex.GetType().Name; }
            return m;
        }

        /// <summary>RC175a: what the rays found about an obstacle's shape (DiscoveryShapePolicy).</summary>
        internal struct Shape
        {
            public bool Movable;
            public int SidesHit, SidesHigher, BodyRays, BodyBlocked;
            public float TopSpread;
            public string BlockedBy;
            public float Centre;    // RC175d: the centre of the body-wide stretch of face (NaN: none)
            public string Rays;     // RC175d: the side rays at -0.6, -0.3, the hit, +0.3, +0.6 ("o" on the face, "." not)
        }

        /// <summary>
        /// RC175a (DiscoveryShapePolicy): the face either side of the hit, the top across the body's width, the room for a body
        /// over the top, and whether the face is a loose physics body. Rays only; for a measured face (m.Hit).
        /// </summary>
        internal static Shape MeasureShape(in ObstacleMeasure m, string strategy)
        {
            var s = new Shape { TopSpread = float.NaN, Centre = float.NaN };
            if (!m.Hit || float.IsNaN(m.Height) || float.IsNaN(m.TopPoint.X)) { s.SidesHit = 0; return s; }
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            Vector3 way = new Vector3(m.Axis.X, 0f, m.Axis.Z);
            if (way.sqrMagnitude < 1e-4f) return s;
            way.Normalize();
            Vector3 side = new Vector3(-way.z, 0f, way.x);
            Vector3 face = new Vector3(m.FacePoint.X, m.FacePoint.Y, m.FacePoint.Z), top = new Vector3(m.TopPoint.X, m.TopPoint.Y, m.TopPoint.Z);
            float thickness = float.IsNaN(m.Thickness) ? ThicknessStep : Mathf.Max(ThicknessStep, m.Thickness);
            try
            {
                const float back = 0.5f;
                // the face itself: a loose physics body is never a way over
                if (Physics.Raycast(face - way * back + Vector3.up * Mathf.Max(0.1f, m.Height * 0.5f), way, out RaycastHit mid, back + 0.3f, mask, QueryTriggerInteraction.Ignore))
                {
                    Rigidbody rb = mid.collider != null ? mid.collider.attachedRigidbody : null;
                    s.Movable = rb != null && !rb.isKinematic;
                }
                float spread = 0f;
                // RC175d: the face at 0.3 m and 0.6 m either side; a body-wide stretch of it around the hit (DiscoveryShapePolicy.WindowCentre)
                float low = Mathf.Max(0.1f, m.Height - DiscoveryShapePolicy.SideBelowTop), cos = DiscoveryShapePolicy.FaceCos(way.x, way.z, m.FaceNormal.X, m.FaceNormal.Z);
                bool[] on = new bool[DiscoveryShapePolicy.WindowLaterals.Length];
                for (int k = 0; k < on.Length; k++)
                {
                    float lat = DiscoveryShapePolicy.WindowLaterals[k];
                    Vector3 o = face - way * back + side * lat;
                    // RC175b: as far as the top goes (a sloped face stands back from its foot near the top)
                    // RC175c: and further for a probe at an angle to the face (the face aside stands back by lateral x tan(angle))
                    on[k] = Physics.Raycast(o + Vector3.up * low, way, out RaycastHit sh, DiscoveryShapePolicy.SideReach(back, thickness, cos, lat), mask, QueryTriggerInteraction.Ignore) && sh.normal.y <= 0.7f;
                }
                s.Rays = (on[0] ? "o" : ".") + (on[1] ? "o" : ".") + "o" + (on[2] ? "o" : ".") + (on[3] ? "o" : ".");
                s.Centre = DiscoveryShapePolicy.WindowCentre(on[0], on[1], on[2], on[3]);
                s.SidesHit = float.IsNaN(s.Centre) ? (on[1] ? 1 : 0) + (on[2] ? 1 : 0) : 2;
                float c = float.IsNaN(s.Centre) ? 0f : s.Centre;
                foreach (float lat0 in new[] { -DiscoveryShapePolicy.SideMetres, DiscoveryShapePolicy.SideMetres })
                {
                    float lat = lat0 + c;   // RC175d: either side of the stretch's centre
                    Vector3 o = face - way * back + side * lat;
                    if (Physics.Raycast(o + Vector3.up * (m.Height + DiscoveryShapePolicy.SideAboveTop), way, out RaycastHit hi, back + thickness + 0.1f, mask, QueryTriggerInteraction.Ignore)) s.SidesHigher++;
                    Vector3 t = top + side * lat;
                    if (Physics.Raycast(new Vector3(t.x, top.y + 0.5f, t.z), Vector3.down, out RaycastHit d, 1f, mask, QueryTriggerInteraction.Ignore))
                        spread = Mathf.Max(spread, Mathf.Abs(d.point.y - top.y));
                    else spread = float.NaN;
                    if (float.IsNaN(spread)) break;
                }
                s.TopSpread = spread;
                float past = DiscoveryShapePolicy.ClearancePast(strategy);
                foreach (float h in DiscoveryShapePolicy.Clearance(strategy))
                    foreach (float lat in DiscoveryShapePolicy.ClearanceLaterals)
                    {
                        s.BodyRays++;
                        Vector3 o = face - way * DiscoveryShapePolicy.ClearanceBack + side * (lat + c);   // RC175d: across the stretch
                        o.y = top.y + h;
                        if (Physics.Raycast(o, way, out RaycastHit b, DiscoveryShapePolicy.ClearanceBack + thickness + past, mask, QueryTriggerInteraction.Ignore))
                        {
                            s.BodyBlocked++;
                            if (s.BlockedBy == null) s.BlockedBy = b.collider != null ? b.collider.name : "?";
                        }
                    }
            }
            catch (Exception) { s.SidesHit = 0; }
            return s;
        }

        internal static double WarmMs = -1.0;
        internal static string WarmDetail;
        internal static int WarmHeading = -1;   // RC174c: the heading a face was seen at (-1: none)

        /// <summary>
        /// RC174a (raid 20261121-201741: the raid's first rescue probe held its tick 16.4 ms, the later ones about 1 ms): one probe
        /// and one plan from the player at the raid start, so their first use is paid inside the raid start's own frame.
        /// </summary>
        internal static void Warm()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            WarmDetail = null;
            try
            {
                Player p = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
                if (p == null) WarmDetail = "noPlayer";
                else
                {
                    // RC174c: turn until a face is seen, so the top, the landing and the edge are used once too
                    Vector3 forward = p.MovementContext?.PlayerRealForward ?? p.LookDirection;
                    ObstacleMeasure m = default(ObstacleMeasure), first = default(ObstacleMeasure), last = default(ObstacleMeasure);
                    RescuePlan plan = default(RescuePlan);
                    int heading = -1, firstHeading = -1;
                    // RC175: on until a face has a plan (raid 20261121-233414: the first face was too high, nothing built)
                    for (int h = 0; h < RescueWarmPolicy.Headings && heading < 0; h++)
                    {
                        last = Measure(p.Position, Quaternion.Euler(0f, RescueWarmPolicy.Yaw(h), 0f) * forward, RescueProbePolicy.MaxReach);
                        if (!last.Hit) continue;
                        RescuePlan tried = Generalizer.Plan(in last, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors);
                        if (firstHeading < 0) { first = last; firstHeading = h; }
                        if (RescueWarmPolicy.Done(last.Hit, tried.Ok)) { m = last; plan = tried; heading = h; }
                    }
                    if (heading < 0)
                    {
                        m = firstHeading >= 0 ? first : last; heading = firstHeading;
                        plan = Generalizer.Plan(in m, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors);
                    }
                    string built = "-";
                    if (plan.Ok)
                    {
                        // the temporary edge and its trail points (never published, never kept)
                        TraversalEdge e = RescueEdges.Build(in m, in plan, RescueEdges.IdBase, out string why);
                        built = e == null ? "build:" + why : (EdgeValidator.PrepareTrail(e, null, out _, out _) ?? "prepared");
                    }
                    WarmHeading = m.Hit ? heading : -1;
                    WarmDetail = (plan.Ok ? plan.Strategy : plan.Refused) + "/" + ObstacleSignature.Of(in m) + "/" + built;
                }
            }
            catch (Exception e) { WarmDetail = "exception:" + e.GetType().Name; }
            WarmMs = sw.Elapsed.TotalMilliseconds;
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
        private int rescueFrom = -1;        // RC174b: the failed edge a rescue is for
        private string rescueStrategy;      // RC174b: and its plan's action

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
                // RC174a: from the failed edge's own entry, along it, past its far end (raid 20261121-201741: from the body, 13 of
                // 15 plans saw no face and 2 faces were out of reach) - wherever the body stood when it failed
                Vector3 way = settle - staging;
                Vector3 span = way; span.y = 0f;
                float reach = RescueProbePolicy.Reach(span.magnitude);
                global::BotTraversal.CoreV2.Host.AgentScheduler.Section("failure");   // RC174a: where the first probe's 16 ms went
                rescueMeasure = ObstacleProbe.Measure(staging, way, reach);
                global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.probe");
                rescuePlan = Generalizer.Plan(in rescueMeasure, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors);
                if (rescuePlan.Ok && AgentHost.RescueFailures.Refuses(report.EdgeId, rescuePlan.Strategy))
                {
                    rescuePlan.Ok = false; rescuePlan.Refused = "failedBefore";   // RC174b: the same plan failed twice on this link
                    AgentHost.RescueRepeatsRefused++;
                }
                global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.plan");
                AgentHost.RescueProbes++;
                if (rescuePlan.Ok) AgentHost.RescuePlanned++; else AgentHost.NoteRescueRefused(rescuePlan.Refused);
                Runtime.WriteDiagnosticsV2Event("v2.rescue", Bot, new
                {
                    phase = "plan", edgeId = report.EdgeId, kind = edge?.Kind.ToString(), failure = report.Class.ToString(), detail = report.Detail,
                    ok = rescuePlan.Ok, refused = rescuePlan.Refused, strategy = rescuePlan.Strategy, template = rescuePlan.TemplateKey,
                    score = Math.Round(rescuePlan.Score, 3), estimate = Math.Round(rescuePlan.Estimate, 3), similarity = Math.Round(rescuePlan.Similarity, 3), feasibility = rescuePlan.Feasibility,
                    measure = MeasureTrace(rescueMeasure), body = Body(), origin = "entry", reach = Math.Round(reach, 2),
                    fromBody = Math.Round(Vector3.Distance(body, staging), 2), rescueFirst = pre.RescueFirst   // RC174a
                });
                global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.event");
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
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.before");   // RC174c: the first rescue's tick took 18.5 ms ("decide")
            TraversalEdge e = RescueEdges.Build(in rescueMeasure, in rescuePlan, RescueEdges.IdBase + ++AgentHost.RescueIds, out why);
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.build");
            if (e == null) { AgentHost.NoteRescueRefused("build:" + why); return false; }
            string prep = EdgeValidator.PrepareTrail(e, null, out bool entryOn, out bool exitOn);
            if (prep == "entryOffNavMesh" && BotMoverAdapter.TryPosition(Bot, out Vector3 bodyNow)) prep = EdgeValidator.PrepareTrail(e, bodyNow, out entryOn, out exitOn);
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.prepare");
            if (prep != null) { why = "prepare:" + prep; AgentHost.NoteRescueRefused(why); return false; }
            int from = EdgeId;
            bool switched = SwitchToAlternate(e, "zeroShot:" + ticket.Step, now);
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.switch");
            if (!switched) { why = "switchRefused"; return false; }
            rescueEdge = e;
            rescueInTicket = true; rescueCounted = false;
            rescueFrom = from; rescueStrategy = rescuePlan.Strategy;   // RC174b
            rescuePlan.Ok = false;   // one rescue per failure
            AgentHost.RescueStarted++;
            Runtime.WriteDiagnosticsV2Event("v2.rescue", Bot, new
            {
                phase = "start", edgeId = e.Id, from, step = ticket.Step.ToString(), kind = e.Kind.ToString(), cls = e.Class.ToString(),
                template = rescuePlan.TemplateKey, score = Math.Round(rescuePlan.Score, 3), entryOnNavMesh = entryOn, exitOnNavMesh = exitOn,
                staging = V(staging), settle = V(settle), planned = Planned,
                vault = e.Vault != null ? new { strategy = e.Vault.Strategy, height = Math.Round(e.Vault.Height, 2), length = Math.Round(e.Vault.Length, 2), speed = Math.Round(e.Vault.DemonstratedSpeed, 2) } : null
            });
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.event");
            Vector3? runIn = edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : null;
            EnterApproach(now, runIn, 0f);
            approachEndsAtVia = runIn.HasValue;
            global::BotTraversal.CoreV2.Host.AgentScheduler.Section("rescue.approach");   // RC174c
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
            AgentHost.RescueFailures.Note(rescueFrom, rescueStrategy, outcome);   // RC174b
            Runtime.WriteDiagnosticsV2Event("v2.rescue", Bot, new
            {
                phase = "result", edgeId = EdgeId, kind = edge?.Kind.ToString(), outcome, seconds = executeStartedAt >= 0f ? Math.Round(now - executeStartedAt, 2) : -1, body = Body(),
                from = rescueFrom, strategy = rescueStrategy, refusesNext = AgentHost.RescueFailures.Refuses(rescueFrom, rescueStrategy)   // RC174b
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
