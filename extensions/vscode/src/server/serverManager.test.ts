import { describe, expect, it, vi } from "vitest";
import { FakeServer, INITIALIZE_RESULT } from "../test/fakeServer";
import type { ServerManagerOptions, StatusEvent } from "./serverManager";
import { ServerManager } from "./serverManager";

function setup(overrides: Partial<ServerManagerOptions> = {}) {
  const servers: FakeServer[] = [];
  const events: StatusEvent[] = [];
  const log = vi.fn();
  const manager = new ServerManager({
    selectWorkspace: async () => "C:\\repo\\App.sln",
    launch: async () => {
      const server = new FakeServer();
      servers.push(server);
      return server;
    },
    log,
    shutdownTimeoutMs: 50,
    ...overrides,
  });
  manager.onStatus((e) => events.push(e));
  return { manager, servers, events, log };
}

const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

describe("ServerManager", () => {
  it("launches, initializes with the protocol v2 params and reports loading", async () => {
    const { manager, servers, events } = setup();
    expect(await manager.start()).toBe(true);
    expect(servers[0]?.requests[0]).toEqual({
      method: "initialize",
      params: { workspace: "C:\\repo\\App.sln", clientName: "vscode", protocolVersion: 2, watchFiles: false },
    });
    expect(events.map((e) => e.snapshot.status)).toEqual(["starting", "loading"]);
    expect(events[0]?.processLevel).toBe(true);
    expect(manager.supports("generalizeSelection")).toBe(true);
    expect(manager.supports("listProjects")).toBe(false);
  });

  it("offers the store layers a v2 server lists", async () => {
    const { manager, log } = setup({
      launch: async () => {
        const server = new FakeServer();
        server.responders.set("initialize", () => ({
          ...INITIALIZE_RESULT,
          protocolVersion: 2,
          capabilities: {
            methods: ["listRules"],
            storeLayers: true,
            layers: ["global", "userRepo", "userProject", "repo", "project"],
          },
        }));
        return server;
      },
    });
    expect(manager.hostCapabilities()).toBeUndefined();
    await manager.start();
    expect(manager.hostCapabilities()).toEqual({
      storeLayers: true,
      layers: ["global", "userRepo", "userProject", "repo", "project"],
    });
    expect(log.mock.calls.flat().join("\n")).not.toContain("no user store");
  });

  it("falls back to repo and project when the server answers protocol 1", async () => {
    const { manager, log } = setup();
    await manager.start();
    expect(manager.hostCapabilities()).toEqual({ storeLayers: false, layers: ["repo", "project"] });
    expect(log).toHaveBeenCalledWith(
      "The server speaks protocol 1, so rules go in the repo or a project only (no user store).",
    );
    await manager.stop();
    expect(manager.hostCapabilities()).toBeUndefined();
  });

  it("starts once when asked twice at the same time", async () => {
    const { manager, servers } = setup();
    const [a, b] = await Promise.all([manager.start(), manager.start()]);
    expect(a && b).toBe(true);
    expect(servers).toHaveLength(1);
  });

  it("tracks progress and the loaded workspace in its snapshot, and forwards notifications", async () => {
    const { manager, servers } = setup();
    const seen: string[] = [];
    manager.onNotification((method) => seen.push(method));
    await manager.start();
    servers[0]?.send("sagaro/progress", { stage: "load", message: "Loading", done: 12, total: 32 });
    expect(manager.snapshot()).toMatchObject({ status: "loading", progress: { done: 12, total: 32 } });
    const loaded = {
      workspace: "C:\\repo\\App.sln",
      projectCount: 32,
      documentCount: 660,
      loadMs: 12500,
      diagnostics: [],
    };
    servers[0]?.send("sagaro/workspaceLoaded", loaded);
    expect(manager.snapshot()).toEqual({ status: "ready", workspaceLoaded: loaded });
    expect(seen).toEqual(["sagaro/progress", "sagaro/workspaceLoaded"]);
  });

  it("reports a load error as failed", async () => {
    const { manager, servers } = setup();
    await manager.start();
    servers[0]?.send("sagaro/workspaceLoaded", {
      workspace: "x",
      projectCount: 0,
      documentCount: 0,
      loadMs: 1,
      diagnostics: [],
      error: "MSBuild couldn't be found.",
    });
    expect(manager.snapshot()).toMatchObject({ status: "failed", message: "MSBuild couldn't be found." });
  });

  it("makes requests wait for initialize", async () => {
    const { manager, servers } = setup();
    const startup = manager.start();
    const pending = manager.request("listRules", {});
    await startup;
    servers[0]?.responders.set("listRules", () => ({ rules: [], errors: [] }));
    expect(await pending).toEqual({ rules: [], errors: [] });
    expect(servers[0]?.requests.map((r) => r.method)).toEqual(["initialize", "listRules"]);
  });

  it("rejects requests plainly when the server isn't running", async () => {
    const { manager } = setup();
    await expect(manager.request("listRules", {})).rejects.toMatchObject({
      code: -32099,
      message: "The Sagaro Rules server isn't running. Restart it from the status bar.",
    });
  });

  it("drops notifications until initialized", async () => {
    const { manager, servers } = setup();
    manager.notify("sagaro/didChange", { path: "a", text: "x" });
    await manager.start();
    manager.notify("sagaro/didChange", { path: "b", text: "y" });
    expect(servers[0]?.notifications).toEqual([
      { method: "sagaro/didChange", params: { path: "b", text: "y" } },
    ]);
  });

  it("notices a crash, says so plainly, and can restart", async () => {
    const { manager, servers, events } = setup();
    await manager.start();
    servers[0]?.exit(134);
    await flush();
    const crash = events.at(-1);
    expect(crash).toMatchObject({ crashed: true, processLevel: true, snapshot: { status: "failed" } });
    expect(crash?.snapshot.message).toBe(
      "The Sagaro Rules server stopped unexpectedly (exit code 134). The output log has the details.",
    );
    await expect(manager.request("listRules", {})).rejects.toMatchObject({ code: -32099 });

    expect(await manager.start()).toBe(true);
    expect(servers).toHaveLength(2);
    expect(manager.snapshot().status).toBe("loading");
  });

  it("shuts down cleanly: shutdown, exit, no kill", async () => {
    const { manager, servers, events } = setup();
    await manager.start();
    await manager.stop();
    const server = servers[0];
    expect(server?.requests.at(-1)?.method).toBe("shutdown");
    expect(server?.notifications).toContainEqual({ method: "exit", params: undefined });
    expect(server?.killed).toBe(false);
    expect(server?.disposed).toBe(true);
    expect(events.at(-1)).toMatchObject({ snapshot: { status: "stopped" }, crashed: false });
  });

  it("kills a server that doesn't answer shutdown", async () => {
    const { manager, servers } = setup();
    await manager.start();
    const server = servers[0];
    server?.responders.set("shutdown", () => new Promise(() => {}));
    if (server) server.channel.notify = () => {};
    await manager.stop();
    expect(server?.killed).toBe(true);
  });

  it("restarts with a fresh process and tells listeners it initialized again", async () => {
    const { manager, servers } = setup();
    const initialized = vi.fn();
    manager.onInitialized(initialized);
    await manager.start();
    await manager.restart();
    expect(servers).toHaveLength(2);
    expect(servers[0]?.requests.at(-1)?.method).toBe("shutdown");
    expect(initialized).toHaveBeenCalledTimes(2);
  });

  it("stays stopped with a plain message when there's no solution", async () => {
    const { manager, servers } = setup({ selectWorkspace: async () => undefined });
    expect(await manager.start()).toBe(false);
    expect(servers).toHaveLength(0);
    expect(manager.snapshot()).toEqual({
      status: "stopped",
      message: "No solution or project to load. Open a folder with a .sln, .slnx or .csproj.",
    });
  });

  it("fails with the launcher's message when the server can't be found", async () => {
    const { manager } = setup({
      launch: async () => {
        throw new Error("Couldn't find the Sagaro Rules server.");
      },
    });
    expect(await manager.start()).toBe(false);
    expect(manager.snapshot()).toEqual({
      status: "failed",
      message: "Couldn't find the Sagaro Rules server.",
    });
  });

  it("fails and kills the process when initialize fails", async () => {
    const server = new FakeServer();
    server.responders.set("initialize", () => {
      throw new Error("Unsupported protocol version 1.");
    });
    const { manager } = setup({ launch: async () => server });
    expect(await manager.start()).toBe(false);
    expect(manager.snapshot()).toEqual({
      status: "failed",
      message: "The Sagaro Rules server didn't start: Unsupported protocol version 1.",
    });
    expect(server.killed).toBe(true);
  });
});
