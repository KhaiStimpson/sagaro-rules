import * as vscode from "vscode";
import { LAYER_TEXT } from "../../../webview/src/ui/layers";
import { errorMessage } from "../errorMessage";
import type { ListRulesResult, ReadRuleResult } from "../protocol";
import { isRuleFile, parseRuleFile, ruleLocation } from "../rules/ruleFiles";
import type { CommandContext } from "./commandContext";
import { ensureStarted } from "./commandContext";

/** The rule file a command was run on, else the one in the active editor, else the user's pick. */
export async function ruleFileFromUser(
  context: CommandContext,
  uri: vscode.Uri | undefined,
): Promise<string | undefined> {
  if (uri && isRuleFile(uri.fsPath)) return uri.fsPath;
  const active = vscode.window.activeTextEditor?.document.uri;
  if (!uri && active && active.scheme === "file" && isRuleFile(active.fsPath)) return active.fsPath;
  if (!(await ensureStarted(context))) return undefined;
  const rules = (await context.manager.request("listRules", {})) as ListRulesResult;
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
export async function readRule(context: CommandContext, path: string): Promise<ReadRuleResult | undefined> {
  const uri = vscode.Uri.file(path);
  const open = vscode.workspace.textDocuments.find((d) => d.uri.fsPath === uri.fsPath);
  if (!open?.isDirty && (await ensureStarted(context)) && context.manager.supports("readRule")) {
    try {
      return (await context.manager.request("readRule", { path })) as ReadRuleResult;
    } catch (error) {
      void vscode.window.showErrorMessage(`${vscode.workspace.asRelativePath(path)}: ${errorMessage(error)}`);
      return undefined;
    }
  }
  const document = open ?? (await vscode.workspace.openTextDocument(uri));
  const parsed = parseRuleFile(document.getText());
  if (!parsed.ok) {
    void vscode.window.showErrorMessage(`${vscode.workspace.asRelativePath(path)}: ${parsed.message}`);
    return undefined;
  }
  const location = ruleLocation(path, await context.projects.list(), context.platform);
  return { draft: parsed.draft, layer: location.layer, projectPath: location.projectPath, errors: [] };
}
