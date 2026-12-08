#nullable disable
using System;
using System.Reflection;
using EFT;
using EFT.Vaulting;
using UnityEngine;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC237 (a multiplayer raid on a headless host, 2026-12-08): a bot crossed a window Vault link on the host - EFT's own Vault state,
    /// crossed in 3.7 s - but the player on the client saw him walk through the window. EFT's own vault (MovementContext.TryVaulting)
    /// ends with Player.OnVaulting(), the game's notice that a vault began; a multiplayer mod tells the other games there (it sends the
    /// vault's strategy and parameters, and the observers play the same Vault or Climb). Bot Traversal starts the vault itself
    /// (the learned parameters straight into the animator, no TryVaulting), so the notice was never given and the observers only saw
    /// the body's position move over the obstacle. Bot Traversal now gives the game's notice right after its own start, with the
    /// player's vault parameters set to the link's learned ones for the call (the game's own parameters only describe what its
    /// detector last saw in front of the body) and put back at once. In single player the game's notice does nothing.
    /// The other actions Bot Traversal drives reach the other games without a notice of their own (checked against the game and
    /// the multiplayer mod): position, rotation, sprint, pose and EFT's own jump travel with the body's state every tick, a door is
    /// started the same way the game's own bots start it and opened through the game's interaction, and a teleport is a position.
    /// </summary>
    internal static class VaultNoticePolicy
    {
        internal const string Told = "told", NoPlayer = "noPlayer", NoField = "noField", Fault = "fault";

        /// <summary>The game's vault strategy number: Vault 1, Climb 2 (0 is none, which observers would play as nothing).</summary>
        internal static int Strategy(bool climb) => climb ? 2 : 1;

        /// <summary>The player's vault parameters are found by their type: used only when exactly one field has it.</summary>
        internal static bool Picks(int fieldsOfType) => fieldsOfType == 1;

        /// <summary>The point told for the vault: the learned one, else where the body stands.</summary>
        internal static bool UsesLearnedPoint(float learnedX) => !float.IsNaN(learnedX) && !float.IsInfinity(learnedX);
    }

    /// <summary>RC237: the link's learned Vault / Climb as the game's vault parameters, for the length of the notice.</summary>
    internal sealed class LearnedVaultParameters : IVaultingParameters
    {
        private readonly EVaultingStrategy strategy;
        private readonly float height, length, behind, forward;
        private readonly Vector3 point;

        internal LearnedVaultParameters(bool climb, Vector3 point, float height, float length, float behind, float forward)
        {
            strategy = (EVaultingStrategy)VaultNoticePolicy.Strategy(climb);
            this.point = point; this.height = height; this.length = length; this.behind = behind; this.forward = forward;
        }

        public float VaultingLength => length;
        public float VaultingHeight => height;
        public float BehindObstacleRatio => behind;
        public float AbsoluteForwardVelocity => forward;
        public Vector3 MaxWeightPointPosition => point;
        public EVaultingStrategy GetVaultingStrategy() => strategy;
        public EVaultingStrategy GetAutoVaultingStrategy() => EVaultingStrategy.None;
    }

    /// <summary>RC237: the game's vault notice for a vault Bot Traversal started (<see cref="VaultNoticePolicy"/>).</summary>
    internal static class VaultNotice
    {
        private static FieldInfo field;
        private static bool resolved;

        internal static int Notices, NoFields, Faults;
        internal static string LastError, PlayerType;

        /// <summary>Gives the game's notice; returns "told", "noPlayer", "noField" or "fault". Never throws.</summary>
        internal static string Tell(Player player, bool climb, Vector3 learnedPoint, float height, float length, float behind, float forward)
        {
            if (player == null) return VaultNoticePolicy.NoPlayer;
            FieldInfo f = Field();
            if (f == null) { NoFields++; return VaultNoticePolicy.NoField; }
            object before = null;
            bool swapped = false;
            try
            {
                Vector3 point = VaultNoticePolicy.UsesLearnedPoint(learnedPoint.x) ? learnedPoint : player.Position;
                before = f.GetValue(player);
                f.SetValue(player, new LearnedVaultParameters(climb, point, height, length, behind, Mathf.Max(0f, forward)));
                swapped = true;
                player.OnVaulting();
                Notices++;
                PlayerType = player.GetType().Name;
                return VaultNoticePolicy.Told;
            }
            catch (Exception ex)
            {
                Faults++;
                LastError = ex.GetType().Name + ": " + ex.Message;
                return VaultNoticePolicy.Fault;
            }
            finally
            {
                if (swapped) { try { f.SetValue(player, before); } catch { } }
            }
        }

        /// <summary>The player's vault parameters field, by its type (no name), on the player type or a base of it.</summary>
        private static FieldInfo Field()
        {
            if (resolved) return field;
            resolved = true;
            try
            {
                FieldInfo found = null;
                int count = 0;
                for (Type t = typeof(Player); t != null && t != typeof(object); t = t.BaseType)
                    foreach (FieldInfo fi in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (fi.FieldType == typeof(IVaultingParameters)) { found = fi; count++; }
                field = VaultNoticePolicy.Picks(count) ? found : null;
            }
            catch (Exception ex) { field = null; LastError = ex.GetType().Name + ": " + ex.Message; }
            return field;
        }

        internal static object Summary() => new { notices = Notices, noField = NoFields, faults = Faults, lastError = LastError, playerType = PlayerType, field = resolved ? (field != null) : (bool?)null };
    }
}
