import { describe, expect, it, vi } from "vitest";
import type { DotnetDeps } from "./findDotnet";
import { findDotnet, runtimeMajors } from "./findDotnet";

const RUNTIMES_8_AND_10 = `Microsoft.AspNetCore.App 8.0.11 [C:\\Program Files\\dotnet\\shared\\Microsoft.AspNetCore.App]
Microsoft.NETCore.App 8.0.11 [C:\\Program Files\\dotnet\\shared\\Microsoft.NETCore.App]
Microsoft.NETCore.App 10.0.0 [C:\\Program Files\\dotnet\\shared\\Microsoft.NETCore.App]
Microsoft.WindowsDesktop.App 10.0.0 [C:\\Program Files\\dotnet\\shared\\Microsoft.WindowsDesktop.App]`;

function deps(overrides: Partial<DotnetDeps>): DotnetDeps {
  return {
    findOnPath: () => "C:\\Program Files\\dotnet\\dotnet.exe",
    listRuntimes: async () => RUNTIMES_8_AND_10,
    acquire: vi.fn(async () => undefined),
    log: () => {},
    ...overrides,
  };
}

describe("runtimeMajors", () => {
  it("reads only Microsoft.NETCore.App majors", () => {
    expect(runtimeMajors(RUNTIMES_8_AND_10)).toEqual([8, 10]);
    expect(runtimeMajors("")).toEqual([]);
  });
});

describe("findDotnet", () => {
  it("uses dotnet on PATH when it has a .NET 10 runtime", async () => {
    const d = deps({});
    expect(await findDotnet(d)).toEqual({ ok: true, path: "C:\\Program Files\\dotnet\\dotnet.exe" });
    expect(d.acquire).not.toHaveBeenCalled();
  });

  it("accepts a newer runtime", async () => {
    const d = deps({ listRuntimes: async () => "Microsoft.NETCore.App 11.0.1 [x]" });
    expect(await findDotnet(d)).toMatchObject({ ok: true });
  });

  it("asks the .NET Install Tool when PATH only has older runtimes", async () => {
    const acquire = vi.fn(async () => "C:\\acquired\\dotnet.exe");
    const result = await findDotnet(
      deps({ listRuntimes: async () => "Microsoft.NETCore.App 8.0.11 [x]", acquire }),
    );
    expect(acquire).toHaveBeenCalledWith(10);
    expect(result).toEqual({ ok: true, path: "C:\\acquired\\dotnet.exe" });
  });

  it("asks the .NET Install Tool when dotnet isn't on PATH", async () => {
    const acquire = vi.fn(async () => "/home/me/.dotnet/dotnet");
    expect(await findDotnet(deps({ findOnPath: () => undefined, acquire }))).toEqual({
      ok: true,
      path: "/home/me/.dotnet/dotnet",
    });
  });

  it("explains what to install when nothing works", async () => {
    const result = await findDotnet(deps({ findOnPath: () => undefined }));
    expect(result).toEqual({
      ok: false,
      message: "Sagaro Rules needs the .NET 10 SDK. Install it from https://dot.net and restart VS Code.",
    });
  });
});
