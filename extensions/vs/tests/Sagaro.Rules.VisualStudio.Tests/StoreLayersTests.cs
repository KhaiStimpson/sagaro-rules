using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Host.Webview;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class HostCapabilitiesTests
{
    private static InitializeResult Result(int protocolVersion, bool storeLayers, params string[]? layers) => new()
    {
        ProtocolVersion = protocolVersion,
        Capabilities = new ServerCapabilities { StoreLayers = storeLayers, Layers = layers is null ? null : [.. layers] },
    };

    [Fact]
    public void Given_the_host_Then_it_asks_for_protocol_2() =>
        InitializeParams.ForWorkspace(@"C:\repo\Shop.sln").ProtocolVersion.ShouldBe(2);

    [Fact]
    public void Given_a_v2_server_with_the_store_When_mapped_Then_every_known_layer_is_offered_lowest_precedence_first()
    {
        JObject json = HostCapabilities.ToJson(Result(2, true, "project", "repo", "global", "userProject", "userRepo", "team"))!;

        ((bool)json["storeLayers"]!).ShouldBeTrue();
        json["layers"]!.Select(l => (string?)l).ShouldBe(["global", "userRepo", "userProject", "repo", "project"]);
    }

    [Theory]
    [InlineData(1, true)]   // a v1 server never offers store layers
    [InlineData(2, false)]  // the store is off (serve --no-store, store.enabled: false)
    public void Given_no_store_When_mapped_Then_only_repo_and_project_are_offered(int protocolVersion, bool storeLayers)
    {
        JObject json = HostCapabilities.ToJson(Result(protocolVersion, storeLayers, "global", "repo", "project"))!;

        ((bool)json["storeLayers"]!).ShouldBeFalse();
        json["layers"]!.Select(l => (string?)l).ShouldBe(["repo", "project"]);
    }

    [Fact]
    public void Given_a_v1_answer_without_layers_When_mapped_Then_repo_and_project_are_offered() =>
        HostCapabilities.LayersOf(Result(1, false, null)).ShouldBe(["repo", "project"]);

    [Fact]
    public void Given_no_server_yet_When_mapped_Then_there_are_no_capabilities() =>
        HostCapabilities.ToJson(null).ShouldBeNull();

    [Fact]
    public void Given_capabilities_When_the_initial_state_is_built_Then_it_carries_them()
    {
        JObject state = InitialStateBuilder.Build(
            Views.Rules("SR4001"),
            GaugeTheme.Dark,
            @"C:\repo",
            projects: null,
            new ServerSnapshot(ServerStatus.Ready),
            persisted: null,
            HostCapabilities.ToJson(Result(2, true, "global", "userRepo", "userProject", "repo", "project")));

        ((bool)state["capabilities"]!["storeLayers"]!).ShouldBeTrue();
        state["capabilities"]!["layers"]!.Count().ShouldBe(5);
        ((string?)state["view"]!["focus"]).ShouldBe("SR4001");
    }

    [Fact]
    public void Given_no_capabilities_When_the_initial_state_is_built_Then_it_leaves_them_out() =>
        InitialStateBuilder.Build(Views.Discovery(), GaugeTheme.Dark, null, null, null, null).ContainsKey("capabilities").ShouldBeFalse();
}

public sealed class RulesViewTests
{
    [Fact]
    public void Given_a_rule_id_When_the_rules_view_is_made_Then_it_focuses_that_rule()
    {
        JObject view = Views.Rules(" SR4001 ");

        ((string?)view["view"]).ShouldBe("rules");
        ((string?)view["focus"]).ShouldBe("SR4001");
        Views.CaptionOf(view).ShouldBe("Sagaro Rules: Rules");
    }

    [Fact]
    public void Given_no_rule_When_the_rules_view_is_made_Then_it_has_no_focus() =>
        Views.Rules().ContainsKey("focus").ShouldBeFalse();
}

public sealed class SagaroDiagnosticTests
{
    private const string StoreMessage =
        "Use IClock.Now instead of DateTime.Now (SR4001, user store: repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml)";

    [Theory]
    [InlineData("SR0001", true)]
    [InlineData("sr4999", true)]
    [InlineData("SR0000", false)]
    [InlineData("SR9000", false)]
    [InlineData("SR9999", false)]
    [InlineData("CS0168", false)]
    [InlineData("SR12345", false)]
    [InlineData(null, false)]
    public void Given_a_code_When_checked_Then_only_rule_ids_count(string? code, bool expected) =>
        SagaroDiagnostic.IsRuleId(code).ShouldBe(expected);

    [Fact]
    public void Given_an_Error_List_entry_with_a_rule_code_When_read_Then_the_code_is_the_rule() =>
        SagaroDiagnostic.RuleIdOf(" sr0002 ", "Don't use DateTime.Now").ShouldBe("SR0002");

    [Fact]
    public void Given_a_store_rule_message_without_a_code_When_read_Then_the_id_comes_from_the_message()
    {
        SagaroDiagnostic.RuleIdOf(null, StoreMessage).ShouldBe("SR4001");
        SagaroDiagnostic.StorePathOf(StoreMessage).ShouldBe("repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml");
    }

    [Fact]
    public void Given_another_analyzer_diagnostic_When_read_Then_it_is_not_a_Sagaro_rule()
    {
        SagaroDiagnostic.RuleIdOf("CA1822", "Mark members as static").ShouldBeNull();
        SagaroDiagnostic.RuleIdOf("SR9999", "SR0009-broken.yaml: 'match' is empty").ShouldBeNull();
        SagaroDiagnostic.StorePathOf("Use IsBlank()").ShouldBeNull();
    }
}
