import { promises as fsp } from "node:fs";
import * as vscode from "vscode";
import { registerCommands } from "./commands/registerCommands";
import { errorMessage } from "./errorMessage";
import { EXCLUDE_GLOB, pathApi } from "./paths";
import type { InitialState, ListRulesResult, ViewState, WorkspaceLoadedParams } from "./protocol";
import { isRecord } from "./protocol";
import { ProjectTouchQueue } from "./reload/projectTouch";
import { RuleReloader } from "./reload/ruleReloader";
import { recommendYaml } from "./rules/recommendYaml";
import { registerRuleCodeLenses } from "./rules/ruleCodeLenses";
import { isRuleFile, RULE_FILE_GLOB } from "./rules/ruleFiles";
import { RuleHoverProvider } from "./rules/ruleHoverProvider";
import { locateDotnet, resolveEnvironment } from "./server/environment";
import { launchServer } from "./server/launch";
import { resolveServer, serverCommand } from "./server/resolveServer";
import { ServerManager } from "./server/serverManager";
import { readSettings } from "./settings";
import { DocumentSync, isCSharp } from "./sync/documentSync";
import { FileChangeBatcher, WATCH_GLOB } from "./sync/fileChanges";
import { openLocation } from "./ui/openLocation";
import type { RuleCounts } from "./ui/statusText";
import { statusText } from "./ui/statusText";
import { PanelManager, themeFor } from "./webview/panels";
import { pickWorkspace } from "./workspace/pickWorkspace";
import { ProjectCache } from "./workspace/projectCache";

/** Everything the extension does, wired to VS Code. Created in `activate`, disposed in `deactivate`. */
export class SagaroController implements vscode.Disposable {
  private readonly platform = process.platform;
  private readonly output = vscode.window.createOutputChannel("Sagaro Rules");
  private readonly statusItem = vscode.window.createStatusBarItem(
    "sagaroRules.status",
    vscode.StatusBarAlignment.Left,
    10,
  );
  private readonly subscriptions: vscode.Disposable[] = [];
  readonly manager: ServerManager;
  private readonly panels: PanelManager;
  private readonly sync: DocumentSync;
  private readonly fileChanges: FileChangeBatcher;
  private readonly touchQueue: ProjectTouchQueue;
  private readonly projects: ProjectCache;
  private readonly reloader: RuleReloader;
  private readonly hover: RuleHoverProvider;
  private ruleCounts: RuleCounts | undefined;

  constructor(private readonly context: vscode.ExtensionContext) {
    this.manager = new ServerManager({
      selectWorkspace: () => pickWorkspace(context, this.platform),
      launch: (workspace) => this.launch(workspace),
      log: (message) => this.log(message),
    });
    this.sync = new DocumentSync((method, params) => this.manager.notify(method, params));
    this.fileChanges = new FileChangeBatcher((method, params) => this.manager.notify(method, params));
    this.touchQueue = new ProjectTouchQueue(fsp, { platform: this.platform, log: (m) => this.log(m) });
    this.projects = new ProjectCache(this.manager, this.platform, (message) => this.log(message));
    this.reloader = new RuleReloader(this.manager, this.projects, this.touchQueue, this.platform, (message) =>
      this.log(message),
    );
    this.hover = new RuleHoverProvider(this.platform);
    this.panels = new PanelManager(
      context.extensionUri,
      { request: (method, params, signal) => this.manager.request(method, params, signal) },
      {
        initialState: (view) => this.initialState(view),
        restartServer: async () => {
          void this.manager.restart();
        },
        openLocation: (params) => void openLocation(params.path, params.range),
        showInfo: ({ message, kind }) => {
          if (kind === "error") void vscode.window.showErrorMessage(message);
          else if (kind === "warning") void vscode.window.showWarningMessage(message);
          else void vscode.window.showInformationMessage(message);
        },
        previewMaxResults: () => readSettings().previewMaxResults,
        ruleCreated: (result, matchPaths) => void this.reloader.ruleCreatedInEditor(result, matchPaths),
        suggestionDismissed: (projects) => void this.reloader.dismissalFileCreated(projects),
      },
      this.platform,
    );

    this.subscriptions.push(
      this.output,
      this.statusItem,
      this.panels,
      { dispose: () => this.sync.dispose() },
      { dispose: () => this.fileChanges.dispose() },
      { dispose: () => this.touchQueue.dispose() },
    );
  }

  activate(): void {
    this.statusItem.command = "sagaroRules.showMenu";
    this.statusItem.name = "Sagaro Rules";
    this.updateStatus();
    this.statusItem.show();

    this.manager.onStatus((event) => {
      this.updateStatus();
      if (event.processLevel) {
        const { status, message } = event.snapshot;
        this.panels.broadcast("host/serverStatus", message === undefined ? { status } : { status, message });
      }
      if (event.crashed) void this.reportCrash(event.snapshot.message);
    });
    this.manager.onInitialized(() => {
      const capabilities = this.manager.hostCapabilities();
      if (capabilities) this.panels.broadcast("host/capabilities", capabilities);
      this.sync.resync(
        vscode.workspace.textDocuments
          .filter((d) => isCSharp(d) && d.isDirty)
          .map((d) => ({ path: d.uri.fsPath, text: d.getText() })),
      );
    });
    this.manager.onNotification((method, params) => {
      this.panels.broadcast(method, params);
      if (method === "sagaro/workspaceLoaded" && isRecord(params)) {
        this.hover.storeHome = (params as WorkspaceLoadedParams).store?.home;
      }
      if (method === "sagaro/workspaceLoaded" || method === "sagaro/solutionChanged") this.projects.clear();
      if (method === "sagaro/workspaceLoaded" || method === "sagaro/rulesChanged")
        void this.refreshRuleCounts();
    });

    this.subscriptions.push(
      ...registerCommands({
        manager: this.manager,
        panels: this.panels,
        sync: this.sync,
        projects: this.projects,
        touchQueue: this.touchQueue,
        platform: this.platform,
        output: this.output,
        log: (message) => this.log(message),
      }),
    );
    this.watchDocuments();
    this.watchFiles();
    this.subscriptions.push(
      registerRuleCodeLenses(),
      vscode.languages.registerHoverProvider({ scheme: "file", language: "csharp" }, this.hover),
      vscode.workspace.onDidChangeConfiguration((e) => {
        if (
          (e.affectsConfiguration("sagaroRules.serverPath") || e.affectsConfiguration("sagaroRules.trace")) &&
          this.manager.started
        ) {
          void vscode.window
            .showInformationMessage("Restart the Sagaro Rules server to use the new setting?", "Restart")
            .then((choice) => (choice === "Restart" ? this.manager.restart() : undefined));
        }
      }),
    );

    // Start right away only where there are rules already; elsewhere on first use (it's MSBuild).
    void vscode.workspace.findFiles(RULE_FILE_GLOB, EXCLUDE_GLOB, 1).then((found) => {
      if (found.length > 0) void this.manager.start();
    });
  }

  /** A request through the webview bridge, as a panel would send it (integration tests). */
  bridgeRequest(method: string, params: unknown): Promise<unknown> {
    return this.panels.bridgeRequest(method, params);
  }

  async dispose(): Promise<void> {
    await this.manager.stop();
    for (const s of this.subscriptions.reverse()) s.dispose();
  }

  // Server

  private log(message: string): void {
    this.output.appendLine(`[${new Date().toLocaleTimeString()}] ${message}`);
  }

  private async launch(workspace: string) {
    const settings = readSettings();
    const resolved = resolveServer(settings.serverPath, resolveEnvironment(this.context.extensionPath));
    if (!resolved.ok) throw new Error(resolved.message);
    let dotnet = "dotnet";
    if (resolved.server.kind === "dll") {
      const found = await locateDotnet(this.context.extension.id, this.context.extensionPath, (m) =>
        this.log(m),
      );
      if (!found.ok) throw new Error(found.message);
      dotnet = found.path;
    }
    const { command, args } = serverCommand(resolved.server, dotnet);
    this.log(`Starting ${command} ${args.join(" ")} (${resolved.server.source})`);
    return launchServer({
      command,
      args,
      cwd: pathApi(this.platform).dirname(workspace),
      trace: settings.trace,
      log: (line) => this.output.appendLine(line),
    });
  }

  private async reportCrash(message: string | undefined): Promise<void> {
    const choice = await vscode.window.showErrorMessage(
      message ?? "The Sagaro Rules server stopped unexpectedly.",
      "Restart",
      "Show Log",
    );
    if (choice === "Restart") void this.manager.restart();
    else if (choice === "Show Log") this.output.show();
  }

  private updateStatus(): void {
    const text = statusText(this.manager.snapshot(), this.ruleCounts, this.manager.started);
    this.statusItem.text = text.text;
    this.statusItem.tooltip = text.tooltip;
    this.statusItem.backgroundColor = text.error
      ? new vscode.ThemeColor("statusBarItem.errorBackground")
      : undefined;
  }

  private async refreshRuleCounts(): Promise<void> {
    if (this.manager.snapshot().status !== "ready") return;
    try {
      const result = (await this.manager.request("listRules", {})) as ListRulesResult;
      this.ruleCounts = { rules: result.rules.length, problems: result.errors.length };
      this.hover.rules = result.rules;
    } catch (error) {
      this.log(`listRules failed: ${errorMessage(error)}`);
      this.ruleCounts = undefined;
      this.hover.rules = undefined;
    }
    this.updateStatus();
  }

  private async initialState(view: ViewState): Promise<InitialState> {
    const workspace = this.manager.workspace;
    const root = workspace
      ? pathApi(this.platform).dirname(workspace)
      : vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
    const capabilities = this.manager.hostCapabilities();
    return {
      view,
      theme: themeFor(vscode.window.activeColorTheme.kind),
      ...(root ? { workspaceRoot: root } : {}),
      projects: await this.projects.list(),
      server: this.manager.snapshot(),
      ...(capabilities ? { capabilities } : {}),
    };
  }

  // Editor sync

  private watchDocuments(): void {
    this.subscriptions.push(
      vscode.workspace.onDidChangeTextDocument((e) => {
        if (!isCSharp(e.document) || e.contentChanges.length === 0) return;
        if (e.document.isDirty) this.sync.changed(e.document.uri.fsPath, e.document.getText());
        else this.sync.released(e.document.uri.fsPath);
      }),
      vscode.workspace.onDidSaveTextDocument((d) => {
        if (isCSharp(d)) this.sync.released(d.uri.fsPath);
      }),
      vscode.workspace.onDidCloseTextDocument((d) => {
        if (isCSharp(d)) this.sync.released(d.uri.fsPath);
      }),
      vscode.workspace.onDidOpenTextDocument((d) => {
        if (d.uri.scheme === "file" && isRuleFile(d.uri.fsPath)) void recommendYaml(this.context);
      }),
    );
    if (vscode.workspace.textDocuments.some((d) => d.uri.scheme === "file" && isRuleFile(d.uri.fsPath))) {
      void recommendYaml(this.context);
    }
  }

  private watchFiles(): void {
    const watcher = vscode.workspace.createFileSystemWatcher(WATCH_GLOB);
    this.subscriptions.push(
      watcher,
      watcher.onDidCreate((u) => this.fileChanges.add(u.fsPath, "created")),
      watcher.onDidChange((u) => this.fileChanges.add(u.fsPath, "changed")),
      watcher.onDidDelete((u) => this.fileChanges.add(u.fsPath, "deleted")),
    );
    const rules = vscode.workspace.createFileSystemWatcher(RULE_FILE_GLOB, false, true, true);
    this.subscriptions.push(
      rules,
      rules.onDidCreate((u) => void this.reloader.ruleFileCreated(u.fsPath)),
    );
  }
}
