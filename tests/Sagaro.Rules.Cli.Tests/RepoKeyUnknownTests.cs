using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Tests.Infrastructure;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>
/// When git doesn't answer in time the repo's key is only a guess (the path-based one): nothing may be written or
/// linked under it, and the clone's MSBuild link must survive.
/// </summary>
public sealed class RepoKeyUnknownTests
{
    [Fact]
    public void Given_git_did_not_answer_When_resolving_Then_the_key_is_marked_unknown()
    {
        RepoIdentity identity = RepoIdentity.From(@"C:\src\shop", isGitRepo: true, originUrl: null, gitAnswered: false);

        identity.KeyKnown.ShouldBeFalse();
        identity.Key.ShouldStartWith(RepoKey.LocalPrefix);
        RepoIdentity.From(@"C:\src\shop", isGitRepo: true, originUrl: null, gitAnswered: true).KeyKnown.ShouldBeTrue();
    }

    [Fact]
    public void Given_a_linked_clone_and_git_not_answering_When_remembering_Then_the_link_and_index_are_left_alone()
    {
        using StoreHome store = new();
        string root = Path.Combine(store.Home, "clone");
        store.Rule($"repos/{StoreHome.ShopKey}/rules", "SR4001", "System.DateTime.Now");
        UserStore user = new(store.Home);
        user.Remember(new RepoIdentity(root, StoreHome.ShopKey, "https://github.com/contoso/shop", IsGitRepo: true));
        string link = user.Layout.LinkFile(root);
        string index = File.ReadAllText(user.Layout.IndexFile);

        user.Remember(RepoIdentity.From(root, isGitRepo: true, originUrl: null, gitAnswered: false));

        File.Exists(link).ShouldBeTrue();
        File.ReadAllText(link).ShouldContain($"<SagaroStoreRepoKey>{StoreHome.ShopKey}</SagaroStoreRepoKey>");
        File.ReadAllText(user.Layout.IndexFile).ShouldBe(index);
    }

    [Theory]
    [InlineData(RuleLayer.UserRepo)]
    [InlineData(RuleLayer.UserProject)]
    public void Given_git_still_not_answering_When_creating_a_store_rule_keyed_by_repo_Then_it_fails_and_writes_nothing(RuleLayer layer)
    {
        using StoreHome store = new();
        string root = Path.Combine(store.Home, "clone");
        Directory.CreateDirectory(root);
        RepoIdentity guess = RepoIdentity.From(root, isGitRepo: true, originUrl: null, gitAnswered: false);
        RuleSources sources = new(new UserStore(store.Home), guess, resolveAgain: r => r);

        RuleCreation creation = RuleCreator.Create(Draft(), layer, Path.Combine(root, "App", "App.csproj"), root, [], dryRun: false, sources: sources);

        creation.Error.ShouldBe(RepoIdentity.UnknownKeyMessage);
        Directory.Exists(Path.Combine(store.Home, "repos")).ShouldBeFalse();
    }

    [Fact]
    public void Given_git_answers_on_the_second_try_When_creating_a_user_repo_rule_Then_it_goes_under_the_real_key_and_links_the_clone()
    {
        using StoreHome store = new();
        string root = Path.Combine(store.Home, "clone");
        Directory.CreateDirectory(root);
        RepoIdentity guess = RepoIdentity.From(root, isGitRepo: true, originUrl: null, gitAnswered: false);
        RuleSources sources = new(new UserStore(store.Home), guess, resolveAgain: r => RepoIdentity.From(r.Root, isGitRepo: true, "https://github.com/contoso/shop.git", gitAnswered: true));

        RuleCreation creation = RuleCreator.Create(Draft(), RuleLayer.UserRepo, null, root, [], dryRun: false, sources: sources);

        creation.Error.ShouldBeNull();
        creation.Path.ShouldStartWith(store.Layout.RepoRules(StoreHome.ShopKey));
        File.Exists(store.Layout.LinkFile(root)).ShouldBeTrue();
    }

    private static RuleDraftDto Draft() => new() { Title = "No DateTime.Now", Severity = "warning", Message = "Use TimeProvider", Match = "System.DateTime.Now" };
}
