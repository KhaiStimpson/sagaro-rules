using Microsoft;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace Sagaro.Rules.VisualStudio.Ide;

/// <summary>The "Sagaro Rules" pane in the Output window: the server's stderr and the extension's own notes.</summary>
internal sealed class VsOutputLog
{
    private IVsOutputWindowPane? _pane;

    public async Task InitializeAsync(AsyncPackage package, CancellationToken cancellationToken)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
        IVsOutputWindow? output = await package.GetServiceAsync(typeof(SVsOutputWindow)) as IVsOutputWindow;
        Assumes.Present(output);
        Guid paneGuid = PackageGuids.OutputPane;
        ErrorHandler.ThrowOnFailure(output.CreatePane(ref paneGuid, "Sagaro Rules", fInitVisible: 1, fClearWithSolution: 0));
        ErrorHandler.ThrowOnFailure(output.GetPane(ref paneGuid, out IVsOutputWindowPane pane));
        _pane = pane;
    }

    /// <summary>Any thread.</summary>
    // OutputStringThreadSafe is documented as callable from any thread; VSTHRD010 can't tell it from the pane's other members.
#pragma warning disable VSTHRD010
    public void WriteLine(string line) => _pane?.OutputStringThreadSafe(line + Environment.NewLine);
#pragma warning restore VSTHRD010

    public async Task ShowAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        _pane?.Activate();
        if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsUIShell)) is IVsUIShell shell)
        {
            Guid outputWindow = new(ToolWindowGuids80.Outputwindow);
            if (ErrorHandler.Succeeded(shell.FindToolWindow((uint)__VSFINDTOOLWIN.FTW_fForceCreate, ref outputWindow, out IVsWindowFrame frame)))
            {
                frame.Show();
            }
        }
    }
}
