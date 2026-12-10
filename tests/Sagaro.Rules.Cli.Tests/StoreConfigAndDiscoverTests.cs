using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class StoreConfigAndDiscoverTests
{
    [Fact]
    public async Task Given_settings_When_set_for_the_user_and_the_repo_Then_the_repo_wins_and_show_says_where_each_comes_from()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        await repo.InitGitAsync();
        using StoreHome store = new();

        (await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "set", "claude.prePr", "blockErrors")).ExitCode.ShouldBe(ExitCodes.Ok);
        (await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "set", "claude.prepr", "off", "--repo")).ExitCode.ShouldBe(ExitCodes.Ok);
        CliResult get = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "get", "claude.prePr");
        CliResult show = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config");
        CliResult bad = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "set", "claude.prePr", "sometimes");

        get.Output.Trim().ShouldBe("off");
        show.Output.ShouldContain("claude.prePr               off           (repo)");
        store.Read("config.yaml").ShouldContain("prePr: blockErrors");
        store.Read("repos/github.com/contoso/shop/config.yaml").ShouldContain("prePr: off");
        bad.ExitCode.ShouldBe(ExitCodes.UsageError);
        bad.Error.ShouldContain("use report, blockErrors, blockNew, off");
        (await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "unset", "claude.prePr", "--repo")).ExitCode.ShouldBe(ExitCodes.Ok);
        (await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "get", "claude.prePr")).Output.Trim().ShouldBe("blockErrors");
    }

    [Fact]
    public async Task Given_a_hand_written_config_When_a_setting_is_set_Then_it_warns_about_the_comments_and_keys_it_drops()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        await repo.InitGitAsync();
        using StoreHome store = new();
        store.Write("config.yaml", "# mine\nclaude:\n  postEdit: on\n  colour: blue\n");

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "set", "claude.prePr", "off");
        CliResult again = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "config", "set", "claude.prePr", "report");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Error.ShouldContain("is rewritten from its settings, which drops these:");
        result.Error.ShouldContain("the comment '# mine'");
        result.Error.ShouldContain("'claude.colour' isn't a setting");
        store.Read("config.yaml").ShouldContain("postEdit: on");
        again.Error.ShouldNotContain("Warning");
    }

    [Fact]
    public async Task Given_the_store_disabled_in_its_config_When_listing_Then_store_rules_are_ignored()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        await repo.InitGitAsync();
        using StoreHome store = new();
        store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)");
        store.Write("config.yaml", "store:\n  enabled: false\n");

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "list");

        result.Output.ShouldNotContain("SR4001");
    }

    [Fact]
    public async Task Given_a_suggestion_When_accepted_into_the_user_repo_layer_Then_it_is_a_store_rule_with_a_store_id_and_the_repo_is_linked()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        CliResult listed = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "discover");
        string id = listed.Output.Split('\n').First(l => l.TrimStart().StartsWith("id: ", StringComparison.Ordinal)).Trim()[4..];

        CliResult dismissed = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "discover", "--dismiss", id, "--store", "--reason", "mine");
        CliResult hidden = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "discover");
        CliResult accepted = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "discover", "--accept", id, "--layer", "user-repo");

        accepted.ExitCode.ShouldBe(ExitCodes.Ok, accepted.ToString());
        accepted.Output.ShouldContain("Created SR4000 in user store: repos/github.com/contoso/shop/rules/SR4000-");
        repo.Exists(".sagaro/rules/SR0004-use-string-empty-instead-of.yaml").ShouldBeFalse();
        store.Read("repos.yaml").ShouldContain("github.com/contoso/shop:");
        Directory.GetFiles(store.Layout.LinksFolder).ShouldHaveSingleItem().ShouldEndWith(Sagaro.Rules.Core.Store.StoreLayout.LinkName(repo.Root) + ".props");
        dismissed.Output.ShouldContain("(user store: repos/github.com/contoso/shop/dismissed.yaml)");
        repo.Exists(".sagaro/dismissed.yaml").ShouldBeFalse();
        hidden.Output.ShouldNotContain(id);
    }
}
