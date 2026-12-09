using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class CompiledRuleSetCacheTests
{
    // Unique paths per test so other tests sharing the static cache can't interfere.
    private static RuleFile File(string folder, string match) =>
        A.Rule().InFolder($@"C:\cache-tests\{folder}\.sagaro\rules\").Matching(match).ToRuleFile();

    [Fact]
    public void Given_the_same_rule_texts_twice_When_getting_the_rule_set_Then_the_compiled_set_is_reused()
    {
        CompiledRuleSet first = CompiledRuleSetCache.GetOrCreate([File("same", "System.DateTime.Now")]);

        CompiledRuleSet second = CompiledRuleSetCache.GetOrCreate([File("same", "System.DateTime.Now")]);

        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void Given_a_changed_rule_text_When_getting_the_rule_set_Then_a_new_set_is_compiled()
    {
        CompiledRuleSet before = CompiledRuleSetCache.GetOrCreate([File("changed", "System.DateTime.Now")]);

        CompiledRuleSet after = CompiledRuleSetCache.GetOrCreate([File("changed", "System.DateTime.UtcNow")]);

        after.ShouldNotBeSameAs(before);
        after.Rules.ShouldHaveSingleItem().Rule.Match.ShouldBe("System.DateTime.UtcNow");
    }

    [Fact]
    public void Given_the_same_files_in_another_order_When_getting_the_rule_set_Then_the_compiled_set_is_reused()
    {
        RuleFile a = File("order-a", "System.DateTime.Now");
        RuleFile b = File("order-b", "System.DateTime.UtcNow");
        CompiledRuleSet first = CompiledRuleSetCache.GetOrCreate([a, b]);

        CompiledRuleSet second = CompiledRuleSetCache.GetOrCreate([b, a]);

        second.ShouldBeSameAs(first);
    }
}
