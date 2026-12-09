import type {
  HostToUiMessage,
  IncomingNotificationMethod,
  IncomingNotifications,
  ParamsOf,
  RequestMethod,
  ResponseError,
  ResultOf,
  UiNotificationMethod,
  UiNotifications,
  UiToHostMessage,
} from "./messages";
import { parseHostMessage } from "./messages";

/** How the UI reaches its host. One adapter per host; see transports.ts. */
export type HostTransport = {
  readonly kind: "vscode" | "vs" | "mock";
  post(message: UiToHostMessage): void;
  /** Subscribes to raw host messages. Returns an unsubscribe function. */
  listen(listener: (message: unknown) => void): () => void;
  /** State the host kept for the UI synchronously (VS Code's `getState`), if any. */
  loadState(): unknown;
  saveState(state: unknown): void;
};

/** A JSON-RPC error that came back through the host. */
export class RpcError extends Error {
  readonly code: number;
  readonly data: unknown;

  constructor(error: ResponseError) {
    super(error.message);
    this.name = "RpcError";
    this.code = error.code;
    this.data = error.data;
  }
}

export function isAbortError(error: unknown): boolean {
  return error instanceof DOMException && error.name === "AbortError";
}

type Pending = {
  resolve: (value: unknown) => void;
  reject: (reason: unknown) => void;
};

type AnyHandler = (params: unknown) => void;

export type RequestOptions = {
  /** Aborting sends `cancel` to the host and rejects the promise with an AbortError. */
  signal?: AbortSignal;
};

/** Typed request/notification client over a host transport. */
export class HostClient {
  private nextId = 1;
  private readonly pending = new Map<number, Pending>();
  private readonly handlers = new Map<string, Set<AnyHandler>>();
  private readonly unlisten: () => void;

  constructor(private readonly transport: HostTransport) {
    this.unlisten = transport.listen((raw) => this.receive(raw));
  }

  get hostKind(): HostTransport["kind"] {
    return this.transport.kind;
  }

  request<M extends RequestMethod>(
    method: M,
    params: ParamsOf<M>,
    options: RequestOptions = {},
  ): Promise<ResultOf<M>> {
    const { signal } = options;
    if (signal?.aborted) return Promise.reject(abortError());
    const id = this.nextId++;
    return new Promise<ResultOf<M>>((resolve, reject) => {
      const onAbort = () => {
        if (!this.pending.delete(id)) return;
        this.transport.post({ type: "cancel", id });
        reject(abortError());
      };
      this.pending.set(id, {
        // The host forwards the server's result for this method; the server owns its shape.
        resolve: (value) => {
          signal?.removeEventListener("abort", onAbort);
          resolve(value as ResultOf<M>);
        },
        reject: (reason) => {
          signal?.removeEventListener("abort", onAbort);
          reject(reason);
        },
      });
      signal?.addEventListener("abort", onAbort, { once: true });
      this.transport.post({ type: "request", id, method, params });
    });
  }

  notify<N extends UiNotificationMethod>(method: N, params: UiNotifications[N]): void {
    this.transport.post({ type: "notification", method, params });
  }

  onNotification<N extends IncomingNotificationMethod>(
    method: N,
    handler: (params: IncomingNotifications[N]) => void,
  ): () => void {
    let set = this.handlers.get(method);
    if (!set) {
      set = new Set();
      this.handlers.set(method, set);
    }
    // Notifications are keyed by method; the host forwards the params the protocol defines.
    const anyHandler = handler as AnyHandler;
    set.add(anyHandler);
    return () => {
      set.delete(anyHandler);
    };
  }

  loadState(): unknown {
    return this.transport.loadState();
  }

  saveState(state: unknown): void {
    this.transport.saveState(state);
  }

  dispose(): void {
    this.unlisten();
    for (const pending of this.pending.values()) pending.reject(abortError());
    this.pending.clear();
    this.handlers.clear();
  }

  private receive(raw: unknown): void {
    const message: HostToUiMessage | undefined = parseHostMessage(raw);
    if (!message) return;
    if (message.type === "response") {
      const pending = this.pending.get(message.id);
      if (!pending) return; // cancelled, or not ours
      this.pending.delete(message.id);
      if ("error" in message) pending.reject(new RpcError(message.error));
      else pending.resolve(message.result);
      return;
    }
    const set = this.handlers.get(message.method);
    if (!set) return;
    for (const handler of [...set]) handler(message.params);
  }
}

function abortError(): DOMException {
  return new DOMException("The request was cancelled.", "AbortError");
}
