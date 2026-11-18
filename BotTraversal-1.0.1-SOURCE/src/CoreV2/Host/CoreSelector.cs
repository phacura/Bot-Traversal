#nullable disable
using EFT;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>F12 "07 Core v2 Scope". RC168 offers Off and TestBotsOnly; RC172/RC173 add the wider scopes.</summary>
    internal enum CoreScope { Off, TestBotsOnly, AllNonPit }   // RC173: AllNonPit (appended: the saved F12 values keep their meaning)

    /// <summary>One bot belongs to one core. RC168: only F12 test bots can belong to Core v2. RC172b: and the PIT followers it owns.</summary>
    internal static class CoreSelector
    {
        internal static CoreScope Scope =>
            BotTraversalPlugin.CoreV2Scope != null ? BotTraversalPlugin.CoreV2Scope.Value : CoreScope.Off;

        internal static bool IsV2(BotOwner bot)
        {
            CoreScope scope = Scope;
            if (bot == null || scope == CoreScope.Off) return false;
            bool pit = Core.BossPlayers.IsPitFollower(bot);   // RC172b: any PIT follower; Core v2 owns some (FollowerOwnership)
            bool test = TestTools.TestBotRoster.IsTest(bot);
            return Decide(scope, pit, test, pit && FollowerOwnership.IsV2(bot), !pit && !test && scope == CoreScope.AllNonPit && GeneralBots.IsGeneral(bot));   // RC173
        }

        /// <summary>Pure rule (offline-tested). RC172b: a PIT follower belongs to Core v2 when its owner is Core v2.</summary>
        /// RC173: AllNonPit - also an eligible general bot (GeneralBots: not a PIT follower, not a test bot, near, the nearest 16).
        internal static bool Decide(CoreScope scope, bool isFollower, bool isTestBot, bool followerV2 = false, bool isGeneral = false)
            => scope != CoreScope.Off && (isFollower ? followerV2 : isTestBot || (scope == CoreScope.AllNonPit && isGeneral));
    }
}
