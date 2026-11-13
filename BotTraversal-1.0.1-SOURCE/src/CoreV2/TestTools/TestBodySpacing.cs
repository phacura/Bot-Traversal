#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC169b test tools: keep test bot bodies apart where the tools place them (spawn, multi-bot target, stuck
    /// teleport). Raid 20261113-095714: bodies on one point made BotMover re-link every frame and freeze. Points a
    /// tool just chose but no body stands on yet (spawn in flight) count as bodies for a few seconds.
    /// </summary>
    internal static class TestBodySpacing
    {
        private const float PendingSeconds = 12f;
        private const float MaxRise = 1.5f;
        private static readonly List<KeyValuePair<Vector3, float>> Pending = new List<KeyValuePair<Vector3, float>>();
        internal static int Moved;

        internal static void Reset() { Pending.Clear(); Moved = 0; }

        internal static void NotePending(Vector3 p, float now, float seconds = PendingSeconds)
        {
            Pending.RemoveAll(kv => kv.Value < now);
            Pending.Add(new KeyValuePair<Vector3, float>(p, now + seconds));
        }

        /// <summary>No other body (or point in flight) within <paramref name="clearance"/> of <paramref name="p"/>.</summary>
        internal static bool Free(BotOwner self, Vector3 p, float clearance, float now)
        {
            if (Agent.AgentHost.BodyNear(self, p, clearance) <= clearance) return false;
            foreach (var kv in Pending)
            {
                if (kv.Value < now) continue;
                Vector3 rel = kv.Key - p;
                if (Mathf.Abs(rel.y) > MaxRise) continue;
                rel.y = 0f;
                if (rel.magnitude < clearance) return false;
            }
            return true;
        }

        /// <summary>
        /// The wanted point if it is free, else the nearest free NavMesh point around it (rings of 1.0 / 1.8 / 2.6 m)
        /// on about the same floor. False when none is free (the caller keeps the wanted point).
        /// </summary>
        internal static bool TryFreePoint(BotOwner self, Vector3 wanted, float clearance, float now, out Vector3 point)
        {
            point = wanted;
            for (int k = 0; k < TestToolsPolicy.CandidateCount; k++)
            {
                TestToolsPolicy.Candidate(k, out float dx, out float dz);
                Vector3 c = new Vector3(wanted.x + dx, wanted.y, wanted.z + dz);
                if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.y - wanted.y) > MaxRise) continue;
                if (!Free(self, hit.position, clearance, now)) continue;
                if (k > 0 && !Reachable(wanted, hit.position)) continue;
                point = hit.position;
                if (k > 0) Moved++;
                return true;
            }
            return false;
        }

        /// <summary>A straight NavMesh line from the wanted point (no wall or gap between them).</summary>
        private static bool Reachable(Vector3 from, Vector3 to)
        {
            try
            {
                if (!NavMesh.SamplePosition(from, out NavMeshHit a, 0.6f, NavMesh.AllAreas)) return true;
                return !NavMesh.Raycast(a.position, to, out _, NavMesh.AllAreas);
            }
            catch { return true; }
        }

        /// <summary>
        /// The target of the i-th of n bots sent together: the first gets the point, the others a ring around it
        /// (or the nearest candidate that is not taken), sampled on the NavMesh. The result is added to <paramref name="taken"/>.
        /// </summary>
        internal static Vector3 SpreadTarget(Vector3 target, int i, int n, List<Vector3> taken)
        {
            Vector3 result = target;
            if (i > 0 && n > 1)
            {
                TestToolsPolicy.SpreadOffset(i, n, out float dx, out float dz);
                if (TrySample(target, new Vector3(target.x + dx, target.y, target.z + dz), taken, out Vector3 p)) { result = p; Moved++; }
                else
                    for (int k = 1; k < TestToolsPolicy.CandidateCount; k++)
                    {
                        TestToolsPolicy.Candidate(k, out dx, out dz);
                        if (TrySample(target, new Vector3(target.x + dx, target.y, target.z + dz), taken, out p)) { result = p; Moved++; break; }
                    }
            }
            taken.Add(result);
            return result;
        }

        private static bool TrySample(Vector3 target, Vector3 c, List<Vector3> taken, out Vector3 p)
        {
            p = c;
            if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 0.8f, NavMesh.AllAreas)) return false;
            if (Mathf.Abs(hit.position.y - target.y) > MaxRise || !Reachable(target, hit.position)) return false;
            foreach (Vector3 t in taken)
            {
                Vector3 rel = t - hit.position; rel.y = 0f;
                if (rel.magnitude < TestToolsPolicy.SpreadMinSpacingMetres * 0.9f) return false;
            }
            p = hit.position;
            return true;
        }
    }
}
