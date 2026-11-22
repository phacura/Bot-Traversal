#nullable disable
using System;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC175e: the game's own limits for its two over-the-top moves (metres).</summary>
    internal struct NativeMoveLimits
    {
        public float VaultMaxHeight;   // above: the game does not vault, it climbs
        public float VaultMaxLength;   // a top longer than this along the way: the game does not vault, it climbs
        public float ClimbMaxHeight;   // above: the game does not climb either
        public string Source;          // "game" (read at raid start), "game+default" (some read) or "default"
    }

    /// <summary>
    /// RC175e (raid 20261122-154702, F12 "19": a 1.15 - 1.21 m wall 0.36 - 0.46 m deep was marked "Vault", and the player's
    /// own learned crossings of it are Climbs): the choice between Vault and Climb was taken from the landing alone - a landing
    /// near the top's height was a Climb, any other a Vault - so an obstacle the game climbs (too high or too deep for its
    /// vault) was planned as a Vault, matched to a lower template and, for a bot, asked for a move the game refuses. The game
    /// decides by its own move restrictions (its global configuration: the vault up to 1.10 m high and 0.41 m along the way,
    /// the climb up to 1.31 m); the measured obstacle is now held to the same limits. They are read from the game at raid
    /// start by name (NativeMoveLimitsReader), with these values - the ones the game ships - when a name is not found. Pure.
    /// </summary>
    internal static class NativeMovePolicy
    {
        internal const float DefaultVaultMaxHeight = 1.1f, DefaultVaultMaxLength = 0.41f, DefaultClimbMaxHeight = 1.31f;
        internal const float MinSane = 0.05f, MaxSane = 3f;   // a value read outside this is not taken (the default is)

        internal static NativeMoveLimits Defaults => new NativeMoveLimits
        {
            VaultMaxHeight = DefaultVaultMaxHeight, VaultMaxLength = DefaultVaultMaxLength, ClimbMaxHeight = DefaultClimbMaxHeight, Source = "default"
        };

        /// <summary>The limits in use (raid start: read from the game; the defaults until then).</summary>
        internal static NativeMoveLimits Current = Defaults;

        internal static bool Sane(float v) => !float.IsNaN(v) && !float.IsInfinity(v) && v >= MinSane && v <= MaxSane;

        /// <summary>The values read (NaN: not found); each one not sane is the default's.</summary>
        internal static NativeMoveLimits Accept(float vaultMaxHeight, float vaultMaxLength, float climbMaxHeight, string source)
        {
            int taken = (Sane(vaultMaxHeight) ? 1 : 0) + (Sane(vaultMaxLength) ? 1 : 0) + (Sane(climbMaxHeight) ? 1 : 0);
            return new NativeMoveLimits
            {
                VaultMaxHeight = Sane(vaultMaxHeight) ? vaultMaxHeight : DefaultVaultMaxHeight,
                VaultMaxLength = Sane(vaultMaxLength) ? vaultMaxLength : DefaultVaultMaxLength,
                ClimbMaxHeight = Sane(climbMaxHeight) ? climbMaxHeight : DefaultClimbMaxHeight,
                Source = taken == 3 ? (source ?? "game") : taken == 0 ? "default" : (source ?? "game") + "+default"
            };
        }

        /// <summary>The game vaults this obstacle (its top is low and short enough); a thickness not measured is not held against it.</summary>
        internal static bool VaultFits(float height, float thickness, in NativeMoveLimits limits)
            => !(height > limits.VaultMaxHeight) && !(!float.IsNaN(thickness) && !float.IsInfinity(thickness) && thickness > limits.VaultMaxLength);
    }
}
