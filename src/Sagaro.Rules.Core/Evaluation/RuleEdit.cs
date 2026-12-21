using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>A replacement to make: the matched span, the code that replaces it, and the usings it may need.</summary>
public sealed class RuleEdit(TextSpan span, string replacement, IReadOnlyList<string> usings)
{
    public TextSpan Span { get; } = span;

    public string Replacement { get; } = replacement;

    public IReadOnlyList<string> Usings { get; } = usings;

    /// <summary>The edit for a finding, or null when its rule has no <c>replace</c>.</summary>
    public static RuleEdit? From(RuleFinding finding) =>
        finding.Replacement is null ? null : new RuleEdit(finding.Node.Span, finding.Replacement, finding.Usings);
}
