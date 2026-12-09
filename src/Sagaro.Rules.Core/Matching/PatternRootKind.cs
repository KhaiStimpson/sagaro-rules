namespace Sagaro.Rules.Core.Matching;

/// <summary>The kind of node a pattern's root is; part of the analyzer's pre-filter key.</summary>
public enum PatternRootKind
{
    Invocation,
    MemberAccess,
    ObjectCreation,
    Identifier,

    /// <summary><c>$x$?.M()</c>; keyed by the member name.</summary>
    ConditionalAccess,

    /// <summary><c>await $t$.ConfigureAwait(false)</c>; keyed by the awaited member name.</summary>
    Await,

    /// <summary><c>$s$.Count() &gt; 0</c>; keyed by operator family and the name (or literal kind) of one operand.</summary>
    Binary,

    /// <summary><c>!string.IsNullOrEmpty($s$)</c>; keyed by operator and the operand's name.</summary>
    Unary,

    /// <summary><c>""</c>; keyed by literal kind.</summary>
    Literal,

    /// <summary>One statement; keyed by statement kind (and the called name for an expression statement).</summary>
    Statement,

    /// <summary><c>[System.Obsolete]</c>; keyed by the attribute name without the <c>Attribute</c> suffix.</summary>
    Attribute,
}
