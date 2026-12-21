using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Tests;

public sealed class CompiledScopeTests
{
    private static CompiledScope ScopeOf(string rulesFolder, string scope) =>
        CompiledScope.Create(RuleParser.Parse(rulesFolder + "SR0001-rule.yaml", $"id: SR0001\nmatch: System.DateTime.Now\nscope:\n  {scope}\n").Rule!);

    [Theory]
    [InlineData(TestPaths.RepoRules, "include: [\"src/**\"]", TestPaths.ProjectDirectory + "Code.cs", true)]
    [InlineData(TestPaths.ProjectRules, "include: [\"src/**\"]", TestPaths.ProjectDirectory + "Code.cs", false)]
    [InlineData(TestPaths.ProjectRules, "include: [\"**\"]", @"C:\elsewhere\Code.cs", false)]
    [InlineData(TestPaths.ProjectRules, "exclude: [\"**/Generated/**\"]", TestPaths.ProjectDirectory + @"Generated\Api.cs", false)]
    [InlineData(".sagaro/rules/", "include: [\"src/**\"]", "src/App/Code.cs", true)]
    [InlineData(".sagaro/rules/", "include: [\"src/**\"]", "tests/App/Code.cs", false)]
    public void Given_file_globs_When_a_file_is_tested_Then_they_are_relative_to_the_folder_that_holds_the_rules(string rulesFolder, string scope, string file, bool applies)
    {
        ScopeOf(rulesFolder, scope).AppliesToFile(file).ShouldBe(applies);
    }

    [Theory]
    [InlineData("Contoso.Domain.Orders", true)]
    [InlineData("Contoso.Web", false)]
    public void Given_project_globs_When_an_assembly_is_tested_Then_only_matching_names_apply(string assembly, bool applies)
    {
        ScopeOf(TestPaths.RepoRules, "projects: [\"Contoso.Domain*\"]").AppliesToProject(assembly).ShouldBe(applies);
    }
}
