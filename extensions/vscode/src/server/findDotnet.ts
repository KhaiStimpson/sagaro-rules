/** The .NET runtime major version the bundled server targets (net10.0). */
export const REQUIRED_RUNTIME_MAJOR = 10;

/** Majors of `Microsoft.NETCore.App` in `dotnet --list-runtimes` output. */
export function runtimeMajors(listRuntimesOutput: string): number[] {
  const majors = new Set<number>();
  for (const line of listRuntimesOutput.split(/\r?\n/)) {
    const match = /^Microsoft\.NETCore\.App (\d+)\.\d+\.\d+/.exec(line.trim());
    if (match?.[1]) majors.add(Number(match[1]));
  }
  return [...majors].sort((a, b) => a - b);
}

export type DotnetDeps = {
  /** `dotnet` on PATH, if any. */
  findOnPath(): string | undefined;
  /** Runs `<dotnet> --list-runtimes`; undefined when it can't run. */
  listRuntimes(dotnetPath: string): Promise<string | undefined>;
  /**
   * Asks the .NET Install Tool (`ms-dotnettools.vscode-dotnet-runtime`, command `dotnet.acquire`)
   * for a runtime. Undefined when that extension isn't installed or the install failed.
   */
  acquire(major: number): Promise<string | undefined>;
  log(message: string): void;
};

export type DotnetResult = { ok: true; path: string } | { ok: false; message: string };

/**
 * Finds a `dotnet` that can run the server: the one on PATH when it has a .NET 10 (or newer)
 * runtime, else one the .NET Install Tool acquires.
 */
export async function findDotnet(deps: DotnetDeps): Promise<DotnetResult> {
  const onPath = deps.findOnPath();
  if (onPath) {
    const output = await deps.listRuntimes(onPath);
    const majors = output === undefined ? [] : runtimeMajors(output);
    if (majors.some((m) => m >= REQUIRED_RUNTIME_MAJOR)) return { ok: true, path: onPath };
    deps.log(
      `${onPath} has no .NET ${REQUIRED_RUNTIME_MAJOR} runtime (found: ${majors.join(", ") || "none"}); asking the .NET Install Tool.`,
    );
  } else {
    deps.log("dotnet isn't on PATH; asking the .NET Install Tool.");
  }

  const acquired = await deps.acquire(REQUIRED_RUNTIME_MAJOR);
  if (acquired) return { ok: true, path: acquired };

  return {
    ok: false,
    message: `Sagaro Rules needs the .NET ${REQUIRED_RUNTIME_MAJOR} SDK. Install it from https://dot.net and restart VS Code.`,
  };
}
