import { describe, expect, it } from "vitest";
import type { ResolveEnvironment } from "./resolveServer";
import { findOnPath, resolveServer, serverCommand } from "./resolveServer";

function windows(files: string[], extra: Partial<ResolveEnvironment> = {}): ResolveEnvironment {
  const set = new Set(files.map((f) => f.toLowerCase()));
  return {
    platform: "win32",
    env: { PATH: "C:\\Tools;C:\\Users\\me\\.dotnet\\tools", PATHEXT: ".COM;.EXE;.CMD" },
    extensionPath: "C:\\ext",
    workspaceFolder: "C:\\repo",
    exists: (p) => set.has(p.toLowerCase()),
    ...extra,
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
  it("prefers the serverPath setting over the bundled server and PATH", () => {
    const result = resolveServer(
      "D:\\builds\\sagaro-rules.dll",
      windows([BUNDLED, TOOL, "D:\\builds\\sagaro-rules.dll"]),
    );
    expect(result).toEqual({
      ok: true,
      server: { kind: "dll", path: "D:\\builds\\sagaro-rules.dll", source: "setting" },
    });
  });

  it("treats a setting that isn't a .dll as an executable", () => {
    const result = resolveServer("D:\\builds\\sagaro-rules.exe", windows(["D:\\builds\\sagaro-rules.exe"]));
    expect(result).toMatchObject({ ok: true, server: { kind: "executable", source: "setting" } });
  });

  it("resolves a relative setting and the workspaceFolder variable against the first folder", () => {
    const file = "C:\\repo\\artifacts\\server\\sagaro-rules.dll";
    const variable = ["$", "{workspaceFolder}"].join("");
    expect(resolveServer("artifacts\\server\\sagaro-rules.dll", windows([file]))).toMatchObject({
      ok: true,
      server: { path: file },
    });
    expect(resolveServer(`${variable}\\artifacts\\server\\sagaro-rules.dll`, windows([file]))).toMatchObject({
      ok: true,
      server: { path: file },
    });
  });

  it("reports a setting that points nowhere instead of falling back", () => {
    const result = resolveServer("D:\\missing.dll", windows([BUNDLED, TOOL]));
    expect(result).toEqual({
      ok: false,
      message: "The sagaroRules.serverPath setting points to D:\\missing.dll, which doesn't exist.",
    });
  });

  it("uses the bundled server when there's no setting", () => {
    expect(resolveServer("", windows([BUNDLED, TOOL]))).toEqual({
      ok: true,
      server: { kind: "dll", path: BUNDLED, source: "bundled" },
    });
  });

  it("falls back to sagaro-rules on PATH (the dotnet tool)", () => {
    expect(resolveServer("", windows([TOOL]))).toEqual({
      ok: true,
      server: { kind: "executable", path: TOOL, source: "path" },
    });
    expect(resolveServer("", linux(["/home/me/.dotnet/tools/sagaro-rules"]))).toEqual({
      ok: true,
      server: { kind: "executable", path: "/home/me/.dotnet/tools/sagaro-rules", source: "path" },
    });
  });

  it("says what to do when there's no server anywhere", () => {
    const result = resolveServer("", windows([]));
    expect(result.ok).toBe(false);
    if (!result.ok) expect(result.message).toContain("sagaroRules.serverPath");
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
  it("runs a .dll through dotnet and an executable directly, both with serve", () => {
    expect(
      serverCommand(
        { kind: "dll", path: "/ext/server/sagaro-rules.dll", source: "bundled" },
        "/usr/bin/dotnet",
      ),
    ).toEqual({ command: "/usr/bin/dotnet", args: ["/ext/server/sagaro-rules.dll", "serve"] });
    expect(
      serverCommand({ kind: "executable", path: "/tools/sagaro-rules", source: "path" }, "dotnet"),
    ).toEqual({
      command: "/tools/sagaro-rules",
      args: ["serve"],
    });
  });
});
