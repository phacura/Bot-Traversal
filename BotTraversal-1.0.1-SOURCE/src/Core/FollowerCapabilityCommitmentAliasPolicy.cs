using System;
namespace BotTraversal.Core
{
    /// <summary>
    /// RC171i pure rule, offline-tested. A gap-latched commitment names a native-proven edge (the skill), but the player's
    /// crossing of this raid may be recorded under another edge: a shadow candidate of that edge ("proven geometry cannot be
    /// overwritten until a new native success") or a fresh candidate next to it. The legacy admission then found no recorded
    /// episode of the committed edge and refused every start (automaticProbeRequiresRecordedCommitment: RC171h Interchange
    /// raid, 43 refusals at the climb entries, Climb + Climb + DropDown and the van's Climb chain both lost to teleports).
    /// This decides whether such a recent episode is the same crossing; the committed edge's skill then executes it.
    /// </summary>
    internal static class FollowerCapabilityCommitmentAliasPolicy
    {
        internal enum Via { None, ShadowParent, Geometry }

        /// <summary>The crossing is this raid's: recorded at most this long ago.</summary>
        internal const float MaxAgeSeconds = 30f;
        /// <summary>Same place: each end within this planar distance of the committed edge's end ...</summary>
        internal const float MaxEndpointPlanar = 1.0f;
        /// <summary>... and this height difference.</summary>
        internal const float MaxEndpointRise = 0.6f;
        /// <summary>How many of the newest recorded episodes are looked at.</summary>
        internal const int Window = 12;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// The episode is the committed crossing: same kind, recent, and either a shadow candidate of the committed edge or
        /// recorded at the same two ends. An episode of the committed edge itself is the caller's exact match, not an alias.
        /// </summary>
        internal static Via Match(bool sameKind, bool exactEdge, bool shadowOfEdge, float ageSeconds,
            float entryPlanar, float entryRise, float exitPlanar, float exitRise)
        {
            if (!sameKind || exactEdge) return Via.None;
            if (!Finite(ageSeconds) || ageSeconds < 0f || ageSeconds > MaxAgeSeconds) return Via.None;
            if (shadowOfEdge) return Via.ShadowParent;
            bool near = Finite(entryPlanar) && Finite(entryRise) && Finite(exitPlanar) && Finite(exitRise) &&
                        entryPlanar <= MaxEndpointPlanar && exitPlanar <= MaxEndpointPlanar &&
                        Math.Abs(entryRise) <= MaxEndpointRise && Math.Abs(exitRise) <= MaxEndpointRise;
            return near ? Via.Geometry : Via.None;
        }
    }
}
