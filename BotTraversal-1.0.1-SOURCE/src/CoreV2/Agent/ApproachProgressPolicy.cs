#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173x rule 1: what counts as progress on the way to the staging point (pure, offline-tested).
    ///
    /// Raid 20261121-131021, WalkThrough #170 (139.2 s): Chris_Redfield was admitted sprinting at 5.5 m/s, 2.94 m from the staging
    /// point, on a 3-corner NavMesh route (3.01 m). EFT's sprint-stop transition carried the body on past the route's first corner
    /// (never within the 0.35 m that counts a corner as reached), so the metres left along the route - to that corner, then on -
    /// rose to 3.06 m while the body came 0.66 m closer to the staging point (2.28 m). RC169g measured progress on the route
    /// alone: 0.75 s without a 0.3 m gain was "approachStalled", and the ladder restaged a body that was walking in.
    ///
    /// Progress is now a new best of either measure by ApproachProgressMetres: the metres left along the route (RC169g, round a
    /// wall) or the straight distance (a corner cut or overshot). A body that stops - against a wall too - improves neither, so
    /// a real stall is still found after 0.75 s; each best only falls, so going back and forth is no progress.
    /// </summary>
    internal static class ApproachProgressPolicy
    {
        internal const float Metres = AgentStateMachine.ApproachProgressMetres;

        /// <summary>Which measure made progress this tick.</summary>
        internal enum Gain { None = 0, Route = 1, Straight = 2, Both = 3 }

        /// <summary>
        /// Updates the two bests (route metres left, straight distance) and says which fell by at least
        /// <see cref="Metres"/>. A NaN measure never counts and never moves its best.
        /// </summary>
        internal static Gain Step(ref float bestLeft, float left, ref float bestStraight, float straight)
        {
            Gain g = Gain.None;
            if (!float.IsNaN(left) && (float.IsNaN(bestLeft) || left < bestLeft - Metres)) { if (!float.IsNaN(bestLeft)) g |= Gain.Route; bestLeft = left; }
            if (!float.IsNaN(straight) && (float.IsNaN(bestStraight) || straight < bestStraight - Metres)) { if (!float.IsNaN(bestStraight)) g |= Gain.Straight; bestStraight = straight; }
            return g;
        }

        /// <summary>The gain came from the straight distance alone (the RC173x case: the route measure would have stalled).</summary>
        internal static bool StraightOnly(Gain g) => g == Gain.Straight;
    }
}
