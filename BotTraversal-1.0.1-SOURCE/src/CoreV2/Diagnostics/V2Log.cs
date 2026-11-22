#nullable disable
using BepInEx.Logging;
using EFT;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC177 (retirement plan, item 1): Core v2's own output. The BepInEx log source is Core v2's own field; the plugin
    /// hands it the same source it hands the legacy core's Logger, so the lines land where they always did.
    /// The raid's JSONL file is one file per raid and both cores write into it, so Core v2's events still go to that one
    /// session writer. This class is the only place in Core v2 that reaches it: the session itself (its start, its end
    /// and its file) moves with the raid start and end in RC178 (item 10), and only these two bodies change then.
    /// Event types, payloads and log lines are unchanged.
    /// </summary>
    internal static class V2Log
    {
        /// <summary>The BepInEx log source (set by the plugin at start).</summary>
        internal static ManualLogSource Instance;

        internal static void Info(object value) => Instance?.LogInfo(value);
        internal static void Warning(object value) => Instance?.LogWarning(value);
        internal static void Error(object value) => Instance?.LogError(value);

        /// <summary>The raid's JSONL file is open (diagnostics on, a raid running).</summary>
        internal static bool EventsActive => Runtime.DiagnosticsV2WriterActive;

        /// <summary>One JSONL event of the raid's diagnostics file.</summary>
        internal static void Event(string eventType, BotOwner bot, object payload) => Runtime.WriteDiagnosticsV2Event(eventType, bot, payload);
    }
}
