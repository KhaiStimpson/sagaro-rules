import * as vscode from "vscode";
import { errorMessage } from "../errorMessage";
import type { GeneralizeSelectionResult, RuleDraft, RuleEditorView } from "../protocol";
import { isCSharp } from "../sync/documentSync";
import type { CommandContext } from "./commandContext";
import { ensureStarted } from "./commandContext";

export async function createRuleFromSelection(context: CommandContext): Promise<void> {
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

  if (!(await ensureStarted(context))) return;
  if (context.manager.supports("generalizeSelection")) {
    if (document.isDirty) context.sync.changed(path, document.getText());
    context.sync.flush(path);
    try {
      const result = (await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Window, title: "Sagaro Rules: reading the selection…" },
        () =>
          context.manager.request("generalizeSelection", {
            path,
            range: {
              start: { line: selection.start.line, character: selection.start.character },
              end: { line: selection.end.line, character: selection.end.character },
            },
          }),
      )) as GeneralizeSelectionResult;
      const draft = await chooseDraft(result);
      if (draft === null) return; // cancelled
      if (draft) view.draft = draft;
      else if (result.errors[0]) context.log(`generalizeSelection: ${result.errors[0].message}`);
    } catch (error) {
      context.log(`generalizeSelection failed: ${errorMessage(error)}`);
    }
  }
  context.panels.open(view);
}

/** The draft to start from; asks when there's a choice. null: the user cancelled. */
async function chooseDraft(result: GeneralizeSelectionResult): Promise<RuleDraft | undefined | null> {
  if (result.alternatives.length <= 1) return result.alternatives[0]?.draft ?? result.draft ?? undefined;
  const item = await vscode.window.showQuickPick(
    result.alternatives.map((a) => ({ label: a.label, detail: a.draft.match, draft: a.draft })),
    { title: `Create a rule for ${result.display}`, placeHolder: "What should the rule do?" },
  );
  return item ? item.draft : null;
}
