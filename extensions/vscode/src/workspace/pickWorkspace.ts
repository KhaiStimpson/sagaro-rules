import { existsSync } from "node:fs";
import * as vscode from "vscode";
import type { Platform } from "../paths";
import { EXCLUDE_GLOB } from "../paths";
import { readDefaultSolution } from "../settings";
import { selectWorkspace } from "./selectWorkspace";

const WORKSPACE_KEY = "sagaroRules.workspace";

/** The solution or project to load (`selectWorkspace`), asking with a QuickPick and remembering the answer. */
export async function pickWorkspace(
  context: vscode.ExtensionContext,
  platform: Platform,
): Promise<string | undefined> {
  const folders = (vscode.workspace.workspaceFolders ?? []).map((f) => f.uri.fsPath);
  const remembered = context.workspaceState.get<string>(WORKSPACE_KEY);
  const choice = await selectWorkspace({
    platform,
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
  if (choice?.picked) await context.workspaceState.update(WORKSPACE_KEY, choice.path);
  return choice?.path;
}
