using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>The sentences the CLI and the SR9000 analyzer both use for wrapper findings, so they read the same.</summary>
public static class WrapperMessages
{
    /// <summary><c>string.IsNullOrWhiteSpace</c>: the wrapped API without the negation.</summary>
    public static string Api(Wrapper wrapper) => wrapper.WrappedDisplay.TrimStart('!');

    /// <summary><see cref="RuleDraft.CreatedFrom"/> of a rule made from an unused-wrapper suggestion.</summary>
    public const string UnusedWrapperOrigin = "discovery (unused wrapper)";

    /// <summary><c>IsBlank() wraps string.IsNullOrWhiteSpace(), but 2 call sites</c>.</summary>
    public static string Bypassed(Wrapper wrapper, int count) =>
        $"{wrapper.WrapperMethod.Name}() wraps {wrapper.WrappedDisplay}(), but {SourceLocations.Plural(count, "call site", "call sites")}";

    /// <summary><c>IsBlank's value parameter is missing [NotNullWhen(false)], which string.IsNullOrWhiteSpace has.</c></summary>
    public static string Missing(Wrapper wrapper, IReadOnlyList<NullabilityGap> gaps) =>
        string.Join(" and ", gaps.Select(g => $"{g.Target} is missing {g.AttributeText}")) + $", which {Api(wrapper)} has.";

    /// <summary><c>Call sites rewritten to IsBlank() would get nullable warnings (CS8604).</c></summary>
    public static string Consequence(Wrapper wrapper) =>
        $"Call sites rewritten to {wrapper.WrapperMethod.Name}() would get nullable warnings (CS8604).";

    /// <summary><c>[NotNullWhen(false)] to IsBlank's value parameter</c> (joined with "and").</summary>
    public static string CopyList(IReadOnlyList<NullabilityGap> gaps) =>
        string.Join(" and ", gaps.Select(g => $"{g.AttributeText} to {g.Target}"));
}
