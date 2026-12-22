using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>The package adds the user store's rules to local builds (Sagaro.Rules.Store.targets), evaluated by real MSBuild.</summary>
[Trait("Category", "Integration")]
public sealed class StoreWiringTests
{
    private const string Key = "github.com/contoso/shop";

    [Fact]
    public async Task Given_a_linked_repo_and_rules_at_every_store_layer_When_evaluating_Then_each_is_an_additional_file_with_its_layer()
    {
        using WiringRepo repo = new WiringRepo()
            .WithStore()
            .WithStoreFile("global/rules/SR4001-global.yaml")
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .WithStoreFile($"repos/{Key}/projects/src/App/rules/SR4003-project.yaml")
            .WithStoreFile($"repos/{Key}/projects/src/Other/rules/SR4004-other.yaml")
            .WithStoreFile($"repos/{Key}/baseline/SR4002.json", "{ \"ruleId\": \"SR4002\", \"entries\": [] }")
            .WithStoreFile($"repos/{Key}/dismissed.yaml", "- id: x\n  title: y\n")
            .LinkedAs(Key)
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithFile("repo/src/App/.sagaro/rules/SR0002-project.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.Layers.ShouldBe(new Dictionary<string, string>
        {
            ["repo/.sagaro/rules/SR0001-repo.yaml"] = "repo",
            ["repo/src/App/.sagaro/rules/SR0002-project.yaml"] = "project",
            ["home/global/rules/SR4001-global.yaml"] = "global",
            [$"home/repos/{Key}/rules/SR4002-repo.yaml"] = "userRepo",
            [$"home/repos/{Key}/projects/src/App/rules/SR4003-project.yaml"] = "userProject",
            [$"home/repos/{Key}/baseline/SR4002.json"] = "",
            [$"home/repos/{Key}/dismissed.yaml"] = "",
        }, ignoreOrder: true);
        evaluation.BaseDirectories["home/global/rules/SR4001-global.yaml"].ShouldBe("repo");
        evaluation.BaseDirectories[$"home/repos/{Key}/projects/src/App/rules/SR4003-project.yaml"].ShouldBe("repo/src/App");
        evaluation.CompilerVisibleProperties.ShouldContain("SagaroRulesRoot");
    }

    [Fact]
    public async Task Given_a_store_but_no_link_for_this_repo_When_evaluating_with_the_package_Then_only_global_rules_come_from_the_store()
    {
        using WiringRepo repo = new WiringRepo()
            .WithStore()
            .WithStoreFile("global/rules/SR4001-global.yaml")
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .WithProject("repo/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.AdditionalFiles.ShouldBe(["home/global/rules/SR4001-global.yaml"]);
    }

    [Fact]
    public async Task Given_a_clone_whose_folder_has_two_hyphens_linked_by_sagaro_rules_When_evaluating_Then_its_store_rules_are_added()
    {
        using WiringRepo repo = new WiringRepo(repoFolder: "shop--feat-x")
            .WithStore()
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .WithProject("shop--feat-x/App.csproj");
        await repo.LinkedBySagaroAsync("https://github.com/contoso/shop.git");

        WiringEvaluation evaluation = await repo.EvaluateAsync("shop--feat-x/App.csproj");

        System.Xml.Linq.XDocument.Load(repo.FullPath(repo.LinkFile)).Root!.Name.LocalName.ShouldBe("Project");
        evaluation.Layers.ShouldBe(new Dictionary<string, string> { [$"home/repos/{Key}/rules/SR4002-repo.yaml"] = "userRepo" });
    }

    [Fact]
    public async Task Given_a_link_file_that_isnt_valid_xml_When_evaluating_Then_the_project_still_evaluates_with_the_key_it_names()
    {
        using WiringRepo repo = new WiringRepo(repoFolder: "shop--feat-x")
            .WithStore()
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .LinkedAs(Key, comment: @"<!-- Written by an older sagaro-rules: C:\src\shop--feat-x is github.com/contoso/shop -->")
            .WithProject("shop--feat-x/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("shop--feat-x/App.csproj");

        evaluation.Layers.ShouldBe(new Dictionary<string, string> { [$"home/repos/{Key}/rules/SR4002-repo.yaml"] = "userRepo" });
    }

    [Theory]
    [InlineData("property")]
    [InlineData("environment")]
    [InlineData("no store")]
    public async Task Given_the_store_switched_off_When_evaluating_Then_no_store_file_is_added(string how)
    {
        using WiringRepo repo = new WiringRepo().WithStoreFile("global/rules/SR4001-global.yaml").LinkedAs(Key);
        if (how != "no store")
        {
            repo.WithStore();
        }

        if (how == "environment")
        {
            repo.WithEnvironment("SAGARO_NO_STORE", "1");
        }

        repo.WithProject("repo/App.csproj", how == "property" ? "<SagaroRulesUseStore>false</SagaroRulesUseStore>" : "");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.AdditionalFiles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_package_When_evaluating_Then_the_analyzer_sees_the_layer_metadata()
    {
        using WiringRepo repo = new WiringRepo().WithProject("repo/App.csproj");

        string output = await repo.EvaluateRawAsync("repo/App.csproj", "-getItem:CompilerVisibleItemMetadata");

        output.ShouldContain("\"MetadataName\": \"SagaroLayer\"");
        output.ShouldContain("\"MetadataName\": \"SagaroBaseDirectory\"");
        output.ShouldContain("\"MetadataName\": \"SagaroKind\"");
        output.ShouldContain("\"MetadataName\": \"SagaroPack\"");
    }
}
