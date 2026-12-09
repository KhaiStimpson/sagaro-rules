namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>One rule file and where it applies.</summary>
internal sealed class RuleSummary
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string Severity { get; set; } = "";

    public string Path { get; set; } = "";

    /// <summary>repo | project.</summary>
    public string Layer { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>match | require | forbid.</summary>
    public string? Kind { get; set; }

    /// <summary>Projects where this file is the effective rule.</summary>
    public List<string>? Projects { get; set; }

    /// <summary>Rule files that win over this one (same id, more specific layer).</summary>
    public List<string>? OverriddenBy { get; set; }
}
