#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC185: the legacy learner's recording of the player, registered by the plugin while the legacy core is there
    /// (Core/LegacyLeaderSource.cs, the RC172a read bridge). Core v2 reads it only when F12 "13" asks for it, and to compare
    /// (parity) until the legacy core is removed; then nothing registers and Core v2's own recorder is the only one.
    /// </summary>
    internal interface ILegacyLeaderSource
    {
        int NewestSequence { get; }
        void SnapshotTrail(List<TrailPoint> into);
        void SnapshotEpisodes(List<TrailEpisode> into, float keepSeconds);
        Dictionary<string, object> Record(int edgeId, V3 rawStart, V3 rawEnd);
        string HoldReason(int edgeId);
    }

    /// <summary>
    /// RC185 (retirement plan, items 12 "capture" and 13 B): the one door through which Core v2 reads the player's footprint
    /// and demonstrations - the trail host, the live demonstrations and the PIT trail driver. By default it is Core v2's own
    /// <see cref="LeaderRecorder"/>; F12 "13" = Legacy reads the legacy learner instead (latched per raid). Holds of Core v2's
    /// own demonstrations are the learning audit's (by place) and the recorder's own "disabled".
    /// </summary>
    internal static class LeaderCapture
    {
        private static ILegacyLeaderSource legacy;
        private static CaptureSource source = CaptureSource.CoreV2;
        private static float nextParityAt;
        private static int parityEvents;
        private static readonly List<TrailEpisode> OwnScratch = new List<TrailEpisode>();
        private static readonly List<TrailEpisode> LegacyScratch = new List<TrailEpisode>();
        private static readonly HashSet<int> OwnJudged = new HashSet<int>();
        private static readonly HashSet<int> LegacyJudged = new HashSet<int>();
        private static readonly HashSet<int> LegacyMatched = new HashSet<int>();

        internal static int Matched, CoreOnly, LegacyOnly;
        internal static int Covered, LegacyBackfill;   // RC186
        internal static readonly Dictionary<string, int> LegacyOnlyBy = new Dictionary<string, int>(StringComparer.Ordinal);   // RC189: by verdict
        internal static int LegacyGaps => LegacyOnlyBy.TryGetValue("gap", out int n) ? n : 0;

        internal static CaptureSource Source => source;
        internal static bool LegacyLearner => legacy != null;
        private static bool ReadsLegacy => source == CaptureSource.Legacy && legacy != null;

        /// <summary>The plugin registers the legacy learner once (until the legacy core is removed).</summary>
        internal static void Register(ILegacyLeaderSource s) => legacy = s;

        /// <summary>A new raid (CoreV2Host.RaidStarted): the F12 "13" choice is latched, the recorder starts empty.</summary>
        internal static void ResetRaid()
        {
            CaptureSource setting = CaptureSource.CoreV2;   // RC191: F12 "13" removed with the legacy learner (nothing registers it)
            source = CapturePolicy.Choose(setting, legacy != null);
            LeaderRecorder.ResetRaid();
            OwnScratch.Clear(); LegacyScratch.Clear(); OwnJudged.Clear(); LegacyJudged.Clear(); LegacyMatched.Clear();
            Matched = CoreOnly = LegacyOnly = 0;
            Covered = LegacyBackfill = 0;
            LegacyOnlyBy.Clear();   // RC189
            nextParityAt = 0f; parityEvents = 0;
            V2Log.Event("v2.capture.source", null, new { source = source.ToString(), setting = setting.ToString(), legacyLearner = legacy != null });
        }

        /// <summary>Every frame of the raid (plugin, before CoreV2Host.Tick): Core v2's recorder, then the parity check once a second.</summary>
        internal static void Tick(Player player, float now)
        {
            LeaderRecorder.Tick(player, now);
            if (now < nextParityAt) return;
            nextParityAt = now + 1f;
            Parity(now);
        }

        // ---------------- what the consumers read ----------------
        internal static int NewestSequence => ReadsLegacy ? legacy.NewestSequence : LeaderRecorder.NewestSequence;

        /// <summary>RC206: the first breadcrumb of a demonstration still in progress (int.MaxValue: none; the legacy learner: unknown).</summary>
        internal static int OpenFromSequence => ReadsLegacy ? int.MaxValue : LeaderRecorder.OpenFromSequence;

        internal static void SnapshotTrail(List<TrailPoint> into)
        {
            if (ReadsLegacy) legacy.SnapshotTrail(into);
            else LeaderRecorder.SnapshotTrail(into);
        }

        internal static void SnapshotEpisodes(List<TrailEpisode> into, float keepSeconds)
        {
            if (ReadsLegacy) legacy.SnapshotEpisodes(into, keepSeconds);
            else LeaderRecorder.SnapshotEpisodes(into, keepSeconds);
        }

        /// <summary>The demonstration's record in nativeproven.json form (null: gone).</summary>
        internal static Dictionary<string, object> Record(TrailEpisode ep)
            => ep == null ? null : ReadsLegacy ? legacy.Record(ep.EdgeId, ep.RawStart, ep.RawEnd) : LeaderRecorder.Record(ep.EpisodeId);

        /// <summary>"audit", "disproof", "disabled" or null (LiveDemoPolicy reads the reason; the trail host only whether).</summary>
        internal static string HoldReason(TrailEpisode ep)
            => ep == null ? null : ReadsLegacy ? legacy.HoldReason(ep.EdgeId) : LeaderRecorder.HoldReason(ep.EpisodeId);

        internal static bool Held(TrailEpisode ep) => HoldReason(ep) != null;

        // ---------------- parity with the legacy learner (diagnostic) ----------------
        /// <summary>
        /// Each demonstration of either recorder, 4 s after it was registered, is looked for in the other (the same family,
        /// both ends within 1.5 m, within 5 s): matched, coreOnly or legacyOnly. Only while the legacy learner is there.
        /// </summary>
        private static void Parity(float now)
        {
            if (legacy == null) return;
            try
            {
                LeaderRecorder.SnapshotEpisodes(OwnScratch, CapturePolicy.EpisodeKeepSeconds);
                legacy.SnapshotEpisodes(LegacyScratch, CapturePolicy.EpisodeKeepSeconds);
                foreach (TrailEpisode own in OwnScratch)
                {
                    if (own == null || now - own.At < CapturePolicy.ParityAfterSeconds || !OwnJudged.Add(own.EpisodeId)) continue;
                    TrailEpisode match = null;
                    foreach (TrailEpisode l in LegacyScratch)
                        if (l != null && CapturePolicy.SameDemonstration(own.Kind, own.RawStart, own.RawEnd, own.At, l.Kind, l.RawStart, l.RawEnd, l.At)) { match = l; break; }
                    if (match != null) { Matched++; LegacyMatched.Add(match.EpisodeId); }
                    else CoreOnly++;
                    Note(match != null ? "matched" : "coreOnly", own, match);
                }
                foreach (TrailEpisode l in LegacyScratch)
                {
                    // a second later than Core v2's own, so a demonstration both registered is matched from Core v2's side first
                    if (l == null || now - l.At < CapturePolicy.ParityAfterSeconds + 1f || LegacyMatched.Contains(l.EpisodeId) || !LegacyJudged.Add(l.EpisodeId)) continue;
                    // RC186: the legacy follower's own gap backfill is not the player's demonstration
                    if (!CapturePolicy.ParityCounts(l.Kind)) { LegacyBackfill++; continue; }
                    TrailEpisode match = null, cover = null;
                    foreach (TrailEpisode own in OwnScratch)
                    {
                        if (own == null) continue;
                        if (CapturePolicy.SameDemonstration(own.Kind, own.RawStart, own.RawEnd, own.At, l.Kind, l.RawStart, l.RawEnd, l.At)) { match = own; break; }
                        if (cover == null && CapturePolicy.Covers(own.Kind, own.RawStart, own.RawEnd, own.At, l.Kind, l.RawStart, l.RawEnd, l.At)) cover = own;
                    }
                    if (match != null) continue;   // matched when Core v2's was judged
                    // RC186: one of several overlapping legacy records of the same passage (the plank: five at once)
                    if (cover != null) { Covered++; Note("covered", cover, l); continue; }
                    LegacyOnly++;
                    NoteLegacyOnly(l);   // RC189: with why Core v2 has none
                }
            }
            catch (Exception ex)
            {
                LeaderRecorder.Errors++;
                if (LeaderRecorder.Errors <= 3) V2Log.Warning("[BT] capture parity: " + ex.Message);
            }
        }

        private static void Note(string outcome, TrailEpisode own, TrailEpisode legacyEp)
        {
            if (++parityEvents > CapturePolicy.EventsPerRaid) return;
            TrailEpisode e = own ?? legacyEp;
            V2Log.Event("v2.capture.parity", null, new
            {
                outcome, episode = own?.EpisodeId, kind = own?.Kind, legacyEpisode = legacyEp?.EpisodeId, legacyKind = legacyEp?.Kind, legacyEdge = legacyEp?.EdgeId,
                start = R(e.RawStart), end = R(e.RawEnd),
                startGap = own != null && legacyEp != null ? Math.Round(CapturePolicy.Dist(own.RawStart, legacyEp.RawStart), 2) : (double?)null,
                endGap = own != null && legacyEp != null ? Math.Round(CapturePolicy.Dist(own.RawEnd, legacyEp.RawEnd), 2) : (double?)null,
                matched = Matched, coreOnly = CoreOnly, legacyOnly = LegacyOnly, covered = Covered, legacyBackfill = LegacyBackfill
            });
        }

        /// <summary>
        /// RC189: a legacy-only record with Core v2's verdict (CapturePolicy.LegacyOnlyVerdict): Core v2's link of the record
        /// (by its experience key: published, or why not) and whether Core v2 registered a demonstration of its own there.
        /// </summary>
        private static void NoteLegacyOnly(TrailEpisode l)
        {
            TraversalEdge link = null;
            Dictionary<string, object> record = legacy.Record(l.EdgeId, l.RawStart, l.RawEnd);
            string key = record != null && record.TryGetValue("ExperienceKey", out object k) ? k as string : null;
            List<TraversalEdge> imported = global::BotTraversal.CoreV2.Host.CoreV2Host.ImportedEdges;
            if (key != null && imported != null)
                foreach (TraversalEdge e in imported) if (e != null && e.Key == key) { link = e; break; }
            bool published = link != null && global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.TryGetEdge(link.Id, out _);
            string reason = link == null ? null : published ? "published" : link.Reason;
            bool near = false;
            foreach (TrailEpisode own in OwnScratch)
                if (own != null && CapturePolicy.NearOwn(own.RawStart, own.RawEnd, own.At, l.RawStart, l.RawEnd, l.At)) { near = true; break; }
            string verdict = CapturePolicy.LegacyOnlyVerdict(link != null, reason, near);
            LegacyOnlyBy.TryGetValue(verdict, out int n);
            LegacyOnlyBy[verdict] = n + 1;
            if (++parityEvents > CapturePolicy.EventsPerRaid) return;
            V2Log.Event("v2.capture.parity", null, new
            {
                outcome = "legacyOnly", episode = (int?)null, kind = (string)null, legacyEpisode = l.EpisodeId, legacyKind = l.Kind, legacyEdge = l.EdgeId,
                start = R(l.RawStart), end = R(l.RawEnd), startGap = (double?)null, endGap = (double?)null,
                matched = Matched, coreOnly = CoreOnly, legacyOnly = LegacyOnly, covered = Covered, legacyBackfill = LegacyBackfill,
                verdict, link = link?.Id, linkReason = reason, nearOwn = near, gaps = LegacyGaps   // RC189
            });
        }

        internal static double[] R(V3 v) => new[] { Math.Round(v.X, 2), Math.Round(v.Y, 2), Math.Round(v.Z, 2) };

        /// <summary>v2.demo.summary "capture".</summary>
        internal static object Summary() => new
        {
            source = source.ToString(), legacyLearner = legacy != null,
            points = LeaderRecorder.PointsRecorded, episodes = LeaderRecorder.Episodes(), rejected = LeaderRecorder.Rejections(), holds = LeaderRecorder.HoldCounts(),
            settled = LeaderRecorder.SettledEnds, unsettled = LeaderRecorder.UnsettledEnds, chained = LeaderRecorder.Chained, teleports = LeaderRecorder.Teleports,
            parity = new { matched = Matched, coreOnly = CoreOnly, legacyOnly = LegacyOnly, covered = Covered, legacyBackfill = LegacyBackfill },
            known = LeaderRecorder.KnownCrossings,   // RC186: crossings of Core v2's own published Walk links
            knownWalkedPlain = LeaderRecorder.KnownWalkedPlain,   // RC206: link-shaped steps the plain NavMesh walks (not crossings)
            knownHops = LeaderRecorder.KnownHops,   // RC207: short landings through a published WalkThrough (its crossing)
            kept = new { smallDrops = LeaderRecorder.SmallDrops, shortWalks = LeaderRecorder.ShortWalks, longDrops = LeaderRecorder.LongDrops },   // RC188
            knownShort = LeaderRecorder.KnownShorts, legacyOnlyBy = new Dictionary<string, int>(LegacyOnlyBy), legacyGaps = LegacyGaps,   // RC189
            errors = LeaderRecorder.Errors
        };
    }
}
