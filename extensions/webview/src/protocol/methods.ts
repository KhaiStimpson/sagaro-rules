/*
 * Method and notification tables for protocol v2 (see types.ts for the DTOs). Mirrors the
 * server's `[JsonRpcMethod]` names in `src/Sagaro.Rules.Cli/Serve/Protocol`.
 */
import type {
  CreateRuleParams,
  CreateRuleResult,
  DiscoverParams,
  DiscoverResult,
  DismissSuggestionParams,
  DismissSuggestionResult,
  GeneralizeSelectionParams,
  GeneralizeSelectionResult,
  InferRuleParams,
  InferRuleResult,
  ListProjectsResult,
  ListRulesResult,
  PreviewMatchesParams,
  PreviewMatchesResult,
  ProgressParams,
  ReadRuleParams,
  ReadRuleResult,
  RulesChangedParams,
  RunExamplesParams,
  RunExamplesResult,
  SolutionChangedParams,
  ValidateRuleParams,
  ValidateRuleResult,
  WorkspaceLoadedParams,
} from "./types";

/**
 * Requests the UI may send to the server through its host. `initialize`, `shutdown` and
 * `exit` belong to the host alone and are deliberately absent.
 */
export type ServerMethods = {
  previewMatches: { params: PreviewMatchesParams; result: PreviewMatchesResult };
  inferRule: { params: InferRuleParams; result: InferRuleResult };
  discover: { params: DiscoverParams; result: DiscoverResult };
  /** `null` from servers older than `DismissSuggestionResult`. */
  dismissSuggestion: { params: DismissSuggestionParams; result: DismissSuggestionResult | null };
  createRule: { params: CreateRuleParams; result: CreateRuleResult };
  listRules: { params: Record<string, never>; result: ListRulesResult };
  generalizeSelection: { params: GeneralizeSelectionParams; result: GeneralizeSelectionResult };
  runExamples: { params: RunExamplesParams; result: RunExamplesResult };
  validateRule: { params: ValidateRuleParams; result: ValidateRuleResult };
  listProjects: { params: Record<string, never>; result: ListProjectsResult };
  readRule: { params: ReadRuleParams; result: ReadRuleResult };
};

export const SERVER_METHODS: readonly (keyof ServerMethods)[] = [
  "previewMatches",
  "inferRule",
  "discover",
  "dismissSuggestion",
  "createRule",
  "listRules",
  "generalizeSelection",
  "runExamples",
  "validateRule",
  "listProjects",
  "readRule",
];

/** Notifications the server sends; hosts forward them to the UI unchanged. */
export type ServerNotifications = {
  "sagaro/progress": ProgressParams;
  "sagaro/workspaceLoaded": WorkspaceLoadedParams;
  "sagaro/solutionChanged": SolutionChangedParams;
  "sagaro/rulesChanged": RulesChangedParams;
};
