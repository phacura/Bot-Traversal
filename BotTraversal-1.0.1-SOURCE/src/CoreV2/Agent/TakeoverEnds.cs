#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC222 pure rules. Raid 20261205-140439 (factory, RC221): the agents found a link on SAIN's own route 14 times, one
    /// crossing started, and the other 13 ended before it with no event - nothing told a route SAIN dropped (it re-planned
    /// or stood to shoot) from a timeout or the bot's own AI. A general bot's takeover that ends before its crossing starts
    /// is now counted by reason and by whose route it was, and the first ones of a raid are written as events.
    /// </summary>
    internal static class TakeoverEndPolicy
    {
        /// <summary>Events per raid; the counts go on after that.</summary>
        internal const int MaxEvents = 40;
        internal const int MaxReasonLength = 48;

        /// <summary>Counted: a general bot's takeover, its crossing not started, ended from the states before the crossing.</summary>
        internal static bool Counts(bool general, bool started, string fromState)
            => general && !started && (fromState == "Tracking" || fromState == "Queue" || fromState == "Approach");

        /// <summary>The reason as counted (empty: unknown; long ones cut).</summary>
        internal static string Reason(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return "unknown";
            return reason.Length > MaxReasonLength ? reason.Substring(0, MaxReasonLength) : reason;
        }

        /// <summary>Whose route the agent took over: an external mover's, SAIN's, ORBIT's, BotMover's, or none.</summary>
        internal static string Route(bool any, bool external, bool sain, bool orbit)
            => !any ? "none" : external ? "external" : sain ? "sain" : orbit ? "orbit" : "botMover";

        internal static bool WriteEvent(int written) => written < MaxEvents;
    }

    /// <summary>RC222: the counts and the events of general takeovers that ended before their crossing started.</summary>
    internal static class TakeoverEnds
    {
        private static readonly Dictionary<string, int> ByReason = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> ByRoute = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> SainByReason = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static int Ends, Events;

        internal static void Note(BotOwner bot, int edgeId, string from, string reason, string route, float toStaging, float seconds,
            bool sainDrives, bool routeNow, bool linkOnRoute)
        {
            string r = TakeoverEndPolicy.Reason(reason);
            Ends++;
            Add(ByReason, r);
            Add(ByRoute, route ?? "none");
            if (route == "sain") Add(SainByReason, r);
            if (!TakeoverEndPolicy.WriteEvent(Events)) return;
            Events++;
            V2Log.Event("v2.general.takeoverEnd", bot, new
            {
                edgeId, from, reason = r, route, toStaging = Math.Round(toStaging, 2), seconds = Math.Round(seconds, 2),
                sainDrives, routeNow, linkOnRoute
            });
        }

        private static void Add(Dictionary<string, int> d, string key)
        {
            d.TryGetValue(key, out int n);
            d[key] = n + 1;
        }

        internal static void ResetRaid()
        {
            ByReason.Clear(); ByRoute.Clear(); SainByReason.Clear();
            Ends = Events = 0;
        }

        internal static object Summary() => new
        {
            ends = Ends, events = Events, byReason = new Dictionary<string, int>(ByReason), byRoute = new Dictionary<string, int>(ByRoute),
            sainByReason = new Dictionary<string, int>(SainByReason)
        };
    }
}
