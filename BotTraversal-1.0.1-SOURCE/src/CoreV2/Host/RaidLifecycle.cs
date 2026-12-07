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
    /// RC181 (raid 20261123-225612: 0 of 82 links published, every one "selfCheckFailed"): the player is alive in the world
    /// before the game itself has started, and the NavMesh was not whole yet (241735 vertices; 280753 in the raid before,
    /// which started with the first PIT follower, after the game had started). A raid starts once the game has started, and
    /// Core v2 validates its links only once the NavMesh fingerprint stays the same between two reads (<see cref="NavMeshSettle"/>).
    /// Pure.
    /// </summary>
    internal static class RaidLifecyclePolicy
    {
        /// <summary>Bot Traversal's raid runs this frame.</summary>
        internal static bool Runs(bool playerAlive, bool traversalOn, bool hostOrSingle) => playerAlive && traversalOn && hostOrSingle;

        /// <summary>A raid starts: none is active, or the world is on another map; RC181: and the game itself has started.</summary>
        internal static bool Starts(bool runs, bool active, string activeMap, string worldMap, bool gameStarted)
            => runs && gameStarted && (!active || !string.Equals(activeMap, worldMap, StringComparison.Ordinal));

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

        /// <summary>
        /// RC181: the game's own state as read: "started" starts a raid; null (no game object, or its state unreadable) is
        /// taken as started, the RC180 behaviour, so a game build whose state cannot be read never keeps Bot Traversal off.
        /// </summary>
        internal static bool GameStarted(bool gameExists, string status)
            => !gameExists ? false : status == null || string.Equals(status, "Started", StringComparison.Ordinal);

        /// <summary>RC181: the NavMesh fingerprint is read again this long after the raid start, and again until it holds.</summary>
        internal const float NavMeshSettleSeconds = 3f, NavMeshSettleMaxSeconds = 30f;

        internal const string Settled = "settled", SettleWait = "wait", SettleTimeout = "timeout";

        /// <summary>RC181: the NavMesh read again: the same fingerprint as the last read settles it; after 30 s it is used as it is.</summary>
        internal static string NavMeshSettle(bool sameAsLastRead, float sinceRaidStart)
            => sameAsLastRead ? Settled : !(sinceRaidStart < NavMeshSettleMaxSeconds) ? SettleTimeout : SettleWait;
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

        private static bool started;
        private static float nextStartedCheck;

        /// <summary>RC181: the game has started (EFT's own game state; unreadable counts as started), read twice a second.</summary>
        internal static bool GameStarted()
        {
            float now = Time.unscaledTime;
            if (now < nextStartedCheck) return started;
            nextStartedCheck = now + 0.5f;
            started = ReadGameStarted();
            return started;
        }

        /// <summary>RC236: the game's own state as text for the raid-wait log ("none": no game object; "unreadable").</summary>
        internal static string GameStatus()
        {
            try
            {
                if (!Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated || Comfort.Common.Singleton<EFT.AbstractGame>.Instance == null) return "none";
                return Comfort.Common.Singleton<EFT.AbstractGame>.Instance.Status.ToString();
            }
            catch { return "unreadable"; }
        }

        private static bool ReadGameStarted()
        {
            bool exists;
            string status = null;
            try
            {
                exists = Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated && Comfort.Common.Singleton<EFT.AbstractGame>.Instance != null;
                if (exists)
                {
                    try { status = Comfort.Common.Singleton<EFT.AbstractGame>.Instance.Status.ToString(); }
                    catch { status = null; }
                }
            }
            catch { exists = true; status = null; }
            return RaidLifecyclePolicy.GameStarted(exists, status);
        }
    }
}
