using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.Core
{
    /// <summary>
    /// RC179 (docs/CoreV2-LegacyRetirement_zh-TW.md item 4): the legacy movement writer authority, registered into Core v2's
    /// MovementWriters. Core v2 no longer names the authority; the legacy core depends on Core v2's interface. Each member is
    /// the call Core v2 made before (the same generations, scopes and reviewed control sites). Removed with the legacy core.
    /// </summary>
    internal sealed class LegacyMovementWriterSource : IMovementWriterSource
    {
        public bool TryEnterFollow(BotOwner bot, string reason, out IDisposable scope, out string block)
        {
            bool ok = FollowerMovementWriterAuthority.TryEnterFollowPhysicalMotion(bot, reason, out var s, out block);
            scope = s;
            return ok;
        }

        public bool TryEnterBound(BotOwner bot, MoverWriter owner, long generation, out IDisposable scope, out string block)
        {
            bool ok = FollowerMovementWriterAuthority.TryEnterBoundPhysicalMotion(bot, (FollowerMovementWriterAuthority.WriterDomain)(int)owner, generation, out var s, out block);
            scope = s;
            return ok;
        }

        public bool TryCommitMove(BotOwner bot, Player player, Vector2 input)
            => FollowerMovementWriterAuthority.TryCommitNativePlayerMove(bot, player, input);

        public long PeekGeneration(BotOwner bot, out MoverWriter owner)
        {
            long generation = FollowerMovementWriterAuthority.PeekExactGeneration(bot, out var domain);
            owner = MovementWriterPolicy.FromLegacy((int)domain);
            return generation;
        }

        public void StopMover(BotOwner bot) => bot.Mover.BotMoverStop("R165-165A00000002", bot);

        public void SetTargetMoveSpeed(BotOwner bot, float speed) => bot.BotOwnerSetTargetMoveSpeed("R165-165A00000001", bot, speed);

        public void ReleaseMoverPause(BotMover mover) => FollowerControlBackend.SetBotMoverPause(mover, "R1-5C974F062F72", null, false);

        public int PitFollowWays => FollowerMovementWriterAuthorityPatch.PitFollowWays;
        public int PitFollowWaysRefused => FollowerMovementWriterAuthorityPatch.PitFollowWaysRefused;
    }
}
