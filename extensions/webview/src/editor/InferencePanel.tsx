import { useEffect, useId, useRef, useState } from "preact/hooks";
import { useHost } from "../app/hostContext";
import type { InferRuleParams, InferRuleResult, InferredPlaceholder, RuleDraft } from "../protocol/types";
import { ErrorCallout } from "../ui/ErrorCallout";
import type { Highlight } from "../ui/HighlightedText";
import { HighlightedText } from "../ui/HighlightedText";
import { LoadingIndicator } from "../ui/LoadingIndicator";
import { PatternText } from "../ui/PatternText";
import { useDebouncedRequest } from "../ui/useDebouncedRequest";

export type InferencePanelProps = {
  /** Fill the editor from the inferred draft. */
  onUse: (draft: RuleDraft) => void;
  initialBefore?: string | undefined;
  initialAfter?: string | undefined;
  /** Where the example came from; lets the server name and type the placeholders. */
  context?: InferRuleParams["context"] | undefined;
  /** Put the cursor in After on mount (Before was prefilled from a selection). */
  focusAfter?: boolean;
};

type Choice = { ambiguity: number; option: number };

function spansFor(placeholders: InferredPlaceholder[], side: "before" | "after"): Highlight[] {
  return placeholders.flatMap((p) =>
    p[side].map((s) => ({ ...s, label: `placeholder ${p.name}`, className: "ph-src" })),
  );
}

function columns(spans: { start: number }[]): string {
  if (spans.length === 0) return "not used";
  return spans.map((s) => `column ${s.start + 1}`).join(", ");
}

function effective(result: InferRuleResult, choice: Choice | undefined) {
  const option = choice ? result.ambiguities[choice.ambiguity]?.options[choice.option] : undefined;
  return option
    ? { draft: option.draft, placeholders: option.placeholders }
    : { draft: result.draft, placeholders: result.placeholders };
}

/** "From an example": infer a rule from a before and after snippet (no LLM: anti-unification). */
export function InferencePanel({
  onUse,
  initialBefore = "",
  initialAfter = "",
  context,
  focusAfter = false,
}: InferencePanelProps) {
  const { client } = useHost();
  const id = useId();
  const [before, setBefore] = useState(initialBefore);
  const [after, setAfter] = useState(initialAfter);
  const [choice, setChoice] = useState<Choice | undefined>(undefined);
  const afterRef = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    if (focusAfter) afterRef.current?.focus();
  }, [focusAfter]);

  // The context only fits the code it came from.
  const params: InferRuleParams | undefined =
    before.trim() && after.trim()
      ? context && before === initialBefore
        ? { before, after, context }
        : { before, after }
      : undefined;
  const state = useDebouncedRequest(params, (p, signal) => {
    setChoice(undefined);
    return client.request("inferRule", p, { signal });
  });
  const result = state.status === "ready" ? state.result : undefined;
  const view = result && result.errors.length === 0 ? effective(result, choice) : undefined;

  return (
    <section class="infer" aria-labelledby={`${id}-h`}>
      <div class="g-pane-h">
        <h2 id={`${id}-h`}>From an example</h2>
        <span class="g-facts">
          Paste code before and after the change; the rule is worked out from the difference.
        </span>
      </div>
      <div class="infer-body">
        <div class="field">
          <label for={`${id}-before`}>Before</label>
          <textarea
            id={`${id}-before`}
            class="g-field g-mono code-input"
            rows={3}
            spellcheck={false}
            placeholder="e.g. string.IsNullOrWhiteSpace(customer.Name)"
            value={before}
            onInput={(e) => setBefore(e.currentTarget.value)}
          />
        </div>
        <div class="field">
          <label for={`${id}-after`}>After</label>
          <textarea
            id={`${id}-after`}
            ref={afterRef}
            class="g-field g-mono code-input"
            rows={3}
            spellcheck={false}
            placeholder="e.g. customer.Name.IsBlank()"
            value={after}
            onInput={(e) => setAfter(e.currentTarget.value)}
          />
        </div>

        {state.status === "idle" ? <p class="hint">Fill in both boxes to infer a rule.</p> : null}
        <LoadingIndicator active={state.status === "loading"} label="Inferring the rule…" />
        {state.status === "error" ? (
          <ErrorCallout title="Couldn't infer a rule.">
            <p>{state.message}</p>
          </ErrorCallout>
        ) : null}
        {result && result.errors.length > 0 ? (
          <ul class="pattern-errors" aria-label="Inference problems">
            {result.errors.map((e) => (
              <li key={e.message}>
                <span class="g-sev g-sev--crit">Error</span> {e.message}
              </li>
            ))}
          </ul>
        ) : null}

        {result && view ? (
          <div class="inferred g-appear" aria-live="polite">
            <h3>Inferred rule</h3>
            <dl class="facts-list">
              <dt>Match</dt>
              <dd>
                <PatternText pattern={view.draft.match ?? ""} />
              </dd>
              <dt>Replace with</dt>
              <dd>
                {view.draft.replace ? (
                  <PatternText pattern={view.draft.replace} />
                ) : (
                  <span class="quiet">Nothing (a ban rule)</span>
                )}
              </dd>
            </dl>

            {view.placeholders.length > 0 ? (
              <ul class="placeholders" aria-label="Placeholders and where they came from">
                {view.placeholders.map((p) => (
                  <li key={p.name}>
                    <code class="g-mono ph">
                      ${p.name}
                      {p.type ? `:${p.type}` : ""}$
                    </code>{" "}
                    stands for <code class="g-mono shared">{p.text}</code>
                    <span class="where">
                      Before {columns(p.before)}; after {columns(p.after)}
                    </span>
                  </li>
                ))}
              </ul>
            ) : (
              <p class="hint">No shared code, so the rule has no placeholders.</p>
            )}

            <div class="sources">
              <p class="source-label">Before</p>
              <pre class="g-mono source">
                <HighlightedText text={before} highlights={spansFor(view.placeholders, "before")} />
              </pre>
              <p class="source-label">After</p>
              <pre class="g-mono source">
                <HighlightedText text={after} highlights={spansFor(view.placeholders, "after")} />
              </pre>
            </div>

            {result.ambiguities.map((a, ai) => (
              <fieldset key={a.message} class="ambiguity">
                <legend>{a.message}</legend>
                {a.options.map((o, oi) => (
                  <label key={o.label} class="choice">
                    <input
                      type="radio"
                      name={`${id}-amb-${ai}`}
                      checked={choice ? choice.ambiguity === ai && choice.option === oi : oi === 0}
                      onChange={() => setChoice({ ambiguity: ai, option: oi })}
                    />
                    <span>
                      {o.label}
                      {o.draft.match ? (
                        <>
                          {" "}
                          <PatternText pattern={o.draft.match} />
                        </>
                      ) : null}
                    </span>
                  </label>
                ))}
              </fieldset>
            ))}

            <div class="row">
              <button type="button" class="g-btn" onClick={() => onUse(view.draft)}>
                Use this rule
              </button>
            </div>
          </div>
        ) : null}
      </div>
    </section>
  );
}
