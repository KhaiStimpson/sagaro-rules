using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Rules;

/// <summary>One rule, loaded from a <c>.sagaro/rules/SRxxxx-*.yaml</c> file (format: docs/rule-format.md).</summary>
public sealed class Rule
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string? Message { get; set; }

    public string Severity { get; set; } = "warning";

    /// <summary>
    /// The first (or only) pattern; empty for <c>require</c> and <c>forbid</c> rules. Setting it replaces
    /// <see cref="Matches"/> with this one pattern.
    /// </summary>
    public string Match
    {
        get => Matches.Count > 0 ? Matches[0] : "";
        set
        {
            Matches.Clear();
            if (!string.IsNullOrEmpty(value))
            {
                Matches.Add(value);
            }
        }
    }

    /// <summary>Every pattern in <c>match</c> (a single value or a list); they share the rule's id, message, severity and scope.</summary>
    public IList<string> Matches { get; } = new List<string>();

    public string? Replace { get; set; }

    public bool Enabled { get; set; } = true;

    public string? HelpUrl { get; set; }

    public IList<string> Usings { get; } = new List<string>();

    public RuleExamples? Examples { get; set; }

    public RuleScope? Scope { get; set; }

    public RequireSpec? Require { get; set; }

    public ForbidSpec? Forbid { get; set; }

    /// <summary>File the rule came from.</summary>
    public string Path { get; set; } = "";

    /// <summary>Directory depth of <see cref="BaseDirectory"/>; the deepest (most specific) layer wins.</summary>
    public int Depth { get; set; }

    /// <summary>The folder that holds the rule's <c>.sagaro</c> folder (project dir or repo root); scope globs are relative to it.</summary>
    public string BaseDirectory => RulePaths.BaseDirectoryOf(Path);

    public string FileName => System.IO.Path.GetFileName(Path);

    public RuleKind Kind => Require is not null ? RuleKind.Require : Forbid is not null ? RuleKind.Forbid : RuleKind.Match;

    public bool IsReplaceRule => !string.IsNullOrWhiteSpace(Replace);

    public DiagnosticSeverity? DiagnosticSeverity => Severity.Trim().ToUpperInvariant() switch
    {
        "ERROR" => Microsoft.CodeAnalysis.DiagnosticSeverity.Error,
        "WARNING" or "WARN" => Microsoft.CodeAnalysis.DiagnosticSeverity.Warning,
        "INFO" or "SUGGESTION" => Microsoft.CodeAnalysis.DiagnosticSeverity.Info,
        "HIDDEN" or "SILENT" => Microsoft.CodeAnalysis.DiagnosticSeverity.Hidden,
        _ => null,
    };

    /// <summary>Where each key (e.g. <c>match</c>, <c>scope.include</c>) is in the file, for pointing problems at it.</summary>
    internal Dictionary<string, KeyLocation> KeyLocations { get; } = new(StringComparer.Ordinal);

    /// <summary>The location of <paramref name="key"/> in the rule file, or the start of the file when unknown.</summary>
    internal KeyLocation LocationOf(string key) => KeyLocations.TryGetValue(key, out KeyLocation location) ? location : KeyLocation.FileStart;

    internal readonly struct KeyLocation(TextSpan span, LinePositionSpan lineSpan)
    {
        public static KeyLocation FileStart => new(new TextSpan(0, 0), new LinePositionSpan(LinePosition.Zero, LinePosition.Zero));

        public TextSpan Span { get; } = span;

        public LinePositionSpan LineSpan { get; } = lineSpan;
    }
}
