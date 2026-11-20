// RC173k: the public bridge for other mods (docs/CoreV2-Interfaces.md section 10, docs/Api-ForModAuthors.md).
// Everything else in Bot Traversal is internal. This namespace only grows: nothing here is renamed or removed.
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace BotTraversal.Api
{
    /// <summary>
    /// Bot Traversal's public API, version 1: read-only queries, crossing events and a per-bot suppression. Call it from
    /// the Unity main thread. Use it as a soft dependency: check that the plugin (GUID in <see cref="PluginGuid"/>) is loaded
    /// through BepInEx's Chainloader before you touch this type, or call it by reflection.
    /// </summary>
    public static class TraversalApi
    {
        /// <summary>
        /// Raised by one for every addition. Version 1: IsActive, IsTraversing, IsHandled, the two events, Suppress.
        /// Version 2 (RC173l): RegisterSimpleMover, RegisterMover (<see cref="ITraversalMover"/>), OpenPathScope.
        /// Version 3 (RC173u): IsPostureHeld; a registered mover that keeps writing Player.Move while suspended is disabled.
        /// </summary>
        public const int ApiVersion = 3;

        /// <summary>BepInEx plugin GUID of Bot Traversal.</summary>
        public const string PluginGuid = "bottraversal.standalone";

        /// <summary>Core v2 is on and private links are published in this raid.</summary>
        public static bool IsActive
        {
            get
            {
                try
                {
                    return global::BotTraversal.CoreV2.Host.CoreV2Host.Enabled && global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.Count > 0 &&
                           !global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.Disabled;
                }
                catch { return false; }
            }
        }

        /// <summary>Bot Traversal moves this bot's body right now (a crossing or its run-in / landing). Do not write its movement or look.</summary>
        public static bool IsTraversing(BotOwner bot)
        {
            try { return global::BotTraversal.CoreV2.Agent.AgentHost.HoldsBody(bot); } catch { return false; }
        }

        /// <summary>
        /// RC173u: Bot Traversal holds this bot's pose right now (a crouch passage, or the legacy follower's crouch). Do not
        /// change its pose (stand up, crouch, lie down); a pose write through BotOwner / BotMover is refused while it holds.
        /// </summary>
        public static bool IsPostureHeld(BotOwner bot)
        {
            try { return global::BotTraversal.CoreV2.Agent.MotionDriver.HoldsPose(bot) || global::BotTraversal.CoreV2.Agent.MotionDriver.HoldsFollowerPose(bot); }
            catch { return false; }
        }

        /// <summary>Bot Traversal works on this bot (waiting in line, walking to a link, crossing it). The body may still be yours while it walks.</summary>
        public static bool IsHandled(BotOwner bot)
        {
            try { return global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(bot); } catch { return false; }
        }

        /// <summary>A crossing began (the body is Bot Traversal's until <see cref="TraversalEnded"/>).</summary>
        public static event Action<BotOwner, TraversalInfo> TraversalStarted
        {
            add { ApiRegistry.Started.Add(value); }
            remove { ApiRegistry.Started.Remove(value); }
        }

        /// <summary>A crossing ended. The bool is true when the body got across.</summary>
        public static event Action<BotOwner, TraversalInfo, bool> TraversalEnded
        {
            add { ApiRegistry.Ended.Add(value); }
            remove { ApiRegistry.Ended.Remove(value); }
        }

        /// <summary>
        /// Ask Bot Traversal not to start anything new with this bot until the returned handle is disposed (a scripted
        /// scene, your own climbing). A crossing already under way is finished first. Handles of several callers add up;
        /// the bot is free again when the last one is disposed. All suppressions end with the raid.
        /// </summary>
        public static IDisposable Suppress(BotOwner bot, string reason)
        {
            string id = bot?.ProfileId;
            if (string.IsNullOrEmpty(id)) return ApiRegistry.Nothing;
            return ApiRegistry.Suppress(id, string.IsNullOrEmpty(reason) ? "external" : reason);
        }

        /// <summary>A <see cref="Suppress"/> handle for this bot is still open.</summary>
        public static bool IsSuppressed(BotOwner bot) => ApiRegistry.ReasonOf(bot?.ProfileId) != null;

        // ---------------- version 2 (RC173l): movers of other mods ----------------

        /// <summary>Where this bot is going now (false: nowhere).</summary>
        public delegate bool TryGetDestination(BotOwner bot, out Vector3 destination);

        /// <summary>
        /// Register a mod that moves bots by itself and gives only its destination. Bot Traversal plans the way to that
        /// destination over its links for each bot <paramref name="drives"/> claims (F12 07 = AllNonPit picks the bot as for any
        /// brain); your own path queries keep the plain NavMesh. Near a link Bot Traversal calls <paramref name="suspend"/>
        /// (stop writing movement, keep your goal); when it lets go it calls <paramref name="resume"/> with where the bot stands
        /// (walk on from there). A callback that throws disables the registration for the session. Dispose the handle to unregister.
        /// Invalid or duplicate ids (1 - 64 characters, no control characters) are refused: the returned handle does nothing.
        /// </summary>
        public static IDisposable RegisterSimpleMover(string moverId, Func<BotOwner, bool> drives, TryGetDestination getDestination,
                                                      Action<BotOwner> suspend, Action<BotOwner, Vector3> resume)
        {
            try { return ExternalMovers.RegisterSimple(moverId, drives, getDestination, suspend, resume); }
            catch { return ApiRegistry.Nothing; }
        }

        /// <summary>
        /// Register a mod with its own path for each bot it drives: Bot Traversal reads the path (<see cref="ITraversalMover.TryGetActivePath"/>)
        /// and crosses the links on it. Your queries see the links only inside <see cref="OpenPathScope"/> and inside Bot Traversal's
        /// own calls into you (ResumeAt / ResumeToDestination / Repath). Same protection and handle as <see cref="RegisterSimpleMover"/>.
        /// </summary>
        public static IDisposable RegisterMover(ITraversalMover mover)
        {
            try { return ExternalMovers.RegisterFull(mover); }
            catch { return ApiRegistry.Nothing; }
        }

        /// <summary>
        /// For a mover registered with <see cref="RegisterMover"/> that drives this bot: NavMesh.CalculatePath calls made inside
        /// the using block may plan over the links this bot may use now. Dispose it in the same frame (a using block). Anything
        /// else (no such mover, Bot Traversal holds the body, no links for this bot now) gets a handle that does nothing.
        /// </summary>
        public static IDisposable OpenPathScope(BotOwner bot)
        {
            try { return ExternalMovers.OpenPathScope(bot); }
            catch { return ApiRegistry.Nothing; }
        }
    }

    /// <summary>
    /// A mover with its own path (<see cref="TraversalApi.RegisterMover"/>). Called from the Unity main thread; every member
    /// runs inside a try - one that throws disables the registration for the session.
    /// </summary>
    public interface ITraversalMover
    {
        /// <summary>A stable id: 1 - 64 characters, no control characters.</summary>
        string Id { get; }

        /// <summary>This mover moves this bot now.</summary>
        bool Drives(BotOwner bot);

        /// <summary>
        /// The bot's current path: its corners, the corner it walks to, its destination, and a revision that changes whenever
        /// the path changes (the same revision is read as the same path).
        /// </summary>
        bool TryGetActivePath(BotOwner bot, out Vector3[] corners, out int currentIndex, out Vector3 destination, out int revision);

        /// <summary>Raise it when a bot's path changed (optional: the revision is what counts).</summary>
        event Action<BotOwner> PathChanged;

        /// <summary>Bot Traversal takes the body: stop writing movement and look, keep the path and the goal.</summary>
        void Suspend(BotOwner bot);

        /// <summary>Go on along the path of this revision from this corner. False: Bot Traversal calls <see cref="ResumeToDestination"/>.</summary>
        bool ResumeAt(BotOwner bot, int revision, int cornerIndexAfter);

        /// <summary>Plan again from where the bot stands to this destination and walk on.</summary>
        void ResumeToDestination(BotOwner bot, Vector3 destination);

        /// <summary>After a failed crossing: plan the current path again with this area mask (the failed link's class is out of it).</summary>
        bool Repath(BotOwner bot, int areaMask);
    }

    /// <summary>What Bot Traversal crosses (the events' argument).</summary>
    public struct TraversalInfo
    {
        /// <summary>"WalkThrough", "PhysicalCorridor", "DropDown", "Vault", "Climb" or "Jump".</summary>
        public string Kind;
        /// <summary>Where the crossing starts (the staging point) and ends (the settle point).</summary>
        public Vector3 Entry, Exit;
        /// <summary>A rough expectation, for timeouts of your own (seconds).</summary>
        public float ExpectedSeconds;
        /// <summary>Bot Traversal's link number (kept from raid to raid; negative or above 1000000: a link of this raid only).</summary>
        public int LinkId;
    }

    /// <summary>
    /// RC173k: the API's own state, kept apart from Unity so it is tested offline: the subscribers (a subscriber that throws
    /// is removed and counted, it never breaks a crossing) and the suppression handles per bot.
    /// </summary>
    internal static class ApiRegistry
    {
        internal static readonly List<Action<BotOwner, TraversalInfo>> Started = new List<Action<BotOwner, TraversalInfo>>();
        internal static readonly List<Action<BotOwner, TraversalInfo, bool>> Ended = new List<Action<BotOwner, TraversalInfo, bool>>();
        private static readonly Dictionary<string, List<Handle>> Holds = new Dictionary<string, List<Handle>>();

        internal static int StartedRaised, EndedRaised, SubscriberFaults, SuppressionsOpened, SuppressionsClosed, Refusals;
        internal static string LastFault;

        internal static readonly IDisposable Nothing = new Handle(null, null);

        internal sealed class Handle : IDisposable
        {
            internal readonly string Id, Reason;
            internal bool Closed;
            internal Handle(string id, string reason) { Id = id; Reason = reason; }
            public void Dispose() { if (!Closed && Id != null) Close(this); Closed = true; }
        }

        internal static IDisposable Suppress(string id, string reason)
        {
            var h = new Handle(id, reason);
            if (!Holds.TryGetValue(id, out List<Handle> list)) Holds[id] = list = new List<Handle>();
            list.Add(h);
            SuppressionsOpened++;
            return h;
        }

        private static void Close(Handle h)
        {
            if (!Holds.TryGetValue(h.Id, out List<Handle> list)) return;
            if (list.Remove(h)) SuppressionsClosed++;
            if (list.Count == 0) Holds.Remove(h.Id);
        }

        /// <summary>The reason of the oldest open handle for this profile id, or null.</summary>
        internal static string ReasonOf(string id)
            => id != null && Holds.TryGetValue(id, out List<Handle> list) && list.Count > 0 ? list[0].Reason : null;

        internal static int OpenFor(string id) => id != null && Holds.TryGetValue(id, out List<Handle> list) ? list.Count : 0;

        internal static int Open { get { int n = 0; foreach (var l in Holds.Values) n += l.Count; return n; } }

        internal static void RaiseStarted(BotOwner bot, TraversalInfo info)
        {
            StartedRaised++;
            for (int i = Started.Count - 1; i >= 0; i--)
            {
                var s = Started[i];
                try { s(bot, info); }
                catch (Exception ex) { Fault(ex); Started.RemoveAt(i); }
            }
        }

        internal static void RaiseEnded(BotOwner bot, TraversalInfo info, bool ok)
        {
            EndedRaised++;
            for (int i = Ended.Count - 1; i >= 0; i--)
            {
                var s = Ended[i];
                try { s(bot, info, ok); }
                catch (Exception ex) { Fault(ex); Ended.RemoveAt(i); }
            }
        }

        private static void Fault(Exception ex)
        {
            SubscriberFaults++;
            LastFault = ex.GetType().Name + ": " + ex.Message;
        }

        /// <summary>A new raid: every suppression ends (its bots are gone); the subscribers stay.</summary>
        internal static void ResetRaid()
        {
            foreach (var list in Holds.Values) foreach (Handle h in list) h.Closed = true;
            Holds.Clear();
            StartedRaised = EndedRaised = SubscriberFaults = SuppressionsOpened = SuppressionsClosed = Refusals = 0;
            LastFault = null;
        }

        /// <summary>RC173k: v2.api.summary / the agent summary.</summary>
        internal static object Summary() => new
        {
            version = TraversalApi.ApiVersion, startedSubscribers = Started.Count, endedSubscribers = Ended.Count,
            started = StartedRaised, ended = EndedRaised, subscriberFaults = SubscriberFaults, lastFault = LastFault,
            suppressionsOpen = Open, suppressionsOpened = SuppressionsOpened, suppressionsClosed = SuppressionsClosed, refusals = Refusals
        };
    }
}
