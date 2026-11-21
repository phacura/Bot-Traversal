#nullable disable
using System;
using System.Reflection;
using EFT;
using HarmonyLib;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC173v rule 1 (raid 20261121-103534: four watchdog teleports, all of a follower its own AI held in place after a
    /// fight - Chris / Knight / Leon at 447.9 s in PIT's CombatPostCombatLingerAction, SAIN's follower combat and EFT's
    /// PatrolCombatWaitAction while the player sprinted off, Knight at 722.5 s in PIT's CombatHoldPositionAction between two
    /// heals). BT's combat test (EFT memory: an enemy, under fire, a grenade, a survival threat) had already ended there,
    /// but the bot's own brain had not gone back to following. The eight-second guarantee is for a follower that tries to
    /// follow and cannot: while the follower's active brain logic is anything but PIT's own follow action, the wait is soft
    /// (LivenessPolicy: counted only after 20 s), so BT never teleports a bot out of a fight, a linger, a hold or a heal its
    /// own AI is running, and still rescues one stuck there for good. Unknown (no BigBrain API or no PIT follow action found):
    /// no exemption, the RC164 behaviour. Pure.
    /// </summary>
    internal static class OwnLogicPolicy
    {
        internal const string Follow = "follow", Unknown = "unknown", Native = "native";

        /// <summary>What drives the follower: Follow (PIT's follow action), Unknown, Native (no custom logic active) or the logic's type name.</summary>
        internal static string Classify(bool apiFound, bool followTypeFound, bool hasLogic, bool isFollow, string logicTypeName)
        {
            if (!apiFound || !followTypeFound) return Unknown;
            if (!hasLogic) return Native;
            if (isFollow) return Follow;
            return string.IsNullOrEmpty(logicTypeName) ? Native : logicTypeName;
        }

        /// <summary>True when the follower's own AI runs something other than following (and it is known).</summary>
        internal static bool OwnAi(string logic) => logic != null && logic != Follow && logic != Unknown;

        /// <summary>The watchdog exemption with the own-AI rule: none becomes soft while the own AI runs (2 hard, 1 soft, 0 none).</summary>
        internal static int WithOwnLogic(int exemption, string logic) => exemption == 0 && OwnAi(logic) ? 1 : exemption;
    }

    /// <summary>
    /// RC173v: the follower's active BigBrain logic. BrainManager.GetActiveLogic is found by name and shape (public static,
    /// one BotOwner parameter, returns object) and PIT's follow action by its type name, as the RC171b follow gait does;
    /// no version of BigBrain or PIT is pinned. Missing either: Unknown.
    /// </summary>
    internal static class OwnLogic
    {
        private static bool resolved;
        private static Func<BotOwner, object> activeLogic;
        private static Type followAction;
        internal static int Lookups, Faults, WatchdogSoft;

        internal static bool Available { get { Resolve(); return activeLogic != null && followAction != null; } }

        private static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            try
            {
                Type brains = global::BotTraversal.CoreV2.Host.TypeLookup.Find("DrakiaXYZ.BigBrain.Brains.BrainManager");   // RC173w rule 1: no type scan
                if (brains != null)
                    foreach (MethodInfo m in brains.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (m.Name != "GetActiveLogic" || m.ReturnType != typeof(object)) continue;
                        ParameterInfo[] ps = m.GetParameters();
                        if (ps.Length != 1 || ps[0].ParameterType != typeof(BotOwner)) continue;
                        activeLogic = (Func<BotOwner, object>)Delegate.CreateDelegate(typeof(Func<BotOwner, object>), m, false);
                        if (activeLogic != null) break;
                    }
                followAction = global::BotTraversal.CoreV2.Host.TypeLookup.Find("pitTeam.BigBrain.Actions.FollowAction");   // RC173w rule 1
            }
            catch { activeLogic = null; }
        }

        /// <summary>What drives the bot now (OwnLogicPolicy.Classify).</summary>
        internal static string Of(BotOwner bot)
        {
            Resolve();
            if (bot == null || activeLogic == null || followAction == null) return OwnLogicPolicy.Unknown;
            object logic;
            try { logic = activeLogic(bot); Lookups++; }
            catch { Faults++; return OwnLogicPolicy.Unknown; }
            return OwnLogicPolicy.Classify(true, true, logic != null, logic != null && followAction.IsInstanceOfType(logic), logic?.GetType().Name);
        }

        internal static void ResetRaid() { Lookups = Faults = WatchdogSoft = 0; }

        internal static object Summary() => new { available = Available, lookups = Lookups, faults = Faults, watchdogSoft = WatchdogSoft };
    }
}
