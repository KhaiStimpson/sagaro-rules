import { useCallback, useEffect, useId, useRef, useState } from "preact/hooks";
import { useHost } from "../app/hostContext";
import { readDuration } from "../app/theme";
import type { Suggestion, SuggestionKind } from "../protocol/types";
import { describeError } from "../ui/describeError";
import { ErrorCallout } from "../ui/ErrorCallout";
import { LoadingIndicator } from "../ui/LoadingIndicator";
import { plural } from "../ui/paths";
import { useListKeys } from "../ui/useListKeys";
import { isSuggestionKind, KIND_LABELS, KINDS } from "./kinds";
import { SuggestionItem } from "./SuggestionItem";

export type DiscoveryPanelProps = {
  onCreateRule: (suggestion: Suggestion) => void;
};

type LoadState =
  | { status: "loading" }
  | { status: "ready"; suggestions: Suggestion[] }
  | { status: "error"; message: string };

/** Rules discovery found in the codebase, to accept as a rule or dismiss. */
export function DiscoveryPanel({ onCreateRule }: DiscoveryPanelProps) {
  const { client } = useHost();
  const id = useId();
  const [load, setLoad] = useState<LoadState>({ status: "loading" });
  const [kind, setKind] = useState<SuggestionKind | "all">("all");
  const [leaving, setLeaving] = useState<ReadonlySet<string>>(new Set());
  const [announcement, setAnnouncement] = useState("");
  const heading = useRef<HTMLHeadingElement>(null);
  const generation = useRef(0);
  const list = useRef<HTMLUListElement>(null);
  // J / K: the first evidence link of each suggestion (its Create rule button when it has none).
  useListKeys(list, { item: ".suggestion", target: ".g-entity, .g-btn", pausedBy: ".dismiss-form" });

  const refresh = useCallback(() => {
    const controller = new AbortController();
    const mine = ++generation.current;
    setLoad({ status: "loading" });
    client.request("discover", {}, { signal: controller.signal }).then(
      (result) => {
        if (mine === generation.current) setLoad({ status: "ready", suggestions: result.suggestions });
      },
      (error: unknown) => {
        if (mine === generation.current && !controller.signal.aborted)
          setLoad({ status: "error", message: describeError(error) });
      },
    );
    return () => controller.abort();
  }, [client]);

  useEffect(() => refresh(), [refresh]);

  const dismissed = (s: Suggestion) => {
    setLeaving((set) => new Set(set).add(s.id));
    setAnnouncement(`Dismissed “${s.title}”.`);
    // layout role: fade the row out over motion-base, then remove it.
    setTimeout(() => {
      setLoad((l) =>
        l.status === "ready"
          ? { status: "ready", suggestions: l.suggestions.filter((x) => x.id !== s.id) }
          : l,
      );
      setLeaving((set) => {
        const next = new Set(set);
        next.delete(s.id);
        return next;
      });
      heading.current?.focus();
    }, readDuration("--gauge-motion-base"));
  };

  const all = load.status === "ready" ? load.suggestions.filter((s) => !s.dismissed) : [];
  const shown = kind === "all" ? all : all.filter((s) => s.kind === kind);
  const presentKinds = KINDS.filter((k) => all.some((s) => s.kind === k));

  return (
    <section class="discovery" aria-labelledby={`${id}-h`}>
      <div class="g-pane-h">
        <h1 id={`${id}-h`} ref={heading} tabIndex={-1}>
          Rule suggestions
        </h1>
        {load.status === "ready" ? <span class="g-facts">{plural(all.length, "suggestion")}</span> : null}
        <div class="g-actions">
          <label class="inline-label" for={`${id}-kind`}>
            Kind
          </label>
          <select
            id={`${id}-kind`}
            class="g-field"
            value={kind}
            disabled={load.status !== "ready" || all.length === 0}
            onChange={(e) => {
              const v = e.currentTarget.value;
              setKind(isSuggestionKind(v) ? v : "all");
            }}
          >
            <option value="all">All kinds</option>
            {presentKinds.map((k) => (
              <option key={k} value={k}>
                {KIND_LABELS[k]}
              </option>
            ))}
          </select>
          <button
            type="button"
            class="g-btn g-btn--ghost"
            onClick={refresh}
            disabled={load.status === "loading"}
          >
            Refresh
          </button>
        </div>
      </div>

      <div class="discovery-body">
        <p class="g-sr-only" role="status">
          {announcement}
        </p>
        <LoadingIndicator active={load.status === "loading"} label="Looking for rules in the codebase…" />
        {load.status === "error" ? (
          <ErrorCallout title="Couldn't look for suggestions." retryLabel="Retry discovery" onRetry={refresh}>
            <p>{load.message}</p>
          </ErrorCallout>
        ) : null}
        {load.status === "ready" && all.length === 0 ? (
          <div class="empty">
            <p class="empty-title">No suggestions.</p>
            <p>Your codebase is consistent with its rules.</p>
          </div>
        ) : null}
        {load.status === "ready" && all.length > 0 && shown.length === 0 ? (
          <div class="empty">
            <p>No suggestions of this kind.</p>
          </div>
        ) : null}
        {shown.length > 0 ? (
          <ul ref={list} class="suggestions g-appear" aria-label="Suggestions">
            {shown.map((s) => (
              <SuggestionItem
                key={s.id}
                suggestion={s}
                leaving={leaving.has(s.id)}
                onCreateRule={onCreateRule}
                onDismissed={dismissed}
              />
            ))}
          </ul>
        ) : null}
      </div>
    </section>
  );
}
