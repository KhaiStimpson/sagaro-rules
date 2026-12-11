import { afterEach, describe, expect, it, vi } from "vitest";
import type { Uri } from "vscode";
import { ColorThemeKind } from "vscode";
import * as fake from "../test/vscode";
import { contentSecurityPolicy, renderPage } from "./html";
import type { PanelHost } from "./panels";
import { PanelManager, panelKey, panelTitle, themeFor } from "./panels";

function host(): PanelHost {
  return {
    initialState: async (view) => ({ view, server: { status: "ready" } }),
    restartServer: async () => {},
    openLocation: vi.fn(),
    showInfo: vi.fn(),
    previewMaxResults: () => 200,
    ruleCreated: vi.fn(),
    suggestionDismissed: vi.fn(),
  };
}

function manager() {
  // The fake Uri has the members PanelManager uses; the real type isn't constructible in tests.
  const extensionUri = fake.Uri.file("/ext") as unknown as Uri;
  return new PanelManager(extensionUri, { request: async () => null }, host(), "win32");
}

const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

afterEach(() => {
  fake.createdPanels.length = 0;
  fake.window.activeColorTheme = { kind: ColorThemeKind.Dark };
});

describe("page", () => {
  it("uses the webview README's CSP: nonce'd script, extension-only styles, no network", () => {
    expect(contentSecurityPolicy("vscode-webview://abc", "N0nce")).toBe(
      "default-src 'none'; style-src vscode-webview://abc; script-src 'nonce-N0nce'; img-src vscode-webview://abc data:; font-src vscode-webview://abc",
    );
    const html = renderPage({
      cspSource: "vscode-webview://abc",
      nonce: "N0nce",
      scriptUri: "https://x/webview.js",
      styleUri: "https://x/webview.css",
      theme: "light",
      title: "New rule",
    });
    expect(html).toContain('<html lang="en" data-theme="light">');
    expect(html).toContain('<script nonce="N0nce" src="https://x/webview.js"></script>');
    expect(html).toContain('<body class="g-root">');
    expect(html).not.toMatch(/unsafe-(inline|eval)/);
  });
});

describe("panels", () => {
  it("maps VS Code theme kinds to Gauge themes", () => {
    expect(themeFor(ColorThemeKind.Light)).toBe("light");
    expect(themeFor(ColorThemeKind.HighContrastLight)).toBe("light");
    expect(themeFor(ColorThemeKind.Dark)).toBe("dark");
    expect(themeFor(ColorThemeKind.HighContrast)).toBe("dark");
  });

  it("keys discovery and new rules as singletons and edits per rule file", () => {
    expect(panelKey({ view: "discovery" }, "win32")).toBe("discovery");
    expect(panelKey({ view: "ruleEditor", mode: "create" }, "win32")).toBe("create");
    expect(
      panelKey({ view: "ruleEditor", mode: "edit", rulePath: "C:\\R\\.sagaro\\rules\\SR1.yaml" }, "win32"),
    ).toBe("edit:c:\\r\\.sagaro\\rules\\sr1.yaml");
    expect(panelTitle({ view: "ruleEditor", mode: "edit", draft: { id: "SR0001" } }, "win32")).toBe(
      "Edit SR0001",
    );
  });

  it("keys the rules list as a singleton, focused on a rule or not", () => {
    expect(panelKey({ view: "rules" }, "win32")).toBe("rules");
    expect(panelKey({ view: "rules", focus: "SR4001" }, "win32")).toBe("rules");
    expect(panelTitle({ view: "rules" }, "win32")).toBe("Rules");
  });

  it("focuses the open rules list on another rule (Show in the Rules view from a hover)", () => {
    const panels = manager();
    panels.open({ view: "rules" });
    const [panel] = fake.createdPanels;
    panel?.receive({ type: "notification", method: "ready", params: null });
    panels.open({ view: "rules", focus: "SR4001" });
    expect(fake.createdPanels).toHaveLength(1);
    expect(panel?.posted.at(-1)).toEqual({
      type: "notification",
      method: "host/navigate",
      params: { view: "rules", focus: "SR4001" },
    });
  });

  it("tells ready panels the layers a (re)started server offers", () => {
    const panels = manager();
    panels.open({ view: "ruleEditor", mode: "create" });
    const [panel] = fake.createdPanels;
    panel?.receive({ type: "notification", method: "ready", params: null });
    const capabilities = {
      storeLayers: true,
      layers: ["global", "userRepo", "userProject", "repo", "project"],
    };
    panels.broadcast("host/capabilities", capabilities);
    expect(panel?.posted.at(-1)).toEqual({
      type: "notification",
      method: "host/capabilities",
      params: capabilities,
    });
  });

  it("passes VS Code's reduce-motion setting to the page and follows changes", async () => {
    fake.settings["workbench"] = { reduceMotion: "on" };
    const panels = manager();
    panels.open({ view: "rules" });
    const [panel] = fake.createdPanels;
    expect(panel?.webview.html).toContain('data-reduced-motion="on"');
    panel?.receive({ type: "request", id: 1, method: "getInitialState", params: null });
    panel?.receive({ type: "notification", method: "ready", params: null });
    await flush();
    fake.workspace.fireConfigChange("workbench", "reduceMotion", "auto");
    expect(panel?.posted.at(-1)).toEqual({
      type: "notification",
      method: "host/reducedMotionChanged",
      params: { reducedMotion: false },
    });
    delete fake.settings["workbench"];
    panels.dispose();
  });

  it("reuses the singleton panel, revealing it and navigating once the page is ready", async () => {
    const panels = manager();
    panels.open({ view: "ruleEditor", mode: "create" });
    const [panel] = fake.createdPanels;
    expect(panel?.webview.html).toContain('data-theme="dark"');

    panel?.receive({ type: "request", id: 1, method: "getInitialState", params: null });
    await flush();
    expect(panel?.posted[0]).toEqual({
      type: "response",
      id: 1,
      result: { view: { view: "ruleEditor", mode: "create" }, server: { status: "ready" } },
    });
    panel?.receive({ type: "notification", method: "ready", params: null });

    const next = {
      view: "ruleEditor" as const,
      mode: "create" as const,
      example: { before: "DateTime.Now" },
    };
    panels.open(next);
    expect(fake.createdPanels).toHaveLength(1);
    expect(panel?.revealed).toBe(1);
    expect(panel?.posted.at(-1)).toEqual({ type: "notification", method: "host/navigate", params: next });

    // A reloaded page gets the latest view.
    panel?.receive({ type: "request", id: 2, method: "getInitialState", params: null });
    await flush();
    expect(panel?.posted.at(-1)).toMatchObject({ id: 2, result: { view: next } });
  });

  it("opens one editor per rule file and forgets disposed panels", () => {
    const panels = manager();
    panels.open({ view: "ruleEditor", mode: "edit", rulePath: "C:\\r\\.sagaro\\rules\\SR1.yaml" });
    panels.open({ view: "ruleEditor", mode: "edit", rulePath: "C:\\r\\.sagaro\\rules\\SR2.yaml" });
    panels.open({ view: "discovery" });
    expect(panels.openCount).toBe(3);
    fake.createdPanels[2]?.dispose();
    expect(panels.openCount).toBe(2);
    panels.open({ view: "discovery" });
    expect(fake.createdPanels).toHaveLength(4);
  });

  it("tells ready panels about theme changes", () => {
    const panels = manager();
    panels.open({ view: "discovery" });
    const [panel] = fake.createdPanels;
    panel?.receive({ type: "notification", method: "ready", params: null });
    fake.window.fireThemeChange(ColorThemeKind.Light);
    expect(panel?.posted.at(-1)).toEqual({
      type: "notification",
      method: "host/themeChanged",
      params: { theme: "light" },
    });
    panels.dispose();
  });
});
