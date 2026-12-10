/*
 * Whether a rule from `listRules` runs, and why not. Plain functions (no Preact) so the VS Code
 * host's hover says exactly what the rules list says.
 */
import type { RuleSummary } from "../protocol/types";
import { splitPath } from "./paths";

export type RuleStatusKind = "runs" | "partly" | "overridden" | "shadowed" | "off" | "nowhere";

/** "Shadowed by" + the file + "" reads as one sentence; `by` is the file that wins, when one does. */
export type RuleStatus = {
  kind: RuleStatusKind;
  /** The words before the file, or the whole status when there is no file. */
  text: string;
  /** The rule file that wins over this one. */
  by?: string;
  /** The words after the file. */
  after?: string;
};

/** True when the rule never reports here (it is shadowed, overridden everywhere, or off). */
export function isNotRunning(status: RuleStatus): boolean {
  return status.kind === "shadowed" || status.kind === "overridden" || status.kind === "off";
}

export function ruleStatus(rule: RuleSummary): RuleStatus {
  if (rule.shadowedBy) return { kind: "shadowed", text: "Shadowed by", by: rule.shadowedBy };
  if (!rule.enabled) return { kind: "off", text: "Off (enabled: false)" };
  const projects = rule.projects ?? [];
  const [winner] = rule.overriddenBy ?? [];
  if (projects.length === 0 && winner) return { kind: "overridden", text: "Overridden by", by: winner };
  if (projects.length === 0) return { kind: "nowhere", text: "Runs in no project (check its scope)" };
  if (winner) return { kind: "partly", text: "Runs; overridden by", by: winner, after: " in other projects" };
  return { kind: "runs", text: "Runs" };
}

/** The status as one line of plain text, naming the winning file by its file name. */
export function statusLine(status: RuleStatus): string {
  return status.by ? `${status.text} ${splitPath(status.by).name}${status.after ?? ""}` : status.text;
}

/** Sagaro rule ids a diagnostic can carry: SR0001–SR4999 (SR9xxx are discovery and file problems). */
export function isSagaroRuleId(code: string | undefined): code is string {
  if (!code) return false;
  const match = /^SR(\d{4})$/i.exec(code.trim());
  const number = match?.[1] ? Number(match[1]) : 0;
  return number >= 1 && number <= 4999;
}

/**
 * The rule file a diagnostic with `id` came from: the one that runs (has projects and isn't
 * shadowed), else the first with that id. Undefined when no rule has the id.
 */
export function ruleForId(rules: readonly RuleSummary[], id: string): RuleSummary | undefined {
  const same = rules.filter((r) => r.id.toUpperCase() === id.toUpperCase());
  return same.find((r) => !r.shadowedBy && r.enabled && (r.projects?.length ?? 0) > 0) ?? same[0];
}
