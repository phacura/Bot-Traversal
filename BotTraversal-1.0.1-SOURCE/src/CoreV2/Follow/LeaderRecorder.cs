#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using EFT.Vaulting;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC185 (retirement plan, items 12 "capture" and 13 B): Core v2's own recording of the player, so the legacy learner is
    /// no longer needed. Every frame of the raid (LeaderCapture.Tick):
    ///  - the footprint: a breadcrumb at every state change, and otherwise every 0.1 s when the body moved 0.5 m, 0.5 s
    ///    passed, it turned 25 degrees or changed between crouched and standing (60 s / 256 points);
    ///  - the demonstrations, read from EFT's player states (polled, no event hook): Vault / Climb (ClimbOver / ClimbUp, with
    ///    EFT's own vaulting parameters and the obstacle's bounds), Jump (Jump state to landing; cancelled by a vault), DropDown
    ///    (off the ground without a jump or a vault, landing lower) and WalkThrough (breadcrumb steps the plain NavMesh cannot
    ///    walk, or crouch passages), (RC187) each landing just short of a drop at one of its published DropDown links, and
    ///    (RC186) each crossing of one of Core v2's own published WalkThrough links, either
    ///    way, as the legacy learner's known WalkThrough route facts did (a door both sides of which are on the NavMesh);
    ///  - Jump / DropDown / WalkThrough pass the same intake gate as the legacy learner's (LearningAudit.Judge) and a Jump or
    ///    DropDown only where the plain NavMesh does not walk it;
    ///  - each demonstration's settled ends (a NavMesh point under the start, and under the first grounded breadcrumb after
    ///    the landing) and its record in nativeproven.json form, the same fields the importer reads.
    /// The rules and numbers are <see cref="CapturePolicy"/>'s (the legacy learner's). No map, place or object names.
    /// </summary>
    internal static class LeaderRecorder
    {
        private sealed class Crumb
        {
            public TrailPoint P;
            public string State;
            public bool Sprint;
            public Vector3 Pos;
        }

        private sealed class Demo
        {
            public TrailEpisode Ep;
            public Dictionary<string, object> Record;
            public bool Disabled, SettleOpen;
            public float SettleUntil;
            public string HoldNoted;
        }

        private sealed class WalkRun
        {
            public int StartSeq, EndSeq;
            public Vector3 StartPos, EndPos, LastDir;
            public float StartAt, LastAt, Pose = 1f;
            public bool Crouch, Sprint;
            public readonly List<Vector3> Samples = new List<Vector3>();
        }

        private static readonly List<Crumb> Crumbs = new List<Crumb>();
        private static readonly List<Demo> Demos = new List<Demo>();
        private static readonly Dictionary<string, int> ByKind = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> Rejected = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> Holds = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly NavMeshPath PathScratch = new NavMeshPath();
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private static Player observed;
        private static int seq, episodeIds, chainIds, events;
        private static float nextCheckAt, lastCrumbAt, walkSuppressUntil;
        private static Vector3 lastPos, lastDir, framePos;
        private static bool haveLast, haveFrame, wasGrounded;
        private static string lastState;
        private static Demo lastDemo;

        private static bool vaultActive, vaultLanding;
        private static string vaultKind, vaultMode;
        private static Vector3 vaultStart, vaultDir;
        private static float vaultAt, vaultSpeed;
        private static int vaultSeq;
        private static Dictionary<string, object> vaultNative, vaultObstacle;

        private static bool jumpActive, jumpLanding;
        private static string jumpMode;
        private static Vector3 jumpStart, jumpDir;
        private static float jumpAt, jumpSpeed;
        private static int jumpSeq;

        private static bool dropActive;
        private static string dropMode;
        private static Vector3 dropStart, dropDir;
        private static float dropAt, dropSpeed;
        private static int dropSeq;

        private static WalkRun walk;

        private static readonly List<TraversalEdge> Known = new List<TraversalEdge>();   // RC186: Core v2's published links
        private static float knownAt = float.NegativeInfinity;

        internal static int PointsRecorded, SettledEnds, UnsettledEnds, Chained, Teleports, Errors;
        internal static int KnownCrossings;   // RC186
        internal static int SmallDrops, ShortWalks, LongDrops;   // RC188: a drop under 0.55 m of its own, a needed walk under 0.85 m, a drop over the legacy 3 m
        internal static int KnownWalkedPlain;   // RC206: link-shaped steps the plain NavMesh walks short (not a crossing of the link)
        internal static int KnownHops;   // RC207: short landings through a published WalkThrough registered as its crossing
        internal static int KnownShorts;   // RC189: short demonstrations registered as a crossing of a published WalkThrough

        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        internal static void ResetRaid()
        {
            observed = null;
            Clear();
            ByKind.Clear(); Rejected.Clear(); Holds.Clear();
            PointsRecorded = SettledEnds = UnsettledEnds = Chained = Teleports = Errors = 0;
            KnownCrossings = 0;
            SmallDrops = ShortWalks = LongDrops = 0;   // RC188
            KnownShorts = 0;   // RC189
            KnownWalkedPlain = 0;   // RC206
            KnownHops = 0;   // RC207
            events = 0;
        }

        /// <summary>A new raid or another player: nothing open, nothing recorded.</summary>
        private static void Clear()
        {
            Crumbs.Clear(); Demos.Clear();
            seq = episodeIds = chainIds = 0;
            nextCheckAt = lastCrumbAt = walkSuppressUntil = 0f;
            haveLast = haveFrame = wasGrounded = false;
            lastState = null; lastDemo = null;
            vaultActive = vaultLanding = jumpActive = jumpLanding = dropActive = false;
            vaultNative = vaultObstacle = null;
            walk = null;
            Known.Clear(); knownAt = float.NegativeInfinity;
        }

        // ---------------- what LeaderCapture reads ----------------
        internal static int NewestSequence => Crumbs.Count > 0 ? Crumbs[Crumbs.Count - 1].P.Seq : 0;

        /// <summary>
        /// RC206 (raid 20261129-170302, 1084.1 s, the small door): the first breadcrumb of a demonstration the player is still
        /// in (a walk run, a drop, a jump or a vault / climb not yet registered); int.MaxValue when none. A follower's chase
        /// retired the trail to the newest breadcrumb 0.1 s before the walk through the door and the drop behind it were
        /// registered - both began before that breadcrumb, so neither was owed and the follower took the plain NavMesh's 220 m
        /// way round. The trail keeps the cursor before this breadcrumb (TrailPolicy.RetireTo).
        /// </summary>
        internal static int OpenFromSequence
        {
            get
            {
                int open = int.MaxValue;
                if (walk != null && walk.StartSeq > 0) open = Math.Min(open, walk.StartSeq);
                if (dropActive && dropSeq > 0) open = Math.Min(open, dropSeq);
                if (jumpActive && jumpSeq > 0) open = Math.Min(open, jumpSeq);
                if (vaultActive && vaultSeq > 0) open = Math.Min(open, vaultSeq);
                return open;
            }
        }

        internal static void SnapshotTrail(List<TrailPoint> into)
        {
            into.Clear();
            foreach (Crumb c in Crumbs) into.Add(c.P);
        }

        /// <summary>Copies (the consumers keep them across frames) of the demonstrations of the last <paramref name="keepSeconds"/>.</summary>
        internal static void SnapshotEpisodes(List<TrailEpisode> into, float keepSeconds)
        {
            into.Clear();
            float since = Time.time - keepSeconds;
            foreach (Demo d in Demos)
            {
                TrailEpisode e = d.Ep;
                if (e.At < since) continue;
                into.Add(new TrailEpisode
                {
                    EpisodeId = e.EpisodeId, EdgeId = e.EdgeId, ChainId = e.ChainId, StartSeq = e.StartSeq, EndSeq = e.EndSeq, Kind = e.Kind,
                    RawStart = e.RawStart, RawEnd = e.RawEnd, Entry = e.Entry, Exit = e.Exit,
                    HasSettledStart = e.HasSettledStart, HasSettledEnd = e.HasSettledEnd, At = e.At
                });
            }
        }

        internal static Dictionary<string, object> Record(int episodeId) => Find(episodeId)?.Record;

        /// <summary>The learning audit's hold of the place (audit / disproof), else the recorder's own "disabled", else null.</summary>
        internal static string HoldReason(int episodeId)
        {
            Demo d = Find(episodeId);
            if (d == null) return null;
            string hold = LearningAudit.HoldAt(d.Ep.Kind, d.Ep.RawStart, d.Ep.RawEnd) ?? (d.Disabled ? LiveDemoPolicy.HoldDisabled : null);
            if (hold != null && d.HoldNoted == null) { d.HoldNoted = hold; Count(Holds, hold); }
            return hold;
        }

        private static Demo Find(int episodeId)
        {
            for (int i = Demos.Count - 1; i >= 0; i--) if (Demos[i].Ep.EpisodeId == episodeId) return Demos[i];
            return null;
        }

        internal static Dictionary<string, int> Episodes() => new Dictionary<string, int>(ByKind, StringComparer.Ordinal);
        internal static Dictionary<string, int> Rejections() => new Dictionary<string, int>(Rejected, StringComparer.Ordinal);
        internal static Dictionary<string, int> HoldCounts() => new Dictionary<string, int>(Holds, StringComparer.Ordinal);

        // ---------------- every frame ----------------
        internal static void Tick(Player player, float now)
        {
            if (player == null) return;
            try
            {
                if (!ReferenceEquals(player, observed)) { Clear(); observed = player; }
                var mc = player.MovementContext;
                if (mc == null) return;
                Vector3 pos = player.Position;
                if (!Finite(pos)) return;
                string state = player.CurrentStateName.ToString();
                bool grounded = mc.IsGrounded;
                if (haveFrame && Vector3.Distance(pos, framePos) > CapturePolicy.TeleportMetres)
                {
                    // a teleport: nothing open survives it, and the footprint does not join across it
                    Teleports++;
                    CancelOpen("teleport", now);
                    haveLast = false;
                    walk = null;
                }
                framePos = pos; haveFrame = true;
                if (lastState != null && state != lastState) StateChanged(player, lastState, state, pos, now);
                lastState = state;
                if (now >= nextCheckAt)
                {
                    nextCheckAt = now + CapturePolicy.CheckSeconds;
                    Breadcrumb(player, state, grounded, now, false);
                }
                UpdateVault(player, state, now);
                UpdateJump(player, state, grounded, now);
                UpdateDrop(player, state, grounded, now);
                if (walk != null && !dropActive && now - walk.LastAt >= CapturePolicy.WalkCloseSeconds) FinishWalk(now);
                Prune(now);
            }
            catch (Exception ex)
            {
                Errors++;
                if (Errors <= 3) V2Log.Warning("[BT] leader capture: " + ex.Message);
            }
        }

        // ---------------- the footprint ----------------
        private static void Breadcrumb(Player player, string state, bool grounded, float now, bool force)
        {
            var mc = player.MovementContext;
            Vector3 pos = player.Position;
            Vector3 dir = Flat(mc.PlayerRealForward);
            if (!Finite(pos) || dir.sqrMagnitude < 0.5f) return;
            float pose = mc.PoseLevel;
            Crumb prev = Crumbs.Count > 0 ? Crumbs[Crumbs.Count - 1] : null;
            bool boundary = prev != null && CapturePolicy.PostureBoundary(prev.P.Pose, pose);
            float metres = haveLast ? Vector3.Distance(pos, lastPos) : 0f;
            float turn = haveLast ? Vector3.Angle(dir, lastDir) : 0f;
            if (!CapturePolicy.Record(force, haveLast, boundary, metres, now - lastCrumbAt, turn)) return;
            bool contiguous = haveLast;
            haveLast = true; lastPos = pos; lastDir = dir; lastCrumbAt = now;
            bool onNav = NavMesh.SamplePosition(pos, out NavMeshHit _, CapturePolicy.NavMeshRadius, NavMesh.AllAreas);
            var c = new Crumb
            {
                P = new TrailPoint { Seq = ++seq, Pos = V(pos), OnNavMesh = onNav, Grounded = grounded, Pose = pose, At = now },
                State = state, Sprint = mc.IsSprintEnabled || state == "Sprint", Pos = pos
            };
            Crumbs.Add(c);
            PointsRecorded++;
            // RC191 (retirement item 13 D): the legacy learner's playerBreadcrumb event, now Core v2's (the analyzer's player
            // path for the follow KPI); the same keys, written for every footprint point Core v2 records
            if (V2Log.EventsActive)
                V2Log.Event("playerBreadcrumb", null, new
                {
                    breadcrumbSequence = c.P.Seq,
                    profileId = player.ProfileId,
                    position = new { x = pos.x, y = pos.y, z = pos.z },
                    direction = new { x = dir.x, y = dir.y, z = dir.z },
                    state,
                    sprinting = c.Sprint,
                    grounded,
                    pose,
                    navMesh = new { sampled = onNav, radius = CapturePolicy.NavMeshRadius }
                });
            while (Crumbs.Count > 1 && CapturePolicy.Prune(Crumbs.Count, now - Crumbs[0].P.At)) Crumbs.RemoveAt(0);
            Settle(c, now);
            WalkStep(contiguous ? prev : null, c, boundary, now);
            // RC186: a crossing of a known Walk link (nothing else open, outside an explicit traversal and its suppression)
            if (contiguous && walk == null && !vaultActive && !jumpActive && !dropActive && now >= walkSuppressUntil && !CapturePolicy.TraversalState(state))
                KnownWalk(c, now);
        }

        // ---------------- RC186: crossings of Core v2's own published Walk links ----------------
        /// <summary>
        /// The legacy learner's known WalkThrough route facts (forward V3.39, reverse V3.14), against Core v2's own published
        /// links: when the newest breadcrumb is just past one end of a WalkThrough link and a breadcrumb at most 0.7 s older is
        /// at the other end (<see cref="CapturePolicy.KnownCrossing"/>), with no explicit traversal between and both grounded,
        /// that crossing is a demonstration - registered at the link's own ends, so the trail finds the published link (the
        /// reverse of a one-way link becomes a new demonstration, as the legacy learner's reverse sibling did). Nothing is
        /// registered twice: a demonstration already ending after the entry breadcrumb (a walk the step test found) wins.
        /// </summary>
        private static void KnownWalk(Crumb node, float now)
        {
            if (!node.P.Grounded) return;
            if (now - knownAt >= CapturePolicy.KnownRefreshSeconds) { PrivateLinkPublisher.All(Known); knownAt = now; }
            if (Known.Count == 0 || Crumbs.Count < 2) return;
            foreach (TraversalEdge link in Known)
            {
                if (link == null || !CapturePolicy.KnownLink(link.Kind.ToString(), link.Disabled, link.Legs != null)) continue;
                // the link's ends, then the raw demonstrated ends (shorter: the legacy learner matched those; the small door's
                // eight crossings of raid 20261124-163528 are six with the link's ends alone, eight with both)
                bool raw = Finite(link.RawStart) && Finite(link.RawEnd);
                for (int way = 0; way < 4; way++)
                {
                    if (way >= 2 && !raw) break;
                    bool forward = way % 2 == 0;
                    V3 s = way < 2 ? link.Entry : link.RawStart, e = way < 2 ? link.Exit : link.RawEnd;
                    Crumb entry = KnownEntry(node, forward ? s : e, forward ? e : s, forward);
                    if (entry == null) continue;
                    // RC206 (raid 20261129-170302, 1084 s - 1134 s, the rugged walk): a 1 m step on the link's far side matched it
                    // (the older breadcrumb 1.3 m from its start) and a follower was sent round 100 m of plain NavMesh to the
                    // link's start. A step the plain NavMesh walks short is not a crossing of the link (crouch links excepted:
                    // the pose is the reason for them).
                    if (!link.Crouch && KnownWalkedShort(entry.Pos, node.Pos)) { KnownWalkedPlain++; continue; }
                    foreach (Demo d in Demos) if (d.Ep.EndSeq > entry.P.Seq) return;   // already registered there
                    // registered at the link's own ends either way, so the trail finds the published link
                    RegisterKnown(link, forward, forward ? link.Entry : link.Exit, forward ? link.Exit : link.Entry, entry, node, now);
                    return;
                }
            }
        }

        /// <summary>
        /// RC187 (raid 20261124-181020): the player stepped off the bridge onto the ledge beside it, 0.549 m lower - a known
        /// drop link, but short of the drop minimum, so nothing was owed there. A landing 0.08 - 0.55 m lower whose ends match
        /// one of Core v2's imported DropDown links (its ends or its raw demonstrated ends, the same way round) is registered
        /// as a crossing of that link, as the legacy learner's native-proven DropDown portal was: at the link's own ends when
        /// it is published (the trail finds the published link), at the player's own ends when it is not (the trail makes a
        /// temporary link of the demonstration). Only where the plain NavMesh does not walk it.
        /// </summary>
        private static bool KnownDrop(Vector3 end, float seconds, float now)
        {
            if (now - knownAt >= CapturePolicy.KnownRefreshSeconds) { PrivateLinkPublisher.All(Known); knownAt = now; }
            List<TraversalEdge> imported = global::BotTraversal.CoreV2.Host.CoreV2Host.ImportedEdges;
            if (imported == null) return false;
            V3 s = V(dropStart), e = V(end);
            TraversalEdge best = null;
            float bestScore = float.MaxValue;
            foreach (TraversalEdge link in imported)
            {
                if (link == null) continue;
                bool raw = Finite(link.RawStart) && Finite(link.RawEnd);
                for (int way = 0; way < 2; way++)
                {
                    if (way == 1 && !raw) break;
                    V3 a = way == 0 ? link.Entry : link.RawStart, b = way == 0 ? link.Exit : link.RawEnd;
                    if (!CapturePolicy.KnownDropLink(link.Kind.ToString(), link.Disabled, link.Legs != null, a.Y - b.Y)) continue;
                    if (!CapturePolicy.SameDropPortal(s, e, a, b, out float score) || score >= bestScore) continue;
                    best = link; bestScore = score;
                }
            }
            if (best == null) return false;
            StrictPath(dropStart, end, out bool complete, out float length);
            if (!CapturePolicy.Shortcut(complete, length, Vector3.Distance(dropStart, end))) return false;
            bool published = false;
            foreach (TraversalEdge k in Known) if (k != null && k.Id == best.Id) { published = true; break; }
            Vector3 start = published ? U(best.Entry) : dropStart, stop = published ? U(best.Exit) : end;
            if (Intake("DropDown", start, stop, 1f, dropMode, dropSpeed, null, seconds)) return true;
            walkSuppressUntil = Math.Max(walkSuppressUntil, now + CapturePolicy.SuppressAfterDropSeconds);
            Dictionary<string, object> record = NewRecord("DropDown", start, stop, seconds, 1f, dropSpeed, dropMode, dropDir);
            bool hasStart = Anchor(start, CapturePolicy.SettleNavRadius, out Vector3 entry);
            KnownCrossings++;
            Register("DropDown", start, stop, dropSeq, seq, hasStart, entry, false, stop, true, record, now, best.Id, true);
            return true;
        }

        /// <summary>
        /// RC207 (raid 20261129-192123, 594 s): the player sprinted through the small door with a hop, 0.11 m lower on the far
        /// side and 1 m past the door. That matched an imported DropDown of the same place (#311, not published) before the
        /// door's published WalkThrough (#171) was asked, so the followers got a temporary drop: its straight line ran from the
        /// staging point 30 degrees across the doorway into the wall beside it ("fellShort", then teleports). A short landing
        /// (a known drop's 0.08 m or more, under the drop minimum) through a published WalkThrough, the same way round, is that
        /// link's crossing first (<see cref="KnownShort"/>; only where the plain NavMesh does not walk it). True when consumed.
        /// </summary>
        private static bool KnownHop(Vector3 end, float seconds, float now)
        {
            StrictPath(dropStart, end, out bool complete, out float length);
            if (!CapturePolicy.Shortcut(complete, length, Vector3.Distance(dropStart, end))) return false;
            if (!KnownShort(dropStart, end, dropSeq, seq, seconds, dropSpeed, dropMode, null, now)) return false;
            KnownHops++;
            walkSuppressUntil = Math.Max(walkSuppressUntil, now + CapturePolicy.SuppressAfterDropSeconds);
            return true;
        }

        /// <summary>
        /// RC189 (raid 20261124-222449, the small door 0.23 m lower): a short demonstration RC188 keeps (smallDrop, shortWalk)
        /// whose ends are those of a published WalkThrough link, the same way round (<see cref="CapturePolicy.KnownShortCrossing"/>;
        /// the link's ends, then its raw demonstrated ends; either direction, the closest), is registered as a crossing of
        /// that link at its own ends - the trail finds the published link and nothing new is learned. True when consumed.
        /// </summary>
        private static bool KnownShort(Vector3 start, Vector3 end, int startSeq, int endSeq, float seconds, float speed, string mode, List<Vector3> samples, float now)
        {
            if (now - knownAt >= CapturePolicy.KnownRefreshSeconds) { PrivateLinkPublisher.All(Known); knownAt = now; }
            if (Known.Count == 0) return false;
            V3 s = V(start), e = V(end);
            TraversalEdge best = null;
            bool bestForward = true;
            float bestScore = float.MaxValue;
            foreach (TraversalEdge link in Known)
            {
                if (link == null || !CapturePolicy.KnownLink(link.Kind.ToString(), link.Disabled, link.Legs != null)) continue;
                bool raw = Finite(link.RawStart) && Finite(link.RawEnd);
                for (int way = 0; way < 4; way++)
                {
                    if (way >= 2 && !raw) break;
                    bool forward = way % 2 == 0;
                    V3 a = way < 2 ? link.Entry : link.RawStart, b = way < 2 ? link.Exit : link.RawEnd;
                    if (!CapturePolicy.KnownShortCrossing(forward ? a : b, forward ? b : a, s, e, CapturePolicy.KnownEntryRadiusFor(forward),
                                                          CapturePolicy.KnownExitRadiusFor(forward), out float score) || score >= bestScore) continue;
                    best = link; bestForward = forward; bestScore = score;
                }
            }
            if (best == null) return false;
            // registered at the link's own ends either way, so the trail finds the published link
            Vector3 from = U(bestForward ? best.Entry : best.Exit), to = U(bestForward ? best.Exit : best.Entry);
            float pose = best.Crouch ? Agent.PosturePolicy.Normalize(best.RequiredPose) : 1f;
            string kind = best.Kind.ToString();
            if (Intake(kind, from, to, pose, mode, speed, samples, seconds)) return true;
            Dictionary<string, object> record = NewRecord(kind, from, to, seconds, pose, speed, mode, Flat(to - from));
            if (samples != null)
            {
                var lane = new List<object>(samples.Count);
                foreach (Vector3 p in samples) lane.Add(CandidateBook.J(V(p)));
                record["CorridorSamples"] = lane;
            }
            KnownCrossings++; KnownShorts++;
            Register(kind, from, to, startSeq, endSeq, true, from, true, to, false, record, now, best.Id, bestForward, rule: "knownShort");
            return true;
        }

        /// <summary>The newest breadcrumb at most 0.7 s before the node that starts a crossing a -> b ending at the node; null when none.
        /// RC192: the time in the air between them (at most 1 s) is not counted in the 0.7 s.</summary>
        private static Crumb KnownEntry(Crumb node, V3 a, V3 b, bool forward)
        {
            float entryRadius = CapturePolicy.KnownEntryRadiusFor(forward), exitRadius = CapturePolicy.KnownExitRadiusFor(forward);
            if (CapturePolicy.PlanarDist(node.P.Pos, b) > exitRadius) return null;   // cheap reject first
            float airborne = 0f;
            for (int i = Crumbs.Count - 2; i >= 0; i--)
            {
                Crumb c = Crumbs[i];
                // RC192: the time in the air (a hop over a threshold; the take-off forces a breadcrumb) is not counted
                if (!c.P.Grounded) airborne += Crumbs[i + 1].P.At - c.P.At;
                if (!CapturePolicy.KnownWithinGap(node.P.At - c.P.At, airborne)) break;
                if (CapturePolicy.TraversalState(c.State)) return null;   // an explicit traversal between: not a walk
                if (!c.P.Grounded) continue;
                if (CapturePolicy.KnownCrossing(a, b, c.P.Pos, node.P.Pos, entryRadius, exitRadius)) return c;
            }
            return null;
        }

        private static void RegisterKnown(TraversalEdge link, bool forward, V3 a, V3 b, Crumb entry, Crumb node, float now)
        {
            var samples = new List<Vector3>();
            float walked = 0f;
            bool sprint = false, airborne = false;
            foreach (Crumb c in Crumbs)
            {
                if (c.P.Seq < entry.P.Seq || c.P.Seq > node.P.Seq) continue;
                if (samples.Count > 0) walked += Vector3.Distance(samples[samples.Count - 1], c.Pos);
                airborne |= !c.P.Grounded;   // RC192: a hop on the way (the log says so: rule knownAirborne)
                samples.Add(c.Pos);
                sprint |= c.Sprint;
            }
            float seconds = Math.Max(0.05f, node.P.At - entry.P.At);
            float speed = walked / seconds;
            string mode = CapturePolicy.ModeOf(speed, sprint);
            float pose = link.Crouch ? Agent.PosturePolicy.Normalize(link.RequiredPose) : 1f;
            Vector3 start = U(a), end = U(b);
            string kind = link.Kind.ToString();
            if (Intake(kind, start, end, pose, mode, speed, samples, seconds)) return;
            Dictionary<string, object> record = NewRecord(kind, start, end, seconds, pose, speed, mode, Flat(end - start));
            var lane = new List<object>(samples.Count);
            foreach (Vector3 s in samples) lane.Add(CandidateBook.J(V(s)));
            record["CorridorSamples"] = lane;
            KnownCrossings++;
            Register(kind, start, end, entry.P.Seq, node.P.Seq, true, start, true, end, false, record, now, link.Id, forward,
                     rule: airborne ? "knownAirborne" : null);
        }

        // ---------------- state changes (the legacy OnLocalPlayerStateChanged order) ----------------
        private static void StateChanged(Player player, string previous, string next, Vector3 pos, float now)
        {
            Breadcrumb(player, next, player.MovementContext.IsGrounded, now, true);
            if (jumpActive && CapturePolicy.JumpState(previous) && !CapturePolicy.JumpState(next)) jumpLanding = true;
            if (vaultActive && !CapturePolicy.VaultState(next)) vaultLanding = true;
            if (vaultActive && vaultLanding && CapturePolicy.JumpState(next)) FinishVault(player, pos, now, true);   // a Vault straight into a Jump
            if (jumpActive && jumpLanding && CapturePolicy.VaultKindOf(next) != null)
            {
                jumpActive = false;   // Jump -> Vault / Climb is the vault's, not a Jump
                Reject("Jump", "cancelledForVaultClimb", jumpStart, pos, now - jumpAt);
            }
            string kind = CapturePolicy.VaultKindOf(next);
            if (kind != null)
            {
                if (walk != null) FinishWalk(now);
                CloseSettles(pos, now);
                vaultActive = true; vaultLanding = false;
                vaultKind = kind; vaultStart = pos; vaultAt = now; vaultSeq = seq;
                walkSuppressUntil = Math.Max(walkSuppressUntil, now + CapturePolicy.SuppressAfterTraversalSeconds);
                Motion(player, out vaultDir, out vaultSpeed, out vaultMode);
                vaultObstacle = Obstacle(player, pos, vaultDir);
                vaultNative = Native(player, next);
            }
            if (!vaultActive && CapturePolicy.JumpState(next))
            {
                if (walk != null) FinishWalk(now);
                CloseSettles(pos, now);
                jumpActive = true; jumpLanding = false;
                jumpStart = pos; jumpAt = now; jumpSeq = seq;
                walkSuppressUntil = Math.Max(walkSuppressUntil, now + CapturePolicy.SuppressAfterTraversalSeconds);
                if (!ApproachFromCrumbs(out jumpDir, out jumpSpeed, out jumpMode)) Motion(player, out jumpDir, out jumpSpeed, out jumpMode);
            }
        }

        // ---------------- Vault / Climb ----------------
        private static void UpdateVault(Player player, string state, float now)
        {
            if (!vaultActive) return;
            if (now - vaultAt > CapturePolicy.VaultMaxSeconds) { vaultActive = false; Reject(vaultKind, "timeout", vaultStart, player.Position, now - vaultAt); return; }
            if (vaultLanding && !CapturePolicy.TraversalState(state)) FinishVault(player, player.Position, now, false);
        }

        private static void FinishVault(Player player, Vector3 end, float now, bool handoff)
        {
            vaultActive = false; vaultLanding = false;
            float seconds = now - vaultAt;
            if (!CapturePolicy.VaultPlausible(seconds, Planar(vaultStart, end), end.y - vaultStart.y)) { Reject(vaultKind, "implausible", vaultStart, end, seconds); return; }
            Dictionary<string, object> record = NewRecord(vaultKind, vaultStart, end, seconds, 1f, vaultSpeed, vaultMode, vaultDir);
            if (vaultNative != null) record["NativeVaultParameters"] = vaultNative;
            if (vaultObstacle != null) record["ObstacleFingerprint"] = vaultObstacle;
            bool hasStart = Anchor(vaultStart, CapturePolicy.SettleNavRadius, out Vector3 entry);
            // a Vault straight into a Jump: the jump's start is the vault's settled end (the legacy chain handoff: the NavMesh
            // point under it, else the point itself)
            Vector3 exit = end;
            if (handoff && Anchor(end, CapturePolicy.SettleNavRadius, out Vector3 anchored)) exit = anchored;
            Register(vaultKind, vaultStart, end, vaultSeq, seq, hasStart, entry, handoff, exit, !handoff, record, now);
            vaultNative = vaultObstacle = null;
            Breadcrumb(player, player.CurrentStateName.ToString(), player.MovementContext.IsGrounded, now, true);
        }

        // ---------------- Jump ----------------
        private static void UpdateJump(Player player, string state, bool grounded, float now)
        {
            if (!jumpActive) return;
            if (now - jumpAt > CapturePolicy.JumpMaxSeconds + 1f) { jumpActive = false; Reject("Jump", "timeout", jumpStart, player.Position, now - jumpAt); return; }
            if (!jumpLanding || !grounded || CapturePolicy.JumpState(state)) return;
            jumpActive = false; jumpLanding = false;
            Vector3 end = player.Position;
            float seconds = now - jumpAt, dy = end.y - jumpStart.y;
            string refusal = CapturePolicy.JumpRefusal(seconds, Planar(jumpStart, end), dy);   // RC188: no size window, the reason by name
            if (refusal != null) { Reject("Jump", refusal, jumpStart, end, seconds); return; }
            StrictPath(jumpStart, end, out bool complete, out float length);
            if (!CapturePolicy.Shortcut(complete, length, Vector3.Distance(jumpStart, end))) { Reject("Jump", "navMeshWalks", jumpStart, end, seconds); return; }
            Dictionary<string, object> record = NewRecord("Jump", jumpStart, end, seconds, 1f, jumpSpeed, jumpMode, jumpDir);
            bool hasStart = Anchor(jumpStart, CapturePolicy.SettleNavRadius, out Vector3 entry);
            Register("Jump", jumpStart, end, jumpSeq, seq, hasStart, entry, false, end, true, record, now);
        }

        // ---------------- DropDown ----------------
        private static void UpdateDrop(Player player, string state, bool grounded, float now)
        {
            bool explicitTraversal = vaultActive || jumpActive || CapturePolicy.JumpState(state) || CapturePolicy.VaultState(state) ||
                                     state.IndexOf("Vault", StringComparison.OrdinalIgnoreCase) >= 0 || state.IndexOf("Climb", StringComparison.OrdinalIgnoreCase) >= 0;
            if (explicitTraversal) { dropActive = false; wasGrounded = grounded; return; }
            if (!dropActive && wasGrounded && !grounded)
            {
                dropActive = true;
                dropStart = haveLast ? lastPos : player.Position;
                dropAt = now; dropSeq = seq;
                Motion(player, out dropDir, out dropSpeed, out dropMode);
                Breadcrumb(player, state, grounded, now, true);
            }
            wasGrounded = grounded;
            if (!dropActive) return;
            float seconds = now - dropAt;
            if (seconds > CapturePolicy.DropMaxSeconds) { dropActive = false; Count(Rejected, "DropDown:airborneTimeout"); return; }
            if (!grounded) return;
            dropActive = false;
            Vector3 end = player.Position;
            float dy = end.y - dropStart.y, planar = Planar(dropStart, end);
            string refusal = CapturePolicy.DropRefusal(seconds, seconds, planar, dy);
            bool small = false;
            if (refusal != null)
            {
                bool knownCandidate = CapturePolicy.KnownDropCandidate(seconds, planar, dy);
                small = CapturePolicy.SmallDrop(seconds, seconds, planar, dy);
                // RC207: a short hop through a published WalkThrough is that link's crossing - before an imported drop
                if ((knownCandidate || small) && KnownHop(end, seconds, now)) return;
                // RC187: a landing just short of a drop of its own, at a known drop link, is a crossing of that link
                if (knownCandidate && KnownDrop(end, seconds, now)) return;
                // RC188: else a short drop (0.15 - 0.55 m) is a drop of its own where the plain NavMesh does not walk it
                if (!small)
                {
                    // rough ground leaves the ground for a frame or two: only a real fall is worth a line
                    if (refusal == "notADrop") Count(Rejected, "DropDown:notADrop");
                    else Reject("DropDown", refusal, dropStart, end, seconds);
                    return;
                }
            }
            StrictPath(dropStart, end, out bool complete, out float length);
            if (!CapturePolicy.Shortcut(complete, length, Vector3.Distance(dropStart, end)))
            {
                if (small) Count(Rejected, "DropDown:notADrop");   // RC188: a short drop the NavMesh walks is rough ground, not a line
                else Reject("DropDown", "navMeshWalks", dropStart, end, seconds);
                return;
            }
            // RC189: a short drop through a published WalkThrough (the small door) is a crossing of that link
            if (small && KnownShort(dropStart, end, dropSeq, seq, seconds, dropSpeed, dropMode, null, now))
            {
                walkSuppressUntil = Math.Max(walkSuppressUntil, now + CapturePolicy.SuppressAfterDropSeconds);
                return;
            }
            if (Intake("DropDown", dropStart, end, 1f, dropMode, dropSpeed, null, seconds)) return;
            walkSuppressUntil = Math.Max(walkSuppressUntil, now + CapturePolicy.SuppressAfterDropSeconds);
            Dictionary<string, object> record = NewRecord("DropDown", dropStart, end, seconds, 1f, dropSpeed, dropMode, dropDir);
            bool hasStart = Anchor(dropStart, CapturePolicy.SettleNavRadius, out Vector3 entry);   // the top: within 0.5 m up or down
            if (small) SmallDrops++; else if (dy < -CapturePolicy.LegacyDropMaxDrop) LongDrops++;   // RC188
            Register("DropDown", dropStart, end, dropSeq, seq, hasStart, entry, false, end, true, record, now, rule: small ? "smallDrop" : dy < -CapturePolicy.LegacyDropMaxDrop ? "longDrop" : null);
        }

        // ---------------- WalkThrough ----------------
        private static void WalkStep(Crumb prev, Crumb node, bool boundary, float now)
        {
            if (boundary && walk != null) FinishWalk(now);
            if (prev == null || boundary || dropActive || now < walkSuppressUntil || CapturePolicy.TraversalState(node.State) || CapturePolicy.TraversalState(prev.State))
            {
                if (walk != null && CapturePolicy.TraversalState(node.State)) FinishWalk(now);
                return;
            }
            float direct = Vector3.Distance(prev.Pos, node.Pos), dy = Mathf.Abs(node.Pos.y - prev.Pos.y), dt = node.P.At - prev.P.At;
            bool crouchStep = CapturePolicy.CrouchStep(prev.P.Pose, node.P.Pose, prev.State, node.State, direct, dy, dt);
            bool crouchOn = walk != null && walk.Crouch && Agent.PosturePolicy.Crouched(prev.P.Pose) && Agent.PosturePolicy.Crouched(node.P.Pose) &&
                            CapturePolicy.Locomotion(prev.State) && CapturePolicy.Locomotion(node.State) && direct < 0.15f && dt <= 2f;
            if (!crouchStep && !crouchOn && !CapturePolicy.WalkStep(direct, dy)) return;
            bool candidate = crouchStep || crouchOn;
            if (!candidate)
            {
                StrictPath(prev.Pos, node.Pos, out bool complete, out float length);
                bool cheap = CapturePolicy.WalkCandidate(false, complete, length, direct, false) && CheapBypass(prev.Pos, node.Pos, direct);
                candidate = CapturePolicy.WalkCandidate(false, complete, length, direct, cheap);
            }
            if (!candidate) { if (walk != null) FinishWalk(now); return; }
            float required = CapturePolicy.RequiredPose(prev.P.Pose, node.P.Pose, prev.State, node.State);
            Vector3 segment = Flat(node.Pos - prev.Pos);
            float turn = walk != null && walk.LastDir.sqrMagnitude > 0.5f && segment.sqrMagnitude > 0.5f ? Vector3.Angle(walk.LastDir, segment) : float.NaN;
            bool extends = walk != null && CapturePolicy.WalkExtends(CapturePolicy.SamePose(walk.Pose, required), walk.EndSeq == prev.P.Seq,
                                                                     now - walk.LastAt, Vector3.Distance(walk.StartPos, node.Pos), turn);
            if (!extends)
            {
                if (walk != null) FinishWalk(now);
                walk = new WalkRun { StartSeq = prev.P.Seq, StartPos = prev.Pos, StartAt = prev.P.At, Pose = required };
                walk.Samples.Add(prev.Pos);
            }
            walk.EndSeq = node.P.Seq; walk.EndPos = node.Pos; walk.LastAt = now; walk.LastDir = segment;
            walk.Crouch |= (crouchStep || crouchOn) && Agent.PosturePolicy.Crouched(required);
            walk.Sprint |= prev.Sprint || node.Sprint;
            walk.Samples.Add(node.Pos);
        }

        private static void FinishWalk(float now)
        {
            WalkRun w = walk;
            walk = null;
            if (w == null) return;
            float direct = Vector3.Distance(w.StartPos, w.EndPos);
            bool shortKept = false;
            if (!CapturePolicy.WalkKept(w.Crouch, direct))
            {
                // RC188: a short walk is learned when the plain NavMesh does not walk its own ends (the run is needed)
                bool needed = false;
                if (direct >= CapturePolicy.WalkMinStep)
                {
                    StrictPath(w.StartPos, w.EndPos, out bool complete, out float length);
                    bool cheap = CapturePolicy.WalkCandidate(false, complete, length, direct, false) && CheapBypass(w.StartPos, w.EndPos, direct);
                    needed = CapturePolicy.WalkCandidate(false, complete, length, direct, cheap);
                }
                if (!CapturePolicy.WalkKept(w.Crouch, direct, needed)) { Count(Rejected, "WalkThrough:tooShort"); return; }
                shortKept = true;
            }
            float seconds = Math.Max(0.05f, w.LastAt - w.StartAt), walked = 0f;
            for (int i = 1; i < w.Samples.Count; i++) walked += Vector3.Distance(w.Samples[i - 1], w.Samples[i]);
            float speed = walked / seconds;
            string mode = CapturePolicy.ModeOf(speed, w.Sprint);
            // RC189: a short walk that is a published WalkThrough is a crossing of that link
            if (shortKept && KnownShort(w.StartPos, w.EndPos, w.StartSeq, w.EndSeq, seconds, speed, mode, w.Samples, now)) return;
            float pose = w.Crouch ? Agent.PosturePolicy.Normalize(w.Pose) : 1f;
            if (Intake("WalkThrough", w.StartPos, w.EndPos, pose, mode, speed, w.Samples, seconds)) return;
            Dictionary<string, object> record = NewRecord("WalkThrough", w.StartPos, w.EndPos, seconds, pose, speed, mode, Flat(w.EndPos - w.StartPos));
            var samples = new List<object>(w.Samples.Count);
            foreach (Vector3 p in w.Samples) samples.Add(CandidateBook.J(V(p)));
            record["CorridorSamples"] = samples;
            bool hasStart = Anchor(w.StartPos, CapturePolicy.WalkAnchorRadius, out Vector3 entry);
            bool hasEnd = Anchor(w.EndPos, CapturePolicy.WalkAnchorRadius, out Vector3 exit);
            if (shortKept) ShortWalks++;   // RC188
            Register("WalkThrough", w.StartPos, w.EndPos, w.StartSeq, w.EndSeq, hasStart, entry, hasEnd, exit, false, record, now, rule: shortKept ? "shortWalk" : null);
        }

        // ---------------- registration ----------------
        private static void Register(string kind, Vector3 rawStart, Vector3 rawEnd, int startSeq, int endSeq, bool hasStart, Vector3 entry,
                                     bool hasEnd, Vector3 exit, bool settleOpen, Dictionary<string, object> record, float now,
                                     int knownLink = 0, bool knownForward = true, string rule = null)
        {
            int chain = ++chainIds;
            if (lastDemo != null && CapturePolicy.SameChain(now - lastDemo.Ep.At, Vector3.Distance(U(lastDemo.Ep.RawEnd), rawStart))) { chain = lastDemo.Ep.ChainId; chainIds--; Chained++; }
            var d = new Demo
            {
                Ep = new TrailEpisode
                {
                    EpisodeId = ++episodeIds, EdgeId = 0, ChainId = chain, StartSeq = startSeq, EndSeq = Math.Max(startSeq, endSeq), Kind = kind,
                    RawStart = V(rawStart), RawEnd = V(rawEnd), Entry = V(hasStart ? entry : rawStart), Exit = V(hasEnd ? exit : rawEnd),
                    HasSettledStart = hasStart, HasSettledEnd = hasEnd, At = now,
                    Captured = true   // RC188: the recorder's own span (TrailPolicy.Eligibility)
                },
                Record = record, SettleOpen = settleOpen && !hasEnd,
                SettleUntil = now + CapturePolicy.SettleSecondsFor(kind, rawEnd.y - rawStart.y)
            };
            UpdateDisabled(d);
            Demos.Add(d);
            lastDemo = d;
            Count(ByKind, kind);
            if (!d.SettleOpen) { if (hasEnd) SettledEnds++; else UnsettledEnds++; }
            if (++events <= CapturePolicy.EventsPerRaid)
                V2Log.Event("v2.capture.episode", null, new
                {
                    episode = d.Ep.EpisodeId, chain, kind, startSeq, endSeq = d.Ep.EndSeq, start = LeaderCapture.R(d.Ep.RawStart), end = LeaderCapture.R(d.Ep.RawEnd),
                    settledStart = hasStart, settledEnd = hasEnd, settling = d.SettleOpen, disabled = d.Disabled,
                    seconds = Math.Round(MiniJson.Num(record, "TraversalDuration", 0.0), 2), mode = MiniJson.Str(record, "ApproachMode"),
                    speed = Math.Round(MiniJson.Num(record, "ApproachSpeed", 0.0), 2), pose = Math.Round(MiniJson.Num(record, "RequiredPose", 1.0), 2),
                    native = record.ContainsKey("NativeVaultParameters"), obstacle = record.ContainsKey("ObstacleFingerprint"),
                    known = knownLink != 0 ? (int?)knownLink : null, knownWay = knownLink != 0 ? (knownForward ? "forward" : "reverse") : null,   // RC186
                    rule,   // RC188: "smallDrop" / "shortWalk" / "longDrop" - kept where the legacy windows refused it; RC192: "knownAirborne"
                    read = LeaderCapture.Source.ToString()
                });
        }

        /// <summary>A demonstration's exit settles on the first grounded breadcrumb after the landing near its raw end.</summary>
        private static void Settle(Crumb c, float now)
        {
            foreach (Demo d in Demos)
            {
                if (!d.SettleOpen) continue;
                if (now > d.SettleUntil) { CloseSettle(d, false, default(Vector3)); continue; }
                if (c.P.Seq <= d.Ep.EndSeq) continue;
                if (!CapturePolicy.SettleCandidate(c.P.Grounded, CapturePolicy.TraversalState(c.State), now - d.Ep.At, Vector3.Distance(c.Pos, U(d.Ep.RawEnd)))) continue;
                if (Anchor(c.Pos, CapturePolicy.SettleNavRadius, out Vector3 exit)) CloseSettle(d, true, exit);
            }
        }

        /// <summary>A new Vault / Climb / Jump closes the open exits: the handoff point settles them when it is near and on the NavMesh.</summary>
        private static void CloseSettles(Vector3 pos, float now)
        {
            foreach (Demo d in Demos)
            {
                if (!d.SettleOpen) continue;
                bool near = Vector3.Distance(pos, U(d.Ep.RawEnd)) <= CapturePolicy.SettleMaxMetres;
                if (near && Anchor(pos, CapturePolicy.SettleNavRadius, out Vector3 exit)) CloseSettle(d, true, exit);
                else CloseSettle(d, false, default(Vector3));
            }
        }

        private static void CloseSettle(Demo d, bool settled, Vector3 exit)
        {
            d.SettleOpen = false;
            if (settled) { d.Ep.Exit = V(exit); d.Ep.HasSettledEnd = true; SettledEnds++; }
            else UnsettledEnds++;
            UpdateDisabled(d);
            if (++events <= CapturePolicy.EventsPerRaid)
                V2Log.Event("v2.capture.settle", null, new { episode = d.Ep.EpisodeId, kind = d.Ep.Kind, settled, exit = settled ? LeaderCapture.R(d.Ep.Exit) : null, disabled = d.Disabled });
        }

        private static void UpdateDisabled(Demo d)
        {
            d.Disabled = CapturePolicy.Disabled(d.Ep.Kind, d.Ep.RawEnd.Y - d.Ep.RawStart.Y, d.Ep.HasSettledStart, d.Ep.HasSettledEnd, d.SettleOpen) != null;
            d.Record["Disabled"] = d.Disabled;
        }

        /// <summary>RC214: the leader is down: a demonstration still open is dropped (the body's fall is no move to learn).</summary>
        internal static void LeaderDown(float now)
        {
            try { if (haveFrame) CancelOpen("leaderDown", now); haveLast = false; walk = null; }
            catch { }
        }

        private static void CancelOpen(string reason, float now)
        {
            if (vaultActive) Reject(vaultKind, reason, vaultStart, framePos, now - vaultAt);
            if (jumpActive) Reject("Jump", reason, jumpStart, framePos, now - jumpAt);
            if (dropActive) Count(Rejected, "DropDown:" + reason);
            vaultActive = vaultLanding = jumpActive = jumpLanding = dropActive = false;
            foreach (Demo d in Demos) if (d.SettleOpen) CloseSettle(d, false, default(Vector3));
        }

        private static void Prune(float now)
        {
            while (Demos.Count > 0 && (Demos.Count > CapturePolicy.EpisodeCapacity || now - Demos[0].Ep.At > CapturePolicy.EpisodeKeepSeconds) && !Demos[0].SettleOpen)
            {
                if (ReferenceEquals(Demos[0], lastDemo)) lastDemo = null;
                Demos.RemoveAt(0);
            }
        }

        /// <summary>The legacy learner's intake gate (LearningAudit.Judge) for a Jump-less Walk passage or a drop: true = refused.</summary>
        private static bool Intake(string kind, Vector3 start, Vector3 end, float pose, string mode, float speed, List<Vector3> lane, float seconds)
        {
            AuditResult r = LearningAudit.Judge(kind, start, end, pose, mode, speed, lane);
            if (r.Verdict == null) return false;
            Reject(kind, "intake:" + r.Verdict, start, end, seconds, r.Detail());
            return true;
        }

        private static void Reject(string kind, string reason, Vector3 start, Vector3 end, float seconds, string detail = null)
        {
            Count(Rejected, (kind ?? "?") + ":" + reason);
            if (++events <= CapturePolicy.EventsPerRaid)
                V2Log.Event("v2.capture.rejected", null, new { kind, reason, detail, start = LeaderCapture.R(V(start)), end = LeaderCapture.R(V(end)), seconds = Math.Round(seconds, 2) });
        }

        // ---------------- the record (nativeproven.json form, what the importer reads) ----------------
        private static Dictionary<string, object> NewRecord(string kind, Vector3 start, Vector3 end, float seconds, float pose, float speed, string mode, Vector3 direction)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Kind"] = kind,
                ["RawStart"] = CandidateBook.J(V(start)),
                ["RawEnd"] = CandidateBook.J(V(end)),
                ["TraversalDuration"] = (double)(seconds > 0f ? seconds : 1f),
                ["RequiredPose"] = (double)pose,
                ["ApproachSpeed"] = (double)(Finite(speed) ? speed : 0f),
                ["ApproachMode"] = mode ?? "Walk",
                ["Disabled"] = false,
                ["PlayerValidated"] = true
            };
            if (direction.sqrMagnitude > 0.01f) d["ApproachDirection"] = CandidateBook.J(V(direction));
            return d;
        }

        /// <summary>EFT's own Vault / Climb parameters at the start (the legacy CaptureNativeVaultParameters); null when EFT does not give them.</summary>
        private static Dictionary<string, object> Native(Player player, string state)
        {
            try { return NativeOf(player, state); }
            catch (Exception ex) { Errors++; if (Errors <= 3) V2Log.Warning("[BT] leader capture, vault parameters: " + ex.Message); return null; }
        }

        private static Dictionary<string, object> NativeOf(Player player, string state)
        {
            var mc = player.MovementContext;
            IVaultingParameters p = player.VaultingParameters;
            EVaultingStrategy strategy = p != null ? p.GetVaultingStrategy() : EVaultingStrategy.None;
            string name = strategy != EVaultingStrategy.None ? strategy.ToString() : state == "ClimbUp" ? "Climb" : "Vault";
            float height = mc.PlayerAnimatorGetObstacleHeight(), length = mc.PlayerAnimatorGetObstacleLength();
            if ((!Finite(height) || height <= 0.001f) && p != null) height = p.VaultingHeight;
            if ((!Finite(length) || length <= 0.001f) && p != null) length = p.VaultingLength;
            Vector3 point = p != null && Finite(p.MaxWeightPointPosition) ? p.MaxWeightPointPosition : player.Position;
            float speed = mc.VaultingSpeed;
            float behind = p != null && Finite(p.BehindObstacleRatio) ? p.BehindObstacleRatio : 0f;
            Vector3 v = player.Velocity;
            float forward = p != null && Finite(p.AbsoluteForwardVelocity) ? p.AbsoluteForwardVelocity : new Vector2(v.x, v.z).magnitude;
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Strategy"] = name,
                ["VaultingPoint"] = CandidateBook.J(V(point)),
                ["VaultingHeight"] = (double)Math.Max(0f, Finite(height) ? height : 0f),
                ["VaultingLength"] = (double)Math.Max(0f, Finite(length) ? length : 0f),
                ["BehindObstacleRatio"] = (double)behind,
                ["AbsoluteForwardVelocity"] = (double)forward,
                ["DemonstratedVaultingSpeed"] = (double)Math.Max(0f, Finite(speed) ? speed : 0f)
            };
        }

        /// <summary>The obstacle in front of the start (the legacy TryCaptureTraversalObstacleFingerprint): its name and bounds.</summary>
        private static Dictionary<string, object> Obstacle(Player player, Vector3 start, Vector3 direction)
        {
            try
            {
                Vector3 forward = Flat(direction);
                if (forward.sqrMagnitude < 0.5f) forward = Flat(player.MovementContext.PlayerRealForward);
                if (forward.sqrMagnitude < 0.5f) return null;
                Collider selected = FirstHit(start + Vector3.up * 0.45f - forward * 0.1f, forward) ?? FirstHit(start + Vector3.up * 0.85f - forward * 0.1f, forward);
                if (selected == null)
                {
                    float best = float.MaxValue;
                    foreach (Collider c in Physics.OverlapSphere(start + forward * 0.35f + Vector3.up * 0.55f, 0.75f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                    {
                        if (!SafeObstacle(c)) continue;
                        float d = Vector3.Distance(c.bounds.ClosestPoint(start), start);
                        if (d < best) { best = d; selected = c; }
                    }
                }
                if (!SafeObstacle(selected)) return null;
                return new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["Name"] = selected.name ?? string.Empty,
                    ["Layer"] = (double)selected.gameObject.layer,
                    ["BoundsCenter"] = CandidateBook.J(V(selected.bounds.center)),
                    ["BoundsSize"] = CandidateBook.J(V(selected.bounds.size))
                };
            }
            catch (Exception ex) { Errors++; if (Errors <= 3) V2Log.Warning("[BT] leader capture, obstacle: " + ex.Message); return null; }
        }

        private const float ObstacleProbeMetres = 1.15f, ObstacleMaxExtent = 30f;

        private static Collider FirstHit(Vector3 origin, Vector3 direction)
        {
            int n = Physics.RaycastNonAlloc(origin, direction, Hits, ObstacleProbeMetres, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            Collider best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < n && i < Hits.Length; i++)
            {
                Collider c = Hits[i].collider;
                if (c == null || Hits[i].distance >= bestDistance || PlayerOwned(c)) continue;
                best = c; bestDistance = Hits[i].distance;
            }
            return best;
        }

        private static bool SafeObstacle(Collider c)
        {
            if (c == null || !c.enabled || c.isTrigger || PlayerOwned(c)) return false;
            if (string.Equals(c.GetType().FullName, "UnityEngine.TerrainCollider", StringComparison.Ordinal)) return false;
            Vector3 size = c.bounds.size;
            return Finite(size) && Mathf.Max(size.x, Mathf.Max(size.y, size.z)) <= ObstacleMaxExtent;
        }

        private static bool PlayerOwned(Collider c) => c.GetComponentInParent<Player>() != null;

        // ---------------- approach motion ----------------
        /// <summary>The body's planar velocity at the start (the legacy CapturePlayerTraversalMotion).</summary>
        private static void Motion(Player player, out Vector3 direction, out float speed, out string mode)
        {
            Vector3 v = player.Velocity;
            v.y = 0f;
            speed = Finite(v) ? v.magnitude : 0f;
            direction = speed > CapturePolicy.ApproachMinSpeed ? v / speed : Flat(player.MovementContext.PlayerRealForward);
            mode = CapturePolicy.ModeOf(speed, false);
        }

        /// <summary>A Jump's run-up from the breadcrumbs of the last 0.6 s before the takeoff (the legacy V3.29 approach).</summary>
        private static bool ApproachFromCrumbs(out Vector3 direction, out float speed, out string mode)
        {
            direction = Vector3.zero; speed = 0f; mode = "Walk";
            if (Crumbs.Count < 2) return false;
            Crumb last = Crumbs[Crumbs.Count - 1], first = null;
            bool sprint = last.Sprint;
            for (int i = Crumbs.Count - 2; i >= 0; i--)
            {
                if (last.P.At - Crumbs[i].P.At > CapturePolicy.ApproachWindowSeconds) break;
                first = Crumbs[i];
                sprint |= first.Sprint;
            }
            if (first == null) return false;
            Vector3 d = last.Pos - first.Pos;
            d.y = 0f;
            float dt = last.P.At - first.P.At, metres = d.magnitude;
            if (dt <= 0.05f || metres < 0.1f) return false;
            speed = metres / dt;
            direction = d / metres;
            mode = CapturePolicy.ModeOf(speed, sprint);
            return true;
        }

        // ---------------- NavMesh ----------------
        /// <summary>The plain NavMesh (no link areas) between two body points: both ends within 0.5 m of it.</summary>
        private static void StrictPath(Vector3 from, Vector3 to, out bool complete, out float length)
        {
            complete = false; length = float.PositiveInfinity;
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, CapturePolicy.NavMeshRadius, PlainAreas) ||
                !NavMesh.SamplePosition(to, out NavMeshHit b, CapturePolicy.NavMeshRadius, PlainAreas)) return;
            using (NavQueryObserver.Scope(0))
            {
                if (!NavMesh.CalculatePath(a.position, b.position, PlainAreas, PathScratch) || PathScratch.status != NavMeshPathStatus.PathComplete) return;
                Vector3[] c = PathScratch.corners;
                float l = 0f;
                for (int i = 1; i < c.Length; i++) l += Vector3.Distance(c[i - 1], c[i]);
                complete = true; length = l;
            }
        }

        /// <summary>RC206: the plain NavMesh walks between the two breadcrumbs without a detour (CapturePolicy.KnownWalkedShort).</summary>
        private static bool KnownWalkedShort(Vector3 from, Vector3 to)
        {
            StrictPath(from, to, out bool complete, out float length);
            return CapturePolicy.KnownWalkedShort(complete, length, Vector3.Distance(from, to));
        }

        /// <summary>A cheap local way round the step (the legacy cheap-bypass suppression): 1 m snaps, at most 1.25 m longer.</summary>
        private static bool CheapBypass(Vector3 from, Vector3 to, float direct)
        {
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, 1f, PlainAreas) || !NavMesh.SamplePosition(to, out NavMeshHit b, 1f, PlainAreas)) return false;
            float snaps = Vector3.Distance(from, a.position) + Vector3.Distance(to, b.position);
            using (NavQueryObserver.Scope(0))
            {
                if (!NavMesh.CalculatePath(a.position, b.position, PlainAreas, PathScratch) || PathScratch.status != NavMeshPathStatus.PathComplete) return false;
                Vector3[] c = PathScratch.corners;
                float l = 0f;
                for (int i = 1; i < c.Length; i++) l += Vector3.Distance(c[i - 1], c[i]);
                return CapturePolicy.CheapBypass(true, l, direct, snaps);
            }
        }

        /// <summary>A settled end: the plain NavMesh under the point (at most 0.5 m up or down).</summary>
        /// <summary>
        /// RC238: the recorder's "disabled" hold (<see cref="CapturePolicy.Disabled"/>) by this game's own NavMesh, for a
        /// demonstration another game recorded: its raw start and end settled as this recorder settles its own (no settling left).
        /// </summary>
        internal static string DisabledHere(string kind, V3 rawStart, V3 rawEnd)
        {
            bool start = Anchor(U(rawStart), CapturePolicy.SettleNavRadius, out _);
            bool end = Anchor(U(rawEnd), CapturePolicy.SettleNavRadius, out _);
            return CapturePolicy.Disabled(kind, rawEnd.Y - rawStart.Y, start, end, false);
        }

        private static bool Anchor(Vector3 requested, float radius, out Vector3 anchor)
        {
            anchor = requested;
            if (!Finite(requested) || !NavMesh.SamplePosition(requested, out NavMeshHit hit, radius, PlainAreas)) return false;
            if (!CapturePolicy.SettledAnchor(true, hit.position.y - requested.y)) return false;
            anchor = hit.position;
            return true;
        }

        // ---------------- small helpers ----------------
        private static void Count(Dictionary<string, int> d, string key)
        {
            d.TryGetValue(key, out int n);
            d[key] = n + 1;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            float m = v.magnitude;
            return m > 1e-4f && Finite(v) ? v / m : Vector3.zero;
        }

        private static float Planar(Vector3 a, Vector3 b) { float dx = b.x - a.x, dz = b.z - a.z; return Mathf.Sqrt(dx * dx + dz * dz); }
        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 U(V3 v) => new Vector3(v.X, v.Y, v.Z);
        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        private static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
    }
}
