/*
 * A mock host for development, screenshots and tests. It speaks the host bridge exactly as the
 * VS Code and Visual Studio extensions do, answering from fixtures instead of a real server.
 */
import type { HostTransport } from "../bridge/client";
import type {
  IncomingNotificationMethod,
  IncomingNotifications,
  InitialState,
  RequestMessage,
  RequestMethod,
  UiToHostMessage,
} from "../bridge/messages";
import type { ReadRuleResult, RuleSummary, Suggestion } from "../protocol/types";
import { isProjectLayer, REPO_LAYERS, WRITABLE_LAYERS } from "../protocol/types";
import { PROJECTS, REPO_RULES, ROOT, RULES, SUGGESTIONS, WORKSPACE_LOADED } from "./fixtures";
import { createRule, inferRule, previewMatches } from "./mockEngine";

export type MockHostOptions = {
  initial?: Partial<InitialState>;
  /** The server speaks v2 with the user store on (default): store layers and store rules. */
  store?: boolean;
  /** What `listRules` answers instead of the fixtures. */
  rules?: RuleSummary[];
  /** Simulated round trip for every request, in ms. */
  latencyMs?: number;
  /** Per-method latency overrides. */
  latency?: Partial<Record<RequestMethod, number>>;
  /** Methods that fail, with the error the server would send (just its message, or with its data). */
  fail?: Partial<Record<RequestMethod, string | { message: string; data: unknown }>>;
  suggestions?: Suggestion[];
  /** Log notifications such as openLocation to the console. */
  log?: boolean;
};

export type MockHost = HostTransport & {
  /** Everything the UI posted, in order. */
  readonly posted: UiToHostMessage[];
  requests(method: RequestMethod): RequestMessage[];
  /** Send a host or server notification to the UI. */
  emit<N extends IncomingNotificationMethod>(method: N, params: IncomingNotifications[N]): void;
  /** Change behaviour after creation (e.g. make the next discover fail). */
  configure(options: Partial<MockHostOptions>): void;
};

export function defaultInitialState(store = true): InitialState {
  return {
    view: { view: "ruleEditor", mode: "create" },
    workspaceRoot: ROOT,
    projects: PROJECTS,
    server: { status: "ready", workspaceLoaded: WORKSPACE_LOADED },
    capabilities: store
      ? { storeLayers: true, layers: [...WRITABLE_LAYERS] }
      : { storeLayers: false, layers: [...REPO_LAYERS] },
  };
}

/** `readRule` against the fixtures: the listed rule as a draft. */
function readRule(rules: RuleSummary[], path: string): ReadRuleResult | undefined {
  const rule = rules.find((r) => r.path === path);
  if (!rule) return undefined;
  const project = PROJECTS.find((p) => rule.projects?.length === 1 && rule.projects[0] === p.name);
  return {
    draft: { id: rule.id, title: rule.title, severity: rule.severity, match: "System.DateTime.Now" },
    // As the server does: saving a pack's rule writes the repo's override of it.
    layer: rule.layer === "pack" ? "repo" : rule.layer,
    projectPath: isProjectLayer(rule.layer) ? (project?.path ?? null) : null,
    errors: [],
  };
}

export function createMockHost(options: MockHostOptions = {}): MockHost {
  let opts: MockHostOptions = { ...options };
  let suggestions = [...(options.suggestions ?? SUGGESTIONS)];
  let state: unknown;
  const listeners = new Set<(message: unknown) => void>();
  const posted: UiToHostMessage[] = [];
  const cancelled = new Set<number>();

  const deliver = (message: unknown) => {
    for (const l of [...listeners]) l(message);
  };

  const rules = () => opts.rules ?? (opts.store === false ? REPO_RULES : RULES);
  const answer = (request: RequestMessage): unknown => {
    switch (request.method) {
      case "getInitialState":
        return {
          ...defaultInitialState(opts.store !== false),
          ...opts.initial,
          persisted: state ?? opts.initial?.persisted,
        };
      case "previewMatches":
        return previewMatches(request.params as Parameters<typeof previewMatches>[0]);
      case "inferRule":
        return inferRule(request.params as Parameters<typeof inferRule>[0]);
      case "discover":
        return { suggestions };
      case "dismissSuggestion": {
        const { id } = request.params as { id: string };
        suggestions = suggestions.filter((s) => s.id !== id);
        return { projectsToReload: [] };
      }
      case "createRule":
        return createRule(request.params as Parameters<typeof createRule>[0]);
      case "listRules":
        return { rules: rules(), errors: [] };
      case "readRule": {
        const { path } = request.params as { path: string };
        return readRule(rules(), path) ?? null;
      }
      case "restartServer":
        simulateLoad();
        return null;
    }
  };

  const simulateLoad = () => {
    const step = (ms: number, fn: () => void) => setTimeout(fn, ms);
    step(0, () => host.emit("host/serverStatus", { status: "starting" }));
    step(400, () => host.emit("host/serverStatus", { status: "loading" }));
    step(500, () =>
      host.emit("sagaro/progress", { stage: "load", message: "Loading Contoso.Orders", done: 1, total: 3 }),
    );
    step(900, () =>
      host.emit("sagaro/progress", { stage: "load", message: "Loading Contoso.Billing", done: 2, total: 3 }),
    );
    step(1300, () => host.emit("sagaro/workspaceLoaded", WORKSPACE_LOADED));
  };

  const host: MockHost = {
    kind: "mock",
    posted,
    post(message) {
      posted.push(message);
      if (message.type === "cancel") {
        cancelled.add(message.id);
        return;
      }
      if (message.type === "notification") {
        if (message.method === "setState") {
          const params = message.params as { state: unknown };
          state = params.state;
        }
        if (opts.log) console.info(`[mock host] ${message.method}`, message.params);
        return;
      }
      const request = message;
      const delay = opts.latency?.[request.method] ?? opts.latencyMs ?? 150;
      setTimeout(() => {
        if (cancelled.has(request.id)) {
          deliver({
            type: "response",
            id: request.id,
            error: { code: -32800, message: "Request cancelled." },
          });
          return;
        }
        const failure = opts.fail?.[request.method];
        if (failure) {
          deliver({
            type: "response",
            id: request.id,
            error: { code: -32000, ...(typeof failure === "string" ? { message: failure } : failure) },
          });
          return;
        }
        deliver({ type: "response", id: request.id, result: answer(request) });
      }, delay);
    },
    listen(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    loadState: () => state,
    saveState(next) {
      state = next;
    },
    requests: (method) =>
      posted.filter((m): m is RequestMessage => m.type === "request" && m.method === method),
    emit(method, params) {
      deliver({ type: "notification", method, params });
    },
    configure(next) {
      opts = { ...opts, ...next };
      if (next.suggestions) suggestions = [...next.suggestions];
    },
  };
  return host;
}
