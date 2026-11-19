#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173j: the body's vertical speed measured from its own height over time (pure, offline-tested; no Unity types).
    ///
    /// Raid 20261119-214635: EFT's player.Velocity.y is not the body's vertical motion for a bot. Running down stairs
    /// (Ghost 441.9 - 444.0 s) it read +0.5 .. +1.0 m/s while the body went down 0.7 m/s; after a landing it kept the
    /// steering's intent. Every "slow / stable landing" rule read it: DropDown #72 landed past its settle point and never
    /// counted as landed (both followers executeTimeout), Climb #1000050 stood 0.75 - 0.85 s on the box top, and the
    /// RC173i Exit rule never passed. The height of the body over at least 50 ms is what these rules mean.
    /// </summary>
    internal sealed class VerticalSpeedMeter
    {
        internal const float WindowSeconds = 0.05f;
        internal const float StaleSeconds = 0.5f;   // no sample for this long: start over (a paused agent, a teleport)

        private float lastY = float.NaN, lastAt = -1f;

        /// <summary>Metres per second, up positive; NaN until the first window closed.</summary>
        internal float Value { get; private set; } = float.NaN;

        internal void Reset() { lastY = float.NaN; lastAt = -1f; Value = float.NaN; }

        internal float Update(float y, float now)
        {
            if (!VerticalSpeedPolicy.Finite(y) || !VerticalSpeedPolicy.Finite(now)) return Value;
            if (lastAt < 0f || float.IsNaN(lastY) || now < lastAt || now - lastAt > StaleSeconds)
            {
                lastY = y; lastAt = now; Value = float.NaN;
                return Value;
            }
            float dt = now - lastAt;
            if (dt >= WindowSeconds) { Value = (y - lastY) / dt; lastY = y; lastAt = now; }
            return Value;
        }
    }

    /// <summary>RC173j: when a measured vertical speed counts as "steady" for the landing and exit rules.</summary>
    internal static class VerticalSpeedPolicy
    {
        /// <summary>
        /// A grounded body walking on a slope or rubble rises and falls with the ground: up to tan 35 degrees of its planar
        /// speed (DropDown #72: 2.2 m/s over a 0.2 m bump, 1.0 - 1.3 m/s up and down). Standing still the bound is the old one.
        /// </summary>
        internal const float SlopeAllowance = 0.7f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Within <paramref name="bound"/> plus the slope allowance for <paramref name="planarSpeed"/>; NaN is not steady.</summary>
        internal static bool Steady(float measuredVerticalSpeed, float planarSpeed, float bound)
        {
            if (!Finite(measuredVerticalSpeed) || !Finite(bound)) return false;
            float slope = Finite(planarSpeed) && planarSpeed > 0f ? SlopeAllowance * planarSpeed : 0f;
            return Math.Abs(measuredVerticalSpeed) <= bound + slope;
        }
    }
}
