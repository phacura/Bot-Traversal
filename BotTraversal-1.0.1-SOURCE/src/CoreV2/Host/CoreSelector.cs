#nullable disable
using EFT;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>F12 "07 Core v2 Scope". RC168 offers Off and TestBotsOnly; RC172/RC173 add the wider scopes.</summary>
    internal enum CoreScope { Off, TestBotsOnly }

    /// <summary>One bot belongs to one core. RC168: only F12 test bots can belong to Core v2.</summary>
    internal static class CoreSelector
    {
        internal static CoreScope Scope =>
            BotTraversalPlugin.CoreV2Scope != null ? BotTraversalPlugin.CoreV2Scope.Value : CoreScope.Off;

        internal static bool IsV2(BotOwner bot)
        {
            CoreScope scope = Scope;
            if (bot == null || scope == CoreScope.Off) return false;
            return Decide(scope, Core.BossPlayers.IsFollower(bot), TestTools.TestBotRoster.IsTest(bot));
        }

        /// <summary>Pure rule (offline-tested).</summary>
        internal static bool Decide(CoreScope scope, bool isFollower, bool isTestBot)
            => scope == CoreScope.TestBotsOnly && !isFollower && isTestBot;
    }
}
