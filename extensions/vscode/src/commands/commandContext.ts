import * as vscode from "vscode";
import type { Platform } from "../paths";
import type { ViewState } from "../protocol";
import type { ProjectTouchQueue } from "../reload/projectTouch";
import type { ServerManager } from "../server/serverManager";
import type { DocumentSync } from "../sync/documentSync";
import type { PanelManager } from "../webview/panels";
import type { ProjectCache } from "../workspace/projectCache";

/** The parts of the extension the commands act on. */
export type CommandContext = {
  readonly manager: ServerManager;
  readonly panels: PanelManager;
  readonly sync: DocumentSync;
  readonly projects: ProjectCache;
  readonly touchQueue: ProjectTouchQueue;
  readonly platform: Platform;
  readonly output: vscode.OutputChannel;
  log(message: string): void;
};

/** Starts the server for a command; tells the user plainly when it can't. */
export async function ensureStarted(context: CommandContext): Promise<boolean> {
  if (await context.manager.start()) return true;
  const message = context.manager.snapshot().message ?? "The Sagaro Rules server couldn't start.";
  const choice = await vscode.window.showErrorMessage(message, "Show Log");
  if (choice === "Show Log") context.output.show();
  return false;
}

export async function openEditor(context: CommandContext, view: ViewState): Promise<void> {
  context.panels.open(view);
  await ensureStarted(context);
}
