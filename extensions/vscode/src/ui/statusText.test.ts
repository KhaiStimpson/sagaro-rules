import { describe, expect, it } from "vitest";
import { statusText } from "./statusText";

describe("statusText", () => {
  it("shows project progress while loading", () => {
    expect(
      statusText(
        {
          status: "loading",
          progress: { stage: "load", message: "Loading Ordering.API", done: 12, total: 32 },
        },
        undefined,
        true,
      ),
    ).toEqual({
      text: "$(sync~spin) Sagaro Rules: loading 12/32 projects…",
      tooltip: "Loading Ordering.API",
      error: false,
    });
    expect(statusText({ status: "loading" }, undefined, true).text).toBe(
      "$(sync~spin) Sagaro Rules: loading the solution…",
    );
  });

  it("shows the rule count when ready", () => {
    const loaded = {
      workspace: "C:\\r\\App.sln",
      projectCount: 3,
      documentCount: 40,
      loadMs: 900,
      diagnostics: [],
    };
    expect(
      statusText({ status: "ready", workspaceLoaded: loaded }, { rules: 3, problems: 0 }, true),
    ).toMatchObject({
      text: "$(check) Sagaro Rules: 3 rules",
      error: false,
    });
    expect(statusText({ status: "ready" }, { rules: 1, problems: 0 }, true).text).toBe(
      "$(check) Sagaro Rules: 1 rule",
    );
  });

  it("warns about partly loaded projects and broken rule files", () => {
    const loaded = {
      workspace: "C:\\r\\App.sln",
      projectCount: 3,
      documentCount: 40,
      loadMs: 900,
      diagnostics: [],
      projectsNotLoaded: ["Web"],
    };
    const text = statusText({ status: "ready", workspaceLoaded: loaded }, { rules: 2, problems: 1 }, true);
    expect(text.text).toBe("$(warning) Sagaro Rules: 2 rules");
    expect(text.tooltip).toContain("1 project didn't load fully: run dotnet build.");
    expect(text.tooltip).toContain("1 rule file with problems.");
  });

  it("flags a failed server and explains a not-yet-started one", () => {
    expect(statusText({ status: "failed", message: "Boom." }, undefined, true)).toEqual({
      text: "$(error) Sagaro Rules: stopped",
      tooltip: "Boom.\nClick to restart or see the log.",
      error: true,
    });
    expect(statusText({ status: "stopped" }, undefined, false).text).toBe("Sagaro Rules");
    expect(statusText({ status: "stopped" }, undefined, true).text).toBe("$(circle-slash) Sagaro Rules: off");
  });
});
