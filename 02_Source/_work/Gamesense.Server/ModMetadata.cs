using SPTarkov.Server.Core.Models.Spt.Mod;

namespace Gamesense.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.gamesense.server";
    public string Name { get; init; } = "Gamesense.Server";
    public string Author { get; init; } = "79c1nt";
    public List<string>? Contributors { get; init; } = new();
    public SemanticVersioning.Version Version { get; init; } = new SemanticVersioning.Version("1.0.0", false);
    public SemanticVersioning.Range SptVersion { get; init; } = new SemanticVersioning.Range("~5.0.0", false);
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
}