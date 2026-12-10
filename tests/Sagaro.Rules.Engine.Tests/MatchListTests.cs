using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class MatchListTests
{
    private const string ClockCode = """
        using System;
        public class C
        {
            public object A() => DateTime.Now;
            public object B() => DateTime.UtcNow;
            public object D() => DateTimeOffset.Now;
            public object E() => DateTimeOffset.UtcNow;
            public object F() => DateTime.Today;
        }
        """;

    [Fact]
    public async Task Given_a_rule_with_a_list_of_patterns_When_code_matches_each_Then_each_is_reported_under_the_one_id()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0001").MatchingAny("System.DateTime.Now", "System.DateTime.UtcNow", "System.DateTimeOffset.Now", "System.DateTimeOffset.UtcNow"))
            .WithSource("Code.cs", ClockCode);

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Select(d => d.Id).ShouldBe(["SR0001", "SR0001", "SR0001", "SR0001"]);
    }

    [Fact]
    public async Task Given_two_patterns_that_match_the_same_code_When_analyzed_Then_it_is_reported_once()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").MatchingAny("System.DateTime.Now", "$type$.Now"))
            .WithSource("Code.cs", "public class C { public object A() => System.DateTime.Now; }");

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Count(d => d.Id == "SR0002").ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_replace_rule_with_a_list_When_fixed_Then_each_pattern_gets_the_replacement()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0001")
                .MatchingAny("string.IsNullOrWhiteSpace($value:string$)", "string.IsNullOrEmpty($value:string$)")
                .ReplacingWith("$value$.IsBlank()")
                .WithUsing(Snippets.IsBlankNamespace))
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", "public class C { public bool M(string a, string b) => string.IsNullOrWhiteSpace(a) || string.IsNullOrEmpty(b); }");

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Where(d => d.Id == "SR0001").Select(d => d.Properties["SagaroRules.Replacement"]).ShouldBe(["a.IsBlank()", "b.IsBlank()"]);
    }
}
