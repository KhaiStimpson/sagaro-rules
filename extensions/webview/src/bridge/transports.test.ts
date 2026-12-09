import { describe, expect, it, vi } from "vitest";
import type { VsCodeApi, WebView2Bridge } from "./transports";
import { createVsCodeTransport, createWebView2Transport, detectTransport } from "./transports";

describe("VS Code transport", () => {
  it("posts through the VS Code API and listens to window messages", () => {
    const api: VsCodeApi = { postMessage: vi.fn(), getState: vi.fn(() => ({ a: 1 })), setState: vi.fn() };
    const transport = createVsCodeTransport(api);
    const listener = vi.fn();
    const off = transport.listen(listener);
    transport.post({ type: "cancel", id: 3 });
    window.dispatchEvent(
      new MessageEvent("message", { data: { type: "notification", method: "x", params: 1 } }),
    );
    off();
    window.dispatchEvent(new MessageEvent("message", { data: "after" }));
    expect(api.postMessage).toHaveBeenCalledWith({ type: "cancel", id: 3 });
    expect(listener).toHaveBeenCalledTimes(1);
    expect(transport.loadState()).toEqual({ a: 1 });
    transport.saveState({ b: 2 });
    expect(api.setState).toHaveBeenCalledWith({ b: 2 });
  });
});

describe("WebView2 transport", () => {
  it("posts through chrome.webview and sends setState to the host", () => {
    const handlers = new Set<(e: { data: unknown }) => void>();
    const webview: WebView2Bridge = {
      postMessage: vi.fn(),
      addEventListener: (_t, l) => handlers.add(l),
      removeEventListener: (_t, l) => handlers.delete(l),
    };
    const transport = createWebView2Transport(webview);
    const listener = vi.fn();
    transport.listen(listener);
    for (const h of handlers) h({ data: { type: "response", id: 1, result: null } });
    transport.saveState({ view: "discovery" });
    expect(listener).toHaveBeenCalledWith({ type: "response", id: 1, result: null });
    expect(webview.postMessage).toHaveBeenCalledWith({
      type: "notification",
      method: "setState",
      params: { state: { view: "discovery" } },
    });
  });
});

describe("detectTransport", () => {
  it("finds VS Code, then WebView2, else nothing", () => {
    const api: VsCodeApi = { postMessage: vi.fn(), getState: vi.fn(), setState: vi.fn() };
    const webview: WebView2Bridge = {
      postMessage: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    };
    expect(detectTransport({ ...globalThis, acquireVsCodeApi: () => api })?.kind).toBe("vscode");
    expect(detectTransport({ ...globalThis, acquireVsCodeApi: undefined, chrome: { webview } })?.kind).toBe(
      "vs",
    );
    expect(
      detectTransport({ ...globalThis, acquireVsCodeApi: undefined, chrome: undefined }),
    ).toBeUndefined();
  });
});
