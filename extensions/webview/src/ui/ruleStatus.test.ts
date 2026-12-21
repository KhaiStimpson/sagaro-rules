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

  const WINNER = "C:/src/shop/Shop.Core/.sagaro/rules/SR4001-y.yaml";

  it.each<[string, Partial<RuleSummary>]>([
    ["Overridden by SR4001-y.yaml", { projects: [], overriddenBy: [WINNER] }],
    ["Runs; overridden by SR4001-y.yaml in other projects", { overriddenBy: [WINNER] }],
    ["Runs in no project (check its scope)", { projects: [] }],
  ])("says '%s'", (line, overrides) => {
    expect(statusLine(ruleStatus({ ...RULE, ...overrides }))).toBe(line);
  });

  it("says when a rule is off", () => {
    expect(ruleStatus({ ...RULE, enabled: false }).kind).toBe("off");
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
