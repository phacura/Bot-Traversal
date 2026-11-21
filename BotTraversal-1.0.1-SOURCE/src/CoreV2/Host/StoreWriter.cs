#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC173z1 rule 1: when Core v2's own files (Data/CoreV2: outcomes, candidates, the learning audit report) are written.
    /// Raid 20261121-174655 (RC173z): every 30 s interval write took a 10 - 15 ms frame (candidates 68 KB: 1034.9, 1065.0,
    /// 1145.1, 1175.2, 1210.2, 1240.3, 1270.3, 1320.4 s; the ledger 9 ms). In play a file is written on a worker thread,
    /// the content made on the main thread first; when the raid ends (shutdown) on the caller's thread, so the file is
    /// whole before the next raid reads it. Data/Learning is never written.
    /// </summary>
    internal static class StoreWritePolicy
    {
        internal const string ShutdownPrefix = "shutdown";

        /// <summary>In play: on the worker. A raid that ends (or no worker) writes on the caller's thread.</summary>
        internal static bool InBackground(string why, bool workerAvailable) =>
            workerAvailable && !(why ?? string.Empty).StartsWith(ShutdownPrefix, StringComparison.Ordinal);

        /// <summary>A queued write older than the file's last written content is dropped (never an older file over a newer one).</summary>
        internal static bool Stale(long jobSeq, long writtenSeq) => jobSeq <= writtenSeq;
    }

    /// <summary>
    /// RC173z1 rule 1: one writer for Core v2's own files. Atomic (temporary file, then replace). A queued write of the
    /// same file is replaced by the newer content; the result reaches the store's callback on the main thread
    /// (<see cref="Drain"/>), never on the worker, so diagnostics and the store's own state stay on Unity's thread.
    /// </summary>
    internal static class StoreWriter
    {
        /// <summary>The result of one write: ok, the error when not, and the milliseconds the file took.</summary>
        internal delegate void Completed(bool ok, string error, double ms, bool background);

        private sealed class Job
        {
            internal string Path, Content, Why;
            internal long Seq;
            internal Completed Done;
            internal bool Ok;
            internal string Error;
            internal double Ms;
            internal bool Background;
        }

        private static readonly object fileGate = new object();     // one file write at a time (worker or caller)
        private static readonly object queueGate = new object();
        private static readonly Dictionary<string, Job> queued = new Dictionary<string, Job>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, long> written = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<Job> finished = new Queue<Job>();
        private static long seq;
        private static bool workerRunning;

        /// <summary>Set false to write everything on the caller's thread (tests, a runtime without a thread pool).</summary>
        internal static bool WorkerAvailable = true;

        internal static int Background, Foreground, Replaced, Dropped, Failed;
        internal static double MaxWorkerMs, MaxCallerMs;

        internal static void ResetRaid()
        {
            Background = Foreground = Replaced = Dropped = Failed = 0;
            MaxWorkerMs = MaxCallerMs = 0.0;
        }

        /// <summary>Write <paramref name="content"/> to <paramref name="path"/>; <paramref name="done"/> runs on the main thread.</summary>
        internal static void Write(string path, string content, string why, Completed done)
        {
            if (string.IsNullOrEmpty(path)) return;
            var job = new Job { Path = path, Content = content ?? string.Empty, Why = why, Done = done };
            if (StoreWritePolicy.InBackground(why, WorkerAvailable))
            {
                bool start = false;
                lock (queueGate)
                {
                    job.Seq = ++seq;
                    job.Background = true;
                    if (queued.ContainsKey(path)) Replaced++;
                    queued[path] = job;   // the newer content replaces a queued one not yet begun
                    if (!workerRunning) { workerRunning = true; start = true; }
                    Background++;
                }
                if (start && !StartWorker())
                {
                    lock (queueGate) workerRunning = false;
                    RunQueuedHere();
                }
                return;
            }
            lock (queueGate)
            {
                job.Seq = ++seq;
                if (queued.TryGetValue(path, out Job q)) { queued.Remove(path); Replaced++; Report(q, false, "replaced", 0.0); }
                Foreground++;
            }
            WriteNow(job);
            if (job.Ms > MaxCallerMs) MaxCallerMs = job.Ms;
            Deliver(job);
            Drain();
        }

        /// <summary>The finished writes' callbacks, on the main thread (CoreV2Host.Tick, and after a raid-end write).</summary>
        internal static void Drain()
        {
            while (true)
            {
                Job j;
                lock (queueGate)
                {
                    if (finished.Count == 0) return;
                    j = finished.Dequeue();
                }
                Deliver(j);
            }
        }

        /// <summary>Wait for the worker to finish what is queued (tests; the raid end writes on its own thread anyway).</summary>
        internal static bool WaitIdle(int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                lock (queueGate) if (!workerRunning && queued.Count == 0) return true;
                Thread.Sleep(2);
            }
            return false;
        }

        private static bool StartWorker()
        {
            try { return ThreadPool.QueueUserWorkItem(_ => RunQueuedHere()); }
            catch { return false; }
        }

        private static void RunQueuedHere()
        {
            while (true)
            {
                Job job = null;
                lock (queueGate)
                {
                    foreach (KeyValuePair<string, Job> kv in queued) { job = kv.Value; break; }
                    if (job == null) { workerRunning = false; return; }
                    queued.Remove(job.Path);
                }
                WriteNow(job);
                lock (queueGate)
                {
                    if (job.Ms > MaxWorkerMs) MaxWorkerMs = job.Ms;
                    finished.Enqueue(job);
                }
            }
        }

        private static void WriteNow(Job job)
        {
            var sw = Stopwatch.StartNew();
            lock (fileGate)
            {
                long last;
                lock (queueGate) written.TryGetValue(job.Path, out last);
                if (StoreWritePolicy.Stale(job.Seq, last)) { job.Ok = false; job.Error = "stale"; job.Ms = 0.0; return; }
                string tmp = job.Path + ".tmp";
                try
                {
                    string dir = System.IO.Path.GetDirectoryName(job.Path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(tmp, job.Content);
                    if (File.Exists(job.Path)) File.Replace(tmp, job.Path, null);
                    else File.Move(tmp, job.Path);
                    job.Ok = true;
                    lock (queueGate) written[job.Path] = job.Seq;
                }
                catch (Exception ex)
                {
                    job.Ok = false;
                    job.Error = ex.GetType().Name + ": " + ex.Message;
                }
            }
            job.Ms = sw.Elapsed.TotalMilliseconds;
        }

        private static void Report(Job job, bool ok, string error, double ms)
        {
            job.Ok = ok; job.Error = error; job.Ms = ms;
            finished.Enqueue(job);
        }

        private static void Deliver(Job job)
        {
            if (job.Error == "stale" || job.Error == "replaced") { Dropped++; return; }   // a newer content of the file was written
            if (!job.Ok) Failed++;
            try { job.Done?.Invoke(job.Ok, job.Error, job.Ms, job.Background); } catch { }
        }

        internal static object Summary() => new
        {
            background = Background, foreground = Foreground, replaced = Replaced, dropped = Dropped, failed = Failed,
            maxWorkerMs = Math.Round(MaxWorkerMs, 2), maxCallerMs = Math.Round(MaxCallerMs, 2)
        };
    }
}
