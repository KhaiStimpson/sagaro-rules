import type { HostTransport } from "./client";
import type { UiToHostMessage } from "./messages";

/** The object VS Code's `acquireVsCodeApi()` returns. It may be acquired only once per page. */
export type VsCodeApi = {
  postMessage(message: unknown): void;
  getState(): unknown;
  setState(state: unknown): void;
};

/** The slice of `window.chrome.webview` (WebView2) this UI uses. */
export type WebView2Bridge = {
  postMessage(message: unknown): void;
  addEventListener(type: "message", listener: (event: { data: unknown }) => void): void;
  removeEventListener(type: "message", listener: (event: { data: unknown }) => void): void;
};

declare global {
  // Injected by VS Code into webviews.
  var acquireVsCodeApi: (() => VsCodeApi) | undefined;
  // Present in WebView2.
  var chrome: { webview?: WebView2Bridge } | undefined;
}

/**
 * VS Code webview: `postMessage` to the extension, which answers with `webview.postMessage`
 * (delivered as a window `message` event). State persists with VS Code's own get/setState.
 */
export function createVsCodeTransport(api: VsCodeApi, target: Window = window): HostTransport {
  return {
    kind: "vscode",
    post: (message: UiToHostMessage) => api.postMessage(message),
    listen(listener) {
      const onMessage = (event: MessageEvent<unknown>) => listener(event.data);
      target.addEventListener("message", onMessage);
      return () => target.removeEventListener("message", onMessage);
    },
    loadState: () => api.getState(),
    saveState: (state) => api.setState(state),
  };
}

/**
 * WebView2 (VS 2026 tool window): `chrome.webview.postMessage(obj)` reaches the host as
 * `WebMessageAsJson`; the host answers with `CoreWebView2.PostWebMessageAsJson(json)`.
 * WebView2 has no state store, so `setState` goes to the host, which returns it as
 * `InitialState.persisted` next time.
 */
export function createWebView2Transport(webview: WebView2Bridge): HostTransport {
  return {
    kind: "vs",
    post: (message: UiToHostMessage) => webview.postMessage(message),
    listen(listener) {
      const onMessage = (event: { data: unknown }) => listener(event.data);
      webview.addEventListener("message", onMessage);
      return () => webview.removeEventListener("message", onMessage);
    },
    loadState: () => undefined,
    saveState: (state) =>
      webview.postMessage({ type: "notification", method: "setState", params: { state } }),
  };
}

/** Picks the adapter for the host the page is running in, or undefined outside a known host. */
export function detectTransport(scope: typeof globalThis = globalThis): HostTransport | undefined {
  if (typeof scope.acquireVsCodeApi === "function") return createVsCodeTransport(scope.acquireVsCodeApi());
  const webview = scope.chrome?.webview;
  if (webview) return createWebView2Transport(webview);
  return undefined;
}
