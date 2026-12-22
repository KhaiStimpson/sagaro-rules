using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Testing;

/// <summary>Everything <c>sagaro-rules test</c> found.</summary>
internal sealed class RuleTestReport(IReadOnlyList<RuleTestOutcome> rules, IReadOnlyList<RuleLoadError> problems, IReadOnlyList<string> installedPacks)
{
    public IReadOnlyList<RuleTestOutcome> Rules { get; } = rules;

    /// <summary>Rule file problems (what the analyzer reports as SR9999), once each.</summary>
    public IReadOnlyList<RuleLoadError> Problems { get; } = problems;

    /// <summary>Rule packs the projects reference, whose examples aren't run here.</summary>
    public IReadOnlyList<string> InstalledPacks { get; } = installedPacks;

    public int Failed => Rules.Count(r => r.Status == RuleTestStatus.Failed);

    public int Passed => Rules.Count(r => r.Status == RuleTestStatus.Passed);

    public int Skipped => Rules.Count(r => r.Status == RuleTestStatus.Skipped);

    public int Errors => Problems.Count(p => !p.IsWarning);

    public bool Succeeded => Failed == 0 && Errors == 0;
}
