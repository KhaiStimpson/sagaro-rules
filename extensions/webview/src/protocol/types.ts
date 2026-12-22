/*
 * Sagaro Rules serve protocol v2: TypeScript mirror of the server's C# DTOs.
 *
 * Source of truth: `src/Sagaro.Rules.Cli/Serve/Protocol` (C#), described in `docs/protocol.md`.
 * Names here are the camelCase of the C# ones. Keep the two in step: change both or neither.
 *
 * Positions are LSP-style: zero-based line and character (UTF-16 code units).
 * Paths are absolute file system paths as the server sees them.
 */

/**
 * The version hosts send in `initialize`. The server answers `min(ours, its own)`; a server that
 * answers 1 has no user store, so hosts fall back to the repo and project layers.
 */
export const PROTOCOL_VERSION = 2;

export type Position = {
  line: number;
  character: number;
};

export type Range = {
  start: Position;
  end: Position;
};

export type Location = {
  path: string;
  range: Range;
};

/** A span inside a piece of text the client sent (a pattern, a before/after snippet). */
export type TextSpan = {
  start: number;
  length: number;
};

export type Severity = "error" | "warning" | "info" | "hidden";

export const SEVERITIES: readonly Severity[] = ["error", "warning", "info", "hidden"];

/**
 * Where a rule file lives, lowest precedence first (docs/store.md). `global`, `userRepo` and
 * `userProject` are the user store (`~/.sagaro`, protocol v2); `repo` and `project` are in the repo.
 */
export type RuleLayer = "global" | "userRepo" | "userProject" | "pack" | "repo" | "project";

/** Every layer, lowest precedence first. */
export const RULE_LAYERS: readonly RuleLayer[] = [
  "global",
  "userRepo",
  "userProject",
  "pack",
  "repo",
  "project",
];

/** The layers a rule can be written to (the order of `capabilities.layers`): a rule pack's files belong to its package. */
export const WRITABLE_LAYERS: readonly RuleLayer[] = RULE_LAYERS.filter((l) => l !== "pack");

/** The layers a v1 server (or a server with the store off) offers. */
export const REPO_LAYERS: readonly RuleLayer[] = ["repo", "project"];

export function isRuleLayer(value: unknown): value is RuleLayer {
  return typeof value === "string" && (RULE_LAYERS as readonly string[]).includes(value);
}

/** True for the user store's layers, whose files live outside the repo. */
export function isStoreLayer(layer: RuleLayer): boolean {
  return layer === "global" || layer === "userRepo" || layer === "userProject";
}

/** True for the layers that need a project (`createRule`'s `projectPath`). */
export function isProjectLayer(layer: RuleLayer): boolean {
  return layer === "project" || layer === "userProject";
}

/** One problem with a pattern, a template or a rule draft, reported by the server. */
export type ProtocolError = {
  message: string;
  /** Which draft field the problem is in, when it is in one (e.g. "match", "replace"). */
  field?: string;
  /** Where in that field's text, when known. */
  span?: TextSpan;
};

export type RuleExamples = {
  bad?: string;
  good?: string;
};

export type RuleScope = {
  include?: string[];
  exclude?: string[];
  projects?: string[];
};

/** `require` ("must have") rules. */
export type RuleRequire = {
  on: "class" | "method";
  derivesFrom?: string;
  withAttribute?: string;
  anyAttribute?: string[];
};

/** `forbid` (layer) rules. */
export type RuleForbid = {
  namespaces: string[];
};

/**
 * A rule as it would be written to `.sagaro/rules/<id>-<slug>.yaml` (rule format v1).
 * Exactly one of `match`, `require` and `forbid` is set on a complete rule.
 */
export type RuleDraft = {
  id?: string;
  title?: string;
  severity?: Severity;
  message?: string;
  enabled?: boolean;
  helpUrl?: string;
  match?: string;
  replace?: string;
  require?: RuleRequire;
  forbid?: RuleForbid;
  usings?: string[];
  examples?: RuleExamples;
  scope?: RuleScope;
};

// initialize / shutdown / exit

export type ClientName = "vscode" | "vs" | "cli";

export type InitializeParams = {
  workspace: string;
  clientName: ClientName;
  protocolVersion: number;
  watchFiles: boolean;
  warmUp?: boolean;
};

export type ServerCapabilities = {
  /** Every request the server supports; check before calling a newer one. */
  methods?: string[];
  notifications?: string[];
  previewRuleDrafts?: boolean;
  /** v2: true when `listRules` and `createRule` include the user store's layers. */
  storeLayers?: boolean;
  /** v2: the layers `createRule` accepts, lowest precedence first. */
  layers?: string[];
};

export type InitializeResult = {
  protocolVersion: number;
  serverVersion: string;
  msBuildVersion: string;
  roslynVersion: string;
  capabilities: ServerCapabilities & Record<string, unknown>;
};

/**
 * The layers a server offers, from its `initialize` answer: `capabilities.layers` when it speaks
 * v2 with the store on, else the repo and project layers. Unknown names are dropped.
 */
export function layersFromInitialize(result: InitializeResult | undefined): RuleLayer[] {
  const capabilities = result?.capabilities;
  if (!result || result.protocolVersion < 2 || capabilities?.storeLayers !== true) return [...REPO_LAYERS];
  const offered = Array.isArray(capabilities.layers) ? capabilities.layers.filter(isRuleLayer) : [];
  return offered.length > 0 ? WRITABLE_LAYERS.filter((l) => offered.includes(l)) : [...REPO_LAYERS];
}

// Notifications: server → client

export type ProgressParams = {
  stage: string;
  message: string;
  done?: number;
  total?: number;
};

export type WorkspaceDiagnostic = {
  /** "failure" or "warning", as MSBuildWorkspace reports them. */
  kind: string;
  message: string;
  path?: string;
};

/** v2 `workspaceLoaded.store`: where the user store is and which repo it knows this one as. */
export type StoreInfo = {
  /** The store folder (`~/.sagaro`, or `SAGARO_HOME`). */
  home: string;
  /** e.g. `github.com/owner/repo`, or `local/<hash>`. */
  repoKey: string;
  repoRoot: string;
};

export type WorkspaceLoadedParams = {
  workspace: string;
  projectCount: number;
  documentCount: number;
  loadMs: number;
  diagnostics: WorkspaceDiagnostic[];
  /** Set when the load threw; nothing else can be trusted then. */
  error?: string;
  /** Projects that loaded only partly (e.g. missing build output). */
  projectsNotLoaded?: string[];
  /** v2, store on: the user store this repo's store rules come from. */
  store?: StoreInfo;
};

export type SolutionChangedParams = {
  version: number;
  paths: string[];
  reason: string;
};

export type RulesChangedParams = {
  paths: string[];
};

// Notifications: client → server (sent by hosts, never by this UI)

export type DidChangeParams = {
  path: string;
  text: string | null;
};

export type FileChangeType = "created" | "changed" | "deleted";

export type DidChangeWatchedFilesParams = {
  changes: { path: string; type: FileChangeType }[];
};

// previewMatches

export type PreviewMatchesParams = {
  pattern?: string;
  rule?: RuleDraft;
  replace?: string;
  maxResults?: number;
  projects?: string[];
  /** Preview as a project rule of this .csproj (scope globs are then relative to its folder). */
  projectPath?: string;
};

export type PreviewMatch = {
  path: string;
  /** Assembly name of the project the document belongs to. */
  project: string;
  range: Range;
  /** The matched code. */
  text: string;
  /** The whole first line of the match, for context. */
  lineText: string;
  /** The matched code after the replacement, when a replacement was given and applies. */
  replacement?: string;
  /** Placeholder name (without dollars) → the code it bound to. */
  bindings?: Record<string, string>;
};

export type PreviewMatchesResult = {
  totalMatches: number;
  fileCount: number;
  projectCount: number;
  truncated: boolean;
  solutionVersion: number;
  elapsedMs: number;
  errors: ProtocolError[];
  matches: PreviewMatch[];
};

// inferRule

export type InferRuleParams = {
  before: string;
  after: string;
  context?: { path: string; position: Position };
};

export type InferredPlaceholder = {
  /** Placeholder name without dollars, e.g. "value". */
  name: string;
  /** Type constraint, when the server could bind one, e.g. "string". */
  type?: string;
  /** The shared code the placeholder stands for. */
  text: string;
  /** Where that code sits in the before snippet. */
  before: TextSpan[];
  /** Where that code sits in the after snippet. */
  after: TextSpan[];
};

export type AmbiguityOption = {
  label: string;
  draft: RuleDraft;
  placeholders: InferredPlaceholder[];
};

export type Ambiguity = {
  /** Plain-English question, e.g. "customer.Name appears twice in Before". */
  message: string;
  options: AmbiguityOption[];
};

export type InferRuleResult = {
  draft: RuleDraft;
  placeholders: InferredPlaceholder[];
  ambiguities: Ambiguity[];
  errors: ProtocolError[];
  /** Plain-English notes about choices the inference made. */
  notes?: string[];
};

// discover / dismissSuggestion

export type SuggestionKind = "unusedWrapper" | "inconsistency" | "layerLeak" | "knownFootgun";

export type DiscoverParams = {
  includeDismissed?: boolean;
  kinds?: SuggestionKind[];
};

export type Evidence = Location & {
  /** The code at the location. */
  text?: string;
};

export type Suggestion = {
  id: string;
  kind: SuggestionKind;
  title: string;
  /** Plain-English explanation: what was found and why it might be a rule. */
  explanation: string;
  /** How many places in the solution the suggested rule would report. */
  count: number;
  evidence: Evidence[];
  draft: RuleDraft;
  dismissed?: boolean;
};

export type DiscoverResult = {
  suggestions: Suggestion[];
};

export type DismissSuggestionParams = {
  id: string;
  reason?: string;
};

export type DismissSuggestionResult = {
  /**
   * The `.csproj` files to touch because this dismissal created `.sagaro/dismissed.yaml` (the
   * analyzer only sees a new file once the projects re-evaluate). Empty when the file existed.
   */
  projectsToReload: string[];
};

// createRule

export type CreateRuleParams = {
  draft: RuleDraft;
  layer: RuleLayer;
  /** The project's .csproj for the `project` and `userProject` layers; null for the others. */
  projectPath: string | null;
  dryRun?: boolean;
};

export type CreateRuleResult = {
  id: string;
  path: string;
  content: string;
  projectsToReload: string[];
};

// listRules

export type RuleSummary = {
  id: string;
  title: string;
  severity: Severity;
  path: string;
  layer: RuleLayer;
  enabled: boolean;
  kind?: "match" | "require" | "forbid";
  /** Assembly names of the projects where this file is the effective rule. */
  projects?: string[];
  /** Rule files that win over this one (same id, more specific layer). */
  overriddenBy?: string[];
  /** v2: for a store rule, the in-repo rule file that hides it (same id, or the same rule). */
  shadowedBy?: string;
  /** For the `pack` layer: the rule pack (NuGet package id) the rule came in. */
  pack?: string;
  /** For a file that only switches an inherited rule on (`id` and `enabled: true`): that rule's file. */
  turnsOn?: string;
};

export type RuleFileError = {
  path: string;
  message: string;
  /** 1-based line in the rule file. */
  line?: number;
  severity?: "error" | "warning";
};

export type ListRulesResult = {
  rules: RuleSummary[];
  errors: RuleFileError[];
};

// generalizeSelection ("Create Rule from Selection")

export type GeneralizeSelectionParams = {
  path: string;
  range: Range;
};

export type DraftOption = {
  label: string;
  draft: RuleDraft;
};

export type GeneralizeSelectionResult = {
  /** The first alternative (the ban rule); null when the selection isn't code a rule can match. */
  draft: RuleDraft | null;
  /** How the selected API reads, e.g. "string.IsNullOrWhiteSpace(...)". */
  display: string;
  /** "Warn on every ..." and, when a wrapper exists, "Replace with ... everywhere". */
  alternatives: DraftOption[];
  errors: ProtocolError[];
};

// runExamples / validateRule

export type RunExamplesParams = {
  rule: RuleDraft;
  /** Compile against this project (default: the first one the rule applies to). */
  projectPath?: string;
};

export type RunExamplesResult = {
  status: "passed" | "failed" | "skipped";
  /** Plain-English reasons, one per failed check (or why nothing ran). */
  reasons: string[];
  /** The project the examples compiled against. */
  project: string;
  errors: ProtocolError[];
};

export type ValidateRuleParams = {
  rule: RuleDraft;
};

export type ValidateRuleResult = {
  /** No errors (warnings are allowed). */
  valid: boolean;
  errors: ProtocolError[];
  warnings: ProtocolError[];
  /** The rule file the draft becomes. */
  content: string;
};

// listProjects / readRule

export type ProjectInfo = {
  /** Assembly name, as shown to the user (what scope.projects globs match). */
  name: string;
  /** Absolute .csproj path; this is what createRule takes as projectPath. */
  path: string;
};

export type ListProjectsResult = {
  projects: ProjectInfo[];
};

export type ReadRuleParams = {
  path: string;
};

export type ReadRuleResult = {
  /** The rule as a draft; send it to createRule with its id to save it in place. */
  draft: RuleDraft;
  layer: RuleLayer;
  /** The project's .csproj for a project or user project rule; null for the other layers. */
  projectPath: string | null;
  /** Problems in the file (it may still load). */
  errors: ProtocolError[];
};
