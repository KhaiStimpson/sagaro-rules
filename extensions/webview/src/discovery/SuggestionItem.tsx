import { useId, useState } from "preact/hooks";
import { useHost } from "../app/hostContext";
import type { Suggestion } from "../protocol/types";
import { describeError } from "../ui/describeError";
import { PatternText } from "../ui/PatternText";
import { plural, splitPath } from "../ui/paths";
import { DismissForm } from "./DismissForm";
import { KIND_LABELS } from "./kinds";

export type SuggestionItemProps = {
  suggestion: Suggestion;
  leaving: boolean;
  onCreateRule: (suggestion: Suggestion) => void;
  onDismissed: (suggestion: Suggestion) => void;
};

const EVIDENCE_SHOWN = 3;

type DismissState = { status: "closed" } | { status: "open"; busy: boolean; error?: string };

/** One discovery suggestion: what was found, how often, the evidence, and the two decisions. */
export function SuggestionItem({ suggestion, leaving, onCreateRule, onDismissed }: SuggestionItemProps) {
  const { client, workspaceRoot } = useHost();
  const id = useId();
  const [showAll, setShowAll] = useState(false);
  const [dismiss, setDismiss] = useState<DismissState>({ status: "closed" });
  const evidence = showAll ? suggestion.evidence : suggestion.evidence.slice(0, EVIDENCE_SHOWN);
  const hidden = suggestion.evidence.length - evidence.length;

  const confirmDismiss = async (reason: string) => {
    setDismiss({ status: "open", busy: true });
    try {
      await client.request("dismissSuggestion", { id: suggestion.id, ...(reason ? { reason } : {}) });
      onDismissed(suggestion);
    } catch (error) {
      setDismiss({ status: "open", busy: false, error: describeError(error) });
    }
  };

  return (
    <li class={leaving ? "suggestion g-leaving" : "suggestion"} aria-labelledby={`${id}-t`}>
      <div class="suggestion-h">
        <h2 id={`${id}-t`} class="suggestion-title">
          {suggestion.title}
        </h2>
        <span class="suggestion-kind">{KIND_LABELS[suggestion.kind]}</span>
        <span class="suggestion-count">{plural(suggestion.count, "place")}</span>
      </div>
      <p class="suggestion-why">{suggestion.explanation}</p>
      {suggestion.draft.match ? (
        <p class="suggestion-rule">
          <span class="g-sr-only">Suggested rule: </span>
          <PatternText pattern={suggestion.draft.match} />
          {suggestion.draft.replace ? (
            <>
              <span class="arrow" aria-hidden="true">
                {" "}
                →{" "}
              </span>
              <span class="g-sr-only"> becomes </span>
              <PatternText pattern={suggestion.draft.replace} />
            </>
          ) : null}
        </p>
      ) : null}
      {suggestion.evidence.length > 0 ? (
        <ul class="evidence" aria-label={`Evidence for ${suggestion.title}`}>
          {evidence.map((e) => {
            const { name } = splitPath(e.path, workspaceRoot);
            // Line and column, 1-based: two places on one line still read differently.
            const line = e.range.start.line + 1;
            const column = e.range.start.character + 1;
            return (
              <li key={`${e.path}:${e.range.start.line}:${e.range.start.character}`}>
                <button
                  type="button"
                  class="g-entity g-entity--sans"
                  onClick={() => client.notify("openLocation", { path: e.path, range: e.range })}
                >
                  {name}:{line}:{column}
                </button>
                {e.text ? <code class="g-mono evidence-code">{e.text}</code> : null}
              </li>
            );
          })}
          {hidden > 0 ? (
            <li>
              <button
                type="button"
                class="g-entity g-entity--sans quiet-link"
                onClick={() => setShowAll(true)}
              >
                Show {plural(hidden, "more place")}
              </button>
            </li>
          ) : null}
        </ul>
      ) : null}
      {dismiss.status === "open" ? (
        <DismissForm
          title={suggestion.title}
          busy={dismiss.busy}
          error={dismiss.error}
          onConfirm={confirmDismiss}
          onCancel={() => setDismiss({ status: "closed" })}
        />
      ) : (
        <div class="row">
          <button
            type="button"
            class="g-btn"
            aria-describedby={`${id}-t`}
            onClick={() => onCreateRule(suggestion)}
          >
            Create rule…
          </button>
          <button
            type="button"
            class="g-btn g-btn--ghost"
            aria-describedby={`${id}-t`}
            onClick={() => setDismiss({ status: "open", busy: false })}
          >
            Dismiss
          </button>
        </div>
      )}
    </li>
  );
}
