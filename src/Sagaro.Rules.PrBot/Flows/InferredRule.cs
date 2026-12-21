using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// A replace rule inferred from a suggestion: the draft, the minimal before/after pair (the rule's examples), what
/// inference wants the reviewer to know, and whether the code was bound to types.
/// </summary>
public sealed record InferredRule(RuleDraft Draft, string Before, string After, IReadOnlyList<string> Notes, bool HadContext);

/// <summary>The inferred rule, or why the suggestion can't become one (phrased for a reply).</summary>
public sealed record InferredRuleResult(InferredRule? Rule, string? Error);
