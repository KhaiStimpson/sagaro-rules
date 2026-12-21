namespace Sagaro.Rules.Engine.Tests;

public sealed class ReplaceCodeFixTests
{
    private static TestHost HostWith(string code) => new TestHost()
        .WithRule(A.Rule()
            .WithId("SR0001")
            .Matching("string.IsNullOrWhiteSpace($value:string$)")
            .ReplacingWith("$value$.IsBlank()")
            .WithUsing(Snippets.IsBlankNamespace))
        .WithSource("Ext.cs", Snippets.IsBlankExtension)
        .WithSource("Code.cs", code);

    [Fact]
    public async Task Given_a_replace_rule_with_a_using_When_each_fix_is_applied_Then_complex_arguments_are_parenthesised_and_the_using_is_added_once()
    {
        TestHost host = HostWith("""
            public class C
            {
                public bool M(string a, string? b, string? c) =>
                    string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b ?? c);
            }
            """);

        string fixedCode = await host.FixEachAsync("Code.cs");

        fixedCode.ShouldContain("a.IsBlank() || (b ?? c).IsBlank()");
        fixedCode.Split("using Contoso.Extensions;").Length.ShouldBe(2);
    }

    [Fact]
    public async Task Given_three_matches_that_need_the_same_using_When_fix_all_runs_Then_all_are_rewritten_in_one_pass_and_the_using_is_added_once()
    {
        TestHost host = HostWith("""
            namespace App;
            public class C
            {
                public bool A(string a) => string.IsNullOrWhiteSpace(a);
                public bool B(string? b) => System.String.IsNullOrWhiteSpace(b);
                public bool D(string? t) => string.IsNullOrWhiteSpace(t?.Trim() ?? "");
            }
            """);

        string fixedCode = await host.FixAllInDocumentAsync("Code.cs", "SR0001");

        fixedCode.ShouldNotContain("IsNullOrWhiteSpace");
        fixedCode.ShouldContain("(t?.Trim() ?? \"\").IsBlank()");
        fixedCode.Split("using Contoso.Extensions;").Length.ShouldBe(2);
    }
}
