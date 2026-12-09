import { useCallback } from "preact/hooks";
import { useHost } from "../app/hostContext";
import type {
  PreviewMatch,
  PreviewMatchesParams,
  PreviewMatchesResult,
  ProtocolError,
} from "../protocol/types";
import { ErrorCallout } from "../ui/ErrorCallout";
import { HighlightedText } from "../ui/HighlightedText";
import { LoadingIndicator } from "../ui/LoadingIndicator";
import { plural } from "../ui/paths";
import { useDebouncedRequest } from "../ui/useDebouncedRequest";
import { MatchList } from "./MatchList";

export const PREVIEW_MAX_RESULTS = 200;

export type LivePreviewProps = {
  pattern: string;
  replace: string;
  /** Assembly names to limit the preview to (the project layer). */
  projects?: string[];
  /** Id of the element that describes the preview, for the pattern field's aria-describedby. */
  id: string;
};

export function summarise(result: PreviewMatchesResult): string {
  if (result.totalMatches === 0) return "No matches in the solution.";
  const places = plural(result.totalMatches, "place");
  const files = plural(result.fileCount, "file");
  const projects = result.projectCount > 1 ? ` in ${plural(result.projectCount, "project")}` : "";
  return `Matches ${places} in ${files}${projects}.`;
}

function PatternErrors({ errors, pattern }: { errors: ProtocolError[]; pattern: string }) {
  return (
    <ul class="pattern-errors" aria-label="Pattern problems">
      {errors.map((e) => (
        <li key={`${e.field ?? ""}${e.span?.start ?? ""}${e.message}`}>
          <span class="g-sev g-sev--crit">Error</span> {e.message}
          {e.span && (e.field === undefined || e.field === "match") ? (
            <code class="g-mono error-at">
              <HighlightedText
                text={pattern}
                highlights={[{ start: e.span.start, length: Math.max(1, e.span.length), className: "err" }]}
              />
            </code>
          ) : null}
        </li>
      ))}
    </ul>
  );
}

/** "Matches N places in M files", updated as the user types (debounced, previous request cancelled). */
export function LivePreview({ pattern, replace, projects, id }: LivePreviewProps) {
  const { client, workspaceRoot } = useHost();
  const trimmed = pattern.trim();
  const params: PreviewMatchesParams | undefined = trimmed
    ? {
        pattern: trimmed,
        ...(replace.trim() ? { replace: replace.trim() } : {}),
        maxResults: PREVIEW_MAX_RESULTS,
        ...(projects?.length ? { projects } : {}),
      }
    : undefined;
  const state = useDebouncedRequest(params, (p, signal) => client.request("previewMatches", p, { signal }));
  const open = useCallback(
    (m: PreviewMatch) => client.notify("openLocation", { path: m.path, range: m.range }),
    [client],
  );

  const result =
    state.status === "ready" ? state.result : state.status === "idle" ? undefined : state.previous;
  const busy = state.status === "loading";

  return (
    <section class="preview" aria-labelledby={`${id}-h`} aria-busy={busy}>
      <div class="preview-h">
        <h2 id={`${id}-h`}>Live preview</h2>
        <p id={id} class="preview-summary" aria-live="polite">
          {state.status === "idle"
            ? "Type a pattern to see where it matches."
            : result && result.errors.length === 0
              ? summarise(result)
              : result
                ? "The pattern has a problem."
                : ""}
        </p>
        {result && result.errors.length === 0 ? (
          <span class="preview-time">{result.elapsedMs.toLocaleString("en-AU")} ms</span>
        ) : null}
      </div>
      <LoadingIndicator active={busy} label="Finding matches…" />
      {state.status === "error" ? (
        <ErrorCallout title="Couldn't preview the pattern.">
          <p>{state.message}</p>
        </ErrorCallout>
      ) : null}
      {result && result.errors.length > 0 ? <PatternErrors errors={result.errors} pattern={trimmed} /> : null}
      {result && result.errors.length === 0 && result.matches.length > 0 ? (
        <div class={busy ? "preview-body is-stale" : "preview-body"}>
          <MatchList matches={result.matches} workspaceRoot={workspaceRoot} onOpen={open} />
          {result.truncated ? (
            <p class="truncated">
              Showing the first {plural(result.matches.length, "match", "matches")} of{" "}
              {result.totalMatches.toLocaleString("en-AU")}. Narrow the pattern or the scope to see the rest.
            </p>
          ) : null}
        </div>
      ) : null}
    </section>
  );
}
