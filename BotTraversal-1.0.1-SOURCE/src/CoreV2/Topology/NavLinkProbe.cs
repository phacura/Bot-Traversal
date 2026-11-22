#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>
    /// RC164 private-NavMesh-link feasibility probe (observation only). Once per raid, 30 s after the
    /// watchdog starts and while the player stands on the NavMesh, it adds ONE temporary off-mesh link,
    /// runs a handful of path queries and removes the link again, all inside the same frame on the main
    /// thread. No other code can run between AddLink and RemoveLink, so no bot can observe the link.
    ///
    /// It answers the four questions the Core v2 design depends on (navlink.probe):
    ///  1. does the CalculatePath prefix see calls (NavQueryObserver), including this probe's own;
    ///  2. can the prefix rewrite areaMask so a query made with -1 no longer uses the link;
    ///  3. do NavMeshPath.corners contain the link start and end as consecutive corners;
    ///  4. which NavMesh areas exist near the player, which agent type ids exist, and whether any
    ///     NavMeshAgent components are present in the scene.
    /// </summary>
    internal static class NavLinkProbe
    {
        private const float DelaySeconds = 30f;
        private const float StartMatchXZ = 0.35f;
        private const float MatchY = 0.8f;
        // RC166: areas 27-30 belong to published private links; the one-frame probe keeps to 31, then 25-24.
        private static readonly int[] CandidateAreas = { 31, 25, 24 };

        private static float armedAt = -1f;
        private static bool done;
        private static readonly NavMeshPath Path = new NavMeshPath();

        internal static void ResetRaid()
        {
            armedAt = -1f;
            done = false;
        }

        internal static void Tick(Player leader)
        {
            if (done || leader == null || leader.HealthController?.IsAlive != true) return;
            float now = Time.time;
            if (armedAt < 0f) { armedAt = now; return; }
            if (now - armedAt < DelaySeconds) return;
            if (!NavMesh.SamplePosition(leader.Position, out NavMeshHit onMesh, 1.0f, NavMesh.AllAreas)) return; // retry next frame
            done = true;
            Run(onMesh.position, leader.Transform.forward);
        }

        private static void Run(Vector3 origin, Vector3 forward)
        {
            var sw = Stopwatch.StartNew();
            var result = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["prefixInstalled"] = NavQueryObserver.Installed,
                ["prefixInstallError"] = NavQueryObserver.InstallError,
                ["filterOverloadPrefixInstalled"] = NavQueryObserver.FilterOverloadInstalled,
                ["origin"] = V(origin)
            };
            NavMeshLinkInstance link = default;
            bool linkAdded = false;
            try
            {
                // 4. areas near the player, agent types, NavMeshAgent components.
                var areasNear = new List<int>();
                for (int k = 0; k < 32; k++)
                    if (NavMesh.SamplePosition(origin, out _, 40f, 1 << k)) areasNear.Add(k);
                result["areasWithin40m"] = areasNear;
                int settings = NavMesh.GetSettingsCount();
                var agentTypes = new List<int>();
                for (int i = 0; i < settings && i < 8; i++) agentTypes.Add(NavMesh.GetSettingsByIndex(i).agentTypeID);
                result["agentTypeIds"] = agentTypes;
                result["navMeshAgentComponents"] = UnityEngine.Object.FindObjectsOfType<NavMeshAgent>().Length;
                int area = -1;
                foreach (int a in CandidateAreas) if (!areasNear.Contains(a)) { area = a; break; }
                result["probeArea"] = area;
                if (area < 0) { result["outcome"] = "noFreeArea"; return; }

                // Pick a link end E that the plain NavMesh reaches only with a detour (or not at all), so a
                // path that uses the link is unambiguous. Fall back to any reachable end 8-25 m away.
                if (!TryPickPair(origin, forward, out Vector3 query, out Vector3 linkStart, out Vector3 linkEnd,
                        out string pairKind, out float baselineLength, out string baselineStatus))
                {
                    result["outcome"] = "noCandidatePair";
                    return;
                }
                result["pairKind"] = pairKind;
                result["query"] = V(query);
                result["linkStart"] = V(linkStart);
                result["linkEnd"] = V(linkEnd);
                result["baselineStatus"] = baselineStatus;
                result["baselineLength"] = baselineLength;
                result["straightDistance"] = Vector3.Distance(linkStart, linkEnd);

                // RC176a: the agent types with a surface here, and the link tried with each candidate type in turn
                // (LinkAgentTypePolicy) until the plain query uses it - a link attaches only to its own type's surface
                result["agentTypeSurfacesAtStart"] = LinkAgentTypes.SurfacesAt(linkStart);
                result["agentTypeSurfacesAtEnd"] = LinkAgentTypes.SurfacesAt(linkEnd);
                result["agentTypeOfAgents"] = new List<int>(LinkAgentTypes.OfAgents);
                List<int> candidates = LinkAgentTypes.Candidates(linkStart, linkEnd);
                var tried = new List<int>();
                int agentType = candidates[0];
                long callsBefore = NavQueryObserver.Calls;
                QueryResult with = default(QueryResult);
                foreach (int candidate in candidates)
                {
                    if (linkAdded) { NavMesh.RemoveLink(link); linkAdded = false; }
                    agentType = candidate;
                    tried.Add(candidate);
                    var data = new NavMeshLinkData
                    {
                        startPosition = linkStart,
                        endPosition = linkEnd,
                        width = 0f,
                        costModifier = 0.01f,
                        bidirectional = false,
                        area = area,
                        agentTypeID = candidate
                    };
                    link = NavMesh.AddLink(data);
                    linkAdded = link.valid;
                    if (!link.valid) continue;
                    // 3. corners contain the link endpoints (query made with -1, link present).
                    with = Query(query, linkEnd, NavMesh.AllAreas);
                    if (with.UsesLink(linkStart, linkEnd)) { LinkAgentTypes.NoteProbe(candidate); break; }
                }
                result["agentTypesTried"] = tried;
                result["linkValid"] = linkAdded;
                result["agentTypeId"] = agentType;
                if (!linkAdded) { result["outcome"] = "addLinkInvalid"; return; }
                result["withLink"] = with.Payload(linkStart, linkEnd);
                // Explicit mask without the probe area: the link must not be used.
                var excluded = Query(query, linkEnd, ~(1 << area));
                result["explicitMaskExcluded"] = excluded.Payload(linkStart, linkEnd);
                // 2. prefix rewrites -1 to "-1 without the probe area".
                NavQueryObserver.ForceStripMask = 1 << area;
                int stripsBefore = NavQueryObserver.ForcedStrips;
                var stripped = Query(query, linkEnd, NavMesh.AllAreas);
                NavQueryObserver.ForceStripMask = 0;
                result["prefixStripped"] = stripped.Payload(linkStart, linkEnd);
                result["prefixStripApplied"] = NavQueryObserver.ForcedStrips - stripsBefore;
                // 1. the prefix saw this probe's own calls.
                result["prefixObservedProbeCalls"] = NavQueryObserver.Calls - callsBefore;

                NavMesh.RemoveLink(link);
                linkAdded = false;
                var after = Query(query, linkEnd, NavMesh.AllAreas);
                result["afterRemoval"] = after.Payload(linkStart, linkEnd);

                bool cornersContainLink = with.UsesLink(linkStart, linkEnd);
                bool prefixWorks = NavQueryObserver.Installed && (NavQueryObserver.Calls - callsBefore) >= 3;
                bool prefixRewrites = cornersContainLink && !stripped.UsesLink(linkStart, linkEnd);
                bool maskIsolates = cornersContainLink && !excluded.UsesLink(linkStart, linkEnd);
                bool removed = !after.UsesLink(linkStart, linkEnd);
                result["check.prefixSeesCalls"] = prefixWorks;
                result["check.prefixRewritesMask"] = prefixRewrites;
                result["check.cornersContainLinkEndpoints"] = cornersContainLink;
                result["check.areaMaskIsolatesLink"] = maskIsolates;
                result["check.linkRemovedCleanly"] = removed;
                result["outcome"] = prefixWorks && prefixRewrites && cornersContainLink && maskIsolates && removed
                    ? "privateLinkFeasible" : "privateLinkNotProven";
            }
            catch (Exception ex)
            {
                result["outcome"] = "exception";
                result["exception"] = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                NavQueryObserver.ForceStripMask = 0;
                if (linkAdded)
                {
                    try { NavMesh.RemoveLink(link); } catch { }
                }
                sw.Stop();
                result["elapsedMs"] = sw.Elapsed.TotalMilliseconds;
                Runtime.WriteDiagnosticsV2Event("navlink.probe", null, result);
                var line = new System.Text.StringBuilder("[BT] navlink.probe outcome=");
                line.Append(result.TryGetValue("outcome", out object o) ? o : "?");
                foreach (var kv in result)
                    if (kv.Key.StartsWith("check.", StringComparison.Ordinal) || kv.Key == "probeArea" || kv.Key == "pairKind" || kv.Key == "navMeshAgentComponents")
                        line.Append(' ').Append(kv.Key).Append('=').Append(kv.Value);
                if (result.TryGetValue("areasWithin40m", out object areas) && areas is List<int> al)
                    line.Append(" areasWithin40m=[").Append(string.Join(",", al)).Append(']');
                line.Append(" elapsedMs=").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0"));
                Core.Logger.LogInfo(line.ToString());
            }
        }

        private static bool TryPickPair(Vector3 origin, Vector3 forward, out Vector3 query, out Vector3 linkStart,
            out Vector3 linkEnd, out string kind, out float baselineLength, out string baselineStatus)
        {
            query = linkStart = linkEnd = default;
            kind = "none"; baselineLength = 0f; baselineStatus = "none";
            Vector3 flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
            flat.Normalize();
            bool haveFallback = false;
            Vector3 fbEnd = default, fbStart = default, fbQuery = default; float fbLen = 0f; string fbStatus = "none";
            float[] radii = { 25f, 15f, 8f };
            foreach (float r in radii)
            {
                for (int step = 0; step < 12; step++)
                {
                    Vector3 dir = Quaternion.Euler(0f, step * 30f, 0f) * flat;
                    if (!NavMesh.SamplePosition(origin + dir * r, out NavMeshHit end, 3f, NavMesh.AllAreas)) continue;
                    if (Mathf.Abs(end.position.y - origin.y) > 4f) continue;
                    Vector3 start = origin;
                    // Query point 2 m behind the link start so the link start appears as an inner corner.
                    Vector3 q = start;
                    if (NavMesh.SamplePosition(start - dir * 2f, out NavMeshHit back, 1.5f, NavMesh.AllAreas) &&
                        Mathf.Abs(back.position.y - start.y) < 1f)
                        q = back.position;
                    bool ok = NavMesh.CalculatePath(start, end.position, NavMesh.AllAreas, Path);
                    float straight = Vector3.Distance(start, end.position);
                    float len = ok ? Length(Path.corners) : 0f;
                    string status = ok ? Path.status.ToString() : "calculateFalse";
                    bool detour = !ok || Path.status != NavMeshPathStatus.PathComplete || len > straight * 1.3f;
                    if (detour)
                    {
                        query = q; linkStart = start; linkEnd = end.position;
                        kind = "detourOrUnreachable"; baselineLength = len; baselineStatus = status;
                        return true;
                    }
                    if (!haveFallback)
                    {
                        haveFallback = true;
                        fbQuery = q; fbStart = start; fbEnd = end.position; fbLen = len; fbStatus = status;
                    }
                }
            }
            if (!haveFallback) return false;
            query = fbQuery; linkStart = fbStart; linkEnd = fbEnd;
            kind = "directFallback"; baselineLength = fbLen; baselineStatus = fbStatus;
            return true;
        }

        private struct QueryResult
        {
            public bool Returned;
            public string Status;
            public Vector3[] Corners;

            public bool UsesLink(Vector3 a, Vector3 b)
            {
                if (Corners == null) return false;
                for (int i = 0; i + 1 < Corners.Length; i++)
                    if (Near(Corners[i], a) && Near(Corners[i + 1], b)) return true;
                return false;
            }

            public object Payload(Vector3 a, Vector3 b)
            {
                var list = new List<object>();
                if (Corners != null) for (int i = 0; i < Corners.Length && i < 12; i++) list.Add(V(Corners[i]));
                return new { returned = Returned, status = Status, cornerCount = Corners?.Length ?? 0, length = Length(Corners), usesLink = UsesLink(a, b), corners = list };
            }
        }

        private static QueryResult Query(Vector3 from, Vector3 to, int mask)
        {
            bool ok = NavMesh.CalculatePath(from, to, mask, Path);
            return new QueryResult { Returned = ok, Status = Path.status.ToString(), Corners = Path.corners };
        }

        private static bool Near(Vector3 c, Vector3 p)
        {
            float dx = c.x - p.x, dz = c.z - p.z;
            return dx * dx + dz * dz <= StartMatchXZ * StartMatchXZ && Mathf.Abs(c.y - p.y) <= MatchY;
        }

        private static float Length(Vector3[] corners)
        {
            if (corners == null) return 0f;
            float len = 0f;
            for (int i = 1; i < corners.Length; i++) len += Vector3.Distance(corners[i - 1], corners[i]);
            return len;
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
