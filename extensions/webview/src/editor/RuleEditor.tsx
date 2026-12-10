import type { JSX } from "preact";
import { useEffect, useId, useRef, useState } from "preact/hooks";
import { useHost } from "../app/hostContext";
import { RpcError } from "../bridge/client";
import type { RuleEditorView } from "../bridge/messages";
import type { CreateRuleResult, RuleDraft } from "../protocol/types";
import { SEVERITIES } from "../protocol/types";
import { describeError } from "../ui/describeError";
import { ErrorCallout } from "../ui/ErrorCallout";
import { describedBy, FormField } from "../ui/FormField";
import { splitPath } from "../ui/paths";
import { InferencePanel } from "./InferencePanel";
import { LivePreview } from "./LivePreview";
import type { RuleForm } from "./ruleForm";
import {
  draftFromForm,
  formFromDraft,
  isSeverity,
  isStructuralRule,
  keptFields,
  validateForm,
} from "./ruleForm";
import { StructuralRuleNote } from "./StructuralRuleNote";

export type RuleEditorProps = {
  view: RuleEditorView;
  /** A form saved earlier (webview reload); wins over the view's draft. */
  savedForm?: RuleForm;
  onFormChange?: (form: RuleForm) => void;
  /** Shown as "Back to suggestions" when the editor was opened from discovery. */
  onBack?: () => void;
};

type Problems = Partial<Record<keyof RuleForm, string>>;

type SaveState =
  | { status: "editing" }
  | { status: "saving" }
  | { status: "saved"; result: CreateRuleResult; created: boolean }
  | { status: "failed"; message: string };

/** Fields in the order they appear, for focusing the first problem. */
const FIELD_ORDER: readonly (keyof RuleForm)[] = [
  "match",
  "replace",
  "id",
  "title",
  "projectPath",
  "message",
  "usings",
  "helpUrl",
];

const SEVERITY_LABELS: Record<string, string> = {
  error: "Error",
  warning: "Warning",
  info: "Info",
  hidden: "Hidden",
};

/** Field problems a server error carries in `data.errors`, keyed by draft field. */
function serverProblems(error: unknown): Problems {
  if (!(error instanceof RpcError)) return {};
  const data = error.data;
  if (typeof data !== "object" || data === null || !("errors" in data) || !Array.isArray(data.errors))
    return {};
  const problems: Problems = {};
  const items: unknown[] = data.errors;
  for (const item of items) {
    if (typeof item !== "object" || item === null) continue;
    if (!("message" in item) || !("field" in item)) continue;
    const { message, field } = item;
    if (typeof message !== "string" || typeof field !== "string") continue;
    const key = SERVER_FIELDS.find((k) => k === field);
    if (key) problems[key] = message;
  }
  return problems;
}

/** Draft fields the server may report problems against that map 1:1 to form fields. */
const SERVER_FIELDS: readonly (keyof RuleForm & keyof RuleDraft)[] = [
  "id",
  "title",
  "message",
  "match",
  "replace",
  "usings",
  "helpUrl",
];

/** Which of the generated text fields the user has typed in. */
type EditedText = { title: boolean; message: boolean };

/** After a webview reload, a saved field that differs from the view's draft was typed by the user. */
function editedText(savedForm: RuleForm | undefined, draft: RuleDraft | undefined): EditedText {
  if (!savedForm) return { title: false, message: false };
  return {
    title: savedForm.title !== (draft?.title ?? ""),
    message: savedForm.message !== (draft?.message ?? ""),
  };
}

/** The user's own text wins; generated (or empty) text gives way to the inferred draft's. */
function inferredText(current: string, edited: boolean, inferred: string | undefined): string {
  if (edited && current.trim()) return current;
  return inferred ?? current;
}

/** Create or edit a rule, with a live preview under the pattern and inference from an example. */
export function RuleEditor({ view, savedForm, onFormChange, onBack }: RuleEditorProps) {
  const { client, projects, workspaceRoot } = useHost();
  const id = useId();
  // Once created, the rule exists: the editor carries on as an edit of it.
  const [createdPath, setCreatedPath] = useState<string | undefined>(undefined);
  const editing = view.mode === "edit" || createdPath !== undefined;
  const rulePath = view.rulePath ?? createdPath;
  const [form, setForm] = useState<RuleForm>(
    () =>
      savedForm ??
      formFromDraft(
        view.draft,
        view.layer ?? "repo",
        view.projectPath ?? (view.layer === "project" ? (projects[0]?.path ?? null) : null),
      ),
  );
  // Title and message the user typed themselves survive "Use this rule"; generated ones are replaced.
  const [edited, setEdited] = useState<EditedText>(() => editedText(savedForm, view.draft));
  const [problems, setProblems] = useState<Problems>({});
  const [save, setSave] = useState<SaveState>({ status: "editing" });
  const formRef = useRef<HTMLFormElement>(null);

  useEffect(() => {
    onFormChange?.(form);
  }, [form, onFormChange]);

  const set =
    <K extends keyof RuleForm>(key: K) =>
    (value: RuleForm[K]) => {
      setForm((f) => ({ ...f, [key]: value }));
      if (problems[key]) setProblems((p) => ({ ...p, [key]: undefined }));
      if (save.status === "saved" || save.status === "failed") setSave({ status: "editing" });
    };
  const onText =
    (key: keyof RuleForm) => (e: JSX.TargetedEvent<HTMLInputElement | HTMLTextAreaElement, Event>) => {
      if ((key === "title" || key === "message") && !edited[key]) setEdited((d) => ({ ...d, [key]: true }));
      set(key)(e.currentTarget.value);
    };

  const useInferred = (draft: RuleDraft) => {
    setForm((f) => ({
      ...f,
      match: draft.match ?? f.match,
      replace: draft.replace ?? "",
      usings: draft.usings?.length ? draft.usings.join("\n") : f.usings,
      title: inferredText(f.title, edited.title, draft.title),
      message: inferredText(f.message, edited.message, draft.message),
    }));
    setProblems((p) => ({ ...p, match: undefined }));
  };

  const kept = keptFields(view.draft);
  const structural = isStructuralRule(kept);
  const project = projects.find((p) => p.path === form.projectPath);
  const previewProjects = form.layer === "project" && project ? [project.name] : undefined;

  const submit = async (e: Event) => {
    e.preventDefault();
    const found = validateForm(form, kept);
    setProblems(found);
    const firstProblem = FIELD_ORDER.find((k) => found[k]);
    if (firstProblem) {
      formRef.current?.querySelector<HTMLElement>(`[id="${field(firstProblem)}"]`)?.focus();
      return;
    }
    setSave({ status: "saving" });
    try {
      const result = await client.request("createRule", {
        draft: draftFromForm(form, kept),
        layer: form.layer,
        projectPath: form.layer === "project" ? form.projectPath : null,
      });
      setSave({ status: "saved", result, created: !editing });
      if (!editing) {
        setForm((f) => ({ ...f, id: result.id }));
        setCreatedPath(result.path);
      }
    } catch (error) {
      const fieldProblems = serverProblems(error);
      setProblems(fieldProblems);
      setSave({ status: "failed", message: describeError(error) });
    }
  };

  const field = (key: keyof RuleForm) => `${id}-${key}`;
  const invalid = (key: keyof RuleForm) => (problems[key] ? true : undefined);
  const heading = editing ? `Edit ${form.id || "rule"}` : "New rule";

  return (
    <div class="editor">
      <form ref={formRef} class="editor-main" onSubmit={submit} noValidate aria-labelledby={`${id}-heading`}>
        <div class="g-pane-h">
          <h1 id={`${id}-heading`}>{heading}</h1>
          <span class="g-facts">
            {rulePath ? splitPath(rulePath, workspaceRoot).name : "Rule file in .sagaro/rules"}
          </span>
          {onBack ? (
            <div class="g-actions">
              <button type="button" class="g-btn g-btn--ghost" onClick={onBack}>
                Back to suggestions
              </button>
            </div>
          ) : null}
        </div>

        <div class="form-body">
          {structural ? <StructuralRuleNote kept={kept} /> : null}
          {structural ? null : (
            <>
              <FormField
                id={field("match")}
                label="Match pattern"
                hint={
                  <>
                    C# with placeholders: <code class="g-mono">$name$</code> or{" "}
                    <code class="g-mono">$name:Type$</code>.
                  </>
                }
                error={problems.match}
              >
                <textarea
                  id={field("match")}
                  class="g-field g-mono code-input"
                  rows={2}
                  spellcheck={false}
                  autocomplete="off"
                  placeholder="e.g. string.IsNullOrWhiteSpace($value:string$)"
                  value={form.match}
                  onInput={onText("match")}
                  aria-invalid={invalid("match")}
                  aria-describedby={describedBy(field("match"), true, problems.match, `${id}-preview`)}
                />
              </FormField>

              <LivePreview
                id={`${id}-preview`}
                pattern={form.match}
                replace={form.replace}
                projects={previewProjects}
              />

              <FormField
                id={field("replace")}
                label="Replace with…"
                hint="Type the replacement, reusing the placeholders. Leave it empty to only report matches (a ban rule)."
                error={problems.replace}
              >
                <textarea
                  id={field("replace")}
                  class="g-field g-mono code-input"
                  rows={2}
                  spellcheck={false}
                  autocomplete="off"
                  placeholder="e.g. $value$.IsBlank()"
                  value={form.replace}
                  onInput={onText("replace")}
                  aria-invalid={invalid("replace")}
                  aria-describedby={describedBy(field("replace"), true, problems.replace)}
                />
              </FormField>
            </>
          )}

          <div class="field-row">
            <FormField
              id={field("id")}
              label="Id"
              hint={editing ? "The id can't change." : "Leave empty for the next free id."}
              error={problems.id}
              className="narrow"
            >
              <input
                id={field("id")}
                class="g-field g-mono"
                value={form.id}
                readOnly={editing}
                placeholder="e.g. SR0004"
                onInput={onText("id")}
                aria-invalid={invalid("id")}
                aria-describedby={describedBy(field("id"), true, problems.id)}
              />
            </FormField>
            <FormField id={field("title")} label="Title" error={problems.title} className="grow">
              <input
                id={field("title")}
                class="g-field"
                value={form.title}
                placeholder="e.g. Use IsBlank() instead of string.IsNullOrWhiteSpace"
                onInput={onText("title")}
                aria-invalid={invalid("title")}
                aria-describedby={describedBy(field("title"), false, problems.title)}
              />
            </FormField>
          </div>

          <div class="field-row">
            <FormField id={field("severity")} label="Severity" className="narrow">
              <select
                id={field("severity")}
                class="g-field"
                value={form.severity}
                onChange={(e) => {
                  const v = e.currentTarget.value;
                  if (isSeverity(v)) set("severity")(v);
                }}
              >
                {SEVERITIES.map((s) => (
                  <option key={s} value={s}>
                    {SEVERITY_LABELS[s]}
                  </option>
                ))}
              </select>
            </FormField>
            <div class="field grow">
              <span class="label" id={`${id}-layer`}>
                Applies to
              </span>
              <div class="layer-row">
                <div class="g-seg" role="group" aria-labelledby={`${id}-layer`}>
                  <button
                    type="button"
                    aria-pressed={form.layer === "repo"}
                    onClick={() => set("layer")("repo")}
                  >
                    Whole repo
                  </button>
                  <button
                    type="button"
                    aria-pressed={form.layer === "project"}
                    onClick={() => {
                      set("layer")("project");
                      if (!form.projectPath && projects[0]) set("projectPath")(projects[0].path);
                    }}
                  >
                    One project
                  </button>
                </div>
                {form.layer === "project" ? (
                  <>
                    <label class="g-sr-only" for={field("projectPath")}>
                      Project
                    </label>
                    <select
                      id={field("projectPath")}
                      class="g-field"
                      value={form.projectPath}
                      onChange={(e) => set("projectPath")(e.currentTarget.value)}
                      aria-invalid={invalid("projectPath")}
                    >
                      {projects.length === 0 ? <option value="">No projects loaded</option> : null}
                      {projects.map((p) => (
                        <option key={p.path} value={p.path}>
                          {p.name}
                        </option>
                      ))}
                    </select>
                  </>
                ) : null}
              </div>
              {problems.projectPath ? (
                <p class="field-error">
                  <span class="g-sev g-sev--crit">Error</span> {problems.projectPath}
                </p>
              ) : null}
            </div>
          </div>

          <FormField
            id={field("message")}
            label="Message"
            hint="Shown on each diagnostic. Placeholders are filled with the matched code."
            error={problems.message}
          >
            <input
              id={field("message")}
              class="g-field"
              value={form.message}
              placeholder="e.g. Use $value$.IsBlank()"
              onInput={onText("message")}
              aria-invalid={invalid("message")}
              aria-describedby={describedBy(field("message"), true, problems.message)}
            />
          </FormField>

          <FormField
            id={field("usings")}
            label="Usings"
            hint="Namespaces the replacement needs, one per line. Added only where missing."
            error={problems.usings}
          >
            <textarea
              id={field("usings")}
              class="g-field g-mono code-input short"
              rows={1}
              spellcheck={false}
              placeholder="e.g. Contoso.Orders.Extensions"
              value={form.usings}
              onInput={onText("usings")}
              aria-describedby={describedBy(field("usings"), true, problems.usings)}
            />
          </FormField>

          <div class="field-row">
            <FormField id={field("bad")} label="Example of bad code" className="grow">
              <textarea
                id={field("bad")}
                class="g-field g-mono code-input"
                rows={2}
                spellcheck={false}
                placeholder="e.g. if (string.IsNullOrWhiteSpace(name)) return;"
                value={form.bad}
                onInput={onText("bad")}
              />
            </FormField>
            <FormField id={field("good")} label="Example of good code" className="grow">
              <textarea
                id={field("good")}
                class="g-field g-mono code-input"
                rows={2}
                spellcheck={false}
                placeholder="e.g. if (name.IsBlank()) return;"
                value={form.good}
                onInput={onText("good")}
              />
            </FormField>
          </div>

          <details class="scope">
            <summary>Scope</summary>
            <p class="hint">File globs relative to the folder that holds .sagaro, one per line.</p>
            <div class="field-row">
              <FormField id={field("include")} label="Include files" className="grow">
                <textarea
                  id={field("include")}
                  class="g-field g-mono code-input short"
                  rows={2}
                  spellcheck={false}
                  placeholder="e.g. src/**"
                  value={form.include}
                  onInput={onText("include")}
                />
              </FormField>
              <FormField id={field("exclude")} label="Exclude files" className="grow">
                <textarea
                  id={field("exclude")}
                  class="g-field g-mono code-input short"
                  rows={2}
                  spellcheck={false}
                  placeholder="e.g. **/Generated/**"
                  value={form.exclude}
                  onInput={onText("exclude")}
                />
              </FormField>
              <FormField id={field("projects")} label="Projects" className="grow">
                <textarea
                  id={field("projects")}
                  class="g-field g-mono code-input short"
                  rows={2}
                  spellcheck={false}
                  placeholder="e.g. Contoso.Domain*"
                  value={form.projects}
                  onInput={onText("projects")}
                />
              </FormField>
            </div>
          </details>

          <FormField id={field("helpUrl")} label="Help link" error={problems.helpUrl}>
            <input
              id={field("helpUrl")}
              class="g-field"
              type="url"
              value={form.helpUrl}
              placeholder="e.g. https://wiki.example/rules/SR0004"
              onInput={onText("helpUrl")}
              aria-invalid={invalid("helpUrl")}
              aria-describedby={describedBy(field("helpUrl"), false, problems.helpUrl)}
            />
          </FormField>

          {save.status === "failed" ? (
            <ErrorCallout title={editing ? "Couldn't save the rule." : "Couldn't create the rule."}>
              <p>{save.message}</p>
            </ErrorCallout>
          ) : null}
        </div>

        <div class="form-actions">
          <p class="save-status" role="status">
            {save.status === "saving" ? (editing ? "Saving…" : "Creating…") : null}
            {save.status === "saved" ? (
              <>
                {save.created ? "Created " : "Saved "}
                <strong>{save.result.id}</strong> in{" "}
                <button
                  type="button"
                  class="g-entity"
                  onClick={() => client.notify("openLocation", { path: save.result.path })}
                >
                  {splitPath(save.result.path, workspaceRoot).name}
                </button>
              </>
            ) : null}
          </p>
          <button type="submit" class="g-btn g-btn--primary" disabled={save.status === "saving"}>
            {editing ? "Save rule" : "Create rule"}
          </button>
        </div>
      </form>

      <aside class="editor-side" aria-label="Infer a rule from an example">
        <InferencePanel
          onUse={useInferred}
          initialBefore={view.example?.before}
          initialAfter={view.example?.after}
          context={view.example?.context}
          focusAfter={view.example?.before !== undefined && !view.example.after}
        />
      </aside>
    </div>
  );
}
