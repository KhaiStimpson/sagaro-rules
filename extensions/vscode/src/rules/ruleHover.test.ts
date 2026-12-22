import { describe, expect, it } from "vitest";
import type { RuleSummary } from "../protocol";
import {
  defaultStoreHome,
  parseStoreReference,
  type RuleOrigin,
  ruleHoverMarkdown,
  ruleOrigin,
} from "./ruleHover";

const HOME = "C:\\Users\\dev\\.sagaro";
const STORE_RULE = `${HOME}\\repos\\github.com\\owner\\repo\\rules\\SR4001-no-datetime-now.yaml`;
const REPO_RULE = "C:\\src\\shop\\.sagaro\\rules\\SR4001-no-datetime-now.yaml";
const MESSAGE =
  "Use IClock.Now instead of DateTime.Now (SR4001, user store: repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml)";

const links = {
  file: (path: string) => `file:///${path.replace(/\\/g, "/")}`,
  showRule: (id: string) => `command:sagaroRules.showRules?${encodeURIComponent(JSON.stringify([id]))}`,
};

function rule(overrides: Partial<RuleSummary>): RuleSummary {
  return {
    id: "SR4001",
    title: "Use IClock.Now",
    severity: "warning",
    path: STORE_RULE,
    layer: "userRepo",
    enabled: true,
    projects: ["Shop.Core"],
    overriddenBy: [],
    ...overrides,
  };
}

describe("parseStoreReference", () => {
  it.each([
    ["userRepo", "SR4001", "repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml"],
    ["global", "SR4002", "global/rules/SR4002-a.yaml"],
    ["userProject", "SR4003", "repos/local/0a1b/projects/Shop.Web/rules/SR4003-b.yaml"],
  ])("reads the store file and its layer from a %s rule's message", (layer, id, relativePath) => {
    const message = `Use IClock.Now instead of DateTime.Now (${id}, user store: ${relativePath})`;
    expect(parseStoreReference(message)).toEqual({ id, relativePath, layer });
  });

  it("ignores messages from repo rules", () => {
    expect(parseStoreReference("Use IsBlank() (SR0001)")).toBeUndefined();
    expect(parseStoreReference("Use IsBlank()")).toBeUndefined();
  });
});

describe("ruleOrigin", () => {
  const input = { id: "SR4001", message: MESSAGE, storeHome: HOME, platform: "win32" as const };

  it("takes the layer, file and status from listRules", () => {
    const origin = ruleOrigin({ ...input, rules: [rule({})] });
    expect(origin).toMatchObject({
      id: "SR4001",
      layer: "userRepo",
      path: STORE_RULE,
      title: "Use IClock.Now",
    });
    expect(origin?.status?.kind).toBe("runs");
  });

  it("falls back to the store path in the message before the server has listed the rules", () => {
    expect(ruleOrigin({ ...input, rules: undefined })).toEqual({
      id: "SR4001",
      layer: "userRepo",
      path: STORE_RULE,
    });
  });

  it("knows nothing about a repo rule the server hasn't listed", () => {
    expect(ruleOrigin({ ...input, id: "SR0002", message: "Don't (SR0002)", rules: [] })).toBeUndefined();
  });
});

describe("ruleHoverMarkdown", () => {
  it("shows the layer, a link to the store file and a link to the Rules view", () => {
    const markdown = ruleHoverMarkdown(
      {
        id: "SR4001",
        title: "Use IClock.Now",
        layer: "userRepo",
        path: STORE_RULE,
        status: { kind: "runs", text: "Runs" },
      },
      links,
    );
    expect(markdown).toContain("**Sagaro rule SR4001**: Use IClock\\.Now");
    expect(markdown).toContain("Layer: Store: this repo (your store, every project in this repo)");
    expect(markdown).toContain(
      "Rule file: [SR4001\\-no\\-datetime\\-now\\.yaml](file:///C:/Users/dev/.sagaro/repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml)",
    );
    expect(markdown).not.toContain("Status:");
    expect(markdown).toContain("[Show in the Rules view](command:sagaroRules.showRules?%5B%22SR4001%22%5D)");
  });

  it("names the rule pack of a pack rule", () => {
    const pack = rule({ id: "SR5001", layer: "pack", pack: "Contoso.Rules" });
    const origin = ruleOrigin({
      id: "SR5001",
      message: "",
      rules: [pack],
      storeHome: HOME,
      platform: "win32",
    });
    expect(ruleHoverMarkdown(origin as RuleOrigin, links)).toContain("Layer: Rule pack: Contoso\\.Rules (");
  });

  it("shows a layer it doesn't know by its name", () => {
    const markdown = ruleHoverMarkdown(
      { id: "SR4001", layer: "team" as RuleOrigin["layer"], path: STORE_RULE },
      links,
    );
    expect(markdown).toContain("Layer: team (team)");
  });

  it("says what shadows the rule, with a link to it", () => {
    const markdown = ruleHoverMarkdown(
      {
        id: "SR4001",
        layer: "global",
        path: STORE_RULE,
        status: { kind: "shadowed", text: "Shadowed by", by: REPO_RULE },
      },
      links,
    );
    expect(markdown).toContain("Layer: Store: global (your store, every repo)");
    expect(markdown).toContain(
      "Status: Shadowed by [SR4001\\-no\\-datetime\\-now\\.yaml](file:///C:/src/shop/.sagaro/rules/SR4001-no-datetime-now.yaml)",
    );
  });
});

describe("defaultStoreHome", () => {
  it("finds the store folder like the CLI does", () => {
    expect(defaultStoreHome({}, "C:\\Users\\dev", "win32")).toBe(HOME);
    expect(defaultStoreHome({ SAGARO_HOME: "D:\\store" }, "C:\\Users\\dev", "win32")).toBe("D:\\store");
    expect(defaultStoreHome({}, "/home/dev", "linux")).toBe("/home/dev/.sagaro");
  });
});
