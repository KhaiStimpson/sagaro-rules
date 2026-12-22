import { homedir } from "node:os";
import * as vscode from "vscode";
import type { Platform } from "../paths";
import type { RuleSummary } from "../protocol";
import { diagnosticCode } from "./diagnosticCode";
import { defaultStoreHome, isSagaroRuleId, ruleHoverMarkdown, ruleOrigin } from "./ruleHover";

/**
 * The hover on Sagaro diagnostics (SR0001–SR8999): the rule's layer, its file (a store file too,
 * outside the workspace) and what shadows it, from the last `listRules`. Before the server has
 * listed the rules, a store rule's message still names its file.
 */
export class RuleHoverProvider implements vscode.HoverProvider {
  /** The last `listRules`. */
  rules: RuleSummary[] | undefined;
  /** `workspaceLoaded.store.home` from a v2 server with the store on. */
  storeHome: string | undefined;

  constructor(private readonly platform: Platform) {}

  provideHover(document: vscode.TextDocument, position: vscode.Position): vscode.Hover | undefined {
    const diagnostics = vscode.languages
      .getDiagnostics(document.uri)
      .filter((d) => d.range.contains(position) && isSagaroRuleId(diagnosticCode(d.code)));
    const storeHome = this.storeHome ?? defaultStoreHome(process.env, homedir(), this.platform);
    const seen = new Set<string>();
    const blocks: vscode.MarkdownString[] = [];
    for (const diagnostic of diagnostics) {
      const id = diagnosticCode(diagnostic.code)?.toUpperCase();
      if (!id || seen.has(id)) continue;
      seen.add(id);
      const origin = ruleOrigin({
        id,
        message: diagnostic.message,
        rules: this.rules,
        storeHome,
        platform: this.platform,
      });
      if (!origin) continue;
      const markdown = new vscode.MarkdownString(
        ruleHoverMarkdown(origin, {
          file: (path) => vscode.Uri.file(path).toString(),
          showRule: (rule) => `command:sagaroRules.showRules?${encodeURIComponent(JSON.stringify([rule]))}`,
        }),
      );
      markdown.isTrusted = { enabledCommands: ["sagaroRules.showRules"] };
      blocks.push(markdown);
    }
    return blocks.length > 0 ? new vscode.Hover(blocks) : undefined;
  }
}
