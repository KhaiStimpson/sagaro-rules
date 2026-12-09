namespace Sagaro.Rules.Core.Examples;

/// <summary>Which check of a rule's examples failed.</summary>
public enum RuleExampleKind
{
    /// <summary>The rule itself can't run.</summary>
    Rule,

    /// <summary>The bad example must produce exactly one finding.</summary>
    Bad,

    /// <summary>The good example must produce none.</summary>
    Good,

    /// <summary>Fixing the bad example must give the good one.</summary>
    Fix,
}
