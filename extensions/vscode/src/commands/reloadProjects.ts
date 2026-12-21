import * as vscode from "vscode";
import { plural } from "../ui/plural";
import type { CommandContext } from "./commandContext";

export async function reloadProjects(context: CommandContext): Promise<void> {
  const projects = await context.projects.list();
  if (projects.length === 0) {
    void vscode.window.showInformationMessage("No projects to reload.");
    return;
  }
  void vscode.window.showInformationMessage(`Reloading ${plural(projects.length, "project")}…`);
  const report = await context.touchQueue.touch(projects.map((p) => p.path));
  if (report.failed.length > 0) {
    void vscode.window.showWarningMessage(
      `Couldn't touch ${report.failed.length} project file(s). The output log has the details.`,
    );
  }
}
