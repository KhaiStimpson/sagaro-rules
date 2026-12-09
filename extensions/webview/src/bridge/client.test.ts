import { describe, expect, it, vi } from "vitest";
import type { HostTransport } from "./client";
import { HostClient, isAbortError, RpcError } from "./client";
import type { UiToHostMessage } from "./messages";

function fakeTransport() {
  const posted: UiToHostMessage[] = [];
  let listener: ((m: unknown) => void) | undefined;
  const transport: HostTransport = {
    kind: "mock",
    post: (m) => posted.push(m),
    listen(l) {
      listener = l;
      return () => {
        listener = undefined;
      };
    },
    loadState: () => undefined,
    saveState: () => undefined,
  };
  const send = (m: unknown) => listener?.(m);
  return { transport, posted, send };
}

describe("HostClient", () => {
  it("sends a request and resolves with the matching response", async () => {
    const { transport, posted, send } = fakeTransport();
    const client = new HostClient(transport);
    const promise = client.request("discover", { includeDismissed: false });
    expect(posted).toEqual([
      { type: "request", id: 1, method: "discover", params: { includeDismissed: false } },
    ]);
    send({ type: "response", id: 1, result: { suggestions: [] } });
    await expect(promise).resolves.toEqual({ suggestions: [] });
  });

  it("rejects with an RpcError carrying the server's code and data", async () => {
    const { transport, send } = fakeTransport();
    const client = new HostClient(transport);
    const promise = client.request("createRule", { draft: {}, layer: "repo", projectPath: null });
    send({ type: "response", id: 1, error: { code: -32602, message: "Bad draft", data: { errors: [] } } });
    const error = await promise.catch((e: unknown) => e);
    expect(error).toBeInstanceOf(RpcError);
    expect(error).toMatchObject({ code: -32602, message: "Bad draft", data: { errors: [] } });
  });

  it("posts cancel and rejects with an AbortError when the signal aborts", async () => {
    const { transport, posted, send } = fakeTransport();
    const client = new HostClient(transport);
    const controller = new AbortController();
    const promise = client.request("previewMatches", { pattern: "x" }, { signal: controller.signal });
    controller.abort();
    const error = await promise.catch((e: unknown) => e);
    expect(isAbortError(error)).toBe(true);
    expect(posted.at(-1)).toEqual({ type: "cancel", id: 1 });
    // A late response for the cancelled request is ignored.
    send({ type: "response", id: 1, result: {} });
  });

  it("dispatches notifications by method and stops after unsubscribe", () => {
    const { transport, send } = fakeTransport();
    const client = new HostClient(transport);
    const handler = vi.fn();
    const off = client.onNotification("sagaro/progress", handler);
    send({ type: "notification", method: "sagaro/progress", params: { stage: "load", message: "Loading" } });
    off();
    send({ type: "notification", method: "sagaro/progress", params: { stage: "load", message: "Again" } });
    expect(handler).toHaveBeenCalledTimes(1);
    expect(handler).toHaveBeenCalledWith({ stage: "load", message: "Loading" });
  });

  it("ignores messages that aren't part of the bridge", () => {
    const { transport, send } = fakeTransport();
    const client = new HostClient(transport);
    const handler = vi.fn();
    client.onNotification("host/themeChanged", handler);
    send("hello");
    send({ type: "response" });
    send(null);
    expect(handler).not.toHaveBeenCalled();
  });

  it("sends UI notifications", () => {
    const { transport, posted } = fakeTransport();
    const client = new HostClient(transport);
    client.notify("openLocation", { path: "C:/a.cs" });
    expect(posted).toEqual([{ type: "notification", method: "openLocation", params: { path: "C:/a.cs" } }]);
  });
});
