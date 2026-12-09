import { useEffect, useId, useRef, useState } from "preact/hooks";

export type DismissFormProps = {
  title: string;
  busy: boolean;
  error?: string;
  onConfirm: (reason: string) => void;
  onCancel: () => void;
};

/** Asks for an optional reason before a suggestion is dismissed. Escape cancels. */
export function DismissForm({ title, busy, error, onConfirm, onCancel }: DismissFormProps) {
  const id = useId();
  const [reason, setReason] = useState("");
  const input = useRef<HTMLInputElement>(null);

  useEffect(() => {
    input.current?.focus();
  }, []);

  return (
    <form
      class="dismiss-form"
      aria-label={`Dismiss ${title}`}
      onSubmit={(e) => {
        e.preventDefault();
        onConfirm(reason.trim());
      }}
      onKeyDown={(e) => {
        if (e.key === "Escape") {
          e.preventDefault();
          onCancel();
        }
      }}
    >
      <div class="field grow">
        <label for={`${id}-reason`}>Reason (optional)</label>
        <input
          ref={input}
          id={`${id}-reason`}
          class="g-field"
          value={reason}
          placeholder="e.g. We allow this in tests"
          onInput={(e) => setReason(e.currentTarget.value)}
          aria-describedby={`${id}-hint`}
        />
        <p id={`${id}-hint`} class="hint">
          Saved in .sagaro/dismissed.yaml so the suggestion doesn't come back.
        </p>
      </div>
      {error ? (
        <p class="field-error" role="alert">
          <span class="g-sev g-sev--crit">Error</span> {error}
        </p>
      ) : null}
      <div class="row">
        <button type="submit" class="g-btn" disabled={busy}>
          {busy ? "Dismissing…" : "Dismiss suggestion"}
        </button>
        <button type="button" class="g-btn g-btn--ghost" onClick={onCancel} disabled={busy}>
          Cancel
        </button>
      </div>
    </form>
  );
}
