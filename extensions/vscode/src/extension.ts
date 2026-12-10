import type * as vscode from "vscode";
import { SagaroController } from "./controller";
import type { HostCapabilities } from "./protocol";

let controller: SagaroController | undefined;

/** The API this extension exposes to others (and to the integration tests). */
export type SagaroRulesApi = {
  /** Starts the server if needed; true once it answered `initialize`. */
  start(): Promise<boolean>;
  request(method: string, params: unknown): Promise<unknown>;
  /** The same request sent through the webview bridge, with the host's side effects (e.g. reloading projects after createRule). */
  bridgeRequest(method: string, params: unknown): Promise<unknown>;
  status(): string;
  /** The layers the running server offers (undefined until it has initialized). */
  capabilities(): HostCapabilities | undefined;
};

export function activate(context: vscode.ExtensionContext): SagaroRulesApi {
  const created = new SagaroController(context);
  controller = created;
  created.activate();
  return {
    start: () => created.manager.start(),
    request: (method, params) => created.manager.request(method, params),
    bridgeRequest: (method, params) => created.bridgeRequest(method, params),
    status: () => created.manager.snapshot().status,
    capabilities: () => created.manager.hostCapabilities(),
  };
}

/** Shuts the server down cleanly (shutdown, exit, then kill if it lingers). */
export async function deactivate(): Promise<void> {
  const current = controller;
  controller = undefined;
  await current?.dispose();
}
