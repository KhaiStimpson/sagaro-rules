import { spawn } from "node:child_process";
import type { CancellationToken } from "vscode-jsonrpc/node";
import {
  CancellationTokenSource,
  createMessageConnection,
  StreamMessageReader,
  StreamMessageWriter,
  Trace,
} from "vscode-jsonrpc/node";
import type { TraceLevel } from "../settings";
import type { ExitInfo, LaunchedServer } from "./channel";

export type LaunchOptions = {
  command: string;
  args: string[];
  cwd: string;
  trace: TraceLevel;
  /** One line of server stderr (its log), or a trace line. */
  log(line: string): void;
};

/**
 * Starts `sagaro-rules serve` and connects JSON-RPC 2.0 over its stdio with LSP
 * `Content-Length` framing (docs/design.md, section 7.1). stderr is the server's log.
 */
export function launchServer(options: LaunchOptions): LaunchedServer {
  const child = spawn(options.command, options.args, {
    cwd: options.cwd,
    stdio: ["pipe", "pipe", "pipe"],
    windowsHide: true,
    env: { ...process.env, DOTNET_CLI_UI_LANGUAGE: "en", DOTNET_NOLOGO: "1" },
  });

  const exited = new Promise<ExitInfo>((resolve) => {
    child.once("exit", (code, signal) => resolve({ code, signal }));
    child.once("error", (error) => {
      options.log(`Couldn't start ${options.command}: ${error.message}`);
      resolve({ code: null, signal: null });
    });
  });

  let partial = "";
  child.stderr.setEncoding("utf8");
  child.stderr.on("data", (chunk: string) => {
    const lines = (partial + chunk).split(/\r?\n/);
    partial = lines.pop() ?? "";
    for (const line of lines) options.log(line);
  });

  const connection = createMessageConnection(
    new StreamMessageReader(child.stdout),
    new StreamMessageWriter(child.stdin),
  );
  if (options.trace !== "off") {
    const log = (message: unknown, data?: string) => {
      const text = typeof message === "string" ? message : JSON.stringify(message);
      options.log(data ? `[trace] ${text}\n${data}` : `[trace] ${text}`);
    };
    void connection.trace(Trace.fromString(options.trace), { log });
  }
  connection.onError(([error]) => options.log(`JSON-RPC error: ${error.message}`));
  connection.listen();

  return {
    exited,
    kill: () => {
      if (child.exitCode === null && !child.killed) child.kill();
    },
    channel: {
      request(method, params, signal) {
        // No params at all (not `[null]`) for parameterless methods such as `shutdown`.
        const send = (token?: CancellationToken) =>
          params === undefined || params === null
            ? token
              ? connection.sendRequest(method, token)
              : connection.sendRequest(method)
            : token
              ? connection.sendRequest(method, params, token)
              : connection.sendRequest(method, params);
        if (!signal) return send();
        const source = new CancellationTokenSource();
        const onAbort = () => source.cancel();
        signal.addEventListener("abort", onAbort, { once: true });
        return send(source.token).finally(() => {
          signal.removeEventListener("abort", onAbort);
          source.dispose();
        });
      },
      notify(method, params) {
        void (params === undefined || params === null
          ? connection.sendNotification(method)
          : connection.sendNotification(method, params));
      },
      onNotification(handler) {
        connection.onNotification((method, params) => handler(method, params));
      },
      dispose() {
        connection.dispose();
      },
    },
  };
}
