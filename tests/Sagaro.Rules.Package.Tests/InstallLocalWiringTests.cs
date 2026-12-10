using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>
/// sagaro-rules install-local's ImportBefore props (Sagaro.Rules.Local.props), evaluated and built by real MSBuild in repos
/// without the package. The file is imported through CustomBeforeMicrosoftCommonProps, right where MSBuild imports the
/// per-user ImportBefore folder, so no test touches the real one.
/// </summary>
[Trait("Category", "Integration")]
public sealed class InstallLocalWiringTests
{
    private const string Key = "github.com/contoso/shop";

    [Fact]
    public async Task Given_a_linked_repo_without_the_package_When_evaluating_Then_the_analyzer_and_store_and_repo_rules_are_added()
    {
        using WiringRepo repo = Installed(new WiringRepo(withPackage: false))
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .WithStoreFile("global/rules/SR4001-global.yaml")
            .LinkedAs(Key)
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithProject("repo/src/App/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/src/App/App.csproj");

        evaluation.Analyzers.Select(Path.GetFileName).ShouldBe(["Sagaro.Rules.Engine.dll", "Sagaro.Rules.Core.dll"]);
        evaluation.Layers.ShouldBe(new Dictionary<string, string>
        {
            ["repo/.sagaro/rules/SR0001-repo.yaml"] = "repo",
            ["home/global/rules/SR4001-global.yaml"] = "global",
            [$"home/repos/{Key}/rules/SR4002-repo.yaml"] = "userRepo",
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task Given_a_repo_the_store_has_no_entries_for_When_evaluating_Then_nothing_is_added()
    {
        using WiringRepo repo = Installed(new WiringRepo(withPackage: false))
            .WithStoreFile("global/rules/SR4001-global.yaml")
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithProject("repo/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.Analyzers.ShouldBeEmpty();
        evaluation.AdditionalFiles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_linked_repo_that_uses_the_package_When_evaluating_Then_there_is_no_second_analyzer_and_each_file_is_added_once()
    {
        using WiringRepo repo = Installed(new WiringRepo(withPackage: true))
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .LinkedAs(Key)
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithProject("repo/App.csproj");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.Analyzers.ShouldBeEmpty();
        evaluation.AdditionalFiles.Order(StringComparer.Ordinal).ShouldBe([$"home/repos/{Key}/rules/SR4002-repo.yaml", "repo/.sagaro/rules/SR0001-repo.yaml"]);
    }

    [Fact]
    public async Task Given_a_linked_repo_and_SagaroRulesUseStore_false_When_evaluating_Then_no_analyzer_is_added()
    {
        using WiringRepo repo = Installed(new WiringRepo(withPackage: false))
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .LinkedAs(Key)
            .WithProject("repo/App.csproj", "<SagaroRulesUseStore>false</SagaroRulesUseStore>");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.Analyzers.ShouldBeEmpty();
        evaluation.AdditionalFiles.ShouldNotContain(f => f.StartsWith("home/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_two_installs_on_one_machine_When_evaluating_Then_the_analyzer_and_rules_are_added_once()
    {
        using WiringRepo repo = Installed(new WiringRepo(withPackage: false))
            .WithStoreFile($"repos/{Key}/rules/SR4002-repo.yaml")
            .LinkedAs(Key)
            .WithFile("repo/.sagaro/rules/SR0001-repo.yaml")
            .WithProject("repo/App.csproj");
        string otherStore = repo.FullPath("other-home");
        string otherImportBefore = repo.FullPath("other-importbefore");
        Directory.CreateDirectory(otherStore);
        ProcessResult second = await DotNet.RunAsync(repo.FullPath(repo.RepoFolder), new Dictionary<string, string?> { ["SAGARO_HOME"] = otherStore }, RepoPaths.Cli, "install-local", "--import-before-dir", otherImportBefore);
        second.ExitCode.ShouldBe(0, second.Output);
        repo.WithProperty($"-p:CustomAfterMicrosoftCommonProps={Path.Combine(otherImportBefore, "Sagaro.Rules.Store.props")}");

        WiringEvaluation evaluation = await repo.EvaluateAsync("repo/App.csproj");

        evaluation.Analyzers.Count.ShouldBe(2);
        evaluation.AdditionalFiles.Order(StringComparer.Ordinal).ShouldBe([$"home/repos/{Key}/rules/SR4002-repo.yaml", "repo/.sagaro/rules/SR0001-repo.yaml"]);
    }

    [Fact]
    public async Task Given_an_error_rule_in_the_store_and_no_package_When_building_Then_the_build_fails_with_the_store_rule()
    {
        using WiringRepo repo = Installed(new WiringRepo(withPackage: false))
            .WithStoreFile($"repos/{Key}/rules/SR4002-no-now.yaml", "id: SR4002\nseverity: error\nmessage: \"Use TimeProvider\"\nmatch: \"System.DateTime.Now\"\n")
            .LinkedAs(Key)
            .WithFile("repo/App/Clock.cs", "public static class Clock { public static System.DateTime Now() => System.DateTime.Now; }\n")
            .WithProject("repo/App/App.csproj");

        ProcessResult build = await repo.BuildAsync("repo/App/App.csproj");

        build.ExitCode.ShouldNotBe(0, build.Output);
        build.Output.ShouldContain("error SR4002: Use TimeProvider (SR4002, user store: repos/github.com/contoso/shop/rules/SR4002-no-now.yaml)");
    }

    /// <summary>
    /// Runs the real <c>sagaro-rules install-local</c> (the solution's build of the CLI) with the scenario's store and a
    /// test ImportBefore folder, then imports what it wrote the way MSBuild imports the per-user folder.
    /// </summary>
    private static WiringRepo Installed(WiringRepo repo)
    {
        repo.WithStore();
        string importBefore = Path.Combine(repo.StoreHome, "..", "ImportBefore");
        ProcessResult installed = DotNet.RunAsync(
            repo.FullPath(repo.RepoFolder),
            new Dictionary<string, string?> { ["SAGARO_HOME"] = repo.StoreHome },
            RepoPaths.Cli, "install-local", "--import-before-dir", importBefore).GetAwaiter().GetResult();
        installed.ExitCode.ShouldBe(0, installed.Output);
        installed.Output.ShouldContain("Installed:");
        return repo.WithImportBefore(Path.GetFullPath(Path.Combine(importBefore, "Sagaro.Rules.Store.props")));
    }
}
