import type { JSX } from "preact";
import type { FormFieldProps } from "./FormField";
import { FormField } from "./FormField";

export type TextFieldProps = Omit<FormFieldProps, "children"> & {
  value: string;
  placeholder: string;
  onInput: (e: JSX.TargetedEvent<HTMLInputElement | HTMLTextAreaElement, Event>) => void;
  /** Makes the field a code box this many lines tall; without it, a one-line input. */
  rows?: number;
  /** Monospace, for a one-line input (code boxes always are). */
  mono?: boolean;
  type?: "url";
  readOnly?: boolean;
  autocomplete?: "off";
  /** An element that also describes the control, read before its hint and error. */
  describedBy?: string;
  /** False for a field that shows its error without being outlined as invalid. */
  markInvalid?: boolean;
};

/** A labelled text input or code box, with its hint and inline error tied to it for screen readers. */
export function TextField(props: TextFieldProps) {
  const { id, label, hint, error, className, rows, mono, type, readOnly, describedBy } = props;
  const descriptions = [describedBy, hint ? `${id}-hint` : "", error ? `${id}-err` : ""].filter(Boolean);
  const control = {
    id,
    value: props.value,
    placeholder: props.placeholder,
    autocomplete: props.autocomplete,
    onInput: props.onInput,
    "aria-invalid": error && props.markInvalid !== false ? true : undefined,
    "aria-describedby": descriptions.length > 0 ? descriptions.join(" ") : undefined,
  };
  return (
    <FormField id={id} label={label} hint={hint} error={error} className={className}>
      {rows === undefined ? (
        <input {...control} class={mono ? "g-field g-mono" : "g-field"} type={type} readOnly={readOnly} />
      ) : (
        <textarea {...control} class="g-field g-mono code-input" rows={rows} spellcheck={false} />
      )}
    </FormField>
  );
}
