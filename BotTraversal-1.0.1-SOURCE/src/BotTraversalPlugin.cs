using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using BotTraversal.Core;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal
{
    [BepInPlugin("bottraversal.standalone", "Bot Traversal", "1.0.1")]
    [BepInDependency("xyz.pit.fireteam", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class BotTraversalPlugin : BaseUnityPlugin
    {
        internal static ConfigEntry<bool> TraversalEnabled;
        internal static ConfigEntry<bool> PassThroughEnabled;
        internal static ConfigEntry<bool> DebugLogEnabled;
        internal static ConfigEntry<DiagnosticDetail> DebugLogDetail;
        internal static ConfigEntry<bool> DebugOverlayEnabled;
        internal static ConfigEntry<float> MovingFollowDistance;
        internal static ConfigEntry<global::BotTraversal.CoreV2.Crowd.YieldMode> CollisionYield;
        internal static ConfigEntry<float> CollisionYieldDistance;
        internal static ConfigEntry<bool> PrivateNavMeshLinks;
        internal static ConfigEntry<global::BotTraversal.CoreV2.Host.CoreScope> CoreV2Scope;
        internal static ConfigEntry<bool> GeneralCombatLinks;   // RC173
        internal static ConfigEntry<float> GeneralRange;        // RC173e
        internal static ConfigEntry<int> GeneralMaxBots;        // RC173e
        internal static ConfigEntry<global::BotTraversal.CoreV2.Host.PitFollowerCore> PitFollowersCore;   // RC172b
        internal static ConfigEntry<bool> DebugNavMeshChanged;   // RC174: NavMeshWatch treats the NavMesh as changed (testing)
        internal static ConfigEntry<global::BotTraversal.CoreV2.Follow.CaptureSource> DemoCapture;   // RC185: who records the player's demonstrations
        internal static readonly global::BotTraversal.CoreV2.TestTools.TestToolsOptions TestTools = new global::BotTraversal.CoreV2.TestTools.TestToolsOptions();
        internal static bool LegacyPITCompatibilityEnabled => true;
        internal static string DataRoot;
        private GenericSoftCollision collisions;
        private string map;
        private bool active;
        private float nextScan;
        private List<BotOwner> followers = new List<BotOwner>();
        private static ConfigDescription F12(string description, string label, int order) =>
            new ConfigDescription(description, null, new ConfigurationManagerAttributes { DispName = label, Order = order });
        /// <summary>
        /// RC173e1: RC173e's F12 key "07c ... 0 = ..." held '=', which BepInEx refuses in a config key (ConfigDefinition:
        /// = \n \t \\ " ' [ ]). Config.Bind threw in Awake and BepInEx logged nothing: the rest of the start-up (07d - 11,
        /// the test tools section, every Harmony patch, the data folders, the diagnostics) never ran - the mod was dead, the F12
        /// test tools were gone and no log was written. A start-up failure is logged now, and QA checks every key.
        /// </summary>
        private void Awake()
        {
            Core.Logger.Instance = Logger;
            global::BotTraversal.CoreV2.Diagnostics.V2Log.Instance = Logger;   // RC177: Core v2's own output, the same source
            try { Startup(); }
            catch (Exception e) { Logger.LogError("[BT] Bot Traversal start-up failed - the mod is not running: " + e); }
        }

        private void Startup()
        {
            Logger.LogInfo("Bot Traversal 1.0.1 loaded: V2-RC188-SPT416");
            TraversalEnabled = Config.Bind("Bot Traversal", "01 Traversal功能", true,
                F12("Enable full Traversal, including learned routes, off-NavMesh movement, Vault, Jump, Climb, WalkThrough and DropDown.", "01 Traversal", -1));
            PassThroughEnabled = Config.Bind("Bot Traversal", "02 友軍互相穿透", true,
                F12("Allow registered friendly bots to pass through the player and one another. Friendly mover repulsion is disabled. Stationary overlaps gently push the local player away. When off, shared traversal entries are queued.", "02 Friendly Pass-Through", -2));
            DebugLogEnabled = Config.Bind("Bot Traversal", "03 Debug Log寫入", false,
                F12("Write detailed JSONL Traversal diagnostics. This can generate large log files.", "03 Debug Logging", -3));
            DebugLogDetail = Config.Bind("Bot Traversal", "04 Debug Log詳細度", DiagnosticDetail.Decision,
                F12("JSONL detail level. Summary: outcomes, stalls and KPI only. Decision (default): all decisions except high-volume per-frame confirmations. Trace: everything plus a 20Hz motion trace (large files).", "04 Debug Log Detail", -4));
            DebugOverlayEnabled = Config.Bind("Bot Traversal", "05 除錯疊加層", false,
                F12("Draw an on-screen overlay above each follower: movement owner, traversal stage, speed, leader distance, active zero-input writer, mover destination and current entry/exit.", "05 Debug Overlay", -5));
            MovingFollowDistance = Config.Bind("Bot Traversal", "06 移動中跟隨距離", 5f,
                new ConfigDescription("While you keep moving, followers inside PIT's follow radius keep chasing until they are this close (metres), instead of stopping. Also removes the stop right after a traversal action. 0 = original PIT behaviour.",
                    new AcceptableValueRange<float>(0f, 12f), new ConfigurationManagerAttributes { DispName = "06 Moving Follow Distance", Order = -6 }));
            CollisionYield = Config.Bind("Bot Traversal", "09 碰撞讓位", global::BotTraversal.CoreV2.Crowd.YieldMode.PlayerAndFollowers,
                F12("Only when 02 Friendly Pass-Through is off. An idle follower that you (or another follower) bump into, or are about to walk into, steps 0.8-1.5 m aside or back. Off / PlayerOnly / PlayerAndFollowers. Followers that are traversing, queued, recovering, in combat or under a command other than Hold never step aside.", "09 Collision Yield", -9));
            PrivateNavMeshLinks = Config.Bind("Bot Traversal", "08 私有 NavMesh Link", true,
                F12("Core v2 private NavMesh links (RC166 observation mode): learned traversal edges are published as NavMesh links that no bot can see; BT only measures how follower paths would change and watches for leaks. Turning this off removes every link at once.", "08 Private NavMesh Links", -8));
            CoreV2Scope = Config.Bind("Bot Traversal", "07 Core v2 範圍", global::BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly,
                F12("Which bots Core v2 drives (RC168). Off: none (links stay in observation mode). TestBotsOnly: F12 test bots driven by BotMover may use the learned Walk links (WalkThrough, PhysicalCorridor) and, RC169, Drop links (DropDown) and, RC170, Vault/Climb links (VaultClimb) - their agent crosses the link, queues when another bot holds it, and hands the bot back. ORBIT-driven bots and all other bots are never affected; PIT followers only through 11 PIT Followers Core (RC172b). RC173 AllNonPit: also every other bot that is not a PIT follower, within 07c (RC173e: the whole map by default), the nearest 07d (40 by default) - its own BotMover moves (EFT, QuestingBots, LootingBots, ORBIT native mover) may plan over the links and its agent crosses them; SAIN / ORBIT movement pauses while BT holds the body; never teleported (a stranded bot is released and that link is avoided by these bots for the raid); not in a fight unless 07b is on. If SAIN or ORBIT is installed and its pause hook is not found, no general bot sees a link.", "07 Core v2 Scope", -7));
            GeneralCombatLinks = Config.Bind("Bot Traversal", "07b 一般 Bot 戰鬥中使用 link", false,
                F12("RC173, with 07 = AllNonPit: general bots in a fight may plan their own moves over the links too. Off (default): a bot with an enemy plans on the plain NavMesh (SAIN combat movement never sees a link either way).", "07b General Bots In Combat", -7));
            GeneralRange = Config.Bind("Bot Traversal", "07c 一般 Bot 範圍（公尺，0 為整張地圖）", global::BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultRangeMetres,
                new ConfigDescription("RC173e, with 07 = AllNonPit: only general bots within this distance of you get a Core v2 agent. 0 (default) = every bot on the map. RC173 - RC173d used 150.",
                    new AcceptableValueRange<float>(0f, global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MaxRangeSettingMetres), new ConfigurationManagerAttributes { DispName = "07c General Bots Range", Order = -7 }));
            GeneralMaxBots = Config.Bind("Bot Traversal", "07d 一般 Bot 同時上限", global::BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultMaxBots,
                new ConfigDescription("RC173e, with 07 = AllNonPit: at most this many general bots have a Core v2 agent at once, the nearest first (8 - 64, default 40; RC173 - RC173d used 16).",
                    new AcceptableValueRange<int>(global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MinMaxBots, global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MaxMaxBots), new ConfigurationManagerAttributes { DispName = "07d General Bots Limit", Order = -7 }));
            CollisionYieldDistance = Config.Bind("Bot Traversal", "10 讓位距離", 1.0f,
                new ConfigDescription("How far an idle follower steps aside (metres). Under a Hold command it moves at most 0.5 m.",
                    new AcceptableValueRange<float>(0.8f, 1.5f), new ConfigurationManagerAttributes { DispName = "10 Collision Yield Distance", Order = -10 }));
            PitFollowersCore = Config.Bind("Bot Traversal", "11 PIT 隊友核心", global::BotTraversal.CoreV2.Host.PitFollowerCoreDefaults.Default,
                F12("RC176: All by default (every PIT follower on Core v2); None puts them all back on the legacy core. Which PIT followers Core v2 drives (07 must not be Off). None: all stay with the legacy core. EveryOther: the 2nd, 4th ... follower BT registers; the legacy ones keep saving demonstrations, and one raid compares both. All: every follower (RC172c: a new demonstration Core v2 crosses is kept in Data/CoreV2/{map}.candidates.json and published next raid once crossed as often as the legacy core needs: Walk 1, Drop / Vault / Climb 2, Jump 3). Core v2 followers follow your trail (RC172a rules), in a fight too (RC172b2: their own fight moves may also cross the links); PIT follows its own way between steps; healing, a PIT command or busy hands stop new BT routes. RC172b2: a change applies during the raid, to each follower once nothing is in flight. RC172b3: no cooldown for a Core v2 follower - a leak or a failure is logged, the follower is put back on the nearest NavMesh if it left it and goes on over the links.", "11 PIT Followers Core", -11));
            DebugNavMeshChanged = Config.Bind("Bot Traversal", "12 除錯：視為 NavMesh 已改變", false,
                F12("RC174 test option (default off): at the next raid start Core v2 treats the map's NavMesh as changed - every edge's ends are compared with where they stood last raid (moved up to 0.15 m kept, up to 0.5 m realigned and downgraded to a candidate until crossed again, further quarantined for the raid). With an unchanged NavMesh every edge is kept. Logged as v2.navmesh.", "12 Debug: NavMesh Changed", -12));
            DemoCapture = Config.Bind("Bot Traversal", "13 示範擷取", global::BotTraversal.CoreV2.Follow.CaptureSource.CoreV2,
                F12("RC185: who records your footprint and demonstrations (Vault, Climb, Jump, DropDown, WalkThrough) for the followers' trail and the links published live. CoreV2 (default): Core v2's own recorder. Legacy: the legacy core's learner, as before RC185 (kept until the legacy core is removed). Read at each raid start.", "13 Demonstration Capture", -13));
            BindTestTools();
            Config.Remove(new ConfigDefinition("Bot Traversal", "04 Legacy PIT Compatibility"));
            DataRoot=Path.Combine(BepInEx.Paths.PluginPath,"BotTraversal","Data");
            Directory.CreateDirectory(Path.Combine(DataRoot,"Learning"));
            Directory.CreateDirectory(Path.Combine(DataRoot,"Logs"));
            collisions=gameObject.AddComponent<GenericSoftCollision>();
            gameObject.AddComponent<DebugOverlay>();
            DiagnosticsSession.BeginHashDllInBackground();
            // Patches belong to this assembly; PIT must not also apply them.
            try
            {
                // RC179 (retirement items 4 and 5): Core v2 owns the five anti-pull-back BotMover patches and the writer door;
                // the legacy core registers its own answers into them (the same order as the former FollowerTraversalTest*Patch)
                global::BotTraversal.CoreV2.Agent.MoverPullBackGuard.Install(new HarmonyLib.Harmony("bottraversal.pullback"), new LegacyPullBackSource());
                FollowerMovementWriterAuthorityPatch.Apply(new HarmonyLib.Harmony("bottraversal.authority"));
                global::BotTraversal.CoreV2.Host.MovementWriters.Register(new LegacyMovementWriterSource());
                // RC185 (retirement item 13 B): the legacy learner's recording and the legacy follower's learning holds, read by
                // Core v2 only through its own doors (F12 "13" = Legacy, the parity check, the audit's holds of legacy followers)
                global::BotTraversal.CoreV2.Follow.LeaderCapture.Register(new LegacyLeaderSource());
                global::BotTraversal.CoreV2.Knowledge.LearningHolds.Register(new LegacyLearningHoldSource());
                FollowerFriendlyAvoidancePatch.Apply(new HarmonyLib.Harmony("bottraversal.friendlyAvoidance"));
                // RC164: observation-only CalculatePath prefix (counts calls; rewrites nothing outside the probe).
                global::BotTraversal.CoreV2.Topology.NavQueryObserver.Install(new HarmonyLib.Harmony("bottraversal.navquery"));
                // RC166: leak check on every BotMover path (no bot may receive a path over a BT link).
                global::BotTraversal.CoreV2.Host.CoreV2Host.InstallLeakPatch(new HarmonyLib.Harmony("bottraversal.linkleak"));
                // RC167: friendly-neutral test bots (BotsGroup enemy checks) and the ABPS despawn guard.
                global::BotTraversal.CoreV2.TestTools.TestBotHostility.Install(new HarmonyLib.Harmony("bottraversal.testbots"));
                // RC171h: the pose guard (refuses other pose writers only while a Core v2 agent holds a crouch)
                global::BotTraversal.CoreV2.Agent.PoseGuard.Install(new HarmonyLib.Harmony("bottraversal.poseguard"));
                global::BotTraversal.CoreV2.Agent.LookGuard.Install(new HarmonyLib.Harmony("bottraversal.lookguard"));   // RC173c
                global::BotTraversal.CoreV2.Agent.TeleportGuard.Install(new HarmonyLib.Harmony("bottraversal.teleportguard"));   // RC173h
                global::BotTraversal.CoreV2.Follow.PatrolStopGuard.Install(new HarmonyLib.Harmony("bottraversal.patrolstop"));   // RC173d
                global::BotTraversal.CoreV2.Agent.SprintGuard.Install(new HarmonyLib.Harmony("bottraversal.sprintguard"));   // RC173r
                global::BotTraversal.Api.MoverWriteGuard.Install(new HarmonyLib.Harmony("bottraversal.moveguard"));   // RC173u: a suspended API mover's own Player.Move writes
                // RC173w stopped the RC173v warm-up: the first Climb still took 77 ms. RC173z found that was the scene scan for doors
                // (DoorLinkIndex, now at the raid start), not the JIT. RC173z1 rule 2: started again - raid 20261121-174655's first
                // crossing result took 17.2 ms in one tick (Crossed, compiled at its first call). In the background, before any raid.
                global::BotTraversal.CoreV2.Host.JitWarmup.Start();
                FollowerTraversalTestRuntime.InstallLearningIntakeGate(new HarmonyLib.Harmony("bottraversal.learningintake")); // RC171d
                FollowerTraversalTestRuntime.Initialize();
            }
            catch(Exception e) { Logger.LogError("BotTraversal patches failed: "+e); }
            TraversalEnabled.SettingChanged+=SettingsChanged;
            DebugLogEnabled.SettingChanged+=SettingsChanged;
            DebugLogDetail.SettingChanged+=SettingsChanged;
            DebugOverlayEnabled.SettingChanged+=SettingsChanged;
            PassThroughEnabled.SettingChanged+=SettingsChanged;
            CollisionYield.SettingChanged+=SettingsChanged;
            PrivateNavMeshLinks.SettingChanged+=(s,e)=>global::BotTraversal.CoreV2.Host.CoreV2Host.SettingChanged();
            CoreV2Scope.SettingChanged+=(s,e)=>global::BotTraversal.CoreV2.Agent.AgentHost.ResetAll("scopeChanged");
            WriteOptions();
        }
        // RC167: F12 "Bot Traversal Test Tools" section (host or single player only).
        private void BindTestTools()
        {
            const string section = "Bot Traversal Test Tools";
            var t = TestTools;
            t.Enabled = Config.Bind(section, "01 啟用測試工具", false,
                F12("Enable the test hotkeys below (Fika host or single player only; nothing runs while this is off). Test bots are friendly-neutral to you, PIT followers and other bots, are not PIT followers, and are skipped by ABPS despawning.", "01 Enable Test Tools", -1));
            var labels = global::BotTraversal.CoreV2.TestTools.TestToolsHost.RoleLabels();
            t.Role = Config.Bind(section, "02 測試Bot種類", global::BotTraversal.CoreV2.TestTools.TestToolsHost.DefaultRoleLabel(),
                new ConfigDescription("WildSpawnType of the test bot, including the custom roles of BlackDiv, RUAF and UNTAR when installed.",
                    new AcceptableValueList<string>(labels.ToArray()), new ConfigurationManagerAttributes { DispName = "02 Test Bot Role", Order = -2 }));
            t.Difficulty = Config.Bind(section, "03 測試Bot難度", BotDifficulty.normal,
                F12("Difficulty of the generated profile.", "03 Test Bot Difficulty", -3));
            t.OrbitTakeover = Config.Bind(section, "04 ORBIT接管", false,
                F12("Control source of the spawned bot. Off: the bot is left to the vanilla brain. On: the spawn is logged as an ORBIT test and reports whether ORBIT took over the bot (ORBIT decides by its own role settings).", "04 ORBIT Takeover", -4));
            t.SpawnKey = Config.Bind(section, "05 產生快捷鍵", new KeyboardShortcut(KeyCode.Keypad7),
                F12("Spawns one test bot at the NavMesh point under the crosshair.", "05 Spawn Hotkey", -5));
            t.TargetMode = Config.Bind(section, "06 目標模式", global::BotTraversal.CoreV2.TestTools.TestTargetMode.Native,
                F12("How the test bot is sent to the target. Native: BotOwner.GoToPoint. QuestingBotsSim: CalculatePath + Mover.GoToByWay (QuestingBots' call, simulated - QuestingBots is not installed). LootingBotsSim: GoToPoint(dest, true, -1, false, false) (LootingBots' call, simulated). Orbit: ORBIT's MoveToByPath (only when ORBIT controls the bot). RC172a FollowPlayer: the 08 hotkey makes the selected test bots follow you along your trail (Core v2: your demonstrations of this raid are crossed in order, a stretch the plain NavMesh walks is skipped, they stop within 5 m of you); RC180: works with or without PIT Fireteam (the raid, the recorder and the links no longer wait for a PIT follower); RC181: a link with too few proofs is published as a trial link and taken off for the raid if a bot fails it; RC182: your demonstration is published in the same raid (a trial link) once it passes the validator. RC183: a climb onto a top you cannot walk on and the drop down from it are published together as one link. RC184: a drop the learner disabled (its top off the NavMesh) still joins such a link; Core v2 answers the yield and PIT checks itself.", "06 Target Mode", -6));
            t.ApplyTo = Config.Bind(section, "07 套用對象", global::BotTraversal.CoreV2.TestTools.TestApplyTo.NearestToCrosshair,
                F12("Which test bots the target hotkey sends: the one nearest to the crosshair, the last spawned one, or all test bots.", "07 Apply To", -7));
            t.TargetKey = Config.Bind(section, "08 目標快捷鍵", new KeyboardShortcut(KeyCode.Keypad8),
                F12("Sets the point under the crosshair as the target of the selected test bots, and shows which links the route uses (Walk and, RC169, Drop; or why links are off). RC168f: the 11 hint is no longer needed first.", "08 Target Hotkey", -8));
            t.ClearKey = Config.Bind(section, "09 清除快捷鍵", new KeyboardShortcut(KeyCode.Keypad9),
                F12("Removes every test bot.", "09 Clear Hotkey", -9));
            t.InfectedFriendly = Config.Bind(section, "10 對感染者友好", true,
                F12("Test bots and ABPS infected (Zombie Survival) do not treat each other as enemies. Turn off to let infected attack test bots.", "10 Friendly To Infected", -10));
            t.LinkKey = Config.Bind(section, "11 Walk Link提示快捷鍵", new KeyboardShortcut(KeyCode.Keypad5),
                F12("Optional (08 already reports the route's links). Shows the three published links a test bot can use (Walk: WalkThrough, PhysicalCorridor; RC169 Drop: DropDown) nearest to you: distance, direction relative to your view, height and which way each link runs. Spawn a test bot a few metres before the start and target a point past the end.", "11 Walk Link Hint Hotkey", -11));
            t.ForceFailureType = Config.Bind(section, "12 強制失敗類型", global::BotTraversal.CoreV2.TestTools.ForcedFailureType.Cycle,
                F12("RC169: the failure the 13 hotkey arms. Cycle walks through every type. Attempted types (ExecuteStalled, EngineRejected, OffCourse, FellShort, LandingInvalid) fire during the crossing; no-attempt types (ApproachStalled, QueueTimeout, BodyBlocked) fire at the takeover. The failure arbiter then handles it like a real failure (v2.arbiter.decision / v2.arbiter.result).", "12 Forced Failure Type", -12));
            t.ForceFailureKey = Config.Bind(section, "13 強制失敗快捷鍵", new KeyboardShortcut(KeyCode.Keypad4),
                F12("RC169: each press arms one forced failure (12) for the next Core v2 test-bot attempt. Used to check that every failure reaches a definite result within 8 s.", "13 Forced Failure Hotkey", -13));
            t.SweepKey = Config.Bind(section, "14 逐條Link測試快捷鍵", new KeyboardShortcut(KeyCode.Keypad6),
                F12("RC169h: starts (or stops) the per-link sweep: the test bot picked by 07 is placed on the entry side of every published Walk, Drop and (RC170) Vault/Climb link in turn (nearest first), sent past the end with the Native target call, and the result of each link is counted on its own (test.sweep.* events, analyzer 'Link sweep'). Teleports the test bot only. Jump links have no executor yet and are listed as not testable.", "14 Link Sweep Hotkey", -14));
            t.SweepAttempts = Config.Bind(section, "15 逐條Link測試次數", 3,
                new ConfigDescription("RC169h: attempts per link in the sweep (the G1 gate needs at least 3).", new AcceptableValueRange<int>(1, 10),
                    new ConfigurationManagerAttributes { DispName = "15 Link Sweep Attempts", Order = -15 }));
            t.SweepEdges = Config.Bind(section, "16 逐條Link測試範圍", "",
                F12("RC169h: which links the sweep tests. Empty or 'all': every published Walk, Drop and Vault/Climb link. Otherwise ids ('153,159'), ranges ('150-160') and class names (walk, drop, vault/climb), separated by commas.", "16 Link Sweep Links", -16));
            t.CrouchWalk = Config.Bind(section, "17 以蹲姿走Walk Link", false,
                F12("RC171h: test bots crouch-walk every Walk link (the posture gait of the crouch passages: crouch before the lane, wait at most 1.5 s for the body to go down, at most 0.8 speed, no sprint, stand again past the exit). Off: only the learned crouch passages are walked crouched.", "17 Crouch-Walk Walk Links", -17));
            t.ForceFailureRescueFirst = Config.Bind(section, "18 強制失敗後直接自救", false,
                F12("RC174a: a forced failure (12 / 13) of a test bot goes to the zero-shot rescue first - ZeroShotRescue when the crossing was attempted and the body is still on the entry side, RescueSearch when there was no attempt - instead of the retry steps. For the RC174 acceptance (20+ rescues, v2.rescue). Off: the normal failure ladder.", "18 Forced Failure Rescue First", -18));
            t.Discovery = Config.Bind(section, "19 自動發現（實驗）", false,
                F12("RC175 (experimental): looks around you for obstacles that a strong learned template would vault or climb (one probe every 0.5 s, 8 directions, 1 m and 3.5 m out) and keeps them as hypotheses for this raid: written as v2.discovery, counted in the summary, drawn by the debug overlay (05) as '? Vault 0.65 m'. Nothing is published, saved or walked. Needs 01.", "19 Automatic Discovery (Experimental)", -19));
            global::BotTraversal.CoreV2.TestTools.TestToolsHost.Options = t;
        }
        private void SettingsChanged(object sender,EventArgs e)
        {
            WriteOptions();
            if(!TraversalEnabled.Value && active) { FollowerTraversalTestRuntime.EndRaid("toggleOff");global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown("toggleOff");active=false; }
            // Runtime diagnostic logging must be independently gated by the migrated diagnostics code.
        }
        private void WriteOptions()
        {
            try
            {
                string path=Path.Combine(DataRoot,"bottraversal.options.json");
                string tmp=path+".tmp";
                File.WriteAllText(tmp,"{\"Traversal\":"+TraversalEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"PassThrough\":"+PassThroughEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"DebugLog\":"+DebugLogEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"DebugLogDetail\":\""+DebugLogDetail.Value+"\""+
                    ",\"DebugOverlay\":"+DebugOverlayEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"CollisionYield\":\""+CollisionYield.Value+"\""+"}");
                if(File.Exists(path)) File.Delete(path);
                File.Move(tmp,path);
            }
            catch(Exception e) { Logger.LogWarning("Options write failed: "+e.Message); }
        }
        private void Update()
        {
            using var phase = FollowerControlBackend.EnterPhase(ControlUpdatePhase.MainUpdate);
            PerfSampler.BeginFrame(); // RC164
            try
            {
                // Attach only to the source-verified V475 legacy runtime. Unknown versions
                // remain untouched, avoiding two simultaneous movement producers.
                if (TraversalEnabled.Value && LegacyPITCompatibilityEnabled)
                {
                    global::BotTraversal.CoreV2.Host.PitContract.TryAttach();   // RC184 (item 13 C): the standalone PIT is Core v2's
                    LegacyPITCompatibility.TryAttach();                         // the embedded V475 handoff only
                }
                global::BotTraversal.CoreV2.Host.PitContract.DiagnosePhysicalF4();
                var world=Singleton<GameWorld>.Instance;
                // RC167: F12 test tools run with or without followers (inert until "01 Enable" is on).
                if(world?.MainPlayer?.HealthController?.IsAlive==true)
                using(PerfSampler.Measure(PerfSampler.Hosts)) // RC173x rule 3
                {
                    long hostAt = System.Diagnostics.Stopwatch.GetTimestamp();   // RC174a: which host held the frame (raid 20261121-201741: 71.7 ms, unnamed)
                    // RC170b: patches on mods that load after Bot Traversal (ABPS, ORBIT, Adaptive Bot Culling).
                    global::BotTraversal.CoreV2.TestTools.TestBotHostility.EnsureLateTargets();
                    PerfSampler.HostPart("lateTargets", ref hostAt);
                    global::BotTraversal.CoreV2.Host.CullingExemption.EnsureInstalled();
                    PerfSampler.HostPart("culling", ref hostAt);
                    global::BotTraversal.CoreV2.Host.OrbitSleepGuard.Tick(world); // RC170c: ORBIT Ghost Mode sleep
                    PerfSampler.HostPart("orbitSleep", ref hostAt);
                    global::BotTraversal.CoreV2.Host.OrbitControlGuard.Tick(world); // RC175b: test bots excluded from ORBIT's control
                    PerfSampler.HostPart("orbitControl", ref hostAt);
                    global::BotTraversal.CoreV2.Routing.MoverAdapters.EnsureInstalled();   // RC173: SAIN / ORBIT pause hooks (found by shape)
                    PerfSampler.HostPart("moverAdapters", ref hostAt);
                    global::BotTraversal.CoreV2.Host.GeneralBots.Tick(world);             // RC173: the general bots (07 = AllNonPit)
                    PerfSampler.HostPart("generalBots", ref hostAt);
                    global::BotTraversal.CoreV2.TestTools.TestToolsHost.Tick(world, ref hostAt);   // RC174b: its own parts
                    PerfSampler.HostPart("testTools", ref hostAt);
                }
                if(world?.MainPlayer?.HealthController?.IsAlive!=true)
                {
                    if(active) FollowerTraversalTestRuntime.EndRaid("worldGone");
                    active=false;map=null;followers.Clear();
                    collisions.SetParticipants(null,null);
                    global::BotTraversal.CoreV2.Host.PitEnvironment.Clear();
                    LegacyOriginalPITFollowBridge.Reset();
                    MotionTelemetry.Reset();DebugOverlay.SetFollowers(null);
                    global::BotTraversal.CoreV2.Diagnostics.MotionQuality.ResetRaid();   // RC173i
                    global::BotTraversal.Api.ApiRegistry.ResetRaid();   // RC173k
                    global::BotTraversal.Api.ExternalMovers.ResetRaid();   // RC173l
                    global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.Reset();
                    global::BotTraversal.CoreV2.Follow.LocomotionCarry.Reset();
                    global::BotTraversal.CoreV2.Agent.AgentHost.ResetRaid(); // RC168
                    global::BotTraversal.CoreV2.Host.FollowerOwnership.ResetRaid(); // RC172b
                    global::BotTraversal.CoreV2.Follow.PitTrailDriver.ResetRaid(); // RC172b
                    global::BotTraversal.CoreV2.Host.CullingExemption.ResetRaid(); // RC170b
                    global::BotTraversal.CoreV2.Host.OrbitSleepGuard.ResetRaid();  // RC170c
                    global::BotTraversal.CoreV2.Host.OrbitControlGuard.ResetRaid(); // RC175b
                    ResetRc164RaidState();
                    // RC167: test bots belong to the raid, not to the follower session; only a gone world clears them.
                    global::BotTraversal.CoreV2.TestTools.TestToolsHost.Reset();
                    FollowerTraversalTestRuntime.ResetCapabilityReleasedFollowGuards();return;
                }
                if(Time.unscaledTime>=nextScan)
                using(PerfSampler.Measure(PerfSampler.Scan)) // RC173x rule 3
                {
                    nextScan=Time.unscaledTime+0.12f;
                    LegacyPITCompatibility.EnforceCollisionSingleOwner();
                    LegacyPITF12English.Refresh();
                    followers=global::BotTraversal.CoreV2.Host.PitEnvironment.FindFollowers();
                    collisions.SetParticipants(PassThroughEnabled.Value?world.MainPlayer:null,
                        PassThroughEnabled.Value?followers:null);
                    DebugOverlay.SetFollowers(followers);
                }
                // RC180 (PIT optional): the raid is the local player's, not the first PIT follower's - it runs while the player is
                // alive, traversal is on and this game is the Fika host or single player; followers come and go inside it
                bool hostOrSingle=global::BotTraversal.CoreV2.Host.RaidLifecycle.HostOrSingle();
                if(!global::BotTraversal.CoreV2.Host.RaidLifecyclePolicy.Runs(true,TraversalEnabled.Value,hostOrSingle))
                {
                    global::BotTraversal.CoreV2.Agent.AgentHost.TickDetached(Time.time); // RC168b: finish a held crossing
                    string ends=global::BotTraversal.CoreV2.Host.RaidLifecyclePolicy.EndReason(active,true,TraversalEnabled.Value,hostOrSingle);
                    if(ends!=null){FollowerTraversalTestRuntime.EndRaid(ends);global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown(ends);active=false;}
                    return;
                }
                if(global::BotTraversal.CoreV2.Host.RaidLifecyclePolicy.Starts(true,active,map,world.LocationId,global::BotTraversal.CoreV2.Host.RaidLifecycle.GameStarted()))   // RC181: once the game itself has started
                using(PerfSampler.Measure(PerfSampler.RaidStart)) // RC173x rule 3
                {
                    map=world.LocationId;
                    RaidStartSplit.Begin(); // RC173y rule 4: which part of the raid start holds the frame
                    FollowerTraversalTestRuntime.StartRaid(map);
                    RaidStartSplit.Mark("startRaid");
                    ResetRc164RaidState();
                    RaidStartSplit.Mark("resetRc164");
                    global::BotTraversal.CoreV2.Host.CoreV2Host.RaidStarted(map); // RC166
                    RaidStartSplit.Mark("coreV2.rest");
                    RaidStartSplit.End(map);
                    active=true;
                }
                using(PerfSampler.Measure(PerfSampler.Legacy))
                {
                    // RC182: the legacy runtime only inside Bot Traversal's raid - before the game had started its self-heal began a
                    // raid of its own, ended by the real start ("newRaid"; raids 20261124-101609 / -103428: a JSONL of 30 s before each)
                    if(active)FollowerTraversalTestRuntime.TickMainThread();
                    global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.TickLeader(world.MainPlayer);
                    // Every registered follower receives one update per frame; no PIT bot list is consumed.
                    // RC172b: the legacy update runs for the legacy core's followers only; Core v2's keep the black box.
                    foreach(BotOwner bot in followers)
                        if(global::BotTraversal.CoreV2.Host.PitFollowers.LegacyManages(bot))   // RC177: Core v2's follower list
                        {
                            global::BotTraversal.CoreV2.Host.BotUpdateHub.Invoke(bot);
                            if (LegacyPITCompatibilityEnabled)
                                LegacyOriginalPITFollowBridge.Tick(bot);
                            FollowerTraversalTestRuntime.TickCapabilityReleasedFollowStuckGuard(bot); // RC163
                        }
                        else if(global::BotTraversal.CoreV2.Host.PitFollowers.IsPit(bot))
                            FollowerTraversalTestRuntime.RecordCoreV2FollowerSnapshot(bot);
                    global::BotTraversal.CoreV2.Follow.LocomotionCarry.Tick(); // RC162
                }
                // RC164: eight-second guarantee (stage 1 cancel legacy work, stage 2 recovery teleport).
                using(PerfSampler.Measure(PerfSampler.Watchdog))
                    global::BotTraversal.CoreV2.Arbitration.LivenessWatchdog.Tick(followers,world.MainPlayer);
                // RC165: idle followers step aside when bumped (PassThrough OFF only).
                using(PerfSampler.Measure(PerfSampler.Yield))
                    global::BotTraversal.CoreV2.Crowd.YieldController.Tick(followers,world.MainPlayer,CollisionYield.Value,
                        CollisionYieldDistance.Value,PassThroughEnabled.Value);
                // RC164: one-frame private NavMesh link feasibility probe (once per raid, observation only).
                // RC166: Core v2 skeleton (observation mode: links hidden from every bot).
                using(PerfSampler.Measure(PerfSampler.CoreV2))
                {
                    // RC185: Core v2's own recording of the player's footprint and demonstrations (before the trail and live links read it)
                    if(active)global::BotTraversal.CoreV2.Follow.LeaderCapture.Tick(world.MainPlayer,Time.time);
                    global::BotTraversal.CoreV2.Host.CoreV2Host.Tick(followers,world.MainPlayer);
                    // RC173h: a teleported follower keeps where it was put (BotMover re-anchored, pull-back undone, spot checked)
                    global::BotTraversal.CoreV2.Agent.TeleportGuard.Tick(followers,world.MainPlayer,Time.time);
                    // RC172b: Core v2's PIT followers follow the player's trail (before their agents tick)
                    global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tick(followers,world.MainPlayer,Time.time);
                    // RC168: Core v2 agents (F12 test bots, RC172b Core v2 PIT followers) cross the links and trail steps.
                    global::BotTraversal.CoreV2.Agent.AgentHost.Tick(Time.time);
                }
                using(PerfSampler.Measure(PerfSampler.Probe))
                    global::BotTraversal.CoreV2.Topology.NavLinkProbe.Tick(world.MainPlayer);
                // RC159: observation-only 20Hz black box (no movement writes).
                using(PerfSampler.Measure(PerfSampler.Telemetry))
                    MotionTelemetry.Tick(followers,world.MainPlayer,DebugOverlay.Enabled);
                // RC173i: per-frame movement quality of the followers (gait vs speed, input, animator, screen) and the
                // run-facing state the look guard uses (a running follower faces where it runs)
                using(PerfSampler.Measure(PerfSampler.Telemetry))
                    global::BotTraversal.CoreV2.Diagnostics.MotionQuality.Tick(followers,world.MainPlayer,Time.time,Time.deltaTime);
            }
            catch(Exception e) { Logger.LogError("BotTraversal main update: "+e); }
            finally { try { PerfSampler.EndFrame(followers.Count,active); } catch { } }
        }

        // RC164: per-raid state of the watchdog, link probe, query observer counters and perf sampler.
        private static void ResetRc164RaidState()
        {
            global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown("raidReset");
            global::BotTraversal.CoreV2.Arbitration.LivenessWatchdog.Reset();
            global::BotTraversal.CoreV2.Crowd.YieldController.Reset();
            global::BotTraversal.CoreV2.Topology.NavLinkProbe.ResetRaid();
            global::BotTraversal.CoreV2.Topology.NavQueryObserver.ResetRaid();
            global::BotTraversal.CoreV2.Host.GeneralBots.ResetRaid();      // RC173
            global::BotTraversal.CoreV2.Routing.MoverAdapters.ResetRaid();  // RC173
            PerfSampler.ResetRaid();
        }
        // PIT's own Update has already had a chance to process this frame's
        // key-up. The fallback is restricted to the legacy beta and the exact
        // original PIT private command, and never touches Traversal's writer.
        private void LateUpdate()
        {
            try
            {
                if (LegacyPITCompatibilityEnabled)
                    global::BotTraversal.CoreV2.Host.PitContract.DeliverMissingF4OnRelease();   // RC184 (item 13 C)
            }
            catch (Exception e) { Logger.LogError("Original PIT F4 release bridge: " + e); }
        }

        private void OnDestroy()
        {
            try { if(active)FollowerTraversalTestRuntime.EndRaid("pluginDestroyed");
                global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown("pluginDestroyed");
                FollowerTraversalTestRuntime.Shutdown();global::BotTraversal.CoreV2.Host.BotUpdateHub.Clear();
                collisions?.SetParticipants(null,null); }
            catch(Exception e) { Logger.LogError(e); }
        }
    }
}
