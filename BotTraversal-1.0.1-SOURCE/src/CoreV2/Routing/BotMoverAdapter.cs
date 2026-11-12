#nullable disable
using System;
using EFT;
using UnityEngine;

namespace BotTraversal.CoreV2.Routing
{
    /// <summary>
    /// RC168 BotMover adapter (interfaces doc 4): read the mover's current path, pause its output (the five
    /// anti-snap patches skip BotMover while an agent executes, see AgentHost.OwnsMover) and resume it by
    /// advancing its corner index past the link. Never calls Stop and never clears the path.
    /// </summary>
    internal static class BotMoverAdapter
    {
        internal const string Id = "botmover";

        internal static bool TryGetPath(BotOwner bot, out AbstractBotPath path, out Vector3[] corners, out int index)
        {
            path = null; corners = null; index = -1;
            try
            {
                var controller = bot?.Mover?.ActualPathController;
                if (controller == null || !controller.HavePath) return false;
                path = controller.CurPath;
                corners = path?._path;
                if (corners == null || corners.Length < 2) return false;
                index = path.CurIndex;
                return true;
            }
            catch { return false; }
        }

        internal static Vector3? Destination(BotOwner bot)
        {
            try { return bot?.Mover?.ActualPathController?.CurPath?.TargetPoint?.Position; }
            catch { return null; }
        }

        /// <summary>The mover keeps the path it had at takeover and continues from the corner after the link.</summary>
        internal static bool AdvanceCorner(BotOwner bot, AbstractBotPath expected, int nextIndex)
        {
            try
            {
                var controller = bot?.Mover?.ActualPathController;
                if (controller == null || !controller.HavePath || !ReferenceEquals(controller.CurPath, expected)) return false;
                if (expected._path == null || nextIndex < 0 || nextIndex >= expected._path.Length) return false;
                expected._curIndex = nextIndex;
                bot.Mover.PositionOnWayInner = bot.Position;
                bot.Mover.IsMoving = false; // the next MovePlayer marks the mover as writing again
                return true;
            }
            catch { return false; }
        }

        /// <summary>Clear the stale "moving" flag so the first real MovePlayer after a resume is visible.</summary>
        internal static void MarkNotMoving(BotOwner bot)
        {
            try { if (bot?.Mover != null) bot.Mover.IsMoving = false; } catch { }
        }

        internal static bool IsWriting(BotOwner bot)
        {
            try { return bot?.Mover != null && bot.Mover.IsMoving && bot.GetPlayer != null && bot.GetPlayer.InputDirection.sqrMagnitude > 0.01f; }
            catch { return false; }
        }
    }
}
