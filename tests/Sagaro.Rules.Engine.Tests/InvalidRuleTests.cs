using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class InvalidRuleTests
{
    [Fact]
    public async Task Given_a_rule_whose_match_is_several_statements_When_the_analyzer_runs_Then_it_reports_an_invalid_rule()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0004").Matching("System.Console.WriteLine(1); System.Console.WriteLine(2);"))
            .WithSource("Code.cs", "public class C { }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR9999");
    }

    [Fact]
    public async Task Given_a_rule_with_an_id_outside_the_pool_When_the_analyzer_runs_Then_it_reports_an_invalid_rule()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR5000").Matching("System.DateTime.Now"))
            .WithSource("Code.cs", "public class C { public System.DateTime M() => System.DateTime.Now; }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR9999");
    }

    [Fact]
    public async Task Given_a_rule_with_a_bad_match_When_the_analyzer_runs_Then_the_invalid_rule_points_at_the_match_line_of_the_rule_file()
    {
        RuleBuilder rule = A.Rule().WithId("SR0004").WithTitle("Broken").Matching("System.DateTime.Now +");
        TestHost host = new TestHost()
            .WithRule(rule)
            .WithSource("Code.cs", "public class C { }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
        span.Path.ShouldBe(rule.Path);
        span.StartLinePosition.Line.ShouldBe(2);
    }

    [Fact]
    public async Task Given_a_rule_with_a_bad_match_When_the_analyzer_runs_Then_the_message_names_the_file_first()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0004").Matching("System.DateTime.Now +"))
            .WithSource("Code.cs", "public class C { }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldStartWith("SR0004-rule.yaml: 'match' isn't valid C#:");
    }

    [Fact]
    public async Task Given_a_rule_with_an_unknown_key_When_code_matches_Then_the_key_is_reported_and_the_rule_still_runs()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithLine("colour: red"))
            .WithSource("Code.cs", "public class C { public System.DateTime M() => System.DateTime.Now; }");

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Select(d => d.Id).ShouldBe(["SR0002", "SR9999"], ignoreOrder: true);
    }
}
