import { parse } from "yaml";
import type { Platform } from "../paths";
import { isUnder, pathApi, samePath } from "../paths";
import type { ProjectInfo, RuleDraft, RuleLayer } from "../protocol";

/** `.sagaro/rules/<file>.yaml` (or `.yml`), on either separator. */
export const RULE_FILE_PATTERN = /[\\/]\.sagaro[\\/]rules[\\/][^\\/]+\.ya?ml$/i;
export const RULE_FILE_GLOB = "**/.sagaro/rules/*.{yaml,yml}";

export function isRuleFile(path: string): boolean {
  return RULE_FILE_PATTERN.test(path);
}

/** The folder a `.sagaro` belongs to: a project folder (project rules) or the repo root. */
export function ruleOwnerFolder(rulePath: string, platform: Platform): string {
  const api = pathApi(platform);
  return api.dirname(api.dirname(api.dirname(rulePath)));
}

export type RuleLocation = { layer: RuleLayer; projectPath: string | null };

/** Project rule when the `.sagaro` sits next to a project file; else a repo rule. */
export function ruleLocation(
  rulePath: string,
  projects: readonly ProjectInfo[],
  platform: Platform,
): RuleLocation {
  const owner = ruleOwnerFolder(rulePath, platform);
  const api = pathApi(platform);
  const project = projects.find((p) => samePath(api.dirname(p.path), owner, platform));
  return project ? { layer: "project", projectPath: project.path } : { layer: "repo", projectPath: null };
}

/**
 * The project files a new rule file applies to, so they can be touched: the project(s) in the
 * folder that owns `.sagaro` for a project rule, else every project under the repo root.
 */
export function projectsForRuleFile(
  rulePath: string,
  projects: readonly ProjectInfo[],
  platform: Platform,
): string[] {
  const owner = ruleOwnerFolder(rulePath, platform);
  const api = pathApi(platform);
  const own = projects.filter((p) => samePath(api.dirname(p.path), owner, platform));
  if (own.length > 0) return own.map((p) => p.path);
  return projects.filter((p) => isUnder(p.path, owner, platform)).map((p) => p.path);
}

/** The rule id a file name starts with (`SR0004-no-foo.yaml` → `SR0004`). */
export function ruleIdFromFileName(rulePath: string): string | undefined {
  return /(?:^|[\\/])(SR\d{4})(?:[-.][^\\/]*)?$/i.exec(rulePath)?.[1]?.toUpperCase();
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function str(value: unknown): string | undefined {
  return typeof value === "string" ? value : typeof value === "number" ? String(value) : undefined;
}

/** A string or a list of strings, as the rule format allows for lists. */
function list(value: unknown): string[] | undefined {
  if (typeof value === "string") return [value];
  if (Array.isArray(value)) return value.filter((v): v is string => typeof v === "string");
  return undefined;
}

const SEVERITIES = ["error", "warning", "info", "hidden"] as const;

export type ParsedRule = { ok: true; draft: RuleDraft } | { ok: false; message: string };

/**
 * Reads a rule file into the draft the rule editor edits. The server stays the judge of whether
 * the rule is valid; this only maps the YAML fields (rule format v1) onto `RuleDraft`.
 */
export function parseRuleFile(text: string): ParsedRule {
  let doc: unknown;
  try {
    doc = parse(text);
  } catch (error) {
    return {
      ok: false,
      message: `The rule file isn't valid YAML: ${error instanceof Error ? error.message : String(error)}`,
    };
  }
  if (!isRecord(doc))
    return { ok: false, message: "The rule file doesn't contain a rule (expected id, title, match…)." };

  const draft: RuleDraft = {};
  const id = str(doc["id"]);
  if (id !== undefined) draft.id = id;
  const title = str(doc["title"]);
  if (title !== undefined) draft.title = title;
  const severity = SEVERITIES.find((s) => s === doc["severity"]);
  if (severity) draft.severity = severity;
  const message = str(doc["message"]);
  if (message !== undefined) draft.message = message;
  if (typeof doc["enabled"] === "boolean") draft.enabled = doc["enabled"];
  const helpUrl = str(doc["helpUrl"]);
  if (helpUrl !== undefined) draft.helpUrl = helpUrl;
  const match = str(doc["match"]);
  if (match !== undefined) draft.match = match;
  const replace = str(doc["replace"]);
  if (replace !== undefined) draft.replace = replace;
  const usings = list(doc["usings"]);
  if (usings) draft.usings = usings;

  const examples = doc["examples"];
  if (isRecord(examples)) {
    const bad = str(examples["bad"]);
    const good = str(examples["good"]);
    draft.examples = { ...(bad !== undefined ? { bad } : {}), ...(good !== undefined ? { good } : {}) };
  }
  const scope = doc["scope"];
  if (isRecord(scope)) {
    const include = list(scope["include"]);
    const exclude = list(scope["exclude"]);
    const projects = list(scope["projects"]);
    draft.scope = {
      ...(include ? { include } : {}),
      ...(exclude ? { exclude } : {}),
      ...(projects ? { projects } : {}),
    };
  }
  const require = doc["require"];
  if (isRecord(require) && (require["on"] === "class" || require["on"] === "method")) {
    const derivesFrom = str(require["derivesFrom"]);
    const withAttribute = str(require["withAttribute"]);
    const anyAttribute = list(require["anyAttribute"]);
    draft.require = {
      on: require["on"],
      ...(derivesFrom !== undefined ? { derivesFrom } : {}),
      ...(withAttribute !== undefined ? { withAttribute } : {}),
      ...(anyAttribute ? { anyAttribute } : {}),
    };
  }
  const forbid = doc["forbid"];
  if (isRecord(forbid)) {
    draft.forbid = { namespaces: list(forbid["namespaces"]) ?? [] };
  }
  return { ok: true, draft };
}
