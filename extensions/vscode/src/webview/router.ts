import type {
  CreateRuleResult,
  HostToUiMessage,
  InitialState,
  PreviewMatchesResult,
  Range,
} from "../protocol";
import { SERVER_METHODS } from "../protocol";
import { ErrorCodes, toRpcError } from "../server/channel";

export type RouterServer = {
  /** Forwards a request to the server; aborting `signal` cancels it there (`$/cancelRequest`). */
  request(method: string, params: unknown, signal: AbortSignal): Promise<unknown>;
};

export type InfoKind = "info" | "warning" | "error";

export type RouterHost = {
  getInitialState(): Promise<InitialState> | InitialState;
  restartServer(): Promise<void>;
  openLocation(params: { path: string; range?: Range }): void;
  showInfo(params: { message: string; kind?: InfoKind }): void;
  /** `sagaroRules.preview.maxResults`. */
  previewMaxResults(): number;
  /** A rule was written; `matchPaths` are the files the last preview matched. */
  ruleCreated(result: CreateRuleResult, matchPaths: string[]): void;
  /** A dismissal created `.sagaro/dismissed.yaml`; touch these so the analyzer sees it. */
  suggestionDismissed(projectsToReload: string[]): void;
};

const SERVER_METHOD_SET: ReadonlySet<string> = new Set(SERVER_METHODS);

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function isRange(value: unknown): value is Range {
  if (!isRecord(value)) return false;
  const { start, end } = value;
  const isPos = (p: unknown) =>
    isRecord(p) && typeof p["line"] === "number" && typeof p["character"] === "number";
  return isPos(start) && isPos(end);
}

function isCreateRuleResult(value: unknown): value is CreateRuleResult {
  return (
    isRecord(value) &&
    typeof value["id"] === "string" &&
    typeof value["path"] === "string" &&
    Array.isArray(value["projectsToReload"])
  );
}

/** `dismissSuggestion`'s `projectsToReload` (empty for older servers, which answer `null`). */
function dismissalProjects(value: unknown): string[] {
  if (!isRecord(value) || !Array.isArray(value["projectsToReload"])) return [];
  const projects: unknown[] = value["projectsToReload"];
  return projects.filter((p): p is string => typeof p === "string");
}

function matchPaths(result: unknown): string[] {
  if (!isRecord(result) || !Array.isArray(result["matches"])) return [];
  const matches: PreviewMatchesResult["matches"] = result["matches"];
  return [...new Set(matches.map((m) => m.path).filter((p) => typeof p === "string"))];
}

/**
 * The host half of the webview bridge (extensions/webview/README.md): forwards server requests
 * as JSON-RPC, answers host requests, cancels on `cancel`, and holds notifications back until
 * the UI says `ready`.
 */
export class WebviewRouter {
  private readonly inFlight = new Map<number, AbortController>();
  private ready = false;
  private lastMatchPaths: string[] = [];
  private disposed = false;

  constructor(
    private readonly post: (message: HostToUiMessage) => void,
    private readonly server: RouterServer,
    private readonly host: RouterHost,
  ) {}

  get isReady(): boolean {
    return this.ready;
  }

  /** A message from the webview (untrusted until checked). */
  receive(raw: unknown): void {
    if (this.disposed || !isRecord(raw)) return;
    const type = raw["type"];
    if (type === "request" && typeof raw["id"] === "number" && typeof raw["method"] === "string") {
      void this.handleRequest(raw["id"], raw["method"], raw["params"] ?? null);
    } else if (type === "cancel" && typeof raw["id"] === "number") {
      this.inFlight.get(raw["id"])?.abort();
    } else if (type === "notification" && typeof raw["method"] === "string") {
      this.handleNotification(raw["method"], raw["params"] ?? null);
    }
  }

  /** Server or host notification for the UI; dropped until `ready` (InitialState covers it). */
  notify(method: string, params: unknown): void {
    if (this.disposed || !this.ready) return;
    this.post({ type: "notification", method, params });
  }

  dispose(): void {
    this.disposed = true;
    for (const controller of this.inFlight.values()) controller.abort();
    this.inFlight.clear();
  }

  private respond(id: number, outcome: { result: unknown } | { error: unknown }): void {
    if (this.disposed) return;
    if ("result" in outcome) this.post({ type: "response", id, result: outcome.result ?? null });
    else this.post({ type: "response", id, error: toRpcError(outcome.error) });
  }

  private async handleRequest(id: number, method: string, params: unknown): Promise<void> {
    try {
      if (method === "getInitialState") {
        // A (re)loaded page: it says `ready` again once it has subscribed.
        this.ready = false;
        this.respond(id, { result: await this.host.getInitialState() });
        return;
      }
      if (method === "restartServer") {
        await this.host.restartServer();
        this.respond(id, { result: null });
        return;
      }
      if (!SERVER_METHOD_SET.has(method)) {
        this.respond(id, {
          error: { code: ErrorCodes.methodNotFound, message: `Unknown method ${method}.` },
        });
        return;
      }
      this.respond(id, { result: await this.forward(id, method, params) });
    } catch (error) {
      this.respond(id, { error });
    }
  }

  private async forward(id: number, method: string, params: unknown): Promise<unknown> {
    let sent = params;
    if (method === "previewMatches" && isRecord(params)) {
      sent = { ...params, maxResults: this.host.previewMaxResults() };
    }
    const controller = new AbortController();
    this.inFlight.set(id, controller);
    try {
      const result = await this.server.request(method, sent, controller.signal);
      if (method === "previewMatches") this.lastMatchPaths = matchPaths(result);
      if (
        method === "createRule" &&
        isCreateRuleResult(result) &&
        !(isRecord(params) && params["dryRun"] === true)
      ) {
        this.host.ruleCreated(result, this.lastMatchPaths);
      }
      if (method === "dismissSuggestion") {
        const projects = dismissalProjects(result);
        if (projects.length > 0) this.host.suggestionDismissed(projects);
      }
      return result;
    } finally {
      this.inFlight.delete(id);
    }
  }

  private handleNotification(method: string, params: unknown): void {
    switch (method) {
      case "ready":
        this.ready = true;
        break;
      case "openLocation":
        if (isRecord(params) && typeof params["path"] === "string") {
          const range = params["range"];
          this.host.openLocation(isRange(range) ? { path: params["path"], range } : { path: params["path"] });
        }
        break;
      case "showInfo":
        if (isRecord(params) && typeof params["message"] === "string") {
          const kind = params["kind"];
          this.host.showInfo({
            message: params["message"],
            ...(kind === "info" || kind === "warning" || kind === "error" ? { kind } : {}),
          });
        }
        break;
      default:
        // `setState` is WebView2-only; VS Code keeps webview state itself.
        break;
    }
  }
}
