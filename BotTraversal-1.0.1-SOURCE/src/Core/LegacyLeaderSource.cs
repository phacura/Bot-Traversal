#nullable disable
using System.Collections.Generic;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.Core
{
    /// <summary>
    /// RC185 (docs/CoreV2-LegacyRetirement_zh-TW.md item 13 B): the legacy learner's recording of the player, registered into
    /// Core v2's LeaderCapture. Core v2 no longer names the legacy runtime for the footprint; it reads this only when F12
    /// "13" = Legacy, and to compare with its own recorder (v2.capture.parity). Each member is the RC172a / RC184 read bridge
    /// call Core v2 made before. Removed with the legacy core.
    /// </summary>
    internal sealed class LegacyLeaderSource : ILegacyLeaderSource
    {
        public int NewestSequence => FollowerTraversalTestRuntime.LeaderTrailNewestSequence;

        public void SnapshotTrail(List<TrailPoint> into) => FollowerTraversalTestRuntime.SnapshotLeaderTrail(into);

        public void SnapshotEpisodes(List<TrailEpisode> into, float keepSeconds) => FollowerTraversalTestRuntime.SnapshotLeaderEpisodes(into, keepSeconds);

        public Dictionary<string, object> Record(int edgeId, V3 rawStart, V3 rawEnd) => FollowerTraversalTestRuntime.LeaderEpisodeRecord(edgeId, rawStart, rawEnd);

        public string HoldReason(int edgeId) => FollowerTraversalTestRuntime.LeaderEpisodeHoldReason(edgeId);
    }
}
