#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC232 rule A (raid 20261206-223711, 1363.4 s): a follower crossed a temporary Jump onto a top off the NavMesh while the
    /// player still stood on it. The trail had no next step and no lane back to the NavMesh (the player's breadcrumbs had not
    /// left the top yet), so the agent handed the body back where it stood; the mover's relink put it on the nearest NavMesh,
    /// 1.86 m down. A trail step that ends with the body off the plain NavMesh and nothing to go on with keeps the body held
    /// where it stands and asks the trail again once a second: the next step (or the lane back once the player walked off)
    /// starts from there. The hold ends when the body stands on the NavMesh, after MaxSeconds, or when anything else would
    /// release it (death, combat, a recovery step); only then is it handed back as before. Pure rules, no Unity types.
    /// </summary>
    internal static class OffMeshHoldPolicy
    {
        internal const float MaxSeconds = 20f, RetrySeconds = 1.0f;
        internal const string OnNavMesh = "onNavMesh", Timeout = "timeout", Released = "released", Chained = "chained";

        /// <summary>Null: hold (or keep holding) the body; else why the hold ends (or never starts).</summary>
        internal static string Ends(bool planned, bool bodyOnNavMesh, bool releasable, float heldFor)
        {
            if (!planned || !releasable) return Released;
            if (bodyOnNavMesh) return OnNavMesh;
            if (float.IsNaN(heldFor) || heldFor > MaxSeconds) return Timeout;
            return null;
        }

        /// <summary>Between two asks of the trail the body only waits.</summary>
        internal static bool Waits(float heldFor, float sinceAsked)
            => !float.IsNaN(heldFor) && heldFor <= MaxSeconds && !float.IsNaN(sinceAsked) && sinceAsked < RetrySeconds;
    }
}
