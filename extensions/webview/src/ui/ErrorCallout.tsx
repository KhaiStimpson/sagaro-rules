import type { ComponentChildren } from "preact";

export type ErrorCalloutProps = {
  title: string;
  children?: ComponentChildren;
  /** Label for the retry button, e.g. "Retry discovery". Omit for no button. */
  retryLabel?: string;
  onRetry?: () => void;
};

/** A blocking problem: the problem and the next step, in words. */
export function ErrorCallout({ title, children, retryLabel, onRetry }: ErrorCalloutProps) {
  return (
    <div class="g-callout g-callout--crit callout" role="alert">
      <p class="callout-title">
        <span class="g-sev g-sev--crit">Error</span> {title}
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
