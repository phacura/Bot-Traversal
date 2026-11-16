using System;
namespace BotTraversal.Core
{
    internal static class PITCompatibilityPolicy
    {
        /// <summary>
        /// RC171b: the standalone PIT (no embedded traversal runtime) is admitted by the contract BT reads from it, not
        /// by an exact version. Until RC171 only "0.9.1" and "1.1.1" were admitted and PIT 1.1.2 (raid 20261116-103339)
        /// turned the whole follower bridge off although every member BT reads was unchanged. Any plain release
        /// version from 0.9.1 on is admitted here; LegacyPITCompatibility then verifies the members (types, the command
        /// reader and its signature) and refuses with the missing member named. The embedded V475 build (0.9.1.242,
        /// four parts) and anything that is not a plain version stay out.
        /// </summary>
        internal static bool SupportedStandalone(string version)
        {
            if (string.IsNullOrEmpty(version)) return false;
            string[] parts = version.Split('.');
            if (parts.Length != 3) return false;
            int[] n = new int[3];
            for (int i = 0; i < 3; i++)
            {
                if (parts[i].Length == 0 || parts[i].Length > 6) return false;
                foreach (char c in parts[i]) if (c < '0' || c > '9') return false;
                n[i] = int.Parse(parts[i]);
            }
            if (n[0] != 0) return true;                   // 1.x and later
            return n[1] > 9 || (n[1] == 9 && n[2] >= 1);  // 0.9.1 and later
        }

        /// <summary>Builds whose FollowAction BT reviewed line by line (logged only since RC171b; the contract decides).</summary>
        internal static bool ReviewedFollowBuild(Guid mvid)=>mvid==new Guid("e77f8971-589a-4c6d-bee9-07a778a2b081")||
            mvid==new Guid("084ae5d2-4ba7-4f08-ad73-d22b300816e8");

        /// <summary>
        /// RC171b: the FollowAction members the Follow gait / handoff patch needs (was: the module identity of two
        /// reviewed builds). The getter must return a float, the gait and Follow methods must keep their signatures.
        /// </summary>
        internal static bool FollowGaitContractHolds(bool pitAssembly, bool customLogic, bool distanceGetterFloat, bool gaitSignature, bool followSignature)
            => pitAssembly && customLogic && distanceGetterFloat && gaitSignature && followSignature;

        /// <summary>RC171b: a follow distance read from PIT is used only when it is a plausible distance (PIT clamps 8 - 30 m).</summary>
        internal static bool FollowDistanceSane(float metres) => !float.IsNaN(metres) && !float.IsInfinity(metres) && metres >= 1f && metres <= 100f;

        internal static int CommandClaim(bool readSucceeded,bool present)=>!readSucceeded||present?(int)FollowerCommandType.HoldPosition:0;
    }
}
