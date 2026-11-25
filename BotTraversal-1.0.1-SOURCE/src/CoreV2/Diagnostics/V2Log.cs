#nullable disable
using BepInEx.Logging;
using EFT;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC177 (retirement plan, item 1): Core v2's own output. The BepInEx log source is Core v2's own field; the plugin
    /// hands it the same source it hands the legacy core's Logger, so the lines land where they always did.
    /// The raid's JSONL file is one file per raid. RC178 (item 10) left the session itself (its start, its end, its file and
    /// writer thread) in the legacy runtime while both cores wrote into it; RC191 (item 13 D) moved it to Core v2's own
    /// <see cref="RaidLog"/> with the legacy core's removal, and only these two bodies changed.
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
        internal static bool EventsActive => RaidLog.Active;   // RC191 (item 13 D)

        /// <summary>One JSONL event of the raid's diagnostics file.</summary>
        internal static void Event(string eventType, BotOwner bot, object payload) => RaidLog.Write(eventType, bot, payload);
    }
}
