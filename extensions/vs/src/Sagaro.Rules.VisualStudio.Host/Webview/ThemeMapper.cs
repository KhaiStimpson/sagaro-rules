namespace Sagaro.Rules.VisualStudio.Host.Webview;

/// <summary>The Gauge theme the webview uses. The UI uses Gauge's dark or light theme, never a restyle of it.</summary>
public enum GaugeTheme
{
    Dark,
    Light,
}

/// <summary>Maps the VS theme to a Gauge theme: dark if the tool-window background is dark (webview README, "Theme").</summary>
public static class ThemeMapper
{
    /// <summary>
    /// Dark when the colour's relative luminance (WCAG) is below 0.2 (about where dark text stops being the readable choice). VS Dark (#1F1F1F), Blue (#F5F5F5 → light),
    /// Light, and high-contrast themes (#000000 → dark, #FFFFFF → light) all land on the nearest Gauge theme.
    /// </summary>
    public static GaugeTheme FromBackground(byte red, byte green, byte blue) =>
        RelativeLuminance(red, green, blue) < 0.2 ? GaugeTheme.Dark : GaugeTheme.Light;

    public static string ToWire(GaugeTheme theme) => theme == GaugeTheme.Dark ? "dark" : "light";

    /// <summary>Gauge <c>bg-0</c>: WebView2's <c>DefaultBackgroundColor</c>, so nothing flashes before the page paints.</summary>
    /// <remarks>
    /// Kept in step with <c>themes.dark.bg-0</c> and <c>themes.light.bg-0</c> in the vendored
    /// <c>extensions/webview/src/styles/gauge/tokens.json</c>: <c>npm run gauge-check</c> fails if these values drift.
    /// </remarks>
    public static (byte Red, byte Green, byte Blue) BackgroundOf(GaugeTheme theme) =>
        theme == GaugeTheme.Dark ? ((byte)0x18, (byte)0x18, (byte)0x18) : ((byte)0xFF, (byte)0xFF, (byte)0xFF);

    public static string BackgroundHexOf(GaugeTheme theme) => theme == GaugeTheme.Dark ? "#181818" : "#FFFFFF";

    public static double RelativeLuminance(byte red, byte green, byte blue) =>
        (0.2126 * Linear(red)) + (0.7152 * Linear(green)) + (0.0722 * Linear(blue));

    private static double Linear(byte channel)
    {
        double c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
