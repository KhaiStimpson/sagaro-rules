using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;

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

    /// <summary>The layer the rule was loaded from (set by <see cref="RuleLoader"/>); a higher layer wins for the same id.</summary>
    public RuleLayer Layer { get; set; } = RuleLayer.Repo;

    /// <summary>True when the rule comes from the user store (<c>~/.sagaro</c>), not the repo.</summary>
    public bool IsFromStore => RuleLayers.IsStore(Layer);

    /// <summary>The rule pack (NuGet package id) the rule came in; null at every other layer.</summary>
    public string? Pack { get; set; }

    /// <summary>
    /// True for a file that only switches an inherited rule on (<c>id</c> and <c>enabled: true</c>, nothing else). What the
    /// rule checks comes from the next layer down that says (docs/rule-format.md).
    /// </summary>
    public bool IsSwitchOn { get; internal set; }

    /// <summary>For a file that switched a rule on (<see cref="IsSwitchOn"/>): that rule, once loaded.</summary>
    public Rule? TurnsOn { get; internal set; }

    /// <summary>True when the file says what to check (a file that only switches a rule on or off doesn't).</summary>
    public bool HasCheck => Matches.Count > 0 || Require is not null || Forbid is not null;

    /// <summary>Set for store and pack rules: the folder their scope globs are relative to (see <see cref="RuleFile.BaseDirectory"/>).</summary>
    public string? BaseDirectoryOverride { get; set; }

    /// <summary>
    /// The folder scope globs are relative to (forward slashes): the folder holding the rule's <c>.sagaro</c> folder
    /// (project dir or repo root), or, for a store or pack rule, the repo root or project folder it applies to.
    /// </summary>
    public string BaseDirectory => BaseDirectoryOverride is { Length: > 0 } b ? RulePaths.Normalize(b).TrimEnd('/') : RulePaths.BaseDirectoryOf(Path);

    public string FileName => RulePaths.FileName(Path);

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

    /// <summary>A problem with this rule, pointing at <paramref name="key"/> in its file.</summary>
    internal RuleLoadError ErrorAt(string key, string message, bool isWarning = false)
    {
        KeyLocation location = LocationOf(key);
        RuleLoadError error = new(Path, message, location.Span, location.LineSpan, isWarning);
        return Pack is { } pack ? error.FromPack(pack) : error;
    }

    internal readonly struct KeyLocation(TextSpan span, LinePositionSpan lineSpan)
    {
        public static KeyLocation FileStart => new(new TextSpan(0, 0), new LinePositionSpan(LinePosition.Zero, LinePosition.Zero));

        public TextSpan Span { get; } = span;

        public LinePositionSpan LineSpan { get; } = lineSpan;
    }
}
