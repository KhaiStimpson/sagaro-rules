using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class InvalidRuleTests
{
    [Fact]
    public async Task Given_a_rule_whose_match_is_a_statement_When_the_analyzer_runs_Then_it_reports_an_invalid_rule()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0004").Matching("if (x) { }"))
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
}
