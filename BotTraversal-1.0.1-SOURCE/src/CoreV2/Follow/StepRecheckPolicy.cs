#nullable disable
namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC256 (raid 20261210-160536, a large map): whether a follower takes an owed trail step or walks the plain NavMesh was
    /// decided once, when the step was handed out. While the follower walked to the step's staging point the decision
    /// was never looked at again:
    /// - after a fight two followers already stood on the ground below the end of a walk down, and were still sent back up
    ///   to walk it down (one of them skipped it later, 20.1 m plain against 34.0 m over the step, once it was asked again);
    /// - a follower 11.8 m from the player by the plain NavMesh still walked 27 m to a stair, up, along the floor above and
    ///   down again: 75 m in 19 s (the decision 12 s earlier, 81.6 m from the staging point, had been right).
    ///
    /// The rule: while the agent only tracks or waits for a trail step (nothing taken over), no fight is on and the body is
    /// still more than <see cref="MinStagingMetres"/> from the staging point, the step is measured again every
    /// <see cref="IntervalSeconds"/> with the same skip rule as the decision (TrailPolicy.ShouldSkip, the teammate rule
    /// included). When the plain NavMesh walk is shorter now the step is skipped: the owed stretch is retired as a skip and
    /// the step is given back - never a failure. Pure, offline-testable.
    /// </summary>
    internal static class StepRecheckPolicy
    {
        internal const string Reason = "stepRecheck";
        internal const float IntervalSeconds = 2f, MinStagingMetres = 4f;

        /// <summary>A re-check is due now (the body still on its way, not at the step).</summary>
        internal static bool Due(float now, float nextAt, float toStaging, bool fighting)
            => !fighting && !float.IsNaN(now) && now >= nextAt && !float.IsNaN(toStaging) && toStaging > MinStagingMetres;
    }
}
