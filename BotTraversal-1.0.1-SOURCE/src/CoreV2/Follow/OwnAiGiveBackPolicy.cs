#nullable disable
using System;
using BotTraversal.CoreV2.Agent;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC254 (raids 20261210-151549, 237.0 s, and 20261210-154126, 766.3 s): a follower's trail step waited in its line or on
    /// its route when the follower's own logic began to heal; after a second the agent gave the step back to the own logic
    /// (RC173w rule 2) before anything of the crossing had begun. Outside a fight the trail counted that as the step's first
    /// failure - against a link nobody had tried. Both steps were crossed a few seconds later.
    ///
    /// A step given back to the own logic before its crossing began is set aside the first <see cref="MaxSetAsides"/> time(s)
    /// per step (still owed, decided again); a further give-back of the same step counts as before, so an own logic that
    /// never lets the step go still ends in the trail's usual give-up and chase. A fight keeps its own rule (RC240). Pure,
    /// offline-testable.
    /// </summary>
    internal static class OwnAiGiveBackPolicy
    {
        internal const int MaxSetAsides = 1;

        /// <summary>The reason a step was given back to the own logic.</summary>
        internal static bool IsGiveBack(string reason) => string.Equals(reason, "released:" + OwnAiReleasePolicy.Reason, StringComparison.Ordinal);

        /// <summary>The give-back is set aside: nothing was attempted and this step has had fewer than <see cref="MaxSetAsides"/> set aside.</summary>
        internal static bool SetsAside(string reason, bool attempted, int setAsideBefore)
            => !attempted && IsGiveBack(reason) && setAsideBefore >= 0 && setAsideBefore < MaxSetAsides;
    }
}
