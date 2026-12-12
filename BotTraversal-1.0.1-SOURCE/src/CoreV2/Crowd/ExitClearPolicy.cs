#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC259 (raid 20261212-155036, a large map, the outside stairs of a dormitory joined by two published walk links). The
    /// player walked up the stairs; each of the four followers owed both links and crossed them about one second after the
    /// one before (a walk link lets the next one follow 1.5 m behind and never waits for the far end to be clear). Each
    /// one, its crossing done, found the player within 5 m and stopped where it landed - 0.9 to 1.3 m from the player, on
    /// the landing the next one was crossing onto. Contacts: one follower walked its crossing into the player standing at the
    /// far end (2.9 s, no way to give way while crossing), two followers crossing together touched for 11 s.
    ///
    /// The rules (a trail step: a teammate on the player's way; a bot's own route keeps its limits):
    ///  - the far end: a body standing still (below <see cref="StillSpeed"/>) within <see cref="ExitMetres"/> of the settle
    ///    point keeps the next crossing from starting - any link class, the walk link's follow spacing included - for at most
    ///    <see cref="MaxExitWaitSeconds"/> (then it goes; a wait, never a failure). A teammate standing there is asked to step
    ///    clear (the collision yield, reason <see cref="ClearReason"/>);
    ///  - after a crossing: a follower whose step ended within <see cref="AfterCrossingSeconds"/> and that stops beside the
    ///    player (within <see cref="PlayerCloseMetres"/>) steps clear the same way instead of standing there;
    ///  - before a crossing: a follower waiting for its step (in line or walking in) that the player has touched for
    ///    <see cref="ContactSeconds"/> goes back to its place in line (its wait spot) and walks in again only when the player
    ///    is <see cref="PlayerClearMetres"/> from the staging point, or after <see cref="PlayerWaySeconds"/>.
    /// Pure, offline-testable.
    /// </summary>
    internal static class ExitClearPolicy
    {
        internal const float ExitMetres = 1.2f;
        internal const float StillSpeed = 0.3f;
        internal const float MaxExitWaitSeconds = 6f;
        internal const float PlayerCloseMetres = 1.4f, PlayerCloseVertical = 1.75f;
        internal const float AfterCrossingSeconds = 4f;
        internal const float RequestSeconds = 1.5f;
        internal const float ContactSeconds = 0.8f;
        internal const float PlayerClearMetres = 1.5f;
        internal const float PlayerWaySeconds = 6f;
        internal const string ClearReason = "exitClear";
        internal const string PlayerWayReason = "playerInWay";

        /// <summary>A body this close to the settle point and standing still occupies the far end.</summary>
        internal static bool ExitOccupied(float bodyMetres, float bodySpeed)
            => !float.IsNaN(bodyMetres) && bodyMetres <= ExitMetres && !float.IsNaN(bodySpeed) && bodySpeed < StillSpeed;

        /// <summary>The next crossing still waits for the occupied far end.</summary>
        internal static bool Waits(bool occupied, float occupiedSeconds) => occupied && !(occupiedSeconds > MaxExitWaitSeconds);

        /// <summary>A follower that stops this soon after its crossing, this close to the player, steps clear.</summary>
        internal static bool ClearsAfterStop(float sinceCrossed, float playerPlanar, float playerDy)
            => !float.IsNaN(sinceCrossed) && sinceCrossed >= 0f && sinceCrossed <= AfterCrossingSeconds &&
               !float.IsNaN(playerPlanar) && playerPlanar <= PlayerCloseMetres && !float.IsNaN(playerDy) && Math.Abs(playerDy) <= PlayerCloseVertical;

        /// <summary>A waiting trail step the player has touched this long goes back to its place in line.</summary>
        internal static bool GivesWay(bool planned, float contactSeconds) => planned && !float.IsNaN(contactSeconds) && contactSeconds >= ContactSeconds;

        /// <summary>Still holding back for the player: the player within PlayerClearMetres of the staging point, within the time.</summary>
        internal static bool HoldsForPlayer(float sinceGaveWay, float playerToStaging)
            => !float.IsNaN(sinceGaveWay) && sinceGaveWay >= 0f && sinceGaveWay <= PlayerWaySeconds &&
               !float.IsNaN(playerToStaging) && playerToStaging <= PlayerClearMetres;

        /// <summary>A collision-yield request from a crossing rule is still fresh.</summary>
        internal static bool Fresh(float sinceRequested) => !float.IsNaN(sinceRequested) && sinceRequested >= 0f && sinceRequested <= RequestSeconds;
    }
}
