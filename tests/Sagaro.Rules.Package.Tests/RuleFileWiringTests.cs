using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>The buildTransitive .props/.targets: which .sagaro files become AdditionalFiles, evaluated by real MSBuild.</summary>
[Trait("Category", "Integration")]
public sealed class RuleFileWiringTests
{
    [Theory]
    [InlineData("repo and project rules", "repo/src/App/App.csproj", "repo", new[] { "repo/.sagaro/rules/SR0001-repo.yaml", "repo/src/App/.sagaro/rules/SR0002-project.yaml" })]
    [InlineData("repo rules only", "repo/src/App/App.csproj", "repo", new[] { "repo/.sagaro/rules/SR0001-repo.yaml" })]
    [InlineData("project in the root folder: each file once", "repo/App.csproj", "repo", new[] { "repo/.sagaro/rules/SR0001-repo.yaml" })]
    [InlineData("dismissed and baseline files", "repo/src/App/App.csproj", "repo", new[] { "repo/.sagaro/baseline/SR0001.json", "repo/.sagaro/dismissed.yaml" })]
    public async Task Given_sagaro_files_in_the_repo_When_evaluating_Then_the_root_is_found_and_every_file_is_an_additional_file(string scenario, string project, string root, string[] files)
    {
        using WiringRepo repo = new WiringRepo().WithProject(project);
        foreach (string file in files)
        {
            repo.WithFile(file);
        }

        WiringEvaluation evaluation = await repo.EvaluateAsync(project);

        evaluation.Root.ShouldBe(root, scenario);
        evaluation.AdditionalFiles.Order(StringComparer.Ordinal).ToArray().ShouldBe(files, scenario);
    }

    [Theory]
    [InlineData("a clone", "repo/.git/HEAD", "repo")]
    [InlineData("a worktree, whose .git is a file, inside another clone", "repo/src/.git", "repo/src")]
    [InlineData("no git: the .sagaro root", "repo/.sagaro/rules/SR0001-repo.yaml", "repo")]
    [InlineData("neither: the project folder", "repo/README.md", "repo/src/App")]
    public async Task Given_a_rule_pack_When_evaluating_Then_its_scope_globs_are_relative_to_the_repo_root(string scenario, string marker, string expected)
    {
        const string Project = "repo/src/App/App.csproj";
        using WiringRepo repo = new WiringRepo().WithProject(Project).WithFile("cache/pack/SR5001-x.yaml").WithFile(marker);
        if (scenario.StartsWith("a worktree", StringComparison.Ordinal))
        {
            repo.WithFile("repo/.git/HEAD");
        }

        repo.WithFile("repo/src/App/App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup><AdditionalFiles Include="$(MSBuildThisFileDirectory)../../../cache/pack/*.yaml" SagaroKind="rule" SagaroLayer="pack" SagaroPack="Contoso.Rules" /></ItemGroup>
            </Project>
            """);

        WiringEvaluation evaluation = await repo.EvaluateAsync(Project);

        evaluation.BaseDirectories["cache/pack/SR5001-x.yaml"].ShouldBe(expected, scenario);
    }

    [Fact]
    public async Task Given_a_sagaro_folder_above_the_git_root_When_evaluating_Then_its_rules_are_not_added()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile(".sagaro/rules/SR0009-outside.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.AdditionalFiles.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("SAGARO_HOME, project below it", true, "user/loose/App/App.csproj", null, "")]
    [InlineData("the home folder, project below it", false, "user/loose/App/App.csproj", null, "")]
    [InlineData("the home folder, project in it", false, "user/App.csproj", null, "")]
    [InlineData("a real root below the store", false, "user/loose/App/App.csproj", "user/loose/.sagaro/rules/SR0001-repo.yaml", "user/loose")]
    public async Task Given_a_user_store_above_a_project_with_no_git_When_evaluating_Then_the_store_is_not_the_root(string scenario, bool sagaroHome, string project, string? rule, string expected)
    {
        using WiringRepo repo = new WiringRepo(repoFolder: ".", storeFolder: "user/.sagaro").WithStoreFile("baseline/SR0001.json", "{}\n").WithProject(project);
        if (sagaroHome)
        {
            repo.WithStore();
        }
        else
        {
            repo.WithEnvironment("SAGARO_HOME", null).WithProperty("-p:USERPROFILE=" + repo.FullPath("user"));
        }

        if (rule is not null)
        {
            repo.WithFile(rule);
        }

        WiringEvaluation evaluation = await repo.EvaluateAsync(project);

        evaluation.Root.ShouldBe(expected, scenario);
        evaluation.AdditionalFiles.ShouldBe(rule is null ? [] : [rule], scenario);
    }

    [Fact]
    public async Task Given_sagaro_folders_at_two_ancestor_levels_When_evaluating_Then_the_nearest_one_is_the_root()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/rules/SR0001-outer.yaml")
            .WithFile("repo/src/.sagaro/rules/SR0002-inner.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.Root.ShouldBe("repo/src");
    }

    [Fact]
    public async Task Given_an_explicit_SagaroRulesRoot_When_evaluating_Then_rules_come_from_that_folder()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/rules/SR0001-default.yaml")
            .WithFile("repo/shared/.sagaro/rules/SR0002-chosen.yaml")
            .WithProject("repo/src/App/App.csproj", "<SagaroRulesRoot>$(MSBuildThisFileDirectory)../../shared</SagaroRulesRoot>");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.AdditionalFiles.ShouldBe(["repo/shared/.sagaro/rules/SR0002-chosen.yaml"]);
    }

    [Fact]
    public async Task Given_dismissed_and_baseline_files_at_the_root_When_evaluating_Then_they_are_additional_files()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/dismissed.yaml", "# none\n")
            .WithFile("repo/.sagaro/baseline/SR0001.json", "{}\n")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.AdditionalFiles.Order(StringComparer.Ordinal)
            .ShouldBe(["repo/.sagaro/baseline/SR0001.json", "repo/.sagaro/dismissed.yaml"]);
    }

    [Fact]
    public async Task Given_rule_files_in_the_project_folder_When_evaluating_Then_they_are_not_also_None_items()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/src/App/.sagaro/rules/SR0002-project.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.None.Where(n => n.Contains(".sagaro", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_auto_include_switched_off_When_evaluating_Then_no_sagaro_files_are_added()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithFile("repo/src/App/.sagaro/rules/SR0002-project.yaml")
            .WithProject("repo/src/App/App.csproj", "<SagaroRulesAutoInclude>false</SagaroRulesAutoInclude>");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.AdditionalFiles.ShouldBeEmpty();
    }
}
