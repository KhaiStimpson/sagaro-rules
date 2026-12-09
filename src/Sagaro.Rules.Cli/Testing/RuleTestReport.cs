namespace Sagaro.Rules.Cli.Testing;

/// <summary>Everything <c>sagaro-rules test</c> found.</summary>
internal sealed class RuleTestReport(IReadOnlyList<RuleTestOutcome> rules, IReadOnlyList<RuleProblem> problems)
{
    public IReadOnlyList<RuleTestOutcome> Rules { get; } = rules;

    public IReadOnlyList<RuleProblem> Problems { get; } = problems;

    public int Failed => Rules.Count(r => r.Status == RuleTestStatus.Failed);

    public int Passed => Rules.Count(r => r.Status == RuleTestStatus.Passed);

    public int Skipped => Rules.Count(r => r.Status == RuleTestStatus.Skipped);

    public int Errors => Problems.Count(p => !p.IsWarning);

    public bool Succeeded => Failed == 0 && Errors == 0;
}
