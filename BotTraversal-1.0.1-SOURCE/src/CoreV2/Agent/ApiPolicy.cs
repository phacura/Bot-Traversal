using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>RC173k: pure rules behind the public TraversalApi (BotTraversal.Api).</summary>
    internal static class ApiPolicy
    {
        // A rough expectation for another mod's own timeout: the walk at a run (3 m/s) plus the action of the class
        // (the medians of the raids since RC170: Vault / Climb 1.5 s, Jump 1.0 s, Drop 0.8 s in the air and landing).
        internal const float WalkMetresPerSecond = 3f;
        internal const float VaultClimbSeconds = 1.5f, JumpSeconds = 1.0f, DropSeconds = 0.8f;
        internal const float MinSeconds = 0.5f;

        internal static float ExpectedSeconds(EdgeClass cls, float planarMetres)
        {
            float walk = float.IsNaN(planarMetres) || float.IsInfinity(planarMetres) || planarMetres < 0f ? 0f : planarMetres / WalkMetresPerSecond;
            float action = cls == EdgeClass.VaultClimb ? VaultClimbSeconds : cls == EdgeClass.Jump ? JumpSeconds : cls == EdgeClass.Drop ? DropSeconds : 0f;
            return (float)Math.Round(Math.Max(MinSeconds, walk + action), 2);
        }
    }
}
