namespace Sagaro.Rules.Core.Rules;

/// <summary>Why a store rule doesn't run: a repo rule has its id, or is the same rule.</summary>
public enum RuleShadowKind
{
    /// <summary>A rule in a higher layer claims the same id.</summary>
    SameId,

    /// <summary>A rule in the repo is the same rule (same kind, patterns, replacement, require/forbid).</summary>
    Duplicate,
}

/// <summary>A store rule that an in-repo rule hides (docs/store.md, "Shadowing").</summary>
public sealed class RuleShadowing
{
    public RuleShadowing(Rule shadowed, Rule by, RuleShadowKind kind)
    {
        Shadowed = shadowed;
        By = by;
        Kind = kind;
    }

    /// <summary>The store rule that doesn't run.</summary>
    public Rule Shadowed { get; }

    /// <summary>The repo or project rule that runs instead.</summary>
    public Rule By { get; }

    public RuleShadowKind Kind { get; }

    public override string ToString() => Kind == RuleShadowKind.SameId
        ? $"{By.Id} in {By.FileName} shadows your store rule {Shadowed.FileName}: the store rule never runs in this repo. Give one of them another id."
        : $"Your store rule {Shadowed.Id} ({Shadowed.FileName}) is the same rule as {By.Id} ({By.FileName}) in the repo, so only the repo's runs.";
}
