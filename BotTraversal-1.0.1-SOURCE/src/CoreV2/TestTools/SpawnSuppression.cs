#nullable disable
using System;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC205: when the client tells the Bot Traversal server component the F12 "Suppress All Bot Spawns" value.
    /// Pure, so the tests drive it.
    /// - a value the server has not confirmed is sent at once (after a failure, again every RetrySeconds);
    /// - with the setting off and no server ever answering, nothing is sent again (the server component is not installed,
    ///   and there is nothing to turn off) until the setting changes;
    /// - while the setting is on, the value is sent again every RefreshSeconds outside a raid, so a restarted server learns
    ///   it before the next raid loads its bots;
    /// - one request at a time.
    /// The server keeps the value per game session (the one that generates the bots: the Fika host or single player), so a
    /// Fika client's own value never changes the host's raid.
    /// </summary>
    internal static class SpawnSuppressionPolicy
    {
        internal const float RetrySeconds = 15f, RefreshSeconds = 30f, MinGapSeconds = 1f;

        internal static bool ShouldSend(bool desired, bool? confirmed, bool inFlight, int failures, float now, float lastSentAt, bool inRaid)
        {
            if (inFlight) return false;
            if (confirmed != desired)
            {
                if (failures > 0 && !desired && confirmed == null) return false;
                return now - lastSentAt >= (failures > 0 ? RetrySeconds : MinGapSeconds);
            }
            return desired && !inRaid && now - lastSentAt >= RefreshSeconds;
        }

        /// <summary>The line the player reads in the log when the server's answer arrives.</summary>
        internal static string Describe(bool desired, bool server, int hooked)
        {
            if (desired && hooked <= 0) return "Suppress All Bot Spawns is on, but the server could not hook bot generation on this SPT version - bots still spawn";
            if (server) return "Suppress All Bot Spawns: on - no bot spawns (test bots and PIT followers still do)";
            return "Suppress All Bot Spawns: off";
        }
    }

    /// <summary>Request body of /bottraversal/spawns/suppress.</summary>
    internal sealed class SpawnSuppressionRequest
    {
        public bool Suppress { get; set; }
    }

    /// <summary>Reply of /bottraversal/spawns/suppress.</summary>
    internal sealed class SpawnSuppressionReply
    {
        public bool Suppress { get; set; }
        public int Hooked { get; set; }
        public int Removed { get; set; }
    }

    /// <summary>
    /// RC205: the client half of F12 "Suppress All Bot Spawns" (Bot Traversal's own; the server component empties the
    /// game's bot generation requests). Ticked every frame by the plugin; sends only when SpawnSuppressionPolicy says so.
    /// </summary>
    internal static class SpawnSuppression
    {
        private const string Route = "/bottraversal/spawns/suppress";

        private static Task<SpawnSuppressionReply> pending;
        private static bool pendingValue;
        private static bool? confirmed;
        private static int failures, hooked = -1, removed;
        private static float lastSentAt = float.NegativeInfinity;
        private static string lastError;
        private static bool warnedUnavailable;

        /// <summary>The F12 value changed: send it at once.</summary>
        internal static void SettingChanged()
        {
            failures = 0;
            lastSentAt = float.NegativeInfinity;
            warnedUnavailable = false;
        }

        internal static void Tick(bool inRaid)
        {
            try
            {
                var options = TestToolsHost.Options;
                if (options?.SuppressSpawns == null) return;
                bool desired = options.SuppressSpawns.Value;
                float now = Time.unscaledTime;
                if (pending != null)
                {
                    if (!pending.IsCompleted) return;
                    Finish(desired);
                }
                if (!SpawnSuppressionPolicy.ShouldSend(desired, confirmed, pending != null, failures, now, lastSentAt, inRaid)) return;
                lastSentAt = now;
                Send(desired);
            }
            catch (Exception e)
            {
                failures++;
                lastError = "tick:" + e.Message;
                pending = null;
            }
        }

        private static void Send(bool value)
        {
            var app = Singleton<ClientApplication<IEftSession>>.Instance;
            var session = app?.GetClientBackEndSession();
            var backend = session as Backend;
            string main = (session as ClientBackendSession)?._backendUrls?.Main;
            if (backend == null || string.IsNullOrEmpty(main)) return;   // not logged in yet: tried again after MinGapSeconds
            pendingValue = value;
            pending = backend.Send<SpawnSuppressionReply>(new SendRequest
            {
                Url = main + Route,
                Params = new SpawnSuppressionRequest { Suppress = value },
                Retries = SendRequest.NoRetries
            });
        }

        private static void Finish(bool desired)
        {
            Task<SpawnSuppressionReply> t = pending;
            pending = null;
            if (t.IsFaulted || t.IsCanceled || t.Result == null)
            {
                failures++;
                lastError = t.IsFaulted ? t.Exception?.GetBaseException().Message : t.IsCanceled ? "canceled" : "emptyReply";
                if (pendingValue && !warnedUnavailable)
                {
                    warnedUnavailable = true;
                    V2Log.Warning("[BT] Suppress All Bot Spawns needs the Bot Traversal server component (user/mods/BotTraversalServer); the server did not answer: " + lastError);
                }
                return;
            }
            SpawnSuppressionReply r = t.Result;
            bool changed = confirmed != r.Suppress || hooked != r.Hooked;
            failures = 0;
            lastError = null;
            confirmed = r.Suppress;
            hooked = r.Hooked;
            removed = r.Removed;
            if (changed && (r.Suppress || pendingValue || desired)) V2Log.Info("[BT] " + SpawnSuppressionPolicy.Describe(desired, r.Suppress, r.Hooked));
        }

        /// <summary>Session header / raid summary.</summary>
        internal static object Summary() => new
        {
            setting = TestToolsHost.Options?.SuppressSpawns?.Value,
            server = confirmed,
            hooked = hooked < 0 ? (int?)null : hooked,
            removedConditions = removed,
            failures,
            lastError
        };
    }
}
