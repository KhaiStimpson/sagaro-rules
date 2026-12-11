using System.Text;
using System.Windows.Controls;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Host.Webview;
using Sagaro.Rules.VisualStudio.Ide;
using Drawing = System.Drawing;

namespace Sagaro.Rules.VisualStudio.ToolWindow;

/// <summary>
/// WebView2 hosting the shared Gauge webview (extensions/webview/README.md, "Hosting it"): everything on
/// https://sagaro-rules.local/ is served from WebResourceRequested (see WebviewResources): the generated page (theme and
/// CSP nonce baked in) and webview.js/css from the VSIX's webview/ folder; and
/// <see cref="BridgeRouter"/> carries messages between the page and the server.
/// </summary>
internal sealed class WebviewControl : UserControl, IBridgeHost, IDisposable
{
    private readonly SagaroRulesPackage _package;
    private readonly ServerHost _server;
    private readonly WebView2 _webView;
    private readonly BridgeRouter _router;
    private GaugeTheme _theme;
    private IReadOnlyList<ProjectInfo> _projects = [];
    private bool _initialized;
    private bool _disposed;

    public WebviewControl(SagaroRulesPackage package)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _package = package;
        _server = package.Server;
        _theme = VsTheme.Current();
        _webView = new WebView2
        {
            DefaultBackgroundColor = ToDrawingColor(_theme),
            CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = UserDataFolder },
        };
        Content = _webView;
        _router = new BridgeRouter(_server.Session, this, PostToPage);

        _server.Notification += OnServerNotification;
        _server.SnapshotChanged += OnSnapshotChanged;
        _server.Initialized += OnServerNotification;
        VSColorTheme.ThemeChanged += OnThemeChanged;
        Loaded += (_, _) => _package.JoinableTaskFactory.RunAsync(InitializeAsync).Task.FileAndForget("SagaroRules/WebviewInit");
    }

    /// <summary>
    /// %LOCALAPPDATA%\Sagaro\Rules\WebView2: Sagaro app data lives under %LOCALAPPDATA%\Sagaro\&lt;Product&gt; (app standard §6),
    /// never under the VS install or the extension folder. Starts fresh: the old %LOCALAPPDATA%\SagaroRules folder is left alone.
    /// </summary>
    public static string UserDataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sagaro", "Rules", "WebView2");

    public static string WebviewFolder => Path.Combine(SagaroRulesPackage.InstallDirectory, "webview");

    public void Navigate(JObject view)
    {
        // Not ready yet: the page picks the package's RequestedView up in getInitialState.
        _router.Notify(Host.Protocol.ProtocolNames.HostNavigate, view);
    }

    public JObject GetInitialState() => InitialStateBuilder.Build(
        _package.RequestedView,
        _theme,
        InitialStateBuilder.WorkspaceRootOf(_server.Workspace),
        _server.ServerProjects ?? _projects, // the server's list (listProjects) once loaded, else the solution's
        _server.Snapshot,
        _server.PersistedState,
        _server.Capabilities);

    public Task RestartServerAsync() => _server.RestartAsync();

    public void OpenLocation(string path, LspRange? range) =>
        VsDocuments.OpenAsync(_package, path, range).FileAndForget("SagaroRules/OpenLocation");

    public void ShowInfo(string message, string kind)
    {
        _package.Log.WriteLine($"[{kind}] {message}");
        VsStatusBar.SetTextAsync("Sagaro Rules: " + message).FileAndForget("SagaroRules/ShowInfo");
    }

    public void SetState(JToken? state) => _server.PersistedState = state;

    public void RuleCreated(IReadOnlyList<string> projectsToReload) =>
        _server.Touch.TouchAsync(projectsToReload).FileAndForget("SagaroRules/TouchProjects");

    public void DismissalFileCreated(IReadOnlyList<string> projectsToReload) =>
        _server.Touch.TouchAsync(projectsToReload).FileAndForget("SagaroRules/TouchProjects");

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _server.Notification -= OnServerNotification;
        _server.SnapshotChanged -= OnSnapshotChanged;
        _server.Initialized -= OnServerNotification;
        VSColorTheme.ThemeChanged -= OnThemeChanged;
        _router.Reset();
        _webView.Dispose();
    }

    private static Drawing.Color ToDrawingColor(GaugeTheme theme)
    {
        (byte red, byte green, byte blue) = ThemeMapper.BackgroundOf(theme);
        return Drawing.Color.FromArgb(255, red, green, blue);
    }

    private async Task InitializeAsync()
    {
        if (_initialized || _disposed)
        {
            return;
        }

        _initialized = true;
        _projects = await VsSolution.GetProjectsAsync();
        await _package.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        try
        {
            Directory.CreateDirectory(UserDataFolder);
            await _webView.EnsureCoreWebView2Async();
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _package.Log.WriteLine("WebView2 couldn't start: " + ex.Message);
            Content = new TextBlock { Text = "Sagaro Rules needs the Microsoft Edge WebView2 runtime: " + ex.Message, Margin = new System.Windows.Thickness(12) };
            return;
        }

        CoreWebView2 core = _webView.CoreWebView2;
        CoreWebView2Settings settings = core.Settings;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
#if DEBUG
        settings.AreDevToolsEnabled = true;
#else
        settings.AreDevToolsEnabled = false;
#endif

        // Everything on the origin is served from WebResourceRequested (no SetVirtualHostNameToFolderMapping: requests
        // to a folder-mapped host are answered from the folder and never reach the event, so the page 404'd).
        core.AddWebResourceRequestedFilter(WebviewResources.RequestFilter, CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += OnWebMessageReceived;
        core.ProcessFailed += (_, e) => _package.Log.WriteLine($"WebView2 process failed: {e.ProcessFailedKind}");
        core.Navigate(WebviewPage.PageUrl);
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        CoreWebView2Environment environment = _webView.CoreWebView2.Environment;
        WebviewResource resource = WebviewResources.Resolve(e.Request.Uri, WebviewFolder);
        Stream? body = null;
        try
        {
            body = resource.Kind switch
            {
                WebviewResourceKind.Page => new MemoryStream(Encoding.UTF8.GetBytes(WebviewPage.Build(_theme, WebviewPage.NewNonce()))),
                WebviewResourceKind.File when File.Exists(resource.FilePath) => new MemoryStream(File.ReadAllBytes(resource.FilePath)),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _package.Log.WriteLine($"Couldn't read {resource.FilePath}: {ex.Message}");
        }

        if (body is null)
        {
            _package.Log.WriteLine($"Webview asked for {e.Request.Uri}: not found (webview folder: {WebviewFolder}).");
            e.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store");
            return;
        }

        e.Response = environment.CreateWebResourceResponse(body, 200, "OK", $"Content-Type: {resource.ContentType}\r\nCache-Control: no-store");
    }
    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!e.Uri.StartsWith(WebviewPage.Origin + "/", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true; // the UI never leaves its own page
            return;
        }

        _router.Reset(); // a (re)load: wait for "ready" again
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(WebviewPage.Origin + "/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string json = e.WebMessageAsJson;
        _package.JoinableTaskFactory.RunAsync(() => _router.HandleMessageAsync(json)).Task.FileAndForget("SagaroRules/Bridge");
    }

    private void PostToPage(string json) =>
        _package.JoinableTaskFactory.RunAsync(async () =>
        {
            await _package.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (!_disposed)
            {
                _webView.CoreWebView2?.PostWebMessageAsJson(json);
            }
        }).Task.FileAndForget("SagaroRules/PostToPage");

    private void OnServerNotification(object? sender, ServerNotificationEventArgs e) => _router.Notify(e.Method, e.Parameters);

    private void OnSnapshotChanged(object? sender, SnapshotChangedEventArgs e)
    {
        if (!e.ProcessLevel)
        {
            return; // the UI derives loading/ready/failed from sagaro/* notifications itself
        }

        JObject status = new() { ["status"] = ServerSnapshot.ToWire(e.Snapshot.Status) };
        if (e.Snapshot.Message is not null)
        {
            status["message"] = e.Snapshot.Message;
        }

        _router.Notify(Host.Protocol.ProtocolNames.HostServerStatus, status);
        if (e.Snapshot.Status == ServerStatus.Starting)
        {
            _package.JoinableTaskFactory.RunAsync(async () => _projects = await VsSolution.GetProjectsAsync()).Task.FileAndForget("SagaroRules/Projects");
        }
    }

    private void OnThemeChanged(ThemeChangedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        GaugeTheme theme = VsTheme.Current();
        if (theme == _theme)
        {
            return;
        }

        _theme = theme;
        _webView.DefaultBackgroundColor = ToDrawingColor(theme);
        _router.Notify(Host.Protocol.ProtocolNames.HostThemeChanged, new JObject { ["theme"] = ThemeMapper.ToWire(theme) });
    }
}
