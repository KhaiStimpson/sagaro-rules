/*
 * Sagaro Rules serve protocol v1: TypeScript mirror of the server's C# DTOs.
 *
 * Source of truth: `src/Sagaro.Rules.Cli/Serve/Protocol` (C#), as recommended in
 * `docs/spikes/cli-serve.md`. Method, notification and top-level field names are exactly
 * the spike's. The spike leaves the shape of nested objects (matches, suggestions, drafts,
 * placeholders, errors) open; the shapes below are this UI's proposal and the server DTOs
 * should use the same camelCase names. Keep the two in step: change both or neither.
 *
 * Positions are LSP-style: zero-based line and character (UTF-16 code units).
 * Paths are absolute file system paths as the server sees them.
 */

export const PROTOCOL_VERSION = 1;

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

export type RuleLayer = "repo" | "project";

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

export type InitializeResult = {
  protocolVersion: number;
  serverVersion: string;
  msBuildVersion: string;
  roslynVersion: string;
  capabilities: Record<string, unknown>;
};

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

// createRule

export type CreateRuleParams = {
  draft: RuleDraft;
  layer: RuleLayer;
  /** The project's .csproj for the project layer; null for the repo layer. */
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
};

export type RuleFileError = {
  path: string;
  message: string;
};

export type ListRulesResult = {
  rules: RuleSummary[];
  errors: RuleFileError[];
};
