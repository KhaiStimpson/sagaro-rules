using System.Drawing;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Sagaro.Rules.VisualStudio.Host.Webview;

namespace Sagaro.Rules.VisualStudio.Ide;

/// <summary>The current VS theme as a Gauge theme: dark if the tool-window background is dark.</summary>
internal static class VsTheme
{
    public static GaugeTheme Current()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        Color background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
        return ThemeMapper.FromBackground(background.R, background.G, background.B);
    }
}
