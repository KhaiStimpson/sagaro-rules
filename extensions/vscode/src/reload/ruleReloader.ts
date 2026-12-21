import { promises as fsp } from "node:fs";
import * as vscode from "vscode";
import { errorMessage } from "../errorMessage";
import type { Platform } from "../paths";
import { pathApi } from "../paths";
import type { CreateRuleResult, PreviewMatchesResult, RuleDraft } from "../protocol";
import { diagnosticCode } from "../rules/diagnosticCode";
import { parseRuleFile, projectsForRuleFile, ruleIdFromFileName } from "../rules/ruleFiles";
import type { ServerManager } from "../server/serverManager";
import { readSettings } from "../settings";
import type { ProjectCache } from "../workspace/projectCache";
import type { ProjectTouchQueue } from "./projectTouch";
import type { RuleCreatedDeps, RuleCreatedEvent } from "./ruleCreated";
import { afterDismissalFileCreated, afterRuleCreated, RecentPaths } from "./ruleCreated";

const RESTART_CSHARP = "Restart C# language server";
const NEW_RULE_FILE_SETTLE_MS = 750;

/** Closes the reload gap (design.md section 14) when a rule file or `dismissed.yaml` appears. */
export class RuleReloader {
  private readonly createdByUs: RecentPaths;

  constructor(
    private readonly manager: ServerManager,
    private readonly projects: ProjectCache,
    private readonly touchQueue: ProjectTouchQueue,
    private readonly platform: Platform,
    private readonly log: (message: string) => void,
  ) {
    this.createdByUs = new RecentPaths(platform);
  }

  private ruleCreatedDeps(): RuleCreatedDeps {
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

  async ruleCreatedInEditor(result: CreateRuleResult, matchPaths: string[]): Promise<void> {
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
  async ruleFileCreated(path: string): Promise<void> {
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
    const projectsToReload = projectsForRuleFile(path, await this.projects.list(), this.platform);

    let matchPaths: string[] = [];
    if (draft?.match && this.manager.snapshot().status === "ready") {
      try {
        const preview = (await this.manager.request("previewMatches", {
          rule: draft,
          maxResults: readSettings().previewMaxResults,
        })) as PreviewMatchesResult;
        matchPaths = [...new Set(preview.matches.map((m) => m.path))];
      } catch (error) {
        this.log(`Preview for the new rule failed: ${errorMessage(error)}`);
      }
    }
    await this.runAfterCreated({ id, path, projectsToReload, matchPaths, origin: "file" });
  }

  async dismissalFileCreated(projectsToReload: readonly string[]): Promise<void> {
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
}
