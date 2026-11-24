#nullable disable
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC185 (retirement item 13 B): the legacy follower's own holds of the learning audit's flagged records, registered by
    /// the plugin while the legacy core is there (Core/LegacyLearningHoldSource.cs). The ids are the records' positions in
    /// {map}.nativeproven.json (1, 2, ...), the ids the legacy learner gives them when it loads the file.
    /// </summary>
    internal interface ILegacyLearningHolds
    {
        void Clear();
        int SetAsideWalkThroughs(List<int> legacyIds);
        int HoldDropDowns(List<int> legacyIds);
    }

    /// <summary>
    /// RC185: where the learning audit's holds go besides Core v2 itself (LearningAudit.HoldAt). Without a registered legacy
    /// follower the holds are Core v2's only and the counts are the distinct records held.
    /// </summary>
    internal static class LearningHolds
    {
        private static ILegacyLearningHolds legacy;

        internal static void Register(ILegacyLearningHolds s) => legacy = s;

        internal static bool LegacyRegistered => legacy != null;

        internal static void Clear() => legacy?.Clear();

        internal static int SetAside(List<int> legacyIds) => legacy != null ? legacy.SetAsideWalkThroughs(legacyIds) : Distinct(legacyIds);

        internal static int Hold(List<int> legacyIds) => legacy != null ? legacy.HoldDropDowns(legacyIds) : Distinct(legacyIds);

        internal static int Distinct(List<int> ids)
        {
            if (ids == null) return 0;
            var seen = new HashSet<int>();
            foreach (int id in ids) if (id > 0) seen.Add(id);
            return seen.Count;
        }
    }
}
