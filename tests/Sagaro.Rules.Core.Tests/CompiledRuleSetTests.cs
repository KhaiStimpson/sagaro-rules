using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class CompiledRuleSetTests
{
    private static CompiledRuleSet SetOf(params RuleBuilder[] rules) => CompiledRuleSet.Create(rules.Select(r => r.ToRuleFile()));

    [Fact]
    public void Given_valid_rules_When_compiled_Then_each_is_in_the_set_with_its_pattern()
    {
        CompiledRuleSet set = SetOf(
            A.Rule().WithId("SR0001"),
            A.Rule().WithId("SR0002").Matching("new System.Net.Http.HttpClient()"),
            A.Rule().WithId("SR0003").Matching("if ($x$ == null) throw new System.ArgumentNullException();"),
            A.Rule().WithId("SR0004").Matching("[System.Obsolete]"));

        set.Errors.ShouldBeEmpty();
        set.Rules.Select(r => r.Pattern!.Kind).ShouldBe([PatternRootKind.MemberAccess, PatternRootKind.ObjectCreation, PatternRootKind.Statement, PatternRootKind.Attribute]);
    }

    [Theory]
    [InlineData("match: string.IsNullOrWhiteSpace($value:string$", 2, "'match' isn't valid C#: ) expected (column 41). Write it as code you could paste into a method, with $name$ placeholders, e.g. string.IsNullOrWhiteSpace($value:string$).")]
    [InlineData("title: Broken\nmatch: System.DateTime.Now +", 3, "'match' isn't valid C#: Expected expression (column 22). Write it as code you could paste into a method, with $name$ placeholders, e.g. string.IsNullOrWhiteSpace($value:string$).")]
    [InlineData("match: $a$ + $b$", 2, "'match' ($a$ + $b$) is only placeholders and an operator, so it would match every AddExpression. Give it a fixed part: a method call, member access, 'new' expression, name or literal, e.g. $source$.Count() > 0.")]
    [InlineData("match: $t$.Wait();\nreplace: $t$.GetAwaiter().GetResult()", 3, "'replace' must be one statement, like 'match' (end it with ';'), e.g. System.ArgumentNullException.ThrowIfNull($x$);")]
    [InlineData("match: string.IsNullOrWhiteSpace($value:string$)\nreplace: $value$.IsBlank(", 3, "'replace' isn't valid C#: ) expected (column 17). Write the code that replaces each match, using the placeholders from 'match', e.g. $value$.IsBlank().")]
    [InlineData("match: string.IsNullOrWhiteSpace($value:string$)\nreplace: $text$.IsBlank()", 3, "'replace' uses $text$, but 'match' doesn't bind it, so there's nothing to fill it with ('match' binds $value$). Use a placeholder from 'match', or add $text$ to 'match'.")]
    [InlineData("match: System.DateTime.Now\nmessage: Don't call $what$", 3, "'message' uses $what$, but 'match' doesn't bind it, so there's nothing to fill it with ('match' has no placeholders). Use a placeholder from 'match', or add $what$ to 'match'.")]
    public void Given_a_rule_that_cannot_compile_When_compiled_Then_the_error_says_why_and_points_at_the_line(string yaml, int line, string message)
    {
        CompiledRuleSet set = CompiledRuleSet.Create([new RuleFile(TestPaths.RepoRules + "SR0001-rule.yaml", $"id: SR0001\n{yaml}\n")]);

        set.Rules.ShouldBeEmpty();
        RuleLoadError error = set.Errors.ShouldHaveSingleItem();
        error.Message.ShouldBe(message);
        error.Line.ShouldBe(line);
    }

    [Fact]
    public void Given_a_require_rule_When_compiled_Then_it_is_in_the_set_without_a_pattern()
    {
        CompiledRuleSet set = SetOf(A.Rule().Requiring("class", "System.SerializableAttribute"));

        set.Errors.ShouldBeEmpty();
        set.Rules.ShouldHaveSingleItem().Pattern.ShouldBeNull();
    }
}
