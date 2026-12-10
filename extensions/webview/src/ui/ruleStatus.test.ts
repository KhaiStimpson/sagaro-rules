import { describe, expect, it } from "vitest";
import type { RuleSummary } from "../protocol/types";
import { isNotRunning, isSagaroRuleId, ruleForId, ruleStatus, statusLine } from "./ruleStatus";

const RULE: RuleSummary = {
  id: "SR4001",
  title: "Use IClock.Now",
  severity: "warning",
  path: "C:/Users/dev/.sagaro/global/rules/SR4001-use-iclock.yaml",
  layer: "global",
  enabled: true,
  projects: ["Shop.Core"],
  overriddenBy: [],
};

describe("ruleStatus", () => {
  it("says a rule that applies to projects runs", () => {
    expect(statusLine(ruleStatus(RULE))).toBe("Runs");
    expect(isNotRunning(ruleStatus(RULE))).toBe(false);
  });

  it("names the repo rule that shadows a store rule", () => {
    const status = ruleStatus({
      ...RULE,
      projects: [],
      shadowedBy: "C:/src/shop/.sagaro/rules/SR0001-x.yaml",
    });
    expect(status).toMatchObject({ kind: "shadowed", by: "C:/src/shop/.sagaro/rules/SR0001-x.yaml" });
    expect(statusLine(status)).toBe("Shadowed by SR0001-x.yaml");
    expect(isNotRunning(status)).toBe(true);
  });

  it("names the higher layer that overrides a rule everywhere, or only in some projects", () => {
    const winner = "C:/src/shop/Shop.Core/.sagaro/rules/SR4001-y.yaml";
    expect(statusLine(ruleStatus({ ...RULE, projects: [], overriddenBy: [winner] }))).toBe(
      "Overridden by SR4001-y.yaml",
    );
    expect(statusLine(ruleStatus({ ...RULE, overriddenBy: [winner] }))).toBe(
      "Runs; overridden by SR4001-y.yaml in other projects",
    );
  });

  it("says when a rule is off or its scope reaches no project", () => {
    expect(ruleStatus({ ...RULE, enabled: false }).kind).toBe("off");
    expect(statusLine(ruleStatus({ ...RULE, projects: [] }))).toBe("Runs in no project (check its scope)");
  });
});

describe("isSagaroRuleId", () => {
  it("accepts SR0001 to SR4999 only", () => {
    expect(["SR0001", "SR4001", "sr4999"].every(isSagaroRuleId)).toBe(true);
    expect(["SR0000", "SR9000", "SR9999", "SR123", "CS0168", "", undefined].some(isSagaroRuleId)).toBe(false);
  });
});

describe("ruleForId", () => {
  it("prefers the file that runs over a shadowed one with the same id", () => {
    const shadowed = { ...RULE, projects: [], shadowedBy: "C:/src/shop/.sagaro/rules/SR4001-x.yaml" };
    const repo = { ...RULE, layer: "repo" as const, path: "C:/src/shop/.sagaro/rules/SR4001-x.yaml" };
    expect(ruleForId([shadowed, repo], "sr4001")).toBe(repo);
    expect(ruleForId([shadowed], "SR4001")).toBe(shadowed);
    expect(ruleForId([repo], "SR0002")).toBeUndefined();
  });
});
