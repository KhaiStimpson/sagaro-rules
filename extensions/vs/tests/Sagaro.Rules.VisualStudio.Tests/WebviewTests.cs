using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Host.Webview;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class ThemeMapperTests
{
    [Theory]
    [InlineData(0x1F, 0x1F, 0x1F, GaugeTheme.Dark)]   // VS Dark tool window
    [InlineData(0x00, 0x00, 0x00, GaugeTheme.Dark)]   // High Contrast #1 / Black
    [InlineData(0x25, 0x25, 0x26, GaugeTheme.Dark)]   // VS 2019-style dark
    [InlineData(0xF5, 0xF5, 0xF5, GaugeTheme.Light)]  // VS Light / Blue
    [InlineData(0xFF, 0xFF, 0xFF, GaugeTheme.Light)]  // High Contrast White
    [InlineData(0xCC, 0xD5, 0xF0, GaugeTheme.Light)]  // Blue (Extra Contrast)
    [InlineData(0x60, 0x60, 0x60, GaugeTheme.Dark)]   // a mid-dark custom theme
    public void Given_a_tool_window_background_When_mapped_Then_the_nearest_Gauge_theme_is_picked(byte r, byte g, byte b, GaugeTheme expected) =>
        ThemeMapper.FromBackground(r, g, b).ShouldBe(expected);

    [Fact]
    public void Given_a_theme_When_its_background_is_read_Then_it_is_Gauge_bg_0()
    {
        ThemeMapper.BackgroundOf(GaugeTheme.Dark).ShouldBe(((byte)0x18, (byte)0x18, (byte)0x18));
        ThemeMapper.BackgroundOf(GaugeTheme.Light).ShouldBe(((byte)0xFF, (byte)0xFF, (byte)0xFF));
        ThemeMapper.BackgroundHexOf(GaugeTheme.Dark).ShouldBe("#181818");
        ThemeMapper.ToWire(GaugeTheme.Light).ShouldBe("light");
    }
}

public sealed class WebviewPageTests
{
    [Fact]
    public void Given_a_theme_and_a_nonce_When_the_page_is_built_Then_it_has_the_theme_and_a_strict_CSP()
    {
        string html = WebviewPage.Build(GaugeTheme.Light, "abc123==");

        html.ShouldContain("<html lang=\"en\" data-theme=\"light\">");
        html.ShouldContain("script-src 'nonce-abc123=='");
        html.ShouldContain("default-src 'none'");
        html.ShouldNotContain("unsafe-inline");
        html.ShouldNotContain("unsafe-eval");
        html.ShouldContain("<script nonce=\"abc123==\" src=\"https://sagaro-rules.local/webview.js\"></script>");
        html.ShouldContain("href=\"https://sagaro-rules.local/webview.css\"");
        html.ShouldContain("<body class=\"g-root\">");
        html.ShouldContain("<div id=\"app\"></div>");
    }

    [Fact]
    public void Given_two_nonces_When_made_Then_they_differ_and_are_16_bytes_of_base64()
    {
        string a = WebviewPage.NewNonce();
        string b = WebviewPage.NewNonce();

        a.ShouldNotBe(b);
        Convert.FromBase64String(a).Length.ShouldBe(16);
    }
}

public sealed class InitialStateBuilderTests
{
    [Fact]
    public void Given_everything_Then_the_state_has_the_bridge_shape()
    {
        ServerSnapshot server = new ServerSnapshot(ServerStatus.Loading).Apply("sagaro/progress", JObject.Parse("""{ "stage": "load", "message": "Loading", "done": 1, "total": 2 }"""));

        JObject state = InitialStateBuilder.Build(
            Views.Discovery(),
            GaugeTheme.Dark,
            @"C:\repo",
            [new ProjectInfo("Shop.Web", @"C:\repo\src\Shop.Web\Shop.Web.csproj"), new ProjectInfo("Contoso.Orders", @"C:\repo\Contoso.Orders.csproj")],
            server,
            JObject.Parse("""{ "draft": { "id": "SR0001" } }"""),
            JObject.Parse("""{ "storeLayers": true, "layers": ["global", "repo"] }"""));

        ((string?)state["view"]!["view"]).ShouldBe("discovery");
        ((string?)state["theme"]).ShouldBe("dark");
        ((string?)state["workspaceRoot"]).ShouldBe(@"C:\repo");
        state["projects"]!.Select(p => (string?)p["name"]).ShouldBe(["Contoso.Orders", "Shop.Web"]);
        ((string?)state["projects"]![1]!["path"]).ShouldBe(@"C:\repo\src\Shop.Web\Shop.Web.csproj");
        ((string?)state["server"]!["status"]).ShouldBe("loading");
        ((int)state["server"]!["progress"]!["total"]!).ShouldBe(2);
        ((string?)state["persisted"]!["draft"]!["id"]).ShouldBe("SR0001");
        ((bool)state["capabilities"]!["storeLayers"]!).ShouldBeTrue();
        state["capabilities"]!["layers"]!.Select(l => (string?)l).ShouldBe(["global", "repo"]);
    }

    [Fact]
    public void Given_nothing_optional_Then_optional_fields_are_absent()
    {
        JObject state = InitialStateBuilder.Build(Views.CreateRule(), GaugeTheme.Light, null, null, null, JValue.CreateNull());

        state.Properties().Select(p => p.Name).ShouldBe(["view", "theme"]);
        ((string?)state["view"]!["mode"]).ShouldBe("create");
    }

    [Fact]
    public void Given_a_solution_file_When_its_workspace_root_is_read_Then_it_is_its_folder() =>
        InitialStateBuilder.WorkspaceRootOf(@"C:\nowhere-sagaro\Shop.sln").ShouldBe(@"C:\nowhere-sagaro");
}

public sealed class ViewsTests
{
    private const string Selection = "        if (string.IsNullOrWhiteSpace(customer.Name))\r\n            return;   \r\n";

    [Fact]
    public void Given_a_selection_Then_it_lands_in_the_Before_box_with_its_context()
    {
        JObject view = Views.CreateRuleFromSelection(Selection, @"C:\repo\A.cs", new LspPosition(6, 8));

        ((string?)view["view"]).ShouldBe("ruleEditor");
        ((string?)view["mode"]).ShouldBe("create");
        ((string?)view["example"]!["before"]).ShouldBe("if (string.IsNullOrWhiteSpace(customer.Name))\n    return;");
        ((string?)view["example"]!["context"]!["path"]).ShouldBe(@"C:\repo\A.cs");
        ((int)view["example"]!["context"]!["position"]!["line"]!).ShouldBe(6);
        ((int)view["example"]!["context"]!["position"]!["character"]!).ShouldBe(8);
        view["example"]!["after"].ShouldBeNull();
        ((string?)view["draft"]!["examples"]!["bad"]).ShouldBe((string?)view["example"]!["before"]);
    }

    [Fact]
    public void Given_a_generalized_draft_Then_it_is_the_draft()
    {
        JObject draft = JObject.Parse("""{ "title": "Don't use string.IsNullOrWhiteSpace(...)", "match": "string.IsNullOrWhiteSpace($value:string$)" }""");

        JObject view = Views.CreateRuleFromSelection(Selection, @"C:\repo\A.cs", new LspPosition(6, 8), draft);

        ((string?)view["draft"]!["match"]).ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        view["draft"]!["examples"].ShouldBeNull();
        ((string?)view["example"]!["before"]).ShouldNotBeNull();
    }

    [Fact]
    public void Given_no_file_Then_there_is_no_context() =>
        Views.CreateRuleFromSelection("DateTime.Now", null, null)["example"]!["context"].ShouldBeNull();

    [Fact]
    public void Given_an_empty_selection_Then_it_is_a_blank_create() =>
        Views.CreateRuleFromSelection("   \r\n", null, null).Properties().Select(p => p.Name).ShouldBe(["view", "mode"]);

    [Fact]
    public void Given_a_view_When_captioned_Then_the_caption_names_it()
    {
        Views.CaptionOf(Views.Discovery()).ShouldBe("Sagaro Rules: Rule suggestions");
        Views.CaptionOf(Views.CreateRule()).ShouldBe("Sagaro Rules: New rule");
        Views.CaptionOf(new JObject { ["view"] = "ruleEditor", ["mode"] = "edit", ["draft"] = new JObject { ["id"] = "SR0004" } })
            .ShouldBe("Sagaro Rules: Edit SR0004");
        Views.CaptionOf(new JObject { ["view"] = "ruleEditor", ["mode"] = "edit", ["rulePath"] = @"C:\repo\.sagaro\rules\SR0004.yaml" })
            .ShouldBe("Sagaro Rules: Edit SR0004.yaml");
    }

    [Fact]
    public void Given_a_listProjects_result_When_parsed_Then_only_complete_projects_are_kept()
    {
        IReadOnlyList<ProjectInfo> projects = ProjectInfo.ParseList(JObject.Parse(
            """{ "projects": [ { "name": "Shop.Core", "path": "C:/src/Shop.Core/Shop.Core.csproj" }, { "name": "NoPath" }, 3 ] }"""));

        projects.Select(p => (p.Name, p.Path)).ShouldBe([("Shop.Core", "C:/src/Shop.Core/Shop.Core.csproj")]);
        ProjectInfo.ParseList(null).ShouldBeEmpty();
    }
}

public sealed class ServerSnapshotTests
{
    [Fact]
    public void Given_each_status_When_shown_Then_it_has_its_own_text()
    {
        new ServerSnapshot(ServerStatus.Starting).ToStatusText().ShouldBe("Sagaro Rules: starting the server…");
        new ServerSnapshot(ServerStatus.Loading).ToStatusText().ShouldBe("Sagaro Rules: loading the solution…");
        new ServerSnapshot(ServerStatus.Failed, "it broke").ToStatusText().ShouldBe("Sagaro Rules: it broke");
        ServerSnapshot.Stopped.ToStatusText().ShouldBe("Sagaro Rules: server stopped");
        new ServerSnapshot(ServerStatus.Ready, workspaceLoaded: JObject.Parse("""{ "projectCount": 1 }""")).ToStatusText()
            .ShouldBe("Sagaro Rules: ready (1 project)");
    }

    [Fact]
    public void Given_another_notification_When_applied_Then_the_snapshot_is_unchanged()
    {
        ServerSnapshot snapshot = new(ServerStatus.Ready);

        snapshot.Apply("sagaro/rulesChanged", new JObject()).ShouldBeSameAs(snapshot);
    }

    [Fact]
    public void Given_a_ready_server_When_progress_arrives_Then_it_stays_ready()
    {
        ServerSnapshot snapshot = new ServerSnapshot(ServerStatus.Ready).Apply("sagaro/progress", JObject.Parse("""{ "stage": "warm", "message": "Compiling" }"""));

        snapshot.Status.ShouldBe(ServerStatus.Ready);
    }
}
