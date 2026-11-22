#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Knowledge;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>
    /// RC166 the only owner of BT's NavMesh.AddLink calls (QA pins this). Each validated edge becomes one
    /// one-way, zero-width link from its staging point to its settle point in its class area (27-30). The
    /// gate is armed before the first link exists, so in observation mode no bot ever sees a link. Each link
    /// is self-checked with a scoped query and revoked if the path does not use it.
    /// </summary>
    internal static class PrivateLinkPublisher
    {
        private sealed class Published
        {
            internal TraversalEdge Edge;
            internal NavMeshLinkInstance Instance;
            internal V3 Start, End;
            internal NavMeshLinkData Data;   // RC170f: to put a held link back
            internal bool Held;              // RC170f: taken off the NavMesh for one sweep attempt
        }

        private static readonly Dictionary<int, Published> Links = new Dictionary<int, Published>();
        private static readonly Dictionary<long, List<int>> StartCells = new Dictionary<long, List<int>>();
        private static readonly Dictionary<long, List<int>> EndCells = new Dictionary<long, List<int>>();
        private static readonly NavMeshPath CheckPath = new NavMeshPath();
        private const float Cell = 2f;

        internal static bool Disabled { get; private set; }
        internal static string DisabledReason { get; private set; } = string.Empty;
        internal static int Count => Links.Count;
        internal static int SelfCheckFailures { get; private set; }
        internal static int SameWaySkipped { get; private set; }   // RC176: not published, another published link is the same way
        // RC170f: links held off the NavMesh while the F12 sweep tests a neighbour of the same crossing
        private static readonly List<int> HeldIds = new List<int>();
        internal static int HeldCount => HeldIds.Count;
        internal static int Holds, HoldReleases, HoldReaddFailures;

        internal static void ResetRaid()
        {
            RevokeAll("raidReset", log: false);
            Disabled = false;
            DisabledReason = string.Empty;
            SelfCheckFailures = 0;
            SameWaySkipped = 0;   // RC176
            LinkAgentTypes.ResetRaid();   // RC176a
            Holds = HoldReleases = HoldReaddFailures = 0;
        }

        /// <summary>Arm the gate. Must run before the first AddLink.</summary>
        internal static void ArmGate() => NavQueryObserver.BtAreaMask = LinkRules.AllAreasMask;

        internal static bool TryPublish(TraversalEdge e, out string reason)
        {
            reason = "ok";
            if (Disabled) { reason = "disabled:" + DisabledReason; return false; }
            if (NavQueryObserver.BtAreaMask == 0) { reason = "gateNotArmed"; return false; }
            if (Links.ContainsKey(e.Id)) { reason = "alreadyPublished"; return false; }
            int area = LinkRules.AreaOf(e.Class, e.Crouch);   // RC171h: crouch passages in their own area
            Vector3 start = U(e.StagingIn), end = U(e.SettleOut);
            float length = Vector3.Distance(start, end);
            // RC175c: by the bots' own crossing time (BotPacePolicy), not the player's alone
            float costMetres = PublishPolicy.CostMetres(e.Class, e.Crouch, e.LearnedDuration, (e.Exit - e.Entry).PlanarLength, e.NativeSuccesses, e.Failures, e.Pace);
            costMetres *= EdgeConfidencePolicy.CostFactor(EdgeConfidencePolicy.Of(e));   // RC174: a trusted link costs 15 % less
            // RC176a: a link attaches only to the surface of its own agent type; the type is resolved from the loaded NavMesh
            // (LinkAgentTypePolicy) and the candidates are tried in order until the self-check uses the link
            List<int> types = LinkAgentTypes.Candidates(start, end);
            NavMeshLinkData data = default(NavMeshLinkData);
            NavMeshLinkInstance instance = default(NavMeshLinkInstance);
            bool used = false, calculated = false, anyValid = false;
            int attempt = 0;
            for (int t = 0; t < types.Count; t++)
            {
                data = new NavMeshLinkData
                {
                    startPosition = start,
                    endPosition = end,
                    width = 0f,
                    costModifier = PublishPolicy.CostModifier(costMetres, length),
                    bidirectional = false,
                    area = area,
                    agentTypeID = types[t]
                };
                instance = NavMesh.AddLink(data);
                if (!instance.valid) continue;
                anyValid = true;
                // Self-check with a scoped query that may see exactly this area (unfiltered, as the bots' own queries are).
                using (NavQueryObserver.Scope(1 << area))
                {
                    calculated = NavMesh.CalculatePath(start, end, NavMesh.AllAreas, CheckPath);
                    used = calculated && UsesLink(CheckPath.corners, e.StagingIn, e.SettleOut);
                }
                if (used) { attempt = t; break; }
                // the last candidate, or another published link of the same way taken: the block below removes it
                if (t + 1 >= types.Count || (calculated && SameWayTaken(CheckPath.corners, e.Id) >= 0)) break;
                NavMesh.RemoveLink(instance);
                instance = default(NavMeshLinkInstance);
            }
            if (!anyValid) { reason = "addLinkInvalid"; return false; }
            if (!used)
            {
                if (instance.valid) NavMesh.RemoveLink(instance);
                // RC176 (raid 20261122-203015: DropDown #12 "selfCheckFailed" - its check path took DropDown #5, published
                // before it, whose ends are 0.25 m from its own): a link the check path takes instead is the same way
                int sameWay = calculated ? SameWayTaken(CheckPath.corners, e.Id) : -1;
                if (sameWay >= 0)
                {
                    SameWaySkipped++;
                    reason = LinkRules.SameWayReason;
                    e.ReasonDetail = "check path took published #" + sameWay;
                    return false;
                }
                SelfCheckFailures++;
                reason = "selfCheckFailed";
                e.ReasonDetail = "agent types tried " + string.Join(",", types);   // RC176a
                return false;
            }
            LinkAgentTypes.NoteWorked(types[attempt], attempt);   // RC176a
            var p = new Published { Edge = e, Instance = instance, Start = e.StagingIn, End = e.SettleOut, Data = data };
            Links[e.Id] = p;
            AddCell(StartCells, p.Start, e.Id);
            AddCell(EndCells, p.End, e.Id);
            return true;
        }

        internal static void RevokeAll(string reason, bool log = true)
        {
            int n = Links.Count;
            foreach (var p in Links.Values)
            {
                if (p.Held) continue;   // RC170f: already off the NavMesh
                try { NavMesh.RemoveLink(p.Instance); } catch { }
            }
            Links.Clear();
            HeldIds.Clear();
            StartCells.Clear();
            EndCells.Clear();
            NavQueryObserver.BtAreaMask = 0;
            if (log && n > 0)
                Runtime.WriteDiagnosticsV2Event("link.revoke", null, new { scope = "all", reason, revoked = n });
        }

        internal static void DisableForRaid(string reason)
        {
            if (Disabled) return;
            Disabled = true;
            DisabledReason = reason;
            RevokeAll(reason);
            Core.Logger.LogWarning("[BT] private links disabled for this raid: " + reason);
        }

        internal static bool TryGetEdge(int id, out TraversalEdge edge)
        {
            edge = Links.TryGetValue(id, out var p) ? p.Edge : null;
            return edge != null;
        }

        /// <summary>
        /// RC170f: take a published link off the NavMesh until <see cref="ReleaseHeld"/> (the F12 sweep only). Raid
        /// 20261115-135430: a long wall had a Vault / Climb link every 1.5 - 4 m (#36, #130, #9, #15, #12, #22, #136,
        /// #25), each a different crossing; the route from the start chosen for one of them (planned with that link
        /// in it) was issued over a neighbour (#22 -> #12 / #15, #9 -> #130, #142 -> #115): 13 of 99 attempts unrouted.
        /// While a link is tested, its parallel neighbours are held, so the route can only use the link under test.
        /// The link stays published (its id, its edge), only its NavMesh instance is removed.
        /// </summary>
        internal static bool Hold(int id)
        {
            if (!Links.TryGetValue(id, out var p) || p.Held) return false;
            try { NavMesh.RemoveLink(p.Instance); } catch { return false; }
            p.Held = true;
            HeldIds.Add(id);
            Holds++;
            return true;
        }

        /// <summary>RC170f: put every held link back on the NavMesh (same data; a link that cannot be added again is revoked).</summary>
        internal static int ReleaseHeld(string why)
        {
            int n = 0;
            List<int> lost = null;
            foreach (int id in HeldIds)
            {
                if (!Links.TryGetValue(id, out var p) || !p.Held) continue;
                NavMeshLinkInstance instance;
                try { instance = NavMesh.AddLink(p.Data); } catch { instance = default(NavMeshLinkInstance); }
                p.Held = false;
                if (instance.valid) { p.Instance = instance; n++; continue; }
                HoldReaddFailures++;
                (lost ?? (lost = new List<int>())).Add(id);
            }
            HeldIds.Clear();
            HoldReleases += n;
            if (lost != null)
            {
                foreach (int id in lost) Forget(id);
                Runtime.WriteDiagnosticsV2Event("link.revoke", null, new { scope = "held", reason = "readdInvalid:" + why, revoked = lost.Count, ids = lost });
            }
            return n;
        }

        private static void Forget(int id)
        {
            if (!Links.TryGetValue(id, out var p)) return;
            Links.Remove(id);
            RemoveCell(StartCells, p.Start, id);
            RemoveCell(EndCells, p.End, id);
        }

        private static void RemoveCell(Dictionary<long, List<int>> cells, V3 at, int id)
        {
            long k = Key(Mathf.FloorToInt(at.X / Cell), Mathf.FloorToInt(at.Z / Cell));
            if (cells.TryGetValue(k, out var list)) list.Remove(id);
        }

        /// <summary>RC170f: is the link held off the NavMesh right now?</summary>
        internal static bool IsHeld(int id) => Links.TryGetValue(id, out var p) && p.Held;

        /// <summary>RC169h: every published edge, by id (the F12 link sweep).</summary>
        internal static void All(List<TraversalEdge> into)
        {
            into.Clear();
            foreach (var p in Links.Values) into.Add(p.Edge);
            into.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        /// <summary>RC171c: published Walk links whose exit is within the planar radius of the point (a jump's run-up lane).</summary>
        internal static void WalksEndingNear(Vector3 point, float radius, List<TraversalEdge> into)
        {
            into.Clear();
            foreach (var p in Links.Values)
            {
                var e = p.Edge;
                if (e == null || e.Class != EdgeClass.Walk) continue;
                float dx = e.Exit.X - point.x, dz = e.Exit.Z - point.z;
                if (dx * dx + dz * dz <= radius * radius) into.Add(e);
            }
        }

        /// <summary>
        /// RC172c5: the admission line of a link: the lowest id among the published links at the same staging and settle
        /// points (Crowd.PortalAdmissionPolicy.SharesLine), else its own id.
        /// </summary>
        internal static int AdmissionLine(TraversalEdge e)
        {
            if (e == null) return -1;
            int line = e.Id;
            foreach (var p in Links.Values)
            {
                var o = p.Edge;
                if (o == null || o.Id >= line) continue;
                if (global::BotTraversal.CoreV2.Crowd.PortalAdmissionPolicy.SharesLine(e.StagingIn, e.SettleOut, o.StagingIn, o.SettleOut)) line = o.Id;
            }
            return line;
        }

        /// <summary>RC173v: planar metres from the point to the nearest published link start (infinity without links).</summary>
        internal static float NearestStartPlanar(Vector3 point)
        {
            float best = float.PositiveInfinity;
            foreach (var p in Links.Values)
            {
                float dx = p.Start.X - point.x, dz = p.Start.Z - point.z, d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
            return float.IsPositiveInfinity(best) ? best : Mathf.Sqrt(best);
        }

        /// <summary>Published link ids whose start is near the point (1 m).</summary>
        internal static void NearStarts(Vector3 point, List<int> into) => Near(StartCells, point, true, into);
        internal static void NearEnds(Vector3 point, List<int> into) => Near(EndCells, point, false, into);

        /// <summary>Which published links does this corner list use?</summary>
        internal static void LinksUsed(Vector3[] corners, List<int> into)
        {
            into.Clear();
            if (corners == null || corners.Length < 2 || Links.Count == 0) return;
            var near = new List<int>(4);
            for (int i = 0; i + 1 < corners.Length; i++)
            {
                near.Clear();
                Near(StartCells, corners[i], true, near, LinkRules.MatchXZ);
                foreach (int id in near)
                {
                    var p = Links[id];
                    if (LinkRules.Near(corners[i + 1].x, corners[i + 1].y, corners[i + 1].z, p.End.X, p.End.Y, p.End.Z) && !into.Contains(id))
                        into.Add(id);
                }
            }
        }

        /// <summary>
        /// RC168: first corner pair (i, i+1) at or after fromIndex - 1 that runs over a published link of the
        /// given class. Returns the corner index of the link start, or -1.
        /// </summary>
        internal static int FindPair(Vector3[] corners, int fromIndex, EdgeClass edgeClass, out int edgeId)
            => FindPair(corners, fromIndex, LinkRules.ClassMask(edgeClass), out edgeId);   // RC171h: Walk includes its crouch links

        /// <summary>RC169: the first link pair of any class in the mask (bit = 1 &lt;&lt; (int)EdgeClass).</summary>
        internal static int FindPair(Vector3[] corners, int fromIndex, int classMask, out int edgeId)
        {
            edgeId = -1;
            if (corners == null || corners.Length < 2 || Links.Count == 0) return -1;
            var near = new List<int>(4);
            for (int i = Math.Max(0, fromIndex - 1); i + 1 < corners.Length; i++)
            {
                near.Clear();
                Near(StartCells, corners[i], true, near, LinkRules.MatchXZ);
                foreach (int id in near)
                {
                    var p = Links[id];
                    if (!LinkRules.Selectable(classMask, p.Edge.Class, p.Edge.Crouch)) continue;   // RC171h
                    if (LinkRules.Near(corners[i + 1].x, corners[i + 1].y, corners[i + 1].z, p.End.X, p.End.Y, p.End.Z)) { edgeId = id; return i; }
                }
            }
            return -1;
        }

        /// <summary>RC168: the n published links of a class nearest to a point (start point distance).</summary>
        internal static void Nearest(Vector3 point, EdgeClass edgeClass, int n, List<KeyValuePair<float, TraversalEdge>> into)
            => Nearest(point, LinkRules.ClassMask(edgeClass), n, into);   // RC171h: Walk includes its crouch links

        /// <summary>RC169: the n published links of the classes in the mask nearest to a point.</summary>
        internal static void Nearest(Vector3 point, int classMask, int n, List<KeyValuePair<float, TraversalEdge>> into)
        {
            into.Clear();
            foreach (var p in Links.Values)
            {
                if (!LinkRules.Selectable(classMask, p.Edge.Class, p.Edge.Crouch)) continue;   // RC171h
                float d = Vector3.Distance(point, U(p.Start));
                into.Add(new KeyValuePair<float, TraversalEdge>(d, p.Edge));
            }
            into.Sort((a, b) => a.Key.CompareTo(b.Key));
            if (into.Count > n) into.RemoveRange(n, into.Count - n);
        }

        /// <summary>RC176: the published link the check path took instead (-1: none).</summary>
        private static int SameWayTaken(Vector3[] corners, int self)
        {
            foreach (var q in Links.Values)
                if (q.Edge != null && q.Edge.Id != self && UsesLink(corners, q.Start, q.End)) return q.Edge.Id;
            return -1;
        }

        private static bool UsesLink(Vector3[] corners, V3 start, V3 end)
        {
            if (corners == null) return false;
            int n = corners.Length;
            var xs = new float[n]; var ys = new float[n]; var zs = new float[n];
            for (int i = 0; i < n; i++) { xs[i] = corners[i].x; ys[i] = corners[i].y; zs[i] = corners[i].z; }
            return LinkRules.PathUsesLink(xs, ys, zs, n, start, end);
        }

        private static void Near(Dictionary<long, List<int>> cells, Vector3 point, bool start, List<int> into, float radius = LinkRules.PhysicalNearMetres)
        {
            int cx = Mathf.FloorToInt(point.x / Cell), cz = Mathf.FloorToInt(point.z / Cell);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!cells.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
                    foreach (int id in list)
                    {
                        var p = Links[id];
                        V3 q = start ? p.Start : p.End;
                        float ddx = q.X - point.x, ddz = q.Z - point.z;
                        if (ddx * ddx + ddz * ddz <= radius * radius && Mathf.Abs(q.Y - point.y) <= LinkRules.MatchY && !into.Contains(id))
                            into.Add(id);
                    }
                }
        }

        private static void AddCell(Dictionary<long, List<int>> cells, V3 p, int id)
        {
            long k = Key(Mathf.FloorToInt(p.X / Cell), Mathf.FloorToInt(p.Z / Cell));
            if (!cells.TryGetValue(k, out var list)) { list = new List<int>(2); cells[k] = list; }
            list.Add(id);
        }

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        internal static Vector3 U(V3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
