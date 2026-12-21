import * as vscode from "vscode";

/** "Edit in rule editor" and "Preview matches" at the top of every rule file. */
export function registerRuleCodeLenses(): vscode.Disposable {
  return vscode.languages.registerCodeLensProvider(
    [
      { scheme: "file", pattern: "**/.sagaro/rules/*.yaml" },
      { scheme: "file", pattern: "**/.sagaro/rules/*.yml" },
    ],
    {
      provideCodeLenses: (document) => {
        const top = new vscode.Range(0, 0, 0, 0);
        return [
          new vscode.CodeLens(top, {
            title: "Edit in rule editor",
            command: "sagaroRules.editRule",
            arguments: [document.uri],
          }),
          new vscode.CodeLens(top, {
            title: "Preview matches",
            command: "sagaroRules.previewMatches",
            arguments: [document.uri],
          }),
        ];
      },
    },
  );
}
