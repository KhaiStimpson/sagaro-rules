using System.Runtime.InteropServices;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Ide;
using Sagaro.Rules.VisualStudio.ToolWindow;
using SolutionEvents = Microsoft.VisualStudio.Shell.Events.SolutionEvents;

namespace Sagaro.Rules.VisualStudio;

/// <summary>
/// The Sagaro Rules package: loads in the background once a solution exists, owns the server (<see cref="ServerHost"/>),
/// the commands and the WebView2 tool window. All rule logic lives in the server; this is a thin UI over it.
/// </summary>
[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
[ProvideBindingPath] // Sagaro.Rules.VisualStudio.Host.dll sits next to the package assembly
[ProvideMenuResource("Menus.ctmenu", 1)]
[ProvideToolWindow(typeof(SagaroToolWindow), Style = VsDockStyle.Tabbed, Window = ToolWindowGuids80.SolutionExplorer, Orientation = ToolWindowOrientation.Right)]
[ProvideOptionPage(typeof(SagaroOptionsPage), "Sagaro Rules", "General", 0, 0, supportsAutomation: true)]
[ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExistsAndFullyLoaded_string, PackageAutoLoadFlags.BackgroundLoad)]
[Guid(PackageGuids.PackageString)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Package is IDisposable through its base; _server is disposed in Dispose(bool).")]
public sealed class SagaroRulesPackage : AsyncPackage
{
    private ServerHost? _server;
    private UIContext? _solutionLoaded;
    private JObject _requestedView = Views.Discovery();

    /// <summary>The folder the extension is installed in (holds server/, webview/, schema/).</summary>
    public static string InstallDirectory { get; } =
        Path.GetDirectoryName(typeof(SagaroRulesPackage).Assembly.Location) ?? AppDomain.CurrentDomain.BaseDirectory;

    internal SagaroOptionsPage Options { get; private set; } = new();

    internal VsOutputLog Log { get; } = new();

    internal ServerHost Server => _server ?? throw new InvalidOperationException("The Sagaro Rules package hasn't initialized.");

    /// <summary>The view the tool window should show next (read by <c>getInitialState</c>).</summary>
    internal JObject RequestedView => (JObject)_requestedView.DeepClone();

    public override IVsAsyncToolWindowFactory? GetAsyncToolWindowFactory(Guid toolWindowType) =>
        toolWindowType == typeof(SagaroToolWindow).GUID ? this : null;

    /// <summary>Shows the tool window on <paramref name="view"/> (a bridge ViewState) and starts the server if needed.</summary>
    internal async Task ShowViewAsync(JObject view)
    {
        _requestedView = (JObject)view.DeepClone();
        await JoinableTaskFactory.SwitchToMainThreadAsync(DisposalToken);
        ToolWindowPane? pane = await ShowToolWindowAsync(typeof(SagaroToolWindow), 0, create: true, DisposalToken);
        if (pane is SagaroToolWindow window)
        {
            window.Navigate(view);
        }

        await Server.EnsureStartedAsync();
    }

    protected override string GetToolWindowTitle(Type toolWindowType, int id) => Views.SuggestionsCaption;

    protected override Task<object?> InitializeToolWindowAsync(Type toolWindowType, int id, CancellationToken cancellationToken) =>
        Task.FromResult<object?>(this);

    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
        await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
        Options = (SagaroOptionsPage)GetDialogPage(typeof(SagaroOptionsPage));
        await Log.InitializeAsync(this, cancellationToken);
        Log.WriteLine($"Sagaro Rules extension loaded from {InstallDirectory}");
        _server = new ServerHost(this, Log);

        await SagaroCommands.InitializeAsync(this);

        // Start on "solution exists and fully loaded", the context this package auto-loads on. The package loads in the
        // background after that context activates, so a solution-opened event has usually fired already: check the
        // context now, then follow it for later solutions. (Listening only to OnAfterOpenSolution missed the first one.)
        _solutionLoaded = KnownUIContexts.SolutionExistsAndFullyLoadedContext;
        _solutionLoaded.UIContextChanged += OnSolutionLoadedChanged;
        SolutionEvents.OnBeforeCloseSolution += OnBeforeCloseSolution;
        if (_solutionLoaded.IsActive)
        {
            JoinableTaskFactory.RunAsync(Server.OnSolutionOpenedAsync).Task.FileAndForget("SagaroRules/StartOnLoad");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_solutionLoaded is not null)
            {
                _solutionLoaded.UIContextChanged -= OnSolutionLoadedChanged;
            }

            SolutionEvents.OnBeforeCloseSolution -= OnBeforeCloseSolution;
            _server?.Dispose(); // kills the process; the job object covers a crash of VS itself
        }

        base.Dispose(disposing);
    }

    private void OnSolutionLoadedChanged(object? sender, UIContextChangedEventArgs e)
    {
        if (e.Activated)
        {
            JoinableTaskFactory.RunAsync(Server.OnSolutionOpenedAsync).Task.FileAndForget("SagaroRules/StartOnOpen");
        }
    }

    private void OnBeforeCloseSolution(object? sender, EventArgs e) =>
        JoinableTaskFactory.RunAsync(Server.StopAsync).Task.FileAndForget("SagaroRules/StopOnClose");
}
