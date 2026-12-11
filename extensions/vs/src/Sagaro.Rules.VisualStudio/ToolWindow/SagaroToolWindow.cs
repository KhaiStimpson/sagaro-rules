using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;

namespace Sagaro.Rules.VisualStudio.ToolWindow;

/// <summary>
/// "Sagaro Rules: New rule" / "Sagaro Rules: Rules" / "Sagaro Rules: Rule suggestions": one tool window hosting the shared webview, switching
/// views with <c>host/navigate</c>. The caption follows the view the host last asked for.
/// </summary>
[Guid(PackageGuids.ToolWindowString)]
public sealed class SagaroToolWindow : ToolWindowPane
{
    private readonly WebviewControl _control;

    public SagaroToolWindow(SagaroRulesPackage package)
        : base(null)
    {
        JObject view = package.RequestedView;
        Caption = Views.CaptionOf(view);
        BitmapImageMoniker = KnownMonikers.CodeInformationRule;
        _control = new WebviewControl(package);
        Content = _control;
    }

    /// <summary>Switch view (Create Rule…, Show Suggestions… while the window is open).</summary>
    internal void Navigate(JObject view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        Caption = Views.CaptionOf(view);
        _control.Navigate(view);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _control.Dispose();
        }

        base.Dispose(disposing);
    }
}
