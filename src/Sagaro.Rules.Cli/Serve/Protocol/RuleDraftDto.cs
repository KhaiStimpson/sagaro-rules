namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A rule as it would be written to .sagaro/rules/&lt;id&gt;-&lt;slug&gt;.yaml; exactly one of Match, Require and Forbid on a complete rule.</summary>
internal sealed class RuleDraftDto
{
    /// <summary>With createRule: an existing id overwrites that rule's file.</summary>
    public string? Id { get; set; }

    public string? Title { get; set; }

    public string? Severity { get; set; }

    public string? Message { get; set; }

    public bool? Enabled { get; set; }

    public string? HelpUrl { get; set; }

    public string? Match { get; set; }

    public string? Replace { get; set; }

    public RuleRequireDto? Require { get; set; }

    public RuleForbidDto? Forbid { get; set; }

    public List<string>? Usings { get; set; }

    public RuleExamplesDto? Examples { get; set; }

    public RuleScopeDto? Scope { get; set; }
}
