using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Protocol;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class HostCapabilitiesTests
{
    [Theory]
    [InlineData(2, true, new[] { "project", "repo", "global", "userProject", "userRepo", "team" }, true, new[] { "global", "userRepo", "userProject", "repo", "project" })] // known ones, lowest precedence first
    [InlineData(2, false, new[] { "global", "repo", "project" }, false, new[] { "repo", "project" })] // the store is off (serve --no-store, store.enabled: false)
    [InlineData(1, true, new[] { "global", "repo", "project" }, false, new[] { "repo", "project" })]  // a v1 server never offers store layers
    [InlineData(1, false, null, false, new[] { "repo", "project" })]
    public void Given_an_initialize_answer_When_mapped_Then_store_layers_need_a_v2_server_with_the_store_on(
        int protocolVersion, bool storeLayers, string[]? layers, bool expectedStoreLayers, string[] expectedLayers)
    {
        InitializeResult result = new()
        {
            ProtocolVersion = protocolVersion,
            Capabilities = new ServerCapabilities { StoreLayers = storeLayers, Layers = layers is null ? null : [.. layers] },
        };

        JObject json = HostCapabilities.ToJson(result)!;

        ((bool)json["storeLayers"]!).ShouldBe(expectedStoreLayers);
        json["layers"]!.Select(l => (string?)l).ShouldBe(expectedLayers);
    }

    [Fact]
    public void Given_no_server_yet_When_mapped_Then_there_are_no_capabilities() =>
        HostCapabilities.ToJson(null).ShouldBeNull();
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
    [InlineData("SR5000", true)]
    [InlineData("SR8999", true)]
    [InlineData("SR0000", false)]
    [InlineData("SR9000", false)]
    [InlineData("SR9999", false)]
    [InlineData("CS0168", false)]
    [InlineData("SR12345", false)]
    [InlineData(null, false)]
    public void Given_a_code_When_checked_Then_only_rule_ids_count(string? code, bool expected) =>
        SagaroDiagnostic.IsRuleId(code).ShouldBe(expected);

    [Theory]
    [InlineData(" sr0002 ", "Don't use DateTime.Now", "SR0002")]
    [InlineData(null, StoreMessage, "SR4001")]
    [InlineData("CA1822", "Mark members as static", null)]
    [InlineData("SR9999", "SR0009-broken.yaml: 'match' is empty", null)]
    public void Given_an_Error_List_entry_When_read_Then_the_rule_id_comes_from_the_code_else_the_message(string? code, string message, string? expected) =>
        SagaroDiagnostic.RuleIdOf(code, message).ShouldBe(expected);

    [Theory]
    [InlineData(StoreMessage, "repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml")]
    [InlineData("Use IsBlank()", null)]
    public void Given_a_message_When_read_Then_only_a_store_rule_has_a_store_path(string message, string? expected) =>
        SagaroDiagnostic.StorePathOf(message).ShouldBe(expected);
}
