#nullable disable
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.Core
{
    /// <summary>
    /// RC185 (docs/CoreV2-LegacyRetirement_zh-TW.md item 13 B): the legacy follower's own holds of the learning audit's flagged
    /// records, registered into Core v2's LearningHolds. The audit reads its records itself (Core v2's parse of the learned
    /// file); only the holds of the legacy follower stay here. Each member is the RC171d / RC171e call Core v2 made before.
    /// Removed with the legacy core.
    /// </summary>
    internal sealed class LegacyLearningHoldSource : ILegacyLearningHolds
    {
        public void Clear() => FollowerTraversalTestRuntime.ClearLearningAuditHolds();

        public int SetAsideWalkThroughs(List<int> legacyIds) => FollowerTraversalTestRuntime.SetAsideLearnedWalkThroughs(legacyIds);

        public int HoldDropDowns(List<int> legacyIds) => FollowerTraversalTestRuntime.HoldLearnedDropDowns(legacyIds);
    }
}
