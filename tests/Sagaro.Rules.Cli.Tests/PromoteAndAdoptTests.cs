using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class PromoteAndAdoptTests
{
    private const string Bad = "System.Console.WriteLine(\"hi\");";
    private const string Good = "var x = 1;";

    [Fact]
    public async Task Given_a_global_store_rule_with_passing_examples_When_promoted_Then_it_is_copied_into_the_repo_with_a_repo_id_and_stays_global()
    {
        await using FixtureRepo repo = await CreateRepoAsync();
        using StoreHome store = new();
        store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)", examplesBad: Bad, examplesGood: Good);
        store.Write("repos/github.com/contoso/shop/baseline/SR4001.json", "{ \"ruleId\": \"SR4001\", \"entries\": [] }");

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "promote", "SR4001");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldContain("Promoted SR4001 to SR0004 in .sagaro/rules/SR0004-rule-sr4001.yaml (repo layer). SR4001 stays in your store's global layer for your other repos; here it's the same rule as SR0004 and is skipped. Its examples pass against");
        result.Output.ShouldContain("Its store baseline was removed");
        string promoted = repo.Read(".sagaro/rules/SR0004-rule-sr4001.yaml");
        promoted.ShouldContain("# Promoted from the user store (SR4001, global (store))");
        promoted.ShouldContain("id: SR0004");
        store.Exists("global/rules/SR4001-rule.yaml").ShouldBeTrue();
        store.Exists("repos/github.com/contoso/shop/baseline/SR4001.json").ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_user_repo_rule_over_a_global_one_When_promoted_Then_the_user_repo_copy_moves_and_the_global_one_stays()
    {
        await using FixtureRepo repo = await CreateRepoAsync();
        using StoreHome store = new();
        string global = store.Rule("global/rules", "SR4001", "System.Console.Write($x$)");
        string userRepo = store.Rule("repos/github.com/contoso/shop/rules", "SR4001", "System.Console.WriteLine($x$)", examplesBad: Bad, examplesGood: Good);

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "promote", "SR4001");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldContain("and removed it from your store.");
        string promoted = repo.Read(".sagaro/rules/SR0004-rule-sr4001.yaml");
        promoted.ShouldContain("# Promoted from the user store (SR4001, user repo (store))");
        promoted.ShouldContain("System.Console.WriteLine($x$)");
        File.Exists(userRepo).ShouldBeFalse();
        File.Exists(global).ShouldBeTrue();
    }

    [Fact]
    public async Task Given_a_user_project_rule_When_promoted_Then_it_goes_to_that_projects_sagaro_folder()
    {
        await using FixtureRepo repo = await CreateRepoAsync();
        using StoreHome store = new();
        store.Rule("repos/github.com/contoso/shop/projects/src/Shop.Web/rules", "SR4005", "System.Console.WriteLine($x$)", examplesBad: Bad, examplesGood: Good);

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "promote", "SR4005");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldContain("in src/Shop.Web/.sagaro/rules/SR0004-rule-sr4005.yaml (project layer) and removed it from your store.");
        repo.Exists("src/Shop.Web/.sagaro/rules/SR0004-rule-sr4005.yaml").ShouldBeTrue();
    }

    [Fact]
    public async Task Given_examples_that_fail_When_promoted_Then_nothing_changes_and_it_exits_1()
    {
        await using FixtureRepo repo = await CreateRepoAsync();
        using StoreHome store = new();
        string file = store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)", examplesBad: "var y = 2;", examplesGood: Good);

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "promote", "SR4001");

        result.ExitCode.ShouldBe(ExitCodes.Failed, result.ToString());
        result.Output.ShouldContain("SR4001 wasn't promoted: its examples fail against");
        File.Exists(file).ShouldBeTrue();
        repo.Exists(".sagaro/rules/SR0004-rule-sr4001.yaml").ShouldBeFalse();
    }

    [Fact]
    public async Task Given_pr_When_promoted_Then_a_rule_pr_is_opened_like_the_bot_and_the_store_copy_stays()
    {
        await using FixtureRepo repo = await CreateRepoAsync();
        using StoreHome store = new();
        string file = store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)", examplesBad: Bad, examplesGood: Good);
        FakePullRequests prs = new();
        CliEnvironment env = new(new StringWriter(), new StringWriter(), repo.Root, storeHome: store.Home) { PullRequests = prs };

        CliResult result = await SagaroCli.RunWithAsync(env, "promote", "SR4001", "--pr");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        RulePullRequest opened = prs.Opened.ShouldHaveSingleItem();
        opened.Branch.ShouldBe("sagaro-rules/SR0004-rule-sr4001");
        opened.RelativePath.ShouldBe(".sagaro/rules/SR0004-rule-sr4001.yaml");
        opened.Title.ShouldBe("feat(rules): add SR0004 Rule SR4001");
        opened.Body.ShouldStartWith("**SR0004 flags `System.Console.WriteLine($x$)`** as a warning: \"Store rule SR4001\"");
        opened.Body.ShouldContain("Promoted from the user rule store (`SR4001`, global (store))");
        opened.Body.ShouldNotContain("@");
        result.Output.ShouldContain("Opened https://github.com/contoso/shop/pull/7");
        File.Exists(file).ShouldBeTrue();
        repo.Exists(".sagaro/rules/SR0004-rule-sr4001.yaml").ShouldBeFalse();
    }

    [Fact]
    public async Task Given_an_id_the_store_doesnt_have_When_promoted_Then_it_is_a_usage_error()
    {
        await using FixtureRepo repo = await CreateRepoAsync(restore: false);
        using StoreHome store = new();

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "promote", "SR4999");

        result.ExitCode.ShouldBe(ExitCodes.UsageError);
        result.Error.ShouldContain("Your store has no rule SR4999 for this repo.");
    }

    [Fact]
    public async Task Given_repo_rules_When_adopted_Then_they_are_copied_to_the_global_layer_with_store_ids_and_skipped_here_as_duplicates()
    {
        await using FixtureRepo repo = await CreateRepoAsync(restore: false);
        using StoreHome store = new();

        CliResult adopted = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "adopt");
        CliResult again = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "adopt");
        CliResult list = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "list");

        adopted.ExitCode.ShouldBe(ExitCodes.Ok, adopted.ToString());
        adopted.Output.ShouldContain("SR0001 -> SR4000  Use IsBlank() instead of string.IsNullOrWhiteSpace");
        adopted.Output.ShouldContain("SR0002 -> SR4001  Don't use DateTime.Now");
        adopted.Output.ShouldContain("Adopted 2 rules into your store's global (store) layer.");
        store.Read("global/rules/SR4000-use-isblank-instead-of-string-isnullorwh.yaml").ShouldContain("# Adopted from github.com/contoso/shop SR0001 (.sagaro/rules/SR0001-use-isblank.yaml)");
        again.Output.ShouldContain("Nothing new to adopt.");
        list.Output.ShouldContain("duplicate of SR0001");
    }

    [Fact]
    public async Task Given_keep_ids_and_one_rule_When_adopted_to_the_user_repo_layer_Then_the_id_is_kept()
    {
        await using FixtureRepo repo = await CreateRepoAsync(restore: false);
        using StoreHome store = new();

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "adopt", "--layer", "user-repo", "--rule", "SR0003", "--keep-ids");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        store.Exists("repos/github.com/contoso/shop/rules/SR0003-don-t-new-up-httpclient.yaml").ShouldBeTrue();
    }

    [Fact]
    public async Task Given_keep_ids_and_a_different_store_rule_with_that_id_When_adopted_Then_it_refuses_and_the_store_file_is_untouched()
    {
        await using FixtureRepo repo = await CreateRepoAsync(restore: false);
        using StoreHome store = new();
        string existing = store.Write(
            "repos/github.com/contoso/shop/rules/SR0003-don-t-new-up-httpclient.yaml",
            "id: SR0003\ntitle: \"Something else\"\nseverity: warning\nmessage: \"Mine\"\nmatch: \"System.Console.WriteLine($x$)\"\n");
        string before = File.ReadAllText(existing);

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "adopt", "--layer", "user-repo", "--rule", "SR0003", "--keep-ids");

        result.ExitCode.ShouldBe(ExitCodes.UsageError, result.ToString());
        result.Error.ShouldContain("already has a different rule SR0003 (user store: repos/github.com/contoso/shop/rules/SR0003-don-t-new-up-httpclient.yaml)");
        File.ReadAllText(existing).ShouldBe(before);
    }

    private static async Task<FixtureRepo> CreateRepoAsync(bool restore = true)
    {
        FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore);
        await repo.InitGitAsync();
        return repo;
    }

    private sealed class FakePullRequests : IRulePullRequests
    {
        public List<RulePullRequest> Opened { get; } = [];

        public Task<(string? Url, string? Error)> OpenAsync(RulePullRequest request, CancellationToken cancellationToken)
        {
            Opened.Add(request);
            return Task.FromResult<(string?, string?)>(("https://github.com/contoso/shop/pull/7", null));
        }
    }
}
