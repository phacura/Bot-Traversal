using Comfort.Common;
using EFT;
using BepInEx.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using BotTraversal.Core;

namespace BotTraversal.Core
{
    // Standalone environment: none of these types references or loads PIT Fireteam.
    internal static class Logger
    {
        internal static ManualLogSource Instance;
        internal static void LogInfo(object value) => Instance?.LogInfo(value);
        internal static void LogRuntimeInfo(object value) => Instance?.LogInfo(value);
        internal static void LogWarning(object value) => Instance?.LogWarning(value);
        internal static void LogError(object value) => Instance?.LogError(value);
    }

    // RC178 (retirement plan, item 6): the PIT environment, its follower records and the PIT command are Core v2's
    // (CoreV2.Host.PitEnvironment / PitFollowerRecord / PitCommand / PitMedical, item 10: BotUpdateHub). The legacy
    // core keeps its old names: these classes forward there, BotFollowerPlayer and FollowerCommandType are aliases
    // (LegacyAliases.cs). They go when the legacy core is removed.
    internal static class FollowerEnvironment
    {
        internal static Player LocalPlayer => global::BotTraversal.CoreV2.Host.PitEnvironment.LocalPlayer;
        internal static bool IsActive => global::BotTraversal.CoreV2.Host.PitEnvironment.IsActive;
        internal static void RegisterCommandProvider(Func<string,int> query) => global::BotTraversal.CoreV2.Host.PitEnvironment.RegisterCommandProvider(query);
        internal static void RegisterPITPassThroughPermission(Func<BotOwner,bool> predicate) => global::BotTraversal.CoreV2.Host.PitEnvironment.RegisterPassThroughPermission(predicate);
        internal static bool PassThroughPermitted(BotOwner bot) => global::BotTraversal.CoreV2.Host.PitEnvironment.PassThroughPermitted(bot);
        internal static void RegisterTeleportObserver(Action<string,Vector3> observer) => global::BotTraversal.CoreV2.Host.PitEnvironment.RegisterTeleportObserver(observer);
        internal static void RegisterGrenadeProvider(Func<BotOwner,bool> isExplicitThrowActive, Func<BotOwner,bool> isTerminal) =>
            global::BotTraversal.CoreV2.Host.PitEnvironment.RegisterGrenadeProvider(isExplicitThrowActive, isTerminal);
        internal static void RegisterSurvivalThreatProvider(Func<BotOwner,string> provider) => global::BotTraversal.CoreV2.Host.PitEnvironment.RegisterSurvivalThreatProvider(provider);
        internal static bool IsPITExplicitGrenadeActive(BotOwner bot) => global::BotTraversal.CoreV2.Host.PitEnvironment.IsExplicitGrenadeActive(bot);
        internal static bool IsPITGrenadeTransactionTerminal(BotOwner bot) => global::BotTraversal.CoreV2.Host.PitEnvironment.IsGrenadeTransactionTerminal(bot);
        internal static bool TryGetImmediateSurvivalThreat(BotOwner bot, out string reason) => global::BotTraversal.CoreV2.Host.PitEnvironment.TryGetImmediateSurvivalThreat(bot, out reason);
        internal static int GetExternalCommand(string profile) => global::BotTraversal.CoreV2.Host.PitEnvironment.GetExternalCommand(profile);
        internal static void PublishTeleport(string profile,Vector3 target) => global::BotTraversal.CoreV2.Host.PitEnvironment.PublishTeleport(profile, target);
        internal static bool Owns(BotOwner bot) => global::BotTraversal.CoreV2.Host.PitEnvironment.Owns(bot);
        internal static System.Collections.Generic.IEnumerable<BotOwner> RegisteredFollowers => global::BotTraversal.CoreV2.Host.PitEnvironment.RegisteredFollowers;
        internal static List<BotOwner> FindFollowers() => global::BotTraversal.CoreV2.Host.PitEnvironment.FindFollowers();
        internal static BotFollowerPlayer Lookup(string id) => global::BotTraversal.CoreV2.Host.PitEnvironment.Lookup(id);
        internal static List<BotFollowerPlayer> GetAll() => global::BotTraversal.CoreV2.Host.PitEnvironment.GetAll();
        internal static void Clear() => global::BotTraversal.CoreV2.Host.PitEnvironment.Clear();
    }
    internal static class BossPlayers
    {
        internal static object Instance => FollowerEnvironment.IsActive ? new object() : null;
        /// <summary>RC172b: a PIT follower the legacy core manages (Core v2's PIT followers are not: FollowerOwnership).</summary>
        internal static bool IsFollower(BotOwner bot) => FollowerEnvironment.Owns(bot) && !global::BotTraversal.CoreV2.Host.FollowerOwnership.IsV2(bot);
        /// <summary>RC172b: any PIT follower of the player, whichever core manages it.</summary>
        internal static bool IsPitFollower(BotOwner bot) => FollowerEnvironment.Owns(bot);
        internal static BotFollowerPlayer GetFollowerByProfileId(string profileId) => FollowerEnvironment.Lookup(profileId);
        internal static List<BotFollowerPlayer> GetFollowersByBoss(string leaderId) =>
            FollowerEnvironment.LocalPlayer?.ProfileId == leaderId ? FollowerEnvironment.GetAll() : new List<BotFollowerPlayer>();
    }
    internal static class BotOwnerUpdateHub
    {
        internal static void Register(string id, Action<BotOwner> callback) => global::BotTraversal.CoreV2.Host.BotUpdateHub.Register(id, callback);
        internal static void Unregister(string id) => global::BotTraversal.CoreV2.Host.BotUpdateHub.Unregister(id);
    }
    // Read-only grenade transaction view. No PIT assembly reference; does not control hands or throws.
    internal static class FollowerGrenadeRuntimeGate
    {
        internal static bool IsExplicitThrowActive(BotOwner bot) =>
            FollowerEnvironment.IsPITExplicitGrenadeActive(bot);

        internal static bool IsCurrentTransactionTerminal(BotOwner bot) =>
            FollowerEnvironment.IsPITGrenadeTransactionTerminal(bot);
    }
    internal static class FollowerNavigationRecoveryRuntime { internal static void ResetRaid() { } }
    internal static class FollowerEvacuationRuntime
    {
        internal static bool IsDeathEvacuating(BotOwner bot) => false;
    }
    internal static class FollowerMedical
    {
        internal static bool IsUsingMedical(BotOwner bot) => global::BotTraversal.CoreV2.Host.PitMedical.IsUsingMedical(bot);
        internal static bool IsHandsInteractionActiveForAuthority(Player player) => global::BotTraversal.CoreV2.Host.PitMedical.IsHandsInteractionActive(player);
    }
    internal static class FollowerRecovery
    {
        internal static void SoftReset(BotOwner bot) { try { bot?.Mover?.BotMoverStop("R1-4C71D8C16DD2",@bot); } catch { } }
    }
    internal static class FollowerStateAuthorityCoordinator
    {
        private static readonly Dictionary<string,(float until,string reason)> Faults = new Dictionary<string,(float,string)>(StringComparer.Ordinal);
        internal static bool HasCombatMovementClaim(BotOwner bot, out string reason)
        {
            reason = "";
            if (bot == null) return false;
            if (bot.Memory?.HaveEnemy == true) { reason = "eftEnemy"; return true; }
            if (bot.Memory?.IsUnderFire == true) { reason = "eftUnderFire"; return true; }
            if (bot.WeaponManager?.Grenades?.ThrowindNow == true || bot.WeaponManager?.Grenades?.ReadyToThrow == true)
                { reason = "eftGrenade"; return true; }
            return false;
        }
        internal static bool HasImmediateCombatThreatClaim(BotOwner bot, out string reason) => HasCombatMovementClaim(bot,out reason);
        internal static void ClearLocomotionFault(BotOwner bot,string reason) { if (!string.IsNullOrEmpty(bot?.ProfileId)) Faults.Remove(bot.ProfileId); }
        internal static void MarkLocomotionFault(BotOwner bot,string reason) { if (!string.IsNullOrEmpty(bot?.ProfileId)) Faults[bot.ProfileId] = (Time.time+8f,reason); }
        internal static bool IsLocomotionFaulted(BotOwner bot,out float remaining,out string reason)
        {
            remaining=0;reason="";
            if (bot == null || !Faults.TryGetValue(bot.ProfileId,out var fault)) return false;
            remaining=Mathf.Max(0,fault.until-Time.time);reason=fault.reason;return remaining>0;
        }
        internal static void ArmFollowRecoveryGrace(BotOwner bot,float seconds,string reason) { }
        internal static bool IsHandsRecoveryGuarded(BotOwner bot,out string reason,out float remaining)
        {
            bool grenade=bot?.WeaponManager?.Grenades?.ThrowindNow == true || bot?.WeaponManager?.Grenades?.ReadyToThrow == true;
            reason=grenade?"activeGrenade":"";remaining=grenade?0.3f:0f;return grenade;
        }
        internal static void EnsureGrenadeHandsRecovery(BotOwner bot,string reason) { /* do not seize foreign hands state */ }
    }
}
