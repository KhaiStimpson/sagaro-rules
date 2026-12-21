/*
 * Protocol v2 types (docs/protocol.md), shared with the webview (extensions/webview/src/protocol
 * and bridge) so the host and the UI can't drift apart. Types, plus a few constants and pure helpers.
 * Methods beyond the spike's original list (generalizeSelection, listProjects, readRule) are
 * called only when `initialize` lists them in `capabilities.methods`; the host falls back otherwise.
 */
export type {
  HostCapabilities,
  HostToUiMessage,
  InitialState,
  RuleEditorView,
  ServerSnapshot,
  ServerStatus,
  Theme,
  ViewState,
} from "../../webview/src/bridge/messages";
export { isRecord } from "../../webview/src/protocol/isRecord";
export { SERVER_METHODS } from "../../webview/src/protocol/methods";
export type {
  CreateRuleResult,
  DidChangeParams,
  DidChangeWatchedFilesParams,
  FileChangeType,
  GeneralizeSelectionResult,
  InitializeParams,
  InitializeResult,
  ListProjectsResult,
  ListRulesResult,
  PreviewMatchesResult,
  ProgressParams,
  ProjectInfo,
  Range,
  ReadRuleResult,
  RuleDraft,
  RuleLayer,
  RuleSummary,
  WorkspaceLoadedParams,
} from "../../webview/src/protocol/types";
export {
  isStoreLayer,
  layersFromInitialize,
  PROTOCOL_VERSION,
  SEVERITIES,
} from "../../webview/src/protocol/types";
