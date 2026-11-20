#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC173r pure rules for the bodies around a link's entry. Raid 20261120-195407, bigmap (102 / 102 crossings, 0 agent
    /// teleports): WalkThrough #1000030 (a ramp) -> DropDown #1000031, the passage's exit 0.5 m from the drop's staging point.
    ///  - 326.0 s: Leon crossed the ramp and waited on the drop's staging point (Ghost still dropping).
    ///  - 326.6 s: Chris was let onto the ramp (a Walk follows at spacing) and walked its exit - onto Leon. Leon was pushed
    ///    0.72 m forward, into the drop's lane; Chris stood on the staging point behind it.
    ///  - 328.4 s: Leon, first in line, counted Chris (behind it) as a body on its staging point and gave Chris its turn
    ///    (RC173q rule 1). Chris, first now, was blocked by Leon standing in the lane ahead of it; the turn never goes back:
    ///    both stood 6 s (queueStalled x2, 334.4 s), then crossed one after the other.
    /// The rules, for every link and every bot:
    ///  1. A body blocks a bot's staging point only when it stands on the bot's way: not behind the bot along the link's
    ///     direction (staging -> settle). A bot already past a teammate is never held, and never gives it its turn, for it.
    ///  2. A link is held at its entry while a teammate waits in another line on its exit (within ExitMetres): nobody walks
    ///     or drops onto a body that waits there. Not for a reverse link (the waiter's own exit is this link's staging point).
    /// </summary>
    internal static class EntryWayPolicy
    {
        internal const float BehindMetres = 0.3f;    // a body this far behind the bot along the link's direction is behind it
        internal const float ExitMetres = 1.2f;      // a waiting body this close to the exit stands on it (body radius + Walk completion)
        internal const float ExitDy = 1.5f;
        internal const float ReverseMetres = 1.5f;   // the waiter's exit this close to this link's staging point: a reverse link

        /// <summary>Metres along the link's planar direction (ax, az: normalized) from the staging point.</summary>
        internal static float Along(float px, float pz, float sx, float sz, float ax, float az) => (px - sx) * ax + (pz - sz) * az;

        /// <summary>Rule 1: does a body at bodyAlong stand on the way of a bot at selfAlong (NaN: unknown, it does)?</summary>
        internal static bool OnTheWay(float bodyAlong, float selfAlong)
            => float.IsNaN(bodyAlong) || float.IsNaN(selfAlong) || bodyAlong >= selfAlong - BehindMetres;

        /// <summary>Rule 2: does a teammate wait on this link's exit (otherExitToMyStaging NaN: not a reverse link)?</summary>
        internal static bool ExitOccupied(bool otherWaits, bool sameLine, float planarToExit, float dy, float otherExitToMyStaging)
            => otherWaits && !sameLine && !float.IsNaN(planarToExit) && planarToExit <= ExitMetres && Math.Abs(dy) <= ExitDy &&
               !(otherExitToMyStaging <= ReverseMetres);
    }
}
