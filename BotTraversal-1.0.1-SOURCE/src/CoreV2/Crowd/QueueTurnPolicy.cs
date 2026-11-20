#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC173q pure rules for a line whose first bot is blocked by a teammate waiting behind it, and for the liveness watchdog
    /// over a line that moves. Raid 20261120-170237, bigmap (100 / 100 crossings, 0 agent teleports):
    ///  - Vault #1000006 (231.9 - 238.1 s): Leon came off the Walk before it (a chain step: its staging point is where that Walk
    ///    ended, 1.6 m before the vault point) and was first in line. Knight, second, walked to its own wait spot - 1.2 m before
    ///    its own staging point, 0.47 m from Leon's. Leon was body-blocked (WaitBodyBlocked) by Knight, Knight waited for Leon:
    ///    nobody moved for 6 s (queueStalled), then Knight crossed at once.
    ///  - DropDown #1000033 (420.5 - 427.1 s): Leon first, Chris second standing on the staging point (every wait spot refused:
    ///    no path / off the NavMesh / in the link lane); the same deadlock, twice queueStalled.
    ///  - WalkThrough #197 (277.8 - 298.6 s): Chris, fourth in line, waited while the three ahead crossed one at a time into
    ///    Jump #89 (RC173n rule 3). The line moved the whole time (the agent counts it), but the watchdog's 20 s soft-wait cap
    ///    counted all of it and teleported Chris (livenessTeleport) 5.5 s after it became first.
    /// The rules, for every link and every bot:
    ///  1. The first in line blocked by a body that is itself waiting in the same line gives that body its turn (the blocking
    ///     body stands where the crossing starts: it goes first). Once per pair: a turn is never given back to the giver.
    ///  2. A Core v2 bot waiting in a line that moved within LineMovedSeconds is held by the agent, not the watchdog: the agent's
    ///     own queue limits (no progress 6 s, the hard limit) bound the wait.
    /// </summary>
    internal static class QueueTurnPolicy
    {
        internal const float BlockedSeconds = 0.75f;   // body-blocked this long before the turn goes over (a body walking past is not a blocker)
        internal const float LineMovedSeconds = 4f;    // the watchdog's progress window (LivenessPolicy.WindowSeconds)

        /// <summary>Rule 1: does the first in line give its turn to the body blocking its staging point?</summary>
        internal static bool GivesTurn(bool bodyBlocked, bool blockerWaitsInLine, bool blockerGaveMeTheTurn, float blockedFor)
            => bodyBlocked && blockerWaitsInLine && !blockerGaveMeTheTurn && !float.IsNaN(blockedFor) && blockedFor >= BlockedSeconds;

        /// <summary>Rule 2: the watchdog leaves a waiting Core v2 bot to the agent while its line moves.</summary>
        internal static bool LineMoving(float sinceLineMoved)
            => !float.IsNaN(sinceLineMoved) && sinceLineMoved >= 0f && sinceLineMoved <= LineMovedSeconds;
    }
}
