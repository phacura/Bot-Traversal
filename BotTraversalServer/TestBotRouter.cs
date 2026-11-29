using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Models.Eft.Bot;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Common.Models.Logging;

namespace BotTraversalServer;

/// <summary>Request body of /bottraversal/testbot/generate.</summary>
public record TestBotGenerateRequest : IRequestData
{
    public string? Role { get; set; }
    public string? Difficulty { get; set; }
    public int Count { get; set; } = 1;
}

/// <summary>
/// Generates bot profiles for the Bot Traversal F12 test tools. It calls BotController.GenerateBotWaves
/// directly (the protected method that /client/game/bot/generate reaches through BotController.Generate)
/// so a mod that filters or rewrites BotController.Generate - and Bot Traversal's own F12 spawn suppression,
/// which empties the requests there - cannot remove the requested role. The response has the same shape as
/// /client/game/bot/generate, so the client reads it like any other bot generation.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Routers + 20)]
public class TestBotRouter : StaticRouter
{
    private const string GenerateUrl = "/bottraversal/testbot/generate";
    private const int MaxCount = 10;

    private static BotController _botController = null!;
    private static ProfileHelper _profileHelper = null!;
    private static HttpResponseUtil _httpResponseUtil = null!;
    private static ISptLogger<TestBotRouter> _logger = null!;
    private static MethodInfo? _generateBotWaves;

    public TestBotRouter(
        JsonUtil jsonUtil,
        BotController botController,
        ProfileHelper profileHelper,
        HttpResponseUtil httpResponseUtil,
        ISptLogger<TestBotRouter> logger) : base(jsonUtil, GetRoutes())
    {
        _botController = botController;
        _profileHelper = profileHelper;
        _httpResponseUtil = httpResponseUtil;
        _logger = logger;
        _generateBotWaves = typeof(BotController).GetMethod("GenerateBotWaves", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (_generateBotWaves == null)
            _logger.Error("[Bot Traversal] BotController.GenerateBotWaves not found; test bot generation is unavailable on this SPT version.");
        else
            _logger.Info("[Bot Traversal] Test bot route ready: " + GenerateUrl);
    }

    private static List<RouteAction> GetRoutes() =>
    [
        new RouteAction<TestBotGenerateRequest>(GenerateUrl,
            async (url, info, sessionId, output, token) => await Generate(info, sessionId))
    ];

    private static async ValueTask<string> Generate(TestBotGenerateRequest request, MongoId sessionId)
    {
        if (_generateBotWaves == null)
            return _httpResponseUtil.EmptyArrayResponse();
        if (string.IsNullOrWhiteSpace(request?.Role))
            return _httpResponseUtil.EmptyArrayResponse();

        int count = Math.Clamp(request.Count, 1, MaxCount);
        var generate = new GenerateBotsRequestData
        {
            Conditions =
            [
                new GenerateCondition { Role = request.Role, Limit = count, Difficulty = string.IsNullOrWhiteSpace(request.Difficulty) ? "normal" : request.Difficulty }
            ]
        };

        var pmc = _profileHelper.GetPmcProfile(sessionId);
        var task = (Task?)_generateBotWaves.Invoke(_botController, [sessionId, generate, pmc]);
        if (task == null)
            return _httpResponseUtil.EmptyArrayResponse();
        await task.ConfigureAwait(false);
        object? bots = task.GetType().GetProperty("Result")?.GetValue(task);
        _logger.Info($"[Bot Traversal] Generated {count} test bot(s): role={request.Role}");
        return bots == null ? _httpResponseUtil.EmptyArrayResponse() : _httpResponseUtil.GetBody(bots);
    }
}
