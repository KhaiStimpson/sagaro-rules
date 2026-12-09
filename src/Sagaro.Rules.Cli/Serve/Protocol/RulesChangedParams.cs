namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>sagaro/rulesChanged (server → client): rule files changed on disk.</summary>
internal sealed class RulesChangedParams
{
    public List<string> Paths { get; set; } = [];
}
