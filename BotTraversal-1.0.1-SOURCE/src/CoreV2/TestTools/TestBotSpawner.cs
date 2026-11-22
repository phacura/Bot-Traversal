#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.Jobs;
using EFT;
using EFT.Game.Spawning;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>A spawn point at an explicit position; BotSpawner reads only Position and CorePointId.</summary>
    internal sealed class TestSpawnPoint : ISpawnPoint
    {
        internal TestSpawnPoint(Vector3 position) { Position = position; }
        public string Id => "bottraversal.test";
        public string Name => "BotTraversal test spawn";
        public bool SpawnBlocked { get; set; }
        public Vector3 Position { get; }
        public Quaternion Rotation => Quaternion.identity;
        public EPlayerSideMask Sides => EPlayerSideMask.All;
        public ESpawnCategoryMask Categories => ESpawnCategoryMask.Bot;
        public string Infiltration => string.Empty;
        public string BotZoneName => string.Empty;
        public bool IsSnipeZone => false;
        public float DelayToCanSpawnSec => 0f;
        public float NextBornTime { get; set; }
        public int CorePointId { get; set; } = -1;
        public ISpawnPointCollider Collider => null;
        public float CalcMultiSpawnDelay(float additionalDelay, BotCreationData creationData) => 0f;
        public void Dispose() { }
        public bool IsNotCollidedArtillery(ArtilleryShellingControllerServer artilleryShelling) => true;
        public bool IsInPlayersIndividualLimits(BotCreationData creationData) => true;
        public void IncreaseUsedPlayerSpawnsForNearestPlayer(BotCreationData creationData) { }
    }

    /// <summary>Request body of the BotTraversal server route /bottraversal/testbot/generate.</summary>
    internal sealed class TestBotGenerateRequest
    {
        public string Role { get; set; }
        public string Difficulty { get; set; }
        public int Count { get; set; }
    }

    /// <summary>
    /// RC167: spawns a test bot at an explicit point. The profile comes from the BotTraversal server route (which
    /// bypasses BotController.Generate, so ABPS Zombie Survival cannot filter the role out); the bot is created with
    /// BotCreationData.CreateWithoutProfile + AddProfile and BotSpawner.SpawnBotsInZoneOnPositions. The request is
    /// a Task that is polled from the main thread, so Unity APIs are only touched on the main thread.
    /// </summary>
    internal static class TestBotSpawner
    {
        private sealed class Pending
        {
            internal Task<ProfileDescriptor[]> Task;
            internal WildSpawnType Role;
            internal BotDifficulty Difficulty;
            internal Vector3 Point;
            internal float RequestedAt;
            internal string Source;
            // RC167b: the bot's body and gear must be in the raid pools before the bot is created.
            internal Profile Profile;
            internal Task Load;
            internal float LoadStartedAt;
            internal double ProfileMs;   // RC174c
            internal int Retries;        // RC175b: profiles asked for again (SpawnReadinessPolicy)
        }

        /// <summary>RC175b: a spawned test bot watched until it is Active (SpawnReadinessPolicy.Inactive).</summary>
        private sealed class Watched
        {
            internal BotOwner Bot;
            internal string Role;
            internal float Since;
        }

        private static readonly List<Watched> ActiveWatch = new List<Watched>(2);
        internal static int ProfilesAskedAgain, ProfilesRefused, BecameActive, StayedInactive;   // RC175b

        internal static object ReadinessSummary() => new { askedAgain = ProfilesAskedAgain, refused = ProfilesRefused, becameActive = BecameActive, stayedInactive = StayedInactive };

        /// <summary>RC175b: a firearm in one of the profile's weapon slots (what EFT's weapon manager is made ready with).</summary>
        private static bool HasFirearm(Profile profile)
        {
            try
            {
                var equipment = profile?.Inventory?.Equipment;
                if (equipment == null) return false;
                foreach (EFT.InventoryLogic.EquipmentSlot slot in new[] { EFT.InventoryLogic.EquipmentSlot.FirstPrimaryWeapon, EFT.InventoryLogic.EquipmentSlot.SecondPrimaryWeapon, EFT.InventoryLogic.EquipmentSlot.Holster })
                    if (equipment.GetSlot(slot)?.ContainedItem is EFT.InventoryLogic.Weapon) return true;
            }
            catch { }
            return false;
        }

        /// <summary>RC175b: the spawned test bots that are not Active yet; a bot still not Active is reported once.</summary>
        private static void WatchActive(float now)
        {
            for (int i = ActiveWatch.Count - 1; i >= 0; i--)
            {
                Watched w = ActiveWatch[i];
                BotOwner bot = w.Bot;
                if (bot == null || bot.IsDead) { ActiveWatch.RemoveAt(i); continue; }
                bool active;
                try { active = bot.BotState == EBotState.Active; } catch { active = false; }
                if (active) { ActiveWatch.RemoveAt(i); BecameActive++; continue; }
                if (!global::BotTraversal.CoreV2.Knowledge.SpawnReadinessPolicy.Inactive(active, now - w.Since)) continue;
                ActiveWatch.RemoveAt(i);
                StayedInactive++;
                string state = null; bool? weaponReady = null, firearm = null, spawnData = null;
                try { state = bot.BotState.ToString(); weaponReady = bot.WeaponManager?.IsReady; firearm = HasFirearm(bot.Profile); spawnData = bot.SpawnProfileData != null; } catch { }
                Core.Logger.Instance?.LogWarning("[BT][TestTools] test bot not active (" + w.Role + "): state=" + state + " weaponReady=" + weaponReady + " firearm=" + firearm);
                Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.spawn.inactive", bot, new
                {
                    role = w.Role, botState = state, weaponReady, firearm, spawnProfileData = spawnData, seconds = Math.Round(now - w.Since, 1),
                    position = new[] { Math.Round(bot.Position.x, 2), Math.Round(bot.Position.y, 2), Math.Round(bot.Position.z, 2) }
                });
                TestToolsHost.Notify("Test bot spawned but is not active: " + w.Role + " (" + state + (firearm == false ? ", no firearm" : weaponReady == false ? ", weapon not ready" : "") + ")", true);
            }
        }

        /// <summary>A bot handed to BotSpawner whose spawn callback has not arrived yet.</summary>
        private sealed class Awaiting
        {
            internal string Role, Source, ProfileId;
            internal Vector3 Point;
            internal float CalledAt;
            internal int CorePointId = -1;
            internal Task Activate;   // RC175: where a spawn that never called back stopped
        }

        // RC175 (raid 20261121-201741: bossTagilla, bossPartisan, bossKnight and blackDivLead never called back)
        private static readonly Dictionary<string, int> TimeoutStates = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static object TimeoutSummary() => new Dictionary<string, int>(TimeoutStates);

        /// <summary>The spawn that never called back: the activation task, and the bot if it is in the world (its state).</summary>
        private static object TimeoutTrace(Awaiting a)
        {
            Task t = a.Activate;
            string task = t == null ? "none" : t.IsFaulted ? "faulted:" + (t.Exception?.GetBaseException().Message ?? "?") : t.IsCanceled ? "canceled" : t.IsCompleted ? "completed" : "running";
            Player player = null;
            try
            {
                var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players != null)
                    foreach (Player x in players)
                        if (x != null && x.ProfileId == a.ProfileId) { player = x; break; }
            }
            catch { }
            BotOwner owner = null;
            string state = null;
            bool? spawnData = null;
            try { owner = player?.AIData?.BotOwner; state = owner != null ? owner.BotState.ToString() : null; spawnData = owner != null ? owner.SpawnProfileData != null : (bool?)null; } catch { }
            string key = (t == null ? "none" : t.IsFaulted ? "faulted" : t.IsCompleted ? "completed" : "running") + "/" + (player == null ? "noPlayer" : owner == null ? "noBotOwner" : state);
            TimeoutStates.TryGetValue(key, out int n);
            TimeoutStates[key] = n + 1;
            return new
            {
                activateTask = task, playerFound = player != null, botOwner = owner != null, botState = state, key, spawnProfileData = spawnData,   // RC175a
                position = player == null ? null : new[] { Math.Round(player.Position.x, 2), Math.Round(player.Position.y, 2), Math.Round(player.Position.z, 2) }
            };
        }

        private const float LoadTimeoutSeconds = 90f, CallbackTimeoutSeconds = 25f;
        private static readonly List<Awaiting> WaitingForCallback = new List<Awaiting>(2);

        private const string Route = "/bottraversal/testbot/generate";
        private const float RequestTimeoutSeconds = 30f;
        private static readonly List<Pending> Queue = new List<Pending>(2);
        internal static int Spawned, Failed;

        internal static bool Busy => Queue.Count > 0 || WaitingForCallback.Count > 0;

        internal static void Reset()
        {
            Queue.Clear(); WaitingForCallback.Clear(); Spawned = 0; Failed = 0; TimeoutStates.Clear(); SpawnDataSet = 0;
            ActiveWatch.Clear(); ProfilesAskedAgain = ProfilesRefused = BecameActive = StayedInactive = 0;   // RC175b
        }

        /// <summary>
        /// RC175a (raid 20261122-094808: blackDivLead, bossTagilla and two pmcUSEC stayed NonActive; Player.log: SPT's
        /// FixPmcSpawnParamsNullErrorPatch threw a NullReferenceException in BotSpawner.GetGroupAndSetEnemies): the profile
        /// overload of IBotCreator.ActivateBot never sets BotOwner.SpawnProfileData (the creation-data overload does, right
        /// before the same group call), and a boss or PMC's spawn reads it there, so PreActivate never ran. The test bot's
        /// own spawn data is set before the group call when nothing set it - every role, no role list.
        /// </summary>
        internal static int SpawnDataSet;

        internal static object SpawnDataSummary() => new { spawnDataSet = SpawnDataSet };

        /// <summary>
        /// What the game does before it creates a bot (BotProfileClient.CreateProfile): load the bundles of every
        /// prefab of the profile (body, clothes, weapon, gear) into the raid pools. Skipping it spawned a bot without
        /// a body (RC167 raid: a vest hanging on a wall, the bot never completed its spawn).
        /// </summary>
        private static Task StartLoad(Profile profile)
        {
            ObjectsFactory factory = Singleton<ObjectsFactory>.Instance;
            if (factory == null) return Task.CompletedTask;
            return factory.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
                profile.GetAllPrefabPaths(false).ToArray(), JobYieldPriority.General, null, ObjectsFactory.DefaultCancellationToken);
        }

        /// <summary>Ask the server for a profile; returns an error name or null when the request was sent.</summary>
        internal static string Request(WildSpawnType role, BotDifficulty difficulty, Vector3 point, string source, int retries = 0)
        {
            try
            {
                var app = Singleton<ClientApplication<IEftSession>>.Instance;
                var session = app?.GetClientBackEndSession();
                var backend = session as Backend;
                string main = (session as ClientBackendSession)?._backendUrls?.Main;
                if (backend == null || string.IsNullOrEmpty(main)) return "noBackendSession";
                var request = new SendRequest
                {
                    Url = main + Route,
                    Params = new TestBotGenerateRequest { Role = role.ToString(), Difficulty = difficulty.ToString().ToLowerInvariant(), Count = 1 },
                    Retries = SendRequest.NoRetries
                };
                Queue.Add(new Pending
                {
                    Task = backend.Send<ProfileDescriptor[]>(request),
                    Role = role, Difficulty = difficulty, Point = point, RequestedAt = Time.unscaledTime, Source = source, Retries = retries
                });
                return null;
            }
            catch (Exception e)
            {
                Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn request failed: " + e.Message);
                return "requestException";
            }
        }

        // RC174c: each stage's own time (raids 20261121-214917 / -224954: one 74.2 / 72.7 ms frame each was the spawner)
        internal static double ProfileMsMax, SpawnMsMax;
        internal static int StagesDeferred;
        private static readonly double TicksToMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        internal static object StageSummary() => new { profileMsMax = Math.Round(ProfileMsMax, 2), spawnMsMax = Math.Round(SpawnMsMax, 2), deferred = StagesDeferred };

        internal static void ResetStages() { ProfileMsMax = SpawnMsMax = 0.0; StagesDeferred = 0; }

        internal static void Tick(float now)
        {
            if (ActiveWatch.Count > 0) WatchActive(Time.unscaledTime);   // RC175b
            int spawnedThisFrame = 0;   // RC174c: SpawnStagePolicy
            for (int i = Queue.Count - 1; i >= 0; i--)
            {
                Pending p = Queue[i];
                bool loadStartedThisFrame = false;
                if (p.Load == null)
                {
                    // stage 1: the profile from the server
                    if (!p.Task.IsCompleted)
                    {
                        if (now - p.RequestedAt > RequestTimeoutSeconds) { Queue.RemoveAt(i); Fail(p, "timeout"); }
                        continue;
                    }
                    if (p.Task.IsFaulted || p.Task.IsCanceled) { Queue.RemoveAt(i); Fail(p, "serverError:" + (p.Task.Exception?.GetBaseException().Message ?? "cancelled")); continue; }
                    ProfileDescriptor[] descriptors = p.Task.Result;
                    if (descriptors == null || descriptors.Length == 0) { Queue.RemoveAt(i); Fail(p, "serverReturnedNoBot"); continue; }
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    try
                    {
                        p.Profile = new Profile(descriptors[0]);
                        // RC175b: no firearm, no Active bot (SpawnReadinessPolicy) - another profile, then the reason
                        string unready = global::BotTraversal.CoreV2.Knowledge.SpawnReadinessPolicy.Refuse(HasFirearm(p.Profile));
                        if (unready != null)
                        {
                            Queue.RemoveAt(i);
                            if (global::BotTraversal.CoreV2.Knowledge.SpawnReadinessPolicy.AskAgain(unready, p.Retries) && Request(p.Role, p.Difficulty, p.Point, p.Source, p.Retries + 1) == null)
                            {
                                ProfilesAskedAgain++;
                                Core.Logger.Instance?.LogWarning("[BT][TestTools] test bot profile without a firearm (" + p.Role + "), asking for another (" + (p.Retries + 1) + "/" + global::BotTraversal.CoreV2.Knowledge.SpawnReadinessPolicy.Retries + ")");
                            }
                            else { ProfilesRefused++; Fail(p, unready + ":retries=" + p.Retries); }
                            continue;
                        }
                        p.Load = StartLoad(p.Profile);
                        p.LoadStartedAt = now;
                        loadStartedThisFrame = true;
                    }
                    catch (Exception e) { Queue.RemoveAt(i); Fail(p, "profileException:" + e.GetType().Name + ":" + e.Message); continue; }
                    finally
                    {
                        p.ProfileMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * TicksToMs;
                        if (p.ProfileMs > ProfileMsMax) ProfileMsMax = p.ProfileMs;
                    }
                }
                // stage 2: the bot's prefabs in the raid pools
                if (!p.Load.IsCompleted)
                {
                    if (now - p.LoadStartedAt > LoadTimeoutSeconds) { Queue.RemoveAt(i); Fail(p, "bundleLoadTimeout"); }
                    continue;
                }
                if (!p.Load.IsFaulted && !p.Load.IsCanceled && !global::BotTraversal.CoreV2.Knowledge.SpawnStagePolicy.MaySpawn(loadStartedThisFrame, spawnedThisFrame)) { StagesDeferred++; continue; }   // RC174c: a later frame
                Queue.RemoveAt(i);
                if (p.Load.IsFaulted || p.Load.IsCanceled) { Fail(p, "bundleLoadFailed:" + (p.Load.Exception?.GetBaseException().Message ?? "cancelled")); continue; }
                long s0 = System.Diagnostics.Stopwatch.GetTimestamp();
                spawnedThisFrame++;
                try { BotsGlobalStaistics.UseProfile(p.Profile); Spawn(p, p.Profile); }
                catch (Exception e) { Fail(p, "spawnException:" + e.GetType().Name + ":" + e.Message); }
                double spawnMs = (System.Diagnostics.Stopwatch.GetTimestamp() - s0) * TicksToMs;
                if (spawnMs > SpawnMsMax) SpawnMsMax = spawnMs;
                Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.spawn.cost", null, new
                {
                    role = p.Role.ToString(), source = p.Source, profileMs = Math.Round(p.ProfileMs, 2), spawnMs = Math.Round(spawnMs, 2)   // RC174c
                });
            }
            // stage 3: the bot has to report back; a silent spawn is a failure the user must see
            for (int i = WaitingForCallback.Count - 1; i >= 0; i--)
            {
                Awaiting a = WaitingForCallback[i];
                if (now - a.CalledAt <= CallbackTimeoutSeconds) continue;
                WaitingForCallback.RemoveAt(i);
                Failed++;
                Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn never completed (" + a.Role + ")");
                Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.spawn", null, new
                {
                    ok = false, role = a.Role, source = a.Source, error = "spawnCallbackTimeout", profileId = a.ProfileId,
                    point = new { x = Math.Round(a.Point.x, 2), y = Math.Round(a.Point.y, 2), z = Math.Round(a.Point.z, 2) },
                    stopped = TimeoutTrace(a)   // RC175
                });
                TestToolsHost.Notify("Test bot never finished spawning: " + a.Role + " (see test.spawn spawnCallbackTimeout)", true);
            }
        }

        private static void Fail(Pending p, string why)
        {
            Failed++;
            Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn failed (" + p.Role + "): " + why);
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.spawn", null, new
            {
                ok = false, role = p.Role.ToString(), source = p.Source, error = why,
                point = new { x = Math.Round(p.Point.x, 2), y = Math.Round(p.Point.y, 2), z = Math.Round(p.Point.z, 2) }
            });
            TestToolsHost.Notify("Test bot failed: " + p.Role + " (" + why + ")", true);
        }

        private static void Spawn(Pending p, Profile profile)
        {
            BotsController controller = (Singleton<IBotGame>.Instance)?.BotsController;
            BotSpawner spawner = controller?.BotSpawner;
            if (spawner == null) { Fail(p, "noBotSpawner"); return; }
            BotZone zone = spawner.GetClosestZone(p.Point, out float zoneDistance);
            if (zone == null) { Fail(p, "noBotZone"); return; }
            TestBotRoster.Reserve(profile.Id, p.Source == "orbit");
            var profileData = new GetProfileDataParams(profile.Side, p.Role, p.Difficulty, Time.time, new BotSpawnParams(), false);
            BotCreationData data = BotCreationData.CreateWithoutProfile(profileData);
            string role = p.Role.ToString(), source = p.Source;
            Vector3 point = p.Point;
            var waiting = new Awaiting { Role = role, Source = source, ProfileId = profile.Id, Point = point, CalledAt = Time.unscaledTime };
            WaitingForCallback.Add(waiting);
            // RC167c: BotSpawner.SpawnBotsInZoneOnPositions -> IBotCreator.ActivateBot(BotCreationData) ignores a profile added
            // to the creation data: it takes one from the client's shared profile pool or asks the backend for a new one (which
            // ABPS Zombie Survival filters). The profile overload creates exactly the bot of the given profile, so the
            // bundles are preloaded above and the spawner's own bookkeeping (ActivateBotCallback) is called by hand.
            Action<BotOwner> userCallback = bot =>
            {
                try
                {
                    WaitingForCallback.Remove(waiting);
                    TestBotRoster.Attach(bot);
                    Spawned++;
                    ActiveWatch.Add(new Watched { Bot = bot, Role = role, Since = Time.unscaledTime });   // RC175b
                    // RC168: a test bot must keep running far from the player (ORBIT does the same for its bots).
                    bool standByOff = false;
                    try { bot.StandBy.CanDoStandBy = false; bot.StandBy.Activate(); standByOff = true; } catch { }
                    Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.spawn", bot, new
                    {
                        ok = true, role, source, abpsExemptionApi = TestBotRoster.AbpsApiPresent,
                        abpsDespawnGuard = TestBotHostility.AbpsDespawnGuardInstalled, orbitExclusion = TestBotHostility.OrbitExclusionInstalled,   // RC170b
                        cullingExemption = global::BotTraversal.CoreV2.Host.CullingExemption.Summary(),                                             // RC170b
                        orbitSleep = global::BotTraversal.CoreV2.Host.OrbitSleepGuard.Summary(),                                                    // RC170c
                        orbitControl = global::BotTraversal.CoreV2.Host.OrbitControlGuard.Summary(),                                                // RC175b
                        corePointId = waiting.CorePointId, standByOff, orbitAgent = OrbitBridge.HasAgent(bot),
                        zone = zone.name, zoneDistance = Math.Round(zoneDistance, 1),
                        point = new { x = Math.Round(point.x, 2), y = Math.Round(point.y, 2), z = Math.Round(point.z, 2) },
                        spawnedAt = new { x = Math.Round(bot.Position.x, 2), y = Math.Round(bot.Position.y, 2), z = Math.Round(bot.Position.z, 2) },
                        nickname = bot.Profile?.Info?.Nickname, count = TestBotRoster.Count
                    });
                    TestToolsHost.Notify("Test bot spawned: " + role + " (" + bot.Profile?.Info?.Nickname + ")", false);
                }
                catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn callback: " + e.Message); }
            };
            waiting.CorePointId = ResolveCorePoint(point);
            if (!ProfileSpawn(spawner, profile, data, profileData, zone, point, waiting.CorePointId, userCallback, out string startError, out waiting.Activate))
            {
                WaitingForCallback.Remove(waiting);
                Fail(p, startError);
            }
        }

        private static FieldInfo inSpawnProcess;

        /// <summary>
        /// RC168: the AI core point the bot starts from. BotPathFinderCorePoints.GoToPosition reads
        /// StartCorePoint.ConnectionGroupId, so a bot created with core point -1 throws a NullReferenceException
        /// on every BotOwner.GoToPoint (RC167b raid: every Native and LootingBotsSim target failed). Same choice
        /// as the game: a core point with a NavMesh path both ways, else the closest one.
        /// </summary>
        private static int ResolveCorePoint(Vector3 point)
        {
            try
            {
                AICorePoint core = AICorePointHolder.GetAnyPointToConnect(point) ?? AICorePointHolder.GetClosest(point);
                return core != null ? core.Id : -1;
            }
            catch (Exception e)
            {
                Core.Logger.Instance?.LogWarning("[BT][TestTools] core point lookup failed: " + e.Message);
                return -1;
            }
        }

        /// <summary>IBotCreator.ActivateBot(profile, position, zone, ...) plus BotSpawner.ActivateBotCallback.</summary>
        private static bool ProfileSpawn(BotSpawner spawner, Profile profile, BotCreationData data, IGetProfileData profileData, BotZone zone, Vector3 point,
            int corePointId, Action<BotOwner> userCallback, out string error, out Task activate)
        {
            error = null;
            activate = null;
            try
            {
                IBotCreator creator = spawner._botCreator;
                if (creator == null) { error = "noBotCreator"; return false; }
                inSpawnProcess = inSpawnProcess ?? typeof(BotSpawner).GetField("_inSpawnProcess", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (inSpawnProcess != null) inSpawnProcess.SetValue(spawner, (int)inSpawnProcess.GetValue(spawner) + 1);
                var stopWatch = Stopwatch.StartNew();
                // RC175a: the spawn data the creation-data overload would have set, before the group call reads it
                Func<BotOwner, BotZone, BotsGroup> group = (bot, z) =>
                {
                    try { if (bot != null && bot.SpawnProfileData == null && profileData != null) { bot.SpawnProfileData = profileData; SpawnDataSet++; } }
                    catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn data: " + e.Message); }
                    return spawner.GetGroupAndSetEnemies(bot, z);
                };
                Task task = creator.ActivateBot(profile, new PositionNote(point, corePointId, false), zone, false,
                    group,
                    bot => spawner.ActivateBotCallback(bot, data, userCallback, false, stopWatch), CancellationToken.None);
                task.ContinueWith(t => Core.Logger.Instance?.LogWarning("[BT][TestTools] ActivateBot faulted: " + t.Exception?.GetBaseException().Message),
                    TaskContinuationOptions.OnlyOnFaulted);
                activate = task;   // RC175
                return true;
            }
            catch (Exception e) { error = "activateException:" + e.GetType().Name + ":" + e.Message; return false; }
        }

        /// <summary>The physical point under the cursor moved to the NavMesh (null when it is not usable).</summary>
        internal static Vector3? PickSpawnPoint(Camera camera, out string error)
        {
            error = null;
            if (camera == null) { error = "noCamera"; return null; }
            Ray ray = camera.ScreenPointToRay(TestToolsHost.AimScreenPoint());
            if (!Physics.Raycast(ray, out RaycastHit hit, 300f, LayersMaskController.HighPolyWithTerrainMask))
            { error = "noSurfaceHit"; return null; }
            if (!NavMesh.SamplePosition(hit.point, out NavMeshHit nav, TestToolsPolicy.SpawnNavMeshRadius, NavMesh.AllAreas))
            { error = "noNavMeshNearHit"; return null; }
            float planar = new Vector2(nav.position.x - hit.point.x, nav.position.z - hit.point.z).magnitude;
            if (!TestToolsPolicy.AcceptSpawnPoint(hit.point.y, nav.position.y, planar)) { error = "navMeshPointTooFar"; return null; }
            // RC169b: not on top of another body or a spawn still in flight (raid 20261113-095714: three within 0.1 m).
            float now = Time.time;
            Vector3 point = TestBodySpacing.TryFreePoint(null, nav.position, TestToolsPolicy.SpawnClearanceMetres, now, out Vector3 free) ? free : nav.position;
            TestBodySpacing.NotePending(point, now);
            return point;
        }
    }
}
