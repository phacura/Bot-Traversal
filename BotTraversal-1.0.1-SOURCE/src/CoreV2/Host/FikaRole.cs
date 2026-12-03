#nullable disable
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>RC215: what this game is in a Fika raid (no Fika: single player).</summary>
    internal enum NetRole { Single, Host, Headless, Client }

    /// <summary>
    /// RC215 (Fika multiplayer learning): who plays, who records and who publishes. Every bot runs on the host, so only the host
    /// needs the links: it validates and publishes them and keeps them in its own Data. Every player records on their own game -
    /// a client records its player and sends each finished demonstration to the host (through a transport addon; Bot Traversal
    /// itself never references Fika). A headless host has a MainPlayer that nobody plays: it is never recorded, never a range
    /// origin, never in the collision yield, and it leads no follower. A follower is led only by the local player who plays;
    /// a follower of another player is a general bot here (F12 07, 07b - 07d). Pure.
    /// </summary>
    internal static class FikaRolePolicy
    {
        /// <summary>Fika's IsServer / IsHeadless as read by reflection (null: Fika absent or unreadable).</summary>
        internal static NetRole Role(object isServer, object isHeadless)
        {
            if (!(isServer is bool server)) return NetRole.Single;
            if (!server) return NetRole.Client;
            return isHeadless is bool headless && headless ? NetRole.Headless : NetRole.Host;
        }

        /// <summary>The local player is someone who plays (records, leads followers, is a range origin, yields): not on a headless host.</summary>
        internal static bool LocalPlays(NetRole role) => role != NetRole.Headless;

        /// <summary>This game takes the demonstrations other players send (the Fika host, headless or not).</summary>
        internal static bool TakesRemote(NetRole role) => role == NetRole.Host || role == NetRole.Headless;

        /// <summary>A Fika client records its player and sends the demonstrations: a transport is attached, traversal is on, the game started.</summary>
        internal static bool ClientRecords(NetRole role, bool transport, bool traversalOn, bool gameStarted)
            => role == NetRole.Client && transport && traversalOn && gameStarted;

        internal const string Led = "led", OtherPlayer = "otherPlayer", LeaderDown = "leaderDown", NobodyPlays = "nobodyPlays";

        /// <summary>
        /// A follower of a player as Bot Traversal sees it (null: not a player's follower - the guard of an AI leader, say): "led" by the
        /// local player who plays; "otherPlayer" (another player's follower, a general bot here); "leaderDown" (its player is down);
        /// "nobodyPlays" (it follows the local player of a headless host, a general bot).
        /// </summary>
        internal static string FollowerLeader(bool followsPlayer, bool leaderIsLocal, bool localPlays, bool leaderAlive)
        {
            if (!followsPlayer) return null;
            if (!leaderAlive) return LeaderDown;
            if (!leaderIsLocal) return OtherPlayer;
            return localPlays ? Led : NobodyPlays;
        }

        /// <summary>
        /// A range origin of the general bots (F12 07c) and the agent scheduler: every player alive who plays, and the local player
        /// who plays also while down (RC214: the range from where the player went down).
        /// </summary>
        internal static bool Origin(bool human, bool isLocal, bool localPlays, bool alive)
            => human && (isLocal ? localPlays : alive);
    }

    /// <summary>RC215: the role read from Fika's FikaBackendUtils (by type and member name, no version), again every 5 s.</summary>
    internal static class FikaRole
    {
        private static NetRole role = NetRole.Single;
        private static bool read;
        private static float nextAt;
        private static object lastServer, lastHeadless;

        internal static NetRole Current
        {
            get
            {
                float now = Time.unscaledTime;
                if (read && now < nextAt) return role;
                read = true;
                nextAt = now + 5f;
                lastServer = global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.FikaIsServer();
                lastHeadless = global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.FikaIsHeadless();
                role = FikaRolePolicy.Role(lastServer, lastHeadless);
                return role;
            }
        }

        internal static bool LocalPlays => FikaRolePolicy.LocalPlays(Current);

        /// <summary>The local player when someone plays it (null on a headless host).</summary>
        internal static Player LocalHuman(Player main) => main != null && LocalPlays ? main : null;

        internal static object Summary() => new { role = Current.ToString(), isServer = lastServer, isHeadless = lastHeadless, localPlays = LocalPlays };
    }

    /// <summary>
    /// RC215: the players of the raid this frame - the local player who plays (alive or down) and every other player alive (a Fika
    /// host sees the clients' players; they are not AI). The general bots' range and the agent scheduler measure from the nearest.
    /// </summary>
    internal static class HumanPlayers
    {
        private static readonly List<Vector3> Spots = new List<Vector3>();
        private static int frame = -1;
        private static Player anchor;
        private static int others;

        /// <summary>Players counted this frame (range origins).</summary>
        internal static int Count { get { Refresh(); return Spots.Count; } }

        /// <summary>Other players alive this frame (a Fika host's clients).</summary>
        internal static int Others { get { Refresh(); return others; } }

        /// <summary>The local player who plays, else the first other player alive (the leak scan's origin); null with nobody.</summary>
        internal static Player Anchor { get { Refresh(); return anchor; } }

        internal static void Refresh()
        {
            int f = Time.frameCount;
            if (f == frame) return;
            frame = f;
            Spots.Clear();
            anchor = null;
            others = 0;
            try
            {
                GameWorld world = Singleton<GameWorld>.Instance;
                if (world == null) return;
                Player main = world.MainPlayer;
                bool plays = FikaRole.LocalPlays;
                if (main != null && FikaRolePolicy.Origin(true, true, plays, main.HealthController != null && main.HealthController.IsAlive))
                {
                    Spots.Add(main.Position);
                    anchor = main;
                }
                List<Player> alive = world.AllAlivePlayersList;
                if (alive == null) return;
                foreach (Player p in alive)
                {
                    if (p == null || p.IsAI || (main != null && ReferenceEquals(p, main))) continue;
                    if (main != null && !string.IsNullOrEmpty(p.ProfileId) && p.ProfileId == main.ProfileId) continue;
                    if (!FikaRolePolicy.Origin(true, false, plays, p.HealthController != null && p.HealthController.IsAlive)) continue;
                    Spots.Add(p.Position);
                    others++;
                    if (anchor == null) anchor = p;
                }
            }
            catch { }
        }

        /// <summary>Metres to the nearest player (NaN with nobody).</summary>
        internal static float NearestDistance(Vector3 at)
        {
            Refresh();
            float best = float.NaN;
            foreach (Vector3 s in Spots)
            {
                float d = Vector3.Distance(at, s);
                if (float.IsNaN(best) || d < best) best = d;
            }
            return best;
        }

        /// <summary>Planar metres to the nearest player (NaN with nobody).</summary>
        internal static float NearestPlanar(Vector3 at)
        {
            Refresh();
            float best = float.NaN;
            foreach (Vector3 s in Spots)
            {
                float dx = at.x - s.x, dz = at.z - s.z;
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (float.IsNaN(best) || d < best) best = d;
            }
            return best;
        }
    }
}
