using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary>Explicit layers (docs/store.md): global → user repo → user project → pack → repo → project.</summary>
public sealed class RuleLayerLoaderTests
{
    [Theory]
    [InlineData(RuleLayer.Global, RuleLayer.UserRepo, false)]
    [InlineData(RuleLayer.UserRepo, RuleLayer.UserProject, false)]
    // The user project's store path is deeper on disk than the repo's .sagaro: depth must not decide.
    [InlineData(RuleLayer.UserProject, RuleLayer.Repo, true)]
    [InlineData(RuleLayer.Global, RuleLayer.Project, true)]
    [InlineData(RuleLayer.Repo, RuleLayer.Project, false)]
    public void Given_the_same_id_at_two_layers_When_loaded_Then_the_higher_one_wins_and_only_a_checked_in_rule_shadows_a_store_rule(RuleLayer lower, RuleLayer higher, bool shadows)
    {
        RuleFile low = Build(lower).WithId("SR4001").WithSeverity("warning").ToRuleFile();
        RuleFile high = Build(higher).WithId("SR4001").WithSeverity("error").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([high, low]);

        Rule winner = result.Rules.ShouldHaveSingleItem();
        winner.Layer.ShouldBe(higher);
        winner.DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
        result.Shadowed.Any().ShouldBe(shadows);
    }

    [Theory]
    [InlineData(RuleLayer.Repo, RuleLayer.Project, "enabled: false")]
    [InlineData(RuleLayer.Global, RuleLayer.UserRepo, "enabled: false")]
    [InlineData(RuleLayer.Repo, RuleLayer.Project, "severity: loud")]
    public void Given_a_disabled_or_broken_rule_over_a_lower_one_When_loaded_Then_neither_runs(RuleLayer lower, RuleLayer higher, string line)
    {
        RuleFile low = Build(lower).WithId("SR4001").ToRuleFile();
        RuleFile high = Build(higher).WithId("SR4001").WithLine(line).ToRuleFile();

        RuleLoader.Load([low, high]).Rules.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_repo_rule_with_a_store_rules_id_When_loaded_Then_the_store_rule_is_reported_as_shadowed()
    {
        RuleFile store = A.Rule().WithId("SR4001").InStore(RuleLayer.Global).ToRuleFile();
        RuleFile repo = A.Rule().WithId("SR4001").Matching("System.Console.WriteLine($x$)").InRepo().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([store, repo]);

        RuleShadowing shadowing = result.Shadowed.ShouldHaveSingleItem();
        shadowing.Kind.ShouldBe(RuleShadowKind.SameId);
        shadowing.Shadowed.Layer.ShouldBe(RuleLayer.Global);
        shadowing.By.Layer.ShouldBe(RuleLayer.Repo);
        shadowing.ToString().ShouldContain("shadows your store rule");
    }

    [Fact]
    public void Given_a_store_rule_that_is_the_same_rule_as_a_repo_rule_When_loaded_Then_only_the_repo_rule_runs()
    {
        RuleFile store = A.Rule().WithId("SR4001").Matching("System.DateTime.Now").InStore(RuleLayer.Global).ToRuleFile();
        RuleFile repo = A.Rule().WithId("SR0012").Matching("System.DateTime .Now").InRepo().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([store, repo]);

        result.Rules.ShouldHaveSingleItem().Id.ShouldBe("SR0012");
        result.Shadowed.ShouldHaveSingleItem().Kind.ShouldBe(RuleShadowKind.Duplicate);
    }

    [Fact]
    public void Given_a_store_rule_with_a_repo_range_id_When_loaded_Then_it_runs_with_a_warning()
    {
        RuleFile store = A.Rule().WithId("SR0007").InStore(RuleLayer.UserRepo).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([store]);

        result.Rules.ShouldHaveSingleItem();
        RuleLoadError warning = result.Errors.ShouldHaveSingleItem();
        warning.IsWarning.ShouldBeTrue();
        warning.Message.ShouldContain("SR4000-SR4999");
    }

    [Fact]
    public void Given_two_store_files_claiming_one_id_at_one_layer_When_loaded_Then_neither_runs_and_a_store_id_is_suggested()
    {
        RuleFile first = A.Rule().WithId("SR4001").InStore(RuleLayer.Global).NamedFile("SR4001-a.yaml").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR4001").InStore(RuleLayer.Global).NamedFile("SR4001-b.yaml").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Rules.ShouldBeEmpty();
        result.Errors.Length.ShouldBe(2);
        result.Errors[0].Message.ShouldContain("SR4000 is free");
    }

    [Fact]
    public void Given_a_store_rule_When_loaded_Then_its_scope_is_relative_to_the_repo_root()
    {
        RuleFile store = A.Rule().InStore(RuleLayer.UserRepo).Including("src/**").ToRuleFile();

        Rule rule = RuleLoader.Load([store]).Rules.ShouldHaveSingleItem();

        rule.BaseDirectory.ShouldBe("C:/repo");
        rule.IsFromStore.ShouldBeTrue();
    }

    [Fact]
    public void Given_files_without_layers_When_loaded_Then_the_shallowest_rules_folder_is_the_repo_layer()
    {
        RuleFile repo = A.Rule().WithId("SR0001").InRepo().ToRuleFile();
        RuleFile project = A.Rule().WithId("SR0002").InProject().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([repo, project]);

        result.Rules.Single(r => r.Id == "SR0001").Layer.ShouldBe(RuleLayer.Repo);
        result.Rules.Single(r => r.Id == "SR0002").Layer.ShouldBe(RuleLayer.Project);
    }

    [Theory]
    [InlineData(RuleLayer.Repo)]
    [InlineData(RuleLayer.Project)]
    public void Given_the_same_id_in_a_pack_and_in_the_repo_When_loaded_Then_the_repos_rule_replaces_the_packs(RuleLayer higher)
    {
        RuleFile pack = A.Rule().WithId("SR5001").InPack().ToRuleFile();
        RuleFile own = Build(higher).WithId("SR5001").WithSeverity("error").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([own, pack]);

        Rule winner = result.Rules.ShouldHaveSingleItem();
        winner.Layer.ShouldBe(higher);
        winner.Pack.ShouldBeNull();
        result.Errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(RuleLayer.Repo, RuleLayer.Project)]
    [InlineData(RuleLayer.Pack, RuleLayer.Repo)]
    [InlineData(RuleLayer.Pack, RuleLayer.Project)]
    [InlineData(RuleLayer.Global, RuleLayer.UserRepo)]
    public void Given_a_file_with_only_an_id_and_enabled_true_When_loaded_Then_the_switched_off_rule_below_runs_as_written(RuleLayer lower, RuleLayer higher)
    {
        string id = lower == RuleLayer.Pack ? "SR5002" : "SR4001";
        RuleFile off = Build(lower).WithId(id).WithSeverity("error").Disabled().ToRuleFile();
        RuleFile on = Build(higher).WithId(id).SwitchingOn().NamedFile("on.yaml").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([on, off]);

        Rule running = result.Rules.ShouldHaveSingleItem();
        running.Path.ShouldBe(off.Path);
        running.DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
        result.All.Single(r => r.Path == on.Path).TurnsOn.ShouldBe(running);
        result.Errors.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_pack_rule_switched_on_in_the_repo_and_off_in_a_project_When_loaded_Then_it_does_not_run()
    {
        RuleFile[] files =
        [
            A.Rule().WithId("SR5002").Disabled().InPack().ToRuleFile(),
            A.Rule().WithId("SR5002").SwitchingOn().InRepo().ToRuleFile(),
            A.Rule().WithId("SR5002").Disabled().InProject().ToRuleFile(),
        ];

        RuleLoader.Load(files).Rules.ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_repo_file_switching_on_an_id_only_the_store_has_When_loaded_Then_it_is_an_error_because_CI_has_no_store()
    {
        RuleFile store = A.Rule().WithId("SR4001").Disabled().InStore(RuleLayer.Global).ToRuleFile();
        RuleFile repo = A.Rule().WithId("SR4001").SwitchingOn().InRepo().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([store, repo]);

        result.Rules.ShouldBeEmpty();
        RuleLoadError error = result.Errors.ShouldHaveSingleItem();
        error.IsWarning.ShouldBeFalse();
        error.Message.ShouldContain("no layer below it has a rule SR4001");
    }

    [Theory]
    [InlineData("SR5150", true, null)] // no pack from that block here: the pack is another project's
    [InlineData("SR5050", true, "there is nothing to switch on")]
    [InlineData("SR5050", false, "so this rule overrides nothing")]
    public void Given_a_repo_file_with_a_pack_id_no_pack_has_When_loaded_Then_it_warns_only_where_that_is_a_mistake(string id, bool switchesOn, string? warning)
    {
        RuleFile pack = A.Rule().WithId("SR5001").InPack().ToRuleFile();
        RuleBuilder repo = A.Rule().WithId(id).InRepo();

        RuleLoadResult result = RuleLoader.Load([pack, (switchesOn ? repo.SwitchingOn() : repo).ToRuleFile()]);

        result.Rules.Length.ShouldBe(switchesOn ? 1 : 2);
        result.Errors.ShouldAllBe(e => e.IsWarning);
        result.Errors.Length.ShouldBe(warning is null ? 0 : 1);
        if (warning is not null)
        {
            result.Errors[0].Message.ShouldContain(warning);
        }
    }

    [Theory]
    [InlineData("SR4999")]
    [InlineData("SR9000")]
    public void Given_a_pack_rule_outside_the_pack_ids_When_loaded_Then_it_does_not_run_and_the_error_names_the_pack(string id)
    {
        RuleLoadResult result = RuleLoader.Load([A.Rule().WithId(id).InPack().ToRuleFile()]);

        result.Rules.ShouldBeEmpty();
        string message = result.Errors.ShouldHaveSingleItem().Message;
        message.ShouldContain("pack rules must be SR5000-SR8999");
        message.ShouldContain("Contoso.Rules");
    }

    [Fact]
    public void Given_two_packs_with_one_id_When_loaded_Then_neither_runs_until_the_repo_decides()
    {
        RuleFile first = A.Rule().WithId("SR5001").InPack("Contoso.Rules").ToRuleFile();
        RuleFile second = A.Rule().WithId("SR5001").InPack("Fabrikam.Rules").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([first, second]);

        result.Rules.ShouldBeEmpty();
        result.Errors.Length.ShouldBe(2);
        result.Errors[0].Message.ShouldContain("in pack Contoso.Rules");
        result.Errors[0].Message.ShouldContain("in pack Fabrikam.Rules");
        RuleLoader.Load([first, second, A.Rule().WithId("SR5001").InRepo().ToRuleFile()]).Rules.ShouldHaveSingleItem().Layer.ShouldBe(RuleLayer.Repo);
    }

    [Fact]
    public void Given_a_store_rule_that_is_the_same_rule_as_a_pack_rule_When_loaded_Then_only_the_pack_rule_runs()
    {
        RuleFile store = A.Rule().WithId("SR4001").InStore(RuleLayer.Global).ToRuleFile();
        RuleFile pack = A.Rule().WithId("SR5001").InPack().ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([store, pack]);

        result.Rules.ShouldHaveSingleItem().Id.ShouldBe("SR5001");
        result.Shadowed.ShouldHaveSingleItem().ToString().ShouldContain("in pack Contoso.Rules");
    }

    private static RuleBuilder Build(RuleLayer layer) => layer switch
    {
        RuleLayer.Repo => A.Rule().InRepo().AtLayer(RuleLayer.Repo),
        RuleLayer.Project => A.Rule().InProject().AtLayer(RuleLayer.Project),
        RuleLayer.Pack => A.Rule().InPack(),
        _ => A.Rule().InStore(layer),
    };
}
