using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Rules;

/// <summary>One rule, loaded from a <c>.sagaro/rules/SRxxxx-*.yaml</c> file.</summary>
internal sealed class Rule
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Message { get; set; }
    public string Severity { get; set; } = "warning";
    public string Match { get; set; } = "";
    public string? Replace { get; set; }
    public bool Enabled { get; set; } = true;
    public List<string> Usings { get; } = new();

    /// <summary>File the rule came from.</summary>
    public string Path { get; set; } = "";

    /// <summary>Directory depth of <see cref="Path"/>; the deepest (most specific) layer wins.</summary>
    public int Depth { get; set; }

    public bool IsReplaceRule => !string.IsNullOrWhiteSpace(Replace);

    public DiagnosticSeverity? DiagnosticSeverity => Severity.Trim().ToLowerInvariant() switch
    {
        "error" => Microsoft.CodeAnalysis.DiagnosticSeverity.Error,
        "warning" or "warn" => Microsoft.CodeAnalysis.DiagnosticSeverity.Warning,
        "info" or "suggestion" => Microsoft.CodeAnalysis.DiagnosticSeverity.Info,
        "hidden" or "silent" => Microsoft.CodeAnalysis.DiagnosticSeverity.Hidden,
        _ => null,
    };
}
