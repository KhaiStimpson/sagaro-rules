import * as vscode from "vscode";
import { errorMessage } from "../errorMessage";
import type { Platform } from "../paths";
import { EXCLUDE_GLOB, pathApi } from "../paths";
import type { ListProjectsResult, ProjectInfo } from "../protocol";
import type { ServerManager } from "../server/serverManager";

/** The workspace's projects: from the server when it offers `listProjects`, else the .csproj files. */
export class ProjectCache {
  private cached: Promise<ProjectInfo[]> | undefined;

  constructor(
    private readonly manager: ServerManager,
    private readonly platform: Platform,
    private readonly log: (message: string) => void,
  ) {}

  list(): Promise<ProjectInfo[]> {
    if (!this.cached) {
      this.cached = this.load().catch((error: unknown) => {
        this.cached = undefined;
        this.log(`Couldn't list projects: ${errorMessage(error)}`);
        return [];
      });
    }
    return this.cached;
  }

  clear(): void {
    this.cached = undefined;
  }

  private async load(): Promise<ProjectInfo[]> {
    if (this.manager.supports("listProjects") && this.manager.snapshot().status === "ready") {
      const result = (await this.manager.request("listProjects", {})) as ListProjectsResult;
      return result.projects;
    }
    const api = pathApi(this.platform);
    const files = await vscode.workspace.findFiles("**/*.csproj", EXCLUDE_GLOB);
    const projects = files.map((u) => ({ name: api.basename(u.fsPath, ".csproj"), path: u.fsPath }));
    // Not from the server, so don't keep it past the next load.
    if (this.manager.snapshot().status !== "ready") this.cached = undefined;
    return projects.sort((a, b) => a.name.localeCompare(b.name));
  }
}
