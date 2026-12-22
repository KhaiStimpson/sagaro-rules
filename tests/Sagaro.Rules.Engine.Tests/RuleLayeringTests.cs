using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class RuleLayeringTests
{
    private const string UsesNow = "public class C { public System.DateTime M() => System.DateTime.Now; }";

    [Fact]
    public async Task Given_a_repo_rule_and_a_project_rule_with_the_same_id_When_code_matches_Then_only_the_project_rule_is_reported()
    {
        TestHost host = new TestHost()
            .WithRule(A.Rule().WithId("SR0002").WithTitle("No DateTime.Now").WithSeverity("warning").Matching("System.DateTime.Now").InRepo())
            .WithRule(A.Rule().WithId("SR0002").WithTitle("No DateTime.Now (stricter here)").WithSeverity("error").Matching("System.DateTime.Now").InProject())
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("stricter here");
    }

    [Fact]
    public async Task Given_a_rule_with_an_id_beyond_SR0999_When_code_matches_Then_it_is_reported_with_that_id()
    {
        RuleBuilder rule = A.Rule().WithId("SR4999").Matching("System.DateTime.Now");

        Diagnostic diagnostic = (await TestHost.DiagnoseAsync(rule, UsesNow)).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR4999");
    }

    [Theory]
    [InlineData("SR5000")]
    [InlineData("SR8999")]
    public async Task Given_a_pack_rule_When_code_matches_Then_the_message_names_the_pack_and_the_fix_is_offered(string id)
    {
        TestHost host = new TestHost()
            .WithStoreRule(A.Rule().WithId(id).WithMessage("Use UtcNow").Matching("System.DateTime.Now").ReplacingWith("System.DateTime.UtcNow").InPack())
            .WithSource("Code.cs", UsesNow);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe(id);
        diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldBe($"Use UtcNow ({id}, pack Contoso.Rules: {id}-rule.yaml)");
        (await host.FixTitlesAsync("Code.cs")).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Given_an_off_by_default_pack_rule_the_repo_switches_on_When_code_matches_Then_the_packs_rule_is_reported()
    {
        TestHost host = new TestHost()
            .WithStoreRule(A.Rule().WithId("SR5002").Disabled().Matching("System.DateTime.Now").InPack())
            .WithSource("Code.cs", UsesNow);
        (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldBeEmpty();

        host.WithRule(A.Rule().WithId("SR5002").SwitchingOn().InRepo());

        (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem().GetMessage(System.Globalization.CultureInfo.InvariantCulture).ShouldContain("pack Contoso.Rules");
    }
}
