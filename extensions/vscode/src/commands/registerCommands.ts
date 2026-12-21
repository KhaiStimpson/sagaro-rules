import * as vscode from "vscode";
import type { CommandContext } from "./commandContext";
import { openEditor } from "./commandContext";
import { createRuleFromSelection } from "./createRuleFromSelection";
import { editRule } from "./editRule";
import { previewRule } from "./previewRule";
import { reloadProjects } from "./reloadProjects";
import { showMenu } from "./showMenu";

/** Registers every `sagaroRules.*` command. */
export function registerCommands(context: CommandContext): vscode.Disposable[] {
  const registered: vscode.Disposable[] = [];
  const register = (id: string, run: (...args: unknown[]) => unknown) =>
    registered.push(vscode.commands.registerCommand(id, run));
  register("sagaroRules.createRuleFromSelection", () => createRuleFromSelection(context));
  register("sagaroRules.createRule", () => openEditor(context, { view: "ruleEditor", mode: "create" }));
  register("sagaroRules.editRule", (uri) => editRule(context, uri instanceof vscode.Uri ? uri : undefined));
  register("sagaroRules.previewMatches", (uri) =>
    previewRule(context, uri instanceof vscode.Uri ? uri : undefined),
  );
  register("sagaroRules.showSuggestions", () => openEditor(context, { view: "discovery" }));
  register("sagaroRules.showRules", (focus) =>
    openEditor(context, typeof focus === "string" ? { view: "rules", focus } : { view: "rules" }),
  );
  register("sagaroRules.restartServer", () => context.manager.restart());
  register("sagaroRules.reloadProjects", () => reloadProjects(context));
  register("sagaroRules.showOutput", () => context.output.show());
  register("sagaroRules.showMenu", () => showMenu());
  // Settings are VS Code configuration; About is the extension's page (app standard §5 exception).
  register("sagaroRules.openSettings", () =>
    vscode.commands.executeCommand("workbench.action.openSettings", "@ext:sagaro.sagaro-rules"),
  );
  return registered;
}
