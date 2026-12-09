using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Core.Tests;

public sealed class CompiledRuleSetTests
{
    private static CompiledRuleSet SetOf(params RuleBuilder[] rules) => CompiledRuleSet.Create(rules.Select(r => r.ToRuleFile()));

    [Fact]
    public void Given_valid_rules_When_compiled_Then_each_is_in_the_set_with_its_pattern()
    {
        CompiledRuleSet set = SetOf(A.Rule().WithId("SR0001"), A.Rule().WithId("SR0002").Matching("new System.Net.Http.HttpClient()"));

        set.Errors.ShouldBeEmpty();
        set.Rules.Select(r => r.Pattern!.Kind).ShouldBe([PatternRootKind.MemberAccess, PatternRootKind.ObjectCreation]);
    }

    [Fact]
    public void Given_a_match_that_is_not_valid_csharp_When_compiled_Then_the_error_has_the_parser_message_and_column()
    {
        CompiledRuleSet set = SetOf(A.Rule().Matching("string.IsNullOrWhiteSpace($value:string$"));

        set.Rules.ShouldBeEmpty();
        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'match' isn't valid C#: ) expected (column 41).");
    }

    [Fact]
    public void Given_a_match_that_is_not_valid_csharp_When_compiled_Then_the_error_points_at_the_match_line()
    {
        CompiledRuleSet set = SetOf(A.Rule().WithTitle("Broken").Matching("System.DateTime.Now +"));

        set.Errors.ShouldHaveSingleItem().Line.ShouldBe(3);
    }

    [Fact]
    public void Given_a_statement_match_When_compiled_Then_it_says_statement_patterns_are_not_supported_yet()
    {
        CompiledRuleSet set = SetOf(A.Rule().Matching("if ($x$ == null) throw new System.ArgumentNullException();"));

        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'match' is a statement pattern, which this version of Sagaro Rules can't run yet.");
    }

    [Fact]
    public void Given_an_attribute_match_When_compiled_Then_it_says_attribute_patterns_are_not_supported_yet()
    {
        CompiledRuleSet set = SetOf(A.Rule().Matching("[System.Obsolete]"));

        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'match' is an attribute pattern");
    }

    [Fact]
    public void Given_a_match_with_an_unsupported_root_When_compiled_Then_it_names_the_kind_and_what_is_supported()
    {
        CompiledRuleSet set = SetOf(A.Rule().Matching("$a$ + $b$"));

        set.Errors.ShouldHaveSingleItem().Message.ShouldBe(
            "'match' is a AddExpression ($a$ + $b$), which Sagaro Rules can't match yet. Start the pattern with a method call, member access, 'new' expression or name, e.g. System.DateTime.Now.");
    }

    [Fact]
    public void Given_a_replace_that_uses_an_unbound_placeholder_When_compiled_Then_it_names_the_placeholder_and_the_bound_ones()
    {
        CompiledRuleSet set = SetOf(A.Rule().Matching("string.IsNullOrWhiteSpace($value:string$)").ReplacingWith("$text$.IsBlank()"));

        set.Rules.ShouldBeEmpty();
        set.Errors.ShouldHaveSingleItem().Message.ShouldBe(
            "'replace' uses $text$, but 'match' doesn't bind it, so there's nothing to fill it with ('match' binds $value$). Use a placeholder from 'match', or add $text$ to 'match'.");
    }

    [Fact]
    public void Given_a_message_that_uses_an_unbound_placeholder_When_compiled_Then_it_is_an_error()
    {
        CompiledRuleSet set = SetOf(A.Rule().WithMessage("Don't call $what$"));

        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'message' uses $what$, but 'match' doesn't bind it, so there's nothing to fill it with ('match' has no placeholders).");
    }

    [Fact]
    public void Given_a_replace_that_is_not_valid_csharp_When_compiled_Then_the_error_has_the_parser_message_and_column()
    {
        CompiledRuleSet set = SetOf(A.Rule().Matching("string.IsNullOrWhiteSpace($value:string$)").ReplacingWith("$value$.IsBlank("));

        set.Errors.ShouldHaveSingleItem().Message.ShouldStartWith("'replace' isn't valid C#: ) expected (column 17).");
    }

    [Fact]
    public void Given_a_require_rule_When_compiled_Then_it_is_in_the_set_without_a_pattern()
    {
        CompiledRuleSet set = SetOf(A.Rule().Requiring("class", "System.SerializableAttribute"));

        set.Errors.ShouldBeEmpty();
        set.Rules.ShouldHaveSingleItem().Pattern.ShouldBeNull();
    }
}
