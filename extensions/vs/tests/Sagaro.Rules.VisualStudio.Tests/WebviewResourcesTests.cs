using Sagaro.Rules.VisualStudio.Host.Projects;
using Sagaro.Rules.VisualStudio.Host.Webview;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class WebviewResourcesTests
{
    private const string Folder = @"C:\ext\webview";

    [Theory]
    [InlineData("https://sagaro-rules.local/index.html")]
    [InlineData("https://sagaro-rules.local/")]
    [InlineData("https://SAGARO-RULES.local/index.html?x=1#y")]
    public void The_page_is_generated(string uri)
    {
        WebviewResource resource = WebviewResources.Resolve(uri, Folder);

        resource.Kind.ShouldBe(WebviewResourceKind.Page);
        resource.ContentType.ShouldBe("text/html; charset=utf-8");
        WebviewPage.PageUrl.ShouldBe("https://sagaro-rules.local/index.html");
    }

    [Theory]
    [InlineData("https://sagaro-rules.local/webview.js", @"C:\ext\webview\webview.js", "text/javascript; charset=utf-8")]
    [InlineData("https://sagaro-rules.local/webview.css?v=2", @"C:\ext\webview\webview.css", "text/css; charset=utf-8")]
    public void The_bundle_and_stylesheet_come_from_the_webview_folder(string uri, string path, string contentType)
    {
        WebviewResource resource = WebviewResources.Resolve(uri, Folder);

        resource.Kind.ShouldBe(WebviewResourceKind.File);
        resource.FilePath.ShouldBe(path);
        resource.ContentType.ShouldBe(contentType);
    }

    [Theory]
    [InlineData("https://sagaro-rules.local/webview.js.map")]
    [InlineData("https://sagaro-rules.local/../extension.vsixmanifest")]
    [InlineData("https://sagaro-rules.local/%2e%2e/server/sagaro-rules.dll")]
    [InlineData("https://sagaro-rules.local/sub/webview.js")]
    [InlineData("https://sagaro-rules.local/WEBVIEW.JS")]
    [InlineData("http://sagaro-rules.local/index.html")]
    [InlineData("https://sagaro-rules.local:8443/index.html")]
    [InlineData("https://example.com/webview.js")]
    [InlineData("not a uri")]
    public void Everything_else_is_not_found(string uri) =>
        WebviewResources.Resolve(uri, Folder).Kind.ShouldBe(WebviewResourceKind.NotFound);

    [Fact]
    public void The_filter_covers_the_whole_origin() =>
        WebviewResources.RequestFilter.ShouldBe("https://sagaro-rules.local/*");
}

public sealed class SolutionStartDecisionTests
{
    private sealed class Tree(params string[] directories) : IDirectoryProbe
    {
        public bool DirectoryExists(string path) => directories.Contains(path, StringComparer.OrdinalIgnoreCase);

        public bool PathExists(string path) => DirectoryExists(path);

        public IEnumerable<string> GetDirectories(string path) =>
            directories.Where(d => string.Equals(Path.GetDirectoryName(d), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Tree Bookings = new(@"C:\repo\.git", @"C:\repo\samples", @"C:\repo\samples\Bookings", @"C:\repo\samples\Bookings\.sagaro");

    [Fact]
    public void A_slnx_whose_folder_has_a_sagaro_folder_starts() =>
        AutoStartPolicy.Decide(@"C:\repo\samples\Bookings\Bookings.slnx", null, AutoStartMode.WhenRulesFolderExists, Bookings)
            .ShouldBe(SolutionStartAction.Start);

    [Fact]
    public void An_open_folder_with_a_sagaro_folder_starts() =>
        AutoStartPolicy.Decide(@"C:\repo\samples\Bookings", null, AutoStartMode.WhenRulesFolderExists, Bookings)
            .ShouldBe(SolutionStartAction.Start);

    [Fact]
    public void The_same_workspace_already_running_is_not_started_twice() =>
        AutoStartPolicy.Decide(@"C:\repo\samples\Bookings\Bookings.slnx", @"c:\REPO\samples\Bookings\Bookings.slnx", AutoStartMode.Always, Bookings)
            .ShouldBe(SolutionStartAction.AlreadyRunning);

    [Fact]
    public void Another_workspace_running_starts_the_new_one() =>
        AutoStartPolicy.Decide(@"C:\repo\samples\Bookings\Bookings.slnx", @"C:\other\Other.sln", AutoStartMode.WhenRulesFolderExists, Bookings)
            .ShouldBe(SolutionStartAction.Start);

    [Fact]
    public void A_solution_without_rules_is_skipped_by_default() =>
        AutoStartPolicy.Decide(@"C:\elsewhere\App.sln", null, AutoStartMode.WhenRulesFolderExists, new Tree(@"C:\elsewhere"))
            .ShouldBe(SolutionStartAction.SkippedByPolicy);

    [Fact]
    public void No_workspace_does_nothing() =>
        AutoStartPolicy.Decide(null, null, AutoStartMode.Always, Bookings).ShouldBe(SolutionStartAction.NoWorkspace);
}
