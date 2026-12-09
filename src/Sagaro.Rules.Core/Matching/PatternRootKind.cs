namespace Sagaro.Rules.Core.Matching;

/// <summary>The kind of expression a pattern's root is; part of the analyzer's pre-filter key.</summary>
public enum PatternRootKind
{
    Invocation,
    MemberAccess,
    ObjectCreation,
    Identifier,
}
