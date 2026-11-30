#nullable disable
using System;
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
        private static readonly NavMeshPath ReachPath = new NavMeshPath();
        internal static int Planned, Refused;
        internal static int FromArrival, FromAxis, Unreachable;   // RC169g

        /// <summary>
        /// The queueIndex-th wait spot of a link (k = 0 is the first behind the staging point). RC169g: first on the
        /// bot's own arrival route (<paramref name="arrival"/>, NavMesh corners ending at the staging point), then on
        /// the link axis; every spot must be reachable from the staging point without a detour (NavRoute.Reachable).
        /// </summary>
        internal static bool TryGetWaitSpot(TraversalEdge edge, int queueIndex, IList<V3> arrival, out Vector3 spot, out string source, out string refused)
            => TryGetWaitSpot(edge, queueIndex, arrival, null, out spot, out source, out refused);

        /// <summary>
        /// RC173i: a lead-in lane the spot must stay out of (staging, settle, back metres): the run-in of the link a teammate is
        /// crossing. Enough candidates are tried to reach past it (WaitSpotPolicy.CandidatesBeyond).
        /// </summary>
        internal static bool TryGetWaitSpot(TraversalEdge edge, int queueIndex, IList<V3> arrival, V3[] avoid, out Vector3 spot, out string source, out string refused)
        {
            spot = default(Vector3);
            source = null;
            refused = null;
            if (edge == null) { refused = "noEdge"; return false; }
            int extra = avoid != null && avoid.Length == 3 ? Math.Max(ExtraCandidates, WaitSpotPolicy.CandidatesBeyond(avoid[2].X)) : ExtraCandidates;
            Vector3 staging = new Vector3(edge.StagingIn.X, edge.StagingIn.Y, edge.StagingIn.Z);
            if (arrival != null && arrival.Count >= 2)
                for (int k = queueIndex; k <= queueIndex + extra; k++)
                {
                    if (!WaitSpotPolicy.ArrivalSpot(arrival, k, out V3 a)) { refused = (refused == null ? "" : refused + ",") + "a" + k + ":routeShort"; break; }
                    string why = Check(new Vector3(a.X, a.Y, a.Z), out Vector3 onMesh) ?? LeadIn(onMesh, avoid) ?? Reach(staging, onMesh);
                    if (why == null) { spot = onMesh; source = "arrival"; Planned++; FromArrival++; return true; }
                    refused = (refused == null ? "" : refused + ",") + "a" + k + ":" + why;
                }
            V3 axis = edge.SettleOut - edge.StagingIn;
            if (axis.PlanarLength < 1e-3f) axis = edge.Axis;
            for (int k = queueIndex; k <= queueIndex + extra; k++)
            {
                V3 c = WaitSpotPolicy.Spot(edge.StagingIn, axis, k);
                string why = Check(new Vector3(c.X, c.Y, c.Z), out Vector3 onMesh) ?? LeadIn(onMesh, avoid) ?? Reach(staging, onMesh);
                if (why == null) { spot = onMesh; source = "axis"; Planned++; FromAxis++; return true; }
                refused = (refused == null ? "" : refused + ",") + "k" + k + ":" + why;
            }
            Refused++;
            return false;
        }

        /// <summary>RC173i: "leadIn" when the spot is in the avoided lead-in lane (avoid = staging, settle, (back, 0, 0)).</summary>
        private static string LeadIn(Vector3 p, V3[] avoid)
        {
            if (avoid == null || avoid.Length != 3) return null;
            if (!WaitSpotPolicy.InLeadInLane(new V3(p.x, p.y, p.z), avoid[0], avoid[1], avoid[2].X)) return null;
            LeadInRefused++;
            return "leadIn";
        }

        internal static int LeadInRefused;   // RC173i

        internal static int MoveUpsPlanned, MoveUpsRefused;   // RC197

        /// <summary>
        /// RC197: the move-up spot before the staging point (WaitSpotPolicy.MoveUpSpot) on the plain NavMesh, on the staging
        /// point's floor and reachable from it without a detour. Unlike a wait spot it may be near the drop of a Drop link -
        /// that is where the crossing starts.
        /// </summary>
        internal static bool TryMoveUp(Vector3 staging, Vector3 settle, out Vector3 spot, out string refused)
        {
            V3 c = WaitSpotPolicy.MoveUpSpot(new V3(staging.x, staging.y, staging.z), new V3(settle.x, settle.y, settle.z));
            Vector3 candidate = new Vector3(c.X, c.Y, c.Z);
            spot = candidate;
            int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.3f, plain)) refused = "offNavMesh";
            else if (Mathf.Abs(hit.position.y - staging.y) > 0.5f) refused = "otherFloor";
            else refused = Reach(staging, hit.position);
            if (refused != null) { MoveUpsRefused++; return false; }
            spot = hit.position;
            MoveUpsPlanned++;
            return true;
        }

        internal static int Retreats, RetreatsRefused;   // RC173n
        internal static int RetreatsOffNavMesh;   // RC209: refused, the body stood off the plain NavMesh
        private static readonly List<Vector3> RetreatCandidates = new List<Vector3>();

        /// <summary>
        /// RC173n (RunUpPolicy rule 2): no wait spot outside the avoided lane (avoid = origin, settle, (back, 0, 0)) - a spot
        /// behind its zone (1 m past it, then 1 m apart, on the axis and 0.9 m to either side) or beside it (1.3 / 2.0 m from the
        /// axis at the body), on the plain NavMesh near the body's level, out of the zone, away from a drop and reachable from
        /// the body without a detour; the nearest by path. A Walk link's lane is allowed here (a passage nobody crosses).
        /// </summary>
        internal static bool TryRetreat(Vector3 body, V3[] avoid, out Vector3 spot, out string refused)
        {
            spot = body;
            refused = null;
            if (avoid == null || avoid.Length != 3) { refused = "noLane"; RetreatsRefused++; return false; }
            V3 o = avoid[0], e = avoid[1];
            float back = avoid[2].X;
            float dx = e.X - o.X, dz = e.Z - o.Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(len >= 1e-3f)) { refused = "degenerate"; RetreatsRefused++; return false; }
            // RC209: a body off the plain NavMesh (a ledge, a bed between two legs of a chain) waits where it is
            int plainAreas = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            bool bodyOn = NavMesh.SamplePosition(body, out NavMeshHit own, RunUpPolicy.RetreatBodyFloorMetres, plainAreas) &&
                          Mathf.Abs(own.position.y - body.y) <= RunUpPolicy.RetreatBodyFloorMetres;
            if (!RunUpPolicy.MayRetreat(bodyOn)) { refused = "bodyOffNavMesh"; RetreatsRefused++; RetreatsOffNavMesh++; return false; }
            float ux = dx / len, uz = dz / len, lx = -uz, lz = ux;
            float along = (body.x - o.X) * ux + (body.z - o.Z) * uz;
            RetreatCandidates.Clear();
            for (int k = 0; k < RunUpPolicy.RetreatSteps; k++)
            {
                float b = RunUpPolicy.RetreatBack(back, k);
                for (int side = -1; side <= 1; side++)
                    RetreatCandidates.Add(new Vector3(o.X - ux * b + lx * side * 0.9f, body.y, o.Z - uz * b + lz * side * 0.9f));
            }
            foreach (float off in new[] { RunUpPolicy.SideStepMetres, RunUpPolicy.SideStepFarMetres })
                for (int side = -1; side <= 1; side += 2)
                    RetreatCandidates.Add(new Vector3(o.X + ux * along + lx * side * off, body.y, o.Z + uz * along + lz * side * off));
            int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            float best = float.PositiveInfinity;
            int off0 = 0, zone = 0, drop = 0, far = 0;
            foreach (Vector3 c in RetreatCandidates)
            {
                if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 1.0f, plain) || Mathf.Abs(hit.position.y - body.y) > 1.2f) { off0++; continue; }
                Vector3 m = hit.position;
                if (WaitSpotPolicy.InLeadInLane(new V3(m.x, m.y, m.z), o, e, back)) { zone++; continue; }
                if (NearDrop(m, plain)) { drop++; continue; }
                float path = PlainPathLength(body, m);
                if (!Agent.NavRoute.Reachable(path, Planar(body, m))) { far++; continue; }
                if (path < best) { best = path; spot = m; }
            }
            if (!float.IsPositiveInfinity(best)) { Retreats++; return true; }
            refused = "off" + off0 + ",zone" + zone + ",drop" + drop + ",far" + far;
            RetreatsRefused++;
            return false;
        }

        /// <summary>RC169g: null when the plain NavMesh path from the staging point to the spot is short (no wall between).</summary>
        internal static string Reach(Vector3 staging, Vector3 spot)
        {
            float length = PlainPathLength(staging, spot);
            if (float.IsNaN(length)) { Unreachable++; return "noPath"; }
            if (!Agent.NavRoute.Reachable(length, Planar(staging, spot))) { Unreachable++; return "detour" + length.ToString("0.0"); }
            return null;
        }

        /// <summary>Planar length of the plain-NavMesh path (links excluded), NaN when there is no complete path.</summary>
        internal static float PlainPathLength(Vector3 from, Vector3 to)
        {
            try
            {
                int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
                if (NavMesh.SamplePosition(from, out NavMeshHit a, 0.6f, plain)) from = a.position;
                if (!NavMesh.CalculatePath(from, to, plain, ReachPath) || ReachPath.status != NavMeshPathStatus.PathComplete) return float.NaN;
                Vector3[] c = ReachPath.corners;
                float length = 0f;
                for (int i = 1; i < c.Length; i++) length += Planar(c[i - 1], c[i]);
                return length;
            }
            catch { return float.NaN; }
        }

        private static float Planar(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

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

        internal static void ResetRaid() { Planned = 0; Refused = 0; FromArrival = 0; FromAxis = 0; Unreachable = 0; LeadInRefused = 0; Retreats = 0; RetreatsRefused = 0; RetreatsOffNavMesh = 0; MoveUpsPlanned = 0; MoveUpsRefused = 0; }   // RC173n: retreats; RC197: move-ups
    }
}
