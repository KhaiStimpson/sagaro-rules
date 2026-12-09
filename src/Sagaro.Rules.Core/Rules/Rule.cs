using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Rules;

/// <summary>One rule, loaded from a <c>.sagaro/rules/SRxxxx-*.yaml</c> file.</summary>
public sealed class Rule
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string? Message { get; set; }

    public string Severity { get; set; } = "warning";

    public string Match { get; set; } = "";

    public string? Replace { get; set; }

    public bool Enabled { get; set; } = true;

    public IList<string> Usings { get; } = new List<string>();

    /// <summary>File the rule came from.</summary>
    public string Path { get; set; } = "";

    /// <summary>Directory depth of <see cref="Path"/>; the deepest (most specific) layer wins.</summary>
    public int Depth { get; set; }

    public bool IsReplaceRule => !string.IsNullOrWhiteSpace(Replace);

    public DiagnosticSeverity? DiagnosticSeverity => Severity.Trim().ToUpperInvariant() switch
    {
        "ERROR" => Microsoft.CodeAnalysis.DiagnosticSeverity.Error,
        "WARNING" or "WARN" => Microsoft.CodeAnalysis.DiagnosticSeverity.Warning,
        "INFO" or "SUGGESTION" => Microsoft.CodeAnalysis.DiagnosticSeverity.Info,
        "HIDDEN" or "SILENT" => Microsoft.CodeAnalysis.DiagnosticSeverity.Hidden,
        _ => null,
    };
}
