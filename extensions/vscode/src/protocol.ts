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
  GeneralizeSelectionParams,
  GeneralizeSelectionResult,
  InitializeParams,
  InitializeResult,
  ListProjectsResult,
  ListRulesResult,
  PreviewMatchesParams,
  PreviewMatchesResult,
  ProgressParams,
  ProtocolError,
  Range,
  ReadRuleResult,
  RuleDraft,
  RuleLayer,
  RuleSummary,
  StoreInfo,
  WorkspaceLoadedParams,
} from "../../webview/src/protocol/types";
export {
  isProjectLayer,
  isStoreLayer,
  layersFromInitialize,
  PROTOCOL_VERSION,
} from "../../webview/src/protocol/types";
