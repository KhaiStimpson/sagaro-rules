/** A JSON-RPC connection to a running server, reduced to what the extension uses. */
export type RpcChannel = {
  /** Aborting `signal` sends `$/cancelRequest` for this request. */
  request(method: string, params: unknown, signal?: AbortSignal): Promise<unknown>;
  notify(method: string, params?: unknown): void;
  /** Every notification the server sends. */
  onNotification(handler: (method: string, params: unknown) => void): void;
  dispose(): void;
};

export type ExitInfo = { code: number | null; signal: string | null };

/** A launched server process. */
export type LaunchedServer = {
  channel: RpcChannel;
  /** Settles when the process exits (or fails to start). */
  exited: Promise<ExitInfo>;
  kill(): void;
};

/** A JSON-RPC error as it crosses the bridge: code, plain message, optional data. */
export type RpcErrorShape = { code: number; message: string; data?: unknown };

export const ErrorCodes = {
  /** JSON-RPC internal error. */
  internal: -32603,
  methodNotFound: -32601,
  invalidParams: -32602,
  /** LSP's RequestCancelled. */
  cancelled: -32800,
  /** Ours: the server isn't running. */
  serverNotRunning: -32099,
} as const;

/** Turns anything thrown by a request into the bridge's error shape. */
export function toRpcError(error: unknown): RpcErrorShape {
  if (typeof error === "object" && error !== null) {
    const code = "code" in error ? error.code : undefined;
    const message = "message" in error ? error.message : undefined;
    if (typeof code === "number" && typeof message === "string") {
      const data = "data" in error ? error.data : undefined;
      return data === undefined ? { code, message } : { code, message, data };
    }
    if (error instanceof Error && error.name === "AbortError") {
      return { code: ErrorCodes.cancelled, message: "The request was cancelled." };
    }
    if (typeof message === "string") return { code: ErrorCodes.internal, message };
  }
  return { code: ErrorCodes.internal, message: String(error) };
}

/** An Error carrying a JSON-RPC code, so `toRpcError` passes the code through. */
export class RpcFailure extends Error {
  constructor(
    readonly code: number,
    message: string,
    readonly data?: unknown,
  ) {
    super(message);
    this.name = "RpcFailure";
  }
}
