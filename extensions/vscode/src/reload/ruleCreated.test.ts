import { describe, expect, it, vi } from "vitest";
import type { RuleCreatedDeps, RuleCreatedEvent } from "./ruleCreated";
import { afterDismissalFileCreated, afterRuleCreated, DIAGNOSTIC_WAIT_MS, RecentPaths } from "./ruleCreated";

function deps(overrides: Partial<RuleCreatedDeps> = {}): RuleCreatedDeps {
  return {
    platform: "win32",
    enabled: () => true,
    touch: vi.fn(async (paths: readonly string[]) => ({ touched: [...paths], failed: [] })),
    info: vi.fn(),
    log: vi.fn(),
    openDocuments: () => ["C:\\repo\\src\\OrderService.cs", "C:\\repo\\.sagaro\\rules\\SR0004-x.yaml"],
    waitForDiagnostic: vi.fn(async () => true),
    offerRestart: vi.fn(async () => true),
    restartCSharp: vi.fn(async () => {}),
    ...overrides,
  };
}

const EVENT: RuleCreatedEvent = {
  id: "SR0004",
  path: "C:\\repo\\.sagaro\\rules\\SR0004-x.yaml",
  projectsToReload: ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj", "C:\\repo\\C\\C.csproj"],
  matchPaths: ["c:\\repo\\src\\orderservice.cs", "C:\\repo\\src\\Closed.cs"],
  origin: "editor",
};

describe("afterRuleCreated", () => {
  it("touches the projects to reload and says so", async () => {
    const d = deps();
    expect(await afterRuleCreated(d, EVENT)).toBe("confirmed");
    expect(d.info).toHaveBeenCalledWith("Created SR0004. Reloading 3 projects so the new rule runs…");
    expect(d.touch).toHaveBeenCalledWith(EVENT.projectsToReload);
  });

  it("checks for diagnostics only in open files the preview matched", async () => {
    const d = deps();
    await afterRuleCreated(d, EVENT);
    expect(d.waitForDiagnostic).toHaveBeenCalledWith(
      "SR0004",
      ["c:\\repo\\src\\orderservice.cs"],
      DIAGNOSTIC_WAIT_MS,
    );
    expect(d.offerRestart).not.toHaveBeenCalled();
  });

  it("stops after touching when no matched file is open", async () => {
    const d = deps({ openDocuments: () => [] });
    expect(await afterRuleCreated(d, EVENT)).toBe("touched");
    expect(d.waitForDiagnostic).not.toHaveBeenCalled();
  });

  it("offers a C# language server restart when the rule doesn't show up", async () => {
    const d = deps({ waitForDiagnostic: vi.fn(async () => false) });
    expect(await afterRuleCreated(d, EVENT)).toBe("restarted");
    expect(d.offerRestart).toHaveBeenCalledWith(
      "SR0004 isn't showing up yet. Restarting the C# language server usually fixes that.",
    );
    expect(d.restartCSharp).toHaveBeenCalled();
  });

  it("leaves the C# server alone when the offer is declined", async () => {
    const d = deps({ waitForDiagnostic: vi.fn(async () => false), offerRestart: vi.fn(async () => false) });
    expect(await afterRuleCreated(d, EVENT)).toBe("restartDeclined");
    expect(d.restartCSharp).not.toHaveBeenCalled();
  });

  it("words the message for a rule file that just appeared (Ctrl+. action)", async () => {
    const d = deps();
    await afterRuleCreated(d, { ...EVENT, origin: "file", projectsToReload: ["C:\\repo\\A\\A.csproj"] });
    expect(d.info).toHaveBeenCalledWith("New rule SR0004. Reloading 1 project so it runs…");
  });

  it("does nothing when the setting is off or there's nothing to reload", async () => {
    const off = deps({ enabled: () => false });
    expect(await afterRuleCreated(off, EVENT)).toBe("disabled");
    expect(off.touch).not.toHaveBeenCalled();
    const none = deps();
    expect(await afterRuleCreated(none, { ...EVENT, projectsToReload: [] })).toBe("nothingToReload");
    expect(none.info).not.toHaveBeenCalled();
  });
});

describe("RecentPaths", () => {
  it("remembers paths for a while, case-insensitively on Windows", () => {
    let now = 0;
    const recent = new RecentPaths("win32", 1000, () => now);
    recent.add("C:\\repo\\.sagaro\\rules\\SR0004-x.yaml");
    expect(recent.has("c:\\REPO\\.sagaro\\rules\\SR0004-x.yaml")).toBe(true);
    now = 1001;
    expect(recent.has("C:\\repo\\.sagaro\\rules\\SR0004-x.yaml")).toBe(false);
  });
});

describe("afterDismissalFileCreated", () => {
  const PROJECTS = ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"];

  it("touches the projects so the analyzer sees the new dismissed.yaml", async () => {
    const d = deps();
    expect(await afterDismissalFileCreated(d, PROJECTS)).toBe("touched");
    expect(d.touch).toHaveBeenCalledWith(PROJECTS);
    expect(d.info).not.toHaveBeenCalled();
  });

  it("logs projects it couldn't touch", async () => {
    const d = deps({
      touch: vi.fn(async () => ({
        touched: [],
        failed: [{ path: "C:\\repo\\A\\A.csproj", message: "locked" }],
      })),
    });
    await afterDismissalFileCreated(d, PROJECTS);
    expect(d.log).toHaveBeenCalledWith(expect.stringContaining("C:\\repo\\A\\A.csproj"));
  });

  it("does nothing when reloading is off or there's nothing to reload", async () => {
    const off = deps({ enabled: () => false });
    expect(await afterDismissalFileCreated(off, PROJECTS)).toBe("disabled");
    expect(off.touch).not.toHaveBeenCalled();
    const none = deps();
    expect(await afterDismissalFileCreated(none, [])).toBe("nothingToReload");
    expect(none.touch).not.toHaveBeenCalled();
  });
});
