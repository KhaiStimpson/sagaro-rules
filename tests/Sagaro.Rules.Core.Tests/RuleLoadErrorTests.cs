using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleLoadErrorTests
{
    private const string Path = TestPaths.RepoRules + "SR0001-rule.yaml";

    private static RuleLoadError At(int line, string message, bool isWarning = false) =>
        new(Path, message, new TextSpan(line * 10, 3), new LinePositionSpan(new LinePosition(line, 0), new LinePosition(line, 3)), isWarning);

    [Fact]
    public void Given_the_same_problem_reported_by_two_projects_When_keyed_Then_the_keys_are_equal()
    {
        RuleLoadError first = At(2, "'match' isn't valid C#.");
        RuleLoadError second = At(2, "'match' isn't valid C#.");

        second.Key.ShouldBe(first.Key);
    }

    [Fact]
    public void Given_two_problems_on_the_same_line_When_keyed_Then_the_keys_differ()
    {
        At(2, "'match' isn't valid C#.").Key.ShouldNotBe(At(2, "'replace' isn't valid C#.").Key);
    }

    [Fact]
    public void Given_the_same_message_on_two_lines_When_keyed_Then_the_keys_differ()
    {
        At(2, "Unknown key.", isWarning: true).Key.ShouldNotBe(At(5, "Unknown key.", isWarning: true).Key);
    }
}
