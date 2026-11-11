#nullable disable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Comfort.Common;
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
        }

        private const string Route = "/bottraversal/testbot/generate";
        private const float RequestTimeoutSeconds = 30f;
        private static readonly List<Pending> Queue = new List<Pending>(2);
        internal static int Spawned, Failed;

        internal static bool Busy => Queue.Count > 0;

        internal static void Reset() { Queue.Clear(); Spawned = 0; Failed = 0; }

        /// <summary>Ask the server for a profile; returns an error name or null when the request was sent.</summary>
        internal static string Request(WildSpawnType role, BotDifficulty difficulty, Vector3 point, string source)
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
                    Role = role, Difficulty = difficulty, Point = point, RequestedAt = Time.unscaledTime, Source = source
                });
                return null;
            }
            catch (Exception e)
            {
                Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn request failed: " + e.Message);
                return "requestException";
            }
        }

        internal static void Tick(float now)
        {
            for (int i = Queue.Count - 1; i >= 0; i--)
            {
                Pending p = Queue[i];
                if (!p.Task.IsCompleted)
                {
                    if (now - p.RequestedAt > RequestTimeoutSeconds) { Queue.RemoveAt(i); Fail(p, "timeout"); }
                    continue;
                }
                Queue.RemoveAt(i);
                if (p.Task.IsFaulted || p.Task.IsCanceled) { Fail(p, "serverError:" + (p.Task.Exception?.GetBaseException().Message ?? "cancelled")); continue; }
                ProfileDescriptor[] descriptors = p.Task.Result;
                if (descriptors == null || descriptors.Length == 0) { Fail(p, "serverReturnedNoBot"); continue; }
                try { Spawn(p, new Profile(descriptors[0])); }
                catch (Exception e) { Fail(p, "spawnException:" + e.GetType().Name + ":" + e.Message); }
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
            TestBotRoster.Reserve(profile.Id);
            var profileData = new GetProfileDataParams(profile.Side, p.Role, p.Difficulty, Time.time, new BotSpawnParams(), false);
            BotCreationData data = BotCreationData.CreateWithoutProfile(profileData);
            data.AddProfile(profile);
            string role = p.Role.ToString(), source = p.Source;
            Vector3 point = p.Point;
            spawner.SpawnBotsInZoneOnPositions(new List<ISpawnPoint> { new TestSpawnPoint(point) }, zone, data, bot =>
            {
                try
                {
                    TestBotRoster.Attach(bot);
                    Spawned++;
                    Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.spawn", bot, new
                    {
                        ok = true, role, source, abpsExemptionApi = TestBotRoster.AbpsApiPresent,
                        zone = zone.name, zoneDistance = Math.Round(zoneDistance, 1),
                        point = new { x = Math.Round(point.x, 2), y = Math.Round(point.y, 2), z = Math.Round(point.z, 2) },
                        spawnedAt = new { x = Math.Round(bot.Position.x, 2), y = Math.Round(bot.Position.y, 2), z = Math.Round(bot.Position.z, 2) },
                        nickname = bot.Profile?.Info?.Nickname, count = TestBotRoster.Count
                    });
                    TestToolsHost.Notify("Test bot spawned: " + role + " (" + bot.Profile?.Info?.Nickname + ")", false);
                }
                catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] spawn callback: " + e.Message); }
            });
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
            return nav.position;
        }
    }
}
