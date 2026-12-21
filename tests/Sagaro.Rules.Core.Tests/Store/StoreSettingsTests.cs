using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Core.Tests.Store;

public sealed class StoreSettingsTests
{
    [Fact]
    public void Given_no_file_When_read_Then_every_default_from_the_design_applies()
    {
        StoreSettings settings = StoreSettings.Parse(null);

        settings.StoreEnabled.ShouldBeTrue();
        settings.ClaudeRules.ShouldBe("mcpOnly");
        settings.PrePr.ShouldBe("report");
        settings.PostEdit.ShouldBeTrue();
        settings.SilencingAsk.ShouldBeTrue();
        settings.Mcp.ShouldBeTrue();
        settings.Get("claude.fromReviews").ShouldBe("on");
        settings.Get("claude.ruleFromCorrection").ShouldBe("on");
        settings.NewRuleLayer.ShouldBe(RuleLayer.UserRepo);
        settings.OfferPromote.ShouldBeTrue();
        settings.Problems.ShouldBeEmpty();
    }

    [Fact]
    public void Given_every_feature_switched_off_When_read_Then_each_reads_as_off()
    {
        StoreSettings settings = StoreSettings.Parse("""
            store:
              enabled: false
            claude:
              rules: off
              prePr: off
              postEdit: off
              silencing: off
              mcp: off
              fromReviews: off
              ruleFromCorrection: off
              offerPromote: no
            """);

        settings.Problems.ShouldBeEmpty();
        settings.StoreEnabled.ShouldBeFalse();
        settings.ClaudeRules.ShouldBe("off");
        settings.PrePr.ShouldBe("off");
        settings.PostEdit.ShouldBeFalse();
        settings.SilencingAsk.ShouldBeFalse();
        settings.Mcp.ShouldBeFalse();
        settings.Get("claude.fromReviews").ShouldBe("off");
        settings.Get("claude.ruleFromCorrection").ShouldBe("off");
        settings.OfferPromote.ShouldBeFalse();
    }

    [Fact]
    public void Given_a_repo_override_When_merged_Then_it_wins_key_by_key()
    {
        StoreSettings user = StoreSettings.Parse("claude:\n  prePr: blockErrors\n  postEdit: on\n");
        StoreSettings repo = StoreSettings.Parse("claude:\n  prePr: off\n");

        StoreSettings merged = StoreSettings.Merge(user, repo);

        merged.PrePr.ShouldBe("off");
        merged.PostEdit.ShouldBeTrue();
    }

    [Fact]
    public void Given_unknown_keys_and_values_When_read_Then_they_are_problems_and_defaults_apply()
    {
        StoreSettings settings = StoreSettings.Parse("claude:\n  prePr: sometimes\n  colour: blue\n");

        settings.PrePr.ShouldBe("report");
        settings.Problems.Count.ShouldBe(2);
        settings.Problems[0].ShouldContain("report, blockErrors, blockNew, off");
    }

    [Fact]
    public void Given_a_setting_When_set_and_rendered_Then_it_reads_back_with_case_normalized()
    {
        (StoreSettings? changed, string? error) = StoreSettings.Parse(null).With("CLAUDE.PREPR", "BLOCKNEW");

        error.ShouldBeNull();
        string text = changed!.Render();
        text.ShouldStartWith(StoreSettings.SchemaModeline);
        StoreSettings.Parse(text).PrePr.ShouldBe("blockNew");
        StoreSettings.Parse(text).Explicit.Keys.ShouldBe(["claude.prePr"]);
    }

    [Fact]
    public void Given_a_file_the_tools_wrote_When_checked_for_a_rewrite_Then_nothing_is_lost()
    {
        string text = StoreSettings.Parse(null).With("claude.prePr", "blockNew").Settings!.Render();

        StoreSettings.LostOnRewrite(text).ShouldBeEmpty();
        StoreSettings.LostOnRewrite(null).ShouldBeEmpty();
        StoreSettings.LostOnRewrite("claude:\n  prePr: off\n").ShouldBeEmpty();
    }

    [Fact]
    public void Given_hand_written_comments_and_unknown_keys_When_checked_for_a_rewrite_Then_each_is_named()
    {
        string text = "# my settings\nclaude:\n  prePr: off   # CI does this\n  colour: blue\n";

        IReadOnlyList<string> lost = StoreSettings.LostOnRewrite(text);

        lost.Count.ShouldBe(3);
        lost.ShouldContain(l => l.Contains("'claude.colour' isn't a setting", StringComparison.Ordinal));
        lost.ShouldContain("the comment '# my settings'");
        lost.ShouldContain("the comment '# CI does this'");
    }

    [Fact]
    public void Given_a_bad_value_When_set_Then_the_error_lists_the_allowed_ones()
    {
        (StoreSettings? changed, string? error) = StoreSettings.Parse(null).With("claude.newRuleLayer", "repo");

        changed.ShouldBeNull();
        error!.ShouldContain("userRepo, userProject, global");
    }
}
