#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC173o pure queue rules (raid 20261120-143844, bigmap). Climb #1000041 (442 - 465 s) and Climb #1000046 (498 - 518 s):
    /// a bot was granted the crossing (or took it over from a bot farther away, RC172c6), reached the staging point and found
    /// another bot ahead of it in line - it went back to the line, but its holder kept the crossing zone. The first in line
    /// then waited for that "crossing" (WaitForExitClear) that never moved, and its wait counted as the line moving; everyone
    /// else stalled (queueStalled), was restaged and retried in place and finally teleported - 4 teleports, about 20 s each,
    /// and no bot crossed in that time. PhysicalCorridor #1000065 (612 - 628 s): the first in line was held for Jump #88
    /// (RC173n rule 3) and counted that as progress, but the bot behind it did not and was teleported (queueStalled).
    /// The rules, for every link and every bot:
    ///  1. A bot that waits in line holds no crossing: entering the queue gives any crossing grant of its line back.
    ///  2. A waiter behind others sees the line move while another bot of the line crosses, or while the first in line is
    ///     held for a run-up ahead (rule 3 of RC173n) - not only when its own place improves.
    /// </summary>
    internal static class QueueGrantPolicy
    {
        /// <summary>Rule 2: how long a head-of-line hold counts after it was last seen (a few ticks).</summary>
        internal const float HeldFreshSeconds = 1.0f;

        /// <summary>Rule 1: does a holder in this zone give its grant back when it (re)enters the line?</summary>
        internal static bool ReturnsGrant(PortalZone zone) => zone == PortalZone.Crossing;

        /// <summary>Rule 2: a waiter behind others - is the line moving (another bot crossing, or the head held for a run-up)?</summary>
        internal static bool LineMoving(bool otherCrossing, float sinceHeadHeld)
            => otherCrossing || (!float.IsNaN(sinceHeadHeld) && sinceHeadHeld >= 0f && sinceHeadHeld <= HeldFreshSeconds);
    }
}
