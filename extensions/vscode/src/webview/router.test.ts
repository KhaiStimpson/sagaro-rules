import { beforeEach, describe, expect, it, vi } from "vitest";
import type { HostToUiMessage, InitialState } from "../protocol";
import { RpcFailure } from "../server/channel";
import type { RouterHost } from "./router";
import { WebviewRouter } from "./router";

type Call = {
  method: string;
  params: unknown;
  signal: AbortSignal;
  resolve(value: unknown): void;
  reject(error: unknown): void;
};

/** A fake server whose requests the test answers by hand. */
function fakeServer() {
  const calls: Call[] = [];
  return {
    calls,
    request: (method: string, params: unknown, signal: AbortSignal) =>
      new Promise<unknown>((resolve, reject) => calls.push({ method, params, signal, resolve, reject })),
  };
}

const INITIAL: InitialState = { view: { view: "discovery" }, server: { status: "loading" } };

function setup() {
  const posted: HostToUiMessage[] = [];
  const server = fakeServer();
  const host: RouterHost = {
    getInitialState: vi.fn(async () => INITIAL),
    restartServer: vi.fn(async () => {}),
    openLocation: vi.fn(),
    showInfo: vi.fn(),
    previewMaxResults: () => 50,
    ruleCreated: vi.fn(),
    suggestionDismissed: vi.fn(),
  };
  const router = new WebviewRouter((m) => posted.push(m), server, host);
  return { posted, server, host, router };
}

const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

describe("WebviewRouter", () => {
  let t: ReturnType<typeof setup>;
  beforeEach(() => {
    t = setup();
  });

  /** The UI sends a request, and the router gets to forward it. */
  async function ask(id: number, method: string, params: unknown) {
    t.router.receive({ type: "request", id, method, params });
    await flush();
  }

  /** The server answers its nth request, and the router gets to reply. */
  async function answer(call: number, result: unknown) {
    t.server.calls[call]?.resolve(result);
    await flush();
  }

  it("answers getInitialState itself", async () => {
    await ask(1, "getInitialState", null);
    expect(t.posted).toEqual([{ type: "response", id: 1, result: INITIAL }]);
    expect(t.server.calls).toHaveLength(0);
  });

  it("forwards server methods and returns the result under the UI's id", async () => {
    await ask(7, "listRules", {});
    expect(t.server.calls[0]).toMatchObject({ method: "listRules", params: {} });
    await answer(0, { rules: [], errors: [] });
    expect(t.posted).toEqual([{ type: "response", id: 7, result: { rules: [], errors: [] } }]);
  });

  it("passes server errors through with code, message and data", async () => {
    await ask(2, "createRule", { draft: {}, layer: "repo" });
    t.server.calls[0]?.reject(
      new RpcFailure(-32602, "The match pattern is empty.", { errors: [{ field: "match" }] }),
    );
    await flush();
    expect(t.posted).toEqual([
      {
        type: "response",
        id: 2,
        error: {
          code: -32602,
          message: "The match pattern is empty.",
          data: { errors: [{ field: "match" }] },
        },
      },
    ]);
  });

  it("cancels the server request when the UI sends cancel, and still replies", async () => {
    await ask(3, "previewMatches", { pattern: "x" });
    const call = t.server.calls[0];
    expect(call?.signal.aborted).toBe(false);
    t.router.receive({ type: "cancel", id: 3 });
    expect(call?.signal.aborted).toBe(true);
    call?.reject(new RpcFailure(-32800, "Request cancelled."));
    await flush();
    expect(t.posted).toEqual([
      { type: "response", id: 3, error: { code: -32800, message: "Request cancelled." } },
    ]);
  });

  it("ignores cancel for unknown ids", () => {
    expect(() => t.router.receive({ type: "cancel", id: 99 })).not.toThrow();
  });

  it("caps previewMatches at the maxResults setting", async () => {
    await ask(4, "previewMatches", { pattern: "x", maxResults: 200 });
    expect(t.server.calls[0]?.params).toEqual({ pattern: "x", maxResults: 50 });
  });

  it("rejects methods that are neither server nor host methods", async () => {
    await ask(5, "initialize", {});
    expect(t.posted).toEqual([
      { type: "response", id: 5, error: { code: -32601, message: "Unknown method initialize." } },
    ]);
    expect(t.server.calls).toHaveLength(0);
  });

  it("holds notifications until ready, and again after the page reloads", async () => {
    t.router.notify("sagaro/progress", { stage: "load", message: "early" });
    expect(t.posted).toHaveLength(0);
    t.router.receive({ type: "notification", method: "ready", params: null });
    t.router.notify("sagaro/progress", { stage: "load", message: "now" });
    expect(t.posted).toEqual([
      { type: "notification", method: "sagaro/progress", params: { stage: "load", message: "now" } },
    ]);

    t.router.receive({ type: "request", id: 6, method: "getInitialState", params: null });
    t.router.notify("host/serverStatus", { status: "failed" });
    expect(t.posted).toHaveLength(1);
  });

  it("restarts the server for restartServer", async () => {
    await ask(8, "restartServer", null);
    expect(t.host.restartServer).toHaveBeenCalled();
    expect(t.posted).toEqual([{ type: "response", id: 8, result: null }]);
  });

  it("opens locations and shows info for UI notifications", () => {
    const range = { start: { line: 1, character: 2 }, end: { line: 1, character: 9 } };
    t.router.receive({ type: "notification", method: "openLocation", params: { path: "C:\\a.cs", range } });
    t.router.receive({
      type: "notification",
      method: "openLocation",
      params: { path: "C:\\b.yaml", range: "bad" },
    });
    t.router.receive({
      type: "notification",
      method: "showInfo",
      params: { message: "Hi", kind: "warning" },
    });
    expect(t.host.openLocation).toHaveBeenNthCalledWith(1, { path: "C:\\a.cs", range });
    expect(t.host.openLocation).toHaveBeenNthCalledWith(2, { path: "C:\\b.yaml" });
    expect(t.host.showInfo).toHaveBeenCalledWith({ message: "Hi", kind: "warning" });
  });

  it("ignores malformed messages", () => {
    for (const raw of [null, 42, "x", { type: "request", id: "1", method: "listRules" }, { type: "nope" }]) {
      t.router.receive(raw);
    }
    expect(t.posted).toHaveLength(0);
  });

  it("reports a created rule with the files the last preview matched", async () => {
    await ask(10, "previewMatches", { pattern: "x" });
    await answer(0, {
      matches: [{ path: "C:\\a.cs" }, { path: "C:\\b.cs" }, { path: "C:\\a.cs" }],
    });

    await ask(11, "createRule", { draft: {}, layer: "repo", projectPath: null });
    const created = {
      id: "SR0004",
      path: "C:\\.sagaro\\rules\\SR0004-x.yaml",
      content: "",
      projectsToReload: ["C:\\a.csproj"],
    };
    await answer(1, created);
    expect(t.host.ruleCreated).toHaveBeenCalledWith(created, ["C:\\a.cs", "C:\\b.cs"]);
  });

  it("reports a dismissal that created dismissed.yaml with the projects to reload", async () => {
    await ask(14, "dismissSuggestion", { id: "S1" });
    await answer(0, { projectsToReload: ["C:\\a.csproj", "C:\\b.csproj"] });
    expect(t.host.suggestionDismissed).toHaveBeenCalledWith(["C:\\a.csproj", "C:\\b.csproj"]);
  });

  it("doesn't report a dismissal with nothing to reload, or from an older server", async () => {
    await ask(15, "dismissSuggestion", { id: "S1" });
    await ask(16, "dismissSuggestion", { id: "S2" });
    await answer(0, { projectsToReload: [] });
    await answer(1, null);
    expect(t.host.suggestionDismissed).not.toHaveBeenCalled();
    expect(t.posted).toContainEqual({ type: "response", id: 16, result: null });
  });

  it("doesn't report a dry run as created", async () => {
    await ask(12, "createRule", { draft: {}, dryRun: true });
    await answer(0, { id: "SR0004", path: "p", content: "", projectsToReload: [] });
    expect(t.host.ruleCreated).not.toHaveBeenCalled();
  });

  it("aborts everything in flight on dispose and stops posting", async () => {
    await ask(13, "discover", {});
    t.router.dispose();
    expect(t.server.calls[0]?.signal.aborted).toBe(true);
    await answer(0, { suggestions: [] });
    expect(t.posted).toHaveLength(0);
  });
});
