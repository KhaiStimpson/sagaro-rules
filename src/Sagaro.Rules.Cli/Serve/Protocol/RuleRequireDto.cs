namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>require ("must have") rules.</summary>
internal sealed class RuleRequireDto
{
    /// <summary>class | method.</summary>
    public string On { get; set; } = "class";

    public string? DerivesFrom { get; set; }

    public string? WithAttribute { get; set; }

    public List<string>? AnyAttribute { get; set; }
}
