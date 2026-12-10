import type { ComponentChildren } from "preact";

export type ErrorCalloutProps = {
  title: string;
  children?: ComponentChildren;
  /** Label for the retry button, e.g. "Retry discovery". Omit for no button. */
  retryLabel?: string;
  onRetry?: () => void;
  /** "warning" for problems that don't stop anything (the callout keeps its frame; the label says Warning). */
  level?: "error" | "warning";
};

/** A blocking problem: the problem and the next step, in words. */
export function ErrorCallout({ title, children, retryLabel, onRetry, level = "error" }: ErrorCalloutProps) {
  const warning = level === "warning";
  return (
    <div
      class={warning ? "g-callout callout" : "g-callout g-callout--crit callout"}
      role={warning ? "status" : "alert"}
    >
      <p class="callout-title">
        <span class={warning ? "g-sev g-sev--warn" : "g-sev g-sev--crit"}>
          {warning ? "Warning" : "Error"}
        </span>{" "}
        {title}
      </p>
      {children ? <div class="callout-body">{children}</div> : null}
      {retryLabel && onRetry ? (
        <button type="button" class="g-btn" onClick={onRetry}>
          {retryLabel}
        </button>
      ) : null}
    </div>
  );
}
