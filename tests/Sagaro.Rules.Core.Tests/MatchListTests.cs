using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary><c>match</c> as a list: several patterns sharing one rule's id, message, severity and scope.</summary>
public sealed class MatchListTests
{
    private const string Path = TestPaths.RepoRules + "SR0001-rule.yaml";

    private static readonly string[] Clock = ["System.DateTime.Now", "System.DateTime.UtcNow", "System.DateTimeOffset.Now", "System.DateTimeOffset.UtcNow"];

    private static CompiledRuleSet SetOf(RuleBuilder rule) => CompiledRuleSet.Create([rule.ToRuleFile()]);

    [Theory]
    [InlineData("match: [System.DateTime.Now, System.DateTime.UtcNow, System.DateTimeOffset.Now, System.DateTimeOffset.UtcNow]")]
    [InlineData("match:\n  - System.DateTime.Now\n  - System.DateTime.UtcNow\n  - System.DateTimeOffset.Now\n  - \"System.DateTimeOffset.UtcNow\"")]
    public void Given_a_match_list_When_parsed_Then_every_pattern_is_read_in_order_and_Match_is_the_first(string match)
    {
        RuleParseResult result = RuleParser.Parse(Path, $"id: SR0001\n{match}\n");

        result.Errors.ShouldBeEmpty();
        Rule rule = result.Rule.ShouldNotBeNull();
        rule.Matches.ShouldBe(Clock);
        rule.Match.ShouldBe("System.DateTime.Now");
    }

    [Theory]
    [InlineData("System.DateTime.Now", "System.DateTime.UtcNow +", null, "Pattern 2 of 'match' (System.DateTime.UtcNow +): 'match' isn't valid C#: Expected expression (column 25). Write it as code you could paste into a method, with $name$ placeholders, e.g. string.IsNullOrWhiteSpace($value:string$).")]
    [InlineData("string.IsNullOrWhiteSpace($value:string$)", "string.IsNullOrEmpty($text:string$)", "$value$.IsBlank()", "'replace' uses $value$, but pattern 2 of 'match' (string.IsNullOrEmpty($text:string$)) doesn't bind it, so there's nothing to fill it with (it binds $text$). Use a placeholder from 'match', or add $value$ to 'match'.")]
    public void Given_a_list_whose_second_pattern_is_wrong_When_compiled_Then_the_error_names_the_pattern_by_number(string first, string second, string? replace, string message)
    {
        RuleBuilder rule = A.Rule().MatchingAny(first, second);
        CompiledRuleSet set = SetOf(replace is null ? rule : rule.ReplacingWith(replace));

        set.Rules.ShouldBeEmpty();
        set.Errors.ShouldHaveSingleItem().Message.ShouldBe(message);
    }

    [Fact]
    public void Given_a_list_match_When_compiled_Then_the_rule_has_one_pattern_per_item()
    {
        CompiledRuleSet set = SetOf(A.Rule().MatchingAny(Clock));

        set.Errors.ShouldBeEmpty();
        set.Rules.ShouldHaveSingleItem().Patterns.Length.ShouldBe(4);
    }

    [Fact]
    public void Given_a_list_whose_patterns_all_bind_the_replace_placeholders_When_compiled_Then_it_has_no_errors()
    {
        CompiledRuleSet set = SetOf(A.Rule()
            .MatchingAny("string.IsNullOrWhiteSpace($value:string$)", "string.IsNullOrEmpty($value:string$)")
            .ReplacingWith("$value$.IsBlank()")
            .WithMessage("Use $value$.IsBlank()"));

        set.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_list_match_rule_When_rendered_and_parsed_Then_every_pattern_round_trips()
    {
        Rule rule = new() { Id = "SR0001", Title = "Clock" };
        foreach (string pattern in Clock)
        {
            rule.Matches.Add(pattern);
        }

        Rule parsed = RuleParser.Parse(Path, RuleFileWriter.Render(rule)).Rule.ShouldNotBeNull();

        parsed.Matches.ShouldBe(Clock);
    }

    [Fact]
    public void Given_a_list_match_rule_with_examples_When_run_Then_the_bad_example_gives_exactly_one_finding()
    {
        RuleFile file = A.Rule().MatchingAny(Clock).WithExamples(bad: "System.DateTimeOffset stamp = System.DateTimeOffset.UtcNow;", good: "System.DateTimeOffset stamp = default;").ToRuleFile();
        Rule rule = RuleParser.Parse(file.Path, file.Text).Rule!;

        RuleExampleResult result = RuleExampleRunner.Run(rule, TestReferences.Framework, [], TestContext.Current.CancellationToken);

        result.Failures.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_single_match_When_compiled_Then_Pattern_is_its_only_pattern()
    {
        CompiledRuleSet set = SetOf(A.Rule());

        CompiledRule compiled = set.Rules.ShouldHaveSingleItem();
        compiled.Patterns.ShouldBe([compiled.Pattern!]);
        compiled.Pattern!.Kind.ShouldBe(PatternRootKind.MemberAccess);
    }
}
