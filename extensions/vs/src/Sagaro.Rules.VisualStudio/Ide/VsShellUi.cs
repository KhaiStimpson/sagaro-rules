using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace Sagaro.Rules.VisualStudio.Ide;

/// <summary>The VS status bar text.</summary>
internal static class VsStatusBar
{
    public static async Task SetTextAsync(string text)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsStatusbar)) is IVsStatusbar statusBar)
        {
            statusBar.IsFrozen(out int frozen);
            if (frozen == 0)
            {
                statusBar.SetText(text);
            }
        }
    }
}

/// <summary>
/// The main-window info bar shown when the server stops unexpectedly: the reason, with Restart and Show Output.
/// One at a time; a new crash replaces the old bar.
/// </summary>
internal sealed class CrashInfoBar : IVsInfoBarUIEvents
{
    private const string RestartAction = "restart";
    private const string OutputAction = "output";

    private readonly Func<Task> _restartAsync;
    private readonly Func<Task> _showOutputAsync;
    private IVsInfoBarUIElement? _element;
    private uint _cookie;

    public CrashInfoBar(Func<Task> restartAsync, Func<Task> showOutputAsync)
    {
        _restartAsync = restartAsync;
        _showOutputAsync = showOutputAsync;
    }

    public async Task ShowAsync(string message)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        Close();
        if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsShell)) is not IVsShell shell
            || await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsInfoBarUIFactory)) is not IVsInfoBarUIFactory factory
            || ErrorHandler.Failed(shell.GetProperty((int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost, out object hostObject))
            || hostObject is not IVsInfoBarHost host)
        {
            return;
        }

        InfoBarModel model = new(
            [new InfoBarTextSpan(message + " ")],
            [new InfoBarHyperlink("Restart", RestartAction), new InfoBarHyperlink("Show Output", OutputAction)],
            KnownMonikers.StatusError,
            isCloseButtonVisible: true);
        IVsInfoBarUIElement element = factory.CreateInfoBar(model);
        element.Advise(this, out _cookie);
        host.AddInfoBar(element);
        _element = element;
    }

    public void Close()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _element?.Close();
    }

    public void OnClosed(IVsInfoBarUIElement infoBarUIElement)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        infoBarUIElement.Unadvise(_cookie);
        if (ReferenceEquals(infoBarUIElement, _element))
        {
            _element = null;
        }
    }

    public void OnActionItemClicked(IVsInfoBarUIElement infoBarUIElement, IVsInfoBarActionItem actionItem)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (actionItem.ActionContext as string == RestartAction)
        {
            infoBarUIElement.Close();
            _restartAsync().FileAndForget("SagaroRules/InfoBarRestart");
        }
        else
        {
            _showOutputAsync().FileAndForget("SagaroRules/InfoBarShowOutput");
        }
    }
}
