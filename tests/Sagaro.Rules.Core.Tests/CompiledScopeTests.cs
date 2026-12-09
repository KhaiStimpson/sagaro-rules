using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Tests;

public sealed class CompiledScopeTests
{
    private static CompiledScope ScopeOf(RuleBuilder builder)
    {
        RuleFile file = builder.ToRuleFile();
        return CompiledScope.Create(RuleParser.Parse(file.Path, file.Text).Rule!);
    }

    [Fact]
    public void Given_a_repo_rule_including_src_When_a_file_under_repo_src_is_tested_Then_it_applies()
    {
        CompiledScope scope = ScopeOf(A.Rule().InRepo().Including("src/**"));

        scope.AppliesToFile(TestPaths.ProjectDirectory + "Code.cs").ShouldBeTrue();
    }

    [Fact]
    public void Given_a_project_rule_including_src_When_a_file_at_the_project_root_is_tested_Then_it_does_not_apply()
    {
        CompiledScope scope = ScopeOf(A.Rule().InProject().Including("src/**"));

        scope.AppliesToFile(TestPaths.ProjectDirectory + "Code.cs").ShouldBeFalse();
    }

    [Fact]
    public void Given_an_exclude_glob_When_a_matching_file_is_tested_Then_it_does_not_apply()
    {
        CompiledScope scope = ScopeOf(A.Rule().InProject().Excluding("**/Generated/**"));

        scope.AppliesToFile(TestPaths.ProjectDirectory + @"Generated\Api.cs").ShouldBeFalse();
    }

    [Fact]
    public void Given_an_include_glob_When_a_file_outside_the_rule_folder_is_tested_Then_it_does_not_apply()
    {
        CompiledScope scope = ScopeOf(A.Rule().InProject().Including("**"));

        scope.AppliesToFile(@"C:\elsewhere\Code.cs").ShouldBeFalse();
    }

    [Fact]
    public void Given_project_globs_When_another_assembly_is_tested_Then_it_does_not_apply()
    {
        CompiledScope scope = ScopeOf(A.Rule().InProjects("Contoso.Domain*"));

        scope.AppliesToProject("Contoso.Web").ShouldBeFalse();
        scope.AppliesToProject("Contoso.Domain.Orders").ShouldBeTrue();
    }

    [Fact]
    public void Given_relative_rule_and_file_paths_When_tested_Then_globs_are_relative_to_the_same_root()
    {
        Rule rule = RuleParser.Parse(".sagaro/rules/SR0001.yaml", "id: SR0001\nmatch: System.DateTime.Now\nscope:\n  include: [\"src/**\"]\n").Rule!;

        CompiledScope scope = CompiledScope.Create(rule);

        scope.AppliesToFile("src/App/Code.cs").ShouldBeTrue();
        scope.AppliesToFile("tests/App/Code.cs").ShouldBeFalse();
    }
}
