import { describe, expect, it } from "vitest";
import type { ProjectInfo } from "../protocol";
import {
  isRuleFile,
  parseRuleFile,
  projectsForRuleFile,
  ruleIdFromFileName,
  ruleLocation,
} from "./ruleFiles";

const PROJECTS: ProjectInfo[] = [
  { name: "Contoso.Orders", path: "C:\\repo\\src\\Contoso.Orders\\Contoso.Orders.csproj" },
  { name: "Contoso.Billing", path: "C:\\repo\\src\\Contoso.Billing\\Contoso.Billing.csproj" },
  { name: "Elsewhere", path: "D:\\other\\Elsewhere\\Elsewhere.csproj" },
];

describe("rule file paths", () => {
  it("recognises .sagaro/rules/*.yaml and *.yml on either separator", () => {
    expect(isRuleFile("C:\\repo\\.sagaro\\rules\\SR0001-x.yaml")).toBe(true);
    expect(isRuleFile("/repo/src/App/.sagaro/rules/SR0002.yml")).toBe(true);
    expect(isRuleFile("/repo/.sagaro/dismissed.yaml")).toBe(false);
    expect(isRuleFile("/repo/.sagaro/rules/nested/SR0003.yaml")).toBe(false);
  });

  it("reads the id from the file name", () => {
    expect(ruleIdFromFileName("C:\\repo\\.sagaro\\rules\\SR0004-no-datetime-now.yaml")).toBe("SR0004");
    expect(ruleIdFromFileName("/repo/.sagaro/rules/sr0012.yml")).toBe("SR0012");
    expect(ruleIdFromFileName("/repo/.sagaro/rules/my-rule.yaml")).toBeUndefined();
  });
});

describe("projectsForRuleFile", () => {
  it("touches only the project whose folder owns the .sagaro (project rule)", () => {
    expect(
      projectsForRuleFile("C:\\repo\\src\\Contoso.Orders\\.sagaro\\rules\\SR0003-x.yaml", PROJECTS, "win32"),
    ).toEqual(["C:\\repo\\src\\Contoso.Orders\\Contoso.Orders.csproj"]);
  });

  it("touches every project under the repo root for a repo rule", () => {
    expect(projectsForRuleFile("c:\\REPO\\.sagaro\\rules\\SR0002-x.yaml", PROJECTS, "win32")).toEqual([
      "C:\\repo\\src\\Contoso.Orders\\Contoso.Orders.csproj",
      "C:\\repo\\src\\Contoso.Billing\\Contoso.Billing.csproj",
    ]);
  });

  it("is case-sensitive on Linux", () => {
    const projects = [{ name: "A", path: "/repo/A/A.csproj" }];
    expect(projectsForRuleFile("/Repo/.sagaro/rules/SR0001.yaml", projects, "linux")).toEqual([]);
    expect(projectsForRuleFile("/repo/.sagaro/rules/SR0001.yaml", projects, "linux")).toEqual([
      "/repo/A/A.csproj",
    ]);
  });
});

describe("ruleLocation", () => {
  it("is a project rule next to a project file, else a repo rule", () => {
    expect(
      ruleLocation("C:\\repo\\src\\Contoso.Billing\\.sagaro\\rules\\SR0101.yaml", PROJECTS, "win32"),
    ).toEqual({
      layer: "project",
      projectPath: "C:\\repo\\src\\Contoso.Billing\\Contoso.Billing.csproj",
    });
    expect(ruleLocation("C:\\repo\\.sagaro\\rules\\SR0002.yaml", PROJECTS, "win32")).toEqual({
      layer: "repo",
      projectPath: null,
    });
  });
});

describe("parseRuleFile", () => {
  it("maps a replace rule onto the editor's draft", () => {
    const text = `id: SR0001
title: Use IsBlank() instead of string.IsNullOrWhiteSpace
severity: warning
message: "Use $value$.IsBlank() instead"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()"
usings:
  - Contoso.Orders.Extensions
examples:
  bad: |
    if (string.IsNullOrWhiteSpace(name)) return;
scope:
  include: src/**
  projects: [Contoso.*]
`;
    expect(parseRuleFile(text)).toEqual({
      ok: true,
      draft: {
        id: "SR0001",
        title: "Use IsBlank() instead of string.IsNullOrWhiteSpace",
        severity: "warning",
        message: "Use $value$.IsBlank() instead",
        match: "string.IsNullOrWhiteSpace($value:string$)",
        replace: "$value$.IsBlank()",
        usings: ["Contoso.Orders.Extensions"],
        examples: { bad: "if (string.IsNullOrWhiteSpace(name)) return;\n" },
        scope: { include: ["src/**"], projects: ["Contoso.*"] },
      },
    });
  });

  it("keeps require and forbid rules intact", () => {
    const parsed = parseRuleFile(
      "id: SR0010\nenabled: false\nrequire:\n  on: class\n  anyAttribute: Microsoft.AspNetCore.Authorization.AuthorizeAttribute\nforbid:\n  namespaces: [Microsoft.EntityFrameworkCore]\n",
    );
    expect(parsed).toEqual({
      ok: true,
      draft: {
        id: "SR0010",
        enabled: false,
        require: { on: "class", anyAttribute: ["Microsoft.AspNetCore.Authorization.AuthorizeAttribute"] },
        forbid: { namespaces: ["Microsoft.EntityFrameworkCore"] },
      },
    });
  });

  it("drops unknown severities and reports broken YAML plainly", () => {
    expect(parseRuleFile("id: SR0001\nseverity: loud\n")).toEqual({ ok: true, draft: { id: "SR0001" } });
    const broken = parseRuleFile("id: [unclosed");
    expect(broken.ok).toBe(false);
    if (!broken.ok) expect(broken.message).toMatch(/^The rule file isn't valid YAML/);
    expect(parseRuleFile("- just\n- a list\n")).toEqual({
      ok: false,
      message: "The rule file doesn't contain a rule (expected id, title, match…).",
    });
  });
});
