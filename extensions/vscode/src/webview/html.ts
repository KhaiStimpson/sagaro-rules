import { randomBytes } from "node:crypto";
import type { Theme } from "../protocol";

export type PageOptions = {
  /** `webview.cspSource`. */
  cspSource: string;
  nonce: string;
  scriptUri: string;
  styleUri: string;
  theme: Theme;
  title: string;
  /** VS Code's `workbench.reduceMotion` is "on" ("auto" follows the OS through prefers-reduced-motion). */
  reducedMotion?: boolean;
};

export function createNonce(): string {
  return randomBytes(18).toString("base64").replace(/[+/=]/g, "");
}

function escapeAttribute(value: string): string {
  return value.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
}

/** The Content-Security-Policy from extensions/webview/README.md: no inline code, no network. */
export function contentSecurityPolicy(cspSource: string, nonce: string): string {
  return [
    "default-src 'none'",
    `style-src ${cspSource}`,
    `script-src 'nonce-${nonce}'`,
    `img-src ${cspSource} data:`,
    `font-src ${cspSource}`,
  ].join("; ");
}

/** The page that hosts the shared webview bundle (dist/webview.js + .css). */
export function renderPage(options: PageOptions): string {
  const csp = escapeAttribute(contentSecurityPolicy(options.cspSource, options.nonce));
  return `<!doctype html>
<html lang="en" data-theme="${options.theme}"${options.reducedMotion ? ' data-reduced-motion="on"' : ""}>
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta http-equiv="Content-Security-Policy" content="${csp};">
  <title>${escapeAttribute(options.title)}</title>
  <link rel="stylesheet" href="${escapeAttribute(options.styleUri)}">
</head>
<body class="g-root">
  <div id="app"></div>
  <script nonce="${escapeAttribute(options.nonce)}" src="${escapeAttribute(options.scriptUri)}"></script>
</body>
</html>`;
}
