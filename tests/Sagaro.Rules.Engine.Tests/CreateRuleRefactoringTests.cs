namespace Sagaro.Rules.Engine.Tests;

public sealed class CreateRuleRefactoringTests
{
    private const string Code = """
        using System;
        public class OrderService
        {
            [Obsolete("old")]
            public void Save(object order)
            {
                if (order == null) throw new ArgumentNullException(nameof(order));
            }
        }
        """;

    [Fact]
    public async Task Given_a_selected_statement_When_refactorings_are_computed_Then_a_warn_rule_is_offered_for_it()
    {
        TestHost host = new TestHost().WithSource("Code.cs", Code);

        IReadOnlyList<string> titles = await host.RefactoringTitlesAsync("Code.cs", "if (order == null) throw new ArgumentNullException(nameof(order));");

        titles.ShouldContain("Sagaro Rules: warn on every if (order == null) throw new ArgumentNullException(nameof(order)); (repo rule)");
    }

    [Fact]
    public async Task Given_a_caret_in_an_attribute_When_refactorings_are_computed_Then_a_warn_rule_is_offered_for_the_attribute()
    {
        TestHost host = new TestHost().WithSource("Code.cs", Code);

        IReadOnlyList<string> titles = await host.RefactoringTitlesAsync("Code.cs", "Obsolete");

        titles.ShouldBe(["Sagaro Rules: warn on every [Obsolete] (repo rule)", "Sagaro Rules: warn on every [Obsolete] (project rule)"]);
    }

    [Fact]
    public async Task Given_a_selected_class_declaration_When_refactorings_are_computed_Then_nothing_is_offered()
    {
        TestHost host = new TestHost().WithSource("Code.cs", Code);

        IReadOnlyList<string> titles = await host.RefactoringTitlesAsync("Code.cs", "public class OrderService");

        titles.ShouldBeEmpty();
    }
}
