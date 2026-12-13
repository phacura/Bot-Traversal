#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.Core;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC166 Core v2 skeleton in observation mode. Per raid: import the legacy learning file (read only),
    /// hide BT areas from NavMeshAgents, validate edges a few per frame, arm the gate and publish private
    /// links, then watch for leaks and run shadow queries. No bot behaviour changes: the gate hides every
    /// BT area from every bot query, and only BT's scoped shadow and self-check queries can see links.
    /// </summary>
    internal static class CoreV2Host
    {
        private enum Phase { Idle, AgentsFirstScan, Settling, Validating, Publishing, Running, Learning, Off }   // RC181: Settling (the NavMesh read again before validation); RC234: Learning (no link yet, the demonstrations still read)

        private const int ValidatePerFrame = 6;
        private const int PublishPerFrame = 20;
        private const float AgentScanInterval = 2f;
        private const float ShadowInterval = 1.0f;
        private const float ShadowSummaryInterval = 30f;
        private const float PhysicalScanInterval = 0.5f;
        private const float PhysicalRangeMetres = 150f;   // RC173e: GeneralBotPolicy.LeakScanRange (this outside AllNonPit)

        private static Phase phase = Phase.Idle;
        private static string map;
        /// <summary>RC220: this raid's NavMesh was read, the links validated and published (fall spots are cut after it).</summary>
        internal static bool NavMeshValidated { get; private set; }
        private static List<TraversalEdge> edges = new List<TraversalEdge>();
        private static int cursor;
        private static float nextAgentScanAt, nextShadowAt, nextShadowSummaryAt, nextPhysicalAt;
        private static float settleStartedAt, settleCheckAt;   // RC181
        private static bool agentsReported;
        private static bool mapHasRecords;   // RC234: the map had a learned record or a candidate at the raid start
        /// <summary>RC234: raids' learning phases entered, and the ones a published demonstration turned into the running phase.</summary>
        internal static int LearningEntered, LearningToRunning;
        private static float learningSince = -1f;
        private static string learningWhy;
        private static int shadowIndex;
        private static readonly NavMeshPath ShadowBase = new NavMeshPath();
        private static readonly NavMeshPath ShadowLink = new NavMeshPath();
        private static readonly List<int> Scratch = new List<int>(8);
        private static int shadowSamples, shadowBaseIncomplete, shadowRescued, shadowShorter, shadowLinkWorse;
        private static float shadowSavedMetres;

        private sealed class PhysicalTrack { internal int Edge; internal float At; }
        private static readonly Dictionary<int, PhysicalTrack> PhysicalTracks = new Dictionary<int, PhysicalTrack>();

        internal static bool Enabled => BotTraversalPlugin.PrivateNavMeshLinks == null || BotTraversalPlugin.PrivateNavMeshLinks.Value;

        // ---------------- lifecycle ----------------

        /// <summary>RC185: the legacy learner's {map}.nativeproven.json (read only), for the import and the learning audit.</summary>
        internal static string LearnedFile(string mapId) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, "Learning", mapId + ".nativeproven.json");

        internal static void RaidStarted(string mapId)
        {
            Shutdown("raidStart");
            global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.shutdown");   // RC173y rule 4: the last raid's stores flushed
            StoreWriter.ResetRaid();   // RC173z1 rule 1: after the last raid's raid-end writes
            map = mapId;
            PrivateLinkPublisher.ResetRaid();
            WalkPatches.ResetRaid();   // RC260
            TrialLinks.ResetRaid();   // RC181
            LiveDemonstrations.ResetRaid();   // RC182
            global::BotTraversal.CoreV2.Follow.LeaderCapture.ResetRaid();   // RC185: Core v2's own recording of the player (F12 "13" latched for the raid)
            PhysicalTracks.Clear();
            SleepingBodies.ResetRaid();   // RC223
            ResetShadowStats();
            global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.unpublish");
            AgentPaths = 0; AgentCrossings = 0; TestRunLeaks = 0; FollowerLeaks = 0;   // RC172b2
            global::BotTraversal.CoreV2.Agent.AgentHost.ResetRaid(); // RC168
            global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.agents");
            global::BotTraversal.CoreV2.Routing.MoverAdapters.WriteHooksEvent("raidStart");   // RC173b: in this raid's file too
            global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.hooks");
            NavMeshValidated = false;   // RC220
            FallSpots.RaidStarted(mapId);   // RC220: this map's fall spots (runs with Core v2 off too)
            ClipSpots.RaidStarted(mapId);   // RC269: this map's clip spots (runs with Core v2 off too)
            LearningAudit.ResetRaid(mapId, Time.time);   // RC171d: audit the legacy records 3 s in (runs with Core v2 off too)
            global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.audit");
            if (Enabled)
            {
                global::BotTraversal.CoreV2.Agent.DoorLinkIndex.Build();   // RC173z rule 3: the scene's door links now, not at the first Vault
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.doors");
            }
            agentsReported = false;
            mapHasRecords = false; LearningEntered = LearningToRunning = 0; learningSince = -1f; learningWhy = null;   // RC234
            edges = new List<TraversalEdge>();
            cursor = 0;
            if (!Enabled) { phase = Phase.Off; return; }
            try
            {
                string path = LearnedFile(mapId);
                bool found = File.Exists(path);
                CandidateBook candidates = CandidateStore.Load(mapId);   // RC172c: Core v2's own learning store (Data/CoreV2)
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.candidates");
                // RC234: a map with nothing learned yet is read like any (an empty list, its NavMesh fingerprint) and learns -
                // up to RC233 Core v2 was off here for the raid and no demonstration of it was ever read (was: phase = Phase.Off; return;)
                mapHasRecords = found || candidates.Items.Count > 0;
                ImportResult r = new ImportResult { Edges = new List<TraversalEdge>() };
                if (found)
                {
                    object root = MiniJson.Parse(File.ReadAllText(path));
                    r = LegacyLearningImporter.ImportRoot(root);
                    LearningAudit.TakeRecords(root);   // RC185 (item 13 B): the audit's records from this one parse, not the legacy learner
                }
                edges = r.Edges;
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.import");
                CandidateStore.Merge(mapId, edges);   // RC172c: before the link numbers and the hygiene, like any record
                LinkIdStore.Apply(mapId, edges);   // RC170g: the same number every raid (the learner inserts records)
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.merge");
                ApplyHygiene(mapId);   // RC170e
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.hygiene");
                TemplateStore.Build(mapId, edges);   // RC174: the template library (this map's edges into global.templates.v2.json)
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.templates");
                NavMeshWatch.Begin(mapId, edges);    // RC174: the NavMesh fingerprint and the re-proof gates
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.navmesh");
                global::BotTraversal.CoreV2.Agent.ObstacleProbe.Warm();   // RC174a: the rescue probe's first use at the raid start
                global::BotTraversal.CoreV2.Diagnostics.RaidStartSplit.Mark("coreV2.rescueWarm");
                V2Log.Event("link.import", null, new
                {
                    map = mapId, file = Path.GetFileName(path), found, read = r.Read, imported = r.Imported,
                    candidates = new { merged = CandidateStore.LastMerge.Read, matchedKey = CandidateStore.LastMerge.MatchedKey, matchedPlace = CandidateStore.LastMerge.MatchedPlace, imported = CandidateStore.LastMerge.Imported },   // RC172c
                    skippedNoSettledPoints = r.SkippedNoSettledPoints, skippedDisabled = r.SkippedDisabled,
                    skippedUnknownKind = r.SkippedUnknownKind, importedRawEndpoints = r.ImportedRawEndpoints, importedChains = r.ImportedChains, importedLanes = r.ImportedLanes, readOnly = true,
                    records = mapHasRecords   // RC234: false - nothing learned on this map yet, the raid learns
                });
                phase = Phase.AgentsFirstScan;
            }
            catch (Exception ex)
            {
                V2Log.Warning("[BT] Core v2 import failed: " + ex.Message);
                V2Log.Event("link.import", null, new { map = mapId, error = ex.GetType().Name + ": " + ex.Message });
                phase = Phase.Off;
            }
        }

        /// <summary>RC171d: the Core v2 link number of a legacy record (ExperienceKey), or -1 when not imported.</summary>
        internal static int LinkIdOfKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            foreach (TraversalEdge e in edges) if (e.Key == key) return e.Id;
            return -1;
        }

        /// <summary>
        /// RC184 (raid 20261124-130754: the raid's file had v2.demo.summary only from its start, all 0 - the raid end writes it in
        /// Shutdown, after the diagnostics file had closed): written also when the diagnostics file closes (DiagnosticsSession).
        /// </summary>
        internal static void DemoSummary(string reason)
        {
            V2Log.Event("v2.demo.summary", null, new { map, reason, live = LiveDemonstrations.Summary(), trial = TrialLinks.Summary(), candidates = CandidateStore.Summary(),
                capture = global::BotTraversal.CoreV2.Follow.LeaderCapture.Summary(),   // RC185: Core v2's own recording (source, episodes, holds, parity)
                learning = LearningSummary() });   // RC234
        }

        /// <summary>RC234: the learning phase of the raid (entered, turned into the running phase, still learning, why).</summary>
        internal static object LearningSummary() => new
        {
            records = mapHasRecords, entered = LearningEntered, toRunning = LearningToRunning, learningNow = phase == Phase.Learning, why = learningWhy,
            seconds = learningSince >= 0f ? Math.Round(Time.time - learningSince, 1) : 0.0
        };

        /// <summary>
        /// RC234: the phase without the publishing pass - the links run; without one the demonstrations are still read (Learning);
        /// off only when the links are disabled for the raid, or nothing would be read (observation mode).
        /// </summary>
        private static Phase PhaseAfter(bool revoked)
        {
            string next = LearningPhasePolicy.After(PrivateLinkPublisher.Disabled, CoreSelector.Scope == CoreScope.Off, PrivateLinkPublisher.Count);
            if (next == LearningPhasePolicy.Running) return Phase.Running;
            if (next == LearningPhasePolicy.Off) return Phase.Off;
            if (phase != Phase.Learning)
            {
                LearningEntered++;
                learningSince = Time.time;
                learningWhy = LearningPhasePolicy.Why(mapHasRecords, revoked);
                V2Log.Event("v2.learning", null, new { map, phase = LearningPhasePolicy.Learning, why = learningWhy, edges = edges.Count, read = LiveDemonstrations.Read });
            }
            return Phase.Learning;
        }

        /// <summary>RC234: a demonstration published the first link of a learning raid - the running phase starts now.</summary>
        private static void LearnedFirstLink(float now)
        {
            LearningToRunning++;
            V2Log.Event("v2.learning", null, new
            {
                map, phase = LearningPhasePolicy.Running, why = LearningPhasePolicy.Demonstrated, links = PrivateLinkPublisher.Count,
                read = LiveDemonstrations.Read, published = LiveDemonstrations.Published, learnedFor = learningSince >= 0f ? Math.Round(now - learningSince, 1) : 0.0
            });
            learningSince = -1f;
            ScanAgents();   // the NavMeshAgents told before a frame passes with the link
            nextAgentScanAt = now + AgentScanInterval;
            nextShadowAt = now + ShadowInterval;
            nextShadowSummaryAt = now + ShadowSummaryInterval;
            nextPhysicalAt = now + PhysicalScanInterval;
            phase = Phase.Running;
        }

        internal static void Shutdown(string reason)
        {
            DemoSummary(reason);   // RC182
            OutcomeLedgerStore.Flush("shutdown:" + reason);   // RC170e: the ledger of the raid that ends
            CandidateStore.Flush("shutdown:" + reason);       // RC172c: the learning store of the raid that ends
            LandingStore.Flush("shutdown:" + reason);         // RC256: the landing book of the raid that ends
            global::BotTraversal.CoreV2.Agent.AgentHost.ResetAll(reason); // RC168: no agent may outlive the links
            PrivateLinkPublisher.RevokeAll(reason);
            phase = Phase.Idle;
        }

        internal static void SettingChanged()
        {
            if (!Enabled && phase != Phase.Idle && phase != Phase.Off)
            {
                PrivateLinkPublisher.RevokeAll("disabledInF12");
                phase = Phase.Off;
            }
            else if (Enabled && phase == Phase.Off && map != null && (edges.Count > 0 || NavMeshValidated) && !PrivateLinkPublisher.Disabled)   // RC234: a learning map too (was: edges.Count > 0)
            {
                cursor = 0;
                phase = Phase.Publishing;
                PrivateLinkPublisher.ArmGate();
            }
        }

        internal static void Tick(List<BotOwner> followers, Player leader)
        {
            try
            {
                float now = Time.time;
                StoreWriter.Drain();            // RC173z1 rule 1: the worker's finished writes, reported here
                OutcomeLedgerStore.Tick(now);   // RC170e
                CandidateStore.Tick(now);       // RC172c
                LandingStore.Tick(now);         // RC256
                LearningAudit.Tick(now);        // RC171d
                switch (phase)
                {
                    case Phase.AgentsFirstScan:
                        ScanAgents();
                        nextAgentScanAt = now + AgentScanInterval;
                        // RC181: validation waits until the NavMesh reads the same twice (raid 20261123-225612: 0 links on a NavMesh not whole yet)
                        settleStartedAt = now; settleCheckAt = now + RaidLifecyclePolicy.NavMeshSettleSeconds;
                        phase = Phase.Settling;
                        break;
                    case Phase.Settling:
                        if (now < settleCheckAt) break;
                        NavMeshWatch.Retake(now - settleStartedAt, out string settle);
                        if (settle == RaidLifecyclePolicy.SettleWait) settleCheckAt = now + RaidLifecyclePolicy.NavMeshSettleSeconds;
                        else phase = Phase.Validating;
                        break;
                    case Phase.Validating:
                        for (int n = 0; n < ValidatePerFrame && cursor < edges.Count; n++) { LandingStore.Validate(edges[cursor]); NavMeshWatch.Check(edges[cursor]); cursor++; }   // RC174; RC256: an end off the NavMesh from where bodies landed
                        if (cursor >= edges.Count) { NavMeshWatch.Finish(); Deduplicate(); BuildLegChains(); ReportValidation(); cursor = 0; PrivateLinkPublisher.ArmGate(); phase = Phase.Publishing; }   // RC175a: leg chains
                        break;
                    case Phase.Publishing:
                        PublishSome();
                        break;
                    case Phase.Running:
                        if (PrivateLinkPublisher.Disabled || PrivateLinkPublisher.Count == 0)   // RC234: the last link gone, the demonstrations still read (was: { phase = Phase.Off; break; })
                        {
                            phase = PhaseAfter(true);
                            if (PrivateLinkPublisher.Count == 0) NavQueryObserver.BtAreaMask = 0;
                            break;
                        }
                        if (now >= nextAgentScanAt) { nextAgentScanAt = now + AgentScanInterval; ScanAgents(); }
                        if (now >= nextPhysicalAt) { nextPhysicalAt = now + PhysicalScanInterval; PhysicalLeakScan(leader, now); }
                        if (now >= nextShadowAt) { nextShadowAt = now + ShadowInterval; Shadow(followers, leader, now); }
                        if (now >= nextShadowSummaryAt) { nextShadowSummaryAt = now + ShadowSummaryInterval; ShadowSummary(); }
                        LiveDemonstrations.Tick(now);   // RC182: the player's demonstrations published in the raid they are made in
                        break;
                    case Phase.Learning:   // RC234: no link yet - the demonstrations are read, stored and published as while running
                        if (PrivateLinkPublisher.Disabled) { phase = Phase.Off; break; }
                        if (!LiveDemonstrations.Due(now)) break;
                        PrivateLinkPublisher.ArmGate();   // the gate before a demonstration's first AddLink
                        LiveDemonstrations.Tick(now);
                        if (PrivateLinkPublisher.Count > 0) LearnedFirstLink(now);
                        else NavQueryObserver.BtAreaMask = 0;   // nothing to hide, no gate cost on the bots' queries
                        break;
                }
            }
            catch (Exception ex)
            {
                V2Log.Warning("[BT] Core v2 tick: " + ex.Message);
                PrivateLinkPublisher.DisableForRaid("exception:" + ex.GetType().Name);
                phase = Phase.Off;
            }
        }

        // ---------------- RC170e learning hygiene ----------------

        private static int hygieneQuarantined, hygieneDuplicates;
        private static Dictionary<string, int> hygieneReasons = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>
        /// RC170e: the skill evidence (read only) and Core v2's own ledger onto the imported edges, then the quarantine
        /// rules (LearningHygiene). The learning files are not changed; a quarantined record is only not used.
        /// </summary>
        private static void ApplyHygiene(string mapId)
        {
            hygieneQuarantined = hygieneDuplicates = 0;
            hygieneReasons = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, SkillEvidence> evidence = null;
            bool evidenceFound = false;
            try
            {
                string ePath = Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, "Learning", mapId + ".skillevidence.json");
                if (File.Exists(ePath)) { evidence = LegacyLearningImporter.ReadEvidence(File.ReadAllText(ePath)); evidenceFound = true; }
            }
            catch (Exception ex) { V2Log.Event("link.hygiene", null, new { map = mapId, phase = "evidence", error = ex.GetType().Name + ": " + ex.Message }); }
            OutcomeLedger ledger = OutcomeLedgerStore.Load(mapId);
            LandingStore.Load(mapId);   // RC256: where bodies began and ended the records they crossed
            Dictionary<string, V2Outcomes> v2 = ledger.Current(OutcomeLedgerStore.Release);
            hygieneQuarantined = LearningHygiene.Apply(edges, evidence, v2);
            PacedEdges = BotPacePolicy.Attach(edges, ledger.Paces());   // RC175c: the bots' own crossing times into the cost
            TrialLinks.Attach(edges, ledger.TrialCounts());   // RC181: older releases' crossings and every failure, for the trial links
            var list = new List<object>();
            foreach (TraversalEdge e in edges)
            {
                if (e.Quarantine == null) continue;
                hygieneReasons.TryGetValue(e.Quarantine, out int n);
                hygieneReasons[e.Quarantine] = n + 1;
                list.Add(new
                {
                    id = e.Id, kind = e.Kind.ToString(), reason = e.Quarantine, key = Short(e.Key), pv = e.PlayerValidated, obstacle = e.ObstacleName,
                    evidence = e.HasEvidence ? new[] { e.Evidence.Attempts, e.Evidence.Successes, e.Evidence.Failures } : null,
                    v2 = e.HasV2 ? new[] { e.V2.Attempts, e.V2.Crossed, e.V2.Partial, e.V2.Failed } : null
                });
            }
            V2Log.Event("link.hygiene", null, new
            {
                map = mapId, phase = "import", edges = edges.Count, evidenceFound, evidenceRecords = evidence?.Count ?? 0,
                ledgerEntries = ledger.Entries.Count, ledgerCurrent = v2.Count, release = OutcomeLedgerStore.Release,
                quarantined = hygieneQuarantined, reasons = hygieneReasons, records = list, learningFilesWritten = false
            });
        }

        /// <summary>RC170e: after validation, one Vault / Climb link per crossing (LearningHygiene.Dedupe).</summary>
        private static void Deduplicate()
        {
            hygieneDuplicates = LearningHygiene.Dedupe(edges);
            var list = new List<object>();
            foreach (TraversalEdge e in edges)
                if (e.DuplicateOf >= 0) list.Add(new { id = e.Id, kind = e.Kind.ToString(), of = e.DuplicateOf, detail = e.ReasonDetail });
            V2Log.Event("link.hygiene", null, new { map, phase = "dedupe", duplicates = hygieneDuplicates, records = list });
        }

        private static string Short(string key) => key == null ? null : key.Length <= 8 ? key : key.Substring(0, 8);

        // ---------------- RC175a leg chains ----------------

        internal static int LegChainsBuilt, LegChainsPublishable;
        internal static Dictionary<string, int> LegChainRefusals = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static object LegChainSummary() => new { built = LegChainsBuilt, publishable = LegChainsPublishable, refused = new Dictionary<string, int>(LegChainRefusals) };

        // RC210: the gap tests (LegChainPolicy.Bridges), the chains with a gap leg or an on-NavMesh first leg, crouched legs
        internal static int GapsTested, GapsWalkable, GapsBodyBlocked, GapsNoGround, GapChains, IslandChains, CrouchLegs;

        internal static object GapSummary() => new { tested = GapsTested, walkable = GapsWalkable, bodyBlocked = GapsBodyBlocked, noGround = GapsNoGround,
                                                    gapChains = GapChains, islandChains = IslandChains, crouchLegs = CrouchLegs,
                                                    bent = GapsBent, strides = GapStrides, tailChains = TailChains,   // RC211
                                                    endsStood = GapEndsStood };   // RC212

        // RC211: lanes bent through a point the player stood on, lanes over a crack, chains starting on an island's top
        internal static int GapsBent, GapStrides, TailChains, GapTestsLogged;
        internal const int GapTestsLogMax = 60;

        // RC212: walkable gap lanes whose end had no ground under the host's ray but is a point the player stood on
        internal static int GapEndsStood;

        // RC213: crouched gap legs that go down where a standing body first hits (standing before it)
        internal static int CrouchFromLegs;

        /// <summary>
        /// RC175a (LegChainPolicy): records refused only for an end off the NavMesh, joined end to start into one link. The
        /// link is validated like any edge; its legs get their own staging and settle points (EdgeValidator.PrepareTrail, each
        /// from the previous leg's exit) and keep the reason "chainLeg" (link.edges). The links join the edges, so they are
        /// published, reported and drawn like any other.
        /// </summary>
        private static void BuildLegChains()
        {
            LegChainsBuilt = LegChainsPublishable = 0;
            GapsTested = GapsWalkable = GapsBodyBlocked = GapsNoGround = GapChains = IslandChains = CrouchLegs = 0;   // RC210
            GapsBent = GapStrides = TailChains = GapTestsLogged = 0;   // RC211
            GapEndsStood = 0;   // RC212
            CrouchFromLegs = 0;   // RC213
            LegChainRefusals = new Dictionary<string, int>(StringComparer.Ordinal);
            List<TraversalEdge> chains;
            try { chains = LegChainPolicy.BuildLanes(edges, EntryOnNavMesh, ExitOnNavMesh, GapLane, out LegChainRefusals); }   // RC175b: legs by their ends; RC210: walk gaps; RC211: the gap's lane
            catch (Exception ex) { V2Log.Warning("[BT] leg chains: " + ex.Message); return; }
            var list = new List<object>(chains.Count);
            foreach (TraversalEdge c in chains)
            {
                LegChainsBuilt++;
                ReadyLegChain(c);
                if (c.Publishable) LegChainsPublishable++;
                edges.Add(c);
                var ids = new List<int>(c.Legs.Count);
                foreach (TraversalEdge leg in c.Legs) ids.Add(leg.Id);
                list.Add(new { id = c.Id, chain = c.Chain, legs = ids, proofs = PublishPolicy.Proofs(c), reason = c.Reason, detail = c.ReasonDetail,
                               island = c.Legs[0].Publishable && !LegChainPolicy.IsGapLeg(c.Legs[0]), crouchLegs = CrouchLegIds(c),   // RC210
                               tail = LegChainPolicy.IsGapLeg(c.Legs[0]), gapLanes = GapLaneSizes(c) });   // RC211: starts on the island's top; lane points per gap
            }
            V2Log.Event("link.legChains", null, new { map, built = LegChainsBuilt, publishable = LegChainsPublishable, refused = LegChainRefusals, chains = list, gaps = GapSummary(),   // RC210: gaps
                                                      gapMasks = GapMaskNames(),   // RC212: the layers of the gap's ground and body tests
                                                      rc256 = new { backtracks = LegChainPolicy.LastBacktracks, roundTrips = LegChainPolicy.LastRoundTrips, chainsAfterBacktrack = LegChainPolicy.LastBacktrackedChains } });   // RC256
        }

        /// <summary>
        /// RC175a: a leg chain validated as one link, its legs given their own staging and settle points (each from the
        /// previous leg's exit); a published chain's legs keep the reason "chainLeg", a refused one leaves its legs' reasons.
        /// RC183: shared by the raid start (BuildLegChains) and the raid's live demonstrations (LiveDemonstrations).
        /// </summary>
        internal static void ReadyLegChain(TraversalEdge c)
        {
            EdgeValidator.Validate(c);
            string legsWhy = null;
            var reasons = new List<KeyValuePair<string, string>>(c.Legs.Count);   // a chain that is not published leaves its legs' reasons
            foreach (TraversalEdge leg in c.Legs) reasons.Add(new KeyValuePair<string, string>(leg.Reason, leg.ReasonDetail));
            // RC210: a first leg on the NavMesh at both ends is a link of its own too: its own reason, staging and settle points stay
            var ownStaging = new V3[c.Legs.Count];
            var ownSettle = new V3[c.Legs.Count];
            for (int i = 0; i < c.Legs.Count; i++) { ownStaging[i] = c.Legs[i].StagingIn; ownSettle[i] = c.Legs[i].SettleOut; }
            bool gapChain = false;
            foreach (TraversalEdge leg in c.Legs) gapChain |= LegChainPolicy.IsGapLeg(leg);
            if (c.Publishable)
            {
                Vector3? approach = null;
                for (int i = 0; i < c.Legs.Count && legsWhy == null; i++)
                {
                    TraversalEdge leg = c.Legs[i];
                    legsWhy = EdgeValidator.PrepareTrail(leg, approach, out _, out _);
                    approach = PrivateLinkPublisher.U(leg.Exit);
                }
                if (legsWhy != null) { c.Publishable = false; c.Reason = "legNotReady"; c.ReasonDetail = legsWhy; }
            }
            if (c.Publishable && gapChain) ChainLegPostures(c);   // RC210
            for (int i = 0; i < c.Legs.Count; i++)
            {
                TraversalEdge leg = c.Legs[i];
                if (leg.Publishable && !LegChainPolicy.IsGapLeg(leg))
                {
                    // RC210: an island first leg stays the link it was validated as (its reason, staging and settle points)
                    leg.Reason = reasons[i].Key; leg.ReasonDetail = reasons[i].Value;
                    leg.StagingIn = ownStaging[i]; leg.SettleOut = ownSettle[i];
                    continue;
                }
                if (c.Publishable) { leg.Reason = "chainLeg"; leg.ReasonDetail = "leg " + (i + 1) + "/" + c.Legs.Count + " of #" + c.Id; }
                else { leg.Reason = reasons[i].Key; leg.ReasonDetail = reasons[i].Value; }
            }
            if (c.Publishable && gapChain) GapChains++;
            if (c.Publishable && c.Legs[0].Publishable) IslandChains++;
            if (c.Publishable && LegChainPolicy.IsGapLeg(c.Legs[0])) TailChains++;   // RC211
        }

        /// <summary>
        /// RC211: the lane of a leg chain's walk gap (LegChainPolicy.Bridges), null when a body cannot walk it. The straight
        /// line first; when it is not clean (a crack stepped over or a failure), through each point the player stood on
        /// (LegChainPolicy.Waypoints over every record's ends); the best by LegChainPolicy.RouteRank. Logged (link.gapTest).
        /// Main thread.
        /// </summary>
        internal static List<V3> GapLane(TraversalEdge from, TraversalEdge to)
        {
            GapsTested++;
            V3 a = from.Exit, b = to.Entry;
            string why = GapSegment(a, b, out float at, out float stride, out string hit, out bool stood);
            List<V3> best = why == null ? new List<V3> { a, b } : null;
            float bestRank = LegChainPolicy.RouteRank(why == null, stride, 0f), bestStride = stride;
            bool bestStood = why == null && stood;   // RC212
            int tried = 0;
            V3? via = null;
            if (why != null || stride > 0f)
            {
                float straight = (b - a).PlanarLength;
                foreach (V3 w in LegChainPolicy.Waypoints(a, b, GapPoints(from, to)))
                {
                    tried++;
                    string w1 = GapSegment(a, w, out _, out float s1, out _, out bool t1);
                    float s2 = 0f;
                    bool t2 = false;
                    string w2 = w1 == null ? GapSegment(w, b, out _, out s2, out _, out t2) : "-";
                    float rank = LegChainPolicy.RouteRank(w1 == null && w2 == null, Math.Max(s1, s2), (w - a).PlanarLength + (b - w).PlanarLength - straight);
                    if (rank >= bestRank) continue;
                    best = new List<V3> { a, w, b }; bestRank = rank; bestStride = Math.Max(s1, s2); via = w; bestStood = t1 || t2;
                }
            }
            string result;
            if (best == null) { if (why == LegChainPolicy.GapBodyBlocked) GapsBodyBlocked++; else GapsNoGround++; result = why; }
            else { GapsWalkable++; if (via.HasValue) GapsBent++; if (bestStride > 0f) GapStrides++; if (bestStood) GapEndsStood++; result = via.HasValue ? "bent" : "walkable"; }
            if (GapTestsLogged++ < GapTestsLogMax)
                V2Log.Event("link.gapTest", null, new
                {
                    from = from.Id, to = to.Id, result, straight = why ?? "walkable", at = Math.Round(at, 2), hit,
                    stride = Math.Round(bestStride, 2), waypointsTried = tried, endsStood = best != null && bestStood,   // RC212
                    via = via.HasValue ? new[] { Math.Round(via.Value.X, 2), Math.Round(via.Value.Y, 2), Math.Round(via.Value.Z, 2) } : null,
                    a = new[] { Math.Round(a.X, 2), Math.Round(a.Y, 2), Math.Round(a.Z, 2) }, b = new[] { Math.Round(b.X, 2), Math.Round(b.Y, 2), Math.Round(b.Z, 2) },
                    planar = Math.Round((b - a).PlanarLength, 2), dy = Math.Round(b.Y - a.Y, 2)
                });
            return best;
        }

        /// <summary>RC210 (RC211: a straight gap of GapLane, for callers that only ask yes or no).</summary>
        internal static bool GapWalkable(V3 a, V3 b) => GapSegment(a, b, out _, out _, out _, out _) == null;

        /// <summary>
        /// RC211: one straight segment of a gap's lane, every LearningIntakePolicy.BodyStep: the ground under the point (from
        /// GroundProbeUp above, down to GapVertical below), the standing and the crouched body stood on that ground (on the line
        /// where there is none), then LegChainPolicy.GapSamples. <paramref name="at"/>: metres along to the failing point;
        /// <paramref name="hit"/>: the collider the body hit there (null for no ground).
        /// RC212: the ground is found on the bullet layers or the player's collision layers, the body tested against the
        /// player's collision layers (LegChainPolicy.GapMasks); both ends are points the player stood on (a record's
        /// settled end or a waypoint), so they have ground by the demonstration (<paramref name="endStood"/>: one had no ray
        /// ground); <paramref name="hit"/> names the collider and its layer.
        /// </summary>
        private static string GapSegment(V3 a, V3 b, out float at, out float stride, out string hit, out bool endStood)
        {
            at = 0f; stride = 0f; hit = null; endStood = false;
            Vector3 pa = PrivateLinkPublisher.U(a), pb = PrivateLinkPublisher.U(b);
            float length = Vector3.Distance(pa, pb);
            if (float.IsNaN(length)) return LegChainPolicy.GapNoGround;
            int n = Math.Max(2, Mathf.CeilToInt(length / LearningIntakePolicy.BodyStep) + 1);
            float step = length / (n - 1);
            int mask = LegChainPolicy.GapMasks(LayersMaskController.HighPolyWithTerrainMask, LayersMaskController.PlayerStaticCollisionsMask, out int body);   // RC212
            var ground = new bool[n];
            var blocked = new bool[n];
            var stand = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(pa, pb, i / (float)(n - 1));
                ground[i] = Physics.Raycast(p + Vector3.up * LegChainPolicy.GroundProbeUp, Vector3.down, out RaycastHit g, LegChainPolicy.GroundProbeUp + LegChainPolicy.GapVertical, mask, QueryTriggerInteraction.Ignore);
                stand[i] = ground[i] ? g.point : p;
                blocked[i] = BodyHits(stand[i], LearningIntakePolicy.BodyTop, body) && BodyHits(stand[i], LegChainPolicy.CrouchBodyTop, body);
            }
            endStood = !ground[0] || !ground[n - 1];
            string why = LegChainPolicy.GapSamples(ground, blocked, step, true, out int idx, out stride);   // RC212: ends stood on
            if (why == null) return null;
            at = Math.Max(0, idx) * step;
            if (why == LegChainPolicy.GapBodyBlocked) hit = BodyHitName(stand[Math.Max(0, idx)], body);
            return why;
        }

        private static readonly Collider[] GapHits = new Collider[4];

        private static string BodyHitName(Vector3 p, int mask)
        {
            int k = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * LearningIntakePolicy.BodyBottom, p + Vector3.up * LegChainPolicy.CrouchBodyTop, LearningIntakePolicy.BodyRadius, GapHits, mask, QueryTriggerInteraction.Ignore);
            return k > 0 && GapHits[0] != null ? GapHits[0].name + "@" + LayerMask.LayerToName(GapHits[0].gameObject.layer) : null;   // RC212: and its layer
        }

        /// <summary>RC212: the layer names of the gap test's ground and body masks (link.legChains), read from the game.</summary>
        private static object GapMaskNames()
        {
            int ground = LegChainPolicy.GapMasks(LayersMaskController.HighPolyWithTerrainMask, LayersMaskController.PlayerStaticCollisionsMask, out int body);
            return new { ground = LayerNames(ground), body = LayerNames(body) };
        }

        private static List<string> LayerNames(int mask)
        {
            var names = new List<string>();
            for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) { string n = LayerMask.LayerToName(i); names.Add(string.IsNullOrEmpty(n) ? i.ToString() : n); }
            return names;
        }

        /// <summary>RC211: the points the player stood on (every record's ends and raw ends), the gap's own legs left out.</summary>
        private static IEnumerable<V3> GapPoints(TraversalEdge from, TraversalEdge to)
        {
            foreach (TraversalEdge e in edges)
            {
                if (e == null || e.Legs != null || LegChainPolicy.IsGapLeg(e) || ReferenceEquals(e, from) || ReferenceEquals(e, to)) continue;
                yield return e.Entry;
                yield return e.Exit;
                if (!float.IsNaN(e.RawStart.X)) yield return e.RawStart;
                if (!float.IsNaN(e.RawEnd.X)) yield return e.RawEnd;
            }
        }

        private static List<int> GapLaneSizes(TraversalEdge c)
        {
            var sizes = new List<int>();
            foreach (TraversalEdge leg in c.Legs) if (LegChainPolicy.IsGapLeg(leg)) sizes.Add(leg.Lane != null ? leg.Lane.Count : 2);
            return sizes;
        }

        private static bool BodyHits(Vector3 p, float top, int mask)
            => Physics.CheckCapsule(p + Vector3.up * LearningIntakePolicy.BodyBottom, p + Vector3.up * top, LearningIntakePolicy.BodyRadius, mask, QueryTriggerInteraction.Ignore);

        /// <summary>
        /// RC210: the Walk and Drop legs of a chain with a walk gap crouch where a standing body does not fit and a crouched one
        /// does (LegChainPolicy.LegCrouches), along the leg from its entry to its raw end (the exit when there is none).
        /// </summary>
        private static List<int> CrouchLegIds(TraversalEdge c)
        {
            var ids = new List<int>();
            foreach (TraversalEdge leg in c.Legs) if (leg.Crouch) ids.Add(leg.Id);
            return ids;
        }

        private static void ChainLegPostures(TraversalEdge c)
        {
            LegChainPolicy.GapMasks(LayersMaskController.HighPolyWithTerrainMask, LayersMaskController.PlayerStaticCollisionsMask, out int mask);   // RC212: the player's collision layers
            foreach (TraversalEdge leg in c.Legs)
            {
                if (leg.Crouch || (leg.Class != EdgeClass.Walk && leg.Class != EdgeClass.Drop)) continue;
                var line = new List<Vector3>();   // RC211: a gap leg along its lane
                if (leg.Lane != null && leg.Lane.Count >= 2) foreach (V3 q in leg.Lane) line.Add(PrivateLinkPublisher.U(q));
                else
                {
                    line.Add(PrivateLinkPublisher.U(leg.Entry));
                    line.Add(PrivateLinkPublisher.U(!float.IsNaN(leg.RawEnd.X) && leg.Class == EdgeClass.Drop ? leg.RawEnd : leg.Exit));
                }
                bool standing = false, crouched = false;
                var samples = new List<Vector3>();   // RC213: every sample in walking order, and whether a standing body hits there
                var standingHits = new List<bool>();
                for (int s = 1; s < line.Count; s++)
                {
                    Vector3 a = line[s - 1], b = line[s];
                    int n = Math.Max(2, Mathf.CeilToInt(Vector3.Distance(a, b) / LearningIntakePolicy.BodyStep) + 1);
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 p = Vector3.Lerp(a, b, i / (float)(n - 1));
                        bool hits = BodyHits(p, LearningIntakePolicy.BodyTop, mask);
                        standing |= hits;
                        crouched |= BodyHits(p, LegChainPolicy.CrouchBodyTop, mask);
                        samples.Add(p); standingHits.Add(hits);
                    }
                }
                if (!LegChainPolicy.LegCrouches(standing, crouched)) continue;
                leg.Crouch = true;
                leg.RequiredPose = LegChainPolicy.CrouchPose;
                leg.CrouchDetail = "chain #" + c.Id + ": a standing body hits, a crouched one fits";
                CrouchLegs++;
                // RC213: a gap leg goes down where a standing body first hits, standing before it
                int from = LegChainPolicy.IsGapLeg(leg) ? LegChainPolicy.CrouchFromIndex(standingHits) : -1;
                if (from >= 0)
                {
                    leg.HasCrouchFrom = true;
                    leg.CrouchFrom = new V3(samples[from].x, samples[from].y, samples[from].z);
                    leg.CrouchDetail += "; from " + Vector3.Distance(samples[0], samples[from]).ToString("0.00") + " m";
                    CrouchFromLegs++;
                }
            }
        }

        /// <summary>The record's exit stands on the NavMesh (the validator's own end test). RC183: internal (LiveDemonstrations).</summary>
        internal static bool ExitOnNavMesh(TraversalEdge e)
        {
            Vector3 exit = PrivateLinkPublisher.U(e.Exit);
            return UnityEngine.AI.NavMesh.SamplePosition(exit, out UnityEngine.AI.NavMeshHit hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - exit.y) <= 0.6f;
        }

        /// <summary>RC175b: the record's entry stands on the NavMesh (the same end test as its exit). RC183: internal.</summary>
        internal static bool EntryOnNavMesh(TraversalEdge e)
        {
            Vector3 entry = PrivateLinkPublisher.U(e.Entry);
            return UnityEngine.AI.NavMesh.SamplePosition(entry, out UnityEngine.AI.NavMeshHit hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - entry.y) <= 0.6f;
        }

        internal static int PacedEdges;   // RC175c

        internal static object HygieneSummary() => new { quarantined = hygieneQuarantined, duplicates = hygieneDuplicates, reasons = hygieneReasons, ledger = OutcomeLedgerStore.Summary(), candidates = CandidateStore.Summary(), landings = LandingStore.Summary() };   // RC256: landings

        // ---------------- validation and publishing ----------------

        private static void ReportValidation()
        {
            var byKind = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            foreach (var e in edges)
            {
                string k = e.Kind.ToString();
                if (!byKind.TryGetValue(k, out var reasons)) byKind[k] = reasons = new Dictionary<string, int>(StringComparer.Ordinal);
                reasons.TryGetValue(e.Reason, out int n);
                reasons[e.Reason] = n + 1;
            }
            V2Log.Event("link.validate", null, new { map, edges = edges.Count, byKind });
        }

        /// <summary>RC169d: every imported edge with its result, so a raid log can say why a link was not used.</summary>
        private static void ReportEdges()
        {
            var list = new List<object>(edges.Count);
            foreach (var e in edges)
            {
                bool published = PrivateLinkPublisher.TryGetEdge(e.Id, out _);
                list.Add(new
                {
                    id = e.Id, kind = e.Kind.ToString(), published, reason = published ? "published" : e.Reason, native = e.NativeSuccesses,
                    raw = e.RawEndpoints, chain = e.Chain, detail = published ? null : e.ReasonDetail,   // RC169e
                    key = Short(e.Key), dupOf = e.DuplicateOf >= 0 ? (int?)e.DuplicateOf : null,               // RC170e
                    evidence = e.HasEvidence ? new[] { e.Evidence.Attempts, e.Evidence.Failures } : null,
                    v2 = e.HasV2 ? new[] { e.V2.Attempts, e.V2.Crossed } : null,
                    proofs = e.CoreV2Proofs > 0 ? (int?)e.CoreV2Proofs : null, candidate = e.FromCandidate ? (bool?)true : null,   // RC172c
                    lane = e.Lane != null ? e.Lane.Count : 0,                                              // RC169f
                    trial = e.Trial ? (bool?)true : null, prior = e.PriorCrossed > 0 ? (int?)e.PriorCrossed : null,   // RC181
                    entry = new[] { Math.Round(e.Entry.X, 1), Math.Round(e.Entry.Y, 2), Math.Round(e.Entry.Z, 1) },
                    exit = new[] { Math.Round(e.Exit.X, 1), Math.Round(e.Exit.Y, 2), Math.Round(e.Exit.Z, 1) },
                    baseline = float.IsInfinity(e.BaselinePathLength) ? (double?)null : Math.Round(e.BaselinePathLength, 1)
                });
            }
            V2Log.Event("link.edges", null, new { map, count = edges.Count, edges = list });
        }

        /// <summary>RC169d: the imported edges with their validation result (for the F12 link hint).</summary>
        internal static List<TraversalEdge> ImportedEdges => edges;

        private static void PublishSome()
        {
            var failures = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int n = 0; n < PublishPerFrame && cursor < edges.Count; cursor++)
            {
                var e = edges[cursor];
                if (!e.Publishable) continue;
                n++;
                // RC260: a proven walk link is built into the NavMesh (one build a frame); else, or when its check fails, a link
                int buildsBefore = WalkPatches.Attempts;   // RC262: bridges count too
                if (WalkPatches.TryPatch(e, out string patched))
                {
                    e.Reason = patched;
                    e.Publishable = false;
                }
                else if (!PrivateLinkPublisher.TryPublish(e, out string reason))
                {
                    e.Reason = reason;
                    e.Publishable = false;
                }
                if (WalkPatches.Attempts > buildsBefore) { cursor++; break; }   // RC260: the rest next frame
            }
            if (cursor < edges.Count) return;
            var byClass = new Dictionary<string, int>(StringComparer.Ordinal);
            // RC171h: crouch passages the plain NavMesh already connects (a link there is never picked: a "posture zone"
            // would be needed; counted only, roadmap RC171h section 6)
            int crouchUnpublished = 0, crouchZone = 0;
            foreach (var e in edges) if (e.Crouch && e.Reason == "nativeAlreadyConnected") crouchZone++;
            foreach (var e in edges)
            {
                if (PrivateLinkPublisher.TryGetEdge(e.Id, out _))
                {
                    if (e.Trial) TrialLinks.Published++;   // RC181
                    string cls = e.Crouch ? "CrouchWalk" : e.Class.ToString();   // RC171h: crouch Walk links counted apart
                    byClass.TryGetValue(cls, out int c);
                    byClass[cls] = c + 1;
                }
                else if (e.Crouch) crouchUnpublished++;   // RC171h: a crouch passage that did not make it (its reason is in link.edges)
                else if (e.Reason == "selfCheckFailed" || e.Reason == "addLinkInvalid")
                {
                    failures.TryGetValue(e.Reason, out int f);
                    failures[e.Reason] = f + 1;
                }
            }
            V2Log.Event("link.publish", null, new
            {
                map, published = PrivateLinkPublisher.Count, byClass, failures,
                sameWay = PrivateLinkPublisher.SameWaySkipped,   // RC176: left out, another published link is the same way
                chainsAlreadyJoined = PrivateLinkPublisher.ChainsAlreadyJoined,   // RC209: leg chains whose ends published links join
                trial = TrialLinks.Summary(),   // RC181: published below the class minimum of proofs
                navPatches = WalkPatches.Summary(),   // RC260: walk links built into the NavMesh instead
                areas = new { walk = LinkRules.AreaWalk, drop = LinkRules.AreaDrop, vaultClimb = LinkRules.AreaVaultClimb, jump = LinkRules.AreaJump, crouch = LinkRules.AreaCrouch },
                crouch = new { unpublished = crouchUnpublished, zoneCandidates = crouchZone },   // RC171h
                gateMask = NavQueryObserver.BtAreaMask,
                mode = CoreSelector.Scope == CoreScope.Off ? "observation" : CoreSelector.Scope == CoreScope.AllNonPit ? "allNonPit" : "testBotsWalk", // RC168; RC173 allNonPit
                visibleToBots = CoreSelector.Scope == CoreScope.Off ? "none" : CoreSelector.Scope == CoreScope.AllNonPit
                    ? "F12 test bots, Core v2 PIT followers and the nearest " + GeneralBots.BotLimit + " general bots " + (GeneralBots.RangeMetres <= 0f ? "on the whole map" : "within " + GeneralBots.RangeMetres + " m") + " (their own BotMover moves)"
                    : "F12 test bots (Walk, Drop and Vault/Climb links, in BT's own queries for them)"
            });
            ReportEdges();   // RC169d
            LandingStore.ReportUnpublished(map, edges, id => PrivateLinkPublisher.TryGetEdge(id, out _));   // RC256: demonstrated, crossed, still not published
            NavMeshWatch.Published(edges);   // RC174: no link with an end off the NavMesh; the confidence states
            V2Log.Info("[BT] Core v2 private links published: " + PrivateLinkPublisher.Count +
                (CoreSelector.Scope == CoreScope.Off ? " (observation mode, hidden from all bots)"
                 : CoreSelector.Scope == CoreScope.AllNonPit ? " (visible to Core v2 PIT followers, F12 test bots and the general bots' own routes)"   // RC173b
                 : " (visible to Core v2 PIT followers and F12 test bots only)"));
            float now = Time.time;
            nextShadowAt = now + ShadowInterval;
            nextShadowSummaryAt = now + ShadowSummaryInterval;
            nextPhysicalAt = now + PhysicalScanInterval;
            phase = PhaseAfter(false);   // RC234: without a published link the raid learns (was: PrivateLinkPublisher.Count > 0 ? Phase.Running : Phase.Off)
            NavMeshValidated = true;   // RC220: the NavMesh was read and the links published; fall spots may be cut now
            if (PrivateLinkPublisher.Count == 0) NavQueryObserver.BtAreaMask = 0;
        }

        // ---------------- NavMeshAgents ----------------

        private static void ScanAgents()
        {
            NavMeshAgent[] agents = UnityEngine.Object.FindObjectsOfType<NavMeshAgent>();
            int stripped = 0;
            int mask = LinkRules.AllAreasMask;
            var names = new List<string>();
            foreach (var a in agents)
            {
                if (a == null) continue;
                if (names.Count < 12) names.Add(a.gameObject != null ? a.gameObject.name : "?");
                if ((a.areaMask & mask) != 0) { a.areaMask &= ~mask; stripped++; }
            }
            if (!agentsReported || stripped > 0)
            {
                agentsReported = true;
                V2Log.Event("navmesh.agents", null, new { count = agents.Length, strippedBtAreas = stripped, names,
                    agentPrefixes = NavQueryObserver.AgentPrefixesInstalled });
            }
        }

        // ---------------- leak detection ----------------

        /// <summary>RC168: mover paths over links handed to Core v2 test bots, and agent crossings seen by the physical scan.</summary>
        internal static int AgentPaths, AgentCrossings;

        private static readonly AccessTools.FieldRef<BotPathController, BotOwner> PathOwner = TryOwnerRef();
        private static readonly System.Reflection.FieldInfo PathCorners = AccessTools.Field(typeof(AbstractBotPath), "_path");

        private static AccessTools.FieldRef<BotPathController, BotOwner> TryOwnerRef()
        {
            try { return AccessTools.FieldRefAccess<BotPathController, BotOwner>("_owner"); }
            catch { return null; }
        }

        internal static void InstallLeakPatch(Harmony harmony)
        {
            try
            {
                var target = AccessTools.Method(typeof(BotPathController), "SetCurPath", new[] { typeof(VectorTargetBotPath) });
                if (target == null || PathCorners == null) return;
                harmony.Patch(target, postfix: new HarmonyMethod(AccessTools.Method(typeof(CoreV2Host), nameof(SetCurPathPostfix))));
            }
            catch (Exception ex)
            {
                V2Log.Warning("[BT] Core v2 leak patch not installed: " + ex.Message);
            }
        }

        /// <summary>Any path handed to a BotMover that runs over a BT link is a leak (no bot may see one in RC166).</summary>
        private static void SetCurPathPostfix(BotPathController __instance, VectorTargetBotPath combineBotPath)
        {
            if (combineBotPath == null || PrivateLinkPublisher.Count == 0) return;
            try
            {
                var corners = PathCorners.GetValue(combineBotPath) as Vector3[];
                PrivateLinkPublisher.LinksUsed(corners, Scratch);
                if (Scratch.Count == 0) return;
                BotOwner bot = PathOwner != null ? PathOwner(__instance) : null;
                // RC168: a Core v2 test bot may receive a path over the links it can see; its agent executes them.
                if (global::BotTraversal.CoreV2.Agent.AgentHost.MayFollow(bot, Scratch)) { AgentPaths++; return; }
                Leak("moverPath", bot, Scratch[0], new { corners = corners.Length, coreV2 = CoreSelector.IsV2(bot) });
            }
            catch
            {
                // observation only
            }
        }

        private static void PhysicalLeakScan(Player leader, float now)
        {
            var world = Singleton<GameWorld>.Instance;
            if (world == null || leader == null) return;
            var players = world.AllAlivePlayersList;
            if (players == null) return;
            Vector3 origin = leader.Position;
            float range = GeneralBotPolicy.LeakScanRange(GeneralBots.On, GeneralBots.RangeMetres);   // RC173e: as far as the general bots
            for (int i = 0; i < players.Count; i++)
            {
                Player p = players[i];
                BotOwner bot = p?.AIData?.BotOwner;
                if (bot == null || bot.IsDead) continue;
                if (PitFollowers.PitDrivesItself(bot)) continue; // PIT executes its own followers' traversals (RC172b: Core v2's are checked; RC192: renamed)
                Vector3 pos = p.Position;
                if (!float.IsPositiveInfinity(range) && (pos - origin).sqrMagnitude > range * range) continue;   // RC173e (was PhysicalRangeMetres)
                int key = p.Id;
                bool asleep = SleepingBodies.Note(p, now);   // RC223: a sleeping body is moved by the mod that put it to sleep
                if (PhysicalTracks.TryGetValue(key, out var track))
                {
                    Scratch.Clear();
                    PrivateLinkPublisher.NearEnds(pos, Scratch);
                    if (Scratch.Contains(track.Edge) && PrivateLinkPublisher.TryGetEdge(track.Edge, out var e))
                    {
                        // RC168: the bot's own Core v2 agent walked this link. RC168b: or any Walk link, for a Core v2
                        // test bot (it may see them all; neighbouring links share their ends).
                        if (global::BotTraversal.CoreV2.Agent.AgentHost.PhysicalExempt(bot, track.Edge, track.At, now)) { PhysicalTracks.Remove(key); AgentCrossings++; continue; }
                        float straight = Vector3.Distance(PrivateLinkPublisher.U(e.StagingIn), PrivateLinkPublisher.U(e.SettleOut));
                        float elapsed = now - track.At;
                        PhysicalTracks.Remove(key);
                        if (LinkRules.IsPhysicalLeak(elapsed, straight, e.BaselinePathLength))
                        {
                            float lastAsleep = SleepingBodies.LastAsleepAt(key);
                            if (SleepLeakPolicy.Explains(asleep, lastAsleep, track.At))   // RC223: it slept during the move, it did not walk
                            {
                                SleepingBodies.NoteExplained(bot, e.Id, asleep, lastAsleep >= 0f ? now - lastAsleep : -1f, elapsed, straight, e.BaselinePathLength);
                                continue;
                            }
                            Leak("physical", bot, e.Id, new { elapsed, straight, baseline = e.BaselinePathLength });
                            return;
                        }
                    }
                    else if (now - track.At > 30f) PhysicalTracks.Remove(key);
                }
                Scratch.Clear();
                PrivateLinkPublisher.NearStarts(pos, Scratch);
                if (Scratch.Count > 0) PhysicalTracks[key] = new PhysicalTrack { Edge = Scratch[0], At = now };
            }
        }

        /// <summary>RC168e: leaks by F12 test bots end their own test run instead of the raid's links, this many times.</summary>
        internal const int TestRunLeakLimit = 5;
        internal static int TestRunLeaks;

        /// <summary>
        /// RC172b2 (raid 20261117-150620: a Core v2 follower's own chase counted as a leak, every link was off for the rest of
        /// the raid and the player's Scav test bots read "links off"): a Core v2 PIT follower's leak is bound to that follower,
        /// as RC168e binds a test bot's to its run - its route ends, its links cool for a minute, the raid's links stay on.
        /// RC172b3: no cooldown and no limit for a follower (the user: a cooldown must never make the mod stop or stutter) -
        /// the leak is logged, the body goes back onto the nearest NavMesh if it left it, the follower goes on over the links.
        /// FollowerLeakLimit is only reported.
        /// </summary>
        internal const int FollowerLeakLimit = 5;
        internal static int FollowerLeaks;

        private static void Leak(string source, BotOwner bot, int edgeId, object detail)
        {
            string reason = "leak:" + source;
            // RC168e: a test bot sees links only inside its own F12 target run, so its leak is bound to that run: the
            // run ends (its agent finishes a corridor first), the links stay on for the next target. Every other bot,
            // or a test bot past the limit, still revokes every link for the raid.
            bool testRun = bot != null && global::BotTraversal.CoreV2.TestTools.TestBotRoster.IsTest(bot) &&
                           !PitFollowers.PitDrivesItself(bot) && TestRunLeaks < TestRunLeakLimit;
            bool v2Follower = !testRun && bot != null && FollowerOwnership.IsV2(bot) &&
                              global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tracks(bot);   // RC172b2; RC172b3: no limit (FollowerLeakLimit is only reported)
            // RC172b3: a legacy-core PIT follower (EveryOther) never turns the raid's links off either: logged, its agent ends
            bool pitFollower = !testRun && !v2Follower && bot != null && PitFollowers.IsPit(bot);
            // RC173: a general bot's leak is bound to that bot (its links cool for a minute); the raid's links stay on
            bool general = !testRun && !v2Follower && !pitFollower && bot != null && GeneralBots.Tracks(bot);
            object context = general ? global::BotTraversal.CoreV2.Agent.AgentHost.LeakContext(bot, edgeId, UnityEngine.Time.time) : null;   // RC173v rule 4: before the agent ends
            if (testRun)
            {
                TestRunLeaks++;
                global::BotTraversal.CoreV2.Agent.AgentHost.EndFor(bot, reason);
                global::BotTraversal.CoreV2.TestTools.TestBotTargets.End(bot.ProfileId, reason);
            }
            else if (v2Follower)
            {
                FollowerLeaks++;
                global::BotTraversal.CoreV2.Agent.AgentHost.EndFor(bot, reason);
                global::BotTraversal.CoreV2.Follow.PitTrailDriver.NoteLeak(bot, reason);
            }
            else if (pitFollower)
            {
                FollowerLeaks++;
                global::BotTraversal.CoreV2.Agent.AgentHost.EndFor(bot, reason);
            }
            else if (general)
            {
                global::BotTraversal.CoreV2.Agent.AgentHost.EndFor(bot, reason);
                GeneralBots.NoteLeak(bot);   // RC173
            }
            else global::BotTraversal.CoreV2.Agent.AgentHost.ResetAll(reason); // RC168
            PrivateLinkPublisher.TryGetEdge(edgeId, out var e);
            V2Log.Event("link.leak", bot, new
            {
                source, edgeId, kind = e?.Kind.ToString(), role = bot?.Profile?.Info?.Settings?.Role.ToString(),
                isFollower = bot != null && PitFollowers.IsPit(bot), coreV2Follower = bot != null && FollowerOwnership.IsV2(bot), detail,
                action = testRun ? "endTestRun" : v2Follower ? "rescueAndContinue" : pitFollower ? "followerLogged" : general ? "generalBotCooled" : "disableAllLinksForRaid",   /* RC173 generalBotCooled */   // RC172b3: was endFollowerRoute testRunLeaks = TestRunLeaks, testRunLeakLimit = TestRunLeakLimit,
                followerLeaks = FollowerLeaks, followerLeakLimit = FollowerLeakLimit,   // RC172b2
                context   // RC173v rule 4
            });
            if (v2Follower || pitFollower || general) return;   // RC172b2; RC173 general: the links stay on (RC172b3: for every PIT follower)
            if (testRun)
            {
                global::BotTraversal.CoreV2.TestTools.TestToolsHost.Notify("Link leak by test bot (#" + edgeId + " " + e?.Kind +
                    ", " + source + "): this run ended, links stay on (" + TestRunLeaks + "/" + TestRunLeakLimit + ").", true);
                return;
            }
            PrivateLinkPublisher.DisableForRaid(reason);
            phase = Phase.Off;
        }

        // ---------------- shadow queries ----------------

        private static void Shadow(List<BotOwner> followers, Player leader, float now)
        {
            if (followers == null || followers.Count == 0 || leader == null) return;
            BotOwner bot = followers[shadowIndex++ % followers.Count];
            if (bot?.GetPlayer == null || bot.IsDead) return;
            if (!NavMesh.SamplePosition(bot.Position, out NavMeshHit from, 1.5f, NavMesh.AllAreas)) return;
            if (!NavMesh.SamplePosition(leader.Position, out NavMeshHit to, 2.5f, NavMesh.AllAreas)) return;
            bool baseOk, linkOk;
            using (NavQueryObserver.Scope(0))
                baseOk = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, ShadowBase);
            using (NavQueryObserver.Scope(LinkRules.AllAreasMask))
                linkOk = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, ShadowLink);
            bool baseComplete = baseOk && ShadowBase.status == NavMeshPathStatus.PathComplete;
            bool linkComplete = linkOk && ShadowLink.status == NavMeshPathStatus.PathComplete;
            float baseLen = baseComplete ? Length(ShadowBase.corners) : float.PositiveInfinity;
            float linkLen = linkComplete ? Length(ShadowLink.corners) : float.PositiveInfinity;
            PrivateLinkPublisher.LinksUsed(linkComplete ? ShadowLink.corners : null, Scratch);
            shadowSamples++;
            if (!baseComplete) shadowBaseIncomplete++;
            bool rescued = !baseComplete && linkComplete;
            bool shorter = baseComplete && linkComplete && linkLen < baseLen - 2f;
            if (rescued) shadowRescued++;
            if (shorter) { shadowShorter++; shadowSavedMetres += baseLen - linkLen; }
            if (baseComplete && !linkComplete) shadowLinkWorse++;
            if (rescued || shorter || (baseComplete && !linkComplete))
            {
                var used = new List<object>();
                foreach (int id in Scratch)
                    if (PrivateLinkPublisher.TryGetEdge(id, out var e)) used.Add(new { id, kind = e.Kind.ToString() });
                V2Log.Event("link.shadow", bot, new
                {
                    baseline = baseComplete ? "complete" : ShadowBase.status.ToString(),
                    baselineLength = baseComplete ? Math.Round(baseLen, 1) : -1,
                    withLinks = linkComplete ? "complete" : ShadowLink.status.ToString(),
                    withLinksLength = linkComplete ? Math.Round(linkLen, 1) : -1,
                    leaderDistance = Math.Round(Vector3.Distance(bot.Position, leader.Position), 1),
                    edgesUsed = used
                });
            }
        }

        private static void ShadowSummary()
        {
            if (shadowSamples == 0) return;
            V2Log.Event("link.shadow.summary", null, new
            {
                samples = shadowSamples,
                baselineIncomplete = shadowBaseIncomplete,
                rescuedByLinks = shadowRescued,
                shorterByLinks = shadowShorter,
                linksMadeItWorse = shadowLinkWorse,
                metresSaved = Math.Round(shadowSavedMetres, 1),
                published = PrivateLinkPublisher.Count,
                gateStripped = NavQueryObserver.StrippedQueries,
                gateScoped = NavQueryObserver.ScopedQueries
            });
            ResetShadowStats();
        }

        private static void ResetShadowStats()
        {
            shadowSamples = shadowBaseIncomplete = shadowRescued = shadowShorter = shadowLinkWorse = 0;
            shadowSavedMetres = 0f;
        }

        private static float Length(Vector3[] c)
        {
            float l = 0f;
            for (int i = 1; i < c.Length; i++) l += Vector3.Distance(c[i - 1], c[i]);
            return l;
        }
    }
}
