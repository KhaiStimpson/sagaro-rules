import { describe, expect, it } from "vitest";
import type { RuleSummary } from "../protocol/types";
import type { RuleStatus } from "./ruleStatus";
import { isNotRunning, isSagaroRuleId, ruleForId, ruleStatus } from "./ruleStatus";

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
    expect(ruleStatus(RULE)).toEqual({ kind: "runs", text: "Runs" });
    expect(isNotRunning(ruleStatus(RULE))).toBe(false);
  });

  it("names the repo rule that shadows a store rule", () => {
    const status = ruleStatus({
      ...RULE,
      projects: [],
      shadowedBy: "C:/src/shop/.sagaro/rules/SR0001-x.yaml",
    });
    expect(status).toEqual({
      kind: "shadowed",
      text: "Shadowed by",
      by: "C:/src/shop/.sagaro/rules/SR0001-x.yaml",
    });
    expect(isNotRunning(status)).toBe(true);
  });

  const WINNER = "C:/src/shop/Shop.Core/.sagaro/rules/SR4001-y.yaml";

  it.each<[RuleStatus, Partial<RuleSummary>]>([
    [
      { kind: "overridden", text: "Overridden by", by: WINNER },
      { projects: [], overriddenBy: [WINNER] },
    ],
    [
      { kind: "partly", text: "Runs; overridden by", by: WINNER, after: " in other projects" },
      { overriddenBy: [WINNER] },
    ],
    [
      { kind: "switch", text: "Switches on", by: WINNER },
      { projects: [], turnsOn: WINNER },
    ],
    [{ kind: "nowhere", text: "Runs in no project (check its scope)" }, { projects: [] }],
  ])("says '$text'", (status, overrides) => {
    expect(ruleStatus({ ...RULE, ...overrides })).toEqual(status);
  });

  it("says when a rule is off", () => {
    expect(ruleStatus({ ...RULE, enabled: false }).kind).toBe("off");
  });
});

describe("isSagaroRuleId", () => {
  it("accepts SR0001 to SR8999 only", () => {
    expect(["SR0001", "SR4001", "SR5000", "sr8999"].every(isSagaroRuleId)).toBe(true);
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
