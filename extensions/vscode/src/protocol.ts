/*
 * Protocol v1 types, shared with the webview (extensions/webview/src/protocol and bridge) so the
 * host and the UI can't drift apart. Types only, except the two constants.
 */
import type { ProjectInfo } from "../../webview/src/bridge/messages";
import type { ProtocolError, Range, RuleDraft } from "../../webview/src/protocol/types";

export type {
  HostToUiMessage,
  InitialState,
  ProjectInfo,
  ResponseError,
  RuleEditorView,
  ServerSnapshot,
  ServerStatus,
  Theme,
  ViewState,
} from "../../webview/src/bridge/messages";
export { SERVER_METHODS } from "../../webview/src/protocol/methods";
export type {
  CreateRuleResult,
  DidChangeParams,
  DidChangeWatchedFilesParams,
  FileChangeType,
  InitializeParams,
  InitializeResult,
  ListRulesResult,
  PreviewMatchesParams,
  PreviewMatchesResult,
  ProgressParams,
  ProtocolError,
  Range,
  RuleDraft,
  RuleLayer,
  RuleSummary,
  WorkspaceLoadedParams,
} from "../../webview/src/protocol/types";
export { PROTOCOL_VERSION } from "../../webview/src/protocol/types";

/*
 * Methods beyond the spike's v1 list. The host calls them only when `initialize` lists them in
 * `capabilities.methods`, and falls back otherwise.
 */

/** → generalizeSelection: flow 8.1, the selected code as a typed pattern. */
export type GeneralizeSelectionParams = { path: string; range: Range };

export type GeneralizeSelectionResult = {
  /** The ban rule for the selection; null when it isn't code a rule can match. */
  draft: RuleDraft | null;
  /** How the selected API reads, e.g. `string.IsNullOrWhiteSpace(...)`. */
  display: string;
  alternatives: { label: string; draft: RuleDraft }[];
  errors: ProtocolError[];
};

/** → listProjects (proposed): the loaded projects, for the project pickers and csproj touching. */
export type ListProjectsResult = { projects: ProjectInfo[] };
