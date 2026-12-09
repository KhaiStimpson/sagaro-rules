using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class RuleLayeringTests
{
    [Fact]
    public async Task Given_a_repo_rule_and_a_project_rule_with_the_same_id_When_code_matches_Then_only_the_project_rule_is_reported()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithTitle("No DateTime.Now").WithSeverity("warning").Matching("System.DateTime.Now").InRepo())
            .WithRule(A.Rule().WithId("SR0002").WithTitle("No DateTime.Now (stricter here)").WithSeverity("error").Matching("System.DateTime.Now").InProject())
            .WithSource("Code.cs", "public class C { public System.DateTime M() => System.DateTime.Now; }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("stricter here");
    }

    [Fact]
    public async Task Given_a_rule_with_an_id_beyond_SR0999_When_code_matches_Then_it_is_reported_with_that_id()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR4999").Matching("System.DateTime.Now"))
            .WithSource("Code.cs", "public class C { public System.DateTime M() => System.DateTime.Now; }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR4999");
    }
}
