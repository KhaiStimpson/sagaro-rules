import type { InitializeResult } from "../protocol";
import type { ExitInfo, LaunchedServer, RpcChannel } from "../server/channel";

export const INITIALIZE_RESULT: InitializeResult = {
  protocolVersion: 1,
  serverVersion: "0.1.0-test",
  msBuildVersion: "17.14",
  roslynVersion: "5.0",
  capabilities: { methods: ["previewMatches", "listRules", "generalizeSelection"] },
};

type Responder = (params: unknown, signal: AbortSignal | undefined) => unknown | Promise<unknown>;

/**
 * An in-memory `sagaro-rules serve`: answers requests from `responders` (by default
 * `initialize` and `shutdown`), records notifications, and can push notifications or "crash".
 */
export class FakeServer implements LaunchedServer {
  readonly requests: { method: string; params: unknown }[] = [];
  readonly notifications: { method: string; params: unknown }[] = [];
  killed = false;
  disposed = false;
  readonly exited: Promise<ExitInfo>;
  private exitWith: (info: ExitInfo) => void = () => {};
  private readonly handlers: ((method: string, params: unknown) => void)[] = [];
  readonly responders = new Map<string, Responder>([
    ["initialize", () => INITIALIZE_RESULT],
    ["shutdown", () => null],
  ]);

  constructor() {
    this.exited = new Promise((resolve) => {
      this.exitWith = resolve;
    });
  }

  readonly channel: RpcChannel = {
    request: async (method, params, signal) => {
      this.requests.push({ method, params });
      const responder = this.responders.get(method);
      if (!responder) throw Object.assign(new Error(`Unhandled method ${method}`), { code: -32601 });
      return responder(params, signal);
    },
    notify: (method, params) => {
      this.notifications.push({ method, params });
      if (method === "exit") this.exit(0);
    },
    onNotification: (handler) => {
      this.handlers.push(handler);
    },
    dispose: () => {
      this.disposed = true;
    },
  };

  /** The server sends a notification. */
  send(method: string, params: unknown): void {
    for (const handler of this.handlers) handler(method, params);
  }

  exit(code: number | null, signal: string | null = null): void {
    this.exitWith({ code, signal });
  }

  kill(): void {
    this.killed = true;
    this.exit(null, "SIGTERM");
  }
}
