import { describe, expect, it } from "vitest";
import type { ResolvedServer, ResolveEnvironment } from "./resolveServer";
import { findOnPath, resolveServer, serverCommand } from "./resolveServer";

function windows(files: string[]): ResolveEnvironment {
  const set = new Set(files.map((f) => f.toLowerCase()));
  return {
    platform: "win32",
    env: { PATH: "C:\\Tools;C:\\Users\\me\\.dotnet\\tools", PATHEXT: ".COM;.EXE;.CMD" },
    extensionPath: "C:\\ext",
    workspaceFolder: "C:\\repo",
    exists: (p) => set.has(p.toLowerCase()),
  };
}

function linux(files: string[]): ResolveEnvironment {
  const set = new Set(files);
  return {
    platform: "linux",
    env: { PATH: "/usr/bin:/home/me/.dotnet/tools" },
    extensionPath: "/ext",
    workspaceFolder: "/repo",
    exists: (p) => set.has(p),
  };
}

const BUNDLED = "C:\\ext\\server\\sagaro-rules.dll";
const TOOL = "C:\\Users\\me\\.dotnet\\tools\\sagaro-rules.exe";

describe("resolveServer", () => {
  const CUSTOM_DLL = "D:\\builds\\sagaro-rules.dll";
  const CUSTOM_EXE = "D:\\builds\\sagaro-rules.exe";
  const REPO_DLL = "C:\\repo\\artifacts\\server\\sagaro-rules.dll";
  const LINUX_TOOL = "/home/me/.dotnet/tools/sagaro-rules";
  const WORKSPACE_FOLDER = ["$", "{workspaceFolder}"].join("");

  it.each<[string, string, string[], ResolvedServer["kind"], string]>([
    [
      "a .dll, before the bundled server and PATH",
      CUSTOM_DLL,
      [BUNDLED, TOOL, CUSTOM_DLL],
      "dll",
      CUSTOM_DLL,
    ],
    ["an executable", CUSTOM_EXE, [CUSTOM_EXE], "executable", CUSTOM_EXE],
    ["relative to the first folder", "artifacts\\server\\sagaro-rules.dll", [REPO_DLL], "dll", REPO_DLL],
    [
      "with a variable",
      `${WORKSPACE_FOLDER}\\artifacts\\server\\sagaro-rules.dll`,
      [REPO_DLL],
      "dll",
      REPO_DLL,
    ],
  ])("uses the serverPath setting: %s", (_case, setting, files, kind, path) => {
    expect(resolveServer(setting, windows(files))).toEqual({
      ok: true,
      server: { kind, path, source: "setting" },
    });
  });

  it.each<[string, ResolveEnvironment, ResolvedServer]>([
    ["the bundled server", windows([BUNDLED, TOOL]), { kind: "dll", path: BUNDLED, source: "bundled" }],
    ["the tool on a Windows PATH", windows([TOOL]), { kind: "executable", path: TOOL, source: "path" }],
    ["the tool on Linux", linux([LINUX_TOOL]), { kind: "executable", path: LINUX_TOOL, source: "path" }],
  ])("without a setting uses %s", (_case, environment, server) => {
    expect(resolveServer("", environment)).toEqual({ ok: true, server });
  });

  it("reports a setting that points nowhere instead of falling back", () => {
    const result = resolveServer("D:\\missing.dll", windows([BUNDLED, TOOL]));
    expect(result).toEqual({
      ok: false,
      message: "The sagaroRules.serverPath setting points to D:\\missing.dll, which doesn't exist.",
    });
  });

  it("says what to do when there's no server anywhere", () => {
    expect(resolveServer("", windows([]))).toEqual({
      ok: false,
      message: expect.stringContaining("sagaroRules.serverPath"),
    });
  });
});

describe("findOnPath", () => {
  it("honours PATHEXT order on Windows", () => {
    const env = windows(["C:\\Tools\\dotnet.cmd", "C:\\Tools\\dotnet.exe"]);
    expect(findOnPath("dotnet", env)).toBe("C:\\Tools\\dotnet.exe");
  });

  it("searches PATH entries in order and ignores empty ones", () => {
    const env = linux(["/home/me/.dotnet/tools/dotnet", "/usr/bin/dotnet"]);
    expect(findOnPath("dotnet", { ...env, env: { PATH: ":/usr/bin::/home/me/.dotnet/tools" } })).toBe(
      "/usr/bin/dotnet",
    );
  });

  it("returns undefined when nothing matches", () => {
    expect(findOnPath("dotnet", linux([]))).toBeUndefined();
  });
});

describe("serverCommand", () => {
  it("runs a .dll through dotnet, with serve", () => {
    const server: ResolvedServer = { kind: "dll", path: "/ext/server/sagaro-rules.dll", source: "bundled" };
    expect(serverCommand(server, "/usr/bin/dotnet")).toEqual({
      command: "/usr/bin/dotnet",
      args: ["/ext/server/sagaro-rules.dll", "serve"],
    });
  });

  it("runs an executable directly, with serve", () => {
    const server: ResolvedServer = { kind: "executable", path: "/tools/sagaro-rules", source: "path" };
    expect(serverCommand(server, "dotnet")).toEqual({ command: "/tools/sagaro-rules", args: ["serve"] });
  });
});
