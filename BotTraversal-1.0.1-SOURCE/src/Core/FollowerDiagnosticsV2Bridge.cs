#nullable disable
using EFT;
using UnityEngine;

namespace BotTraversal.Core
{
    // RC159 observation-only bridge. Exposes read-only views of existing runtime
    // state to BotTraversal.CoreV2.Diagnostics. Nothing here acquires ownership,
    // writes movement, mutates a mission/probe, or changes learning data.
    internal static partial class FollowerTraversalTestRuntime
    {
        internal static bool DiagnosticsV2WriterActive => diagnosticsEnabled && writer != null;
        internal static string DiagnosticsV2LocationId => locationId;
        internal static int DiagnosticsV2RaidGeneration => raidGeneration;
        internal static string DiagnosticsV2SessionId => sessionId;
        internal static string DiagnosticsV2CurrentFilePath => currentFilePath;

        internal static void WriteDiagnosticsV2Event(string eventType, BotOwner bot, object payload)
        {
            WriteEvent(eventType, bot, payload);
        }

        // RC159: size-bounded JSONL parts. Runs on the diagnostics writer thread only, so it must
        // not touch UnityEngine.Time; the rotation marker is written directly as a plain line.
        private const long DiagnosticsV2MaxFileBytes = 48L * 1024L * 1024L;
        private static int diagnosticsV2FilePart = 1;

        private static void RotateDiagnosticFileIfNeeded()
        {
            try
            {
                System.IO.StreamWriter current = writer;
                string path = currentFilePath;
                if (current == null || string.IsNullOrEmpty(path) || current.BaseStream.Length < DiagnosticsV2MaxFileBytes)
                    return;
                string directory = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
                string baseName = sessionId ?? System.IO.Path.GetFileNameWithoutExtension(path);
                diagnosticsV2FilePart++;
                string next = System.IO.Path.Combine(directory, baseName + "-part" + diagnosticsV2FilePart + ".jsonl");
                var nextWriter = new System.IO.StreamWriter(next, false, new System.Text.UTF8Encoding(false)) { AutoFlush = false };
                nextWriter.WriteLine("{\"schema\":1,\"sessionId\":\"" + baseName + "\",\"eventType\":\"diagnosticFileContinued\",\"payload\":{\"part\":" +
                                     diagnosticsV2FilePart + ",\"previousFile\":\"" + System.IO.Path.GetFileName(path) + "\"}}");
                current.WriteLine("{\"schema\":1,\"sessionId\":\"" + baseName + "\",\"eventType\":\"diagnosticFileRotated\",\"payload\":{\"nextFile\":\"" +
                                  System.IO.Path.GetFileName(next) + "\"}}");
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

        internal static void ResetDiagnosticsV2FilePart()
        {
            diagnosticsV2FilePart = 1;
        }

        internal readonly struct DiagnosticsV2ProbeView
        {
            internal readonly bool Active;
            internal readonly int AttemptId;
            internal readonly int EdgeId;
            internal readonly string Kind;
            internal readonly string Stage;
            internal readonly float StageAge;
            internal readonly float RequestedAt;

            internal DiagnosticsV2ProbeView(bool active, int attemptId, int edgeId, string kind,
                string stage, float stageAge, float requestedAt)
            {
                Active = active; AttemptId = attemptId; EdgeId = edgeId; Kind = kind;
                Stage = stage; StageAge = stageAge; RequestedAt = requestedAt;
            }
        }

        internal readonly struct DiagnosticsV2MissionView
        {
            internal readonly bool Active;
            internal readonly int MissionId;
            internal readonly int StepIndex;
            internal readonly int StepCount;
            internal readonly int EdgeId;
            internal readonly string Kind;
            internal readonly Vector3 Entry;
            internal readonly Vector3 Exit;
            internal readonly bool PortalWaiting;

            internal DiagnosticsV2MissionView(bool active, int missionId, int stepIndex, int stepCount,
                int edgeId, string kind, Vector3 entry, Vector3 exit, bool portalWaiting)
            {
                Active = active; MissionId = missionId; StepIndex = stepIndex; StepCount = stepCount;
                EdgeId = edgeId; Kind = kind; Entry = entry; Exit = exit; PortalWaiting = portalWaiting;
            }
        }

        internal static DiagnosticsV2ProbeView ReadDiagnosticsV2Probe(BotOwner bot)
        {
            try
            {
                if (bot == null || string.IsNullOrEmpty(bot.ProfileId) ||
                    !ActiveProbes.TryGetValue(bot.ProfileId, out ProbeRuntime probe) || probe == null)
                    return default;
                return new DiagnosticsV2ProbeView(true, probe.LearningV322AttemptId, probe.LearnedEdgeId,
                    probe.TraversalKind ?? probe.RequestedTraversalKind ?? string.Empty,
                    probe.Stage.ToString(), Mathf.Max(0f, Time.time - probe.StageStartedAt), probe.RequestedAt);
            }
            catch
            {
                return default;
            }
        }

        internal static DiagnosticsV2MissionView ReadDiagnosticsV2Mission(BotOwner bot)
        {
            try
            {
                if (bot == null || !TryGetActiveFollowerRouteMission(bot, out FollowerRouteMission mission) || mission == null)
                    return default;
                int index = mission.CurrentStepIndex;
                FollowerRouteMissionStep step = index >= 0 && index < mission.Steps.Count ? mission.Steps[index] : null;
                return new DiagnosticsV2MissionView(true, mission.MissionId, index, mission.Steps.Count,
                    step?.EdgeId ?? 0, step?.Kind ?? string.Empty,
                    step != null ? step.RawEntry : Vector3.zero, step != null ? step.RawExit : Vector3.zero,
                    mission.PortalQueueWaiting);
            }
            catch
            {
                return default;
            }
        }
    }
}
