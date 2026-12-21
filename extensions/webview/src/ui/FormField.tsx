import type { ComponentChildren } from "preact";

export type FormFieldProps = {
  id: string;
  label: string;
  hint?: ComponentChildren;
  error?: string;
  /** Extra classes, e.g. "wide". */
  className?: string;
  children: ComponentChildren;
};

/** A visible label, the control, an optional hint and an inline error. */
export function FormField({ id, label, hint, error, className, children }: FormFieldProps) {
  return (
    <div class={className ? `field ${className}` : "field"}>
      <label for={id}>{label}</label>
      {children}
      {hint ? (
        <p id={`${id}-hint`} class="hint">
          {hint}
        </p>
      ) : null}
      {error ? (
        <p id={`${id}-err`} class="field-error">
          <span class="g-sev g-sev--crit">Error</span> {error}
        </p>
      ) : null}
    </div>
  );
}
