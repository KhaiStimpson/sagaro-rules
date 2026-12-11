import type { Theme } from "../bridge/messages";

/**
 * Gauge ships a dark and a light theme; the UI never restyles Gauge to match the host. It only
 * chooses which of the two to use. VS Code marks the body with `vscode-light`, `vscode-dark`,
 * `vscode-high-contrast` or `vscode-high-contrast-light`; Visual Studio passes the theme in.
 */
export function themeFromVsCodeBody(body: HTMLElement): Theme | undefined {
  const classes = body.classList;
  if (classes.contains("vscode-light") || classes.contains("vscode-high-contrast-light")) return "light";
  if (classes.contains("vscode-dark") || classes.contains("vscode-high-contrast")) return "dark";
  return undefined;
}

export function applyTheme(theme: Theme, root: HTMLElement = document.documentElement): void {
  root.dataset["theme"] = theme;
}

/** Follows VS Code's theme class on the body. Returns a function that stops watching. */
export function followVsCodeTheme(body: HTMLElement = document.body): () => void {
  const sync = () => {
    const theme = themeFromVsCodeBody(body);
    if (theme) applyTheme(theme);
  };
  sync();
  const observer = new MutationObserver(sync);
  observer.observe(body, { attributes: true, attributeFilter: ["class"] });
  return () => observer.disconnect();
}

/** Reads a Gauge duration token (e.g. `--gauge-motion-base`) in ms. The kit sets `motion-*` to 0ms under reduced motion. */
export function readDuration(token: string, element: Element = document.documentElement): number {
  const value = getComputedStyle(element).getPropertyValue(token).trim();
  if (value.endsWith("ms")) return Number.parseFloat(value) || 0;
  if (value.endsWith("s")) return (Number.parseFloat(value) || 0) * 1000;
  return 0;
}
