import { execFile } from "node:child_process";
import { existsSync } from "node:fs";
import * as vscode from "vscode";
import type { DotnetResult } from "./findDotnet";
import { findDotnet } from "./findDotnet";
import type { ResolveEnvironment } from "./resolveServer";
import { findOnPath } from "./resolveServer";

export const DOTNET_RUNTIME_EXTENSION = "ms-dotnettools.vscode-dotnet-runtime";

export function resolveEnvironment(extensionPath: string): ResolveEnvironment {
  return {
    platform: process.platform,
    env: process.env,
    extensionPath,
    workspaceFolder: vscode.workspace.workspaceFolders?.[0]?.uri.fsPath,
    exists: (path) => existsSync(path),
  };
}

function listRuntimes(dotnetPath: string): Promise<string | undefined> {
  return new Promise((resolve) => {
    execFile(dotnetPath, ["--list-runtimes"], { timeout: 15_000, windowsHide: true }, (error, stdout) =>
      resolve(error ? undefined : stdout),
    );
  });
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

/** `dotnet` on PATH with a .NET 10 runtime, else one from the .NET Install Tool (`dotnet.acquire`). */
export function locateDotnet(
  extensionId: string,
  extensionPath: string,
  log: (m: string) => void,
): Promise<DotnetResult> {
  const environment = resolveEnvironment(extensionPath);
  return findDotnet({
    findOnPath: () => findOnPath("dotnet", environment),
    listRuntimes,
    log,
    async acquire(major) {
      if (!vscode.extensions.getExtension(DOTNET_RUNTIME_EXTENSION)) {
        log(
          `The .NET Install Tool (${DOTNET_RUNTIME_EXTENSION}) isn't installed, so .NET can't be acquired.`,
        );
        return undefined;
      }
      try {
        const result: unknown = await vscode.commands.executeCommand("dotnet.acquire", {
          version: `${major}.0`,
          requestingExtensionId: extensionId,
        });
        return isRecord(result) && typeof result["dotnetPath"] === "string"
          ? result["dotnetPath"]
          : undefined;
      } catch (error) {
        log(`dotnet.acquire failed: ${error instanceof Error ? error.message : String(error)}`);
        return undefined;
      }
    },
  });
}
