#nullable disable

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>RC172b: what a PIT follower is doing besides following (read by PitTrailDriver).</summary>
    internal struct PitFollowerState
    {
        public bool Alive;
        public bool Enemy;            // EFT memory: an enemy
        public bool UnderFire;
        public bool Grenade;          // throwing or ready to throw
        public bool SurvivalThreat;   // PIT's immediate survival threat
        public bool Medical;          // a med / heal / surgery hands controller
        public bool HandsBusy;        // another hands interaction (loot, inventory)
        public bool Overridden;       // MovementContext overridden state or controls (an EFT animation owns the body)
        public bool Teleporting;      // PIT / BT teleport grace
        public int Command;           // PIT's published command (0: none)
        public string CommandName;
    }

    /// <summary>
    /// RC172b (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.4): when BT must not route a Core v2 PIT follower. In combat,
    /// healing, under a PIT command (Hold, go to a point, loot), with busy hands or an EFT animation: no new BT route; a
    /// crossing already in its corridor is finished (the agent's FinishOnly, as for F12 test bots). Pure.
    /// </summary>
    internal static class PitFollowerPolicy
    {
        /// <summary>
        /// Why BT holds off this follower, or null when it may route it. While the agent crosses, its own EFT animation
        /// (overridden state), hands and teleport grace are the crossing's, not a reason to stop it.
        /// </summary>
        internal static string HoldReason(in PitFollowerState s, bool agentBusy)
        {
            if (!s.Alive) return "dead";
            if (s.Enemy) return "combat";
            if (s.UnderFire) return "underFire";
            if (s.Grenade) return "grenade";
            if (s.SurvivalThreat) return "threat";
            if (s.Medical) return "medical";
            if (s.Command != 0) return "command:" + (string.IsNullOrEmpty(s.CommandName) ? s.Command.ToString() : s.CommandName);
            if (agentBusy) return null;
            if (s.HandsBusy) return "hands";
            if (s.Overridden) return "overridden";
            if (s.Teleporting) return "teleport";
            return null;
        }

        /// <summary>A hold ends the BT route (the agent finishes a corridor it is in, then hands the bot back to PIT).</summary>
        internal static bool EndsRoute(string holdReason) => holdReason != null;

        /// <summary>
        /// RC160 moving-leader chase for a Core v2 follower: no hold, no BT route or agent, on the ground. Work ahead (an owed
        /// demonstration, or a BT route) keeps PIT's direct chase off the entry, as RC161 does for the legacy core.
        /// </summary>
        internal static bool MovingFollowEligible(string holdReason, bool btRoute, bool agentBusy, bool grounded)
            => holdReason == null && !btRoute && !agentBusy && grounded;

        /// <summary>The eight-second guarantee's exemption for a Core v2 follower (2 hard, 1 soft, 0 none).</summary>
        internal static int LivenessExemption(string holdReason, bool agentBusy, bool agentWaits)
        {
            if (holdReason != null) return 2;
            if (agentBusy || agentWaits) return 1;
            return 0;
        }
    }
}
