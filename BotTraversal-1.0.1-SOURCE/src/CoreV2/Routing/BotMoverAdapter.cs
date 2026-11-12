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

        internal const float RelinkRadius = 2f;

        /// <summary>
        /// RC168d: re-anchor BotMover's NavMesh link at the body before it runs again. While an agent holds the
        /// bot the anti-snap patches skip BotMover, so its last good link (_prevSuccessLinkedFrom) is still the
        /// point before the corridor. On its first frame back, method_12 sees the body more than 0.3 m from that
        /// point and puts it back there (RC168c raid: #157 crossed uphill, then pulled 3.7 m back down), and a
        /// failed cast teleports next to that point (FindBetterPosition). Same fields BotMover writes itself
        /// after a successful SetPlayerToNavMesh. Returns false when no NavMesh is within RelinkRadius.
        /// </summary>
        internal static bool Relink(BotOwner bot, out float gap)
        {
            gap = -1f;
            try
            {
                BotMover m = bot?.Mover;
                if (m == null || !TryPosition(bot, out Vector3 body)) return false;
                if (!UnityEngine.AI.NavMesh.SamplePosition(body, out UnityEngine.AI.NavMeshHit hit, RelinkRadius, UnityEngine.AI.NavMesh.AllAreas)) return false;
                gap = Vector3.Distance(hit.position, body);
                float now = Time.time;
                m._prevSuccessLinkedFrom = hit.position;
                m._prevPosLinkedTime = now;
                m._linkedToNavmeshInitially = true;
                m._lastGoodCastPoint = hit.position;
                m._lastGoodCastPointTime = now;
                m._allowTeleport = false;
                m.PositionOnWayInner = body;
                try { m.LocalAvoidance?.DropOffset(); } catch { }
                return true;
            }
            catch { return false; }
        }

        /// <summary>RC168d diagnostics: BotMover's last good link relative to the body.</summary>
        internal static object LinkState(BotOwner bot)
        {
            try
            {
                BotMover m = bot?.Mover;
                if (m == null || !TryPosition(bot, out Vector3 body)) return null;
                Vector3 l = m._prevSuccessLinkedFrom;
                return new
                {
                    linkedFrom = new { x = Math.Round(l.x, 2), y = Math.Round(l.y, 2), z = Math.Round(l.z, 2) },
                    distance = Math.Round(Vector3.Distance(l, body), 2),
                    linkedAgo = Math.Round(Time.time - m._prevPosLinkedTime, 2),
                    hasPath = m.HasPathAndNoComplete, allowTeleport = m._allowTeleport
                };
            }
            catch { return null; }
        }

        /// <summary>RC168d: the body position, or false when the bot or its transform is already destroyed.</summary>
        internal static bool TryPosition(BotOwner bot, out Vector3 position)
        {
            position = default(Vector3);
            try
            {
                if (bot == null || bot.GetPlayer == null) return false;
                position = bot.Position;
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
