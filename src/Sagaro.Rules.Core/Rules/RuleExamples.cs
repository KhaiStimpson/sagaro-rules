namespace Sagaro.Rules.Core.Rules;

/// <summary>A rule's <c>examples</c>: docs, and tests (bad → one finding, good → none, fix(bad) == good).</summary>
public sealed class RuleExamples
{
    public string? Bad { get; set; }

    public string? Good { get; set; }
}
