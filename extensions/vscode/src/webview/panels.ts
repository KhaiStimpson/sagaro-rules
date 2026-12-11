import * as vscode from "vscode";
import type { Platform } from "../paths";
import { pathApi, pathKey } from "../paths";
import type { InitialState, Theme, ViewState } from "../protocol";
import { createNonce, renderPage } from "./html";
import type { RouterHost, RouterServer } from "./router";
import { WebviewRouter } from "./router";

export const VIEW_TYPE = "sagaroRules.panel";

export function themeFor(kind: vscode.ColorThemeKind): Theme {
  return kind === vscode.ColorThemeKind.Light || kind === vscode.ColorThemeKind.HighContrastLight
    ? "light"
    : "dark";
}

/**
 * Which panel a view opens in: discovery and the rules list are singletons, new rules share one
 * editor, and each existing rule file gets its own editor.
 */
export function panelKey(view: ViewState, platform: Platform): string {
  if (view.view === "discovery") return "discovery";
  if (view.view === "rules") return "rules";
  if (view.mode === "edit" && view.rulePath) return `edit:${pathKey(view.rulePath, platform)}`;
  return "create";
}

/** VS Code's own reduced-motion setting is "on" ("auto" is the OS setting, which the page sees itself). */
export function reduceMotionOn(): boolean {
  return vscode.workspace.getConfiguration("workbench").get<string>("reduceMotion") === "on";
}

export function panelTitle(view: ViewState, platform: Platform): string {
  if (view.view === "discovery") return "Rule suggestions";
  if (view.view === "rules") return "Rules";
  if (view.mode === "edit") {
    const name = view.draft?.id ?? (view.rulePath ? pathApi(platform).basename(view.rulePath) : "rule");
    return `Edit ${name}`;
  }
  return "New rule";
}

export type PanelHost = Omit<RouterHost, "getInitialState"> & {
  /** Everything InitialState needs except the view. */
  initialState(view: ViewState): Promise<InitialState>;
};

type Panel = {
  panel: vscode.WebviewPanel;
  router: WebviewRouter;
  view: ViewState;
};

/** Hosts the shared webview (extensions/webview) in editor panels. */
export class PanelManager implements vscode.Disposable {
  private readonly panels = new Map<string, Panel>();
  private readonly subscriptions: vscode.Disposable[] = [];

  constructor(
    private readonly extensionUri: vscode.Uri,
    private readonly server: RouterServer,
    private readonly host: PanelHost,
    private readonly platform: Platform,
  ) {
    this.subscriptions.push(
      vscode.window.onDidChangeActiveColorTheme((theme) =>
        this.broadcast("host/themeChanged", { theme: themeFor(theme.kind) }),
      ),
      vscode.workspace.onDidChangeConfiguration((e) => {
        if (e.affectsConfiguration("workbench.reduceMotion"))
          this.broadcast("host/reducedMotionChanged", { reducedMotion: reduceMotionOn() });
      }),
    );
  }

  /** Opens (or reveals and switches) the panel for `view`. */
  open(view: ViewState): void {
    const key = panelKey(view, this.platform);
    const existing = this.panels.get(key);
    if (existing) {
      existing.view = view;
      existing.panel.title = panelTitle(view, this.platform);
      existing.panel.reveal(undefined, false);
      existing.router.notify("host/navigate", view);
      return;
    }
    this.panels.set(key, this.create(key, view));
  }

  /** Sends a notification to every open panel that's ready for it. */
  broadcast(method: string, params: unknown): void {
    for (const { router } of this.panels.values()) router.notify(method, params);
  }

  get openCount(): number {
    return this.panels.size;
  }

  /**
   * Sends one request through the same bridge a panel uses, without a page: for the integration
   * tests, so `createRule` takes the real path (router → ruleCreated → csproj touch).
   */
  bridgeRequest(method: string, params: unknown): Promise<unknown> {
    return new Promise((resolve, reject) => {
      const router = new WebviewRouter(
        (message) => {
          if (message.type !== "response") return;
          router.dispose();
          if ("error" in message) reject(Object.assign(new Error(message.error.message), message.error));
          else resolve(message.result);
        },
        this.server,
        { ...this.host, getInitialState: () => this.host.initialState({ view: "discovery" }) },
      );
      router.receive({ type: "request", id: 1, method, params });
    });
  }

  dispose(): void {
    for (const { panel } of [...this.panels.values()]) panel.dispose();
    this.panels.clear();
    for (const s of this.subscriptions) s.dispose();
  }

  private create(key: string, view: ViewState): Panel {
    const dist = vscode.Uri.joinPath(this.extensionUri, "media", "webview");
    const panel = vscode.window.createWebviewPanel(
      VIEW_TYPE,
      panelTitle(view, this.platform),
      { viewColumn: vscode.ViewColumn.Beside, preserveFocus: false },
      { enableScripts: true, localResourceRoots: [dist], retainContextWhenHidden: false },
    );
    panel.iconPath = vscode.Uri.joinPath(this.extensionUri, "images", "icon.png");

    const entry: Panel = {
      panel,
      view,
      router: new WebviewRouter((message) => void panel.webview.postMessage(message), this.server, {
        ...this.host,
        getInitialState: () => this.host.initialState(entry.view),
      }),
    };

    const webview = panel.webview;
    webview.html = renderPage({
      cspSource: webview.cspSource,
      nonce: createNonce(),
      scriptUri: webview.asWebviewUri(vscode.Uri.joinPath(dist, "webview.js")).toString(),
      styleUri: webview.asWebviewUri(vscode.Uri.joinPath(dist, "webview.css")).toString(),
      theme: themeFor(vscode.window.activeColorTheme.kind),
      title: panelTitle(view, this.platform),
      reducedMotion: reduceMotionOn(),
    });

    const onMessage = webview.onDidReceiveMessage((message: unknown) => entry.router.receive(message));
    panel.onDidDispose(() => {
      onMessage.dispose();
      entry.router.dispose();
      if (this.panels.get(key) === entry) this.panels.delete(key);
    });
    return entry;
  }
}
