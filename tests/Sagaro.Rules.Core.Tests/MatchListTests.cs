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

    [Fact]
    public void Given_a_flow_list_match_When_parsed_Then_every_pattern_is_read_in_order()
    {
        RuleParseResult result = RuleParser.Parse(Path, "id: SR0001\nmatch: [System.DateTime.Now, System.DateTime.UtcNow, System.DateTimeOffset.Now, System.DateTimeOffset.UtcNow]\n");

        result.Errors.ShouldBeEmpty();
        result.Rule.ShouldNotBeNull().Matches.ShouldBe(Clock);
    }

    [Fact]
    public void Given_a_block_list_match_When_parsed_Then_Match_is_the_first_pattern()
    {
        RuleFile file = A.Rule().MatchingAny(Clock).ToRuleFile();

        Rule rule = RuleParser.Parse(file.Path, file.Text).Rule.ShouldNotBeNull();

        rule.Match.ShouldBe("System.DateTime.Now");
    }

    [Fact]
    public void Given_an_empty_match_list_When_parsed_Then_it_is_an_error()
    {
        RuleParseResult result = RuleParser.Parse(Path, "id: SR0001\nmatch: []\n");

        result.HasFatalErrors.ShouldBeTrue();
    }

    [Fact]
    public void Given_a_list_match_When_compiled_Then_the_rule_has_one_pattern_per_item()
    {
        CompiledRuleSet set = SetOf(A.Rule().MatchingAny(Clock));

        set.Errors.ShouldBeEmpty();
        set.Rules.ShouldHaveSingleItem().Patterns.Length.ShouldBe(4);
    }

    [Fact]
    public void Given_a_list_with_an_invalid_pattern_When_compiled_Then_the_error_names_the_pattern_by_number()
    {
        CompiledRuleSet set = SetOf(A.Rule().MatchingAny("System.DateTime.Now", "System.DateTime.UtcNow +"));

        set.Rules.ShouldBeEmpty();
        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("Pattern 2 of 'match' (System.DateTime.UtcNow +): 'match' isn't valid C#");
    }

    [Fact]
    public void Given_a_list_with_a_replace_When_a_pattern_does_not_bind_its_placeholder_Then_the_error_names_that_pattern()
    {
        CompiledRuleSet set = SetOf(A.Rule()
            .MatchingAny("string.IsNullOrWhiteSpace($value:string$)", "string.IsNullOrEmpty($text:string$)")
            .ReplacingWith("$value$.IsBlank()"));

        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'replace' uses $value$, but pattern 2 of 'match' (string.IsNullOrEmpty($text:string$)) doesn't bind it");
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
