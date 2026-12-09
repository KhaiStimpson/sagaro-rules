namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A rule's scope.</summary>
internal sealed class RuleScopeDto
{
    public List<string>? Include { get; set; }

    public List<string>? Exclude { get; set; }

    public List<string>? Projects { get; set; }
}
