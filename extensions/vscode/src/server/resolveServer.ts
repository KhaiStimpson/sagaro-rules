import type { Platform } from "../paths";
import { pathApi } from "../paths";

/** How to run the server: a framework-dependent `.dll` (through `dotnet`) or an executable. */
export type ResolvedServer = {
  kind: "dll" | "executable";
  path: string;
  /** Which rule found it, for the log. */
  source: "setting" | "bundled" | "path";
};

export type ResolveResult = { ok: true; server: ResolvedServer } | { ok: false; message: string };

export type ResolveEnvironment = {
  platform: Platform;
  /** The `PATH` (and on Windows `PATHEXT`) to search. */
  env: Record<string, string | undefined>;
  extensionPath: string;
  /** Where a relative `serverPath` is resolved from (the first workspace folder). */
  workspaceFolder: string | undefined;
  exists(path: string): boolean;
};

export const BUNDLED_SERVER = ["server", "sagaro-rules.dll"] as const;

/** Finds an executable on `PATH`, honouring `PATHEXT` on Windows. */
export function findOnPath(name: string, environment: ResolveEnvironment): string | undefined {
  const { platform, env } = environment;
  const api = pathApi(platform);
  const pathValue = env["PATH"] ?? env["Path"] ?? "";
  const dirs = pathValue.split(platform === "win32" ? ";" : ":").filter((d) => d.trim() !== "");
  const extensions =
    platform === "win32"
      ? (env["PATHEXT"] ?? ".COM;.EXE;.BAT;.CMD")
          .split(";")
          .filter((e) => e !== "")
          .map((e) => e.toLowerCase())
      : [""];
  for (const dir of dirs) {
    for (const ext of extensions) {
      const candidate = api.join(dir.replace(/^"|"$/g, ""), name + ext);
      if (environment.exists(candidate)) return candidate;
    }
  }
  return undefined;
}

function expandVariables(value: string, environment: ResolveEnvironment): string {
  return value
    .replace(/\$\{workspaceFolder\}/g, environment.workspaceFolder ?? "")
    .replace(/\$\{userHome\}/g, environment.env["USERPROFILE"] ?? environment.env["HOME"] ?? "")
    .replace(/^~(?=[\\/])/, environment.env["HOME"] ?? environment.env["USERPROFILE"] ?? "~");
}

/**
 * Resolution order (docs/design.md, "How the extensions reach Roslyn"): the `sagaroRules.serverPath` setting, then the
 * server bundled in the extension (`server/sagaro-rules.dll`), then `sagaro-rules` on `PATH`
 * (the dotnet tool). A setting that points nowhere is an error, not a silent fallback.
 */
export function resolveServer(serverPath: string, environment: ResolveEnvironment): ResolveResult {
  const api = pathApi(environment.platform);
  if (serverPath !== "") {
    const expanded = expandVariables(serverPath, environment);
    const full = api.isAbsolute(expanded)
      ? expanded
      : api.resolve(environment.workspaceFolder ?? environment.extensionPath, expanded);
    if (!environment.exists(full)) {
      return {
        ok: false,
        message: `The sagaroRules.serverPath setting points to ${full}, which doesn't exist.`,
      };
    }
    const kind = full.toLowerCase().endsWith(".dll") ? "dll" : "executable";
    return { ok: true, server: { kind, path: full, source: "setting" } };
  }

  const bundled = api.join(environment.extensionPath, ...BUNDLED_SERVER);
  if (environment.exists(bundled))
    return { ok: true, server: { kind: "dll", path: bundled, source: "bundled" } };

  const onPath = findOnPath("sagaro-rules", environment);
  if (onPath) return { ok: true, server: { kind: "executable", path: onPath, source: "path" } };

  return {
    ok: false,
    message:
      "Couldn't find the Sagaro Rules server. Reinstall the extension, install the tool " +
      "(dotnet tool install -g sagaro-rules), or set sagaroRules.serverPath.",
  };
}

/** The command line for a resolved server. `dotnet` is only needed for a `.dll`. */
export function serverCommand(
  server: ResolvedServer,
  dotnetPath: string,
): { command: string; args: string[] } {
  return server.kind === "dll"
    ? { command: dotnetPath, args: [server.path, "serve"] }
    : { command: server.path, args: ["serve"] };
}
