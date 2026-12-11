import { describe, expect, it } from "vitest";
import { applyReducedMotion, dropVsCodeDefaultStyles, followVsCodeTheme, themeFromVsCodeBody } from "./theme";

describe("VS Code theme mapping", () => {
  it("maps VS Code's body classes to Gauge's two themes", () => {
    const body = document.createElement("body");
    const cases: [string, string | undefined][] = [
      ["vscode-dark", "dark"],
      ["vscode-high-contrast", "dark"],
      ["vscode-light", "light"],
      ["vscode-high-contrast-light vscode-high-contrast", "light"],
      ["", undefined],
    ];
    for (const [classes, theme] of cases) {
      body.className = classes;
      expect(themeFromVsCodeBody(body)).toBe(theme);
    }
  });

  it("follows theme changes", async () => {
    document.body.className = "vscode-dark";
    const stop = followVsCodeTheme(document.body);
    expect(document.documentElement.dataset["theme"]).toBe("dark");
    document.body.className = "vscode-light";
    await Promise.resolve();
    expect(document.documentElement.dataset["theme"]).toBe("light");
    stop();
    document.body.className = "";
  });
});

describe("applyReducedMotion", () => {
  it("marks <html> while the host's reduce-motion setting is on", () => {
    const root = document.createElement("html");
    applyReducedMotion(true, root);
    expect(root.getAttribute("data-reduced-motion")).toBe("on");
    applyReducedMotion(false, root);
    expect(root.hasAttribute("data-reduced-motion")).toBe(false);
  });
});

describe("dropVsCodeDefaultStyles", () => {
  it("removes the styles VS Code injects into a webview", () => {
    const style = document.createElement("style");
    style.id = "_defaultStyles";
    document.head.append(style);
    dropVsCodeDefaultStyles();
    expect(document.getElementById("_defaultStyles")).toBeNull();
    dropVsCodeDefaultStyles(); // nothing left: no throw
  });
});
