using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>The buildTransitive .props/.targets: which .sagaro files become AdditionalFiles, evaluated by real MSBuild.</summary>
[Trait("Category", "Integration")]
public sealed class RuleFileWiringTests
{
    [Fact]
    public async Task Given_a_project_below_the_repo_root_When_evaluating_Then_the_repo_and_project_rules_are_additional_files()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithFile("repo/src/App/.sagaro/rules/SR0002-project.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.AdditionalFiles.Order(StringComparer.Ordinal)
            .ShouldBe(["repo/.sagaro/rules/SR0001-repo.yaml", "repo/src/App/.sagaro/rules/SR0002-project.yaml"]);
    }

    [Fact]
    public async Task Given_a_project_below_the_repo_root_When_evaluating_Then_the_root_is_the_nearest_folder_with_a_sagaro_folder()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.Root.ShouldBe("repo");
    }

    [Fact]
    public async Task Given_a_project_in_the_repo_root_folder_When_evaluating_Then_each_rule_file_is_added_once()
    {
        using WiringRepo repo = new WiringRepo()
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithProject("repo/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.AdditionalFiles.ShouldBe(["repo/.sagaro/rules/SR0001-repo.yaml"]);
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

    [Fact]
    public async Task Given_the_package_props_When_evaluating_Then_SagaroRulesRoot_is_visible_to_the_analyzer()
    {
        using WiringRepo repo = new WiringRepo().WithProject("repo/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.CompilerVisibleProperties.ShouldContain("SagaroRulesRoot");
    }
}
