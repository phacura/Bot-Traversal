using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Bot;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Common.Models.Logging;

namespace BotTraversalServer;

/// <summary>Request body of /bottraversal/spawns/suppress.</summary>
public record SpawnSuppressionRequest : IRequestData
{
    public bool Suppress { get; set; }
}

/// <summary>Reply of /bottraversal/spawns/suppress: the state the server now holds.</summary>
public record SpawnSuppressionState
{
    public bool Suppress { get; set; }
    public int Hooked { get; set; }
    public int Removed { get; set; }
}

/// <summary>
/// RC205: Bot Traversal's own F12 "Suppress All Bot Spawns". Every bot the game asks the server for goes through
/// BotController's public generation call (the raid-start profiles, waves, bosses and the bots of spawn mods that use
/// the game's spawner). While suppression is on, a prefix empties the request's conditions, so the server answers with
/// no bot. The F12 test bots are generated through /bottraversal/testbot/generate, which calls the protected wave
/// generator directly, and PIT Fireteam generates its followers through its own route - neither is touched.
///
/// The client sends the F12 value to this route when it changes and, while it is on, again every 30 s outside a raid, so
/// the state is set before the raid loads its bots. The value is kept per game session and applies to the generation
/// calls of that session only (the Fika host or single player generates the bots), so a Fika client's own value never
/// changes the host's raid. A generation call without a session argument is suppressed when any session asked for it.
///
/// The hook is found by shape, never by a version or a method name: every public instance method declared on
/// BotController that takes a GenerateBotsRequestData. When the shape is not found the route still answers, with
/// Hooked = 0, and the client reports that suppression is unavailable on this SPT version.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Routers + 21)]
public class SpawnSuppressionRouter : StaticRouter
{
    private const string SuppressUrl = "/bottraversal/spawns/suppress";

    private static HttpResponseUtil _httpResponseUtil = null!;
    private static ISptLogger<SpawnSuppressionRouter> _logger = null!;
    private static readonly ConcurrentDictionary<string, bool> Sessions = new();
    private static int _hooked = -1;
    private static int _removed;
    private static readonly object Gate = new();

    public SpawnSuppressionRouter(
        JsonUtil jsonUtil,
        HttpResponseUtil httpResponseUtil,
        ISptLogger<SpawnSuppressionRouter> logger) : base(jsonUtil, GetRoutes())
    {
        _httpResponseUtil = httpResponseUtil;
        _logger = logger;
        Install();
    }

    private static List<RouteAction> GetRoutes() =>
    [
        new RouteAction<SpawnSuppressionRequest>(SuppressUrl,
            async (url, info, sessionId, output, token) => await Set(info, sessionId))
    ];

    /// <summary>The generation calls the prefix goes on: public, instance, declared on the controller, taking the request.</summary>
    internal static List<MethodInfo> Targets(Type controller, Type request)
    {
        var found = new List<MethodInfo>();
        foreach (MethodInfo m in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            if (m.IsAbstract || m.ContainsGenericParameters) continue;
            if (m.GetParameters().Any(p => p.ParameterType == request)) found.Add(m);
        }
        return found;
    }

    private static void Install()
    {
        lock (Gate)
        {
            if (_hooked >= 0) return;
            _hooked = 0;
            try
            {
                var harmony = new Harmony("bottraversal.server.spawnsuppression");
                var prefix = new HarmonyMethod(typeof(SpawnSuppressionRouter).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static))
                {
                    priority = Priority.First
                };
                foreach (MethodInfo target in Targets(typeof(BotController), typeof(GenerateBotsRequestData)))
                {
                    harmony.Patch(target, prefix: prefix);
                    _hooked++;
                }
            }
            catch (Exception e)
            {
                _logger.Error("[Bot Traversal] Spawn suppression hook failed: " + e.Message);
            }
            if (_hooked == 0)
                _logger.Warning("[Bot Traversal] Bot generation call not found; F12 spawn suppression is unavailable on this SPT version.");
            else
                _logger.Info("[Bot Traversal] Spawn suppression ready: " + SuppressUrl + " (" + _hooked + " generation call(s) hooked)");
        }
    }

    /// <summary>Does this generation call belong to a session that asked for suppression?</summary>
    internal static bool Applies(object[] args, IReadOnlyDictionary<string, bool> sessions)
    {
        if (sessions.Count == 0) return false;
        foreach (object arg in args)
            if (arg is MongoId id)
                return sessions.TryGetValue(id.ToString(), out bool on) && on;
        return sessions.Values.Any(v => v);
    }

    private static void Prefix(object[] __args)
    {
        if (__args == null || Sessions.IsEmpty || !Applies(__args, Sessions)) return;
        foreach (object arg in __args)
        {
            if (arg is GenerateBotsRequestData request && request.Conditions != null && request.Conditions.Count > 0)
            {
                Interlocked.Add(ref _removed, request.Conditions.Count);
                request.Conditions.Clear();
            }
        }
    }

    private static ValueTask<string> Set(SpawnSuppressionRequest request, MongoId sessionId)
    {
        bool value = request?.Suppress == true;
        string key = sessionId.ToString();
        Sessions.TryGetValue(key, out bool was);
        if (value != was)
            _logger.Info("[Bot Traversal] Spawn suppression " + (value ? "on: no bot is generated for this session until it is turned off" : "off"));
        Sessions[key] = value;
        return new ValueTask<string>(_httpResponseUtil.GetBody(new SpawnSuppressionState { Suppress = value, Hooked = Math.Max(0, _hooked), Removed = _removed }));
    }
}
