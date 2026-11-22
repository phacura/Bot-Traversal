#nullable disable
namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173w rule 2 (raid 20261121-115454): a trail step was handed to a follower whose own AI (healing, looting, a SAIN
    /// combat logic - OwnLogicPolicy.OwnAi) drove the body; the agent approached a staging point the body never walked to,
    /// "approachStalled" after 0.75 s, and the failure ladder ran to the end (a teleport) for a crossing nobody wanted.
    /// While a trail step is only tracked, queued for or approached and the follower's own AI has driven the body for
    /// TakeSeconds, the step is given back (Idle, "ownAi") - never a failure, nothing on the ladder; the trail hands it
    /// again once the follower follows. A route crossing (on the mover's own path) and a crossing already executing are
    /// not touched: the mover asked for those, and an Execute is never interrupted. Pure, offline-testable.
    /// </summary>
    internal static class OwnAiReleasePolicy
    {
        internal const string Reason = "ownAi";
        internal const float TakeSeconds = 1.0f;

        /// <summary>The states a trail step can be given back from (nothing taken over yet).</summary>
        internal static bool Watches(bool planned, AgentState s)
            => planned && (s == AgentState.Tracking || s == AgentState.Queue || s == AgentState.Approach);

        /// <summary>The own AI drove the body long enough (ownFor seconds, continuously).</summary>
        internal static bool Releases(float ownFor) => !float.IsNaN(ownFor) && ownFor >= TakeSeconds;

        /// <summary>
        /// A new trail step is not handed while the follower's own AI drives the body - unless a BT test run drives the
        /// bot (RC175b, raid 20261122-110641: a boss test bot's own logic always ran, 148 trail steps were refused and the
        /// bot stood still at the link the player crossed; the run's own call is the mover the user asked for).
        /// </summary>
        internal static bool RefusesAssign(bool ownAi, bool runDrives) => ownAi && !runDrives;

        /// <summary>RC175b: a step of a bot a BT test run drives is never given back to its own AI.</summary>
        internal static bool Applies(bool runDrives) => !runDrives;
    }
}
