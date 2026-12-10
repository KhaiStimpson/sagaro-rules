import type { Platform } from "../paths";
import { pathApi, samePath } from "../paths";

export type WorkspaceSearch = {
  platform: Platform;
  /** Workspace folder paths, first one first. */
  folders: readonly string[];
  /** The C# extension's `dotnet.defaultSolution` (absolute, or relative to the first folder). */
  defaultSolution: string | undefined;
  /** The solution the user picked last time in this workspace. */
  remembered: string | undefined;
  exists(path: string): boolean;
  /** Every .sln/.slnx under the folders (bin/obj/node_modules excluded). */
  findSolutions(): Promise<string[]>;
  /** Every .csproj under the folders (same exclusions). */
  findProjects(): Promise<string[]>;
  /** Asks the user to choose; undefined when they cancel. */
  pick(candidates: string[], reason: "solutions" | "projects"): Promise<string | undefined>;
};

export type WorkspaceChoice = {
  path: string;
  /** True when the user picked it (worth remembering). */
  picked: boolean;
};

function inAFolderRoot(file: string, search: WorkspaceSearch): boolean {
  const dir = pathApi(search.platform).dirname(file);
  return search.folders.some((folder) => samePath(dir, folder, search.platform));
}

function sorted(paths: string[]): string[] {
  return [...paths].sort((a, b) => a.length - b.length || a.localeCompare(b));
}

/**
 * The solution the server loads: `dotnet.defaultSolution` if set, else the solution picked last
 * time, else the one .sln/.slnx at a folder root, else the one anywhere below; with several, ask.
 * Without solutions, the same for .csproj files.
 */
export async function selectWorkspace(search: WorkspaceSearch): Promise<WorkspaceChoice | undefined> {
  const api = pathApi(search.platform);
  if (search.defaultSolution) {
    const first = search.folders[0];
    const full = api.isAbsolute(search.defaultSolution)
      ? search.defaultSolution
      : first
        ? api.resolve(first, search.defaultSolution)
        : undefined;
    if (full && search.exists(full)) return { path: full, picked: false };
  }

  if (search.remembered && search.exists(search.remembered))
    return { path: search.remembered, picked: false };

  const solutions = sorted(await search.findSolutions());
  const atRoot = solutions.filter((s) => inAFolderRoot(s, search));
  const solutionCandidates = atRoot.length > 0 ? atRoot : solutions;
  const [onlySolution] = solutionCandidates;
  if (solutionCandidates.length === 1 && onlySolution) return { path: onlySolution, picked: false };
  if (solutionCandidates.length > 1) {
    const choice = await search.pick(solutionCandidates, "solutions");
    return choice ? { path: choice, picked: true } : undefined;
  }

  const projects = sorted(await search.findProjects());
  const [onlyProject] = projects;
  if (projects.length === 1 && onlyProject) return { path: onlyProject, picked: false };
  if (projects.length > 1) {
    const choice = await search.pick(projects, "projects");
    return choice ? { path: choice, picked: true } : undefined;
  }
  return undefined;
}
