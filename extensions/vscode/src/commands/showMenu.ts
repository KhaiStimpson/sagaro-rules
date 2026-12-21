import * as vscode from "vscode";

export async function showMenu(): Promise<void> {
  const items: (vscode.QuickPickItem & { command: string })[] = [
    { label: "$(add) Create Rule…", command: "sagaroRules.createRule" },
    { label: "$(edit) Edit Rule", command: "sagaroRules.editRule" },
    { label: "$(list-unordered) Show Rules", command: "sagaroRules.showRules" },
    { label: "$(lightbulb) Show Suggestions", command: "sagaroRules.showSuggestions" },
    { label: "$(refresh) Reload Projects", command: "sagaroRules.reloadProjects" },
    { label: "$(debug-restart) Restart Server", command: "sagaroRules.restartServer" },
    { label: "$(output) Show Output", command: "sagaroRules.showOutput" },
    { label: "$(settings-gear) Open Settings", command: "sagaroRules.openSettings" },
  ];
  const item = await vscode.window.showQuickPick(items, { title: "Sagaro Rules" });
  if (item) await vscode.commands.executeCommand(item.command);
}
