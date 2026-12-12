#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC182 (<see cref="LiveDemoPolicy"/>): the player's demonstrations published in the raid they were made in, and kept
    /// in Core v2's own store. Once a second, while the links run: each new demonstration of the leader (the trail's
    /// episodes) is built into an edge by the same importer as at the raid start (its learned record with the settled ends,
    /// the crossing's breadcrumbs and pose), noted in the candidate store ("demonstrated"), validated and gated
    /// (EdgeValidator: the learning audit, the NavMesh ends, staging / settle, a NavMesh that already walks it) and published
    /// as a private link. Below its class minimum of proofs it is a trial link (RC181): a failed crossing takes it off.
    /// A demonstration of a crossing already published is left to that link.
    ///
    /// RC183 (raid 20261124-114345: three Climb + drop demonstrations over a wall whose top is off the NavMesh): a Climb that
    /// ends on such a top ("exitOffNavMesh") and the drop down from it ("entryOffNavMesh") are each refused, and the raid start
    /// joins them into one leg-chain link (LegChainPolicy) only in the next raid. The raid's own refused demonstrations are now
    /// kept as legs, and after each one the chains among them are built, readied (CoreV2Host.ReadyLegChain, as at the raid
    /// start) and published at once.
    ///
    /// RC215 (Fika multiplayer learning): the demonstrations a Fika client sent (RemoteLearning) are read here too, after the
    /// local player's, each player's apart: the host's own learning audit holds them as it holds the local player's, then the
    /// same importer, validator and publish gate (the host's own bot-body tests). Each is logged and counted under its source
    /// ("local", or the client's label "p1", "p2", ...).
    /// </summary>
    internal static class LiveDemonstrations
    {
        internal const float TickSeconds = 1f;

        private static readonly List<TrailEpisode> Episodes = new List<TrailEpisode>();
        private static readonly List<TrailPoint> Points = new List<TrailPoint>();
        private static readonly List<TraversalEdge> PublishedScratch = new List<TraversalEdge>();
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static readonly Dictionary<string, int> Reasons = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly List<TraversalEdge> Legs = new List<TraversalEdge>();   // RC183: refused demonstrations, legs of a chain
        private static readonly HashSet<string> ChainKeys = new HashSet<string>(StringComparer.Ordinal);
        private static float nextAt;
        private static int ids;
        private static readonly List<RemoteDemo> Remote = new List<RemoteDemo>();   // RC215
        private static readonly Dictionary<string, Dictionary<string, int>> BySource = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);   // RC215
        private static string currentSource = RemoteLearningPolicy.LocalSource;   // RC215: whose demonstration is being read
        private static readonly Dictionary<string, int> PerKind = new Dictionary<string, int>(StringComparer.Ordinal);   // RC235: the local player's, by kind
        private static readonly HashSet<int> KindSkipped = new HashSet<int>();   // RC235: over their kind's share
        internal static int KindCapped;   // RC235

        internal static int Read, Published, Trials, Known, Stored, NotPublished, Chains;

        internal static void ResetRaid()
        {
            Episodes.Clear(); Points.Clear(); PublishedScratch.Clear(); Done.Clear(); Reasons.Clear(); Legs.Clear(); ChainKeys.Clear();
            Remote.Clear(); BySource.Clear(); currentSource = RemoteLearningPolicy.LocalSource;   // RC215
            PerKind.Clear(); KindSkipped.Clear(); KindCapped = 0;   // RC235
            nextAt = 0f; ids = 0;
            Read = Published = Trials = Known = Stored = NotPublished = Chains = LegOnlyKept = PatchedDemos = 0;
            SentHoldsCleared = SentHoldsKept = 0;   // RC238
            currentHold = null;
        }

        /// <summary>RC234: the next read is due (the learning phase arms the gate only then).</summary>
        internal static bool Due(float now) => now >= nextAt;

        /// <summary>Once a second while the private links run (CoreV2Host, phase Running), and in the learning phase (RC234: no link yet).</summary>
        internal static void Tick(float now)
        {
            if (now < nextAt) return;
            nextAt = now + TickSeconds;
            if (PrivateLinkPublisher.Disabled || CoreSelector.Scope == CoreScope.Off) return;
            ReadLocal();
            ReadRemote();   // RC215: the demonstrations the Fika clients sent, after the local player's
        }

        private static void ReadLocal()
        {
            LeaderCapture.SnapshotEpisodes(Episodes, LiveDemoPolicy.KeepSeconds);   // RC185: Core v2's own recorder (F12 "13")
            bool pointsTaken = false;
            foreach (TrailEpisode ep in Episodes)
            {
                if (ep == null || Done.Contains(ep.EpisodeId) || KindSkipped.Contains(ep.EpisodeId)) continue;   // RC235: or skipped
                if (!LiveDemoPolicy.Room(Done.Count)) return;
                if (!LiveDemoPolicy.KindRoom(LiveDemoPolicy.Of(PerKind, ep.Kind))) { SkipKind(ep); continue; }   // RC235: its kind's share is used
                string hold = LeaderCapture.HoldReason(ep);   // RC184: why held, not only whether
                bool held = LiveDemoPolicy.Blocks(hold);
                Dictionary<string, object> record = held ? null : LeaderCapture.Record(ep);
                string ready = LiveDemoPolicy.Ready(Time.time - ep.At, held, record != null);
                if (ready == LiveDemoPolicy.Wait) continue;
                Done.Add(ep.EpisodeId);
                LiveDemoPolicy.Note(PerKind, ep.Kind);   // RC235
                Read++;
                currentHold = hold;
                currentSource = RemoteLearningPolicy.LocalSource;   // RC215
                Count("read");
                try
                {
                    if (ready != null) { Finish(ep, null, ready, null); continue; }
                    if (!pointsTaken) { LeaderCapture.SnapshotTrail(Points); pointsTaken = true; }
                    var crossing = new List<V3>();
                    foreach (TrailPoint p in Points) if (p.Seq >= ep.StartSeq && p.Seq <= ep.EndSeq) crossing.Add(p.Pos);
                    Handle(ep, record, crossing, TrailPolicy.LowestPose(Points, ep.StartSeq, ep.EndSeq), LiveDemoPolicy.LegOnly(hold));
                }
                finally { currentHold = null; }
            }
        }

        /// <summary>
        /// RC215: a Fika client's demonstrations, read as the local player's: the host's own learning audit first (its holds stop
        /// it; the client's "disabled" makes it a leg only), then the importer, the validator and the publish gate.
        /// </summary>
        private static void ReadRemote()
        {
            RemoteLearning.TakeQueued(Remote, RaidLog.LocationId);
            foreach (RemoteDemo d in Remote)
            {
                TrailEpisode ep = d.Episode;
                Read++;
                currentSource = d.Sender;
                // RC238: the sender's "disabled" is decided again by the host's own NavMesh (LiveDemoPolicy.RemoteHold)
                currentHold = LiveDemoPolicy.RemoteHold(LearningAudit.HoldAt(ep.Kind, ep.RawStart, ep.RawEnd), d.Hold,
                    LiveDemoPolicy.LegOnly(d.Hold) ? LeaderRecorder.DisabledHere(ep.Kind, ep.RawStart, ep.RawEnd) : null);
                currentSentHold = d.Hold;
                if (LiveDemoPolicy.Cleared(d.Hold, currentHold)) { SentHoldsCleared++; Count("sentHoldCleared"); }
                else if (LiveDemoPolicy.LegOnly(d.Hold)) SentHoldsKept++;
                Count("read");
                try
                {
                    if (LiveDemoPolicy.Blocks(currentHold)) { Finish(ep, null, LiveDemoPolicy.Held, null); continue; }
                    if (d.Record == null) { Finish(ep, null, LiveDemoPolicy.NoRecord, null); continue; }
                    Handle(ep, d.Record, d.Crossing ?? new List<V3>(), d.LowestPose, LiveDemoPolicy.LegOnly(currentHold));
                }
                catch (Exception ex) { V2Log.Warning("[BT] remote demonstration: " + ex.Message); }
                finally { currentHold = null; currentSentHold = null; currentSource = RemoteLearningPolicy.LocalSource; }
            }
            Remote.Clear();
        }

        /// <summary>RC235: the local player's demonstration over its kind's share: skipped once, logged, never read.</summary>
        private static void SkipKind(TrailEpisode ep)
        {
            KindSkipped.Add(ep.EpisodeId);
            KindCapped++;
            Reasons.TryGetValue(LiveDemoPolicy.KindCap, out int n);
            Reasons[LiveDemoPolicy.KindCap] = n + 1;
            currentSource = RemoteLearningPolicy.LocalSource;
            Count(LiveDemoPolicy.KindCap);
            V2Log.Event("v2.demo.live", null, new
            {
                episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, outcome = LiveDemoPolicy.KindCap, source = currentSource,
                ofKind = LiveDemoPolicy.Of(PerKind, ep.Kind), maxPerKind = LiveDemoPolicy.MaxPerKind, read = Read, kindCapped = KindCapped
            });
        }

        /// <summary>RC215: a count of the demonstration's source (v2.demo.summary live.bySource).</summary>
        private static void Count(string what)
        {
            string source = currentSource ?? RemoteLearningPolicy.LocalSource;
            if (!BySource.TryGetValue(source, out Dictionary<string, int> counts)) BySource[source] = counts = new Dictionary<string, int>(StringComparer.Ordinal);
            counts.TryGetValue(what, out int n);
            counts[what] = n + 1;
        }

        private static string currentHold;   // RC184: the hold of the demonstration being read (v2.demo.live "hold")
        private static string currentSentHold;   // RC238: the hold the sending game gave it (v2.demo.live "sentHold")

        internal static int SentHoldsCleared, SentHoldsKept;   // RC238: senders' "disabled" the host's check cleared / kept

        internal static int LegOnlyKept;
        internal static int PatchedDemos;   // RC260: demonstrations over a walk link built into the NavMesh

        /// <summary>RC215: the crossing's breadcrumbs and lowest pose are given (the local recorder's, or what a client sent).</summary>
        private static void Handle(TrailEpisode ep, Dictionary<string, object> record, List<V3> crossing, float lowestPose, bool legOnly)
        {
            TraversalEdge trail = TrailEdges.FromEpisode(ep, record, crossing, lowestPose, out string why);
            if (trail == null) { Finish(ep, null, "trail:" + why, null); return; }
            // RC260: a walk over a NavMesh patch is plain walking now, not a place to learn
            if (!trail.Crouch && WalkPatches.Covers(trail.Class, trail.Entry, trail.Exit)) { PatchedDemos++; Finish(ep, null, WalkPatchPolicy.PatchedReason, null); return; }
            PrivateLinkPublisher.All(PublishedScratch);
            foreach (TraversalEdge p in PublishedScratch)
                if (TrailEdges.SameCrossing(p.Class, p.Entry, p.Exit, trail.Class, trail.Entry, trail.Exit)) { Known++; Finish(ep, p, "alreadyPublished", null); return; }
            Dictionary<string, object> link = CandidateBook.LinkOf(record, trail.Entry, trail.Exit, crossing, trail.Crouch ? trail.RequiredPose : trail.Pose);
            string kind = MiniJson.Str(link, "Kind");
            link["ExperienceKey"] = LiveDemoPolicy.KeyOf(MiniJson.Str(link, "ExperienceKey"), kind, trail.Entry, trail.Exit);
            string stored = CandidateStore.NoteDemonstration(link, trail);   // item 12: Core v2's own record (Data/CoreV2)
            if (stored != null && (stored.StartsWith("created", StringComparison.Ordinal) || stored == "counted")) Stored++;
            ImportResult r = LegacyLearningImporter.ImportRoot(new Dictionary<string, object>(StringComparer.Ordinal) { ["Links"] = new List<object> { link } });
            TraversalEdge e = r.Edges.Count > 0 ? r.Edges[0] : null;
            if (e == null) { Finish(ep, null, "importRefused", stored); return; }
            e.Id = LiveDemoPolicy.Id(++ids);
            e.NativeSuccesses = 0;
            e.FromCandidate = true;
            EdgeValidator.Validate(e);
            // RC184: a record the learner disabled is a leg only, never a link of its own
            if (legOnly && e.Publishable) { e.Publishable = false; e.Reason = LiveDemoPolicy.LegOnlyReason; }
            if (legOnly) LegOnlyKept++;
            if (!e.Publishable) { Finish(ep, e, e.Reason, stored); KeepLeg(e); PublishChains(ep); return; }
            if (!PrivateLinkPublisher.TryPublish(e, out string reason)) { e.Reason = reason; e.Publishable = false; Finish(ep, e, reason, stored); return; }
            Published++;
            if (e.Trial) { Trials++; TrialLinks.Published++; }
            Finish(ep, e, "published", stored);
        }

        /// <summary>RC183: a refused demonstration may be a leg of a chain (LegChainPolicy decides by its ends and its gate).</summary>
        private static void KeepLeg(TraversalEdge e)
        {
            if (e != null && e.Legs == null && LiveDemoPolicy.LegRoom(Legs.Count)) Legs.Add(e);
        }

        /// <summary>
        /// RC183: the leg chains among the raid's refused demonstrations, each new one readied and published as at the raid
        /// start (a trial link: no bot has crossed it yet). Its legs leave the pool once it is published.
        /// </summary>
        private static void PublishChains(TrailEpisode ep)
        {
            if (Legs.Count < 2) return;
            List<TraversalEdge> chains;
            try { chains = LegChainPolicy.BuildLanes(Legs, CoreV2Host.EntryOnNavMesh, CoreV2Host.ExitOnNavMesh, CoreV2Host.GapLane, out _); }   // RC211: the gap's lane
            catch (Exception ex) { V2Log.Warning("[BT] live leg chains: " + ex.Message); return; }
            foreach (TraversalEdge c in chains)
            {
                if (!ChainKeys.Add(c.Key)) continue;
                PrivateLinkPublisher.All(PublishedScratch);
                bool known = false;
                foreach (TraversalEdge p in PublishedScratch)
                    if (TrailEdges.SameCrossing(p.Class, p.Entry, p.Exit, c.Class, c.Entry, c.Exit)) { known = true; break; }
                if (known) { Known++; Finish(ep, c, "alreadyPublished", null); continue; }
                c.Id = LiveDemoPolicy.Id(++ids);
                c.FromCandidate = true;
                CoreV2Host.ReadyLegChain(c);
                if (!c.Publishable) { Finish(ep, c, c.Reason, null); continue; }
                if (!PrivateLinkPublisher.TryPublish(c, out string reason)) { c.Reason = reason; c.Publishable = false; Finish(ep, c, reason, null); continue; }
                Published++; Chains++;
                if (c.Trial) { Trials++; TrialLinks.Published++; }
                foreach (TraversalEdge leg in c.Legs) Legs.Remove(leg);
                Finish(ep, c, "published", null);
            }
        }

        private static void Finish(TrailEpisode ep, TraversalEdge e, string outcome, string stored)
        {
            if (outcome != "published" && outcome != "alreadyPublished") NotPublished++;
            Reasons.TryGetValue(outcome, out int n);
            Reasons[outcome] = n + 1;
            Count(outcome);   // RC215: per source
            if (outcome == "published" && e != null && e.Trial) Count("trials");
            V2Log.Event("v2.demo.live", null, new
            {
                episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, outcome, hold = currentHold, edgeId = e?.Id, trial = e != null && e.Trial,
                sentHold = currentSentHold,   // RC238: the sending game's own hold (the host decides "disabled" again)
                source = currentSource,   // RC215: "local" or the Fika client's label
                chain = e?.Legs != null ? e.Chain : null, legs = LegIds(e),   // RC183: a leg chain of the raid's demonstrations
                detail = e?.ReasonDetail, stored, key = Short(e?.Key),
                entry = e == null ? null : new[] { Math.Round(e.Entry.X, 2), Math.Round(e.Entry.Y, 2), Math.Round(e.Entry.Z, 2) },
                exit = e == null ? null : new[] { Math.Round(e.Exit.X, 2), Math.Round(e.Exit.Y, 2), Math.Round(e.Exit.Z, 2) },
                links = PrivateLinkPublisher.Count, read = Read, published = Published, trials = Trials, stores = Stored
            });
        }

        private static List<int> LegIds(TraversalEdge e)
        {
            if (e?.Legs == null) return null;
            var ids = new List<int>(e.Legs.Count);
            foreach (TraversalEdge leg in e.Legs) ids.Add(leg.Id);
            return ids;
        }

        private static string Short(string key) => key == null ? null : key.Length <= 8 || key.StartsWith("v2place:", StringComparison.Ordinal) ? key : key.Substring(0, 8);

        internal static object Summary() => new
        {
            read = Read, published = Published, trials = Trials, alreadyPublished = Known, stored = Stored, notPublished = NotPublished,
            chains = Chains, legsKept = Legs.Count,   // RC183
            legOnly = LegOnlyKept,                    // RC184: records the learner disabled, read as legs
            reasons = new Dictionary<string, int>(Reasons, StringComparer.Ordinal),
            bySource = BySourceCopy(),                // RC215: each player's demonstrations apart
            kinds = new Dictionary<string, int>(PerKind, StringComparer.Ordinal), kindCapped = KindCapped,   // RC235: the local player's by kind
            sentHolds = new { cleared = SentHoldsCleared, kept = SentHoldsKept }   // RC238: senders' "disabled" decided again by the host
        };

        private static Dictionary<string, Dictionary<string, int>> BySourceCopy()
        {
            var copy = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            foreach (var kv in BySource) copy[kv.Key] = new Dictionary<string, int>(kv.Value, StringComparer.Ordinal);
            return copy;
        }
    }
}
