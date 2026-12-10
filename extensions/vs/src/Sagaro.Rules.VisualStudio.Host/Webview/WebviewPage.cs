using System.Net;
using System.Security.Cryptography;

namespace Sagaro.Rules.VisualStudio.Host.Webview;

/// <summary>
/// The HTML page the tool window serves at <see cref="PageUrl"/> (webview README, "Hosting it"). The bundle and its
/// stylesheet come from the VSIX's <c>webview/</c> folder; <see cref="WebviewResources"/> serves all three on
/// <see cref="Origin"/>. Strict CSP: the nonce'd bundle is the only script, no inline styles, no network.
/// </summary>
public static class WebviewPage
{
    /// <summary>The virtual host the webview is served on (WebResourceRequested; no folder mapping).</summary>
    public const string HostName = "sagaro-rules.local";

    public const string Origin = "https://" + HostName;

    /// <summary>Served from memory by the tool window (WebResourceRequested), so the theme and nonce are baked in.</summary>
    public const string PageUrl = Origin + "/index.html";

    public static string Build(GaugeTheme theme, string nonce)
    {
        string themeName = ThemeMapper.ToWire(theme);
        string safeNonce = WebUtility.HtmlEncode(nonce);
        return $$"""
            <!doctype html>
            <html lang="en" data-theme="{{themeName}}">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src {{Origin}}; script-src 'nonce-{{safeNonce}}'; img-src {{Origin}} data:; font-src {{Origin}};">
              <title>Sagaro Rules</title>
              <link rel="stylesheet" href="{{Origin}}/webview.css">
            </head>
            <body class="g-root">
              <div id="app"></div>
              <script nonce="{{safeNonce}}" src="{{Origin}}/webview.js"></script>
            </body>
            </html>
            """;
    }

    /// <summary>A fresh base64 nonce (128 bits) for each page load.</summary>
    public static string NewNonce()
    {
        byte[] bytes = new byte[16];
        using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(bytes);
        }

        return Convert.ToBase64String(bytes);
    }
}
