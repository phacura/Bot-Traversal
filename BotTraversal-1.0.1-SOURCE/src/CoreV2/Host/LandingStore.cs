#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC256: the file of the landing book (LandingBook), Data/CoreV2/{map}.landings.json - never under Data/Learning,
    /// which stays read only. Loaded at raid start, noted by the agent at each crossing that crossed, written atomically
    /// (StoreWriter) at most every <see cref="FlushSeconds"/> and when the raid ends. At validation a record refused for an
    /// end off the NavMesh is validated again from the spot bodies consistently began or ended it on, when that spot is on
    /// the NavMesh; it keeps those ends only when it is then publishable. After publishing, the records the player
    /// demonstrated and bots crossed that are still not published are logged with their reasons (v2.unpublishedCrossed).
    /// </summary>
    internal static class LandingStore
    {
        internal const float FlushSeconds = 30f;
        internal const string Suffix = ".landings.json";
        internal const int MaxListed = 80, MaxMovedEvents = 40;
        private const float EndpointSample = 0.6f, MaxStepY = 0.6f;   // EdgeValidator's own end test

        private static LandingBook book;
        private static float nextFlushAt;
        internal static int Writes, WriteErrors, Noted, Ignored, Considered, Moved, MovedEntries, MovedExits, MovedKeptOff, MovedEvents;
        private static readonly Dictionary<string, int> AfterMove = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static string PathFor(string map) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, CandidateStore.Folder, map + Suffix);

        internal static void Load(string map)
        {
            Writes = WriteErrors = Noted = Ignored = Considered = Moved = MovedEntries = MovedExits = MovedKeptOff = MovedEvents = 0;
            AfterMove.Clear();
            nextFlushAt = 0f;
            book = new LandingBook { Map = map };
            if (string.IsNullOrEmpty(map)) return;
            try
            {
                string path = PathFor(map);
                if (File.Exists(path)) book = LandingBook.Parse(File.ReadAllText(path), map);
            }
            catch (Exception ex)
            {
                V2Log.Event("v2.landings", null, new { map, action = "readFailed", error = ex.GetType().Name + ": " + ex.Message });
                book = new LandingBook { Map = map };
            }
        }

        /// <summary>One crossing that crossed: the record's key and ends, where the body began and where it stands now.</summary>
        internal static void Note(string key, V3 entry, V3 exit, Vector3 start, bool startKnown, Vector3 land)
        {
            V3 s = startKnown ? new V3(start.x, start.y, start.z) : new V3(float.NaN, float.NaN, float.NaN);
            if (book != null && book.Note(key, entry, exit, s, new V3(land.x, land.y, land.z))) Noted++;
            else Ignored++;
        }

        internal static void Tick(float now)
        {
            if (book == null || !book.Dirty || now < nextFlushAt) return;
            nextFlushAt = now + FlushSeconds;
            Flush("interval");
        }

        internal static void Flush(string why)
        {
            if (book == null || !book.Dirty || string.IsNullOrEmpty(book.Map) || BotTraversalPlugin.DataRoot == null) return;
            LandingBook b = book;
            string map = b.Map;
            int entries = b.Entries.Count, notes = b.Notes;
            string json;
            try { json = b.ToJson(); }
            catch (Exception ex)
            {
                WriteErrors++;
                V2Log.Event("v2.landings", null, new { map, action = "writeFailed", why, error = ex.GetType().Name + ": " + ex.Message });
                return;
            }
            b.Dirty = false;
            StoreWriter.Write(PathFor(map), json, why, (ok, error, ms, background) =>
            {
                if (ok) { Writes++; V2Log.Event("v2.landings", null, new { map, action = "written", why, entries, notes, background, ms = Math.Round(ms, 2) }); }
                else
                {
                    WriteErrors++;
                    if (ReferenceEquals(b, book)) b.Dirty = true;
                    V2Log.Event("v2.landings", null, new { map, action = "writeFailed", why, error, background });
                }
            });
        }

        /// <summary>
        /// EdgeValidator.Validate, then - for a record refused for an end off the NavMesh - again from the consistent spot
        /// bodies began or ended it on (on the NavMesh); those ends are kept only when the record is then publishable.
        /// </summary>
        internal static void Validate(TraversalEdge e)
        {
            EdgeValidator.Validate(e);
            if (book == null || e == null || string.IsNullOrEmpty(e.Key) || e.Legs != null || e.Chain != null) return;
            if (e.Reason != "entryOffNavMesh" && e.Reason != "exitOffNavMesh") return;
            Considered++;
            V3 entry0 = e.Entry, exit0 = e.Exit;
            string reason0 = e.Reason;
            bool entryMoved = false, exitMoved = false;
            int startAgree = 0, landAgree = 0;
            if (!OnNavMesh(entry0) && book.Start(e.Key, out V3 s, out startAgree) && OnNavMesh(s)) { e.Entry = s; entryMoved = true; }
            if (!OnNavMesh(exit0) && book.Landing(e.Key, out V3 l, out landAgree) && OnNavMesh(l)) { e.Exit = l; exitMoved = true; }
            if (!entryMoved && !exitMoved) return;
            EdgeValidator.Validate(e);
            string after = e.Reason;
            AfterMove.TryGetValue(after ?? "?", out int n); AfterMove[after ?? "?"] = n + 1;
            bool kept = e.Publishable;
            if (kept)
            {
                Moved++;
                if (entryMoved) MovedEntries++;
                if (exitMoved) MovedExits++;
            }
            else
            {
                MovedKeptOff++;
                e.Entry = entry0; e.Exit = exit0;
                EdgeValidator.Validate(e);
            }
            if (MovedEvents++ < MaxMovedEvents)
                V2Log.Event("v2.landing", null, new
                {
                    id = e.Id, kind = e.Kind.ToString(), key = Short(e.Key), was = reason0, after, kept,
                    entry = entryMoved ? new { from = P(entry0), to = P(e.Entry), agreeing = startAgree } : null,
                    exit = exitMoved ? new { from = P(exit0), to = P(kept ? e.Exit : default(V3)), agreeing = landAgree } : null
                });
        }

        /// <summary>The records the player demonstrated and bots crossed that are not published after publishing, with why.</summary>
        internal static void ReportUnpublished(string map, List<TraversalEdge> edges, Func<int, bool> published)
        {
            if (edges == null) return;
            var rows = new List<TraversalEdge>();
            var reasons = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (TraversalEdge e in edges)
            {
                if (e == null || e.Legs != null || e.Chain != null || LegChainPolicy.IsGapLeg(e.Id) || e.DuplicateOf >= 0) continue;
                if (!e.PlayerValidated || Crossings(e) <= 0 || published(e.Id)) continue;
                if (e.Reason == "chainLeg") continue;   // crossed as a leg of a published chain
                rows.Add(e);
                reasons.TryGetValue(e.Reason ?? "?", out int n); reasons[e.Reason ?? "?"] = n + 1;
            }
            rows.Sort((a, b) => Crossings(b).CompareTo(Crossings(a)));
            var list = new List<object>(Math.Min(rows.Count, MaxListed));
            for (int i = 0; i < rows.Count && i < MaxListed; i++)
            {
                TraversalEdge e = rows[i];
                bool land = book != null && book.Landing(e.Key, out V3 ls, out int la);
                bool start = book != null && book.Start(e.Key, out V3 ss, out int sa);
                list.Add(new
                {
                    id = e.Id, kind = e.Kind.ToString(), key = Short(e.Key), reason = e.Reason, detail = e.ReasonDetail, crossed = Crossings(e),
                    landing = land, start
                });
            }
            V2Log.Event("v2.unpublishedCrossed", null, new { map, count = rows.Count, reasons, records = list });
        }

        /// <summary>How often bots crossed the record (Core v2's crossings of any release).</summary>
        internal static int Crossings(TraversalEdge e)
            => e == null ? 0 : Math.Max(0, e.CoreV2Proofs) + (e.HasV2 ? Math.Max(0, e.V2.Crossed) : 0) + Math.Max(0, e.PriorCrossed);

        internal static object Summary() => new
        {
            noted = Noted, ignored = Ignored, writes = Writes, writeErrors = WriteErrors, entries = book?.Entries.Count ?? 0,
            considered = Considered, moved = Moved, movedEntries = MovedEntries, movedExits = MovedExits, movedNotKept = MovedKeptOff, afterMove = AfterMove
        };

        private static bool OnNavMesh(V3 p)
        {
            if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z)) return false;
            try
            {
                Vector3 v = new Vector3(p.X, p.Y, p.Z);
                return NavMesh.SamplePosition(v, out NavMeshHit hit, EndpointSample, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - v.y) <= MaxStepY;
            }
            catch { return false; }
        }

        private static object P(V3 v) => float.IsNaN(v.X) ? null : new[] { Math.Round(v.X, 2), Math.Round(v.Y, 2), Math.Round(v.Z, 2) };

        private static string Short(string key) => string.IsNullOrEmpty(key) ? key : key.Length <= 8 ? key : key.Substring(0, 8);
    }
}
