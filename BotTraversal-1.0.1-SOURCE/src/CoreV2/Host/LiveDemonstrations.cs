#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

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
    /// </summary>
    internal static class LiveDemonstrations
    {
        internal const float TickSeconds = 1f;

        private static readonly List<TrailEpisode> Episodes = new List<TrailEpisode>();
        private static readonly List<TrailPoint> Points = new List<TrailPoint>();
        private static readonly List<TraversalEdge> PublishedScratch = new List<TraversalEdge>();
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static readonly Dictionary<string, int> Reasons = new Dictionary<string, int>(StringComparer.Ordinal);
        private static float nextAt;
        private static int ids;

        internal static int Read, Published, Trials, Known, Stored, NotPublished;

        internal static void ResetRaid()
        {
            Episodes.Clear(); Points.Clear(); PublishedScratch.Clear(); Done.Clear(); Reasons.Clear();
            nextAt = 0f; ids = 0;
            Read = Published = Trials = Known = Stored = NotPublished = 0;
        }

        /// <summary>Once a second while the private links run (CoreV2Host, phase Running).</summary>
        internal static void Tick(float now)
        {
            if (now < nextAt) return;
            nextAt = now + TickSeconds;
            if (PrivateLinkPublisher.Disabled || CoreSelector.Scope == CoreScope.Off) return;
            Runtime.SnapshotLeaderEpisodes(Episodes, LiveDemoPolicy.KeepSeconds);
            bool pointsTaken = false;
            foreach (TrailEpisode ep in Episodes)
            {
                if (ep == null || Done.Contains(ep.EpisodeId)) continue;
                if (!LiveDemoPolicy.Room(Done.Count)) return;
                bool held = Runtime.LeaderEpisodeHeld(ep.EdgeId);
                Dictionary<string, object> record = held ? null : Runtime.LeaderEpisodeRecord(ep.EdgeId, ep.RawStart, ep.RawEnd);
                string ready = LiveDemoPolicy.Ready(Time.time - ep.At, held, record != null);
                if (ready == LiveDemoPolicy.Wait) continue;
                Done.Add(ep.EpisodeId);
                Read++;
                if (ready != null) { Finish(ep, null, ready, null); continue; }
                if (!pointsTaken) { Runtime.SnapshotLeaderTrail(Points); pointsTaken = true; }
                Handle(ep, record);
            }
        }

        private static void Handle(TrailEpisode ep, Dictionary<string, object> record)
        {
            var crossing = new List<V3>();
            foreach (TrailPoint p in Points) if (p.Seq >= ep.StartSeq && p.Seq <= ep.EndSeq) crossing.Add(p.Pos);
            TraversalEdge trail = TrailEdges.FromEpisode(ep, record, crossing, TrailPolicy.LowestPose(Points, ep.StartSeq, ep.EndSeq), out string why);
            if (trail == null) { Finish(ep, null, "trail:" + why, null); return; }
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
            if (!e.Publishable) { Finish(ep, e, e.Reason, stored); return; }
            if (!PrivateLinkPublisher.TryPublish(e, out string reason)) { e.Reason = reason; e.Publishable = false; Finish(ep, e, reason, stored); return; }
            Published++;
            if (e.Trial) { Trials++; TrialLinks.Published++; }
            Finish(ep, e, "published", stored);
        }

        private static void Finish(TrailEpisode ep, TraversalEdge e, string outcome, string stored)
        {
            if (outcome != "published" && outcome != "alreadyPublished") NotPublished++;
            Reasons.TryGetValue(outcome, out int n);
            Reasons[outcome] = n + 1;
            V2Log.Event("v2.demo.live", null, new
            {
                episode = ep.EpisodeId, legacyEdge = ep.EdgeId, kind = ep.Kind, outcome, edgeId = e?.Id, trial = e != null && e.Trial,
                detail = e?.ReasonDetail, stored, key = Short(e?.Key),
                entry = e == null ? null : new[] { Math.Round(e.Entry.X, 2), Math.Round(e.Entry.Y, 2), Math.Round(e.Entry.Z, 2) },
                exit = e == null ? null : new[] { Math.Round(e.Exit.X, 2), Math.Round(e.Exit.Y, 2), Math.Round(e.Exit.Z, 2) },
                links = PrivateLinkPublisher.Count, read = Read, published = Published, trials = Trials, stores = Stored
            });
        }

        private static string Short(string key) => key == null ? null : key.Length <= 8 || key.StartsWith("v2place:", StringComparison.Ordinal) ? key : key.Substring(0, 8);

        internal static object Summary() => new
        {
            read = Read, published = Published, trials = Trials, alreadyPublished = Known, stored = Stored, notPublished = NotPublished,
            reasons = new Dictionary<string, int>(Reasons, StringComparer.Ordinal)
        };
    }
}
