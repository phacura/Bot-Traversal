#nullable disable
using System;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC250 (raid 20261210-120430, a large map, four teammates): in a fight the follower's own logic refuses every route
    /// another mod asks for - the game's path start is turned down while the body's own fight logic runs, so each staging
    /// route came back invalid at once (10 of them in the raid) although the plain NavMesh joined the body and the staging
    /// point. Each one was a "stagingRoute:pathInvalid" retried every 2 s, and counted as a failure when the fight was not
    /// one Bot Traversal had seen (the own logic fights on longer than the enemy memory says).
    ///
    /// The rule: a route the game turns down (invalid) while the plain NavMesh path from the body to the target is complete
    /// is a refusal by the body's own logic, never a failure of the step: it is set aside (the step stays owed) in a fight or
    /// not. The next try backs off (<see cref="FirstBackoffSeconds"/>, doubled each time, at most
    /// <see cref="MaxBackoffSeconds"/>), and is made at once when the fight ends or the own logic changes. Told by the
    /// path's result only - no mod, logic or version name. Pure, offline-testable.
    /// </summary>
    internal static class RouteRefusalPolicy
    {
        internal const string Reason = "refused";
        internal const float FirstBackoffSeconds = 2f, MaxBackoffSeconds = 8f;

        /// <summary>The game said no path while the plain NavMesh joins the body and the target: the own logic refused it.</summary>
        internal static bool Refused(bool pathInvalid, bool plainComplete) => pathInvalid && plainComplete;

        /// <summary>The wait before the next try after the <paramref name="refusals"/>-th refusal in a row (2, 4, 8, 8 ... s).</summary>
        internal static float Backoff(int refusals)
        {
            if (refusals <= 1) return FirstBackoffSeconds;
            float s = FirstBackoffSeconds;
            for (int i = 1; i < refusals && s < MaxBackoffSeconds; i++) s *= 2f;
            return Math.Min(MaxBackoffSeconds, s);
        }

        /// <summary>A trail result reason that is a refusal (never counted toward giving the step up).</summary>
        internal static bool IsRefusal(string reason)
            => reason != null && reason.EndsWith(":" + Reason, StringComparison.Ordinal);

        /// <summary>A refusal spell is tried again at once: the fight that refused it ended, or the own logic changed.</summary>
        internal static bool RetryNow(bool inSpell, bool fightEnded, bool logicChanged) => inSpell && (fightEnded || logicChanged);

        /// <summary>
        /// RC252 (raid 20261210-130355: 24 of 30 retries came from the own logic changing about once a second, so the backoff
        /// never applied): a change of the own logic retries at once only <see cref="MinLogicRetrySeconds"/> after the last
        /// try; a fight's end always does.
        /// </summary>
        internal const float MinLogicRetrySeconds = 2f;
        internal static bool RetryNow(bool inSpell, bool fightEnded, bool logicChanged, float sinceLastTry)
            => inSpell && (fightEnded || logicChanged && !float.IsNaN(sinceLastTry) && sinceLastTry >= MinLogicRetrySeconds);
    }
}
