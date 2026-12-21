import { RpcError } from "../bridge/client";
import { isRecord } from "../protocol/isRecord";
import type { RuleDraft, RuleLayer, Severity } from "../protocol/types";
import { isProjectLayer, SEVERITIES } from "../protocol/types";

/** The rule editor's fields, all as the user typed them. Lists are one entry per line. */
export type RuleForm = {
  id: string;
  title: string;
  severity: Severity;
  message: string;
  match: string;
  replace: string;
  usings: string;
  include: string;
  exclude: string;
  projects: string;
  helpUrl: string;
  bad: string;
  good: string;
  layer: RuleLayer;
  projectPath: string;
};

export const EMPTY_FORM: RuleForm = {
  id: "",
  title: "",
  severity: "warning",
  message: "",
  match: "",
  replace: "",
  usings: "",
  include: "",
  exclude: "",
  projects: "",
  helpUrl: "",
  bad: "",
  good: "",
  layer: "repo",
  projectPath: "",
};

export function isSeverity(value: string): value is Severity {
  return (SEVERITIES as readonly string[]).includes(value);
}

function lines(list: string[] | undefined): string {
  return (list ?? []).join("\n");
}

function splitLines(text: string): string[] {
  return text
    .split(/\r?\n|,/)
    .map((s) => s.trim())
    .filter((s) => s.length > 0);
}

export function formFromDraft(
  draft: RuleDraft | undefined,
  layer: RuleLayer = "repo",
  projectPath: string | null = null,
): RuleForm {
  const d = draft ?? {};
  return {
    id: d.id ?? "",
    title: d.title ?? "",
    severity: d.severity ?? "warning",
    message: d.message ?? "",
    match: d.match ?? "",
    replace: d.replace ?? "",
    usings: lines(d.usings),
    include: lines(d.scope?.include),
    exclude: lines(d.scope?.exclude),
    projects: lines(d.scope?.projects),
    helpUrl: d.helpUrl ?? "",
    bad: d.examples?.bad ?? "",
    good: d.examples?.good ?? "",
    layer,
    projectPath: projectPath ?? "",
  };
}

/** The draft the server gets: empty fields left out, lists split, text trimmed (code kept as typed). */
export function draftFromForm(form: RuleForm, kept: KeptFields = {}): RuleDraft {
  const draft: RuleDraft = { ...kept, severity: form.severity };
  const id = form.id.trim();
  if (id) draft.id = id;
  const title = form.title.trim();
  if (title) draft.title = title;
  const message = form.message.trim();
  if (message) draft.message = message;
  if (form.match.trim()) draft.match = form.match.trim();
  if (form.replace.trim()) draft.replace = form.replace.trim();
  const usings = splitLines(form.usings);
  if (usings.length) draft.usings = usings;
  const helpUrl = form.helpUrl.trim();
  if (helpUrl) draft.helpUrl = helpUrl;
  if (form.bad.trim() || form.good.trim()) {
    draft.examples = {};
    if (form.bad.trim()) draft.examples.bad = form.bad;
    if (form.good.trim()) draft.examples.good = form.good;
  }
  const include = splitLines(form.include);
  const exclude = splitLines(form.exclude);
  const projects = splitLines(form.projects);
  if (include.length || exclude.length || projects.length) {
    draft.scope = {};
    if (include.length) draft.scope.include = include;
    if (exclude.length) draft.scope.exclude = exclude;
    if (projects.length) draft.scope.projects = projects;
  }
  return draft;
}

/** Parts of a draft the form doesn't edit but must hand back unchanged. */
export type KeptFields = Pick<RuleDraft, "require" | "forbid" | "enabled">;

export function keptFields(draft: RuleDraft | undefined): KeptFields {
  const kept: KeptFields = {};
  if (draft?.require) kept.require = draft.require;
  if (draft?.forbid) kept.forbid = draft.forbid;
  if (draft?.enabled !== undefined) kept.enabled = draft.enabled;
  return kept;
}

/** True for `require` and `forbid` rules, which have no pattern. */
export function isStructuralRule(kept: KeptFields): boolean {
  return kept.require !== undefined || kept.forbid !== undefined;
}

/** What's wrong with each field, in words. */
export type Problems = Partial<Record<keyof RuleForm, string>>;

/** Field problems the UI can see without asking the server. */
export function validateForm(form: RuleForm, kept: KeptFields = {}): Problems {
  const problems: Problems = {};
  if (!isStructuralRule(kept) && !form.match.trim())
    problems.match = "Enter a pattern to match, for example System.DateTime.Now.";
  const id = form.id.trim();
  if (id && !/^SR\d{4}$/.test(id)) problems.id = "Use SR followed by four digits, for example SR0042.";
  if (isProjectLayer(form.layer) && !form.projectPath)
    problems.projectPath = "Choose the project the rule is for.";
  const url = form.helpUrl.trim();
  if (url && !/^https?:\/\//i.test(url)) problems.helpUrl = "Use a full http:// or https:// address.";
  return problems;
}

/** Draft fields the server may report problems against that map 1:1 to form fields. */
const SERVER_FIELDS: readonly (keyof RuleForm & keyof RuleDraft)[] = [
  "id",
  "title",
  "message",
  "match",
  "replace",
  "usings",
  "helpUrl",
];

/** Field problems a server error carries in `data.errors`, keyed by draft field. */
export function serverProblems(error: unknown): Problems {
  if (!(error instanceof RpcError) || !isRecord(error.data)) return {};
  const items = error.data["errors"];
  if (!Array.isArray(items)) return {};
  const problems: Problems = {};
  for (const item of items as unknown[]) {
    if (!isRecord(item)) continue;
    const { message, field } = item;
    if (typeof message !== "string") continue;
    const key = SERVER_FIELDS.find((k) => k === field);
    if (key) problems[key] = message;
  }
  return problems;
}
