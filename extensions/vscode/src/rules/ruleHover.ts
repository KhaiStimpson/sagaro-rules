/*
 * The hover on a Sagaro diagnostic (SR0001–SR8999): which layer its rule came from, the rule file
 * (store files live outside the workspace) and whether a repo rule shadows it. Pure functions; the
 * controller registers the hover provider.
 */
import type { LayerText } from "../../../webview/src/ui/layers";
import { LAYER_TEXT } from "../../../webview/src/ui/layers";
import type { RuleStatus } from "../../../webview/src/ui/ruleStatus";
import { isSagaroRuleId, ruleForId, ruleStatus } from "../../../webview/src/ui/ruleStatus";
import type { Platform } from "../paths";
import { pathApi } from "../paths";
import type { RuleLayer, RuleSummary } from "../protocol";

export { isSagaroRuleId };

/** A store rule's diagnostic names its file: `... (SR4001, user store: repos/<key>/rules/<file>.yaml)`. */
export type StoreReference = {
  id: string;
  /** Relative to the store folder, with forward slashes. */
  relativePath: string;
  layer: RuleLayer;
};

const STORE_SUFFIX = /\((SR\d{4}), user store: ([^()]+?)\)\s*$/;

export function parseStoreReference(message: string): StoreReference | undefined {
  const match = STORE_SUFFIX.exec(message);
  const id = match?.[1];
  const relativePath = match?.[2]?.trim().replace(/\\/g, "/");
  if (!id || !relativePath) return undefined;
  let layer: RuleLayer | undefined;
  if (relativePath.startsWith("global/")) layer = "global";
  else if (/^repos\/.+\/projects\/.+\/rules\/[^/]+$/.test(relativePath)) layer = "userProject";
  else if (/^repos\/.+\/rules\/[^/]+$/.test(relativePath)) layer = "userRepo";
  return layer ? { id, relativePath, layer } : undefined;
}

/** What the hover shows about one diagnostic's rule. */
export type RuleOrigin = {
  id: string;
  title?: string;
  layer: RuleLayer;
  /** The rule pack (NuGet package id) a pack rule came in. */
  pack?: string;
  /** The rule file, absolute. */
  path: string;
  /** From `listRules`; unknown when the server hasn't listed the rules (yet). */
  status?: RuleStatus;
};

export type RuleOriginInput = {
  id: string;
  message: string;
  /** The last `listRules` result, if any. */
  rules: readonly RuleSummary[] | undefined;
  /** The user store folder: `workspaceLoaded.store.home`, else `SAGARO_HOME`, else `~/.sagaro`. */
  storeHome: string;
  platform: Platform;
};

/**
 * The rule behind a diagnostic: from `listRules` when the server knows it, else (a store rule) from
 * the store path at the end of the message. Undefined when neither says where the rule is.
 */
export function ruleOrigin(input: RuleOriginInput): RuleOrigin | undefined {
  const rule = input.rules ? ruleForId(input.rules, input.id) : undefined;
  if (rule) {
    return {
      id: rule.id,
      title: rule.title,
      layer: rule.layer,
      ...(rule.pack ? { pack: rule.pack } : {}),
      path: rule.path,
      status: ruleStatus(rule),
    };
  }
  const reference = parseStoreReference(input.message);
  if (!reference || reference.id.toUpperCase() !== input.id.toUpperCase()) return undefined;
  const path = pathApi(input.platform).join(input.storeHome, ...reference.relativePath.split("/"));
  return { id: reference.id, layer: reference.layer, path };
}

/** The store folder when the server hasn't said: `SAGARO_HOME`, else `~/.sagaro` (docs/store.md). */
export function defaultStoreHome(
  env: Record<string, string | undefined>,
  home: string,
  platform: Platform,
): string {
  const configured = env["SAGARO_HOME"]?.trim();
  return configured ? configured : pathApi(platform).join(home, ".sagaro");
}

function escapeMarkdown(text: string): string {
  return text.replace(/[\\`*_{}[\]()#+\-.!|<>]/g, (c) => `\\${c}`);
}

function fileName(path: string): string {
  return path.split(/[\\/]/).pop() ?? path;
}

export type HoverLinks = {
  /** A link target that opens the file (a `file:` URI). */
  file(path: string): string;
  /** A link target that opens the Rules view on this rule (a `command:` URI). */
  showRule(id: string): string;
};

/** The hover's Markdown: one short block per rule. */
export function ruleHoverMarkdown(origin: RuleOrigin, links: HoverLinks): string {
  // A newer server may report a layer this extension doesn't know yet: show its name rather than throw.
  const text: LayerText = LAYER_TEXT[origin.layer] ?? {
    label: origin.layer,
    hint: origin.layer,
    short: origin.layer,
  };
  const lines: string[] = [];
  lines.push(`**Sagaro rule ${origin.id}**${origin.title ? `: ${escapeMarkdown(origin.title)}` : ""}`);
  const pack = origin.pack ? `: ${escapeMarkdown(origin.pack)}` : "";
  lines.push(`Layer: ${escapeMarkdown(text.short)}${pack} (${escapeMarkdown(text.hint.toLowerCase())})`);
  lines.push(`Rule file: [${escapeMarkdown(fileName(origin.path))}](${links.file(origin.path)})`);
  const status = origin.status;
  if (status && status.kind !== "runs") {
    const by = status.by ? ` [${escapeMarkdown(fileName(status.by))}](${links.file(status.by)})` : "";
    lines.push(`Status: ${escapeMarkdown(status.text)}${by}${escapeMarkdown(status.after ?? "")}`);
  }
  lines.push(`[Show in the Rules view](${links.showRule(origin.id)})`);
  // Two trailing spaces: Markdown line breaks inside one paragraph.
  return lines.join("  \n");
}
