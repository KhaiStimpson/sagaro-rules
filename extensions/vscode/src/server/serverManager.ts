import type {
  HostCapabilities,
  InitializeParams,
  InitializeResult,
  ProgressParams,
  ServerSnapshot,
  ServerStatus,
  WorkspaceLoadedParams,
} from "../protocol";
import { isStoreLayer, layersFromInitialize, PROTOCOL_VERSION } from "../protocol";
import type { ExitInfo, LaunchedServer, RpcChannel } from "./channel";
import { ErrorCodes, RpcFailure } from "./channel";

export type ServerManagerOptions = {
  /** Picks the solution to load; undefined when there is none (or the user cancelled). */
  selectWorkspace(): Promise<string | undefined>;
  /** Launches the process. Throws an Error with a plain message when it can't. */
  launch(workspace: string): Promise<LaunchedServer>;
  log(message: string): void;
  /** How long `shutdown` and the process exit may take before the process is killed. */
  shutdownTimeoutMs?: number;
};

export type StatusEvent = {
  snapshot: ServerSnapshot;
  /** True for process-level changes (launched, crashed, stopped): the ones webviews hear about. */
  processLevel: boolean;
  /** True when the process died without being asked to. */
  crashed: boolean;
};

type Running = {
  server: LaunchedServer;
  workspace: string;
  /** Resolves once `initialize` has answered; requests wait for it. */
  initialized: Promise<InitializeResult>;
};

function delay(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

/**
 * Owns the `sagaro-rules serve` process: start, initialize, track progress, restart, shut down,
 * and notice crashes. Everything else talks to the server through `request`/`notify`.
 */
export class ServerManager {
  private status: ServerStatus = "stopped";
  private message: string | undefined;
  private progress: ProgressParams | undefined;
  private loaded: WorkspaceLoadedParams | undefined;
  private running: Running | undefined;
  private starting: Promise<boolean> | undefined;
  private stopping = false;
  private initializeResult: InitializeResult | undefined;
  private everStarted = false;
  private readonly statusListeners = new Set<(event: StatusEvent) => void>();
  private readonly notificationListeners = new Set<(method: string, params: unknown) => void>();
  private readonly initializedListeners = new Set<(result: InitializeResult) => void>();

  constructor(private readonly options: ServerManagerOptions) {}

  /** True once `start` has been called at least once (the server is wanted). */
  get started(): boolean {
    return this.everStarted;
  }

  get workspace(): string | undefined {
    return this.running?.workspace;
  }

  get capabilities(): InitializeResult | undefined {
    return this.initializeResult;
  }

  /**
   * The layers the running server offers, for the webview (`InitialState.capabilities`,
   * `host/capabilities`). Undefined until it has initialized. A v1 server, or the store off, gives
   * repo and project only.
   */
  hostCapabilities(): HostCapabilities | undefined {
    if (!this.initializeResult) return undefined;
    const layers = layersFromInitialize(this.initializeResult);
    return { storeLayers: layers.some(isStoreLayer), layers };
  }

  /** True when the server lists `method` in `initialize`'s `capabilities.methods`. */
  supports(method: string): boolean {
    const methods = this.initializeResult?.capabilities["methods"];
    return Array.isArray(methods) && methods.includes(method);
  }

  snapshot(): ServerSnapshot {
    return {
      status: this.status,
      ...(this.message !== undefined ? { message: this.message } : {}),
      ...(this.progress ? { progress: this.progress } : {}),
      ...(this.loaded ? { workspaceLoaded: this.loaded } : {}),
    };
  }

  onStatus(listener: (event: StatusEvent) => void): () => void {
    this.statusListeners.add(listener);
    return () => this.statusListeners.delete(listener);
  }

  /** Each time a (re)started server has answered `initialize`: the moment to resend client state. */
  onInitialized(listener: (result: InitializeResult) => void): () => void {
    this.initializedListeners.add(listener);
    return () => this.initializedListeners.delete(listener);
  }

  /** Server notifications (`sagaro/*`), forwarded unchanged. */
  onNotification(listener: (method: string, params: unknown) => void): () => void {
    this.notificationListeners.add(listener);
    return () => this.notificationListeners.delete(listener);
  }

  /**
   * Starts the server if it isn't running. Resolves true once `initialize` has answered (the
   * workspace keeps loading in the background), false when it couldn't start.
   */
  start(): Promise<boolean> {
    if (this.starting) return this.starting;
    if (this.running && this.status === "failed") return this.restart();
    if (this.running)
      return this.running.initialized.then(
        () => true,
        () => false,
      );
    this.everStarted = true;
    this.starting = this.doStart().finally(() => {
      this.starting = undefined;
    });
    return this.starting;
  }

  async restart(): Promise<boolean> {
    await this.stop();
    return this.start();
  }

  /** Clean shutdown: `shutdown`, `exit`, then kill if the process lingers. */
  async stop(): Promise<void> {
    if (this.starting) await this.starting;
    const running = this.running;
    if (!running) return;
    this.stopping = true;
    const timeout = this.options.shutdownTimeoutMs ?? 3000;
    try {
      await Promise.race([running.server.channel.request("shutdown", undefined), delay(timeout)]);
      running.server.channel.notify("exit");
    } catch {
      // Already gone or not answering: kill below.
    }
    const exited = await Promise.race([
      running.server.exited.then(() => true),
      delay(timeout).then(() => false),
    ]);
    if (!exited) running.server.kill();
    running.server.channel.dispose();
    this.running = undefined;
    this.initializeResult = undefined;
    this.stopping = false;
    this.setStatus("stopped", undefined, true);
  }

  /**
   * Sends a request, waiting for `initialize` if the server is starting. Rejects with
   * `serverNotRunning` when there's no server.
   */
  async request(method: string, params: unknown, signal?: AbortSignal): Promise<unknown> {
    const channel = await this.ready();
    return channel.request(method, params, signal);
  }

  /** Sends a notification if the server is up; dropped otherwise (it re-reads state on start). */
  notify(method: string, params: unknown): void {
    if (this.running && this.initializeResult && this.status !== "failed") {
      this.running.server.channel.notify(method, params);
    }
  }

  get isRunning(): boolean {
    return this.running !== undefined && this.status !== "failed" && this.status !== "stopped";
  }

  private async ready(): Promise<RpcChannel> {
    if (this.starting) await this.starting;
    const running = this.running;
    if (!running || this.status === "failed" || this.status === "stopped") {
      throw new RpcFailure(
        ErrorCodes.serverNotRunning,
        this.message ?? "The Sagaro Rules server isn't running. Restart it from the status bar.",
      );
    }
    await running.initialized;
    return running.server.channel;
  }

  private async doStart(): Promise<boolean> {
    this.progress = undefined;
    this.loaded = undefined;
    this.initializeResult = undefined;
    this.setStatus("starting", undefined, true);

    let workspace: string | undefined;
    try {
      workspace = await this.options.selectWorkspace();
    } catch (error) {
      this.options.log(`Couldn't pick a solution: ${String(error)}`);
    }
    if (!workspace) {
      this.setStatus(
        "stopped",
        "No solution or project to load. Open a folder with a .sln, .slnx or .csproj.",
        true,
      );
      return false;
    }

    let server: LaunchedServer;
    try {
      server = await this.options.launch(workspace);
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      this.options.log(message);
      this.setStatus("failed", message, true);
      return false;
    }

    server.channel.onNotification((method, params) => this.receive(server, method, params));
    void server.exited.then((exit) => this.onExit(server, exit));

    const params: InitializeParams = {
      workspace,
      clientName: "vscode",
      protocolVersion: PROTOCOL_VERSION,
      watchFiles: false,
    };
    const initialized = server.channel
      .request("initialize", params)
      .then((result) => result as InitializeResult);
    this.running = { server, workspace, initialized };
    this.options.log(`Loading ${workspace}`);

    try {
      const result = await initialized;
      if (this.running?.server !== server) return false;
      this.initializeResult = result;
      this.options.log(
        `Server ${result.serverVersion} (protocol ${result.protocolVersion}, MSBuild ${result.msBuildVersion}, Roslyn ${result.roslynVersion}).`,
      );
      if (result.protocolVersion < PROTOCOL_VERSION) {
        this.options.log(
          `The server speaks protocol ${result.protocolVersion}, so rules go in the repo or a project only (no user store).`,
        );
      } else if (result.capabilities.storeLayers !== true) {
        this.options.log(
          "The user store is off for this server (sagaro-rules serve --no-store, or store.enabled: false).",
        );
      }
      if (this.status === "starting" || this.status === "loading")
        this.setStatus("loading", undefined, false);
      for (const listener of this.initializedListeners) listener(result);
      return true;
    } catch (error) {
      if (this.running?.server !== server) return false;
      const message = `The Sagaro Rules server didn't start: ${error instanceof Error ? error.message : String(error)}`;
      this.options.log(message);
      // Detach first, so the exit that follows isn't reported as a crash.
      this.running = undefined;
      server.kill();
      server.channel.dispose();
      this.setStatus("failed", message, true);
      return false;
    }
  }

  private receive(server: LaunchedServer, method: string, params: unknown): void {
    if (this.running?.server !== server) return;
    if (method === "sagaro/progress") {
      this.progress = params as ProgressParams;
      if (this.status === "starting") this.status = "loading";
    } else if (method === "sagaro/workspaceLoaded") {
      const loaded = params as WorkspaceLoadedParams;
      this.loaded = loaded;
      this.progress = undefined;
      if (loaded.error) {
        this.setStatus("failed", loaded.error, false);
      } else {
        this.setStatus("ready", undefined, false);
      }
    }
    for (const listener of this.notificationListeners) listener(method, params);
    if (method === "sagaro/progress") this.emit(false, false);
  }

  private onExit(server: LaunchedServer, exit: ExitInfo): void {
    if (this.running?.server !== server || this.stopping) return;
    server.channel.dispose();
    const how =
      exit.code !== null ? `exit code ${exit.code}` : exit.signal ? `signal ${exit.signal}` : "no exit code";
    const message = `The Sagaro Rules server stopped unexpectedly (${how}). The output log has the details.`;
    this.options.log(message);
    this.running = undefined;
    this.initializeResult = undefined;
    this.status = "failed";
    this.message = message;
    this.emit(true, true);
  }

  private setStatus(status: ServerStatus, message: string | undefined, processLevel: boolean): void {
    this.status = status;
    this.message = message;
    this.emit(processLevel, false);
  }

  private emit(processLevel: boolean, crashed: boolean): void {
    const event: StatusEvent = { snapshot: this.snapshot(), processLevel, crashed };
    for (const listener of this.statusListeners) listener(event);
  }
}
