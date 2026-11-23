using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Agent;

namespace BotTraversal.Core
{
    /// <summary>
    /// RC179 (docs/CoreV2-LegacyRetirement_zh-TW.md item 5): the legacy core's anti-pull-back answers (its probes, epochs and
    /// teleport grace) and its body-writer diagnostics, registered into Core v2's MoverPullBackGuard, which now owns the five
    /// BotMover patches (the former FollowerTraversalTest*Patch classes). Removed with the legacy core.
    /// </summary>
    internal sealed class LegacyPullBackSource : IPullBackSource
    {
        public bool SkipFixedUpdate(BotMover mover) => FollowerTraversalTestRuntime.ShouldSkipManualFixedUpdate(mover);
        public bool SkipRelink(BotMover mover) => FollowerTraversalTestRuntime.ShouldSkipNavMeshRelink(mover);
        public bool SkipMotionApplied(BotMover mover) => FollowerTraversalTestRuntime.ShouldSkipMotionAppliedRelink(mover);
        public bool SuppressNavMeshProjection(BotMover mover) => FollowerTraversalTestRuntime.ShouldSuppressSetPlayerToNavMesh(mover);
        public bool SuppressBodyRelink(BotMover mover, Vector3 candidate, bool withExtra) => FollowerTraversalTestRuntime.ShouldSuppressNativeNavMeshBodyRelink(mover, candidate, withExtra);
        public Vector3 CaptureBody(BotMover mover) => FollowerTraversalTestRuntime.CaptureLearningV338WriterBodyStart(mover);
        public void ReportBody(BotMover mover, Vector3 before, string writer) => FollowerTraversalTestRuntime.ReportLearningV338WriterBodyEnd(mover, before, writer);
    }
}
