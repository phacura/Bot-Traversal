#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC236 (Fika headless host): why Bot Traversal's raid is not running, told to the BepInEx log. A headless host's game world
    /// has no local player at all - its MainPlayer stays null for the whole raid - and up to RC235 a world without a local player
    /// counted as gone (<see cref="LeaderPresencePolicy.WorldGone(bool, bool)"/>), so on a headless host no raid ever started: no
    /// raid file, no published links, no general bots, and the demonstrations the clients sent were cleared every frame. Nothing
    /// said so. The raid now runs on a headless host with the world alone, and every reason a raid waits is logged when it
    /// changes; a reason that should not last (no local player where one is needed, the game not started) again every 30 s.
    /// Pure.
    /// </summary>
    internal static class RaidWaitPolicy
    {
        internal const string NoWorld = "noWorld", NoMainPlayer = "noMainPlayer", TraversalOff = "traversalOff",
                              FikaClient = "fikaClient", GameNotStarted = "gameNotStarted";

        /// <summary>A reason that should not last is logged again this often while it holds.</summary>
        internal const float RepeatSeconds = 30f;

        /// <summary>The world needs a local player: every role except a headless host, whose game world has none.</summary>
        internal static bool MainNeeded(NetRole role) => FikaRolePolicy.LocalPlays(role);

        /// <summary>Why a raid that does not run this frame waits (traversal off first, else a Fika client).</summary>
        internal static string NotRunning(bool traversalOn) => traversalOn ? FikaClient : TraversalOff;

        /// <summary>The reasons logged again every 30 s while they hold (the others once, when they begin).</summary>
        internal static bool Repeats(string reason) => reason == NoMainPlayer || reason == GameNotStarted;

        /// <summary>
        /// This frame's reason (null: the raid runs) is logged: it changed, or it repeats and 30 s went by. The first reason of the
        /// game is logged unless it is "no world" (the main menu is no news).
        /// </summary>
        internal static bool Logs(string reason, bool anyBefore, string last, float sinceLogged)
        {
            if (!anyBefore) return reason != NoWorld;
            if (!string.Equals(reason, last, StringComparison.Ordinal)) return true;
            return reason != null && Repeats(reason) && !(sinceLogged < RepeatSeconds);
        }
    }

    /// <summary>RC236: the raid-wait log of <see cref="RaidWaitPolicy"/> (BepInEx log; the raid file gets "v2.raid.running").</summary>
    internal static class RaidWait
    {
        private static bool any;
        private static string last;
        private static float loggedAt, since;

        /// <summary>The world needs a local player this frame (the Fika role is read only for a world without one).</summary>
        internal static bool MainNeeded(GameWorld world)
            => world == null || world.MainPlayer != null || RaidWaitPolicy.MainNeeded(FikaRole.Current);

        /// <summary>This frame's reason the raid waits (null: it runs).</summary>
        internal static void Note(string reason, GameWorld world, bool traversalOn, string map)
        {
            float now = Time.unscaledTime;
            if (!RaidWaitPolicy.Logs(reason, any, last, now - loggedAt)) return;
            bool changed = !any || !string.Equals(reason, last, StringComparison.Ordinal);
            string before = last;
            float waited = any ? now - since : 0f;
            if (changed) since = now;
            any = true;
            last = reason;
            loggedAt = now;
            try
            {
                string details = Details(world, traversalOn, map);
                if (reason == null)
                {
                    V2Log.Info("[BT] raid running" + (before != null ? " (waited " + waited.ToString("0") + " s: " + before + ")" : "") + " - " + details);
                    V2Log.Event("v2.raid.running", null, new
                    {
                        map, fika = FikaRole.Summary(), mainPlayer = world?.MainPlayer != null, game = RaidLifecycle.GameStatus(),
                        waited = before, waitedSeconds = Math.Round(waited, 1)
                    });
                }
                else
                    V2Log.Info("[BT] raid not running: " + reason + (changed ? "" : " (for " + (now - since).ToString("0") + " s)") + " - " + details);
            }
            catch (Exception ex) { V2Log.Warning("[BT] raid wait log: " + ex.Message); }
        }

        private static string Details(GameWorld world, bool traversalOn, string map)
        {
            if (world == null) return "world=none, traversal=" + (traversalOn ? "on" : "off");
            NetRole role = FikaRole.Current;
            return "map=" + (world.LocationId ?? map ?? "?") +
                   ", role=" + role +
                   ", isServer=" + Text(global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.FikaIsServer()) +
                   ", isHeadless=" + Text(global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.FikaIsHeadless()) +
                   ", mainPlayer=" + (world.MainPlayer != null ? "yes" : "none") +
                   ", mainNeeded=" + (RaidWaitPolicy.MainNeeded(role) ? "yes" : "no") +
                   ", game=" + RaidLifecycle.GameStatus() +
                   ", traversal=" + (traversalOn ? "on" : "off");
        }

        private static string Text(object flag) => flag == null ? "n/a" : flag.ToString();
    }
}
