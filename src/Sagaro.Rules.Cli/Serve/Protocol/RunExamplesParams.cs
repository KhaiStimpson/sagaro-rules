namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ runExamples: test a draft's examples.</summary>
internal sealed class RunExamplesParams
{
    public RuleDraftDto Rule { get; set; } = new();

    /// <summary>Compile against this project (default: the first one the rule applies to).</summary>
    public string? ProjectPath { get; set; }
}
