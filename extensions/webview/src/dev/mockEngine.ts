/*
 * A toy stand-in for the server's matcher and inference, good enough to drive the UI with the
 * fixtures. It is not the real engine and makes no attempt at C# semantics.
 */
import type {
  CreateRuleParams,
  CreateRuleResult,
  InferRuleParams,
  InferRuleResult,
  PreviewMatchesParams,
  PreviewMatchesResult,
  ProtocolError,
  RuleDraft,
  TextSpan,
} from "../protocol/types";
import { isProjectLayer, isStoreLayer } from "../protocol/types";
import type { Site } from "./fixtures";
import {
  DATETIME_NOW,
  IS_NULL_OR_WHITE_SPACE,
  NEW_HTTP_CLIENT,
  PROJECTS,
  ROOT,
  STORE,
  TO_STRING,
  toMatch,
} from "./fixtures";

const PLACEHOLDER = /\$([A-Za-z_][A-Za-z0-9_]*)(?::[^$]+)?\$/g;

export function patternProblems(pattern: string, field = "match"): ProtocolError[] {
  const dollars = [...pattern].filter((c) => c === "$").length;
  if (dollars % 2 === 1) {
    const at = pattern.lastIndexOf("$");
    return [
      {
        message: "A placeholder isn't closed: add a $ after its name.",
        field,
        span: { start: at, length: 1 },
      },
    ];
  }
  let depth = 0;
  for (let i = 0; i < pattern.length; i++) {
    const c = pattern[i];
    if (c === "(") depth++;
    if (c === ")") depth--;
    if (depth < 0) return [{ message: "Unexpected ')'.", field, span: { start: i, length: 1 } }];
  }
  if (depth > 0) {
    return [
      { message: "Expected ')' to close the call.", field, span: { start: pattern.length - 1, length: 1 } },
    ];
  }
  return [];
}

function sitesFor(pattern: string): Site[] {
  if (/IsNullOrWhiteSpace\s*\(/.test(pattern)) return IS_NULL_OR_WHITE_SPACE;
  if (/DateTime\.Now\b/.test(pattern)) return DATETIME_NOW;
  if (/new\s+(System\.Net\.Http\.)?HttpClient\s*\(/.test(pattern)) return NEW_HTTP_CLIENT;
  if (/\.ToString\(\)/.test(pattern)) return TO_STRING;
  return [];
}

function placeholderNames(pattern: string): string[] {
  return [...pattern.matchAll(PLACEHOLDER)].map((m) => m[1] ?? "");
}

function fill(template: string, names: string[], args: string[]): string {
  return template.replace(PLACEHOLDER, (whole, name: string) => {
    const i = names.indexOf(name);
    return i >= 0 && args[i] !== undefined ? (args[i] ?? whole) : whole;
  });
}

export function previewMatches(params: PreviewMatchesParams): PreviewMatchesResult {
  const pattern = params.pattern ?? params.rule?.match ?? "";
  const replace = params.replace ?? params.rule?.replace;
  const errors = [...patternProblems(pattern), ...(replace ? patternProblems(replace, "replace") : [])];
  const base = { solutionVersion: 7, elapsedMs: 12 };
  if (errors.length > 0) {
    return { ...base, totalMatches: 0, fileCount: 0, projectCount: 0, truncated: false, errors, matches: [] };
  }
  const names = placeholderNames(pattern);
  let sites = sitesFor(pattern);
  if (params.projects?.length) sites = sites.filter((s) => params.projects?.includes(s.project));
  const max = params.maxResults ?? 1000;
  const matches = sites
    .slice(0, max)
    .map((s) => toMatch(s, replace ? fill(replace, names, s.args) : undefined));
  return {
    ...base,
    elapsedMs: 8 + sites.length,
    totalMatches: sites.length,
    fileCount: new Set(sites.map((s) => s.file)).size,
    projectCount: new Set(sites.map((s) => s.project)).size,
    truncated: sites.length > max,
    errors: [],
    matches,
  };
}

/** Longest common substring that looks like an expression (identifiers, dots, calls). */
function sharedExpression(a: string, b: string): string | undefined {
  let best = "";
  for (let i = 0; i < a.length; i++) {
    for (let j = i + best.length + 1; j <= a.length; j++) {
      const candidate = a.slice(i, j);
      if (!b.includes(candidate)) break;
      if (candidate.length > best.length) best = candidate;
    }
  }
  let trimmed = best.replace(/^[^A-Za-z_(]+/, "").replace(/[^A-Za-z0-9_)\]]+$/, "");
  while (patternProblems(trimmed).length > 0 && /[()]$|^[()]/.test(trimmed)) {
    trimmed = /[()]$/.test(trimmed) ? trimmed.slice(0, -1) : trimmed.slice(1);
  }
  const balanced = patternProblems(trimmed).length === 0;
  return trimmed.length >= 2 && balanced && /^[A-Za-z_(]/.test(trimmed) ? trimmed : undefined;
}

function spans(text: string, needle: string): TextSpan[] {
  const found: TextSpan[] = [];
  let at = text.indexOf(needle);
  while (at >= 0) {
    found.push({ start: at, length: needle.length });
    at = text.indexOf(needle, at + needle.length);
  }
  return found;
}

export function inferRule({ before, after }: InferRuleParams): InferRuleResult {
  const b = before.trim();
  const a = after.trim();
  const errors = [
    ...patternProblems(b).map((e) => ({ message: `Before isn't complete C#: ${e.message}` })),
    ...patternProblems(a).map((e) => ({ message: `After isn't complete C#: ${e.message}` })),
  ];
  if (errors.length > 0) return { draft: {}, placeholders: [], ambiguities: [], errors };
  const shared = sharedExpression(b, a);
  if (!shared || b === a) {
    return { draft: { match: b, replace: a }, placeholders: [], ambiguities: [], errors: [] };
  }
  const type = /IsNullOrWhiteSpace|IsNullOrEmpty/.test(b) ? "string" : undefined;
  const name = "value";
  const ph = `$${name}$`;
  const typed = type ? `$${name}:${type}$` : ph;
  const beforeSpans = spans(b, shared);
  const placeholder = {
    name,
    ...(type ? { type } : {}),
    text: shared,
    before: beforeSpans,
    after: spans(a, shared),
  };
  const match = b.split(shared).join(typed);
  const replace = a.split(shared).join(ph);
  const draft: RuleDraft = {
    title: `Use ${replace} instead of ${b.split(shared).join(ph)}`,
    message: `Use ${replace} instead of ${b.split(shared).join(ph)}`,
    match,
    replace,
  };
  const ambiguities =
    beforeSpans.length > 1
      ? [
          {
            message: `${shared} appears ${beforeSpans.length} times in Before. Should every copy be the same placeholder?`,
            options: [
              { label: "Yes, the same code each time", draft, placeholders: [placeholder] },
              {
                label: "No, only the first",
                draft: { match: b.replace(shared, typed), replace: a.split(shared).join(ph) },
                placeholders: [{ ...placeholder, before: beforeSpans.slice(0, 1) }],
              },
            ],
          },
        ]
      : [];
  return { draft, placeholders: [placeholder], ambiguities, errors: [] };
}

let nextId = 4;
let nextStoreId = 5;

function slug(title: string): string {
  return (
    title
      .toLowerCase()
      .replace(/[^a-z0-9]+/g, "-")
      .replace(/^-|-$/g, "")
      .slice(0, 40) || "rule"
  );
}

export function createRule({ draft, layer, projectPath }: CreateRuleParams): CreateRuleResult {
  const store = isStoreLayer(layer);
  const id = draft.id ?? (store ? `SR${4000 + nextStoreId++}` : `SR${String(nextId++).padStart(4, "0")}`);
  const project = PROJECTS.find((p) => p.path === projectPath);
  const repoStore = `${STORE.home}/repos/${STORE.repoKey}`;
  const folder =
    layer === "global"
      ? `${STORE.home}/global/rules`
      : layer === "userRepo"
        ? `${repoStore}/rules`
        : layer === "userProject"
          ? `${repoStore}/projects/${project?.name ?? ".root"}/rules`
          : `${layer === "project" && project ? `${ROOT}/${project.name}` : ROOT}/.sagaro/rules`;
  const path = `${folder}/${id}-${slug(draft.title ?? id)}.yaml`;
  const lines = [`id: ${id}`];
  if (draft.title) lines.push(`title: ${JSON.stringify(draft.title)}`);
  lines.push(`severity: ${draft.severity ?? "warning"}`);
  if (draft.message) lines.push(`message: ${JSON.stringify(draft.message)}`);
  if (draft.match) lines.push(`match: ${JSON.stringify(draft.match)}`);
  if (draft.replace) lines.push(`replace: ${JSON.stringify(draft.replace)}`);
  return {
    id,
    path,
    content: `${lines.join("\n")}\n`,
    projectsToReload: isProjectLayer(layer) && project ? [project.path] : PROJECTS.map((p) => p.path),
  };
}
