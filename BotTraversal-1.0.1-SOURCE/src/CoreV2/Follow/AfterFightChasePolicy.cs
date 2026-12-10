#nullable disable
using System;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC252 (raid 20261210-130355, 372 - 418 s; RC244 measured it, nothing was changed then): after short fights three
    /// teammates' own logics kept them where they stood - a post-fight wait or linger - while the player walked 10 m on and
    /// ended 15 - 23 m away. Each stood 20 s, until the watchdog's soft cap teleported it (3 of the raid's 4 teleports), and
    /// the team missed its "still while the player moves" target by those seconds.
    ///
    /// The rule: once a fight has been over for <see cref="ChaseAfterSeconds"/> (and the fight grace has passed), a
    /// follower that is not held (healing, a command), not routed by Bot Traversal, whose own logic is not following, that
    /// stood for at least <see cref="StillSeconds"/> of the watch while the player moved at least
    /// <see cref="LeaderMovedMetres"/> and is now more than the follow distance plus <see cref="ExtraMetres"/> away, is
    /// chased to the player over the links (once per fight end) - well before the watchdog's 20 s teleport.
    /// Told by the watch's numbers only - no logic, mod or version name. Pure, offline-testable.
    /// </summary>
    internal static class AfterFightChasePolicy
    {
        internal const string Reason = "afterFight";
        internal const float ChaseAfterSeconds = 8f, StillSeconds = 4f, LeaderMovedMetres = 3f, ExtraMetres = 5f;

        /// <summary>The follower is chased to the player now.</summary>
        internal static bool Chases(float watchSeconds, bool fighting, string hold, bool btDrives, bool logicFollows,
            float stillSeconds, float leaderMoved, float leaderDistance, float followDistance)
        {
            if (fighting || hold != null || btDrives || logicFollows) return false;
            if (float.IsNaN(watchSeconds) || watchSeconds < ChaseAfterSeconds) return false;
            if (float.IsNaN(stillSeconds) || stillSeconds < StillSeconds) return false;
            if (float.IsNaN(leaderMoved) || leaderMoved < LeaderMovedMetres) return false;
            float follow = float.IsNaN(followDistance) || followDistance < 0f ? 0f : followDistance;
            return !float.IsNaN(leaderDistance) && leaderDistance > follow + ExtraMetres;
        }
    }
}
