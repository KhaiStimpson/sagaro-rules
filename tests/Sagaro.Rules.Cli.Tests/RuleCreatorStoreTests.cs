using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Tests.Infrastructure;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>createRule's "a draft with an existing id edits that file" only edits a file at the layer asked for when it's in the store.</summary>
public sealed class RuleCreatorStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sagaro-creator-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly StoreHome _store = new();

    public RuleCreatorStoreTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".sagaro", "rules"));
    }

    [Fact]
    public void Given_a_global_store_rule_When_a_draft_with_its_id_is_created_at_the_repo_layer_Then_a_new_repo_file_overrides_it_and_the_store_file_is_untouched()
    {
        string global = _store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)");
        string before = File.ReadAllText(global);
        UserStore store = new(_store.Home);
        RuleSources sources = new(store, RepoIdentity.Resolve(_root, _root));
        RuleDraftDto draft = new() { Id = "SR4001", Title = "Off here", Match = "System.Console.WriteLine($x$)", Enabled = false };

        RuleCreation created = RuleCreator.Create(draft, RuleLayer.Repo, projectPath: null, _root, projects: [], dryRun: false, sources: sources);

        created.Error.ShouldBeNull();
        created.Path.ShouldStartWith(Path.Combine(_root, ".sagaro", "rules"));
        created.Layer.ShouldBe(RuleLayer.Repo);
        File.ReadAllText(created.Path).ShouldContain("enabled: false");
        File.ReadAllText(global).ShouldBe(before);
    }

    [Fact]
    public void Given_a_store_rule_in_the_target_layer_When_a_draft_with_its_id_is_created_there_Then_that_file_is_edited()
    {
        string global = _store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)");
        UserStore store = new(_store.Home);
        RuleSources sources = new(store, RepoIdentity.Resolve(_root, _root));
        RuleDraftDto draft = new() { Id = "SR4001", Title = "Edited", Match = "System.Console.Write($x$)" };

        RuleCreation created = RuleCreator.Create(draft, RuleLayer.Global, projectPath: null, _root, projects: [], dryRun: false, sources: sources);

        created.Error.ShouldBeNull();
        created.Path.ShouldBe(global);
        File.ReadAllText(global).ShouldContain("System.Console.Write($x$)");
    }

    public void Dispose()
    {
        _store.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
