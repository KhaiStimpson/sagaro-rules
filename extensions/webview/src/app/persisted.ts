import type { ViewState } from "../bridge/messages";
import type { RuleForm } from "../editor/ruleForm";
import { EMPTY_FORM, isSeverity } from "../editor/ruleForm";
import { isRuleLayer } from "../protocol/types";

/** What the UI saves with `setState` so a reloaded webview comes back as it was. */
export type PersistedState = {
  view: ViewState;
  form?: RuleForm;
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function parseView(value: unknown): ViewState | undefined {
  if (!isRecord(value)) return undefined;
  if (value["view"] === "discovery") return { view: "discovery" };
  if (value["view"] === "rules") return { view: "rules" };
  if (value["view"] === "ruleEditor") {
    const mode = value["mode"] === "edit" ? "edit" : "create";
    const rulePath = value["rulePath"];
    return typeof rulePath === "string"
      ? { view: "ruleEditor", mode, rulePath }
      : { view: "ruleEditor", mode };
  }
  return undefined;
}

function parseForm(value: unknown): RuleForm | undefined {
  if (!isRecord(value)) return undefined;
  const text = (key: keyof RuleForm): string => {
    const v = value[key];
    return typeof v === "string" ? v : EMPTY_FORM[key];
  };
  const severity = text("severity");
  const layer = text("layer");
  return {
    id: text("id"),
    title: text("title"),
    severity: isSeverity(severity) ? severity : EMPTY_FORM.severity,
    message: text("message"),
    match: text("match"),
    replace: text("replace"),
    usings: text("usings"),
    include: text("include"),
    exclude: text("exclude"),
    projects: text("projects"),
    helpUrl: text("helpUrl"),
    bad: text("bad"),
    good: text("good"),
    layer: isRuleLayer(layer) ? layer : "repo",
    projectPath: text("projectPath"),
  };
}

/** Validates state read back from the host; anything malformed is ignored. */
export function parsePersisted(value: unknown): PersistedState | undefined {
  if (!isRecord(value)) return undefined;
  const view = parseView(value["view"]);
  if (!view) return undefined;
  const form = parseForm(value["form"]);
  return form ? { view, form } : { view };
}
