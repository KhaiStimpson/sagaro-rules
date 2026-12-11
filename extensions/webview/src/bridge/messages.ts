/*
 * The host bridge: the typed message protocol between this webview UI and its host (the VS Code
 * extension's webview panel, or the VS 2026 extension's WebView2 tool window). The host forwards
 * server requests to the `sagaro-rules serve` JSON-RPC process and answers host-only messages
 * itself. README.md describes the contract for host authors.
 */
import type { ServerMethods, ServerNotifications } from "../protocol/methods";
import type {
  Position,
  ProgressParams,
  Range,
  RuleDraft,
  RuleLayer,
  WorkspaceLoadedParams,
} from "../protocol/types";

export type Theme = "dark" | "light";

export type ProjectInfo = {
  /** Assembly name, as shown to the user. */
  name: string;
  /** Absolute path to the .csproj; this is what `createRule` takes as `projectPath`. */
  path: string;
};

export type RuleEditorView = {
  view: "ruleEditor";
  mode: "create" | "edit";
  /** Prefill. In edit mode it is the existing rule, and `id` is read-only. */
  draft?: RuleDraft;
  layer?: RuleLayer;
  projectPath?: string | null;
  /** The rule file being edited (edit mode). */
  rulePath?: string;
  /**
   * Seeds "From an example" (e.g. Create Rule from Selection: the selected code as `before`,
   * focus lands on After). `context` is passed to `inferRule` so placeholders get real names.
   */
  example?: RuleExample;
};

export type RuleExample = {
  before?: string;
  after?: string;
  context?: { path: string; position: Position };
};

export type DiscoveryView = {
  view: "discovery";
};

/** Every rule the projects load, with its layer and whether it runs. */
export type RulesView = {
  view: "rules";
  /** A rule id (e.g. from a diagnostic) to scroll to and highlight. */
  focus?: string;
};

export type ViewState = RuleEditorView | DiscoveryView | RulesView;

/**
 * What the server can do, as far as the UI cares. Hosts derive it from `initialize`
 * (`capabilities.storeLayers` and `capabilities.layers`); absent means a v1 server: repo and project only.
 */
export type HostCapabilities = {
  /** True when the server offers the user store's layers (protocol v2, store on). */
  storeLayers: boolean;
  /** The layers `createRule` accepts, lowest precedence first. */
  layers: RuleLayer[];
};

/**
 * Where the server is. `starting`: process launched, not initialized. `loading`: initialized,
 * workspace still loading. `ready`: `sagaro/workspaceLoaded` arrived without an error.
 * `failed`: the process exited, failed to start, or the load reported `error`.
 * `stopped`: shut down on purpose.
 */
export type ServerStatus = "starting" | "loading" | "ready" | "failed" | "stopped";

export type ServerSnapshot = {
  status: ServerStatus;
  /** Why the server failed or stopped, in plain words. */
  message?: string;
  /** The last `sagaro/progress` the host saw, so a late-opened view can show it. */
  progress?: ProgressParams;
  /** The `sagaro/workspaceLoaded` the host saw, if any. */
  workspaceLoaded?: WorkspaceLoadedParams;
};

export type InitialState = {
  view: ViewState;
  /** Gauge theme to use. VS Code may omit it: the UI then reads the `vscode-*` body class. */
  theme?: Theme;
  /** Folder that paths are shown relative to (usually the folder holding the solution). */
  workspaceRoot?: string;
  /** Projects in the workspace, for the project layer and scope pickers. */
  projects?: ProjectInfo[];
  server?: ServerSnapshot;
  /** The server's layers; omit until it has initialized (the UI then offers repo and project). */
  capabilities?: HostCapabilities;
  /** Whatever the UI last saved with `setState` (hosts without their own state store). */
  persisted?: unknown;
};

export type InfoKind = "info" | "warning" | "error";

/** Requests answered by the host itself, not forwarded to the server. */
export type HostMethods = {
  getInitialState: { params: null; result: InitialState };
  /** Stop and start the server again (the status strip's Retry). */
  restartServer: { params: null; result: null };
};

export type RequestMethods = ServerMethods & HostMethods;
export type RequestMethod = keyof RequestMethods;
export type ParamsOf<M extends RequestMethod> = RequestMethods[M]["params"];
export type ResultOf<M extends RequestMethod> = RequestMethods[M]["result"];

/** Fire-and-forget messages from the UI to the host. */
export type UiNotifications = {
  /** The UI has subscribed and can take notifications. Sent once at start-up. */
  ready: null;
  /** Open a file in the IDE editor and select the range. */
  openLocation: { path: string; range?: Range };
  /** Show a native IDE notification. */
  showInfo: { message: string; kind?: InfoKind };
  /** Persist UI state (e.g. an unsaved draft) across webview reloads. */
  setState: { state: unknown };
};
export type UiNotificationMethod = keyof UiNotifications;

/** Notifications the host sends on its own account. */
export type HostNotifications = {
  "host/serverStatus": { status: ServerStatus; message?: string };
  "host/themeChanged": { theme: Theme };
  /** VS Code's `workbench.reduceMotion` changed: `true` when it is "on" (the page also follows the OS setting). */
  "host/reducedMotionChanged": { reducedMotion: boolean };
  /** Switch view, e.g. "Create rule from selection" while the panel is already open. */
  "host/navigate": ViewState;
  /** The server (re)initialized: the layers it offers. */
  "host/capabilities": HostCapabilities;
};

export type IncomingNotifications = ServerNotifications & HostNotifications;
export type IncomingNotificationMethod = keyof IncomingNotifications;

// Wire format

export type RequestMessage = {
  type: "request";
  id: number;
  method: RequestMethod;
  params: unknown;
};

export type CancelMessage = {
  type: "cancel";
  /** The id of a request the UI no longer needs. Hosts send `$/cancelRequest` to the server. */
  id: number;
};

export type UiNotificationMessage = {
  type: "notification";
  method: UiNotificationMethod;
  params: unknown;
};

export type UiToHostMessage = RequestMessage | CancelMessage | UiNotificationMessage;

export type ResponseError = {
  code: number;
  message: string;
  data?: unknown;
};

export type ResponseMessage =
  | { type: "response"; id: number; result: unknown }
  | { type: "response"; id: number; error: ResponseError };

export type HostNotificationMessage = {
  type: "notification";
  method: string;
  params: unknown;
};

export type HostToUiMessage = ResponseMessage | HostNotificationMessage;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function isResponseError(value: unknown): value is ResponseError {
  return isRecord(value) && typeof value["code"] === "number" && typeof value["message"] === "string";
}

/** Narrows an untrusted `message` event payload to a host message. */
export function parseHostMessage(value: unknown): HostToUiMessage | undefined {
  if (!isRecord(value)) return undefined;
  if (value["type"] === "response" && typeof value["id"] === "number") {
    const id = value["id"];
    if ("error" in value && value["error"] !== undefined && value["error"] !== null) {
      const error = value["error"];
      return isResponseError(error)
        ? { type: "response", id, error }
        : { type: "response", id, error: { code: -32603, message: "The host returned a malformed error." } };
    }
    return { type: "response", id, result: value["result"] ?? null };
  }
  if (value["type"] === "notification" && typeof value["method"] === "string") {
    return { type: "notification", method: value["method"], params: value["params"] ?? null };
  }
  return undefined;
}
