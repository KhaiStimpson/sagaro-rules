using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// A problem with one rule file, reported as SR9999 by the analyzer. The analyzer reports it in every project that
/// loads the rule (Roslyn has no per-solution diagnostics, and the IDE needs it per project); tools that look at a
/// whole solution (the CLI, IDE panels) should dedupe on <see cref="Key"/>.
/// </summary>
public sealed class RuleLoadError
{
    public RuleLoadError(string path, string message)
        : this(path, message, new TextSpan(0, 0), new LinePositionSpan(LinePosition.Zero, LinePosition.Zero), isWarning: false)
    {
    }

    public RuleLoadError(string path, string message, TextSpan span, LinePositionSpan lineSpan, bool isWarning)
    {
        Path = path;
        Message = message;
        Span = span;
        LineSpan = lineSpan;
        IsWarning = isWarning;
    }

    public string Path { get; }

    public string Message { get; }

    /// <summary>Where in the rule file the problem is (the offending key's line when known, else the start of the file).</summary>
    public TextSpan Span { get; }

    public LinePositionSpan LineSpan { get; }

    /// <summary>1-based line number of <see cref="LineSpan"/>.</summary>
    public int Line => LineSpan.Start.Line + 1;

    /// <summary>True when the rule still loads (e.g. an unknown key); false when the rule can't run.</summary>
    public bool IsWarning { get; }

    /// <summary>Stable identity for deduping across projects: path, 1-based line and message (<c>path|line|message</c>).</summary>
    public string Key => $"{Path}|{Line}|{Message}";

    public override string ToString() => $"{System.IO.Path.GetFileName(Path)}({Line}): {Message}";
}
