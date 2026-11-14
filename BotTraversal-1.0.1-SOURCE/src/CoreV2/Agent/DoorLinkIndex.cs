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
    internal static class DoorLinkIndex
    {
        private static List<NavMeshDoorLink> links;
        internal static int Stamps, LineFallbacks, Builds;

        internal static void ResetRaid()
        {
            links = null;
            Stamps = LineFallbacks = Builds = 0;
        }

        private static List<NavMeshDoorLink> All()
        {
            bool stale = links == null;
            if (!stale)
                foreach (NavMeshDoorLink l in links)
                    if (l == null) { stale = true; break; }
            if (stale)
            {
                links = new List<NavMeshDoorLink>();
                try { links.AddRange(UnityEngine.Object.FindObjectsOfType<NavMeshDoorLink>()); } catch { }
                Builds++;
            }
            return links;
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
