import * as vscode from "vscode";

const YAML_PROMPT_KEY = "sagaroRules.yamlPromptShown";
const YAML_EXTENSION = "redhat.vscode-yaml";

/** One-time offer of Red Hat's YAML extension, which gives rule files autocomplete via our schema. */
export async function recommendYaml(context: vscode.ExtensionContext): Promise<void> {
  if (vscode.extensions.getExtension(YAML_EXTENSION)) return;
  if (context.globalState.get<boolean>(YAML_PROMPT_KEY)) return;
  await context.globalState.update(YAML_PROMPT_KEY, true);
  const choice = await vscode.window.showInformationMessage(
    "Install Red Hat's YAML extension for autocomplete and checks in Sagaro rule files?",
    "Install",
    "Not now",
  );
  if (choice === "Install") {
    await vscode.commands.executeCommand("workbench.extensions.installExtension", YAML_EXTENSION);
  }
}
