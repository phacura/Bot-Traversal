#nullable disable
using System;
using System.IO;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC170e: the file of Core v2's own outcome ledger, Data/CoreV2/{map}.v2outcomes.json (never under Data/Learning,
    /// which stays read only). Loaded at raid start, noted by the agent at each crossing result, written atomically
    /// (temporary file, then replace) at most every <see cref="FlushSeconds"/> and when the raid ends.
    /// </summary>
    internal static class OutcomeLedgerStore
    {
        internal const float FlushSeconds = 30f;
        internal const string Folder = "CoreV2";
        internal const string Suffix = ".v2outcomes.json";

        private static OutcomeLedger ledger;
        private static float nextFlushAt;
        internal static int Writes, WriteErrors, Noted, Ignored;

        internal static string Release => DiagnosticsSession.ReleaseMarker;

        internal static string PathFor(string map) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, Folder, map + Suffix);

        /// <summary>Load the map's ledger (an empty one when there is no file or it cannot be read).</summary>
        internal static OutcomeLedger Load(string map)
        {
            Writes = WriteErrors = Noted = Ignored = 0;
            nextFlushAt = 0f;
            ledger = new OutcomeLedger { Map = map };
            if (string.IsNullOrEmpty(map)) return ledger;
            string path = PathFor(map);
            try
            {
                if (File.Exists(path)) ledger = OutcomeLedger.Parse(File.ReadAllText(path), map);
            }
            catch (Exception ex)
            {
                Runtime.WriteDiagnosticsV2Event("v2.ledger", null, new { map, action = "readFailed", error = ex.GetType().Name + ": " + ex.Message });
                ledger = new OutcomeLedger { Map = map };
            }
            return ledger;
        }

        /// <summary>One finished crossing (the agent's v2.agent.result); forced test failures never come here.</summary>
        internal static void Note(string key, string kind, string outcome)
        {
            if (ledger != null && ledger.Note(key, kind, Release, outcome)) Noted++;
            else Ignored++;
        }

        internal static void Tick(float now)
        {
            if (ledger == null || !ledger.Dirty || now < nextFlushAt) return;
            nextFlushAt = now + FlushSeconds;
            Flush("interval");
        }

        /// <summary>Write the ledger if it changed: temporary file first, then replace the old one.</summary>
        internal static void Flush(string why)
        {
            if (ledger == null || !ledger.Dirty || string.IsNullOrEmpty(ledger.Map) || BotTraversalPlugin.DataRoot == null) return;
            string path = PathFor(ledger.Map);
            string tmp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tmp, ledger.ToJson());
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                ledger.Dirty = false;
                Writes++;
                Runtime.WriteDiagnosticsV2Event("v2.ledger", null, new { map = ledger.Map, action = "written", why, entries = ledger.Entries.Count, notes = ledger.Notes, release = Release });
            }
            catch (Exception ex)
            {
                WriteErrors++;
                Runtime.WriteDiagnosticsV2Event("v2.ledger", null, new { map = ledger.Map, action = "writeFailed", why, error = ex.GetType().Name + ": " + ex.Message });
            }
        }

        internal static object Summary() => new { noted = Noted, ignored = Ignored, writes = Writes, writeErrors = WriteErrors, entries = ledger?.Entries.Count ?? 0 };
    }
}
