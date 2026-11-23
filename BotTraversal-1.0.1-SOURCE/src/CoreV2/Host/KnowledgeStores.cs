#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using Topology = BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC174: the template library's file, Data/CoreV2/global.templates.v2.json (TemplateLibrary holds the rules). At raid
    /// start, after the learning hygiene, this map's templates are built from its edges and replace the map's entry; the
    /// library is every map's entry merged. The legacy follower's Data/Learning/global.traversalprofiles.json is read
    /// (never written) as the prior.
    /// </summary>
    internal static class TemplateStore
    {
        internal const string FileName = "global.templates.v2.json";
        internal const string LegacyProfiles = "global.traversalprofiles.json";

        internal static List<TemplateGroup> Library = new List<TemplateGroup>();
        internal static Dictionary<string, LegacyPrior> Priors = new Dictionary<string, LegacyPrior>(StringComparer.Ordinal);
        private static int mapTemplates, maps;
        private static bool priorsFound, written;
        private static string error;
        private static double ms;

        internal static string PathFor() => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, CandidateStore.Folder, FileName);

        internal static void Build(string mapId, List<TraversalEdge> edges)
        {
            long t0 = Stopwatch.GetTimestamp();
            error = null; written = false;
            NativeMoveLimitsReader.Read();   // RC175e: the game's own vault / climb limits (Generalizer.StrategyFor)
            try
            {
                string legacy = Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, "Learning", LegacyProfiles);
                priorsFound = File.Exists(legacy);
                Priors = priorsFound ? TemplateLibrary.ParseLegacyProfiles(File.ReadAllText(legacy)) : new Dictionary<string, LegacyPrior>(StringComparer.Ordinal);
                string path = PathFor();
                Dictionary<string, List<TemplateGroup>> all = File.Exists(path) ? TemplateLibrary.ParseFile(File.ReadAllText(path)) : new Dictionary<string, List<TemplateGroup>>(StringComparer.Ordinal);
                List<TemplateGroup> own = TemplateLibrary.Build(edges ?? new List<TraversalEdge>());
                mapTemplates = own.Count;
                if (!string.IsNullOrEmpty(mapId)) all[mapId] = own;
                maps = all.Count;
                Library = TemplateLibrary.Merge(all.Values);
                if (BotTraversalPlugin.DataRoot != null && !string.IsNullOrEmpty(mapId))
                {
                    string json = TemplateLibrary.ToJson(all, CandidateStore.Release);
                    StoreWriter.Write(path, json, "raidStart", (ok, err, wms, background) =>
                    {
                        written = ok;
                        V2Log.Event("v2.templates", null, new { map = mapId, action = ok ? "written" : "writeFailed", error = err, ms = Math.Round(wms, 2), background });
                    });
                }
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                Library = new List<TemplateGroup>();
            }
            ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            var priors = new Dictionary<string, int[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, LegacyPrior> kv in Priors) priors[kv.Key] = new[] { kv.Value.Attempts, kv.Value.Successes };
            V2Log.Event("v2.templates", null, new
            {
                map = mapId, action = "built", mapTemplates, library = Library.Count, maps, priorsFound, priors, error, ms = Math.Round(ms, 2),
                learningFilesWritten = false
            });
        }

        internal static object Summary() => new { library = Library.Count, mapTemplates, maps, priorsFound, written, error, ms = Math.Round(ms, 2) };
    }

    /// <summary>
    /// RC174 (architecture 8.5): the NavMesh watch. At raid start the NavMesh's fingerprint is compared with the one the
    /// map's last raid left in Data/CoreV2/{map}.navmesh.json (F12 "12" forces "changed" for testing). Edges downgraded
    /// by an earlier change keep their re-proof gate until they cross natively again; when the NavMesh changed, each
    /// validated edge's ends are compared with where they stood last time (NavMeshChangePolicy). The file is written once
    /// validation ends; after publishing, the links whose ends the validator did not find on the NavMesh are counted (0).
    /// </summary>
    internal static class NavMeshWatch
    {
        internal const string Suffix = ".navmesh.json";

        private static NavMeshWatchBook book;
        private static NavMeshFingerprint current;
        private static string map, error;
        private static bool changed, forced, baseline, finished;
        private static double fingerprintMs;
        internal static int Checked, Kept, Realigned, Quarantined, InvalidEnds, NewEdges, Reproven, StillDowngraded, PublishedWithoutEnds;

        internal static string PathFor(string m) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, CandidateStore.Folder, m + Suffix);

        internal static bool Changed => changed;

        internal static void Begin(string mapId, List<TraversalEdge> edges)
        {
            map = mapId; error = null; finished = false; SettleReads = 0;
            Checked = Kept = Realigned = Quarantined = InvalidEnds = NewEdges = Reproven = StillDowngraded = PublishedWithoutEnds = 0;
            current = Take(out fingerprintMs, out string takeError);
            if (takeError != null) error = takeError;
            try
            {
                string path = PathFor(mapId);
                book = File.Exists(path) ? NavMeshWatchBook.Parse(File.ReadAllText(path), mapId) : new NavMeshWatchBook { Map = mapId };
            }
            catch (Exception ex) { error = (error == null ? "" : error + "; ") + "read: " + ex.GetType().Name; book = new NavMeshWatchBook { Map = mapId }; }
            baseline = book.Fingerprint.Known;
            forced = BotTraversalPlugin.DebugNavMeshChanged != null && BotTraversalPlugin.DebugNavMeshChanged.Value;
            changed = forced || (baseline && current.Known && !current.SameAs(in book.Fingerprint));
            // the edges an earlier change downgraded: their re-proof gate (PublishPolicy.Eligibility), or back to their own confidence
            if (edges != null)
                foreach (TraversalEdge e in edges)
                {
                    if (e?.Key == null || !book.Downgraded.TryGetValue(e.Key, out int proofsThen)) continue;
                    if (NavMeshChangePolicy.Reproven(PublishPolicy.Proofs(e), proofsThen, e.Class)) { book.Downgraded.Remove(e.Key); Reproven++; }
                    else { e.ReproofBaseline = proofsThen; StillDowngraded++; }
                }
            V2Log.Event("v2.navmesh", null, new
            {
                map = mapId, phase = "fingerprint", fingerprint = current.ToString(), last = baseline ? book.Fingerprint.ToString() : null,
                changed, forced, baseline, downgraded = book.Downgraded.Count, reproven = Reproven, stillDowngraded = StillDowngraded,
                ms = Math.Round(fingerprintMs, 2), error
            });
        }

        /// <summary>The NavMesh fingerprint now (default and an error when it cannot be read).</summary>
        private static NavMeshFingerprint Take(out double ms, out string takeError)
        {
            takeError = null;
            NavMeshFingerprint f;
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
                var b = new NavMeshFingerprint.Builder();
                Vector3[] v = tri.vertices;
                if (v != null) for (int i = 0; i < v.Length; i++) b.Add(v[i].x, v[i].y, v[i].z);
                f = b.Finish(tri.indices?.Length ?? 0);
            }
            catch (Exception ex) { takeError = "fingerprint: " + ex.GetType().Name; f = default(NavMeshFingerprint); }
            ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return f;
        }

        internal static int SettleReads;

        /// <summary>
        /// RC181 (raid 20261123-225612: the links were validated on a NavMesh that was not whole yet): the fingerprint read
        /// again before validation; true when it is the same as the last read. A changed one replaces it (and "changed"
        /// against the map's last raid is decided again), so validation always runs on the NavMesh last read.
        /// </summary>
        internal static bool Retake(float sinceRaidStart, out string verdict)
        {
            NavMeshFingerprint before = current;
            NavMeshFingerprint now = Take(out double ms, out string takeError);
            SettleReads++;
            bool same = takeError == null && now.Known && before.Known && now.SameAs(in before);
            if (!same && now.Known)
            {
                current = now;
                changed = forced || (baseline && current.Known && !current.SameAs(in book.Fingerprint));
            }
            verdict = RaidLifecyclePolicy.NavMeshSettle(same || (takeError != null), sinceRaidStart);
            V2Log.Event("v2.navmesh", null, new
            {
                map, phase = "settle", fingerprint = now.ToString(), before = before.ToString(), same, verdict, changed,
                sinceRaidStart = Math.Round(sinceRaidStart, 1), reads = SettleReads, ms = Math.Round(ms, 2), error = takeError
            });
            return same;
        }

        /// <summary>One edge right after EdgeValidator.Validate.</summary>
        internal static void Check(TraversalEdge e)
        {
            if (book == null || e?.Key == null) return;
            Checked++;
            bool hasEnds = !float.IsNaN(e.EntrySnap.X) && !float.IsNaN(e.ExitSnap.X);
            if (!hasEnds)
            {
                if (changed && (e.Reason == "entryOffNavMesh" || e.Reason == "exitOffNavMesh") && book.Ends.ContainsKey(e.Key)) InvalidEnds++;
                return;
            }
            if (!book.Ends.TryGetValue(e.Key, out V3[] before)) { NewEdges++; book.Ends[e.Key] = new[] { e.EntrySnap, e.ExitSnap }; return; }
            NavMeshEdgeDecision d = changed ? NavMeshChangePolicy.Decide(NavMeshChangePolicy.EdgeShift(before[0], before[1], e.EntrySnap, e.ExitSnap)) : NavMeshEdgeDecision.Keep;
            switch (d)
            {
                case NavMeshEdgeDecision.Keep:
                    Kept++;
                    book.Ends[e.Key] = new[] { e.EntrySnap, e.ExitSnap };
                    break;
                case NavMeshEdgeDecision.Realign:
                    Realigned++;
                    e.ReproofBaseline = PublishPolicy.Proofs(e);
                    book.Downgraded[e.Key] = e.ReproofBaseline;
                    book.Ends[e.Key] = new[] { e.EntrySnap, e.ExitSnap };
                    if (e.Publishable) { e.Publishable = false; e.Reason = "navMeshReproof"; e.ReasonDetail = "realigned to the changed NavMesh"; }
                    break;
                default:
                    Quarantined++;
                    if (e.Publishable || e.Reason == "nativeAlreadyConnected") { e.Publishable = false; e.Reason = "navMeshMoved"; e.ReasonDetail = "an end moved more than " + NavMeshChangePolicy.RealignMetres + " m"; }
                    break;
            }
        }

        /// <summary>Validation ended: the result and the file (fingerprint, ends, downgraded edges).</summary>
        internal static void Finish()
        {
            if (book == null || finished) return;
            finished = true;
            if (current.Known) book.Fingerprint = current;
            V2Log.Event("v2.navmesh", null, new
            {
                map, phase = "validated", changed, forced, checkedEdges = Checked, kept = Kept, realigned = Realigned, quarantined = Quarantined,
                invalidEnds = InvalidEnds, newEdges = NewEdges, downgraded = book.Downgraded.Count
            });
            if (BotTraversalPlugin.DataRoot == null || string.IsNullOrEmpty(map) || !current.Known) return;
            string m = map;
            StoreWriter.Write(PathFor(m), book.ToJson(CandidateStore.Release), "validated", (ok, err, wms, background) =>
                V2Log.Event("v2.navmesh", null, new { map = m, phase = ok ? "written" : "writeFailed", error = err, ms = Math.Round(wms, 2), background }));
        }

        /// <summary>After publishing: links whose ends the validator did not find on the NavMesh this raid (must be 0).</summary>
        internal static void Published(List<TraversalEdge> edges)
        {
            PublishedWithoutEnds = 0;
            int published = 0;
            var states = new Dictionary<string, int>(StringComparer.Ordinal);
            if (edges != null)
                foreach (TraversalEdge e in edges)
                {
                    string s = EdgeConfidencePolicy.Of(e).ToString();
                    states.TryGetValue(s, out int n); states[s] = n + 1;
                    if (!Topology.PrivateLinkPublisher.TryGetEdge(e.Id, out _)) continue;
                    published++;
                    if (float.IsNaN(e.EntrySnap.X) || float.IsNaN(e.ExitSnap.X)) PublishedWithoutEnds++;
                }
            V2Log.Event("v2.navmesh", null, new { map, phase = "published", changed, published, publishedWithoutEnds = PublishedWithoutEnds, confidence = states });
            Confidence = states;
        }

        internal static Dictionary<string, int> Confidence = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static object Summary() => new
        {
            fingerprint = current.ToString(), changed, forced, baseline, checkedEdges = Checked, kept = Kept, realigned = Realigned, quarantined = Quarantined,
            invalidEnds = InvalidEnds, newEdges = NewEdges, reproven = Reproven, stillDowngraded = StillDowngraded, publishedWithoutEnds = PublishedWithoutEnds,
            downgraded = book?.Downgraded.Count ?? 0, fingerprintMs = Math.Round(fingerprintMs, 2), confidence = Confidence, error
        };
    }
}
