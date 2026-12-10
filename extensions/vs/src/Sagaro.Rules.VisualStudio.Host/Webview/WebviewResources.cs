namespace Sagaro.Rules.VisualStudio.Host.Webview;

/// <summary>What a request to <see cref="WebviewPage.Origin"/> resolves to.</summary>
public enum WebviewResourceKind
{
    /// <summary>Not ours to serve: answer 404.</summary>
    NotFound,

    /// <summary>The generated page (<see cref="WebviewPage.Build"/>).</summary>
    Page,

    /// <summary>A file from the extension's <c>webview/</c> folder.</summary>
    File,
}

/// <summary>A resolved request: what to serve and its Content-Type.</summary>
public sealed class WebviewResource
{
    private WebviewResource(WebviewResourceKind kind, string? filePath, string? contentType)
    {
        Kind = kind;
        FilePath = filePath;
        ContentType = contentType;
    }

    public static WebviewResource NotFound { get; } = new(WebviewResourceKind.NotFound, null, null);

    public WebviewResourceKind Kind { get; }

    /// <summary>For <see cref="WebviewResourceKind.File"/>: the full path in the webview folder.</summary>
    public string? FilePath { get; }

    public string? ContentType { get; }

    public static WebviewResource Page() => new(WebviewResourceKind.Page, null, "text/html; charset=utf-8");

    public static WebviewResource File(string path, string contentType) => new(WebviewResourceKind.File, path, contentType);
}

/// <summary>
/// Serves the webview from <see cref="WebviewPage.Origin"/> through WebView2's <c>WebResourceRequested</c> (filter
/// <c>https://sagaro-rules.local/*</c>; no folder mapping, whose requests never reach that event). Only three paths
/// exist: the generated page, and the bundle and stylesheet from the extension's <c>webview/</c> folder. Anything else,
/// another origin, or a path trying to leave the folder is <see cref="WebviewResource.NotFound"/>.
/// </summary>
public static class WebviewResources
{
    public const string RequestFilter = WebviewPage.Origin + "/*";

    private static readonly Dictionary<string, string> Files = new(StringComparer.Ordinal)
    {
        ["/webview.js"] = "text/javascript; charset=utf-8",
        ["/webview.css"] = "text/css; charset=utf-8",
    };

    public static WebviewResource Resolve(string requestUri, string webviewFolder)
    {
        if (!Uri.TryCreate(requestUri, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, WebviewPage.HostName, StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort)
        {
            return WebviewResource.NotFound;
        }

        string path = uri.AbsolutePath; // query and fragment are ignored
        if (path is "/" or "/index.html")
        {
            return WebviewResource.Page();
        }

        return Files.TryGetValue(path, out string? contentType)
            ? WebviewResource.File(Path.Combine(webviewFolder, path.TrimStart('/')), contentType)
            : WebviewResource.NotFound;
    }
}
