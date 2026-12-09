namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ createRule.</summary>
internal sealed class CreateRuleParams
{
    public RuleDraftDto Draft { get; set; } = new();

    /// <summary>repo | project.</summary>
    public string Layer { get; set; } = "repo";

    /// <summary>The csproj for a project rule; null for the repo layer.</summary>
    public string? ProjectPath { get; set; }

    /// <summary>Return the file without writing it.</summary>
    public bool? DryRun { get; set; }
}
