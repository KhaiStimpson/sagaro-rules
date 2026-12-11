import { existsSync, promises as fsp } from "node:fs";
import { homedir } from "node:os";
import * as vscode from "vscode";
import { LAYER_TEXT } from "../../webview/src/ui/layers";
import { pathApi } from "./paths";
import type {
  CreateRuleResult,
  GeneralizeSelectionResult,
  InitialState,
  ListProjectsResult,
  ListRulesResult,
  PreviewMatchesResult,
  ProjectInfo,
  ReadRuleResult,
  RuleDraft,
  RuleEditorView,
  RuleSummary,
  ViewState,
  WorkspaceLoadedParams,
} from "./protocol";
import { ProjectTouchQueue } from "./reload/projectTouch";
import type { RuleCreatedEvent } from "./reload/ruleCreated";
import { afterDismissalFileCreated, afterRuleCreated, RecentPaths } from "./reload/ruleCreated";
import {
  isRuleFile,
  parseRuleFile,
  projectsForRuleFile,
  RULE_FILE_GLOB,
  ruleIdFromFileName,
  ruleLocation,
} from "./rules/ruleFiles";
import { defaultStoreHome, isSagaroRuleId, ruleHoverMarkdown, ruleOrigin } from "./rules/ruleHover";
import { locateDotnet, resolveEnvironment } from "./server/environment";
import { launchServer } from "./server/launch";
import { resolveServer, serverCommand } from "./server/resolveServer";
import { ServerManager } from "./server/serverManager";
import { readDefaultSolution, readSettings } from "./settings";
import { DocumentSync } from "./sync/documentSync";
import { FileChangeBatcher, WATCH_GLOB } from "./sync/fileChanges";
import type { RuleCounts } from "./ui/statusText";
import { statusText } from "./ui/statusText";
import { PanelManager, themeFor } from "./webview/panels";
import { selectWorkspace } from "./workspace/selectWorkspace";

const EXCLUDE_GLOB = "**/{bin,obj,node_modules,.git,.vs}/**";
const WORKSPACE_KEY = "sagaroRules.workspace";
const YAML_PROMPT_KEY = "sagaroRules.yamlPromptShown";
const YAML_EXTENSION = "redhat.vscode-yaml";
const RESTART_CSHARP = "Restart C# language server";
const NEW_RULE_FILE_SETTLE_MS = 750;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isCSharp(document: vscode.TextDocument): boolean {
  return (
    document.uri.scheme === "file" && (document.languageId === "csharp" || document.fileName.endsWith(".cs"))
  );
}

function diagnosticCode(code: vscode.Diagnostic["code"]): string | undefined {
  if (typeof code === "string" || typeof code === "number") return String(code);
  return code ? String(code.value) : undefined;
}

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
  private readonly createdByUs = new RecentPaths(process.platform);
  private ruleCounts: RuleCounts | undefined;
  /** The last `listRules`, for the hover on Sagaro diagnostics. */
  private rules: RuleSummary[] | undefined;
  /** `workspaceLoaded.store.home` from a v2 server with the store on. */
  private storeHome: string | undefined;
  private projectsCache: Promise<ProjectInfo[]> | undefined;

  constructor(private readonly context: vscode.ExtensionContext) {
    this.manager = new ServerManager({
      selectWorkspace: () => this.pickWorkspace(),
      launch: (workspace) => this.launch(workspace),
      log: (message) => this.log(message),
    });
    this.sync = new DocumentSync((method, params) => this.manager.notify(method, params));
    this.fileChanges = new FileChangeBatcher((method, params) => this.manager.notify(method, params));
    this.touchQueue = new ProjectTouchQueue(fsp, { platform: this.platform, log: (m) => this.log(m) });
    this.panels = new PanelManager(
      context.extensionUri,
      { request: (method, params, signal) => this.manager.request(method, params, signal) },
      {
        initialState: (view) => this.initialState(view),
        restartServer: async () => {
          void this.manager.restart();
        },
        openLocation: (params) => void this.openLocation(params.path, params.range),
        showInfo: ({ message, kind }) => {
          if (kind === "error") void vscode.window.showErrorMessage(message);
          else if (kind === "warning") void vscode.window.showWarningMessage(message);
          else void vscode.window.showInformationMessage(message);
        },
        previewMaxResults: () => readSettings().previewMaxResults,
        ruleCreated: (result, matchPaths) => void this.onRuleCreatedInEditor(result, matchPaths),
        suggestionDismissed: (projects) => void this.onDismissalFileCreated(projects),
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
        this.storeHome = (params as WorkspaceLoadedParams).store?.home;
      }
      if (method === "sagaro/workspaceLoaded" || method === "sagaro/solutionChanged")
        this.projectsCache = undefined;
      if (method === "sagaro/workspaceLoaded" || method === "sagaro/rulesChanged")
        void this.refreshRuleCounts();
    });

    this.registerCommands();
    this.watchDocuments();
    this.watchFiles();
    this.subscriptions.push(
      vscode.languages.registerCodeLensProvider(
        [
          { scheme: "file", pattern: "**/.sagaro/rules/*.yaml" },
          { scheme: "file", pattern: "**/.sagaro/rules/*.yml" },
        ],
        {
          provideCodeLenses: (document) => {
            const top = new vscode.Range(0, 0, 0, 0);
            return [
              new vscode.CodeLens(top, {
                title: "Edit in rule editor",
                command: "sagaroRules.editRule",
                arguments: [document.uri],
              }),
              new vscode.CodeLens(top, {
                title: "Preview matches",
                command: "sagaroRules.previewMatches",
                arguments: [document.uri],
              }),
            ];
          },
        },
      ),
      vscode.languages.registerHoverProvider(
        { scheme: "file", language: "csharp" },
        { provideHover: (document, position) => this.ruleHover(document, position) },
      ),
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

  private async pickWorkspace(): Promise<string | undefined> {
    const folders = (vscode.workspace.workspaceFolders ?? []).map((f) => f.uri.fsPath);
    const remembered = this.context.workspaceState.get<string>(WORKSPACE_KEY);
    const choice = await selectWorkspace({
      platform: this.platform,
      folders,
      defaultSolution: readDefaultSolution(),
      remembered,
      exists: (p) => existsSync(p),
      findSolutions: async () =>
        (await vscode.workspace.findFiles("**/*.{sln,slnx}", EXCLUDE_GLOB)).map((u) => u.fsPath),
      findProjects: async () =>
        (await vscode.workspace.findFiles("**/*.csproj", EXCLUDE_GLOB)).map((u) => u.fsPath),
      pick: async (candidates, reason) => {
        const item = await vscode.window.showQuickPick(
          candidates.map((path) => ({ label: vscode.workspace.asRelativePath(path), path })),
          {
            title: "Sagaro Rules",
            placeHolder:
              reason === "solutions"
                ? "Which solution should Sagaro Rules load?"
                : "Which project should Sagaro Rules load?",
            ignoreFocusOut: true,
          },
        );
        return item?.path;
      },
    });
    if (choice?.picked) await this.context.workspaceState.update(WORKSPACE_KEY, choice.path);
    return choice?.path;
  }

  /** Starts the server for a command; tells the user plainly when it can't. */
  private async ensureStarted(): Promise<boolean> {
    if (await this.manager.start()) return true;
    const message = this.manager.snapshot().message ?? "The Sagaro Rules server couldn't start.";
    const choice = await vscode.window.showErrorMessage(message, "Show Log");
    if (choice === "Show Log") this.output.show();
    return false;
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
      this.rules = result.rules;
    } catch (error) {
      this.log(`listRules failed: ${error instanceof Error ? error.message : String(error)}`);
      this.ruleCounts = undefined;
      this.rules = undefined;
    }
    this.updateStatus();
  }

  /**
   * The hover on Sagaro diagnostics (SR0001–SR4999): the rule's layer, its file (a store file too,
   * outside the workspace) and what shadows it, from the last `listRules`. Before the server has
   * listed the rules, a store rule's message still names its file.
   */
  private ruleHover(document: vscode.TextDocument, position: vscode.Position): vscode.Hover | undefined {
    const diagnostics = vscode.languages
      .getDiagnostics(document.uri)
      .filter((d) => d.range.contains(position) && isSagaroRuleId(diagnosticCode(d.code)));
    const storeHome = this.storeHome ?? defaultStoreHome(process.env, homedir(), this.platform);
    const seen = new Set<string>();
    const blocks: vscode.MarkdownString[] = [];
    for (const diagnostic of diagnostics) {
      const id = diagnosticCode(diagnostic.code)?.toUpperCase();
      if (!id || seen.has(id)) continue;
      seen.add(id);
      const origin = ruleOrigin({
        id,
        message: diagnostic.message,
        rules: this.rules,
        storeHome,
        platform: this.platform,
      });
      if (!origin) continue;
      const markdown = new vscode.MarkdownString(
        ruleHoverMarkdown(origin, {
          file: (path) => vscode.Uri.file(path).toString(),
          showRule: (rule) => `command:sagaroRules.showRules?${encodeURIComponent(JSON.stringify([rule]))}`,
        }),
      );
      markdown.isTrusted = { enabledCommands: ["sagaroRules.showRules"] };
      blocks.push(markdown);
    }
    return blocks.length > 0 ? new vscode.Hover(blocks) : undefined;
  }

  /** The workspace's projects: from the server when it offers `listProjects`, else the .csproj files. */
  private projects(): Promise<ProjectInfo[]> {
    if (!this.projectsCache) {
      this.projectsCache = this.loadProjects().catch((error: unknown) => {
        this.projectsCache = undefined;
        this.log(`Couldn't list projects: ${error instanceof Error ? error.message : String(error)}`);
        return [];
      });
    }
    return this.projectsCache;
  }

  private async loadProjects(): Promise<ProjectInfo[]> {
    if (this.manager.supports("listProjects") && this.manager.snapshot().status === "ready") {
      const result = (await this.manager.request("listProjects", {})) as ListProjectsResult;
      return result.projects;
    }
    const api = pathApi(this.platform);
    const files = await vscode.workspace.findFiles("**/*.csproj", EXCLUDE_GLOB);
    const projects = files.map((u) => ({ name: api.basename(u.fsPath, ".csproj"), path: u.fsPath }));
    // Not from the server, so don't keep it past the next load.
    if (this.manager.snapshot().status !== "ready") this.projectsCache = undefined;
    return projects.sort((a, b) => a.name.localeCompare(b.name));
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
      projects: await this.projects(),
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
        if (d.uri.scheme === "file" && isRuleFile(d.uri.fsPath)) void this.recommendYaml();
      }),
    );
    if (vscode.workspace.textDocuments.some((d) => d.uri.scheme === "file" && isRuleFile(d.uri.fsPath))) {
      void this.recommendYaml();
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
      rules.onDidCreate((u) => void this.onRuleFileCreated(u.fsPath)),
    );
  }

  /** One-time offer of Red Hat's YAML extension, which gives rule files autocomplete via our schema. */
  private async recommendYaml(): Promise<void> {
    if (vscode.extensions.getExtension(YAML_EXTENSION)) return;
    if (this.context.globalState.get<boolean>(YAML_PROMPT_KEY)) return;
    await this.context.globalState.update(YAML_PROMPT_KEY, true);
    const choice = await vscode.window.showInformationMessage(
      "Install Red Hat's YAML extension for autocomplete and checks in Sagaro rule files?",
      "Install",
      "Not now",
    );
    if (choice === "Install") {
      await vscode.commands.executeCommand("workbench.extensions.installExtension", YAML_EXTENSION);
    }
  }

  // The reload gap (design.md section 15)

  private ruleCreatedDeps() {
    return {
      platform: this.platform,
      enabled: () => readSettings().reloadProjectsAfterCreate,
      touch: (paths: readonly string[]) => this.touchQueue.touch(paths),
      info: (message: string) => void vscode.window.showInformationMessage(message),
      log: (message: string) => this.log(message),
      openDocuments: () =>
        vscode.workspace.textDocuments.filter((d) => d.uri.scheme === "file").map((d) => d.uri.fsPath),
      waitForDiagnostic: (id: string, paths: readonly string[], timeoutMs: number) =>
        this.waitForDiagnostic(id, paths, timeoutMs),
      offerRestart: async (message: string) =>
        (await vscode.window.showWarningMessage(message, RESTART_CSHARP)) === RESTART_CSHARP,
      restartCSharp: async () => {
        try {
          await vscode.commands.executeCommand("dotnet.restartServer");
        } catch {
          void vscode.window.showWarningMessage(
            "Couldn't restart the C# language server. Run Developer: Reload Window instead.",
          );
        }
      },
    };
  }

  private async onRuleCreatedInEditor(result: CreateRuleResult, matchPaths: string[]): Promise<void> {
    this.createdByUs.add(result.path);
    await this.runAfterCreated({
      id: result.id,
      path: result.path,
      projectsToReload: result.projectsToReload,
      matchPaths,
      origin: "editor",
    });
  }

  /** A rule file appeared that we didn't write (e.g. the analyzer's Ctrl+. "create rule"). */
  private async onRuleFileCreated(path: string): Promise<void> {
    // The watcher can beat createRule's response; give it a moment to mark the file as ours
    // (and the writer a moment to finish the file).
    await new Promise((resolve) => setTimeout(resolve, NEW_RULE_FILE_SETTLE_MS));
    if (this.createdByUs.has(path)) return;
    this.createdByUs.add(path);
    let draft: RuleDraft | undefined;
    try {
      const parsed = parseRuleFile(await fsp.readFile(path, "utf8"));
      if (parsed.ok) draft = parsed.draft;
    } catch {
      // Unreadable for now; the id comes from the file name.
    }
    const id = draft?.id ?? ruleIdFromFileName(path) ?? pathApi(this.platform).basename(path);
    const projectsToReload = projectsForRuleFile(path, await this.projects(), this.platform);

    let matchPaths: string[] = [];
    if (draft?.match && this.manager.snapshot().status === "ready") {
      try {
        const preview = (await this.manager.request("previewMatches", {
          rule: draft,
          maxResults: readSettings().previewMaxResults,
        })) as PreviewMatchesResult;
        matchPaths = [...new Set(preview.matches.map((m) => m.path))];
      } catch (error) {
        this.log(
          `Preview for the new rule failed: ${error instanceof Error ? error.message : String(error)}`,
        );
      }
    }
    await this.runAfterCreated({ id, path, projectsToReload, matchPaths, origin: "file" });
  }

  private async onDismissalFileCreated(projectsToReload: readonly string[]): Promise<void> {
    const outcome = await afterDismissalFileCreated(this.ruleCreatedDeps(), projectsToReload);
    this.log(`dismissed.yaml created: ${outcome} (${projectsToReload.length} project file(s)).`);
  }

  private async runAfterCreated(event: RuleCreatedEvent): Promise<void> {
    const outcome = await afterRuleCreated(this.ruleCreatedDeps(), event);
    this.log(`${event.id}: ${outcome} (${event.projectsToReload.length} project file(s)).`);
  }

  private waitForDiagnostic(id: string, paths: readonly string[], timeoutMs: number): Promise<boolean> {
    const uris = paths.map((p) => vscode.Uri.file(p));
    const present = () =>
      uris.some((u) => vscode.languages.getDiagnostics(u).some((d) => diagnosticCode(d.code) === id));
    if (present()) return Promise.resolve(true);
    return new Promise((resolve) => {
      const done = (found: boolean) => {
        clearTimeout(timer);
        subscription.dispose();
        resolve(found);
      };
      const subscription = vscode.languages.onDidChangeDiagnostics(() => {
        if (present()) done(true);
      });
      const timer = setTimeout(() => done(false), timeoutMs);
    });
  }

  // Commands

  private registerCommands(): void {
    const register = (id: string, run: (...args: unknown[]) => unknown) =>
      this.subscriptions.push(vscode.commands.registerCommand(id, run));
    register("sagaroRules.createRuleFromSelection", () => this.createRuleFromSelection());
    register("sagaroRules.createRule", () => this.openEditor({ view: "ruleEditor", mode: "create" }));
    register("sagaroRules.editRule", (uri) => this.editRule(uri instanceof vscode.Uri ? uri : undefined));
    register("sagaroRules.previewMatches", (uri) =>
      this.previewRule(uri instanceof vscode.Uri ? uri : undefined),
    );
    register("sagaroRules.showSuggestions", () => this.openEditor({ view: "discovery" }));
    register("sagaroRules.showRules", (focus) =>
      this.openEditor(typeof focus === "string" ? { view: "rules", focus } : { view: "rules" }),
    );
    register("sagaroRules.restartServer", () => this.manager.restart());
    register("sagaroRules.reloadProjects", () => this.reloadProjects());
    register("sagaroRules.showOutput", () => this.output.show());
    register("sagaroRules.showMenu", () => this.showMenu());
    // Settings are VS Code configuration; About is the extension's page (app standard §5 exception).
    register("sagaroRules.openSettings", () =>
      vscode.commands.executeCommand("workbench.action.openSettings", "@ext:sagaro.sagaro-rules"),
    );
  }

  private async openEditor(view: ViewState): Promise<void> {
    this.panels.open(view);
    await this.ensureStarted();
  }

  private async createRuleFromSelection(): Promise<void> {
    const editor = vscode.window.activeTextEditor;
    if (!editor || editor.selection.isEmpty || !isCSharp(editor.document)) {
      void vscode.window.showInformationMessage("Select some C# code first, then create a rule from it.");
      return;
    }
    const document = editor.document;
    const selection = editor.selection;
    const before = document.getText(selection).trim();
    const path = document.uri.fsPath;
    const view: RuleEditorView = {
      view: "ruleEditor",
      mode: "create",
      example: {
        before,
        context: { path, position: { line: selection.start.line, character: selection.start.character } },
      },
    };

    if (!(await this.ensureStarted())) return;
    if (this.manager.supports("generalizeSelection")) {
      if (document.isDirty) this.sync.changed(path, document.getText());
      this.sync.flush(path);
      try {
        const result = (await vscode.window.withProgress(
          { location: vscode.ProgressLocation.Window, title: "Sagaro Rules: reading the selection…" },
          () =>
            this.manager.request("generalizeSelection", {
              path,
              range: {
                start: { line: selection.start.line, character: selection.start.character },
                end: { line: selection.end.line, character: selection.end.character },
              },
            }),
        )) as GeneralizeSelectionResult;
        const draft = await this.chooseDraft(result);
        if (draft === null) return; // cancelled
        if (draft) view.draft = draft;
        else if (result.errors[0]) this.log(`generalizeSelection: ${result.errors[0].message}`);
      } catch (error) {
        this.log(`generalizeSelection failed: ${error instanceof Error ? error.message : String(error)}`);
      }
    }
    this.panels.open(view);
  }

  /** The draft to start from; asks when there's a choice. null: the user cancelled. */
  private async chooseDraft(result: GeneralizeSelectionResult): Promise<RuleDraft | undefined | null> {
    if (result.alternatives.length <= 1) return result.alternatives[0]?.draft ?? result.draft ?? undefined;
    const item = await vscode.window.showQuickPick(
      result.alternatives.map((a) => ({ label: a.label, detail: a.draft.match, draft: a.draft })),
      { title: `Create a rule for ${result.display}`, placeHolder: "What should the rule do?" },
    );
    return item ? item.draft : null;
  }

  private async ruleFileFromUser(uri: vscode.Uri | undefined): Promise<string | undefined> {
    if (uri && isRuleFile(uri.fsPath)) return uri.fsPath;
    const active = vscode.window.activeTextEditor?.document.uri;
    if (!uri && active && active.scheme === "file" && isRuleFile(active.fsPath)) return active.fsPath;
    if (!(await this.ensureStarted())) return undefined;
    const rules = (await this.manager.request("listRules", {})) as ListRulesResult;
    if (rules.rules.length === 0) {
      void vscode.window.showInformationMessage(
        "There are no rules yet. Create one with Sagaro Rules: Create Rule….",
      );
      return undefined;
    }
    const item = await vscode.window.showQuickPick(
      rules.rules.map((r) => ({
        label: r.id,
        description: r.title,
        detail: `${LAYER_TEXT[r.layer]?.short ?? r.layer} · ${vscode.workspace.asRelativePath(r.path)}${r.enabled ? "" : " · off"}${r.shadowedBy ? " · shadowed" : ""}`,
        path: r.path,
      })),
      { title: "Sagaro Rules", placeHolder: "Which rule?", matchOnDescription: true },
    );
    return item?.path;
  }

  /**
   * A rule file as a draft plus where it lives. The server's `readRule` is the judge when the
   * file is saved; an unsaved buffer (which the server can't see) is read here.
   */
  private async readRule(path: string): Promise<ReadRuleResult | undefined> {
    const uri = vscode.Uri.file(path);
    const open = vscode.workspace.textDocuments.find((d) => d.uri.fsPath === uri.fsPath);
    if (!open?.isDirty && (await this.ensureStarted()) && this.manager.supports("readRule")) {
      try {
        return (await this.manager.request("readRule", { path })) as ReadRuleResult;
      } catch (error) {
        void vscode.window.showErrorMessage(
          `${vscode.workspace.asRelativePath(path)}: ${error instanceof Error ? error.message : String(error)}`,
        );
        return undefined;
      }
    }
    const document = open ?? (await vscode.workspace.openTextDocument(uri));
    const parsed = parseRuleFile(document.getText());
    if (!parsed.ok) {
      void vscode.window.showErrorMessage(`${vscode.workspace.asRelativePath(path)}: ${parsed.message}`);
      return undefined;
    }
    const location = ruleLocation(path, await this.projects(), this.platform);
    return { draft: parsed.draft, layer: location.layer, projectPath: location.projectPath, errors: [] };
  }

  private async editRule(uri: vscode.Uri | undefined): Promise<void> {
    const path = await this.ruleFileFromUser(uri);
    if (!path) return;
    const rule = await this.readRule(path);
    if (!rule) return;
    await this.openEditor({
      view: "ruleEditor",
      mode: "edit",
      draft: rule.draft,
      layer: rule.layer,
      projectPath: rule.projectPath,
      rulePath: path,
    });
  }

  private async previewRule(uri: vscode.Uri | undefined): Promise<void> {
    const path = await this.ruleFileFromUser(uri);
    if (!path) return;
    const draft = (await this.readRule(path))?.draft;
    if (!draft || !(await this.ensureStarted())) return;
    const maxResults = readSettings().previewMaxResults;
    let result: PreviewMatchesResult;
    try {
      result = (await vscode.window.withProgress(
        {
          location: vscode.ProgressLocation.Notification,
          title: `Finding matches for ${draft.id ?? "the rule"}…`,
          cancellable: true,
        },
        (_progress, token) => {
          const controller = new AbortController();
          token.onCancellationRequested(() => controller.abort());
          return this.manager.request("previewMatches", { rule: draft, maxResults }, controller.signal);
        },
      )) as PreviewMatchesResult;
    } catch (error) {
      if (isRecord(error) && error["code"] === -32800) return;
      void vscode.window.showErrorMessage(
        `Preview failed: ${error instanceof Error ? error.message : String(error)}`,
      );
      return;
    }
    const [firstError] = result.errors;
    if (firstError) {
      void vscode.window.showErrorMessage(`${draft.id ?? "The rule"}: ${firstError.message}`);
      return;
    }
    if (result.totalMatches === 0) {
      void vscode.window.showInformationMessage(`${draft.id ?? "The rule"} matches nothing in the solution.`);
      return;
    }
    const shown = result.truncated ? ` (first ${result.matches.length})` : "";
    const item = await vscode.window.showQuickPick(
      result.matches.map((m) => ({
        label: m.lineText.trim(),
        description: `${vscode.workspace.asRelativePath(m.path)}:${m.range.start.line + 1}`,
        ...(m.replacement !== undefined ? { detail: `→ ${m.replacement}` } : {}),
        match: m,
      })),
      {
        title: `${draft.id ?? "Rule"}: ${result.totalMatches} matches in ${result.fileCount} files${shown}`,
        matchOnDescription: true,
        matchOnDetail: true,
      },
    );
    if (item) await this.openLocation(item.match.path, item.match.range);
  }

  private async reloadProjects(): Promise<void> {
    const projects = await this.projects();
    if (projects.length === 0) {
      void vscode.window.showInformationMessage("No projects to reload.");
      return;
    }
    void vscode.window.showInformationMessage(
      `Reloading ${projects.length} project${projects.length === 1 ? "" : "s"}…`,
    );
    const report = await this.touchQueue.touch(projects.map((p) => p.path));
    if (report.failed.length > 0) {
      void vscode.window.showWarningMessage(
        `Couldn't touch ${report.failed.length} project file(s). The output log has the details.`,
      );
    }
  }

  private async showMenu(): Promise<void> {
    const items: (vscode.QuickPickItem & { command: string })[] = [
      { label: "$(add) Create Rule…", command: "sagaroRules.createRule" },
      { label: "$(edit) Edit Rule", command: "sagaroRules.editRule" },
      { label: "$(list-unordered) Show Rules", command: "sagaroRules.showRules" },
      { label: "$(lightbulb) Show Suggestions", command: "sagaroRules.showSuggestions" },
      { label: "$(refresh) Reload Projects", command: "sagaroRules.reloadProjects" },
      { label: "$(debug-restart) Restart Server", command: "sagaroRules.restartServer" },
      { label: "$(output) Show Output", command: "sagaroRules.showOutput" },
      { label: "$(settings-gear) Open Settings", command: "sagaroRules.openSettings" },
    ];
    const item = await vscode.window.showQuickPick(items, { title: "Sagaro Rules" });
    if (item) await vscode.commands.executeCommand(item.command);
  }

  private async openLocation(
    path: string,
    range?: { start: { line: number; character: number }; end: { line: number; character: number } },
  ): Promise<void> {
    const selection = range
      ? new vscode.Range(range.start.line, range.start.character, range.end.line, range.end.character)
      : undefined;
    try {
      await vscode.window.showTextDocument(vscode.Uri.file(path), {
        viewColumn: vscode.ViewColumn.One,
        preview: false,
        ...(selection ? { selection } : {}),
      });
    } catch (error) {
      void vscode.window.showErrorMessage(
        `Couldn't open ${path}: ${error instanceof Error ? error.message : String(error)}`,
      );
    }
  }
}
