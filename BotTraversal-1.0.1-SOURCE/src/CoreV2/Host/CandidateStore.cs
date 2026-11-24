#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using EFT;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC172c: the file of Core v2's own learning store, Data/CoreV2/{map}.candidates.json (never under Data/Learning,
    /// which stays read only; <see cref="CandidateBook"/> holds the rules). Loaded at raid start before the import merges
    /// it, noted when an agent finishes a temporary trail edge, written atomically (temporary file, then replace) at most
    /// every <see cref="FlushSeconds"/> and when the raid ends. If it cannot be read, nothing is merged and nothing is
    /// written over it this raid.
    /// </summary>
    internal static class CandidateStore
    {
        internal const float FlushSeconds = 30f;
        internal const string Folder = "CoreV2";
        internal const string Suffix = ".candidates.json";
        internal const int MaxNoteEvents = 80;

        private static CandidateBook book;
        private static bool readFailed;
        private static float nextFlushAt;
        internal static int Writes, WriteErrors, Created, Counted, Ignored, NoteEvents;
        internal static int Demonstrations;   // RC182: the player's demonstrations noted (LiveDemonstrations)
        internal static int PlaceKeys;   // RC172c2
        internal static CandidateBook.MergeResult LastMerge;

        internal static string Release => DiagnosticsSession.ReleaseMarker;

        internal static string PathFor(string map) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, Folder, map + Suffix);

        internal static int Count => book?.Items.Count ?? 0;

        /// <summary>Load the map's store (an empty one when there is no file; none at all when it cannot be read).</summary>
        internal static CandidateBook Load(string map)
        {
            Writes = WriteErrors = Created = Counted = Ignored = NoteEvents = 0;
            Demonstrations = 0;   // RC182
            PlaceKeys = 0;   // RC172c2
            LastMerge = default(CandidateBook.MergeResult);
            nextFlushAt = 0f;
            readFailed = false;
            book = new CandidateBook { Map = map };
            if (string.IsNullOrEmpty(map) || BotTraversalPlugin.DataRoot == null) return book;
            string path = PathFor(map);
            try
            {
                if (File.Exists(path)) book = CandidateBook.Parse(File.ReadAllText(path), map);
            }
            catch (Exception ex)
            {
                readFailed = true;
                V2Log.Event("v2.candidates", null, new { map, action = "readFailed", error = ex.GetType().Name + ": " + ex.Message, merged = false });
                book = new CandidateBook { Map = map };
            }
            return book;
        }

        /// <summary>The candidates onto the imported edges (CandidateBook.Merge), logged.</summary>
        internal static void Merge(string map, List<TraversalEdge> edges)
        {
            if (book == null || readFailed) return;
            LastMerge = book.Merge(edges);
            V2Log.Event("v2.candidates", null, new
            {
                map, action = "merged", candidates = book.Items.Count, read = LastMerge.Read, matchedKey = LastMerge.MatchedKey,
                matchedPlace = LastMerge.MatchedPlace, imported = LastMerge.Imported, refused = LastMerge.Refused,
                file = Path.GetFileName(PathFor(map)), learningFilesWritten = false
            });
        }

        /// <summary>One finished crossing of a temporary trail edge (never a test-forced failure).</summary>
        internal static void Note(BotOwner bot, Dictionary<string, object> link, TraversalEdge edge, string outcome)
        {
            if (book == null || readFailed || edge == null) { Ignored++; return; }
            string result = book.Note(link, edge.Class, edge.Entry, edge.Exit, outcome, Release);
            if (result == "created") Created++;
            else if (result == "created:placeKey") { Created++; PlaceKeys++; }   // RC172c2
            else if (result == "counted") Counted++;
            else Ignored++;
            CandidateBook.Candidate c = book.Find(link != null ? MiniJson.Str(link, "ExperienceKey") : null) ?? book.FindPlace(edge.Class, edge.Entry, edge.Exit);
            if (NoteEvents++ < MaxNoteEvents)
                V2Log.Event("v2.candidate", bot, new
                {
                    edgeId = edge.Id, kind = edge.Kind.ToString(), outcome, result, key = Short(c?.Key),
                    crossed = c?.Crossed ?? 0, failed = c?.Failed ?? 0, publishAt = PublishPolicy.MinNativeSuccesses(edge.Class)
                });
        }

        /// <summary>
        /// RC182 (item 12): one of the player's demonstrations, kept in Core v2's own store (Data/CoreV2) as a candidate
        /// with no proof; the next raid imports it from here without the legacy learning file. The result of CandidateBook.Note.
        /// </summary>
        internal static string NoteDemonstration(Dictionary<string, object> link, TraversalEdge edge)
        {
            if (book == null || readFailed || edge == null) { Ignored++; return "ignored:noStore"; }
            string result = book.Note(link, edge.Class, edge.Entry, edge.Exit, CandidateBook.Demonstration, Release);
            if (result == "created" || result == "created:placeKey") { Created++; Demonstrations++; }
            else if (result == "counted") { Counted++; Demonstrations++; }
            else Ignored++;
            return result;
        }

        internal static void Tick(float now)
        {
            if (book == null || !book.Dirty || now < nextFlushAt) return;
            nextFlushAt = now + FlushSeconds;
            Flush("interval");
        }

        /// <summary>Write the store if it changed: temporary file first, then replace the old one.</summary>
        internal static void Flush(string why)
        {
            if (book == null || readFailed || !book.Dirty || string.IsNullOrEmpty(book.Map) || BotTraversalPlugin.DataRoot == null) return;
            CandidateBook b = book;
            string map = b.Map;
            int candidates = b.Items.Count, notes = b.Notes;
            string json;
            try { json = b.ToJson(); }
            catch (Exception ex)
            {
                WriteErrors++;
                V2Log.Event("v2.candidates", null, new { map, action = "writeFailed", why, error = ex.GetType().Name + ": " + ex.Message });
                return;
            }
            b.Dirty = false;   // RC173z1 rule 1: the content is made here; the file is written on the worker in play
            StoreWriter.Write(PathFor(map), json, why, (ok, error, ms, background) =>
            {
                if (ok)
                {
                    Writes++;
                    V2Log.Event("v2.candidates", null, new { map, action = "written", why, candidates, notes, release = Release, background, ms = Math.Round(ms, 2) });
                }
                else
                {
                    WriteErrors++;
                    if (ReferenceEquals(b, book)) b.Dirty = true;   // written again at the next interval
                    V2Log.Event("v2.candidates", null, new { map, action = "writeFailed", why, error, background });
                }
            });
        }

        private static string Short(string key) => key == null ? null : key.Length <= 8 || key.StartsWith("v2place:", StringComparison.Ordinal) ? key : key.Substring(0, 8);

        internal static object Summary() => new
        {
            candidates = Count, created = Created, counted = Counted, ignored = Ignored, writes = Writes, writeErrors = WriteErrors,
            placeKeys = PlaceKeys,   // RC172c2
            demonstrations = Demonstrations,   // RC182
            merged = new { read = LastMerge.Read, matchedKey = LastMerge.MatchedKey, matchedPlace = LastMerge.MatchedPlace, imported = LastMerge.Imported, refused = LastMerge.Refused }
        };
    }
}
