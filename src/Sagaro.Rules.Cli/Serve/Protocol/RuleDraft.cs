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

/// <summary>require ("must have") rules.</summary>
internal sealed class RuleRequireDto
{
    /// <summary>class | method.</summary>
    public string On { get; set; } = "class";

    public string? DerivesFrom { get; set; }

    public string? WithAttribute { get; set; }

    public List<string>? AnyAttribute { get; set; }
}

/// <summary>forbid (layer) rules.</summary>
internal sealed class RuleForbidDto
{
    public List<string> Namespaces { get; set; } = [];
}

/// <summary>A rule's examples.</summary>
internal sealed class RuleExamplesDto
{
    public string? Bad { get; set; }

    public string? Good { get; set; }
}

/// <summary>A rule's scope.</summary>
internal sealed class RuleScopeDto
{
    public List<string>? Include { get; set; }

    public List<string>? Exclude { get; set; }

    public List<string>? Projects { get; set; }
}
