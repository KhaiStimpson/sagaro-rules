import * as vscode from "vscode";

export type TraceLevel = "off" | "messages" | "verbose";

export type Settings = {
  /** `sagaroRules.serverPath`, trimmed; empty means "bundled, then PATH". */
  serverPath: string;
  trace: TraceLevel;
  previewMaxResults: number;
  reloadProjectsAfterCreate: boolean;
};

export const DEFAULT_SETTINGS: Settings = {
  serverPath: "",
  trace: "off",
  previewMaxResults: 200,
  reloadProjectsAfterCreate: true,
};

const TRACE_LEVELS: readonly TraceLevel[] = ["off", "messages", "verbose"];

/** Reads settings through `get`, falling back to the default for anything missing or malformed. */
export function parseSettings(get: (key: string) => unknown): Settings {
  const serverPath = get("serverPath");
  const trace = get("trace");
  const maxResults = get("preview.maxResults");
  const reload = get("reloadProjectsAfterCreate");
  return {
    serverPath: typeof serverPath === "string" ? serverPath.trim() : DEFAULT_SETTINGS.serverPath,
    trace: TRACE_LEVELS.find((t) => t === trace) ?? DEFAULT_SETTINGS.trace,
    previewMaxResults:
      typeof maxResults === "number" && Number.isInteger(maxResults) && maxResults >= 1
        ? Math.min(maxResults, 5000)
        : DEFAULT_SETTINGS.previewMaxResults,
    reloadProjectsAfterCreate:
      typeof reload === "boolean" ? reload : DEFAULT_SETTINGS.reloadProjectsAfterCreate,
  };
}

/** The current `sagaroRules.*` settings. */
export function readSettings(): Settings {
  const config = vscode.workspace.getConfiguration("sagaroRules");
  return parseSettings((key) => config.get<unknown>(key));
}

/** The C# extension's `dotnet.defaultSolution`, unless unset or "disable". */
export function readDefaultSolution(): string | undefined {
  const value = vscode.workspace.getConfiguration("dotnet").get<unknown>("defaultSolution");
  return typeof value === "string" && value.trim() !== "" && value !== "disable" ? value.trim() : undefined;
}
