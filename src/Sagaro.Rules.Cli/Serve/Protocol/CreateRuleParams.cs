namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ createRule.</summary>
internal sealed class CreateRuleParams
{
    public RuleDraftDto Draft { get; set; } = new();

    /// <summary>repo | project, or (protocol 2) global | userRepo | userProject.</summary>
    public string Layer { get; set; } = "repo";

    /// <summary>The csproj for a project or user project rule; null otherwise.</summary>
    public string? ProjectPath { get; set; }

    /// <summary>Return the file without writing it.</summary>
    public bool? DryRun { get; set; }
}
