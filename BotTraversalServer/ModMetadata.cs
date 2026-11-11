using SPTarkov.Server.Core.Models.Spt.Mod;

namespace BotTraversalServer;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.bottraversal.server";
    public string Name { get; init; } = "Bot Traversal Server";
    public string Author { get; init; } = "Bot Traversal";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.0.1");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
    public string? WWWRootUrl { get; init; }
}
