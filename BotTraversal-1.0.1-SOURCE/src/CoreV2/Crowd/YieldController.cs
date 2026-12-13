#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.Core;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Crowd
{
    internal enum YieldMode { Off = 0, PlayerOnly = 1, PlayerAndFollowers = 2 }

    /// <summary>
    /// RC165 collision yield host (PassThrough OFF). Every 0.1 s it checks idle followers against the
    /// player and (optionally) the other followers with <see cref="YieldPolicy"/>. A follower that must
    /// give way searches the NavMesh around it (RC165d): rings at the configured distance, 1.2, 1.8, 2.5
    /// and 3.5 m, 16 directions each; a spot needs a NavMesh path of at most 5 m and is scored by
    /// <see cref="YieldPolicy.ScoreSpot"/> (outside the threat's path, away from it, unoccupied and not
    /// reserved by another yielding follower). The nearest ring with a valid spot wins.
    ///
    /// Movement: per-frame Player.Move input toward the next corner of that NavMesh path, under the
    /// ordinary Follow writer scope (TryEnterFollowPhysicalMotion + TryCommitNativePlayerMove). No new
    /// owner, stop or zero input. A follower walking its yield path counts as a moving body, so a teammate
    /// standing in its way is asked to yield in turn (a queue in a narrow lane shuffles back from the end).
    /// It ends on arrival, timeout, no progress, the native mover starting, or the follower becoming busy.
    /// Moving followers are left to EFT's own BotLocalAvoidance, which stays active when PassThrough is off.
    /// </summary>
    internal static class YieldController
    {
        private const float EvaluateInterval = 0.1f;
        private const float BaseYieldSeconds = 1.2f;
        private const float YieldSecondsPerMetre = 0.9f;
        private const float MaxYieldSecondsCap = 6f;
        private const float CornerReachedMetres = 0.3f;
        private const int MaxPathCalculationsPerSearch = 24;
        private const int MaxPathCalculationsPerRing = 8;
        private const float ArriveMetres = 0.2f;
        private const float ProgressCheckSeconds = 1.0f;   // RC165d: a teammate ahead may still be stepping away
        private const float MinProgressMetres = 0.05f;
        private const float BodyRadius = 0.35f;
        private const float OccupiedMetres = 0.7f;
        private const float MaxSpotHeight = 1.0f;
        private const float PlayerBlockedSpeed = 0.3f;
        private const float PlayerBlockedReportSeconds = 1.0f;
        /// <summary>
        /// RC165b safeguard: if the mover target speed is below walking speed (legacy entry alignment can
        /// leave it at 0), raise it while yielding. RC165c showed the post-traversal yield failure was not
        /// speed (target stayed 1.0) but the legacy idle-input closer; this guard stays as a cheap safety.
        /// </summary>
        private const float YieldMoveSpeed = 0.6f;
        private const float NoProgressBackoffSeconds = 6f;

        private sealed class Active
        {
            internal BotOwner Bot;
            internal Vector3 Start, Target, LastPos;
            internal float StartedAt, LastProgressAt;
            internal string Other, Reason;
            internal int Side, Frames;
            internal float Distance;
            internal float SpeedAtStart, DestSpeedAtStart;
            internal bool SpeedRaised;
            internal Vector3[] Corners;
            internal int CornerIndex;
            internal float PathLength, MaxSeconds;
            internal bool FromPlayer, StoppedMover;
            internal float NextReplanCheckAt;
            internal float BlockedSince = -1f;
            internal int WaitFrames;
            internal int LinkId = -1;   // RC258: the published walk link the way to the spot crosses (-1: none)
            internal float[] Xs, Ys, Zs;   // RC264: the way, walked along its line (YieldStepPolicy.Steer)
            internal float LastGroundedAt, LastOnNavMeshAt;   // RC264
            internal int Recentered;   // RC264: frames turned back onto the line before a NavMesh edge
            internal bool Flight;   // RC264: a walk-ahead yield along a stair flight
        }

        private const float BodyAheadWaitSeconds = 0.6f;

        private struct Candidate
        {
            public Vector3 Point;
            public float PreCost;
            public bool Stair;   // RC171b
        }

        /// <summary>RC171b: yields that went up or down a staircase (spots found by the height probes).</summary>
        internal static int StairYields { get; private set; }

        /// <summary>RC171c: yields made past a bare legacy terminal recovery latch (YieldPolicy.LegacyRecoveryBlocksYield).</summary>
        internal static int LatchIgnoredYields { get; private set; }

        /// <summary>
        /// RC171b: the NavMesh under a ring point. First at the body's own height (as before); a miss is probed again
        /// at the stair heights (YieldPolicy.StairProbeOffsets), so the steps of a staircase are candidates too.
        /// </summary>
        private static bool SampleSpot(Vector3 probe, float bodyY, float radius, out Vector3 point, out bool stair)
        {
            stair = false;
            if (NavMesh.SamplePosition(probe, out NavMeshHit hit, radius, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - bodyY) <= YieldPolicy.FlatSpotHeight)
            {
                point = hit.position;
                return true;
            }
            foreach (float off in YieldPolicy.StairProbeOffsets)
            {
                Vector3 p = new Vector3(probe.x, bodyY + off, probe.z);
                if (!NavMesh.SamplePosition(p, out NavMeshHit h, radius, NavMesh.AllAreas)) continue;
                if (new Vector2(h.position.x - probe.x, h.position.z - probe.z).magnitude > radius) continue;
                if (Mathf.Abs(h.position.y - bodyY) > YieldPolicy.MaxStairSpotHeight) continue;
                point = h.position;
                stair = Mathf.Abs(point.y - bodyY) > YieldPolicy.FlatSpotHeight;
                return true;
            }
            point = probe;
            return false;
        }

        /// <summary>
        /// RC267: a walk-ahead spot on a stair flight, down to <paramref name="maxHeight"/> below or above the body (the flight's
        /// own slope, <see cref="YieldPolicy.FlightLeadHeight"/>): probed at the body's height, then every 0.6 m up and down.
        /// </summary>
        private static bool SampleFlightSpot(Vector3 probe, float bodyY, float radius, float maxHeight, out Vector3 point, out bool stair)
        {
            if (SampleSpot(probe, bodyY, radius, out point, out stair)) return true;
            for (float off = 0.6f; off <= maxHeight + 0.3f; off += 0.6f)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 p = new Vector3(probe.x, bodyY + sign * off, probe.z);
                    if (!NavMesh.SamplePosition(p, out NavMeshHit h, radius, NavMesh.AllAreas)) continue;
                    if (new Vector2(h.position.x - probe.x, h.position.z - probe.z).magnitude > radius) continue;
                    if (Mathf.Abs(h.position.y - bodyY) > maxHeight) continue;
                    point = h.position;
                    stair = Mathf.Abs(point.y - bodyY) > YieldPolicy.FlatSpotHeight;
                    return true;
                }
            }
            point = probe;
            return false;
        }

        private static readonly NavMeshPath SearchPath = new NavMeshPath();
        private static readonly NavMeshPath LinkSearchPath = new NavMeshPath();   // RC258
        private static readonly List<int> LinkScratch = new List<int>(4);

        /// <summary>RC258: yields whose way crossed a published walk link, link path queries, and their outcomes.</summary>
        internal static int LinkYields, LinkPathQueries, LinkYieldsArrived;
        private static readonly Dictionary<string, int> LinkRefusals = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> LinkYieldEnds = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>
        /// RC258 (YieldPolicy.LinkYieldRefusal): the plain NavMesh does not reach a spot (the next flight of a staircase whose
        /// flights only published walk links join) - the way over the follower's walk links. The body walks it as the yield
        /// walks every way, corner by corner: a walk link is ground the player walked (Bot Traversal's own walk crossing is
        /// the same walk).
        /// </summary>
        private static bool TryLinkPath(BotOwner bot, Vector3 from, Vector3 to, ref int queries, out Vector3[] corners, out float length, out int linkId)
        {
            corners = null; length = 0f; linkId = -1;
            if (queries >= YieldPolicy.LinkPathCalculationsPerSearch) return false;
            int areas = global::BotTraversal.CoreV2.Agent.AgentHost.ShortcutAreas(bot) &
                        (1 << global::BotTraversal.CoreV2.Topology.LinkRules.AreaOf(global::BotTraversal.CoreV2.Knowledge.EdgeClass.Walk, false));
            if (areas == 0) return false;
            queries++; LinkPathQueries++;
            bool ok;
            using (global::BotTraversal.CoreV2.Topology.NavQueryObserver.Scope(areas))
                ok = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, LinkSearchPath);
            if (!ok || LinkSearchPath.status != NavMeshPathStatus.PathComplete) { NoteLinkRefusal("linkNoPath"); return false; }
            Vector3[] c = LinkSearchPath.corners;
            LinkScratch.Clear();
            global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.LinksUsed(c, LinkScratch);
            int id = LinkScratch.Count > 0 ? LinkScratch[0] : -1;
            global::BotTraversal.CoreV2.Knowledge.TraversalEdge e = null;
            bool published = id >= 0 && global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.TryGetEdge(id, out e) && e != null;
            float planar = published ? new Vector2(e.Exit.X - e.Entry.X, e.Exit.Z - e.Entry.Z).magnitude : float.NaN;
            float len = PathLength(c);
            string why = YieldPolicy.LinkYieldRefusal(LinkScratch.Count, published, published && e.Trial,
                published && e.Class == global::BotTraversal.CoreV2.Knowledge.EdgeClass.Walk, published && e.Crouch, published && e.Legs != null,
                id >= 0 && global::BotTraversal.CoreV2.Follow.LinkShortcuts.FailedThisRaid(id), id >= 0 && LinkBusy(bot, id), planar, len,
                id >= 0 ? global::BotTraversal.CoreV2.Follow.LinkShortcuts.CrossedThisRaid(id) : 0);   // RC259: a trial link crossed this raid
            if (why != null) { NoteLinkRefusal(why); return false; }
            corners = (Vector3[])c.Clone(); length = len; linkId = id;
            return true;
        }

        /// <summary>RC258: another follower crosses this link (its agent holds it) or yields over it now.</summary>
        private static bool LinkBusy(BotOwner self, int id)
        {
            for (int i = 1; i < Bodies.Count; i++)
            {
                BotOwner b = Bodies[i].Bot;
                if (b == null || ReferenceEquals(b, self)) continue;
                if (global::BotTraversal.CoreV2.Agent.AgentHost.BusyEdge(b) == id) return true;
            }
            foreach (var a in Yielding.Values) if (a.LinkId == id && !ReferenceEquals(a.Bot, self)) return true;
            return false;
        }

        private static void NoteLinkRefusal(string why)
        {
            Count(why);
            LinkRefusals.TryGetValue(why, out int n); LinkRefusals[why] = n + 1;
        }

        /// <summary>RC258: the summary's link yields (AgentHost summary rc258).</summary>
        // ---------------- RC259: step clear of a link's far end / of the player after a crossing (ExitClearPolicy) ----------------
        private static readonly Dictionary<string, float> ClearRequests = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly List<string> ClearScratch = new List<string>(4);
        internal static int ClearRequested, ClearConflicts, ClearYieldsStarted, LinkYieldsHanded;

        /// <summary>RC259: a crossing rule asks this follower (by profile id) to step clear; anyone else (the player) is ignored.</summary>
        internal static void RequestClear(string profileId, float now)
        {
            if (string.IsNullOrEmpty(profileId)) return;
            if (!ClearRequests.ContainsKey(profileId)) ClearRequested++;
            ClearRequests[profileId] = now;
        }

        /// <summary>RC259: seconds this follower has touched the player now (0: no contact).</summary>
        internal static float PlayerContactSeconds(BotOwner bot, float now)
            => bot?.ProfileId != null && Contacts.TryGetValue(bot.ProfileId, out Contact c) ? now - c.Since : 0f;

        /// <summary>RC259: fresh requests become conflicts with the player (the yield steps the follower clear, away from the player).</summary>
        private static void AddClearConflicts(float now, float distance)
        {
            if (ClearRequests.Count == 0) return;
            ClearScratch.Clear();
            foreach (var kv in ClearRequests) if (!ExitClearPolicy.Fresh(now - kv.Value)) ClearScratch.Add(kv.Key);
            foreach (string id in ClearScratch) ClearRequests.Remove(id);
            for (int i = 1; i < Bodies.Count; i++)
            {
                Participant self = Bodies[i];
                string id = self.Bot?.ProfileId;
                if (id == null || !ClearRequests.ContainsKey(id)) continue;
                if (!self.Body.CanYield || IsYielding(self.Bot) || now < GetMemory(id).BlockedUntil) continue;
                bool listed = false;
                foreach (var c in Conflicts) if (c.Self == i) { listed = true; break; }
                ClearRequests.Remove(id);
                if (listed) continue;
                ClearConflicts++;
                Conflicts.Add(new Conflict
                {
                    Self = i, Other = 0,
                    Decision = new YieldPolicy.Decision { Yield = true, Reason = ExitClearPolicy.ClearReason, Distance = Mathf.Clamp(distance, YieldPolicy.MinDistance, YieldPolicy.MaxDistance) }
                });
            }
        }

        internal static object ClearSummary() => new
        {
            requested = ClearRequested, conflicts = ClearConflicts, started = ClearYieldsStarted, linkYieldsHandedToCrossing = LinkYieldsHanded
        };

        /// <summary>RC264: searches made on a stair flight, walk-ahead yields along a flight, yields turned back onto their line
        /// before a NavMesh edge, and the yields RC264's walk rules ended (offPath, offNavMesh, otherFloor, airborne).</summary>
        internal static int FlightSearches, FlightYields, RecenteredYields;
        private static readonly Dictionary<string, int> StepEnds = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static object StepSummary() => new
        {
            flightSearches = FlightSearches, flightYields = FlightYields, recentered = RecenteredYields, stepEnds = new Dictionary<string, int>(StepEnds)
        };

        internal static object LinkSummary() => new
        {
            yields = LinkYields, arrived = LinkYieldsArrived, queries = LinkPathQueries,
            refusals = new Dictionary<string, int>(LinkRefusals), ends = new Dictionary<string, int>(LinkYieldEnds)
        };
        private static float[] pathXs = new float[32], pathZs = new float[32];
        private const float ReplanCheckSeconds = 0.25f;
        private static readonly List<Candidate> RingCandidates = new List<Candidate>(32);
        private static readonly Dictionary<string, int> RejectCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        private sealed class Memory
        {
            internal float LastYieldAt = -100f, LastDirAt = -100f, BlockedUntil = -100f;
            internal float LastDirX, LastDirZ;
        }

        private struct Participant
        {
            public BotOwner Bot;
            public Player Player;
            public YieldPolicy.Body Body;
            public bool Hold;
            public string Why;
            public Vector3 Position;
        }

        private static readonly Dictionary<string, Active> Yielding = new Dictionary<string, Active>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Memory> Memories = new Dictionary<string, Memory>(StringComparer.Ordinal);
        private static readonly List<string> Ended = new List<string>();
        private static readonly List<Participant> Bodies = new List<Participant>();
        private static float nextEvaluateAt;
        private static float playerBlockedSince = -1f;

        // RC165f: every body contact between a follower and the player is recorded with the reason the
        // follower did not (or could not) yield, so each remaining bump has a cause in the log.
        private const float ContactEnterMetres = 0.75f, ContactExitMetres = 0.85f, ContactReportSeconds = 0.2f;
        private sealed class Contact
        {
            internal float Since, MinDistance = float.MaxValue, PlayerSpeedMax;
            internal bool Yielded;
            internal string FirstState, FirstPriority;
            internal BotOwner Bot;
        }
        private static readonly Dictionary<string, Contact> Contacts = new Dictionary<string, Contact>(StringComparer.Ordinal);
        private static readonly List<string> ContactEnded = new List<string>();
        // RC166b: follower-follower body contacts (pushing), keyed by the two profile ids.
        private const float PairEnterMetres = 0.65f, PairExitMetres = 0.75f;
        private static readonly Dictionary<string, Contact> PairContacts = new Dictionary<string, Contact>(StringComparer.Ordinal);
        private static string playerBlocker;
        private static bool playerBlockerYielded;
        private static string playerBlockerWhy;

        internal static int Starts { get; private set; }

        // ---------------- RC166f: rest after a yield ----------------
        private sealed class Rest
        {
            internal BotOwner Bot;
            internal Vector3 PlayerAt;
            internal float Since;
            internal int Refused, ScopedTowardPlayer;
            internal int WayThrough;   // RC267: refused because the way walked passes the player
            internal string After;
        }

        private static readonly Dictionary<string, Rest> Rests = new Dictionary<string, Rest>(StringComparer.Ordinal);
        private static readonly List<string> RestEnded = new List<string>();
        private static Player restPlayer;

        private static void BeginRest(BotOwner bot, string after, float now)
        {
            if (bot == null || string.IsNullOrEmpty(bot.ProfileId) || restPlayer == null) return;
            if (Rests.TryGetValue(bot.ProfileId, out Rest r)) { r.After = after; return; } // keep the original anchor
            Rests[bot.ProfileId] = new Rest { Bot = bot, PlayerAt = restPlayer.Position, Since = now, After = after };
        }

        private static void EndRest(string id, Rest r, string reason, float now)
        {
            V2Log.Event("yield.rest", r.Bot, new
            {
                endReason = reason, seconds = Math.Round(now - r.Since, 2), refused = r.Refused, wayThrough = r.WayThrough,
                scopedFollowTowardPlayer = r.ScopedTowardPlayer, after = r.After
            });
        }

        private static void TickRest(float now)
        {
            if (Rests.Count == 0) return;
            RestEnded.Clear();
            foreach (var kv in Rests)
            {
                Rest r = kv.Value;
                string reason = null;
                if (r.Bot == null || r.Bot.IsDead || restPlayer == null) reason = "botUnavailable";
                else if (Yielding.ContainsKey(kv.Key)) continue; // a new yield is under way; rest resumes afterwards
                else if (!YieldReadiness.Eligibility(r.Bot, out _, out string why)) reason = "busy:" + why;   // RC184 (item 13 A)
                else
                {
                    Vector3 p = restPlayer.Position, b = r.Bot.Position;
                    reason = YieldPolicy.RestRelease(new Vector2(p.x - r.PlayerAt.x, p.z - r.PlayerAt.z).magnitude,
                        new Vector2(p.x - b.x, p.z - b.z).magnitude, now - r.Since);
                }
                if (reason == null) continue;
                EndRest(kv.Key, r, reason, now);
                RestEnded.Add(kv.Key);
            }
            foreach (string id in RestEnded) Rests.Remove(id);
        }

        /// <summary>
        /// RC166f: an unscoped (PIT/EFT) destination write would send a resting follower back toward the
        /// player. Refused when the destination is closer to the player than the follower now stands (and
        /// closer than 3 m).
        /// </summary>
        internal static bool RefuseApproachWhileResting(BotOwner bot, Vector3 destination) => RefuseApproachWhileResting(bot, destination, null);

        /// <summary>RC267: and the way it would walk (the way given, else the NavMesh path) passing the player (<see cref="ColumnHold.WayPassesPlayer"/>).</summary>
        internal static bool RefuseApproachWhileResting(BotOwner bot, Vector3 destination, Vector3[] way)
        {
            if (Rests.Count == 0 || bot == null || restPlayer == null) return false;
            if (!Rests.TryGetValue(bot.ProfileId ?? string.Empty, out Rest r)) return false;
            Vector3 p = restPlayer.Position, b = bot.Position;
            bool closer = YieldPolicy.RestRefuses(new Vector2(p.x - b.x, p.z - b.z).magnitude, new Vector2(p.x - destination.x, p.z - destination.z).magnitude);
            // RC173w rule 3: or a way that runs through the standing player (Knight: a formation slot 3 m beyond the player)
            bool through = !closer && YieldPolicy.RestPathThroughPlayer(b.x, b.z, destination.x, destination.z, p.x, p.z);
            bool wayThrough = !closer && !through && ColumnHold.WayPassesPlayer(bot, b, destination, way, p);   // RC267
            if (!closer && !through && !wayThrough) return false;
            r.Refused++;
            if (through) RestThroughPlayerRefusals++;
            if (wayThrough) { r.WayThrough++; RestWayRefusals++; }
            return true;
        }

        internal static int CoreV2CrowdRefusals, RestThroughPlayerRefusals;   // RC173w rule 3
        internal static int RestWayRefusals, DeepFlightLeads;   // RC267: rest refusals by the way walked; walk-aheads on a flight past the stair limit
        internal static int GroupOverlapMoves;   // RC173x rule 2: followers that walked off a teammate they started on top of
        internal static int ChaseContactsSkipped;   // RC208: contacts between two followers running after the player together (no yield)

        /// <summary>RC166f diagnostics: a BT follow path toward the player while resting (not refused yet).</summary>
        internal static void NoteScopedFollowWhileResting(BotOwner bot, Vector3 destination)
        {
            if (Rests.Count == 0 || bot == null || restPlayer == null) return;
            if (!Rests.TryGetValue(bot.ProfileId ?? string.Empty, out Rest r)) return;
            Vector3 p = restPlayer.Position, b = bot.Position;
            if (YieldPolicy.RestRefuses(new Vector2(p.x - b.x, p.z - b.z).magnitude, new Vector2(p.x - destination.x, p.z - destination.z).magnitude))
                r.ScopedTowardPlayer++;
        }

        internal static bool IsYielding(BotOwner bot) =>
            bot != null && Yielding.Count > 0 && Yielding.ContainsKey(bot.ProfileId ?? string.Empty);

        /// <summary>RC173w: the follower rests after a yield (diagnostics: a circling window during a yield / rest is told apart).</summary>
        internal static bool IsResting(BotOwner bot) =>
            bot != null && Rests.Count > 0 && Rests.ContainsKey(bot.ProfileId ?? string.Empty);

        internal static void Reset()
        {
            Yielding.Clear();
            CoreV2CrowdRefusals = RestThroughPlayerRefusals = 0;   // RC173w
            GroupOverlapMoves = 0;   // RC173x
            ChaseContactsSkipped = 0;   // RC208
            LinkYields = LinkPathQueries = LinkYieldsArrived = 0; LinkRefusals.Clear(); LinkYieldEnds.Clear();   // RC258
            FlightSearches = FlightYields = RecenteredYields = 0; StepEnds.Clear();   // RC264
            RestWayRefusals = DeepFlightLeads = 0;   // RC267
            ChainRecruits = 0; ColumnHold.ResetRaid();   // RC265
            ClearRequests.Clear(); ClearRequested = ClearConflicts = ClearYieldsStarted = LinkYieldsHanded = 0;   // RC259
            Memories.Clear();
            Bodies.Clear();
            Contacts.Clear();
            PairContacts.Clear();
            Rests.Clear();
            restPlayer = null;
            nextEvaluateAt = 0f;
            playerBlockedSince = -1f;
            Starts = 0;
            laneFollowers = null;
            YieldReadiness.ResetRaid();   // RC184
        }

        private static List<BotOwner> laneFollowers;   // RC184: whose crossings' lanes a yield spot must stay out of

        internal static void Tick(List<BotOwner> followers, Player player, YieldMode mode, float distance, bool passThrough)
        {
            laneFollowers = followers;
            if (mode == YieldMode.Off || passThrough || player == null || player.HealthController?.IsAlive != true)
            {
                EndAll(passThrough ? "passThroughOn" : "disabled");
                ColumnHold.EndAll(passThrough ? "passThroughOn" : "disabled");   // RC265
                Rests.Clear();
                playerBlockedSince = -1f;
                return;
            }
            float now = Time.time;
            restPlayer = player;
            DriveActive(now);
            if (now >= nextEvaluateAt)
            {
                nextEvaluateAt = now + EvaluateInterval;
                CollectBodies(followers, player);
                ColumnHold.Tick(followers, player, now);   // RC265: who waits behind a teammate in a narrow way
                EvaluateNew(now, mode, distance);
                TrackPlayerBlocked(player, now);
                TrackContacts(now);
                TrackPairContacts(now);
                TickRest(now);
            }
        }

        // ---------------- evaluation ----------------

        private static void CollectBodies(List<BotOwner> followers, Player player)
        {
            Bodies.Clear();
            Vector3 pv = player.Velocity;
            // RC165d: a player pressing into a blocked lane barely moves, so use the intended direction.
            if (new Vector2(pv.x, pv.z).magnitude < PlayerBlockedSpeed && TryGetPlayerIntent(player, out Vector3 intent))
                pv = intent * 1.2f;
            Bodies.Add(new Participant
            {
                Player = player,
                Position = player.Position,
                Body = new YieldPolicy.Body
                {
                    Id = int.MinValue, X = player.Position.x, Z = player.Position.z, VX = pv.x, VZ = pv.z,
                    Radius = BodyRadius, Priority = YieldPriority.Player, CanYield = false, IsPlayer = true
                }
            });
            if (followers == null) return;
            for (int i = 0; i < followers.Count; i++)
            {
                BotOwner bot = followers[i];
                Player p = bot?.GetPlayer;
                if (p == null || string.IsNullOrEmpty(bot.ProfileId)) continue;
                Vector3 v = p.Velocity;
                float speed = new Vector2(v.x, v.z).magnitude;
                YieldPriority priority = YieldReadiness.PriorityOf(bot, speed);   // RC184 (item 13 A)
                // RC165d: a follower walking its yield path has right of way along it, and while a
                // teammate blocks it its intended direction stands in for velocity, so the teammate in
                // the way is asked to yield in turn (chain yield in a narrow lane).
                if (Yielding.TryGetValue(bot.ProfileId, out Active walking))
                {
                    if ((int)priority > (int)YieldPriority.Moving) priority = YieldPriority.Moving;
                    if (speed < YieldPolicy.MovingSpeed)
                    {
                        Vector3 corner = walking.Corners != null && walking.Corners.Length > 0
                            ? walking.Corners[Mathf.Clamp(walking.CornerIndex, 0, walking.Corners.Length - 1)] : walking.Target;
                        Vector3 want = corner - bot.Position;
                        want.y = 0f;
                        if (want.sqrMagnitude > 1e-4f) v = want.normalized * 1.2f;
                    }
                }
                bool eligible = YieldReadiness.Eligibility(bot, out bool hold, out string why);   // RC184 (item 13 A)
                Bodies.Add(new Participant
                {
                    Bot = bot,
                    Player = p,
                    Position = bot.Position,
                    Hold = hold,
                    Why = why,
                    Body = new YieldPolicy.Body
                    {
                        Id = StableId(bot.ProfileId), X = bot.Position.x, Z = bot.Position.z, VX = v.x, VZ = v.z,
                        Radius = BodyRadius, Priority = priority,
                        // RC165e: a follower moving under ordinary Follow may also yield (to the player only,
                        // see EvaluateNew); EFT's BotLocalAvoidance never considers the player.
                        CanYield = eligible && !Yielding.ContainsKey(bot.ProfileId) &&
                                   (priority == YieldPriority.Stationary || priority == YieldPriority.Moving),
                        IsPlayer = false
                    }
                });
            }
        }

        private struct Conflict
        {
            public int Self, Other;
            public YieldPolicy.Decision Decision;
        }

        private sealed class SpotOption
        {
            public Vector3 Point;
            public Vector3[] Corners;
            public float Length, Cost;
            /// <summary>RC166c: walk-ahead spot down a single-file lane.</summary>
            public bool LeadAhead;
            /// <summary>RC171b: a spot up or down a staircase (found by the height probes).</summary>
            public bool Stair;
            /// <summary>RC166f: keep walking the yield already under way.</summary>
            public bool Continue;
            /// <summary>RC258: the published walk link the way crosses (-1: the plain NavMesh reaches the spot).</summary>
            public int LinkId = -1;
            /// <summary>RC264: a walk-ahead spot along the stair flight the follower stands on.</summary>
            public bool Flight;
        }

        private static bool BodiesTouch(in YieldPolicy.Body a, in YieldPolicy.Body b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return Mathf.Sqrt(dx * dx + dz * dz) < a.Radius + b.Radius + YieldPolicy.ContactMargin;
        }

        // RC166c: six options spread over the rings (at most two per ring), so the outer rings are reached
        // even when the inner ring has valid but crowded spots (RC166b: the four nearest options all sat on
        // the next teammate in a single-file lane).
        private const int GroupOptionsPerAgent = 6;
        private const int OptionsPerRing = 2;
        private const float GroupBlockerRadius = 3.0f;
        private const int GroupPathCalculationsPerAgent = 12;
        private const int LeadAheadPathCalculations = 6;
        private static readonly float[] LeadAheadAngles = { 0f, 22.5f, -22.5f, 45f, -45f };
        private const float PlannerSampleStep = 0.25f;
        private static readonly List<Conflict> Conflicts = new List<Conflict>(8);
        private static readonly HashSet<string> GroupMovable = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// RC166b: find every follower that must give way this tick, add idle teammates standing near them,
        /// generate a few NavMesh spot options for each and let <see cref="GroupYieldPlanner"/> assign spots to
        /// the whole group at once; all assigned followers then start together.
        /// </summary>
        private static void EvaluateNew(float now, YieldMode mode, float distance)
        {
            Conflicts.Clear();
            for (int i = 1; i < Bodies.Count; i++)
            {
                Participant self = Bodies[i];
                if (!self.Body.CanYield || IsYielding(self.Bot)) continue;
                Memory memory = GetMemory(self.Bot.ProfileId);
                if (now < memory.BlockedUntil) continue;
                for (int j = 0; j < Bodies.Count; j++)
                {
                    if (j == i) continue;
                    Participant other = Bodies[j];
                    if (mode == YieldMode.PlayerOnly && !other.Body.IsPlayer) continue;
                    // RC166c: a moving follower gives way to a teammate only when the two actually touch
                    // (RC166b raid: 4 moving+moving pushes); its catch-up path is not stopped otherwise.
                    if (self.Body.Priority == YieldPriority.Moving && !other.Body.IsPlayer && !BodiesTouch(self.Body, other.Body)) continue;
                    // RC208: two followers running after a player who moves away part by themselves (YieldPolicy.ChaseTogether)
                    if (!other.Body.IsPlayer && YieldPolicy.ChaseTogether(self.Body, other.Body, Bodies[0].Body)) { ChaseContactsSkipped++; continue; }
                    if (Mathf.Abs(other.Position.y - self.Position.y) > 1.5f) continue;
                    // RC265: a teammate waiting behind this follower in a narrow way is not given way to (it waits, the line holds)
                    if (!other.Body.IsPlayer && ColumnHold.SkipsYield(self.Bot, other.Bot)) continue;
                    var decision = YieldPolicy.Decide(new YieldPolicy.Input
                    {
                        Self = self.Body, Other = other.Body, Now = now,
                        LastYieldAt = memory.LastYieldAt, LastDirX = memory.LastDirX, LastDirZ = memory.LastDirZ, LastDirAt = memory.LastDirAt,
                        HoldCommand = self.Hold, Distance = distance
                    });
                    if (!decision.Yield) continue;
                    // RC165e: a follower that is itself moving (PIT catching up) yields only when it actually
                    // touches the player or the player is coming at it; its own approach to a standing player
                    // ends at PIT's follow distance and must not turn every catch-up into a stop-and-yield.
                    if (self.Body.Priority == YieldPriority.Moving && decision.Reason != "contact" &&
                        !PlayerComingAt(self.Body, other.Body) && !YieldPolicy.AboutToBump(self.Body, other.Body)) continue;
                    Conflicts.Add(new Conflict { Self = i, Other = j, Decision = decision });
                    break;
                }
            }
            AddClearConflicts(now, distance);   // RC259
            if (Conflicts.Count == 0) return;
            PlanGroup(now, distance);
        }

        private static void PlanGroup(float now, float distance)
        {
            int n = Bodies.Count - 1;                      // followers only; Bodies[0] is the player
            var agents = new GroupYieldPlanner.Agent[n];
            var conflictOf = new int[n];
            for (int k = 0; k < n; k++) conflictOf[k] = -1;
            for (int c = 0; c < Conflicts.Count; c++) conflictOf[Conflicts[c].Self - 1] = c;
            Vector3 playerPos = PlayerPosition();
            var xs = new List<float>(); var zs = new List<float>();
            var regroupActive = new Active[n];
            GroupMovable.Clear();
            for (int k = 0; k < n; k++)
            {
                Participant f = Bodies[k + 1];
                bool need = conflictOf[k] >= 0;
                // RC166d: a teammate walking under ordinary Follow may be recruited too (its path is stopped
                // in StartYield). RC166c only recruited standing ones, so with 3-4 followers the one walking
                // up behind was an immovable obstacle (RC166c raid: pathThroughFixed 80, spotNearFixed 25).
                bool movable = need || (f.Body.CanYield && !IsYielding(f.Bot) &&
                                        now >= GetMemory(f.Bot.ProfileId).BlockedUntil && NearAnyConflict(f.Position));
                bool active = Yielding.TryGetValue(f.Bot.ProfileId, out Active walking);
                // RC166f: a follower still yielding next to a new conflict joins the new plan (it may keep its
                // spot, get another or stop) instead of being an obstacle the others must wait for (RC166e
                // raid: pathThroughActive 24, pathThroughStuck 18 - the follower at the front waited while the
                // ones behind it were still walking).
                bool regroup = active && f.Why == "ok" && NearAnyConflict(f.Position);
                if (regroup) { need = true; movable = true; regroupActive[k] = walking; }
                Vector3 pos = active && !regroup ? walking.Target : f.Position;
                agents[k] = new GroupYieldPlanner.Agent
                {
                    X = pos.x, Z = pos.z, Need = need, Movable = movable,
                    PlayerDistance = new Vector2(f.Position.x - playerPos.x, f.Position.z - playerPos.z).magnitude
                };
                if (active && !regroup) SampleActive(ref agents[k], f.Position, walking, xs, zs);
                if (movable) GroupMovable.Add(f.Bot.ProfileId);
            }
            ChainRecruit(agents, n, now);   // RC265: the line behind a follower that must move may move with it

            // Options for every follower that may move this tick.
            var optionList = new List<GroupYieldPlanner.Option>();
            var optionData = new List<SpotOption>();
            var threatOf = new int[n];
            var decisionOf = new YieldPolicy.Decision[n];
            var rejectsOf = new Dictionary<string, int>[n];
            var optionsOf = new int[n];
            for (int k = 0; k < n; k++)
            {
                if (!agents[k].Movable) continue;
                Participant self = Bodies[k + 1];
                int threat; YieldPolicy.Decision decision;
                if (conflictOf[k] >= 0) { threat = Conflicts[conflictOf[k]].Other; decision = Conflicts[conflictOf[k]].Decision; }
                else { threat = 0; decision = new YieldPolicy.Decision { Yield = true, Reason = "groupMakeWay", Distance = Mathf.Clamp(distance, YieldPolicy.MinDistance, YieldPolicy.MaxDistance) }; }
                if (self.Hold) decision.Distance = YieldPolicy.HoldDistance;
                threatOf[k] = threat;
                decisionOf[k] = decision;
                RejectCounts.Clear();
                var found = SearchOptions(self, Bodies[threat], decision, GetMemory(self.Bot.ProfileId), now);
                if (regroupActive[k] != null)
                {
                    decision.Reason = "groupReplan";
                    decisionOf[k] = decision;
                    found.Insert(0, ContinueOption(self.Position, regroupActive[k]));
                }
                foreach (var opt in found)
                {
                    optionsOf[k]++;
                    int startIndex = xs.Count;
                    SamplePath(opt.Corners, xs, zs);
                    optionList.Add(new GroupYieldPlanner.Option
                    {
                        Agent = k, X = opt.Point.x, Z = opt.Point.z, Cost = opt.Cost, PathStart = startIndex, PathCount = xs.Count - startIndex
                    });
                    optionData.Add(opt);
                }
                rejectsOf[k] = new Dictionary<string, int>(RejectCounts);
            }

            var plan = GroupYieldPlanner.Assign(agents, n, optionList.ToArray(), optionList.Count, xs.ToArray(), zs.ToArray());
            GroupOverlapMoves += plan.OverlapStarts;   // RC173x rule 2
            int assigned = 0, unassigned = 0, kept = 0, regrouped = 0, stopped = 0;
            for (int k = 0; k < n; k++)
            {
                if (!plan.Moves[k]) continue;
                Participant self = Bodies[k + 1];
                Memory memory = GetMemory(self.Bot.ProfileId);
                if (regroupActive[k] != null)
                {
                    if (plan.Chosen[k] >= 0 && optionData[plan.Chosen[k]].Continue) { kept++; continue; }
                    EmitEnd(regroupActive[k], plan.Chosen[k] >= 0 ? "regrouped" : "groupStop", now);
                    Yielding.Remove(self.Bot.ProfileId);
                    if (plan.Chosen[k] < 0) { stopped++; BeginRest(self.Bot, "groupStop", now); continue; }
                    regrouped++;
                }
                if (plan.Chosen[k] < 0)
                {
                    if (conflictOf[k] >= 0)
                    {
                        unassigned++;
                        Skip(self, Bodies[threatOf[k]], decisionOf[k], "groupNoSpot", now, memory, rejectsOf[k], optionsOf[k], plan.Why?[k]);
                    }
                    continue;
                }
                assigned++;
                StartYield(self, Bodies[threatOf[k]], decisionOf[k], optionData[plan.Chosen[k]], memory, now, conflictOf[k] < 0);
            }
            if (assigned + unassigned > 1 || plan.BlockersAdded > 0 || kept + regrouped + stopped > 0)
                V2Log.Event("yield.group", null, new
                {
                    conflicts = Conflicts.Count, movers = assigned, withoutSpot = unassigned, madeWay = plan.BlockersAdded, overlapStarts = plan.OverlapStarts,   // RC173x
                    rounds = plan.Rounds, options = optionList.Count, activeKept = kept, activeRegrouped = regrouped, activeStopped = stopped
                });
        }

        /// <summary>RC166f: "keep walking to the current yield spot" as a planner option (cost 0).</summary>
        private static SpotOption ContinueOption(Vector3 pos, Active walking)
        {
            var corners = new List<Vector3> { pos };
            if (walking.Corners != null && walking.Corners.Length > 1)
                for (int c = Mathf.Clamp(walking.CornerIndex, 1, walking.Corners.Length - 1); c < walking.Corners.Length; c++) corners.Add(walking.Corners[c]);
            else corners.Add(walking.Target);
            var array = corners.ToArray();
            return new SpotOption { Point = walking.Target, Corners = array, Length = PathLength(array), Cost = 0f, Continue = true };
        }

        /// <summary>RC166d: the remaining path of a follower still yielding, starting where it stands.</summary>
        private static void SampleActive(ref GroupYieldPlanner.Agent agent, Vector3 pos, Active walking, List<float> xs, List<float> zs)
        {
            int start = xs.Count;
            xs.Add(pos.x); zs.Add(pos.z);
            Vector3 prev = pos;
            int from = walking.Corners != null && walking.Corners.Length > 1 ? Mathf.Clamp(walking.CornerIndex, 1, walking.Corners.Length - 1) : -1;
            int count = from < 0 ? 1 : walking.Corners.Length - from;
            for (int c = 0; c < count; c++)
            {
                Vector3 next = from < 0 ? walking.Target : walking.Corners[from + c];
                float seg = new Vector2(next.x - prev.x, next.z - prev.z).magnitude;
                int steps = Mathf.Max(1, Mathf.CeilToInt(seg / PlannerSampleStep));
                for (int s = 1; s <= steps; s++)
                {
                    float f = (float)s / steps;
                    xs.Add(prev.x + (next.x - prev.x) * f);
                    zs.Add(prev.z + (next.z - prev.z) * f);
                }
                prev = next;
            }
            agent.Active = true;
            agent.ActiveStart = start;
            agent.ActiveCount = xs.Count - start;
        }

        /// <summary>
        /// RC265 (raid 20261213-161936: 1.5 - 5 s late yields on the dormitory stairs, the way out ran through a teammate that could
        /// not move - pathThroughFixed): a teammate within 3 m of one that may move this tick (1.5 m of height) may move too,
        /// and so on down the line, so a follower backing down a narrow flight takes the line behind it along. Each is moved only
        /// if the planner needs it (an idle teammate moved costs 1).
        /// </summary>
        private static void ChainRecruit(GroupYieldPlanner.Agent[] agents, int n, float now)
        {
            for (int round = 0; round < n; round++)
            {
                bool grew = false;
                for (int k = 0; k < n; k++)
                {
                    if (agents[k].Movable) continue;
                    Participant f = Bodies[k + 1];
                    if (!f.Body.CanYield || IsYielding(f.Bot) || now < GetMemory(f.Bot.ProfileId).BlockedUntil) continue;
                    for (int j = 0; j < n; j++)
                    {
                        if (j == k || !agents[j].Movable) continue;
                        Vector3 q = Bodies[j + 1].Position, p = f.Position;
                        if (Mathf.Abs(q.y - p.y) > 1.5f || new Vector2(q.x - p.x, q.z - p.z).magnitude > GroupBlockerRadius) continue;
                        agents[k].Movable = true;
                        GroupMovable.Add(f.Bot.ProfileId);
                        ChainRecruits++;
                        grew = true;
                        break;
                    }
                }
                if (!grew) break;
            }
        }

        internal static int ChainRecruits;   // RC265

        private static bool NearAnyConflict(Vector3 p)
        {
            foreach (var c in Conflicts)
            {
                Vector3 q = Bodies[c.Self].Position;
                if (Mathf.Abs(q.y - p.y) <= 1.5f && new Vector2(q.x - p.x, q.z - p.z).magnitude <= GroupBlockerRadius) return true;
            }
            return false;
        }

        private static void SamplePath(Vector3[] corners, List<float> xs, List<float> zs)
        {
            if (corners == null || corners.Length < 2) return;
            float walked = 0f;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector3 a = corners[i - 1], b = corners[i];
                float seg = new Vector2(b.x - a.x, b.z - a.z).magnitude;
                int steps = Mathf.Max(1, Mathf.CeilToInt(seg / PlannerSampleStep));
                for (int k = 1; k <= steps; k++)
                {
                    float f = (float)k / steps;
                    if (walked + seg * f < YieldPolicy.PathIgnoreStart) continue;
                    xs.Add(a.x + (b.x - a.x) * f);
                    zs.Add(a.z + (b.z - a.z) * f);
                }
                walked += seg;
            }
        }

        /// <summary>Up to four valid NavMesh spots (nearest rings first), each with its path and cost.</summary>
        private static List<SpotOption> SearchOptions(Participant self, Participant other, YieldPolicy.Decision decision, Memory memory, float now)
        {
            var result = new List<SpotOption>(GroupOptionsPerAgent);
            Vector3 from = self.Position;
            if (!NavMesh.SamplePosition(from, out NavMeshHit selfHit, 0.6f, NavMesh.AllAreas)) { Count("selfOffNavMesh"); return result; }
            Vector3 center = selfHit.position;
            Vector3 threat = other.Position;
            float tvx = other.Body.VX, tvz = other.Body.VZ;
            float tSpeed = Mathf.Sqrt(tvx * tvx + tvz * tvz);
            bool threatMoving = tSpeed >= YieldPolicy.MovingSpeed;
            float tdx = threatMoving ? tvx / tSpeed : 0f, tdz = threatMoving ? tvz / tSpeed : 0f;
            Vector3 away = new Vector3(from.x - threat.x, 0f, from.z - threat.z);
            if (away.sqrMagnitude < 1e-4f) away = threatMoving ? new Vector3(tdx, 0f, tdz) : Vector3.forward;
            away.Normalize();
            bool hasLastDir = now - memory.LastDirAt < YieldPolicy.SideMemorySeconds;
            int pathCalcs = 0, linkQueries = 0;   // RC258
            // RC264: on a stair flight a yield to the player walks the flight past the player's reach (YieldStepPolicy.LeadOnly)
            bool flight = other.Body.IsPlayer && !self.Hold && OnFlight(center, away);
            if (flight) FlightSearches++;
            int rings = self.Hold ? 1 : 1 + YieldPolicy.OuterRings.Length;
            int perRing = self.Hold ? GroupOptionsPerAgent : OptionsPerRing;
            for (int ring = 0; ring < rings && result.Count < GroupOptionsPerAgent; ring++)
            {
                int ringOptions = 0;
                float radius = ring == 0 ? decision.Distance : YieldPolicy.OuterRings[ring - 1];
                if (ring > 0 && radius <= decision.Distance + 0.05f) continue;
                RingCandidates.Clear();
                for (int k = 0; k < YieldPolicy.RingDirections; k++)
                {
                    Vector3 dir = Quaternion.Euler(0f, k * (360f / YieldPolicy.RingDirections), 0f) * away;
                    // RC171b: a miss at the body's height is probed again on the stair heights
                    if (!SampleSpot(center + dir * radius, center.y, 0.5f, out Vector3 point, out bool stair)) { Count("offNavMesh"); continue; }
                    if (Mathf.Abs(point.y - center.y) > (stair ? YieldPolicy.MaxStairSpotHeight : MaxSpotHeight)) { Count("heightChange"); continue; }
                    if (new Vector2(point.x - center.x, point.z - center.z).magnitude < 0.4f) { Count("tooNear"); continue; }
                    if (YieldReadiness.InsideTraversalLane(point, laneFollowers)) { Count("traversalLane"); continue; }   // RC184 (item 13 A)
                    float straight = Vector3.Distance(center, point);
                    var spot = Spot(from, threat, tdx, tdz, threatMoving, tSpeed, other.Body.IsPlayer, point, straight, NearestFixed(point, self.Bot), memory, hasLastDir);
                    if (!YieldPolicy.ScoreSpot(spot, out float preCost, out string reject)) { Count(reject); continue; }
                    if (!OutsidePlayerZone(point)) { Count("inPlayerPath"); continue; }
                    RingCandidates.Add(new Candidate { Point = point, PreCost = preCost, Stair = stair });
                }
                RingCandidates.Sort((a, b) => a.PreCost.CompareTo(b.PreCost));
                foreach (var c in RingCandidates)
                {
                    if (pathCalcs >= GroupPathCalculationsPerAgent || result.Count >= GroupOptionsPerAgent || ringOptions >= perRing) break;
                    pathCalcs++;
                    Vector3[] corners;
                    float length;
                    int linkId = -1;
                    if (!NavMesh.CalculatePath(center, c.Point, NavMesh.AllAreas, SearchPath) || SearchPath.status != NavMeshPathStatus.PathComplete)
                    {
                        // RC258: or over one published walk link (the next flight of a staircase the NavMesh does not join)
                        if (!TryLinkPath(self.Bot, center, c.Point, ref linkQueries, out corners, out length, out linkId)) { Count("noPath"); continue; }
                    }
                    else
                    {
                        corners = SearchPath.corners;
                        length = PathLength(corners);
                    }
                    // RC171b: a stair spot only along the flight itself (not a walk round to another floor); RC258: a way over a
                    // link has its own bound (YieldPolicy.LinkYieldMaxPath)
                    if (linkId < 0 && c.Stair && !YieldPolicy.StairSpotOk(c.Point.y - center.y, new Vector2(c.Point.x - center.x, c.Point.z - center.z).magnitude, length))
                    { Count("stairDetour"); continue; }
                    // RC165e: the whole path, not only the spot, must keep clear of the player (and the threat).
                    if (!PathClear(corners, PlayerPosition())) { Count("pathCrossesPlayer"); continue; }
                    if (!OwnSide(corners)) { Count("pathPassesPlayer"); continue; }
                    if (!other.Body.IsPlayer && !PathClear(corners, threat)) { Count("pathCrossesThreat"); continue; }
                    var spot = Spot(from, threat, tdx, tdz, threatMoving, tSpeed, other.Body.IsPlayer, c.Point, length, NearestFixed(c.Point, self.Bot), memory, hasLastDir);
                    if (!YieldPolicy.ScoreSpot(spot, out float cost, out string reject)) { Count(reject); continue; }
                    result.Add(new SpotOption { Point = c.Point, Corners = (Vector3[])corners.Clone(), Length = length, Cost = cost, Stair = c.Stair, LinkId = linkId });
                    ringOptions++;
                }
                if (pathCalcs >= GroupPathCalculationsPerAgent) break;
            }
            // RC166e: while the player walks, walk-ahead spots are offered too (at a higher cost), so the
            // planner can send a follower in front further down a lane to make room for the one behind it.
            if (!self.Hold && (result.Count == 0 || PlayerMoving() || flight)) SearchLeadAhead(self, center, result, ref linkQueries, flight);
            int leads = 0;
            foreach (var o in result) if (o.LeadAhead) leads++;
            if (YieldStepPolicy.LeadOnly(flight, leads)) result.RemoveAll(o => !o.LeadAhead);   // RC264
            return result;
        }

        /// <summary>
        /// RC166c: no ordinary spot (single-file lane): walk ahead along the lane, away from the player, to
        /// a spot just past the player's sweep. The path may never turn back toward the player.
        /// </summary>
        private static void SearchLeadAhead(Participant self, Vector3 center, List<SpotOption> result, ref int linkQueries, bool flight = false)
        {
            if (Bodies.Count == 0) return;
            Participant pl = Bodies[0];
            Vector3 ppos = pl.Position;
            if (Mathf.Abs(ppos.y - center.y) > YieldPolicy.MaxStairSpotHeight) return;   // RC171b: was 1.5 m (a player on the next steps)
            float pSpeed = Mathf.Sqrt(pl.Body.VX * pl.Body.VX + pl.Body.VZ * pl.Body.VZ);
            Vector3 away = new Vector3(center.x - ppos.x, 0f, center.z - ppos.z);
            float d0 = away.magnitude;
            if (d0 > 1e-3f) away /= d0;
            else if (pSpeed >= YieldPolicy.MovingSpeed) away = new Vector3(pl.Body.VX / pSpeed, 0f, pl.Body.VZ / pSpeed);
            else return;
            float reach = YieldPolicy.LeadAheadReach(pSpeed);
            float first = Mathf.Max(1.5f, reach - d0 + 0.3f);
            int calcs = 0, added = 0;
            for (int r = 0; r < 2; r++)
            {
                float radius = first + r * YieldPolicy.LeadAheadStep;
                foreach (float angle in LeadAheadAngles)
                {
                    if (calcs >= LeadAheadPathCalculations || added >= OptionsPerRing) return;
                    Vector3 dir = Quaternion.Euler(0f, angle, 0f) * away;
                    // RC267: on a stair flight as deep as the flight goes over the distance (a long, steep flight's foot)
                    float maxDy = flight ? YieldPolicy.FlightLeadHeight(radius) : YieldPolicy.MaxStairSpotHeight;
                    // RC171b: a single-file lane is often a stairwell: probe the stair heights too
                    Vector3 point; bool stair;
                    bool sampled = flight ? SampleFlightSpot(center + dir * radius, center.y, 0.8f, maxDy, out point, out stair)
                                          : SampleSpot(center + dir * radius, center.y, 0.8f, out point, out stair);
                    if (!sampled) { Count("leadOffNavMesh"); continue; }
                    if (Mathf.Abs(point.y - center.y) > (stair ? maxDy : MaxSpotHeight)) { Count("leadHeightChange"); continue; }
                    if (YieldReadiness.InsideTraversalLane(point, laneFollowers)) { Count("leadTraversalLane"); continue; }
                    if (NearestFixed(point, self.Bot) < YieldPolicy.SpotOccupiedMetres) { Count("leadOccupied"); continue; }
                    bool duplicate = false;
                    foreach (var o in result) if (new Vector2(o.Point.x - point.x, o.Point.z - point.z).magnitude < 0.5f) duplicate = true;
                    if (duplicate) continue;
                    calcs++;
                    Vector3[] corners;
                    float length;
                    int linkId = -1;
                    if (!NavMesh.CalculatePath(center, point, NavMesh.AllAreas, SearchPath) || SearchPath.status != NavMeshPathStatus.PathComplete)
                    {
                        // RC258: or over one published walk link (up or down the next flight)
                        if (!TryLinkPath(self.Bot, center, point, ref linkQueries, out corners, out length, out linkId)) { Count("leadNoPath"); continue; }
                    }
                    else
                    {
                        corners = SearchPath.corners;
                        length = PathLength(corners);
                    }
                    if (length > YieldPolicy.LeadAheadMaxPath) { Count("leadTooLong"); continue; }
                    if (pathXs.Length < corners.Length) { pathXs = new float[corners.Length * 2]; pathZs = new float[corners.Length * 2]; }
                    for (int i = 0; i < corners.Length; i++) { pathXs[i] = corners[i].x; pathZs[i] = corners[i].z; }
                    if (!YieldPolicy.LeadAheadPathOk(pathXs, pathZs, corners.Length, ppos.x, ppos.z, reach, out string why)) { Count(why); continue; }
                    if (!PathClear(corners, ppos)) { Count("pathCrossesPlayer"); continue; }
                    if (linkId < 0 && stair && !YieldPolicy.StairSpotOk(point.y - center.y, new Vector2(point.x - center.x, point.z - center.z).magnitude, length, maxDy))
                    { Count("leadStairDetour"); continue; }
                    if (Mathf.Abs(point.y - center.y) > YieldPolicy.MaxStairSpotHeight) DeepFlightLeads++;   // RC267
                    result.Add(new SpotOption
                    {
                        Point = point, Corners = (Vector3[])corners.Clone(), Length = length,
                        Cost = YieldPolicy.LeadAheadCost + length, LeadAhead = true, Stair = stair, LinkId = linkId, Flight = flight   // RC264
                    });
                    added++;
                }
            }
        }

        /// <summary>A spot used by a follower that only makes way must also stay out of the player's path.</summary>
        private static bool OutsidePlayerZone(Vector3 point) => !TargetThreatenedByPlayer(point);

        private static void StartYield(Participant self, Participant other, YieldPolicy.Decision decision, SpotOption option,
            Memory memory, float now, bool madeWay)
        {
            Vector3 from = self.Position;
            Vector3 step = option.Point - from;
            step.y = 0f;
            Vector3 stepDir = step.sqrMagnitude > 1e-4f ? step.normalized : Vector3.forward;
            var active = new Active
            {
                Bot = self.Bot, Start = from, Target = option.Point, LastPos = from, StartedAt = now, LastProgressAt = now,
                Other = madeWay ? "group" : other.Body.IsPlayer ? "player" : other.Bot?.Profile?.Nickname ?? "follower",
                Reason = decision.Reason, Side = 0, Distance = decision.Distance,
                SpeedAtStart = self.Player != null ? self.Player.Speed : -1f,
                DestSpeedAtStart = self.Bot.Mover != null ? self.Bot.Mover.DestMoveSpeed : -1f,
                Corners = option.Corners, CornerIndex = option.Corners.Length > 1 ? 1 : 0, PathLength = option.Length,
                FromPlayer = other.Body.IsPlayer || madeWay, NextReplanCheckAt = now + ReplanCheckSeconds,
                MaxSeconds = Mathf.Min(MaxYieldSecondsCap, BaseYieldSeconds + option.Length * YieldSecondsPerMetre),
                LinkId = option.LinkId,   // RC258
                LastGroundedAt = now, LastOnNavMeshAt = now, Flight = option.Flight   // RC264
            };
            WayArrays(active, option.Corners, from, option.Point);   // RC264
            // RC165e: a follower that was walking its own (PIT) path stops it first so the two do not fight.
            if (self.Body.Priority == YieldPriority.Moving && self.Bot.Mover != null && self.Bot.Mover.HasPathAndNoComplete &&
                MovementWriters.TryEnterFollow(self.Bot, "collisionYieldStop", out var stopScope, out _))   // RC179 (item 4)
            {
                using (stopScope) MovementWriters.StopMover(self.Bot);
                active.StoppedMover = true;
            }
            Yielding[self.Bot.ProfileId] = active;
            ColumnHold.End(self.Bot, "yield");   // RC265
            memory.LastYieldAt = now;
            memory.LastDirX = stepDir.x;
            memory.LastDirZ = stepDir.z;
            memory.LastDirAt = now;
            Starts++;
            if (option.Stair) StairYields++;   // RC171b
            if (option.LinkId >= 0) LinkYields++;   // RC258
            if (option.Flight) FlightYields++;   // RC264
            if (decision.Reason == ExitClearPolicy.ClearReason) ClearYieldsStarted++;   // RC259
            bool latchIgnored = YieldReadiness.LatchIgnored(self.Bot);   // RC171c; RC184: Core v2's followers have no legacy latch
            if (latchIgnored) LatchIgnoredYields++;
            if (other.Body.IsPlayer && playerBlockedSince >= 0f) playerBlockerYielded = true;
            V2Log.Event("yield.start", self.Bot, new
            {
                other = active.Other,
                otherPriority = other.Body.Priority.ToString(),
                reason = decision.Reason,
                side = option.LeadAhead ? "leadAhead" : "navMesh",
                stair = option.Stair,   // RC171b: the spot is up or down a staircase
                flight = option.Flight,   // RC264: walked ahead along the stair flight the follower stood on
                link = option.LinkId >= 0 ? (object)new { id = option.LinkId, kind = LinkKind(option.LinkId) } : null,   // RC258: the way crosses this published walk link
                dy = Math.Round(option.Point.y - from.y, 2),
                latchIgnored,   // RC171c: yielded past a bare legacy terminal recovery latch (Follow owns the writer)
                group = Conflicts.Count > 1 || madeWay,
                madeWay,
                distance = decision.Distance,
                dir = new { x = Math.Round(stepDir.x, 2), z = Math.Round(stepDir.z, 2) },
                pathLength = Math.Round(option.Length, 2),
                corners = option.Corners.Length,
                threatMoving = Mathf.Sqrt(other.Body.VX * other.Body.VX + other.Body.VZ * other.Body.VZ) >= YieldPolicy.MovingSpeed,
                selfMoving = self.Body.Priority == YieldPriority.Moving,
                stoppedMover = active.StoppedMover,
                rejected = new Dictionary<string, int>(RejectCounts),
                playerSpeed = Math.Round(active.SpeedAtStart, 2),
                moverDestSpeed = Math.Round(active.DestSpeedAtStart, 2),
                hold = self.Hold,
                separation = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(other.Position.x, other.Position.z)),
                target = V(option.Point)
            });
        }

        private static YieldPolicy.SpotInput Spot(Vector3 self, Vector3 threat, float tdx, float tdz, bool threatMoving,
            float threatSpeed, bool threatIsPlayer, Vector3 point, float pathLength, float nearestOther, Memory memory, bool hasLastDir)
            => new YieldPolicy.SpotInput
        {
            SelfX = self.x, SelfZ = self.z, ThreatX = threat.x, ThreatZ = threat.z, ThreatDirX = tdx, ThreatDirZ = tdz,
            ThreatMoving = threatMoving, ThreatSpeed = threatSpeed, ThreatIsPlayer = threatIsPlayer,
            SpotX = point.x, SpotZ = point.z, PathLength = pathLength, NearestOther = nearestOther,
            LastDirX = memory.LastDirX, LastDirZ = memory.LastDirZ, HasLastDir = hasLastDir
        };

        private static void Count(string reason)
        {
            RejectCounts.TryGetValue(reason, out int n);
            RejectCounts[reason] = n + 1;
        }

        private static string TopReject()
        {
            string top = "none"; int best = 0;
            foreach (var kv in RejectCounts) if (kv.Value > best) { best = kv.Value; top = kv.Key; }
            return top;
        }

        private static float PathLength(Vector3[] corners)
        {
            float length = 0f;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        private static bool PlayerComingAt(YieldPolicy.Body self, YieldPolicy.Body player)
        {
            float speed = Mathf.Sqrt(player.VX * player.VX + player.VZ * player.VZ);
            if (speed < YieldPolicy.MovingSpeed) return false;
            float dx = self.X - player.X, dz = self.Z - player.Z;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            return d > 1e-3f && (player.VX * dx + player.VZ * dz) / (speed * d) > 0.5f;
        }

        private static Vector3 PlayerPosition() => Bodies.Count > 0 ? Bodies[0].Position : new Vector3(float.MaxValue, 0f, float.MaxValue);

        private static bool PlayerMoving()
        {
            if (Bodies.Count == 0) return false;
            var b = Bodies[0].Body;
            return Mathf.Sqrt(b.VX * b.VX + b.VZ * b.VZ) >= YieldPolicy.MovingSpeed;
        }

        private static bool OwnSide(Vector3[] corners)
        {
            if (corners == null || corners.Length < 2 || Bodies.Count == 0) return true;
            if (pathXs.Length < corners.Length) { pathXs = new float[corners.Length * 2]; pathZs = new float[corners.Length * 2]; }
            for (int i = 0; i < corners.Length; i++) { pathXs[i] = corners[i].x; pathZs[i] = corners[i].z; }
            Vector3 p = PlayerPosition();
            return YieldPolicy.PathStaysOnOwnSide(pathXs, pathZs, corners.Length, p.x, p.z);
        }

        /// <summary>RC166e: someone stands right in front of a yielding follower's next step.</summary>
        private static bool BodyInTheWay(BotOwner self, Vector3 pos, Vector3 dir)
        {
            for (int i = 0; i < Bodies.Count; i++)
            {
                var b = Bodies[i];
                if (b.Bot != null && ReferenceEquals(b.Bot, self)) continue;
                if (Mathf.Abs(b.Position.y - pos.y) > 1.5f) continue;
                if (YieldPolicy.BodyAhead(pos.x, pos.z, dir.x, dir.z, b.Position.x, b.Position.z, b.Body.VX, b.Body.VZ, b.Body.IsPlayer)) return true;
            }
            return false;
        }

        private static bool PathClear(Vector3[] corners, Vector3 body)
        {
            if (corners == null || corners.Length < 2) return true;
            if (pathXs.Length < corners.Length) { pathXs = new float[corners.Length * 2]; pathZs = new float[corners.Length * 2]; }
            for (int i = 0; i < corners.Length; i++) { pathXs[i] = corners[i].x; pathZs[i] = corners[i].z; }
            return YieldPolicy.PathKeepsClear(pathXs, pathZs, corners.Length, body.x, body.z, out _);
        }

        /// <summary>The player now stands near the yield target or is heading straight for it.</summary>
        private static bool TargetThreatenedByPlayer(Vector3 target)
        {
            if (Bodies.Count == 0) return false;
            var pl = Bodies[0].Body;
            float rx = target.x - pl.X, rz = target.z - pl.Z;
            float d = Mathf.Sqrt(rx * rx + rz * rz);
            if (d < YieldPolicy.PlayerClearance - 0.3f) return true;
            float speed = Mathf.Sqrt(pl.VX * pl.VX + pl.VZ * pl.VZ);
            if (speed < YieldPolicy.MovingSpeed) return false;
            float ux = pl.VX / speed, uz = pl.VZ / speed;
            float along = rx * ux + rz * uz, lateral = Mathf.Abs(rx * uz - rz * ux);
            return along > 0f && along <= YieldPolicy.SweepAheadFor(speed) && lateral < YieldPolicy.SweepHalfWidth * 0.8f;
        }

        /// <summary>
        /// RC166b: nearest body that will NOT be moved by this tick's group plan (the player, busy teammates)
        /// or a spot already reserved by a follower that is yielding; group-movable teammates are separated
        /// by <see cref="GroupYieldPlanner"/> instead.
        /// </summary>
        private static float NearestFixed(Vector3 point, BotOwner self)
        {
            float best = float.MaxValue;
            for (int i = 0; i < Bodies.Count; i++)
            {
                var b = Bodies[i];
                if (b.Bot != null && (ReferenceEquals(b.Bot, self) || GroupMovable.Contains(b.Bot.ProfileId) || Yielding.ContainsKey(b.Bot.ProfileId))) continue;
                if (Mathf.Abs(b.Position.y - point.y) > 1.5f) continue;
                float d = new Vector2(b.Position.x - point.x, b.Position.z - point.z).magnitude;
                if (d < best) best = d;
            }
            foreach (var a in Yielding.Values)
            {
                if (ReferenceEquals(a.Bot, self)) continue;
                if (Mathf.Abs(a.Target.y - point.y) > 1.5f) continue;
                float d = new Vector2(a.Target.x - point.x, a.Target.z - point.z).magnitude;
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>Distance to the nearest other body or another yielding follower's reserved spot.</summary>
        private static float NearestOther(Vector3 point, BotOwner self)
        {
            float best = float.MaxValue;
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Bot != null && ReferenceEquals(Bodies[i].Bot, self)) continue;
                Vector3 p = Bodies[i].Position;
                if (Mathf.Abs(p.y - point.y) > 1.5f) continue;
                float d = new Vector2(p.x - point.x, p.z - point.z).magnitude;
                if (d < best) best = d;
            }
            foreach (var a in Yielding.Values)
            {
                if (ReferenceEquals(a.Bot, self)) continue;
                if (Mathf.Abs(a.Target.y - point.y) > 1.5f) continue;
                float d = new Vector2(a.Target.x - point.x, a.Target.z - point.z).magnitude;
                if (d < best) best = d;
            }
            return best;
        }

        private static void Skip(Participant self, Participant other, YieldPolicy.Decision decision, string why, float now, Memory memory,
            Dictionary<string, int> rejected = null, int options = 0, string plannerWhy = null)
        {
            // Rate-limit through the cooldown so an unresolvable contact is reported once per 1.5 s.
            memory.LastYieldAt = now;
            V2Log.Event("yield.noSpot", self.Bot, new
            {
                other = other.Body.IsPlayer ? "player" : other.Bot?.Profile?.Nickname ?? "follower",
                reason = decision.Reason,
                lastRejection = why,
                // RC166c: this follower's own counts (RC166b reported the last follower searched), how many
                // options it had and why the group planner could use none of them.
                rejected = rejected ?? new Dictionary<string, int>(RejectCounts),
                options,
                planner = plannerWhy,
                distance = decision.Distance
            });
        }

        // ---------------- execution ----------------

        private static void DriveActive(float now)
        {
            if (Yielding.Count == 0) return;
            Ended.Clear();
            foreach (var kv in Yielding)
            {
                string end = Drive(kv.Value, now);
                if (end != null)
                {
                    if (end == "noProgress" || end == "commitRejected" || end.StartsWith("scopeRejected", StringComparison.Ordinal))
                        GetMemory(kv.Key).BlockedUntil = now + NoProgressBackoffSeconds;
                    if (end == "replan") GetMemory(kv.Key).LastYieldAt = -100f; // search again on the next evaluation
                    EmitEnd(kv.Value, end, now);
                    // RC166f: after stepping aside the follower stays put while the player is still close.
                    if (!end.StartsWith("busy", StringComparison.Ordinal) && end != "botUnavailable" && !end.StartsWith("error", StringComparison.Ordinal))
                        BeginRest(kv.Value.Bot, end, now);
                    Ended.Add(kv.Key);
                }
            }
            foreach (string key in Ended) Yielding.Remove(key);
        }

        private static string Drive(Active a, float now)
        {
            try
            {
                BotOwner bot = a.Bot;
                Player player = bot?.GetPlayer;
                if (player?.MovementContext == null || bot.IsDead) return "botUnavailable";
                if (!YieldReadiness.Eligibility(bot, out _, out string why)) return "busy:" + why;
                if (bot.Mover != null && bot.Mover.IsMoving) return "moverResumed";
                Vector3 pos = bot.Position;
                Vector3 toTarget = a.Target - pos;
                toTarget.y = 0f;
                // RC264: reached only at the spot's height (a body under it is on another floor)
                string arrive = YieldStepPolicy.ArriveEnd(toTarget.magnitude, pos.y - a.Target.y, ArriveMetres);
                if (arrive != null) return StepEnd(arrive);
                // RC264: no input for a body without ground (it fell or is falling)
                if (YieldReadiness.Supported(bot, player.MovementContext, now)) a.LastGroundedAt = now;   // RC266: a body standing on the NavMesh is grounded
                else if (YieldStepPolicy.StopAirborne(now - a.LastGroundedAt)) return StepEnd(YieldStepPolicy.Airborne);
                if (now - a.StartedAt > a.MaxSeconds) return "timeout";
                if (a.FromPlayer && now >= a.NextReplanCheckAt)
                {
                    a.NextReplanCheckAt = now + ReplanCheckSeconds;
                    if (TargetThreatenedByPlayer(a.Target)) return "replan";
                }
                // RC264: walk along the way's line, 0.6 m ahead of the body's place on it (YieldStepPolicy.Steer), not straight at
                // the next corner; a body beside its way or off the NavMesh stops
                Vector3 corner = a.Target;
                float lateral = 0f;
                Vector3 onLine = pos;
                if (a.Xs != null && a.Xs.Length > 1)
                {
                    int segment = Mathf.Max(0, a.CornerIndex - 1);
                    if (YieldStepPolicy.Steer(a.Xs, a.Ys, a.Zs, a.Xs.Length, ref segment, pos.x, pos.y, pos.z, YieldStepPolicy.LookAheadMetres,
                            out float sx, out float sz, out lateral, out float qx, out float qz))
                    {
                        a.CornerIndex = segment + 1;
                        corner = new Vector3(sx, pos.y, sz);
                        onLine = new Vector3(qx, pos.y, qz);
                    }
                    if (YieldStepPolicy.IsOffPath(lateral)) return StepEnd(YieldStepPolicy.OffPath);
                }
                Vector3 to = corner - pos;
                to.y = 0f;
                if (to.sqrMagnitude < 1e-4f) to = toTarget;
                if (NavMesh.SamplePosition(pos, out NavMeshHit bodyHit, YieldStepPolicy.BodyNavMeshMetres, NavMesh.AllAreas))
                {
                    a.LastOnNavMeshAt = now;
                    // RC264: a NavMesh edge right ahead of a body beside its line: back onto the line first
                    if (to.sqrMagnitude > 1e-4f && NavMesh.Raycast(bodyHit.position, bodyHit.position + to.normalized * YieldStepPolicy.EdgeProbeMetres, out _, NavMesh.AllAreas) &&
                        YieldStepPolicy.Recenter(true, lateral))
                    {
                        Vector3 back = onLine - pos;
                        back.y = 0f;
                        if (back.sqrMagnitude > 1e-4f) { to = back; if (a.Recentered++ == 0) RecenteredYields++; }
                    }
                }
                else if (YieldStepPolicy.StopOffNavMesh(now - a.LastOnNavMeshAt)) return StepEnd(YieldStepPolicy.OffNavMesh);
                // RC166e: never walk through a body. Wait (zero input) while someone stands right in front;
                // after 0.6 s give up and let the group re-plan (RC166d raid: yielding followers walked
                // through teammates that had stopped on their path, and past the player in a lane).
                bool blocked = BodyInTheWay(bot, pos, to);
                if (blocked)
                {
                    if (a.BlockedSince < 0f) a.BlockedSince = now;
                    if (now - a.BlockedSince > BodyAheadWaitSeconds) return "bodyAhead";
                    a.LastProgressAt = now;
                }
                else a.BlockedSince = -1f;
                if ((pos - a.LastPos).sqrMagnitude >= MinProgressMetres * MinProgressMetres)
                {
                    a.LastPos = pos;
                    a.LastProgressAt = now;
                }
                else if (now - a.LastProgressAt > ProgressCheckSeconds && now - a.StartedAt > ProgressCheckSeconds)
                {
                    return "noProgress";
                }
                if (!MovementWriters.TryEnterFollow(bot, "collisionYield", out var scope, out string block))   // RC179 (item 4)
                    return "scopeRejected:" + block;
                using (scope)
                {
                    if (bot.Mover != null && bot.Mover.DestMoveSpeed < YieldMoveSpeed)
                    {
                        MovementWriters.SetTargetMoveSpeed(bot, YieldMoveSpeed);
                        a.SpeedRaised = true;
                    }
                    Vector3 dir = to.normalized;
                    Vector3 local = Quaternion.Euler(0f, 0f, player.Rotation.x) * new Vector3(dir.x, dir.z, 0f);
                    Vector2 input = new Vector2(local.x, local.y);
                    if (input.sqrMagnitude < 1e-4f) return "degenerateInput";
                    if (!MovementWriters.TryCommitMove(bot, player, blocked ? Vector2.zero : input.normalized))
                        return "commitRejected";
                    if (blocked) a.WaitFrames++;
                }
                a.Frames++;
                return null;
            }
            catch (Exception ex)
            {
                return "error:" + ex.GetType().Name;
            }
        }

        /// <summary>RC264: an end by the walk rules, counted.</summary>
        private static string StepEnd(string reason)
        {
            StepEnds.TryGetValue(reason, out int n);
            StepEnds[reason] = n + 1;
            return reason;
        }

        /// <summary>RC264: the way as the walk follows it - the body's start, the path's corners after the first, the spot.</summary>
        private static void WayArrays(Active a, Vector3[] corners, Vector3 from, Vector3 target)
        {
            int n = corners != null && corners.Length > 1 ? corners.Length : 2;
            a.Xs = new float[n]; a.Ys = new float[n]; a.Zs = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 c = corners != null && corners.Length > 1 ? corners[i] : (i == 0 ? from : target);
                a.Xs[i] = c.x; a.Ys[i] = c.y; a.Zs[i] = c.z;
            }
            a.CornerIndex = 1;
        }

        /// <summary>RC264: the NavMesh around the body climbs like a stair flight (probed along and across the way away from the threat).</summary>
        /// <summary>RC265: the NavMesh climbs like a stair flight around this point (along the axis or across it).</summary>
        internal static bool OnFlightAt(Vector3 center, Vector3 axis)
        {
            try { return axis.sqrMagnitude > 1e-4f && OnFlight(center, axis.normalized); }
            catch { return false; }
        }

        private static bool OnFlight(Vector3 center, Vector3 away)
        {
            Vector3 side = new Vector3(-away.z, 0f, away.x);
            return FlightAlong(center, away) || FlightAlong(center, side);
        }

        private static bool FlightAlong(Vector3 center, Vector3 axis)
        {
            float span = YieldStepPolicy.FlightProbeMetres;
            if (!NavMeshHeight(center + axis * span, center.y, out float ya) || !NavMeshHeight(center - axis * span, center.y, out float yb)) return false;
            return YieldStepPolicy.Flight(ya - yb, 2f * span);
        }

        private static bool NavMeshHeight(Vector3 probe, float y, out float height)
        {
            height = float.NaN;
            if (!NavMesh.SamplePosition(new Vector3(probe.x, y, probe.z), out NavMeshHit hit, 0.8f, NavMesh.AllAreas)) return false;
            if (new Vector2(hit.position.x - probe.x, hit.position.z - probe.z).magnitude > 0.2f) return false;
            height = hit.position.y;
            return true;
        }

        private static void EndAll(string reason)
        {
            if (Yielding.Count == 0) return;
            float now = Time.time;
            foreach (var a in Yielding.Values) EmitEnd(a, reason, now);
            Yielding.Clear();
        }

        private static void EmitEnd(Active a, string reason, float now)
        {
            Vector3 pos = a.Bot != null ? a.Bot.Position : a.Start;
            if (a.LinkId >= 0)   // RC258
            {
                string key = reason != null && reason.IndexOf(':') > 0 ? reason.Substring(0, reason.IndexOf(':')) : reason ?? "none";
                // RC259: the follower's own crossing took the body over mid-way (the link way is the crossing's way): handed over, not cut short
                if ((string.Equals(reason, "busy:coreV2Route", StringComparison.Ordinal) || string.Equals(reason, "busy:agentCrossing", StringComparison.Ordinal))) { key = "handedToCrossing"; LinkYieldsHanded++; }
                LinkYieldEnds.TryGetValue(key, out int n); LinkYieldEnds[key] = n + 1;
                if (reason == "arrived") LinkYieldsArrived++;
            }
            V2Log.Event("yield.end", a.Bot, new
            {
                other = a.Other,
                endReason = reason,
                seconds = Math.Round(now - a.StartedAt, 2),
                frames = a.Frames,
                waitFrames = a.WaitFrames,
                moved = Math.Round(Vector2.Distance(new Vector2(a.Start.x, a.Start.z), new Vector2(pos.x, pos.z)), 2),
                remaining = Math.Round(Vector2.Distance(new Vector2(a.Target.x, a.Target.z), new Vector2(pos.x, pos.z)), 2),
                pathLength = Math.Round(a.PathLength, 2),
                cornerReached = a.CornerIndex,
                side = a.Side,
                speedRaised = a.SpeedRaised,
                playerSpeedAtEnd = a.Bot?.GetPlayer != null ? Math.Round(a.Bot.GetPlayer.Speed, 2) : -1,
                stateAtEnd = a.Bot?.GetPlayer != null ? a.Bot.GetPlayer.CurrentStateName.ToString() : "none",
                inputAtEnd = a.Bot?.GetPlayer != null ? Math.Round(a.Bot.GetPlayer.InputDirection.magnitude, 2) : -1,
                canWalkAtEnd = a.Bot?.GetPlayer?.MovementContext != null && a.Bot.GetPlayer.MovementContext.CanWalk,
                link = a.LinkId >= 0 ? (int?)a.LinkId : null,   // RC258
                dyAtEnd = Math.Round(pos.y - a.Start.y, 2)
            });
        }

        // ---------------- player blocked ----------------

        private static void TrackPlayerBlocked(Player player, float now)
        {
            Vector2 input = player.InputDirection;
            if (input.sqrMagnitude < 0.01f && player.MovementContext != null) input = player.MovementContext.MovementDirection;
            Vector3 v = player.Velocity;
            bool wantsToMove = input.sqrMagnitude >= 0.01f;
            bool slow = new Vector2(v.x, v.z).magnitude < PlayerBlockedSpeed;
            Participant blocker = default;
            bool found = false;
            if (wantsToMove && slow)
            {
                // Inverse of BotMover.TurnMove: local input rotated back by the body yaw.
                Vector3 w = Quaternion.Euler(0f, 0f, -player.Rotation.x) * new Vector3(input.x, input.y, 0f);
                Vector3 want = new Vector3(w.x, 0f, w.y);
                if (want.sqrMagnitude > 1e-4f)
                {
                    want.Normalize();
                    float best = float.MaxValue;
                    for (int i = 1; i < Bodies.Count; i++)
                    {
                        Vector3 d = Bodies[i].Position - player.Position;
                        if (Mathf.Abs(d.y) > 1.5f) continue;
                        d.y = 0f;
                        float m = d.magnitude;
                        if (m > PlayerApproachLimit || m < 1e-3f || Vector3.Dot(d / m, want) < 0.5f) continue;
                        if (m < best) { best = m; blocker = Bodies[i]; found = true; }
                    }
                }
            }
            if (found)
            {
                if (playerBlockedSince < 0f)
                {
                    playerBlockedSince = now;
                    playerBlocker = blocker.Bot?.Profile?.Nickname ?? "follower";
                    playerBlockerYielded = IsYielding(blocker.Bot);
                    playerBlockerWhy = blocker.Body.CanYield ? "eligible" : blocker.Why + "/" + blocker.Body.Priority;
                }
                else if (IsYielding(blocker.Bot))
                {
                    playerBlockerYielded = true;
                }
                return;
            }
            if (playerBlockedSince >= 0f)
            {
                float seconds = now - playerBlockedSince;
                if (seconds >= PlayerBlockedReportSeconds)
                    V2Log.Event("yield.playerBlocked", null, new
                    {
                        seconds = Math.Round(seconds, 2),
                        blocker = playerBlocker,
                        blockerYielded = playerBlockerYielded,
                        blockerState = playerBlockerWhy
                    });
                playerBlockedSince = -1f;
            }
        }

        private const float PlayerApproachLimit = 0.9f;

        private static void TrackPairContacts(float now)
        {
            for (int i = 1; i < Bodies.Count; i++)
                for (int j = i + 1; j < Bodies.Count; j++)
                {
                    Participant a = Bodies[i], b = Bodies[j];
                    string key = string.CompareOrdinal(a.Bot.ProfileId, b.Bot.ProfileId) < 0 ? a.Bot.ProfileId + "|" + b.Bot.ProfileId : b.Bot.ProfileId + "|" + a.Bot.ProfileId;
                    bool level = Mathf.Abs(a.Position.y - b.Position.y) <= 1.5f;
                    float d = new Vector2(a.Position.x - b.Position.x, a.Position.z - b.Position.z).magnitude;
                    PairContacts.TryGetValue(key, out Contact c);
                    if (c == null)
                    {
                        if (!level || d >= PairEnterMetres) continue;
                        c = new Contact
                        {
                            Since = now, Bot = a.Bot,
                            FirstState = (IsYielding(a.Bot) ? "yielding" : a.Body.CanYield ? "eligible" : a.Why) + "+" +
                                         (IsYielding(b.Bot) ? "yielding" : b.Body.CanYield ? "eligible" : b.Why),
                            FirstPriority = a.Body.Priority + "+" + b.Body.Priority
                        };
                        PairContacts[key] = c;
                    }
                    if (d < c.MinDistance) c.MinDistance = d;
                    if (IsYielding(a.Bot) || IsYielding(b.Bot)) c.Yielded = true;
                    if (level && d < PairExitMetres) continue;
                    PairContacts.Remove(key);
                    float seconds = now - c.Since;
                    if (seconds >= ContactReportSeconds)
                        V2Log.Event("yield.contactFollowers", a.Bot, new
                        {
                            other = b.Bot.Profile?.Nickname,
                            seconds = Math.Round(seconds, 2),
                            minDistance = Math.Round(c.MinDistance, 2),
                            states = c.FirstState,
                            priorities = c.FirstPriority,
                            yieldingDuringContact = c.Yielded
                        });
                }
        }

        private static void TrackContacts(float now)
        {
            if (Bodies.Count == 0) return;
            Participant player = Bodies[0];
            float playerSpeed = Mathf.Sqrt(player.Body.VX * player.Body.VX + player.Body.VZ * player.Body.VZ);
            for (int i = 1; i < Bodies.Count; i++)
            {
                Participant f = Bodies[i];
                string id = f.Bot.ProfileId;
                bool level = Mathf.Abs(f.Position.y - player.Position.y) <= 1.5f;
                float d = new Vector2(f.Position.x - player.Position.x, f.Position.z - player.Position.z).magnitude;
                Contacts.TryGetValue(id, out Contact c);
                if (c == null)
                {
                    if (!level || d >= ContactEnterMetres) continue;
                    c = new Contact
                    {
                        Since = now, Bot = f.Bot,
                        FirstState = IsYielding(f.Bot) ? "yielding" : f.Body.CanYield ? "eligible" : f.Why,
                        FirstPriority = f.Body.Priority.ToString()
                    };
                    Contacts[id] = c;
                }
                if (d < c.MinDistance) c.MinDistance = d;
                if (playerSpeed > c.PlayerSpeedMax) c.PlayerSpeedMax = playerSpeed;
                if (IsYielding(f.Bot)) c.Yielded = true;
                if (level && d < ContactExitMetres) continue;
                Contacts.Remove(id);
                float seconds = now - c.Since;
                if (seconds >= ContactReportSeconds)
                    V2Log.Event("yield.contact", f.Bot, new
                    {
                        seconds = Math.Round(seconds, 2),
                        minDistance = Math.Round(c.MinDistance, 2),
                        followerState = c.FirstState,
                        followerPriority = c.FirstPriority,
                        yieldedDuringContact = c.Yielded,
                        playerSpeedMax = Math.Round(c.PlayerSpeedMax, 2)
                    });
            }
        }

        /// <summary>World direction the player is pressing (inverse of BotMover.TurnMove).</summary>
        private static bool TryGetPlayerIntent(Player player, out Vector3 dir)
        {
            dir = default;
            Vector2 input = player.InputDirection;
            if (input.sqrMagnitude < 0.01f && player.MovementContext != null) input = player.MovementContext.MovementDirection;
            if (input.sqrMagnitude < 0.01f) return false;
            Vector3 w = Quaternion.Euler(0f, 0f, -player.Rotation.x) * new Vector3(input.x, input.y, 0f);
            dir = new Vector3(w.x, 0f, w.y);
            if (dir.sqrMagnitude < 1e-4f) return false;
            dir.Normalize();
            return true;
        }

        private static Memory GetMemory(string id)
        {
            if (!Memories.TryGetValue(id, out Memory m))
            {
                m = new Memory();
                Memories[id] = m;
            }
            return m;
        }

        private static int StableId(string profileId)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in profileId) h = h * 31 + c;
                return h == int.MinValue ? int.MinValue + 1 : h;
            }
        }

        private static string LinkKind(int id)
            => global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.TryGetEdge(id, out var e) && e != null ? e.Kind.ToString() : null;

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
