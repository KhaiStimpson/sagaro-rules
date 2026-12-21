import type * as vscode from "vscode";
import { readRule, ruleFileFromUser } from "./chosenRule";
import type { CommandContext } from "./commandContext";
import { openEditor } from "./commandContext";

export async function editRule(context: CommandContext, uri: vscode.Uri | undefined): Promise<void> {
  const path = await ruleFileFromUser(context, uri);
  if (!path) return;
  const rule = await readRule(context, path);
  if (!rule) return;
  await openEditor(context, {
    view: "ruleEditor",
    mode: "edit",
    draft: rule.draft,
    layer: rule.layer,
    projectPath: rule.projectPath,
    rulePath: path,
  });
}
