using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Samples.Tests;

/// <summary>
/// Each Bookings rule's examples, run as tests against the Domain's own source (so IsBlank() and Result bind):
/// bad gives exactly one finding, good none, and fixing bad gives good. What `sagaro-rules test` does for the sample.
/// </summary>
public sealed class BookingsRuleExampleTests
{
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    public static IEnumerable<TheoryDataRow<string>> RulesWithExamples() =>
        Directory.GetFiles(BookingsBuild.SampleRoot, "*.yaml", SearchOption.AllDirectories)
            .Where(p => p.Contains($"{Path.DirectorySeparatorChar}.sagaro{Path.DirectorySeparatorChar}rules{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(p => File.ReadAllText(p).Contains("examples:", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(BookingsBuild.SampleRoot, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .Select(p => new TheoryDataRow<string>(p) { Skip = NeedsProjectReferences(p) });

    /// <summary>
    /// forbid/require examples name EF Core and ASP.NET Core types, which this in-process run (framework references only)
    /// can't bind. `sagaro-rules test samples/Bookings` runs them with each project's references, in CI.
    /// </summary>
    private static string? NeedsProjectReferences(string relativePath)
    {
        string text = File.ReadAllText(Path.Combine(BookingsBuild.SampleRoot, relativePath)).Replace("\r", "", StringComparison.Ordinal);
        return text.Contains("\nforbid:", StringComparison.Ordinal) || text.Contains("\nrequire:", StringComparison.Ordinal)
            ? "Needs the project's EF Core / ASP.NET Core references; run by `sagaro-rules test` in CI"
            : null;
    }

    [Theory]
    [MemberData(nameof(RulesWithExamples))]
    public void Given_a_bookings_rule_When_its_examples_run_Then_they_pass(string relativePath)
    {
        string path = Path.Combine(BookingsBuild.SampleRoot, relativePath);
        Rule rule = RuleParser.Parse(path, File.ReadAllText(path)).Rule!;
        string[] domainSource = [ImplicitUsings, .. Directory.GetFiles(Path.Combine(BookingsBuild.SampleRoot, "src", "Bookings.Domain"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            // Money carries the planted EF Core leak; the examples compile without EF Core, so drop it.
            .Select(p => File.ReadAllText(p).Replace("using Microsoft.EntityFrameworkCore;", "", StringComparison.Ordinal).Replace("[Owned]", "", StringComparison.Ordinal))];

        RuleExampleResult result = RuleExampleRunner.Run(rule, TestReferences.Framework, domainSource, TestContext.Current.CancellationToken);

        result.Failures.Select(f => f.Example + ": " + f.Reason).ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
    }
}
