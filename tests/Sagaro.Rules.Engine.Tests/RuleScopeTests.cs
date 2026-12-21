using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine.Tests;

public sealed class RuleScopeTests
{
    private const string UsesNow = "public class C { public System.DateTime M() => System.DateTime.Now; }";

    /// <summary>The rule's diagnostics in a project with one match in Code.cs and one in Generated\Api.cs.</summary>
    private static Task<ImmutableArray<Diagnostic>> DiagnoseTwoFilesAsync(RuleBuilder rule) => new TestHost()
        .WithRule(rule)
        .WithSource("Code.cs", UsesNow)
        .WithSource(@"Generated\Api.cs", UsesNow.Replace("class C", "class G", StringComparison.Ordinal))
        .DiagnosticsAsync(new SagaroRulesAnalyzer());

    [Fact]
    public async Task Given_a_project_rule_excluding_generated_code_When_both_files_match_Then_only_the_included_file_is_reported()
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseTwoFilesAsync(A.Rule().InProject().Excluding("Generated/**"));

        diagnostics.ShouldHaveSingleItem().Location.SourceTree!.FilePath.ShouldEndWith("Code.cs");
    }

    [Theory]
    [InlineData("tests/**", 0)]
    [InlineData("src/Test/**", 2)]
    public async Task Given_a_repo_rule_including_a_folder_When_both_files_match_Then_they_are_reported_only_if_inside_it(string include, int reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseTwoFilesAsync(A.Rule().InRepo().Including(include));

        diagnostics.Length.ShouldBe(reported);
    }

    [Theory]
    [InlineData("Contoso.Domain*", 0)]
    [InlineData("Te?t", 2)]
    public async Task Given_a_rule_for_named_projects_When_both_files_match_Then_they_are_reported_only_if_the_project_is_named(string project, int reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await DiagnoseTwoFilesAsync(A.Rule().InProjects(project));

        diagnostics.Length.ShouldBe(reported);
    }
}
