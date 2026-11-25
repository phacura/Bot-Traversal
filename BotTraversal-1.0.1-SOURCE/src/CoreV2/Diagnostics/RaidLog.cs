#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using EFT;
using Newtonsoft.Json;
using UnityEngine;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC191 (docs/CoreV2-LegacyRetirement_zh-TW.md item 13 D and the rest of item 10): the raid and its JSONL file are Core
    /// v2's own. Until RC190 the legacy runtime opened the file at its raid start, wrote it on its background thread and closed
    /// it at its raid end; Core v2 wrote into that session through <see cref="V2Log"/>. The legacy core no longer runs, so the
    /// session moved here as it was: the same folder (Data/Logs), the same file name ({time}-{map}-g{generation}.jsonl, the
    /// generation counted the same way), the same envelope (schema, sessionId, sequence, utc, raidTime, frame, locationId,
    /// raidGeneration, eventType, bot, payload), the same detail filter, the same queue limits and droppable events, the same
    /// 48 MB parts, the same diagnosticStart / diagnosticStop events and the F12 "03 Debug Log" switch read every frame.
    /// Nothing here moves a bot or writes anything but the log.
    /// </summary>
    internal static class RaidLog
    {
        internal const float SnapshotInterval = 1.0f;          // the legacy DiagnosticSnapshotInterval (followerSnapshot)
        internal const int FlushBatch = 256;
        internal const int FlushMilliseconds = 1500;
        internal const int QueueHighWaterMark = 3072;
        internal const int QueueHardLimit = 4096;
        internal const long MaxFileBytes = 48L * 1024L * 1024L;

        private sealed class BotEnvelope
        {
            public string profileId;
            public string nickname;
            public string role;
        }

        private sealed class Envelope
        {
            public int schema;
            public string sessionId;
            public int sequence;
            public string utc;
            public float raidTime;
            public int frame;
            public string locationId;
            public int raidGeneration;
            public string eventType;
            public BotEnvelope bot;
            public object payload;
        }

        private static readonly object WriterSync = new object();
        private static readonly object QueueSync = new object();
        private static readonly Queue<Envelope> WriteQueue = new Queue<Envelope>();
        private static readonly AutoResetEvent WriterSignal = new AutoResetEvent(false);

        private static bool raidActive;
        private static string locationId = "unknown";
        private static int raidGeneration;
        private static bool enabled;
        private static StreamWriter writer;
        private static string sessionId;
        private static string currentFilePath;
        private static int eventSequence;
        private static int filePart = 1;
        private static Thread writerThread;
        private static volatile bool stopRequested;
        private static string writerFailure;
        private static int droppedPeriodicEvents;

        /// <summary>A raid of Bot Traversal's is running (between <see cref="StartRaid"/> and <see cref="EndRaid"/>).</summary>
        internal static bool RaidActive => raidActive;
        /// <summary>The raid's JSONL file is open (F12 "03 Debug Log" on, a raid running).</summary>
        internal static bool Active => enabled && writer != null;
        internal static string LocationId => locationId;
        internal static int RaidGeneration => raidGeneration;
        internal static string SessionId => sessionId;
        internal static string CurrentFilePath => currentFilePath;

        private static bool DebugLogOn => BotTraversalPlugin.DebugLogEnabled?.Value == true;

        /// <summary>A new raid on <paramref name="map"/>: the previous one ends ("newRaid"), the file opens when F12 03 is on.</summary>
        internal static void StartRaid(string map)
        {
            EndRaid("newRaid");
            raidGeneration++;
            raidActive = true;
            locationId = string.IsNullOrWhiteSpace(map) ? "unknown" : map;
            eventSequence = 0;
            if (DebugLogOn && !TryOpen("raidAuto", out string error))
                V2Log.Error("[BT] automatic traversal diagnostics could not start: " + error);
            V2Log.Info($"[BT] raid generation {raidGeneration} started at {locationId}");
        }

        /// <summary>The raid ends: the file closes (the last summaries first). The generation counts every end, as before.</summary>
        internal static void EndRaid(string reason)
        {
            Close(reason ?? "raidEnd");
            raidActive = false;
            locationId = "unknown";
            raidGeneration++;
        }

        /// <summary>Every frame: F12 "03 Debug Log" turned off closes the file, turned on during a raid opens one.</summary>
        internal static void Tick()
        {
            if (!DebugLogOn && enabled) Close("disabledByBotTraversalF12");
            else if (DebugLogOn && raidActive && !enabled) TryOpen("enabledByBotTraversalF12", out _);
        }

        internal static void Shutdown() => EndRaid("pluginShutdown");

        private static bool TryOpen(string reason, out string error)
        {
            error = string.Empty;
            if (!DebugLogOn) { error = "Disabled by BotTraversal F12 Debug Log toggle."; return false; }
            if (enabled && writer != null) return true;
            if (writer != null) { StopWriterThread(); DisposeWriter(); }
            try
            {
                string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BepInEx", "plugins", "BotTraversal", "Data", "Logs");
                Directory.CreateDirectory(root);
                string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                sessionId = $"{timestamp}-{SafeFileName(locationId)}-g{raidGeneration}";
                currentFilePath = Path.Combine(root, sessionId + ".jsonl");
                filePart = 1;
                writer = new StreamWriter(currentFilePath, false, new UTF8Encoding(false)) { AutoFlush = false };
                writerFailure = null;
                stopRequested = false;
                droppedPeriodicEvents = 0;
                lock (QueueSync) WriteQueue.Clear();
                StartWriterThread();
                enabled = true;
                eventSequence = 0;
                Write("diagnosticStart", null, new { reason, sessionId, locationId, raidGeneration, snapshotInterval = SnapshotInterval });
                DiagnosticsSession.OnDiagnosticsStarted();
                V2Log.Info($"[BT] diagnostics started: {currentFilePath}");
                return true;
            }
            catch (Exception ex)
            {
                enabled = false;
                DisposeWriter();
                error = ex.GetType().Name + ": " + ex.Message;
                V2Log.Error("[BT] could not open traversal diagnostics: " + error);
                return false;
            }
        }

        private static void Close(string reason)
        {
            if (writer != null && enabled)
            {
                try
                {
                    MotionTelemetry.FlushAll("diagnosticStop:" + (reason ?? "unknown"));
                    DiagnosticsSession.OnDiagnosticsStopping(reason);   // RC174b: the last v2.agent.summary
                    Write("diagnosticStop", null, new { reason = reason ?? "unknown", droppedPeriodicEvents });
                }
                catch
                {
                    // Best effort during shutdown.
                }
            }
            enabled = false;
            StopWriterThread();
            DisposeWriter();
            sessionId = null;
            currentFilePath = null;
            eventSequence = 0;
        }

        /// <summary>One event of the raid's JSONL file (dropped when the file is closed or the detail level leaves it out).</summary>
        internal static void Write(string eventType, BotOwner bot, object payload)
        {
            if (!enabled || writer == null) return;
            if (!DiagnosticLevels.Allows(eventType)) return;
            try
            {
                int sequence;
                lock (WriterSync) sequence = ++eventSequence;
                var envelope = new Envelope
                {
                    schema = 1,
                    sessionId = sessionId,
                    sequence = sequence,
                    utc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    raidTime = Time.time,
                    frame = Time.frameCount,
                    locationId = locationId,
                    raidGeneration = raidGeneration,
                    eventType = eventType,
                    bot = bot == null ? null : new BotEnvelope
                    {
                        profileId = bot.ProfileId,
                        nickname = bot.Profile?.Nickname,
                        role = bot.Profile?.Info?.Settings?.Role.ToString()
                    },
                    payload = payload
                };
                lock (QueueSync)
                {
                    bool droppable = RaidLogPolicy.Droppable(eventType);
                    switch (RaidLogPolicy.Admit(WriteQueue.Count, droppable))
                    {
                        case RaidLogPolicy.Admission.Drop:
                            droppedPeriodicEvents++;
                            return;
                        case RaidLogPolicy.Admission.DropOldest:
                            // keep the new state / failure event by sacrificing the oldest queued one (writer back-pressure only)
                            if (WriteQueue.Count > 0) { WriteQueue.Dequeue(); droppedPeriodicEvents++; }
                            break;
                    }
                    WriteQueue.Enqueue(envelope);
                }
                WriterSignal.Set();
            }
            catch (Exception ex)
            {
                DisableAfterFailure("JSONL enqueue failed", ex);
            }
        }

        private static void DisableAfterFailure(string reason, Exception ex)
        {
            enabled = false;
            writerFailure = (reason ?? "diagnostics failed") + ": " + ex.Message;
            stopRequested = true;
            WriterSignal.Set();
            V2Log.Error("[BT] " + writerFailure);
        }

        private static void StartWriterThread()
        {
            if (writerThread != null && writerThread.IsAlive) return;
            writerThread = new Thread(WriterLoop) { IsBackground = true, Name = "PIT Traversal Diagnostics" };
            writerThread.Start();
        }

        private static void StopWriterThread()
        {
            stopRequested = true;
            WriterSignal.Set();
            Thread thread = writerThread;
            if (thread != null && thread.IsAlive && !ReferenceEquals(Thread.CurrentThread, thread))
            {
                try { thread.Join(2000); } catch { }
            }
            writerThread = null;
        }

        private static void WriterLoop()
        {
            int writesSinceFlush = 0;
            DateTime nextFlushUtc = DateTime.UtcNow.AddMilliseconds(FlushMilliseconds);
            try
            {
                while (true)
                {
                    Envelope envelope = null;
                    lock (QueueSync)
                    {
                        if (WriteQueue.Count > 0) envelope = WriteQueue.Dequeue();
                        else if (stopRequested) break;
                    }
                    if (envelope == null) WriterSignal.WaitOne(100);
                    else
                    {
                        writer?.WriteLine(JsonConvert.SerializeObject(envelope, Formatting.None));
                        writesSinceFlush++;
                    }
                    if (writer != null && (writesSinceFlush >= FlushBatch || DateTime.UtcNow >= nextFlushUtc))
                    {
                        writer.Flush();
                        writesSinceFlush = 0;
                        nextFlushUtc = DateTime.UtcNow.AddMilliseconds(FlushMilliseconds);
                        RotateIfNeeded();
                    }
                }
                while (true)
                {
                    Envelope envelope;
                    lock (QueueSync)
                    {
                        if (WriteQueue.Count == 0) break;
                        envelope = WriteQueue.Dequeue();
                    }
                    writer?.WriteLine(JsonConvert.SerializeObject(envelope, Formatting.None));
                }
                writer?.Flush();
            }
            catch (Exception ex)
            {
                writerFailure = ex.GetType().Name + ": " + ex.Message;
                enabled = false;
                V2Log.Error("[BT] Traversal diagnostic background writer failed: " + writerFailure);
            }
        }

        // RC159: size-bounded JSONL parts. Writer thread only (no UnityEngine.Time); the marker is a plain line.
        private static void RotateIfNeeded()
        {
            try
            {
                StreamWriter current = writer;
                string path = currentFilePath;
                if (current == null || string.IsNullOrEmpty(path) || current.BaseStream.Length < MaxFileBytes) return;
                string directory = Path.GetDirectoryName(path) ?? string.Empty;
                string baseName = sessionId ?? Path.GetFileNameWithoutExtension(path);
                filePart++;
                string next = Path.Combine(directory, baseName + "-part" + filePart + ".jsonl");
                var nextWriter = new StreamWriter(next, false, new UTF8Encoding(false)) { AutoFlush = false };
                nextWriter.WriteLine("{\"schema\":1,\"sessionId\":\"" + baseName + "\",\"eventType\":\"diagnosticFileContinued\",\"payload\":{\"part\":" +
                                     filePart + ",\"previousFile\":\"" + Path.GetFileName(path) + "\"}}");
                current.WriteLine("{\"schema\":1,\"sessionId\":\"" + baseName + "\",\"eventType\":\"diagnosticFileRotated\",\"payload\":{\"nextFile\":\"" +
                                  Path.GetFileName(next) + "\"}}");
                current.Flush();
                writer = nextWriter;
                currentFilePath = next;
                current.Dispose();
            }
            catch
            {
                // Keep writing to the current file if rotation fails.
            }
        }

        private static void DisposeWriter()
        {
            try { writer?.Flush(); writer?.Dispose(); }
            catch { }
            finally { writer = null; }
        }

        private static string SafeFileName(string value)
        {
            string candidate = string.IsNullOrWhiteSpace(value) ? "unknown" : value;
            foreach (char invalid in Path.GetInvalidFileNameChars()) candidate = candidate.Replace(invalid, '_');
            return candidate;
        }
    }

    /// <summary>RC191: the raid log's queue rules (pure, offline-tested; the legacy writer's numbers).</summary>
    internal static class RaidLogPolicy
    {
        internal enum Admission { Enqueue, Drop, DropOldest }

        /// <summary>The periodic events the writer may drop under back-pressure (the legacy list, unchanged).</summary>
        internal static bool Droppable(string eventType)
        {
            switch (eventType ?? string.Empty)
            {
                case "playerBreadcrumb":
                case "followerSnapshot":
                case "walkThroughProgress":
                case "walkThroughMoverCornerIgnoredAsStale":
                case "followTraversalCommitReused":
                case "traversalApproachPathRejected":
                case "exitAuthorityCommitProgress":
                case "traversalVerifyProgress":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>At the hard limit a droppable event is dropped, any other replaces the oldest; past the high-water mark a droppable one is dropped.</summary>
        internal static Admission Admit(int queued, bool droppable)
        {
            if (queued >= RaidLog.QueueHardLimit) return droppable ? Admission.Drop : Admission.DropOldest;
            if (queued >= RaidLog.QueueHighWaterMark && droppable) return Admission.Drop;
            return Admission.Enqueue;
        }
    }
}
