#nullable disable
// RC173l: the movers other mods register through TraversalApi.RegisterSimpleMover / RegisterMover
// (docs/CoreV2-Interfaces.md section 10, docs/Api-ForModAuthors.md). Internal: only TraversalApi is public.
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.Api
{
    /// <summary>RC173l: the route an agent reads for a bot an external mover drives (AgentRoute's route object).</summary>
    internal sealed class ExternalRoute
    {
        internal ExternalMovers.Registration Owner;
        internal string BotId;
        internal int Revision;
        internal Vector3 Destination;
    }

    /// <summary>
    /// RC173l: the registered external movers. A bot an external mover drives is a general bot like any other (F12 07 =
    /// AllNonPit picks it); the agent reads the external route before ORBIT's and BotMover's (the external mover usually pauses
    /// BotMover). Simple mover: BT plans the way to the mover's destination itself, with the links this bot may use, and the
    /// mover's own queries never see a link (GeneralBots.OwnPathAreas is 0 for it), so it cannot leak. Full mover: its active
    /// path is read as it is; its queries see the links only inside TraversalApi.OpenPathScope and BT's own calls into it.
    /// When BT takes the body (Approach .. Exit / Recover) the mover is told Suspend once; when BT lets go, Resume once
    /// (ApiPolicy.Sync). Every callback runs in a try: one that throws disables its registration for the session, and the
    /// bots it drove go back to "no external mover".
    /// </summary>
    internal static class ExternalMovers
    {
        internal sealed class Registration : IDisposable
        {
            internal readonly string Id;
            internal readonly bool Simple;
            internal Func<BotOwner, bool> DrivesFn;
            internal TraversalApi.TryGetDestination DestinationFn;
            internal Action<BotOwner> SuspendFn;
            internal Action<BotOwner, Vector3> ResumeFn;
            internal ITraversalMover Mover;
            internal Action<BotOwner> PathChangedHandler;
            internal bool Removed, Disabled;
            internal string Fault;
            internal int Suspends, Resumes, ResumesAt, ResumesAtRefused, ResumesToDestination, Repaths, Routes, PlanFailures, PathChanges, Takeovers, Scopes;
            internal string Assembly;   // RC173u rule 1: the registering mod's assembly (MoverWritePolicy.AssemblyOf)
            internal int WritesRefused, WriteViolations;   // RC173u rule 1

            internal Registration(string id, bool simple) { Id = id; Simple = simple; }
            internal bool Enabled => !Removed && !Disabled;
            public void Dispose() => Remove(this);
        }

        private sealed class BotState
        {
            internal BotOwner Bot;
            internal int SyncedFrame = -1;
            // the frame's driver (Drives is asked once a frame)
            internal int DriverFrame = -1;
            internal Registration Driver;
            // suspended by, and how to hand back
            internal Registration Suspender;
            internal bool ResumePending, ResumeToDestination, DetourPending;
            internal int ResumeCorner = -1, ResumeRevision;
            // the route: a simple mover's way planned by BT, a full mover's path kept while its revision stays
            internal ExternalRoute Route;
            internal Vector3[] Corners;
            internal V3[] Pure;
            internal int Index = 1, Revisions;
            internal float PlannedAt = -100f;
            internal bool PlanFailed;
        }

        private static readonly List<Registration> Registrations = new List<Registration>();
        private static readonly Dictionary<string, BotState> Bots = new Dictionary<string, BotState>(StringComparer.Ordinal);
        private static readonly NavMeshPath Scratch = new NavMeshPath();
        private static readonly List<BotState> Leftovers = new List<BotState>();

        internal static int Registered, Refused, Faults, ScopeRefusals;
        internal static string LastFault;

        internal static bool Any => Registrations.Count > 0;

        // ---------------- registration ----------------

        internal static IDisposable RegisterSimple(string id, Func<BotOwner, bool> drives, TraversalApi.TryGetDestination destination,
                                                   Action<BotOwner> suspend, Action<BotOwner, Vector3> resume)
        {
            if (drives == null || destination == null || suspend == null || resume == null || !Free(id)) { Refused++; return ApiRegistry.Nothing; }
            var r = new Registration(id, true) { DrivesFn = drives, DestinationFn = destination, SuspendFn = suspend, ResumeFn = resume };
            r.Assembly = MoverWritePolicy.AssemblyOf(null, suspend.Method);   // RC173u rule 1
            return Add(r);
        }

        internal static IDisposable RegisterFull(ITraversalMover mover)
        {
            string id;
            try { id = mover?.Id; } catch { id = null; }
            if (mover == null || !Free(id)) { Refused++; return ApiRegistry.Nothing; }
            var r = new Registration(id, false) { Mover = mover };
            r.Assembly = MoverWritePolicy.AssemblyOf(mover.GetType(), null);   // RC173u rule 1
            r.PathChangedHandler = b => { r.PathChanges++; Invalidate(b); };
            try { mover.PathChanged += r.PathChangedHandler; }
            catch (Exception ex) { Refused++; Note(r, ex, "PathChanged.add"); return ApiRegistry.Nothing; }
            return Add(r);
        }

        /// <summary>A valid id no enabled registration uses (a disabled or removed one of the same id is replaced).</summary>
        private static bool Free(string id)
        {
            if (!ApiPolicy.ValidMoverId(id)) return false;
            foreach (Registration r in Registrations) if (r.Enabled && string.Equals(r.Id, id, StringComparison.Ordinal)) return false;
            return true;
        }

        private static IDisposable Add(Registration r)
        {
            Registrations.RemoveAll(x => !x.Enabled && string.Equals(x.Id, r.Id, StringComparison.Ordinal));
            Registrations.Add(r);
            Registered++;
            ClearDriverCache();
            Core.Logger.Instance?.LogInfo("[BT][API] mover registered: " + r.Id + (r.Simple ? " (simple)" : " (full)"));
            return r;
        }

        private static void Remove(Registration r)
        {
            if (r == null || r.Removed) return;
            r.Removed = true;
            if (r.Mover != null && r.PathChangedHandler != null) { try { r.Mover.PathChanged -= r.PathChangedHandler; } catch { } }
            ClearDriverCache();
        }

        private static void Disable(Registration r, Exception ex, string where)
        {
            if (r == null || r.Disabled) return;
            r.Disabled = true;
            Note(r, ex, where);
            if (r.Mover != null && r.PathChangedHandler != null) { try { r.Mover.PathChanged -= r.PathChangedHandler; } catch { } }
            ClearDriverCache();
            Core.Logger.Instance?.LogWarning("[BT][API] mover " + r.Id + " disabled: " + r.Fault);
            try { Runtime.WriteDiagnosticsV2Event("v2.api.moverDisabled", null, new { id = r.Id, simple = r.Simple, fault = r.Fault }); } catch { }
        }

        private static void Note(Registration r, Exception ex, string where)
        {
            Faults++;
            r.Fault = where + ": " + ex.GetType().Name + ": " + ex.Message;
            LastFault = r.Id + " " + r.Fault;
        }

        private static void ClearDriverCache() { foreach (BotState s in Bots.Values) s.DriverFrame = -1; }

        private static BotState Find(BotOwner bot)
            => bot?.ProfileId != null && Bots.TryGetValue(bot.ProfileId, out BotState s) ? s : null;

        private static BotState Get(BotOwner bot)
        {
            if (!Bots.TryGetValue(bot.ProfileId, out BotState s)) Bots[bot.ProfileId] = s = new BotState();
            s.Bot = bot;
            return s;
        }

        private static void Invalidate(BotOwner bot)
        {
            BotState s = Find(bot);
            if (s != null) s.DriverFrame = -1;
        }

        // ---------------- who drives ----------------

        /// <summary>The first enabled registration that drives this bot (asked once a frame), or null.</summary>
        internal static Registration DriverOf(BotOwner bot)
        {
            if (Registrations.Count == 0 || bot?.ProfileId == null) return null;
            BotState s = Get(bot);
            int frame = Time.frameCount;
            if (s.DriverFrame == frame) return s.Driver != null && s.Driver.Enabled ? s.Driver : null;
            s.DriverFrame = frame;
            s.Driver = null;
            for (int i = 0; i < Registrations.Count; i++)
            {
                Registration r = Registrations[i];
                if (!r.Enabled) continue;
                bool d;
                try { d = r.Simple ? r.DrivesFn(bot) : r.Mover.Drives(bot); }
                catch (Exception ex) { Disable(r, ex, "Drives"); continue; }
                if (d) { s.Driver = r; break; }
            }
            return s.Driver;
        }

        /// <summary>A simple mover drives this bot: its own path queries never see a link (GeneralBots.OwnPathAreas).</summary>
        internal static bool SimpleDrives(BotOwner bot) => Registrations.Count > 0 && DriverOf(bot)?.Simple == true;

        // ---------------- the route ----------------

        internal static bool TryGetRoute(BotOwner bot, out object route, out Vector3[] corners, out int index)
        {
            route = null; corners = null; index = -1;
            Registration r = DriverOf(bot);
            if (r == null) return false;
            return r.Simple ? SimpleRoute(bot, r, Get(bot), out route, out corners, out index) : FullRoute(bot, r, Get(bot), out route, out corners, out index);
        }

        private static bool SimpleRoute(BotOwner bot, Registration r, BotState s, out object route, out Vector3[] corners, out int index)
        {
            route = null; corners = null; index = -1;
            Vector3 destination;
            bool have;
            try { have = r.DestinationFn(bot, out destination); }
            catch (Exception ex) { Disable(r, ex, "GetDestination"); return false; }
            float now = Time.time;
            bool busy = AgentHost.IsBusy(bot);
            if (!have) { if (!busy) Drop(s); return s.Route != null && s.Route.Owner == r && Out(s, bot, out route, out corners, out index); }
            Vector3 body = bot.Position;
            bool haveRoute = s.Route != null && s.Route.Owner == r && s.Corners != null;
            float moved = haveRoute ? Vector3.Distance(destination, s.Route.Destination) : float.NaN;
            float off = haveRoute ? ApiPolicy.DistanceToRoute(s.Pure, V(body)) : float.NaN;
            float age = haveRoute ? now - s.PlannedAt : float.NaN;
            if (ApiPolicy.SimpleRouteStale(haveRoute, busy, moved, off, age))
            {
                if (!haveRoute && s.PlanFailed && now - s.PlannedAt < 1f) return false;   // a failed plan is tried again a second later
                if (!Plan(bot, r, s, body, destination, now)) { if (!busy) Drop(s); return false; }
            }
            return Out(s, bot, out route, out corners, out index);
        }

        private static bool Out(BotState s, BotOwner bot, out object route, out Vector3[] corners, out int index)
        {
            s.Index = ApiPolicy.CornerIndex(s.Pure, V(bot.Position), s.Index);
            route = s.Route; corners = s.Corners; index = s.Index;
            return s.Route != null && s.Corners != null && s.Index >= 0;
        }

        private static void Drop(BotState s) { s.Route = null; s.Corners = null; s.Pure = null; s.Index = 1; }

        /// <summary>BT's own way to the simple mover's destination, over the links this bot may use now (none: no route).</summary>
        private static bool Plan(BotOwner bot, Registration r, BotState s, Vector3 body, Vector3 destination, float now)
        {
            s.PlannedAt = now;
            s.PlanFailed = true;
            try
            {
                int areas = AgentHost.VisibleAreas(bot, false);
                if (areas == 0) return false;
                int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
                Vector3 from = NavMesh.SamplePosition(body, out NavMeshHit a, 1f, plain) ? a.position : body;
                Vector3 to = NavMesh.SamplePosition(destination, out NavMeshHit b, 2f, plain) ? b.position : destination;
                bool ok;
                using (NavQueryObserver.Scope(areas)) ok = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, Scratch);
                if (!ok || Scratch.status == NavMeshPathStatus.PathInvalid) { r.PlanFailures++; return false; }
                Vector3[] c = Scratch.corners;   // a new array: a new route for the agent
                if (c == null || c.Length < 2) { r.PlanFailures++; return false; }
                var pure = new V3[c.Length];
                for (int i = 0; i < c.Length; i++) pure[i] = V(c[i]);
                s.Corners = c; s.Pure = pure; s.Index = 1;
                s.Route = new ExternalRoute { Owner = r, BotId = bot.ProfileId, Revision = ++s.Revisions, Destination = destination };
                s.PlanFailed = false;
                r.Routes++;
                return true;
            }
            catch { r.PlanFailures++; return false; }
        }

        private static bool FullRoute(BotOwner bot, Registration r, BotState s, out object route, out Vector3[] corners, out int index)
        {
            route = null; corners = null; index = -1;
            Vector3[] c; int i; Vector3 destination; int revision;
            try { if (!r.Mover.TryGetActivePath(bot, out c, out i, out destination, out revision)) return false; }
            catch (Exception ex) { Disable(r, ex, "TryGetActivePath"); return false; }
            if (c == null || c.Length == 0) return false;
            // the same revision is the same route for the agent (a mover may hand out a fresh copy of its corners every call)
            if (s.Route == null || s.Route.Owner != r || s.Route.Revision != revision || s.Corners == null || s.Corners.Length != c.Length)
            {
                s.Corners = (Vector3[])c.Clone();
                s.Pure = null;
                s.Route = new ExternalRoute { Owner = r, BotId = bot.ProfileId, Revision = revision, Destination = destination };
                r.Routes++;
            }
            s.Route.Destination = destination;
            route = s.Route; corners = s.Corners;
            index = Math.Max(0, Math.Min(i, s.Corners.Length - 1));
            return true;
        }

        internal static Vector3? Destination(ExternalRoute route) => route?.Destination;

        internal static void NoteTakeover(ExternalRoute route) { if (route?.Owner != null) route.Owner.Takeovers++; }

        // ---------------- the hand-back ----------------

        /// <summary>The agent's Rejoin: the mover goes on from the corner after the link (a full mover), or from where the body stands.</summary>
        internal static bool AdvanceCorner(BotOwner bot, ExternalRoute route, Vector3[] corners, int startIndex)
        {
            if (bot?.ProfileId == null || route?.Owner == null) return false;
            BotState s = Get(bot);
            s.ResumePending = true;
            s.ResumeToDestination = false;
            s.ResumeRevision = route.Revision;
            s.ResumeCorner = route.Owner.Simple ? -1 : ApiPolicy.ResumeCorner(startIndex, corners != null ? corners.Length : 0);
            return true;
        }

        /// <summary>The agent asks for the destination again (Rejoin's second strategy, a detour, a look back).</summary>
        internal static bool Reissue(BotOwner bot, ExternalRoute route)
        {
            if (bot?.ProfileId == null || route?.Owner == null || !route.Owner.Enabled) return false;
            BotState s = Get(bot);
            if (route.Owner.Simple) Drop(s);   // planned again from where the body stands
            if (s.Suspender == null)
            {
                // not suspended (a look back after the hand-back): the mover is told now
                Resume(bot, route.Owner, s, true);
                return true;
            }
            s.ResumePending = true;
            s.ResumeToDestination = true;
            return true;
        }

        /// <summary>A detour: a full mover is asked to plan again with the links this bot may still use (the failed class cools).</summary>
        internal static void NoteDetour(BotOwner bot)
        {
            BotState s = Find(bot);
            if (s != null && s.Suspender != null && !s.Suspender.Simple) s.DetourPending = true;
        }

        /// <summary>After the agents' tick: Suspend / Resume each driven bot once per change (ApiPolicy.Sync).</summary>
        internal static void Tick(List<BotOwner> roster)
        {
            SweepGuards();   // RC173u rule 1
            if (Registrations.Count == 0 && Bots.Count == 0) return;
            int frame = Time.frameCount;
            if (roster != null)
                foreach (BotOwner bot in roster)
                {
                    if (bot?.ProfileId == null) continue;
                    BotState s = Find(bot);
                    bool holds = AgentHost.HoldsBody(bot);
                    if (s == null && (!holds || Registrations.Count == 0)) continue;
                    Sync(bot, s ?? Get(bot), holds, frame);
                }
            // a suspended bot that left the roster (dead, despawned, out of range, scope off) is handed back too
            Leftovers.Clear();
            foreach (BotState s in Bots.Values) if (s.Suspender != null && s.SyncedFrame != frame) Leftovers.Add(s);
            foreach (BotState s in Leftovers)
            {
                bool alive = s.Bot != null && !s.Bot.IsDead;
                if (!alive) { Forget(s); continue; }
                Sync(s.Bot, s, AgentHost.HoldsBody(s.Bot), frame);
            }
        }

        private static void Sync(BotOwner bot, BotState s, bool holdsBody, int frame)
        {
            s.SyncedFrame = frame;
            bool suspended = s.Suspender != null;
            Registration r = suspended ? s.Suspender : holdsBody ? DriverOf(bot) : null;
            switch (ApiPolicy.Sync(suspended, holdsBody, r != null, r == null || r.Enabled))
            {
                case ApiPolicy.MoverSync.Suspend:
                    s.Suspender = r;
                    s.ResumePending = s.ResumeToDestination = s.DetourPending = false;
                    s.ResumeCorner = -1;
                    r.Suspends++;
                    try { if (r.Simple) r.SuspendFn(bot); else r.Mover.Suspend(bot); }
                    catch (Exception ex) { Disable(r, ex, "Suspend"); Forget(s); return; }
                    Guard(bot, r);   // RC173u rule 1: its own Player.Move writes are refused until Bot Traversal lets go
                    Runtime.WriteDiagnosticsV2Event("v2.api.moverSuspend", bot, new { id = r.Id, simple = r.Simple });
                    return;
                case ApiPolicy.MoverSync.Resume:
                    Resume(bot, r, s, s.ResumeToDestination || !s.ResumePending);
                    Forget(s);
                    return;
                case ApiPolicy.MoverSync.Forget:
                    Forget(s);
                    return;
            }
        }

        // ---------------- RC173u rule 1: Player.Move from a suspended mover (MoverWriteGuard) ----------------

        private sealed class GuardEntry
        {
            internal BotOwner Bot;
            internal Registration Mover;
            internal float Since;
            internal int Violations;
        }

        private static readonly Dictionary<int, GuardEntry> Guarded = new Dictionary<int, GuardEntry>();
        private static readonly List<int> GuardGone = new List<int>();
        internal static long MoveWritesRefused;
        internal static int MoveViolations, MoveDisables;

        internal static bool AnyGuarded => Guarded.Count > 0;

        private static void Guard(BotOwner bot, Registration r)
        {
            Player p = bot?.GetPlayer;
            if (p == null || r == null || string.IsNullOrEmpty(r.Assembly) || !MoverWriteGuard.Installed) return;
            Guarded[p.GetInstanceID()] = new GuardEntry { Bot = bot, Mover = r, Since = Time.time };
        }

        private static void Unguard(BotOwner bot)
        {
            Player p = bot?.GetPlayer;
            if (p != null && Guarded.Count > 0) Guarded.Remove(p.GetInstanceID());
        }

        /// <summary>
        /// A Player.Move write: false (skip it) when it comes from the mover suspended on this bot while Bot Traversal holds
        /// the body. A registration disabled for its writes keeps its bot guarded until Bot Traversal lets go of the body.
        /// </summary>
        internal static bool AllowMoveWrite(Player player)
        {
            if (player == null || !Guarded.TryGetValue(player.GetInstanceID(), out GuardEntry g)) return true;
            if (g.Bot == null || g.Bot.IsDead || !AgentHost.HoldsBody(g.Bot)) { Guarded.Remove(player.GetInstanceID()); return true; }
            if (!MoverWritePolicy.FromMover(MotionDriver.WriterSource(), g.Mover.Assembly)) return true;
            MoveWritesRefused++;
            g.Mover.WritesRefused++;
            if (MoverWritePolicy.Counts(Time.time - g.Since)) { g.Violations++; g.Mover.WriteViolations++; MoveViolations++; }
            if (g.Mover.Enabled && MoverWritePolicy.Disable(g.Violations))
            {
                MoveDisables++;
                Disable(g.Mover, new InvalidOperationException("Player.Move written " + g.Violations + " times while suspended"), "movedWhileSuspended");
                try { Runtime.WriteDiagnosticsV2Event("v2.api.moverWrites", g.Bot, new { id = g.Mover.Id, refused = g.Mover.WritesRefused, violations = g.Violations }); } catch { }
            }
            return false;
        }

        /// <summary>Guards whose bot Bot Traversal no longer holds (checked once a tick; the prefix also checks).</summary>
        private static void SweepGuards()
        {
            if (Guarded.Count == 0) return;
            GuardGone.Clear();
            foreach (var kv in Guarded) if (kv.Value.Bot == null || kv.Value.Bot.IsDead || !AgentHost.HoldsBody(kv.Value.Bot)) GuardGone.Add(kv.Key);
            foreach (int id in GuardGone) Guarded.Remove(id);
        }

        private static void Forget(BotState s)
        {
            if (s.Suspender != null && s.Suspender.Enabled) Unguard(s.Bot);   // RC173u: a hand-back ends the guard (a disabled mover stays guarded)
            s.Suspender = null;
            s.ResumePending = s.ResumeToDestination = s.DetourPending = false;
            s.ResumeCorner = -1;
        }

        private static void Resume(BotOwner bot, Registration r, BotState s, bool toDestination)
        {
            if (r == null || !r.Enabled) return;
            r.Resumes++;
            string how;
            try
            {
                if (r.Simple)
                {
                    how = "resume";
                    r.ResumeFn(bot, bot.Position);
                }
                else
                {
                    // the mover's own re-plan sees the links this bot may still use (the class of a failed link cools)
                    using (NavQueryObserver.Scope(AgentHost.VisibleAreas(bot, false)))
                    {
                        how = "toDestination";
                        if (s.DetourPending)
                        {
                            int mask = (NavMesh.AllAreas & ~LinkRules.AllAreasMask) | AgentHost.VisibleAreas(bot, false);
                            r.Repaths++;
                            if (r.Mover.Repath(bot, mask)) how = "repath";
                        }
                        if (how != "repath" && !toDestination && s.ResumeCorner >= 0)
                        {
                            r.ResumesAt++;
                            if (r.Mover.ResumeAt(bot, s.ResumeRevision, s.ResumeCorner)) how = "resumeAt";
                            else r.ResumesAtRefused++;
                        }
                        if (how == "toDestination")
                        {
                            r.ResumesToDestination++;
                            Vector3 dest = s.Route != null && s.Route.Owner == r ? s.Route.Destination : bot.Position;
                            r.Mover.ResumeToDestination(bot, dest);
                        }
                    }
                }
            }
            catch (Exception ex) { Disable(r, ex, "Resume"); return; }
            Runtime.WriteDiagnosticsV2Event("v2.api.moverResume", bot, new { id = r.Id, simple = r.Simple, how, corner = s.ResumeCorner });
        }

        // ---------------- a full mover's own queries ----------------

        private sealed class PathScopeHandle : IDisposable
        {
            private bool open;
            internal PathScopeHandle() { open = true; }
            public void Dispose() { if (open) { open = false; NavQueryObserver.PopScope(); } }
        }

        /// <summary>TraversalApi.OpenPathScope: the links this bot may use, for a full mover that drives it (not while BT holds the body).</summary>
        internal static IDisposable OpenPathScope(BotOwner bot)
        {
            Registration r = DriverOf(bot);
            if (r == null || r.Simple || AgentHost.HoldsBody(bot)) { ScopeRefusals++; return ApiRegistry.Nothing; }
            int areas = GeneralBots.OwnPathAreas(bot);
            if (areas == 0 || !NavQueryObserver.PushScope(areas)) { ScopeRefusals++; return ApiRegistry.Nothing; }
            r.Scopes++;
            return new PathScopeHandle();
        }

        // ---------------- raid ----------------

        /// <summary>A new raid: the bots are gone (nothing is resumed); the registrations stay.</summary>
        internal static void ResetRaid()
        {
            Bots.Clear();
            Leftovers.Clear();
            ScopeRefusals = 0;
            foreach (Registration r in Registrations)
            {
                r.Suspends = r.Resumes = r.ResumesAt = r.ResumesAtRefused = r.ResumesToDestination = r.Repaths = r.Routes = r.PlanFailures = r.PathChanges = r.Takeovers = r.Scopes = 0;
                r.WritesRefused = r.WriteViolations = 0;   // RC173u
            }
            Guarded.Clear(); MoveWritesRefused = 0; MoveViolations = MoveDisables = 0;   // RC173u
        }

        internal static int SuspendedNow { get { int n = 0; foreach (BotState s in Bots.Values) if (s.Suspender != null) n++; return n; } }

        /// <summary>RC173l: the agent summary / adapter status - each registration's id, kind, state and counts.</summary>
        internal static object Summary()
        {
            var list = new List<object>(Registrations.Count);
            foreach (Registration r in Registrations)
                list.Add(new
                {
                    id = r.Id, kind = r.Simple ? "simple" : "full", status = r.Removed ? "removed" : r.Disabled ? "disabled" : "enabled", fault = r.Fault,
                    takeovers = r.Takeovers, suspends = r.Suspends, writesRefused = r.WritesRefused, writeViolations = r.WriteViolations, resumes = r.Resumes, resumesAt = r.ResumesAt, resumesAtRefused = r.ResumesAtRefused,
                    resumesToDestination = r.ResumesToDestination, repaths = r.Repaths, routes = r.Routes, planFailures = r.PlanFailures,
                    pathChanges = r.PathChanges, scopes = r.Scopes
                });
            return new { registered = Registered, refused = Refused, faults = Faults, lastFault = LastFault, suspendedNow = SuspendedNow, scopeRefusals = ScopeRefusals, movers = list, moveGuard = MoverWriteGuard.Summary() };   // RC173u: moveGuard
        }

        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);
    }
}
