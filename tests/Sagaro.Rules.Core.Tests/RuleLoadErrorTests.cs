using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleLoadErrorTests
{
    private const string Path = TestPaths.RepoRules + "SR0001-rule.yaml";

    private static RuleLoadError At(int line, string message) =>
        new(Path, message, new TextSpan(line * 10, 3), new LinePositionSpan(new LinePosition(line, 0), new LinePosition(line, 3)), isWarning: false);

    [Fact]
    public void Given_the_same_problem_reported_by_two_projects_When_keyed_Then_the_keys_are_equal()
    {
        RuleLoadError first = At(2, "'match' isn't valid C#.");
        RuleLoadError second = At(2, "'match' isn't valid C#.");

        second.Key.ShouldBe(first.Key);
    }

    [Theory]
    [InlineData(2, "'replace' isn't valid C#.")]
    [InlineData(5, "'match' isn't valid C#.")]
    public void Given_another_message_or_another_line_When_keyed_Then_the_keys_differ(int line, string message) =>
        At(line, message).Key.ShouldNotBe(At(2, "'match' isn't valid C#.").Key);
}
