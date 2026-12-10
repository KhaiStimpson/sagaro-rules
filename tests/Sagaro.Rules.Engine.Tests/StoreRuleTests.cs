using System.Globalization;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Engine.Tests;

/// <summary>Store rules reach the analyzer as AdditionalFiles with SagaroLayer metadata (docs/store.md).</summary>
public sealed class StoreRuleTests
{
    private const string Code = "public class C { public System.DateTime M() => System.DateTime.Now; }";

    [Fact]
    public async Task Given_a_store_rule_with_layer_metadata_When_code_matches_Then_the_message_names_the_store_file()
    {
        TestHost host = new TestHost()
            .WithStoreRule(A.Rule().WithId("SR4001").WithMessage("Use IClock").Matching("System.DateTime.Now").InStore(RuleLayer.UserRepo).NamedFile("SR4001-no-now.yaml"))
            .WithSource("Code.cs", Code);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR4001");
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe("Use IClock (SR4001, user store: repos/github.com/owner/repo/rules/SR4001-no-now.yaml)");
    }

    [Fact]
    public async Task Given_a_repo_rule_and_a_store_rule_with_one_id_When_code_matches_Then_the_repo_rule_wins_even_though_the_store_file_is_deeper()
    {
        TestHost host = new TestHost()
            .WithStoreRule(A.Rule().WithId("SR4001").WithSeverity("error").Matching("System.DateTime.Now").InStore(RuleLayer.UserProject))
            .WithRule(A.Rule().WithId("SR4001").WithSeverity("info").Matching("System.DateTime.Now").InRepo())
            .WithSource("Code.cs", Code);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Info);
    }

    [Fact]
    public async Task Given_a_store_baseline_for_a_store_rule_When_the_violation_is_baselined_Then_it_is_hidden()
    {
        TestHost host = new TestHost()
            .WithStoreRule(A.Rule().WithId("SR4001").Matching("System.DateTime.Now").InStore(RuleLayer.UserRepo))
            .WithSource("Code.cs", Code);
        Diagnostic first = (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem();
        first.Severity.ShouldBe(DiagnosticSeverity.Warning);

        BaselineBuilder baseline = A.Baseline().ForRule("SR4001").WithViolation("src/Test/Code.cs", "C.M", "System . DateTime . Now");
        host.WithStoreFile(TestPaths.StoreRoot + @"repos\github.com\owner\repo\baseline\SR4001.json", baseline.ToJson(), "baseline", layer: null, TestPaths.RepoRoot);

        (await host.DiagnosticsAsync(new SagaroRulesAnalyzer())).ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Hidden);
    }
}
