import { afterEach, describe, expect, it } from "vitest";
import { DEFAULT_SETTINGS, parseSettings, readDefaultSolution, readSettings } from "./settings";
import { settings } from "./test/vscode";

afterEach(() => {
  for (const key of Object.keys(settings)) delete settings[key];
});

describe("settings", () => {
  it("defaults when nothing is set", () => {
    expect(readSettings()).toEqual(DEFAULT_SETTINGS);
    expect(DEFAULT_SETTINGS).toEqual({
      serverPath: "",
      trace: "off",
      previewMaxResults: 200,
      reloadProjectsAfterCreate: true,
    });
  });

  it("reads the sagaroRules section", () => {
    settings["sagaroRules"] = {
      serverPath: "  C:\\builds\\sagaro-rules.dll ",
      trace: "verbose",
      "preview.maxResults": 50,
      reloadProjectsAfterCreate: false,
    };
    expect(readSettings()).toEqual({
      serverPath: "C:\\builds\\sagaro-rules.dll",
      trace: "verbose",
      previewMaxResults: 50,
      reloadProjectsAfterCreate: false,
    });
  });

  it("falls back to the default for malformed values", () => {
    const values: Record<string, unknown> = {
      serverPath: 3,
      trace: "loud",
      "preview.maxResults": 0,
      reloadProjectsAfterCreate: "yes",
    };
    expect(parseSettings((key) => values[key])).toEqual(DEFAULT_SETTINGS);
    expect(parseSettings((key) => (key === "preview.maxResults" ? 2.5 : undefined)).previewMaxResults).toBe(
      200,
    );
    expect(parseSettings((key) => (key === "preview.maxResults" ? 99999 : undefined)).previewMaxResults).toBe(
      5000,
    );
  });

  it("reads dotnet.defaultSolution unless it's empty or disabled", () => {
    expect(readDefaultSolution()).toBeUndefined();
    settings["dotnet"] = { defaultSolution: "disable" };
    expect(readDefaultSolution()).toBeUndefined();
    settings["dotnet"] = { defaultSolution: " src/App.sln " };
    expect(readDefaultSolution()).toBe("src/App.sln");
  });
});
