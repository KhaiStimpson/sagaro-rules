import { describe, expect, it } from "vitest";
import type { RuleDraft } from "../protocol/types";
import { draftFromForm, EMPTY_FORM, formFromDraft, keptFields, validateForm } from "./ruleForm";

describe("rule form", () => {
  it("round-trips a full draft", () => {
    const draft: RuleDraft = {
      id: "SR0001",
      title: "Use IsBlank()",
      severity: "error",
      message: "Use $value$.IsBlank()",
      helpUrl: "https://example.com/SR0001",
      match: "string.IsNullOrWhiteSpace($value:string$)",
      replace: "$value$.IsBlank()",
      usings: ["Contoso.Orders.Extensions"],
      examples: { bad: "if (string.IsNullOrWhiteSpace(n)) return;", good: "if (n.IsBlank()) return;" },
      scope: { include: ["src/**"], exclude: ["**/Generated/**"], projects: ["Contoso.*"] },
    };
    expect(draftFromForm(formFromDraft(draft))).toEqual(draft);
  });

  it("leaves empty fields out and splits lists on lines and commas", () => {
    const draft = draftFromForm({ ...EMPTY_FORM, match: " x ", usings: "A\n\nB, C", exclude: "  " });
    expect(draft).toEqual({ severity: "warning", match: "x", usings: ["A", "B", "C"] });
  });

  it("hands require and forbid back unchanged", () => {
    const kept = keptFields({ forbid: { namespaces: ["Microsoft.EntityFrameworkCore"] }, match: "ignored" });
    expect(draftFromForm(EMPTY_FORM, kept).forbid).toEqual({ namespaces: ["Microsoft.EntityFrameworkCore"] });
    expect(validateForm(EMPTY_FORM, kept).match).toBeUndefined();
  });

  it("validates what it can without the server", () => {
    const problems = validateForm({ ...EMPTY_FORM, id: "R1", layer: "project", helpUrl: "wiki/x" });
    expect(Object.keys(problems).sort()).toEqual(["helpUrl", "id", "match", "projectPath"]);
  });
});
