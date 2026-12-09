using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class RuleScopeTests
{
    private const string UsesNow = "public class C { public System.DateTime M() => System.DateTime.Now; }";

    private static TestHost HostWith(RuleBuilder rule) => new TestHost()
        .WithRule(rule)
        .WithSource("Code.cs", UsesNow)
        .WithSource(@"Generated\Api.cs", UsesNow.Replace("class C", "class G", StringComparison.Ordinal));

    [Fact]
    public async Task Given_a_project_rule_excluding_generated_code_When_both_files_match_Then_only_the_included_file_is_reported()
    {
        TestHost host = HostWith(A.Rule().InProject().Excluding("Generated/**"));

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldHaveSingleItem().Location.SourceTree!.FilePath.ShouldEndWith("Code.cs");
    }

    [Fact]
    public async Task Given_a_repo_rule_including_only_another_folder_When_code_matches_Then_nothing_is_reported()
    {
        TestHost host = HostWith(A.Rule().InRepo().Including("tests/**"));

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_repo_rule_including_the_project_folder_When_code_matches_Then_both_files_are_reported()
    {
        TestHost host = HostWith(A.Rule().InRepo().Including("src/Test/**"));

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Length.ShouldBe(2);
    }

    [Fact]
    public async Task Given_a_rule_for_other_projects_When_code_matches_Then_nothing_is_reported()
    {
        TestHost host = HostWith(A.Rule().InProjects("Contoso.Domain*"));

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_rule_for_this_project_When_code_matches_Then_it_is_reported()
    {
        TestHost host = HostWith(A.Rule().InProjects("Te?t"));

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new SagaroRulesAnalyzer());

        diagnostics.Length.ShouldBe(2);
    }
}
