#nullable disable
using System;
using UnityEngine;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC180 (PIT optional): when Bot Traversal's raid runs. Up to RC179 the raid began with the first PIT follower and
    /// ended three seconds after the last one was gone, so without PIT Fireteam nothing ran: no recording of the player's
    /// demonstrations, no diagnostics session, no published links, no agents for the general bots. The raid is now the local
    /// player's: it runs while the player is alive in a game world, traversal is on, and this game is the Fika host or Fika
    /// is not installed (a Fika client leaves learning, links and the bots to the host). Followers come and go inside it.
    /// Pure.
    /// </summary>
    internal static class RaidLifecyclePolicy
    {
        /// <summary>Bot Traversal's raid runs this frame.</summary>
        internal static bool Runs(bool playerAlive, bool traversalOn, bool hostOrSingle) => playerAlive && traversalOn && hostOrSingle;

        /// <summary>A raid starts: none is active, or the world is on another map.</summary>
        internal static bool Starts(bool runs, bool active, string activeMap, string worldMap)
            => runs && (!active || !string.Equals(activeMap, worldMap, StringComparison.Ordinal));

        /// <summary>Why an active raid ends this frame, or null while it goes on (followers have no say).</summary>
        internal static string EndReason(bool active, bool playerAlive, bool traversalOn, bool hostOrSingle)
        {
            if (!active) return null;
            if (!playerAlive) return "worldGone";
            if (!traversalOn) return "traversalDisabled";
            if (!hostOrSingle) return "fikaClient";
            return null;
        }

        /// <summary>Fika's IsServer as read by reflection: null (Fika absent or unresolvable) or true is the host / single player.</summary>
        internal static bool HostOrSingle(object fikaIsServer) => fikaIsServer == null || (fikaIsServer is bool b && b);
    }

    /// <summary>RC180: the host check of <see cref="RaidLifecyclePolicy"/>, Fika's IsServer re-read every 5 s.</summary>
    internal static class RaidLifecycle
    {
        private static bool checkedOnce, host = true;
        private static float nextCheck;

        internal static bool HostOrSingle()
        {
            float now = Time.unscaledTime;
            if (checkedOnce && now < nextCheck) return host;
            checkedOnce = true;
            nextCheck = now + 5f;
            host = RaidLifecyclePolicy.HostOrSingle(global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.FikaIsServer());
            return host;
        }
    }
}
