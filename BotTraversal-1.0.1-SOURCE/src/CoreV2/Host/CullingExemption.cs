#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC170b: Adaptive Bot Culling (com.hysocs.adaptivebotculling, "Disable AI" / "Only suppress when culled" /
    /// "Disable body Animator") stops a bot's brain, mover and animator while the bot is culled: out of the
    /// camera's view, hidden by the culling grid, or past the LOD distance. A culled F12 test bot stood still
    /// with a path and full input (raid 20261113-204049: hasPath, not moving, IdlePlayerState, 2.9 - 17 m from the
    /// player) and kept its heading, so a Vault entry was only acquired when the player happened to look at it.
    ///
    /// The exemption follows ABPS' own (its Horde infected): postfixes on the three decisions ABC makes per bot -
    ///   ShouldSuppressAi(Player)          -> false   (brain, BotOwner manual / fixed update, mover)
    ///   IsPlayerCulled(Player)            -> false   (periodic look sensing)
    ///   IsPlayerEffectivelyVisible(Player)-> true    (animator / presentation / audio)
    /// for an F12 test bot, and for any bot whose traversal agent holds its body (a Vault / Climb or a Drop must
    /// finish with a running animator). Renderer culling stays ABC's. The rule is CullingPolicy.Exempt.
    ///
    /// ABC loads after Bot Traversal, so the patch is installed on the first raid frame, not in Awake.
    /// </summary>
    internal static class CullingExemption
    {
        internal const string PluginType = "AdaptiveBotCulling.Plugin";
        internal static readonly string[] SuppressTargets = { "ShouldSuppressAi" };
        internal const string CulledTarget = "IsPlayerCulled";
        internal const string VisibleTarget = "IsPlayerEffectivelyVisible";

        private static Harmony harmony;
        private static bool done;
        internal static bool Present, Installed;
        internal static int PatchedMethods;
        internal static int AiOverrides, CullOverrides, VisibleOverrides, AgentOverrides, FollowerOverrides;

        private sealed class Mark { public int Ai, Cull, Visible; public float Last; }
        private static readonly Dictionary<string, Mark> ByBot = new Dictionary<string, Mark>(StringComparer.Ordinal);

        /// <summary>Called every raid frame; patches once ABC's assembly is loaded (a no-op afterwards).</summary>
        internal static void EnsureInstalled()
        {
            if (done) return;
            done = true;
            try
            {
                Type plugin = TypeLookup.Find(PluginType);   // RC173w rule 1: no type scan
                Present = plugin != null;
                if (!Present) return;
                harmony = harmony ?? new Harmony("bottraversal.cullingexemption");
                foreach (string name in SuppressTargets) PatchedMethods += Patch(plugin, name, nameof(SuppressPostfix));
                PatchedMethods += Patch(plugin, CulledTarget, nameof(CulledPostfix));
                PatchedMethods += Patch(plugin, VisibleTarget, nameof(VisiblePostfix));
                Installed = PatchedMethods > 0;
                Core.Logger.Instance?.LogInfo("[BT] Adaptive Bot Culling present: test bots, bots in a traversal and the player's followers (RC173h) exempt from AI / look / animator culling (" + PatchedMethods + " method(s)); renderer culling left native.");
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT] Adaptive Bot Culling exemption failed: " + e.Message); }
        }

        private static int Patch(Type plugin, string name, string postfix)
        {
            MethodInfo target = AccessTools.Method(plugin, name);
            if (target == null || target.ReturnType != typeof(bool) || target.GetParameters().Length != 1)
            {
                Core.Logger.Instance?.LogWarning("[BT] Adaptive Bot Culling: " + name + "(Player) not found; that part of the exemption is off.");
                return 0;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(CullingExemption), postfix) { priority = Priority.Last });
            return 1;
        }

        internal static void ResetRaid()
        {
            ByBot.Clear();
            AiOverrides = CullOverrides = VisibleOverrides = AgentOverrides = FollowerOverrides = 0;
        }

        /// <summary>Why this player is exempt ("test", "agent") or null.</summary>
        private static string Reason(object arg)
        {
            if (!(arg is Player player) || !player.IsAI) return null;
            BotOwner bot = player.AIData?.BotOwner;
            bool test = TestTools.TestBotRoster.Any && TestTools.TestBotRoster.IsTest(player.ProfileId);
            bool agent = bot != null && Agent.AgentHost.HoldsBody(bot);
            // RC173h: the player's own followers too (they run behind the camera, where ABC stopped their brain and mover)
            return CullingPolicy.Exempt(test, agent) ?? CullingPolicy.Follower(bot != null && Core.BossPlayers.IsPitFollower(bot));
        }

        private static void SuppressPostfix(object __0, ref bool __result)
        {
            if (!__result) return;
            string why = Reason(__0);
            if (why == null) return;
            __result = false; AiOverrides++; Note(__0, why, 0);
        }

        private static void CulledPostfix(object __0, ref bool __result)
        {
            if (!__result) return;
            string why = Reason(__0);
            if (why == null) return;
            __result = false; CullOverrides++; Note(__0, why, 1);
        }

        private static void VisiblePostfix(object __0, ref bool __result)
        {
            if (__result) return;
            string why = Reason(__0);
            if (why == null) return;
            __result = true; VisibleOverrides++; Note(__0, why, 2);
        }

        private static void Note(object arg, string why, int kind)
        {
            if (why == CullingPolicy.ReasonAgent) AgentOverrides++;
            else if (why == CullingPolicy.ReasonFollower) FollowerOverrides++;   // RC173h
            string id = (arg as Player)?.ProfileId;
            if (id == null) return;
            if (!ByBot.TryGetValue(id, out Mark m)) ByBot[id] = m = new Mark();
            if (kind == 0) m.Ai++; else if (kind == 1) m.Cull++; else m.Visible++;
            m.Last = UnityEngine.Time.time;
        }

        /// <summary>Telemetry for one bot: how often ABC wanted to cull it and we kept it running.</summary>
        internal static object Probe(BotOwner bot)
        {
            if (!Present) return null;
            string id = bot?.ProfileId;
            if (id == null || !ByBot.TryGetValue(id, out Mark m)) return new { installed = Installed, ai = 0, cull = 0, visible = 0 };
            return new { installed = Installed, ai = m.Ai, cull = m.Cull, visible = m.Visible, lastAgo = Math.Round(UnityEngine.Time.time - m.Last, 1) };
        }

        internal static object Summary()
            => !Present ? null : (object)new { installed = Installed, methods = PatchedMethods, ai = AiOverrides, cull = CullOverrides, visible = VisibleOverrides, agent = AgentOverrides, follower = FollowerOverrides };
    }

    /// <summary>RC170b: the culling exemption rule (pure).</summary>
    internal static class CullingPolicy
    {
        internal const string ReasonTest = "test";
        internal const string ReasonAgent = "agent";
        internal const string ReasonFollower = "follower";   // RC173h

        /// <summary>An F12 test bot is never culled by AI suppression; nor is a bot whose agent holds its body.</summary>
        internal static string Exempt(bool testBot, bool agentHoldsBody) => testBot ? ReasonTest : agentHoldsBody ? ReasonAgent : null;

        /// <summary>
        /// RC173h (raid 20261119-172209): ABC 1.2.0 ran with "Disable AI" + "Only suppress when culled" + "Disable body
        /// Animator". A follower running behind the player is out of the camera's view - culled: its brain and mover stop
        /// and its animator is off, then it catches up in jumps when seen ("隊友跑步速度變慢和視覺抖動"; 199 brakes with the
        /// input held, the player moving away). The player's own followers are exempt from AI / look / animator culling, as
        /// test bots and bots in a traversal are (renderer culling stays ABC's).
        /// </summary>
        internal static string Follower(bool playerFollower) => playerFollower ? ReasonFollower : null;

        /// <summary>RC173h: the whole rule - test bot, a bot whose agent holds its body, the player's follower.</summary>
        internal static string Exempt(bool testBot, bool agentHoldsBody, bool playerFollower)
            => Exempt(testBot, agentHoldsBody) ?? Follower(playerFollower);
    }
}
