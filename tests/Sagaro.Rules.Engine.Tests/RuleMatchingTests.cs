using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class RuleMatchingTests
{
    private const string EverySpelling = """
        using System;
        using static System.String;
        using Str = System.String;
        public class C
        {
            public void M(string a, string? b)
            {
                _ = string.IsNullOrWhiteSpace(a);
                _ = String.IsNullOrWhiteSpace(b);
                _ = System.String.IsNullOrWhiteSpace(a);
                _ = IsNullOrWhiteSpace(a);
                _ = Str.IsNullOrWhiteSpace(a);
            }
        }
        """;

    private static RuleBuilder IsBlankRule() => A.Rule()
        .WithId("SR0001")
        .WithMessage("Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace")
        .Matching("string.IsNullOrWhiteSpace($value:string$)")
        .ReplacingWith("$value$.IsBlank()")
        .WithUsing(Snippets.IsBlankNamespace);

    [Fact]
    public async Task Given_a_rule_for_a_static_method_When_code_calls_it_through_every_spelling_Then_each_call_is_reported()
    {
        TestHost host = new TestHost()
            .WithRule(IsBlankRule())
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", EverySpelling);

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Count(d => d.Id == "SR0001" && d.Location.SourceTree!.FilePath.EndsWith("Code.cs", StringComparison.Ordinal)).ShouldBe(5);
    }

    [Fact]
    public async Task Given_a_rule_whose_replacement_is_a_wrapper_When_the_wrapper_calls_the_api_Then_the_wrapper_is_not_reported()
    {
        TestHost host = new TestHost()
            .WithRule(IsBlankRule())
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", EverySpelling);

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldNotContain(d => d.Location.SourceTree!.FilePath.EndsWith("Ext.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_rule_with_a_lookalike_method_in_scope_When_code_calls_the_lookalike_Then_it_is_not_reported()
    {
        TestHost host = new TestHost()
            .WithRule(IsBlankRule())
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", """
                public class C
                {
                    public bool M(string a) => Fake.IsNullOrWhiteSpace(a) || string.IsNullOrEmpty(a);
                }
                static class Fake { public static bool IsNullOrWhiteSpace(string s) => false; }
                """);

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_rule_message_with_a_placeholder_When_a_call_matches_Then_the_message_shows_the_bound_code()
    {
        TestHost host = new TestHost()
            .WithRule(IsBlankRule())
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", "public class C { public bool M(string a) => string.IsNullOrWhiteSpace(a); }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldStartWith("Use a.IsBlank() instead of string.IsNullOrWhiteSpace (SR0001, SR0001-rule.yaml)");
    }

    [Fact]
    public async Task Given_ban_rules_for_a_constructor_and_a_property_When_code_uses_them_Then_both_are_reported_in_source_order()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0003").WithSeverity("error").Matching("new System.Net.Http.HttpClient()"))
            .WithRule(A.Rule().WithId("SR0002").Matching("System.DateTime.Now"))
            .WithSource("Code.cs", """
                using System.Net.Http;
                using static System.DateTime;
                public class C
                {
                    public object M() => new HttpClient();
                    public object N() => Now;
                    public object O() => System.DateTime.UtcNow;
                }
                """);

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Select(d => d.Id).ShouldBe(["SR0003", "SR0002"]);
    }
}
