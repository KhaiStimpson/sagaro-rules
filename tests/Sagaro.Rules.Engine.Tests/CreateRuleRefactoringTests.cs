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

    [Theory]
    [InlineData("if (order == null) throw new ArgumentNullException(nameof(order));",
        "Sagaro Rules: warn on every if (order == null) throw new ArgumentNullException(nameof(order)); (repo rule)",
        "Sagaro Rules: warn on every if (order == null) throw new ArgumentNullException(nameof(order)); (project rule)")]
    [InlineData("Obsolete", "Sagaro Rules: warn on every [Obsolete] (repo rule)", "Sagaro Rules: warn on every [Obsolete] (project rule)")]
    [InlineData("public class OrderService")]
    public async Task Given_a_selection_When_refactorings_are_computed_Then_warn_rules_are_offered_for_a_statement_or_attribute_only(string selection, params string[] expected)
    {
        TestHost host = new TestHost().WithSource("Code.cs", Code);

        IReadOnlyList<string> titles = await host.RefactoringTitlesAsync("Code.cs", selection);

        titles.ShouldBe(expected);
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
