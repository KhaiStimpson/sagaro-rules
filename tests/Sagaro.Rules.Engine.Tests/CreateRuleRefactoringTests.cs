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

    [Fact]
    public async Task Given_a_call_with_a_wrapper_When_the_replace_rule_is_created_Then_the_rule_file_uses_the_wrapper()
    {
        TestHost host = new TestHost().WithSource("Code.cs", """
            namespace Shop
            {
                public static class StringExtensions
                {
                    public static bool IsBlank(this string value) => string.IsNullOrWhiteSpace(value);
                }
            }
            public class Orders
            {
                public bool Check(string name) => string.IsNullOrWhiteSpace(name);
            }
            """);

        (string path, string text) = await host.CreateRuleAsync("Code.cs", "string.IsNullOrWhiteSpace(name)", "Sagaro Rules: replace with value.IsBlank() everywhere (repo rule)");

        Path.GetFileName(path).ShouldBe("SR0001-use-isblank-instead-of-string-isnullorwh.yaml");
        text.ReplaceLineEndings("\n").ShouldBe("""
            # yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json
            # Created by Sagaro Rules from Code.cs: string.IsNullOrWhiteSpace(name)
            id: SR0001
            title: "Use IsBlank() instead of string.IsNullOrWhiteSpace"
            severity: warning            # error | warning | info | hidden
            message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
            match: "string.IsNullOrWhiteSpace($value:string$)"
            replace: "$value$.IsBlank()"
            usings:
              - Shop

            """);
    }
}
