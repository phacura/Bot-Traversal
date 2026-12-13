#nullable disable
using System;
using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC170e: the scene's NavMeshDoorLinks, collected once per raid (rebuilt when one was destroyed).
    /// Two uses:
    /// - Keep a door open. EFT's BotDoorOpener closes an open door on a bot's way (InteractionWithDoor: Open, then
    ///   Interact(Close)) unless a bot opened it within the last 15 s (ForcedNotClose: LastOpenByBotTime + 15 > now
    ///   and the door is Open). BotDoorOpener stamps that time itself when it opens a door; Core v2 opens doors with
    ///   the same StartDoorInteraction call but never stamped the link of a Vault / Climb door (it had none), so the
    ///   vaulting bot's own brain swung the gate shut (raid 20261114-112235, #122: door Interacting, swing 0.66 and
    ///   0.27 right after the vaults that started with the gate open). <see cref="StampOpen"/> stamps every link of
    ///   the door the agent passes.
    /// - Find a door whose frame, not leaf, the travel line hits (an open gate: the capsule hit
    ///   Outside_Door_Metal_..._BALLISTIC, which is not under the Door): <see cref="OnLine"/>.
    /// </summary>
    /// <summary>
    /// RC173z rule 3 (raid 20261121-163411: the slowest Core v2 tick, 79.7 ms, was the first Vault's v2.agent.crossing
    /// payload - enter.event 77.6 ms; RC173x raid 91 ms, RC173w 77 ms, RC173v 74.8 / 79.8 / 74.1 ms, each at the raid's first
    /// Vault or first door crossing). The payload's door check (DoorOnLine) asked DoorLinkIndex for the first time, and the
    /// index scanned the whole scene (FindObjectsOfType) then, in the middle of play; a destroyed link scanned it again.
    /// The scene is scanned once, at the raid start; a destroyed link is dropped from the list, never a reason to scan again.
    /// </summary>
    internal static class DoorLinkIndexPolicy
    {
        /// <summary>The scene is scanned only when this raid has no list yet (the raid start builds it).</summary>
        internal static bool ScansScene(bool builtThisRaid) => !builtThisRaid;

        /// <summary>Destroyed links are dropped from the list (no scan).</summary>
        internal static bool Prunes(int destroyed) => destroyed > 0;
    }

    internal static class DoorLinkIndex
    {
        private static List<NavMeshDoorLink> links;
        private static bool built;   // RC173z rule 3
        internal static int Stamps, LineFallbacks, Builds;
        internal static int LazyScans, Pruned;   // RC173z rule 3: scans outside the raid start, destroyed links dropped
        internal static double BuildMs;
        internal static bool BuiltAtStart;

        internal static void ResetRaid()
        {
            links = null;
            built = false;
            Stamps = LineFallbacks = Builds = 0;
            LazyScans = Pruned = 0; BuildMs = 0d; BuiltAtStart = false;   // RC173z
        }

        internal static int Count => links == null ? -1 : links.Count;

        /// <summary>RC173z rule 3: the raid start's scan (CoreV2Host.RaidStarted, RaidStartSplit "coreV2.doors").</summary>
        internal static void Build()
        {
            Scan();
            BuiltAtStart = true;
        }

        private static void Scan()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            links = new List<NavMeshDoorLink>();
            try { links.AddRange(UnityEngine.Object.FindObjectsOfType<NavMeshDoorLink>()); } catch { }
            built = true;
            Builds++;
            BuildMs += sw.Elapsed.TotalMilliseconds;
        }

        private static List<NavMeshDoorLink> All()
        {
            if (DoorLinkIndexPolicy.ScansScene(built)) { LazyScans++; Scan(); return links; }
            int destroyed = 0;
            foreach (NavMeshDoorLink l in links)
                if (l == null) destroyed++;
            if (DoorLinkIndexPolicy.Prunes(destroyed)) Pruned += links.RemoveAll(l => l == null);
            return links;
        }

        /// <summary>
        /// RC260: is any linked door's closed-leaf middle within <paramref name="radius"/> (planar) of the segment, and within
        /// 1.5 m of its height? A walk lane through a door is not made NavMesh (Topology.WalkPatches): the door link does that.
        /// </summary>
        internal static bool NearSegment(Vector3 a, Vector3 b, float radius)
        {
            foreach (NavMeshDoorLink l in All())
            {
                Vector3 mid;
                try { if (l == null || l.Door == null) continue; mid = l.MidClose; } catch { continue; }
                Vector3 ab = b - a; ab.y = 0f;
                Vector3 am = mid - a; am.y = 0f;
                float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(am, ab) / len2);
                Vector3 c = a + (b - a) * t;
                float dx = mid.x - c.x, dz = mid.z - c.z;
                if (dx * dx + dz * dz <= radius * radius && Mathf.Abs(mid.y - c.y) <= 1.5f) return true;
            }
            return false;
        }

        /// <summary>RC263: what a door near a walk lane is to it.</summary>
        internal struct LaneDoor
        {
            public string Id;
            public Vector3 Mid, Hinge, LeafEnd;
            public bool Crosses, NoLeaf;
        }

        /// <summary>
        /// RC263: doors whose closed-leaf middle is near the segment (<see cref="NearSegment"/>'s test), each with whether
        /// the segment passes through its doorway (Topology.WalkPatchPolicy.CrossesDoor: Close1 is the hinge, Close2_Normal
        /// the leaf end, as the game's own gizmo draws them). A door without a usable leaf counts as crossed.
        /// </summary>
        internal static List<LaneDoor> NearLane(Vector3 a, Vector3 b, float radius)
        {
            var found = new List<LaneDoor>();
            foreach (NavMeshDoorLink l in All())
            {
                Vector3 mid, c1, c2;
                string id;
                try { if (l == null || l.Door == null) continue; mid = l.MidClose; c1 = l.Close1; c2 = l.Close2_Normal; id = l.Door.Id; } catch { continue; }
                Vector3 ab = b - a; ab.y = 0f;
                Vector3 am = mid - a; am.y = 0f;
                float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(am, ab) / len2);
                Vector3 c = a + (b - a) * t;
                float dx = mid.x - c.x, dz = mid.z - c.z;
                if (dx * dx + dz * dz > radius * radius || Mathf.Abs(mid.y - c.y) > 1.5f) continue;
                var v1 = new global::BotTraversal.CoreV2.Knowledge.V3(c1.x, c1.y, c1.z);
                var v2 = new global::BotTraversal.CoreV2.Knowledge.V3(c2.x, c2.y, c2.z);
                bool leaf = global::BotTraversal.CoreV2.Topology.WalkPatchPolicy.HasLeaf(v1, v2);
                bool crosses = !leaf || global::BotTraversal.CoreV2.Topology.WalkPatchPolicy.CrossesDoor(
                    new global::BotTraversal.CoreV2.Knowledge.V3(a.x, a.y, a.z), new global::BotTraversal.CoreV2.Knowledge.V3(b.x, b.y, b.z), v1, v2, mid.y);
                found.Add(new LaneDoor { Id = id, Mid = mid, Hinge = c1, LeafEnd = c2, Crosses = crosses, NoLeaf = !leaf });
            }
            return found;
        }

        /// <summary>The nearest door whose closed-leaf middle lies on the travel line (from, unit dir, reach), or null.</summary>
        internal static Door OnLine(Vector3 from, Vector3 dir, float reach)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return null;
            dir.Normalize();
            Door best = null;
            float bestAlong = float.PositiveInfinity;
            foreach (NavMeshDoorLink l in All())
            {
                Door d;
                Vector3 mid;
                byte state;
                try { if (l == null || (d = l.Door) == null) continue; mid = l.MidClose; state = (byte)d.DoorState; } catch { continue; }
                // a shut leaf across the line is hit by the capsule itself; a shut door here lies beside the line (never walk off to it)
                if (!DoorPolicy.LinkFallbackState(state)) continue;
                Vector3 r = mid - from;
                float along = r.x * dir.x + r.z * dir.z;
                float lateral = r.x * -dir.z + r.z * dir.x;
                if (!DoorPolicy.OnTravelLine(along, lateral, r.y, reach) || along >= bestAlong) continue;
                best = d; bestAlong = along;
            }
            if (best != null) LineFallbacks++;
            return best;
        }

        /// <summary>Mark the door as opened by a bot now (every link of it): EFT bots then leave it open for 15 s.</summary>
        internal static int StampOpen(Door door, float now)
        {
            if (door == null) return 0;
            int n = 0;
            foreach (NavMeshDoorLink l in All())
            {
                try
                {
                    if (l == null || !ReferenceEquals(l.Door, door)) continue;
                    l.LastOpenByBotTime = now;
                    n++;
                }
                catch { }
            }
            if (n > 0) Stamps++;
            return n;
        }
    }
}
