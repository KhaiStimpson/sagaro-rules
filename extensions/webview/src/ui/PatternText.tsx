import type { Highlight } from "./HighlightedText";
import { HighlightedText } from "./HighlightedText";

/** `$name$` or `$name:Type$`. */
const PLACEHOLDER = /\$([A-Za-z_][A-Za-z0-9_]*)(?::[^$]+)?\$/g;

export function placeholderSpans(pattern: string): Highlight[] {
  const spans: Highlight[] = [];
  for (const m of pattern.matchAll(PLACEHOLDER)) {
    spans.push({
      start: m.index ?? 0,
      length: m[0].length,
      label: `placeholder ${m[1] ?? ""}`,
      className: "ph",
    });
  }
  return spans;
}

export type PatternTextProps = {
  pattern: string;
};

/** A pattern or replacement template, with its placeholders picked out. */
export function PatternText({ pattern }: PatternTextProps) {
  return (
    <code class="g-mono pattern">
      <HighlightedText text={pattern} highlights={placeholderSpans(pattern)} />
    </code>
  );
}
