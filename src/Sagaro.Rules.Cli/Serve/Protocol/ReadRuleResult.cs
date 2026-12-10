namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← readRule: the rule as a draft (send it back to createRule with its id to save), and where it lives.</summary>
internal sealed class ReadRuleResult
{
    public RuleDraftDto Draft { get; set; } = new();

    /// <summary>repo | project, or (protocol 2) global | userRepo | userProject.</summary>
    public string Layer { get; set; } = "repo";

    /// <summary>The csproj for a project rule; null for a repo rule.</summary>
    public string? ProjectPath { get; set; }

    /// <summary>Problems in the file (it may still load).</summary>
    public List<ProtocolError> Errors { get; set; } = [];
}
