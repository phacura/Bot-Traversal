#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC178 (retirement plan, item 6): the PIT environment is Core v2's. It holds the optional providers a companion
    /// plugin registers (the PIT command, the F12 pass-through permission, the teleport observer, the grenade and survival
    /// facts), the raid's follower registry and its records. None of these references or loads PIT Fireteam; the providers
    /// carry facts, not PIT types or engine control.
    /// The legacy core reaches all of it through its old names (FollowerEnvironment, BossPlayers, FollowerMedical
    /// forward here; BotFollowerPlayer and FollowerCommandType are aliases of PitFollowerRecord and PitCommand), so the
    /// legacy call sites stay as they are until the legacy core is removed. Behaviour unchanged: the bodies are the
    /// legacy ones, the log lines the same.
    /// </summary>
    internal static class PitEnvironment
    {
        internal static Player LocalPlayer => Singleton<GameWorld>.Instance?.MainPlayer;
        internal static bool IsActive => LocalPlayer?.HealthController?.IsAlive == true;
        private static readonly Dictionary<string, PitFollowerRecord> Members = new Dictionary<string, PitFollowerRecord>(StringComparer.Ordinal);
        private static readonly List<string> Stale = new List<string>();
        private static Func<string, int> publishedCommand;
        private static Func<BotOwner, bool> explicitGrenadeThrowActive;
        private static Func<BotOwner, bool> grenadeTransactionTerminal;
        private static Func<BotOwner, string> immediateSurvivalThreat;
        private static Func<BotOwner, bool> pitPassThroughPermission;
        private static Action<string, Vector3> teleportStarted;

        // ---- providers (optional; registered by any companion plugin, whose types are never referenced) ----------------
        internal static void RegisterCommandProvider(Func<string, int> query) { publishedCommand = query; }

        /// <summary>Optional F12 pass-through compatibility: BT stays the sole collision-pair owner.</summary>
        internal static void RegisterPassThroughPermission(Func<BotOwner, bool> predicate) { pitPassThroughPermission = predicate; }

        internal static bool PassThroughPermitted(BotOwner bot)
        {
            try { return pitPassThroughPermission?.Invoke(bot) ?? true; }
            catch (Exception ex) { V2Log.Warning("PIT pass-through provider failed: " + ex.Message); return false; }
        }

        internal static void RegisterTeleportObserver(Action<string, Vector3> observer) { teleportStarted = observer; }

        /// <summary>PIT keeps the grenade transaction; BT only reads whether one is running and whether it ended.</summary>
        internal static void RegisterGrenadeProvider(Func<BotOwner, bool> isExplicitThrowActive, Func<BotOwner, bool> isTerminal)
        {
            explicitGrenadeThrowActive = isExplicitThrowActive;
            grenadeTransactionTerminal = isTerminal;
        }

        internal static void RegisterSurvivalThreatProvider(Func<BotOwner, string> provider) { immediateSurvivalThreat = provider; }

        internal static bool IsExplicitGrenadeActive(BotOwner bot)
        {
            try { return explicitGrenadeThrowActive?.Invoke(bot) == true; }
            catch (Exception ex) { V2Log.Warning("Grenade provider failed: " + ex.Message); return false; }
        }

        internal static bool IsGrenadeTransactionTerminal(BotOwner bot)
        {
            try { return grenadeTransactionTerminal?.Invoke(bot) == true; }
            catch (Exception ex) { V2Log.Warning("Grenade terminal provider failed: " + ex.Message); return false; }
        }

        internal static bool TryGetImmediateSurvivalThreat(BotOwner bot, out string reason)
        {
            reason = string.Empty;
            try { reason = immediateSurvivalThreat?.Invoke(bot) ?? string.Empty; }
            catch (Exception ex) { V2Log.Warning("Survival provider failed: " + ex.Message); }
            return reason.Length > 0;
        }

        internal static int GetExternalCommand(string profile)
        {
            try { return publishedCommand?.Invoke(profile) ?? 0; } catch { return 0; }
        }

        internal static void PublishTeleport(string profile, Vector3 target)
        {
            try { teleportStarted?.Invoke(profile, target); } catch (Exception e) { V2Log.Warning("Teleport observer: " + e.Message); }
        }

        // ---- the raid's follower registry -------------------------------------------------------------------------------
        /// <summary>Any PIT follower of the player, whichever core manages it (PitFollowers.IsPit).</summary>
        internal static bool Owns(BotOwner bot) => PitFollowers.IsPit(bot);

        internal static IEnumerable<BotOwner> RegisteredFollowers => Members.Values.Select(x => x.GetBot());

        /// <summary>The player's live PIT followers this frame; registers new ones, drops the dead and the gone.</summary>
        internal static List<BotOwner> FindFollowers()
        {
            var bots = new List<BotOwner>();
            var world = Singleton<GameWorld>.Instance;
            var players = world?.AllAlivePlayersList;
            if (players == null) { Members.Clear(); return bots; }
            var alive = new HashSet<string>(StringComparer.Ordinal);
            foreach (Player player in players)
            {
                BotOwner bot = player?.AIData?.BotOwner;
                if (!Owns(bot) || string.IsNullOrEmpty(bot.ProfileId) || !alive.Add(bot.ProfileId)) continue;
                bots.Add(bot);
                if (!Members.ContainsKey(bot.ProfileId)) Members[bot.ProfileId] = new PitFollowerRecord(bot);
                FollowerOwnership.Note(bot);   // RC172b: the first sight decides the core
            }
            Stale.Clear();
            foreach (var kv in Members)
            {
                if (!alive.Contains(kv.Key)) Stale.Add(kv.Key);
                else { bool _ = kv.Value.IsTeleportStabilizing; }
            }
            foreach (string key in Stale) Members.Remove(key);
            return bots;
        }

        internal static PitFollowerRecord Lookup(string id) => !string.IsNullOrEmpty(id) && Members.TryGetValue(id, out var v) ? v : null;
        internal static List<PitFollowerRecord> GetAll() => Members.Values.ToList();
        internal static void Clear() { Members.Clear(); }
    }

    /// <summary>RC178 (item 6): the PIT command a companion plugin publishes (the legacy name FollowerCommandType is an alias).</summary>
    internal enum PitCommand { None = 0, HoldPosition, MoveToPoint, ComeCloser,
        RegroupNearBoss, TakeLootItem, OpenDoor, TakeBodyGear, PushEnemy, SuppressEnemy,
        NeedSniper, CombatComeToBossCover, CombatMoveToPointTactical, TakeContainerLoot }

    /// <summary>
    /// RC178 (item 6): one registered PIT follower: its teleport grace and its PIT command (the legacy name
    /// BotFollowerPlayer is an alias). The grace's one BotMover pause release still goes through the legacy writer
    /// authority's reviewed site; that authority is retirement item 4 (RC179), and only this line changes then.
    /// </summary>
    internal sealed class PitFollowerRecord
    {
        private readonly BotOwner bot;
        private float stabilizationUntil;
        private bool pausedByUs;
        internal PitFollowerRecord(BotOwner owner) { bot = owner; }
        internal BotOwner GetBot() => bot;
        internal bool IsTeleportStabilizing
        {
            get
            {
                if (stabilizationUntil > 0 && Time.time >= stabilizationUntil)
                {
                    stabilizationUntil = 0;
                    if (pausedByUs && bot?.Mover != null) { Core.FollowerControlBackend.SetBotMoverPause(bot.Mover, "R1-5C974F062F72", null, false); pausedByUs = false; }
                }
                return stabilizationUntil > Time.time;
            }
        }
        internal bool LastTeleportTransactionSucceeded => !IsTeleportStabilizing;
        internal string LastTeleportTransactionResult => IsTeleportStabilizing ? "pending" : "standaloneGraceEnded";
        internal bool HasCombatHandoffSignal => bot?.Memory?.HaveEnemy == true;
        internal void BeginTeleportGrace(Vector3 target)
        {
            stabilizationUntil = Time.time + 1.25f;
            pausedByUs = true;
            PitEnvironment.PublishTeleport(bot?.ProfileId, target);
        }
        internal bool TryPeekActiveCommand(out PitCommand command, out Vector3 target, out float untilTime)
        {
            command = PitCommand.None; target = default; untilTime = 0;
            int externalCommand = PitEnvironment.GetExternalCommand(bot?.ProfileId);
            if (PitCommandPolicy.IsKnown(externalCommand))
            {
                command = (PitCommand)externalCommand;
                untilTime = Time.time + 0.20f;
                return true;
            }
            // Third-party command APIs are not standardized: never guess one from a class name.
            return false;
        }
    }

    /// <summary>RC178 (item 6, pure): which published command numbers are a PIT command (0 is none; past the last is unknown).</summary>
    internal static class PitCommandPolicy
    {
        internal static bool IsKnown(int command) => command > 0 && command <= (int)PitCommand.TakeContainerLoot;
    }

    /// <summary>
    /// RC178 (item 6): the follower is busy with its hands (a medical, food or injector item, or a medical body state),
    /// told by the hands controller's and the state's type names. The legacy FollowerMedical forwards here.
    /// </summary>
    internal static class PitMedical
    {
        internal static bool IsUsingMedical(BotOwner bot) => IsHandsInteractionActive(bot?.GetPlayer);

        internal static bool IsHandsInteractionActive(Player player)
        {
            if (player == null) return false;
            try
            {
                var property = player.GetType().GetProperty("HandsController");
                object hands = property?.GetValue(player, null);
                if (PitMedicalPolicy.HandsBusy(hands?.GetType().Name ?? "")) return true;
                return PitMedicalPolicy.StateBusy(player.CurrentStateName.ToString());
            }
            catch { return false; }
        }
    }

    /// <summary>RC178 (item 6, pure): the hands / state names that mean a medical or consumable interaction.</summary>
    internal static class PitMedicalPolicy
    {
        private static readonly string[] HandsNames = { "Med", "Heal", "Surg", "Injector", "Food" };
        private static readonly string[] StateNames = { "Medical", "Heal", "Surgery" };

        internal static bool HandsBusy(string handsType) => ContainsAny(handsType, HandsNames);
        internal static bool StateBusy(string state) => ContainsAny(state, StateNames);

        private static bool ContainsAny(string text, string[] names)
        {
            text = text ?? "";
            foreach (string n in names) if (text.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
