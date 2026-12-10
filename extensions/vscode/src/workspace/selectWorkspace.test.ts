import { describe, expect, it, vi } from "vitest";
import type { WorkspaceSearch } from "./selectWorkspace";
import { selectWorkspace } from "./selectWorkspace";

function search(overrides: Partial<WorkspaceSearch> & { files?: string[] }): WorkspaceSearch {
  const files = overrides.files ?? [];
  return {
    platform: "win32",
    folders: ["C:\\repo"],
    defaultSolution: undefined,
    remembered: undefined,
    exists: (p) => files.some((f) => f.toLowerCase() === p.toLowerCase()),
    findSolutions: async () => files.filter((f) => /\.slnx?$/.test(f)),
    findProjects: async () => files.filter((f) => f.endsWith(".csproj")),
    pick: vi.fn(async (candidates: string[]) => candidates[1]),
    ...overrides,
  };
}

describe("selectWorkspace", () => {
  it("uses dotnet.defaultSolution, relative to the first folder", async () => {
    const s = search({
      defaultSolution: "src\\App.sln",
      files: ["C:\\repo\\Root.sln", "C:\\repo\\src\\App.sln"],
    });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\src\\App.sln", picked: false });
    expect(s.pick).not.toHaveBeenCalled();
  });

  it("ignores a defaultSolution that doesn't exist", async () => {
    const s = search({ defaultSolution: "C:\\gone.sln", files: ["C:\\repo\\Root.sln"] });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\Root.sln", picked: false });
  });

  it("uses the solution picked last time", async () => {
    const s = search({
      remembered: "C:\\repo\\B.sln",
      files: ["C:\\repo\\A.sln", "C:\\repo\\B.sln"],
    });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\B.sln", picked: false });
  });

  it("prefers the single solution at a folder root over deeper ones", async () => {
    const s = search({ files: ["C:\\repo\\samples\\Other.slnx", "C:\\repo\\App.slnx"] });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\App.slnx", picked: false });
  });

  it("takes the only solution anywhere when none is at the root", async () => {
    const s = search({ files: ["C:\\repo\\samples\\Other.slnx", "C:\\repo\\samples\\A\\A.csproj"] });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\samples\\Other.slnx", picked: false });
  });

  it("asks when there are several solutions, and marks the answer as picked", async () => {
    const s = search({ files: ["C:\\repo\\A.sln", "C:\\repo\\B.sln"] });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\B.sln", picked: true });
    expect(s.pick).toHaveBeenCalledWith(["C:\\repo\\A.sln", "C:\\repo\\B.sln"], "solutions");
  });

  it("falls back to projects when there's no solution", async () => {
    expect(await selectWorkspace(search({ files: ["C:\\repo\\App\\App.csproj"] }))).toEqual({
      path: "C:\\repo\\App\\App.csproj",
      picked: false,
    });
    const s = search({ files: ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"] });
    expect(await selectWorkspace(s)).toEqual({ path: "C:\\repo\\B\\B.csproj", picked: true });
    expect(s.pick).toHaveBeenCalledWith(expect.any(Array), "projects");
  });

  it("returns undefined when the user cancels or there's nothing to load", async () => {
    const cancelled = search({ files: ["C:\\repo\\A.sln", "C:\\repo\\B.sln"], pick: async () => undefined });
    expect(await selectWorkspace(cancelled)).toBeUndefined();
    expect(await selectWorkspace(search({ files: [] }))).toBeUndefined();
  });
});
