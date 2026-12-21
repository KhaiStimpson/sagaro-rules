using Sagaro.Rules.VisualStudio.Host.Webview;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class WebviewResourcesTests
{
    private const string Folder = @"C:\ext\webview";

    [Theory]
    [InlineData("https://sagaro-rules.local/index.html")]
    [InlineData("https://sagaro-rules.local/")]
    [InlineData("https://SAGARO-RULES.local/index.html?x=1#y")]
    public void Given_the_page_URL_When_resolved_Then_the_page_is_generated(string uri)
    {
        WebviewResource resource = WebviewResources.Resolve(uri, Folder);

        resource.Kind.ShouldBe(WebviewResourceKind.Page);
        resource.ContentType.ShouldBe("text/html; charset=utf-8");
        WebviewPage.PageUrl.ShouldBe("https://sagaro-rules.local/index.html");
    }

    [Theory]
    [InlineData("https://sagaro-rules.local/webview.js", @"C:\ext\webview\webview.js", "text/javascript; charset=utf-8")]
    [InlineData("https://sagaro-rules.local/webview.css?v=2", @"C:\ext\webview\webview.css", "text/css; charset=utf-8")]
    public void Given_the_bundle_or_stylesheet_When_resolved_Then_it_comes_from_the_webview_folder(string uri, string path, string contentType)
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
    public void Given_any_other_URL_When_resolved_Then_it_is_not_found(string uri) =>
        WebviewResources.Resolve(uri, Folder).Kind.ShouldBe(WebviewResourceKind.NotFound);

    [Fact]
    public void Given_the_request_filter_When_read_Then_it_covers_the_whole_origin() =>
        WebviewResources.RequestFilter.ShouldBe("https://sagaro-rules.local/*");
}
