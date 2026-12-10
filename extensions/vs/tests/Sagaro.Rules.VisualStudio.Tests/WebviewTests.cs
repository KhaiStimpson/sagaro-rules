using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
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
    public void FromBackground_picks_the_nearest_Gauge_theme(byte r, byte g, byte b, GaugeTheme expected) =>
        ThemeMapper.FromBackground(r, g, b).ShouldBe(expected);

    [Fact]
    public void Background_is_Gauge_bg_0()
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
    public void The_page_sets_the_theme_and_a_strict_CSP_with_the_nonce()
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
    public void Nonces_are_fresh_base64()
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
            JObject.Parse("""{ "draft": { "id": "SR0001" } }"""));

        ((string?)state["view"]!["view"]).ShouldBe("discovery");
        ((string?)state["theme"]).ShouldBe("dark");
        ((string?)state["workspaceRoot"]).ShouldBe(@"C:\repo");
        state["projects"]!.Select(p => (string?)p["name"]).ShouldBe(["Contoso.Orders", "Shop.Web"]);
        ((string?)state["projects"]![1]!["path"]).ShouldBe(@"C:\repo\src\Shop.Web\Shop.Web.csproj");
        ((string?)state["server"]!["status"]).ShouldBe("loading");
        ((int)state["server"]!["progress"]!["total"]!).ShouldBe(2);
        ((string?)state["persisted"]!["draft"]!["id"]).ShouldBe("SR0001");
    }

    [Fact]
    public void Given_nothing_optional_Then_optional_fields_are_absent()
    {
        JObject state = InitialStateBuilder.Build(Views.CreateRule(), GaugeTheme.Light, null, null, null, JValue.CreateNull());

        state.Properties().Select(p => p.Name).ShouldBe(["view", "theme"]);
        ((string?)state["view"]!["mode"]).ShouldBe("create");
    }

    [Fact]
    public void WorkspaceRoot_of_a_solution_is_its_folder() =>
        InitialStateBuilder.WorkspaceRootOf(@"C:\nowhere-sagaro\Shop.sln").ShouldBe(@"C:\nowhere-sagaro");
}

public sealed class ViewsTests
{
    [Fact]
    public void Given_a_selection_Then_it_prefills_the_before_box_and_the_bad_example()
    {
        JObject view = Views.CreateRuleFromSelection("        if (string.IsNullOrWhiteSpace(customer.Name))\r\n            return;   \r\n", @"C:\repo\A.cs");

        ((string?)view["view"]).ShouldBe("ruleEditor");
        ((string?)view["mode"]).ShouldBe("create");
        ((string?)view["before"]).ShouldBe("if (string.IsNullOrWhiteSpace(customer.Name))\n    return;");
        ((string?)view["draft"]!["examples"]!["bad"]).ShouldBe((string?)view["before"]);
        ((string?)view["sourcePath"]).ShouldBe(@"C:\repo\A.cs");
    }

    [Fact]
    public void Given_an_empty_selection_Then_it_is_a_blank_create() =>
        Views.CreateRuleFromSelection("   \r\n", null).Properties().Select(p => p.Name).ShouldBe(["view", "mode"]);

    [Fact]
    public void Captions_follow_the_view()
    {
        Views.CaptionOf(Views.Discovery()).ShouldBe("Sagaro Rules: Suggestions");
        Views.CaptionOf(Views.CreateRule()).ShouldBe("Sagaro Rules: Rule Editor");
    }
}

public sealed class ServerSnapshotTests
{
    [Fact]
    public void Status_text_covers_every_status()
    {
        new ServerSnapshot(ServerStatus.Starting).ToStatusText().ShouldBe("Sagaro Rules: starting the server…");
        new ServerSnapshot(ServerStatus.Loading).ToStatusText().ShouldBe("Sagaro Rules: loading the solution…");
        new ServerSnapshot(ServerStatus.Failed, "it broke").ToStatusText().ShouldBe("Sagaro Rules: it broke");
        ServerSnapshot.Stopped.ToStatusText().ShouldBe("Sagaro Rules: server stopped");
        new ServerSnapshot(ServerStatus.Ready, workspaceLoaded: JObject.Parse("""{ "projectCount": 1 }""")).ToStatusText()
            .ShouldBe("Sagaro Rules: ready (1 project)");
    }

    [Fact]
    public void Other_notifications_leave_the_snapshot_alone()
    {
        ServerSnapshot snapshot = new(ServerStatus.Ready);

        snapshot.Apply("sagaro/rulesChanged", new JObject()).ShouldBeSameAs(snapshot);
    }

    [Fact]
    public void Progress_after_ready_keeps_ready()
    {
        ServerSnapshot snapshot = new ServerSnapshot(ServerStatus.Ready).Apply("sagaro/progress", JObject.Parse("""{ "stage": "warm", "message": "Compiling" }"""));

        snapshot.Status.ShouldBe(ServerStatus.Ready);
    }
}
