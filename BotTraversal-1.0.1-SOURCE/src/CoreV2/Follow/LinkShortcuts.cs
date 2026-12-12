#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC246: the link shortcuts of the Core v2 PIT followers (<see cref="LinkShortcutPolicy"/>). TrailHost asks
    /// <see cref="Wants"/> only where its order would be the plain follow (nothing owed, the plain way reaches the player);
    /// a yes becomes the existing chase over the links (PitTrailDriver), which the agent takes over at the link. Here: the
    /// two routes to the player (plain, and over the links the follower may use), the links on the route checked one by one,
    /// the follower's shortcut under way (kept with the looser bound, ended with the BT route), the links failed this raid,
    /// and the log (v2.pit.shortcut, v2.pit.shortcutLink, the summary's rc246).
    /// </summary>
    internal static class LinkShortcuts
    {
        private sealed class State
        {
            internal float NextCheckAt, EndedAt = float.NegativeInfinity, Since, Plain, Link;
            internal bool Active;
            internal string LastRefusal;
            internal int Crossed, Failed;
            internal readonly List<int> Edges = new List<int>(4);
        }

        private static readonly Dictionary<string, State> States = new Dictionary<string, State>(StringComparer.Ordinal);
        private static readonly HashSet<int> FailedLinks = new HashSet<int>();
        private static readonly Dictionary<int, int> CrossedLinks = new Dictionary<int, int>();   // RC259: full crossings this raid, by link
        private static readonly List<int> Used = new List<int>(8), Near = new List<int>(4);
        private static NavMeshPath plainPath, linkPath;

        internal static int Checks, Started, Kept, Ended, LinksCrossed, LinksFailed, ChainsUsed;
        internal static float SavedMetres;
        private static readonly Dictionary<string, int> Refusals = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> EndReasons = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>F12 "06b": on by default.</summary>
        internal static bool Enabled => global::BotTraversal.BotTraversalPlugin.PitLinkShortcuts?.Value ?? true;

        internal static void ResetRaid()
        {
            States.Clear(); FailedLinks.Clear(); CrossedLinks.Clear(); Refusals.Clear(); EndReasons.Clear();
            Checks = Started = Kept = Ended = LinksCrossed = LinksFailed = ChainsUsed = 0;
            SavedMetres = 0f;
        }

        internal static bool Active(BotOwner bot) => bot?.ProfileId != null && States.TryGetValue(bot.ProfileId, out State s) && s.Active;

        internal static string LastRefusalOf(BotOwner bot) => bot?.ProfileId != null && States.TryGetValue(bot.ProfileId, out State s) ? s.LastRefusal : null;

        private static State Of(BotOwner bot)
        {
            if (!States.TryGetValue(bot.ProfileId, out State s)) { s = new State(); States[bot.ProfileId] = s; }
            return s;
        }

        /// <summary>
        /// Nothing is owed and the plain way reaches the player: should the follower go over the links? True starts or keeps a
        /// shortcut (the order becomes the chase); false while one is under way ends it (PitTrailDriver releases the route).
        /// </summary>
        internal static bool Wants(BotOwner bot, Vector3 body, Vector3 target, float leaderPlanar, bool fighting, bool agentBusy, float now)
        {
            if (bot?.ProfileId == null) return false;
            State s = Of(bot);
            bool keeping = s.Active;
            if (now < s.NextCheckAt) return keeping;
            s.NextCheckAt = now + LinkShortcutPolicy.CheckSeconds;
            string why = LinkShortcutPolicy.StateRefusal(Enabled, false, fighting, PitTrailDriver.PolicyHoldOf(bot),
                !keeping && PitTrailDriver.Holds(bot), agentBusy, OwnLogic.Of(bot), leaderPlanar,
                !keeping && now - s.EndedAt < LinkShortcutPolicy.CooldownSeconds);
            float plain = float.NaN, link = float.NaN, entry = float.NaN;
            if (why == null) why = Route(bot, body, target, keeping, out plain, out link, out entry);
            Checks++;
            s.LastRefusal = why;
            if (why != null)
            {
                Refusals.TryGetValue(why, out int n); Refusals[why] = n + 1;
                return false;
            }
            s.Edges.Clear(); s.Edges.AddRange(Used);
            foreach (int id in Used)   // RC257: a leg chain's crossings are noted per leg
                if (LinkShortcutPolicy.ChainLink(id) && PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge c) && c?.Legs != null)
                    foreach (TraversalEdge leg in c.Legs) if (leg != null && !s.Edges.Contains(leg.Id)) s.Edges.Add(leg.Id);
            if (keeping) { Kept++; return true; }
            s.Active = true; s.Since = now; s.Plain = plain; s.Link = link; s.Crossed = s.Failed = 0;
            Started++;
            SavedMetres += plain - link;
            var edges = new List<object>(Used.Count);
            foreach (int id in Used)
                if (PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge e)) edges.Add(new { id, kind = e.Kind.ToString() });
            V2Log.Event("v2.pit.shortcut", bot, new
            {
                phase = "start", plain = Math.Round(plain, 1), links = Math.Round(link, 1), saved = Math.Round(plain - link, 1),
                entryAlong = Math.Round(entry, 1), leader = Math.Round(leaderPlanar, 1), edges, logic = OwnLogic.Of(bot)
            });
            return true;
        }

        /// <summary>The two routes to the player and the links on the shorter one; null when they make a shortcut.</summary>
        private static string Route(BotOwner bot, Vector3 body, Vector3 target, bool keeping, out float plain, out float link, out float entry)
        {
            plain = link = entry = float.NaN;
            Used.Clear();
            int areas = AgentHost.ShortcutAreas(bot);
            if (areas == 0) return "noLinks";
            if (!NavMesh.SamplePosition(body, out NavMeshHit from, 1.5f, NavMesh.AllAreas)) return "bodyOffNavMesh";
            if (!NavMesh.SamplePosition(target, out NavMeshHit to, 2.5f, NavMesh.AllAreas)) return "leaderOffNavMesh";
            if (plainPath == null) { plainPath = new NavMeshPath(); linkPath = new NavMeshPath(); }
            bool plainOk, linkOk;
            using (NavQueryObserver.Scope(0)) plainOk = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, plainPath);
            using (NavQueryObserver.Scope(areas)) linkOk = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, linkPath);
            bool plainComplete = plainOk && plainPath.status == NavMeshPathStatus.PathComplete;
            bool linkComplete = linkOk && linkPath.status == NavMeshPathStatus.PathComplete;
            if (plainComplete) plain = Length(plainPath.corners, int.MaxValue);
            if (linkComplete)
            {
                link = Length(linkPath.corners, int.MaxValue);
                PrivateLinkPublisher.LinksUsed(linkPath.corners, Used);
                entry = EntryAlong(linkPath.corners);
            }
            string why = LinkShortcutPolicy.RouteRefusal(plainComplete, plain, linkComplete, link, entry, keeping);
            if (why != null) return why;
            foreach (int id in Used)
            {
                bool published = PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge e) && e != null;
                string refusal = LinkShortcutPolicy.LinkRefusal(id, published, published && e.Trial, FailedLinks.Contains(id),
                    published && LegFailed(e));   // RC257: leg chains too
                if (refusal == null && LinkShortcutPolicy.ChainLink(id)) ChainsUsed++;
                if (refusal != null) return "link:" + refusal;
            }
            return null;
        }

        /// <summary>RC257: a leg of this leg chain failed this raid.</summary>
        private static bool LegFailed(TraversalEdge e)
        {
            if (e?.Legs == null) return false;
            foreach (TraversalEdge leg in e.Legs) if (leg != null && FailedLinks.Contains(leg.Id)) return true;
            return false;
        }

        /// <summary>The route's length to the first corner where one of its links starts (NaN: none).</summary>
        private static float EntryAlong(Vector3[] c)
        {
            if (c == null || Used.Count == 0) return float.NaN;
            float along = 0f;
            for (int i = 0; i < c.Length; i++)
            {
                if (i > 0) along += Vector3.Distance(c[i - 1], c[i]);
                Near.Clear();
                PrivateLinkPublisher.NearStarts(c[i], Near);
                foreach (int id in Near) if (Used.Contains(id)) return along;
            }
            return float.NaN;
        }

        private static float Length(Vector3[] c, int upTo)
        {
            float l = 0f;
            if (c == null) return l;
            for (int i = 1; i < c.Length && i <= upTo; i++) l += Vector3.Distance(c[i - 1], c[i]);
            return l;
        }

        /// <summary>The follower's BT route ended (PitTrailDriver.Release): its shortcut, if one was under way, is over.</summary>
        internal static void End(BotOwner bot, string why, float now)
        {
            if (bot?.ProfileId == null || !States.TryGetValue(bot.ProfileId, out State s) || !s.Active) return;
            s.Active = false; s.EndedAt = now;
            Ended++;
            string head = why ?? "ended";
            int colon = head.IndexOf(':');
            string key = colon > 0 && !head.StartsWith("shortcut", StringComparison.Ordinal) ? head.Substring(0, colon) : head;
            EndReasons.TryGetValue(key, out int n); EndReasons[key] = n + 1;
            V2Log.Event("v2.pit.shortcut", bot, new
            {
                phase = "end", why = head, seconds = Math.Round(now - s.Since, 2), crossed = s.Crossed, failed = s.Failed,
                plain = Math.Round(s.Plain, 1), links = Math.Round(s.Link, 1)
            });
        }

        /// <summary>A finished crossing of a published link (any bot): a failure takes it off the shortcuts for the raid.</summary>
        internal static void NoteOutcome(BotOwner bot, int edgeId, string outcome)
        {
            bool fails = LinkShortcutPolicy.FailsLink(outcome);
            if (fails && LinkShortcutPolicy.RegistryLink(edgeId)) FailedLinks.Add(edgeId);
            if (string.Equals(outcome, "crossed", StringComparison.Ordinal)) { CrossedLinks.TryGetValue(edgeId, out int c); CrossedLinks[edgeId] = c + 1; }   // RC259
            if (bot?.ProfileId == null || !States.TryGetValue(bot.ProfileId, out State s) || !s.Active || !s.Edges.Contains(edgeId)) return;
            if (fails) { s.Failed++; LinksFailed++; } else { s.Crossed++; LinksCrossed++; }
            V2Log.Event("v2.pit.shortcutLink", bot, new { edgeId, outcome, seconds = Math.Round(Time.time - s.Since, 2) });
        }

        /// <summary>RC258: a crossing of this published link failed this raid (collision yields keep off it too).</summary>
        internal static bool FailedThisRaid(int edgeId) => FailedLinks.Contains(edgeId);

        /// <summary>RC259: full crossings of this published link this raid (any bot).</summary>
        internal static int CrossedThisRaid(int edgeId) => CrossedLinks.TryGetValue(edgeId, out int c) ? c : 0;

        internal static void Drop(BotOwner bot)
        {
            if (bot?.ProfileId != null) States.Remove(bot.ProfileId);
        }

        internal static object Summary() => new
        {
            enabled = Enabled, checks = Checks, started = Started, kept = Kept, ended = Ended, endReasons = EndReasons,
            crossed = LinksCrossed, failed = LinksFailed, savedMetres = Math.Round(SavedMetres, 1), refusals = Refusals,
            failedLinks = FailedLinks.Count, chainsAllowed = ChainsUsed   // RC257: leg chains passed for a shortcut
        };
    }
}
