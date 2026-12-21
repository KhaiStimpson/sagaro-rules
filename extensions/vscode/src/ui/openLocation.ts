import * as vscode from "vscode";
import { errorMessage } from "../errorMessage";
import type { Range } from "../protocol";

/** Opens a file in the first editor column, with `range` selected. */
export async function openLocation(path: string, range?: Range): Promise<void> {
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
    void vscode.window.showErrorMessage(`Couldn't open ${path}: ${errorMessage(error)}`);
  }
}
