#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Comfort.Common;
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
    ///
    /// RC238 (the next multiplayer raid, 2026-12-08: the notice was given to the bot - "told" - and the client still saw him walk
    /// through the window): the multiplayer mod's bot body overrides the notice with an empty method (only a return), so the
    /// player kind it derives from, whose notice sends the vault to the other games, never ran for a bot. The notice now goes to
    /// the nearest version of it, from the body's own type up, that does something: the body's own when it has one (a later
    /// version of the mod that fills it in is used as it is), else the first base version with a body, called on this body
    /// without the override. No version does anything (single player): nothing is told. And the vault speed the notice carries is
    /// the body's current one, which the game sets only a frame later when the Vault / Climb state begins (0 before the body's
    /// first vault, an animation at speed 0 on the observers): the game's own speed rule for this vault (its Vault or Climb speed
    /// range, the learned height, the body's pose and weight) sets it first, as the state's start will set it again.
    /// </summary>
    internal static class VaultNoticePolicy
    {
        internal const string Told = "told", NoPlayer = "noPlayer", NoField = "noField", Fault = "fault";

        /// <summary>RC238: told by a base version of the notice (the body's own is empty); no version does anything.</summary>
        internal const string ToldBase = "toldBase", Silent = "silent";

        /// <summary>
        /// RC238: which version of the notice tells, from the body's own type up (index 0) to the game's player: the first that does
        /// something; -1 when none does.
        /// </summary>
        internal static int Sender(IList<bool> emptyFromOwnType)
        {
            if (emptyFromOwnType == null) return -1;
            for (int i = 0; i < emptyFromOwnType.Count; i++) if (!emptyFromOwnType[i]) return i;
            return -1;
        }

        /// <summary>RC238: a method body that does nothing - only no-ops and one return. An unknown body (null) is not empty.</summary>
        internal static bool EmptyBody(byte[] il)
        {
            if (il == null || il.Length == 0 || il[il.Length - 1] != 0x2A) return false;
            for (int i = 0; i < il.Length - 1; i++) if (il[i] != 0x00) return false;
            return true;
        }

        /// <summary>RC238: the outcome for the version that tells.</summary>
        internal static string Outcome(int sender) => sender < 0 ? Silent : sender == 0 ? Told : ToldBase;

        /// <summary>RC238: the vault speed is set (the game's own rule) only when a version of the notice sends it.</summary>
        internal static bool SetsSpeed(int sender) => sender >= 0;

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
        internal static int BaseNotices, Silents, SpeedsSet, SpeedFaults;   // RC238
        internal static float LastSpeed = -1f;
        internal static string SenderType;

        /// <summary>RC238: the version of the notice a body type uses (Index of <see cref="VaultNoticePolicy.Sender"/>).</summary>
        private struct NoticeSender
        {
            internal int Index;
            internal Action<Player> Call;   // null: the plain (virtual) call
            internal string DeclaringType;
        }

        private static readonly Dictionary<Type, NoticeSender> Senders = new Dictionary<Type, NoticeSender>();

        /// <summary>RC238: the body type's versions of the notice, own type first, each read for a body that does nothing.</summary>
        private static NoticeSender SenderOf(Type type)
        {
            if (Senders.TryGetValue(type, out NoticeSender known)) return known;
            var s = new NoticeSender { Index = 0 };
            try
            {
                var versions = new List<MethodInfo>();
                var empty = new List<bool>();
                for (Type t = type; t != null && typeof(Player).IsAssignableFrom(t); t = t.BaseType)
                {
                    MethodInfo m = t.GetMethod(nameof(Player.OnVaulting), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                    if (m == null) continue;
                    versions.Add(m);
                    empty.Add(VaultNoticePolicy.EmptyBody(m.GetMethodBody()?.GetILAsByteArray()));
                }
                s.Index = VaultNoticePolicy.Sender(empty);
                if (s.Index >= 0) s.DeclaringType = versions[s.Index].DeclaringType?.Name;
                if (s.Index > 0) s.Call = Direct(versions[s.Index]);
            }
            catch (Exception ex) { s = new NoticeSender { Index = 0 }; LastError = ex.GetType().Name + ": " + ex.Message; }
            Senders[type] = s;
            return s;
        }

        /// <summary>RC238: a call of exactly this version on the body (not the body's own override).</summary>
        private static Action<Player> Direct(MethodInfo m)
        {
            var dm = new DynamicMethod("BtVaultNotice", typeof(void), new[] { typeof(Player) }, typeof(VaultNotice).Module, true);
            ILGenerator il = dm.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Castclass, m.DeclaringType);
            il.Emit(OpCodes.Call, m);
            il.Emit(OpCodes.Ret);
            return (Action<Player>)dm.CreateDelegate(typeof(Action<Player>));
        }

        /// <summary>RC238: the game's own vault speed for this Vault / Climb, read by the notice (the state's start sets it again).</summary>
        private static void SetSpeed(Player player, bool climb)
        {
            try
            {
                MovementContext mc = player.MovementContext;
                var moves = Singleton<GlobalConfiguration>.Instance?.VaultingSettings?.MovesSettings;
                if (mc == null || moves == null) return;
                Vector2 range = climb ? moves.ClimbSettings.SpeedRange : moves.VaultSettings.SpeedRange;
                mc.SetVaultingSpeed(range, (EVaultingStrategy)VaultNoticePolicy.Strategy(climb));
                LastSpeed = mc.VaultingSpeed;
                SpeedsSet++;
            }
            catch (Exception ex) { SpeedFaults++; LastError = ex.GetType().Name + ": " + ex.Message; }
        }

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
                NoticeSender s = SenderOf(player.GetType());   // RC238: the version of the notice that does something
                PlayerType = player.GetType().Name;
                SenderType = s.DeclaringType;
                if (VaultNoticePolicy.SetsSpeed(s.Index)) SetSpeed(player, climb);   // RC238: before the notice reads it
                string outcome = VaultNoticePolicy.Outcome(s.Index);
                if (s.Call != null) s.Call(player);   // RC238: a base version, on this body without its empty override
                else player.OnVaulting();
                if (outcome == VaultNoticePolicy.Silent) Silents++;
                else { Notices++; if (outcome == VaultNoticePolicy.ToldBase) BaseNotices++; }
                return outcome;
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

        /// <summary>RC238: which version of the notice told, the silent ones and the vault speed set before it.</summary>
        internal static object SenderSummary() => new
        {
            baseNotices = BaseNotices, silent = Silents, senderType = SenderType, speedsSet = SpeedsSet, speedFaults = SpeedFaults,
            lastSpeed = LastSpeed < 0f ? (double?)null : Math.Round(LastSpeed, 3)
        };
    }
}
