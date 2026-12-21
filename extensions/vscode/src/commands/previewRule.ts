import * as vscode from "vscode";
import { errorMessage } from "../errorMessage";
import type { PreviewMatchesResult } from "../protocol";
import { isRecord } from "../protocol";
import { ErrorCodes } from "../server/channel";
import { readSettings } from "../settings";
import { openLocation } from "../ui/openLocation";
import { readRule, ruleFileFromUser } from "./chosenRule";
import type { CommandContext } from "./commandContext";
import { ensureStarted } from "./commandContext";

export async function previewRule(context: CommandContext, uri: vscode.Uri | undefined): Promise<void> {
  const path = await ruleFileFromUser(context, uri);
  if (!path) return;
  const draft = (await readRule(context, path))?.draft;
  if (!draft || !(await ensureStarted(context))) return;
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
        return context.manager.request("previewMatches", { rule: draft, maxResults }, controller.signal);
      },
    )) as PreviewMatchesResult;
  } catch (error) {
    if (isRecord(error) && error["code"] === ErrorCodes.cancelled) return;
    void vscode.window.showErrorMessage(`Preview failed: ${errorMessage(error)}`);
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
  if (item) await openLocation(item.match.path, item.match.range);
}
