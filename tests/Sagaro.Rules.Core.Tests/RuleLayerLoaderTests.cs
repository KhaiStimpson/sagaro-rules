using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary>Explicit layers (docs/store.md): global → user repo → user project → repo → project.</summary>
public sealed class RuleLayerLoaderTests
{
    public static TheoryData<RuleLayer, RuleLayer> LowerThenHigher => new()
    {
        { RuleLayer.Global, RuleLayer.UserRepo },
        { RuleLayer.UserRepo, RuleLayer.UserProject },
        { RuleLayer.UserProject, RuleLayer.Repo },
        { RuleLayer.Global, RuleLayer.Project },
        { RuleLayer.Repo, RuleLayer.Project },
    };

    [Theory]
    [MemberData(nameof(LowerThenHigher))]
    public void Given_the_same_id_at_two_layers_When_loaded_Then_the_higher_layer_wins(RuleLayer lower, RuleLayer higher)
    {
        RuleFile low = Build(lower).WithId("SR4001").WithSeverity("warning").ToRuleFile();
        RuleFile high = Build(higher).WithId("SR4001").WithSeverity("error").ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([high, low]);

        Rule winner = result.Rules.ShouldHaveSingleItem();
        winner.Layer.ShouldBe(higher);
        winner.DiagnosticSeverity.ShouldBe(DiagnosticSeverity.Error);
    }

    [Fact]
    public void Given_a_store_file_deeper_on_disk_than_the_repo_rule_When_loaded_Then_the_repo_rule_still_wins()
    {
        // The store path (C:\Users\dev\.sagaro\repos\github.com\owner\repo\projects\src\Test\rules) is deeper than the repo's .sagaro: depth must not decide.
        RuleFile store = A.Rule().WithId("SR4001").WithSeverity("error").InStore(RuleLayer.UserProject).ToRuleFile();
        RuleFile repo = A.Rule().WithId("SR4001").WithSeverity("info").InRepo().AtLayer(RuleLayer.Repo).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([store, repo]);

        result.Rules.ShouldHaveSingleItem().Layer.ShouldBe(RuleLayer.Repo);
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
    public void Given_a_user_project_rule_over_a_user_repo_rule_When_loaded_Then_nothing_is_reported_as_shadowed()
    {
        RuleFile userRepo = A.Rule().WithId("SR4001").InStore(RuleLayer.UserRepo).ToRuleFile();
        RuleFile userProject = A.Rule().WithId("SR4001").InStore(RuleLayer.UserProject).ToRuleFile();

        RuleLoadResult result = RuleLoader.Load([userRepo, userProject]);

        result.Shadowed.ShouldBeEmpty();
        result.Rules.ShouldHaveSingleItem().Layer.ShouldBe(RuleLayer.UserProject);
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

    [Fact]
    public void Given_a_higher_layer_that_disables_a_store_rule_When_loaded_Then_neither_runs()
    {
        RuleFile global = A.Rule().WithId("SR4001").InStore(RuleLayer.Global).ToRuleFile();
        RuleFile userRepo = A.Rule().WithId("SR4001").Disabled().InStore(RuleLayer.UserRepo).ToRuleFile();

        RuleLoader.Load([global, userRepo]).Rules.ShouldBeEmpty();
    }

    private static RuleBuilder Build(RuleLayer layer) => layer switch
    {
        RuleLayer.Repo => A.Rule().InRepo().AtLayer(RuleLayer.Repo),
        RuleLayer.Project => A.Rule().InProject().AtLayer(RuleLayer.Project),
        _ => A.Rule().InStore(layer),
    };
}
