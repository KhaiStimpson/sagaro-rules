import type { JSX } from "preact";
import type { TextSpan } from "../protocol/types";

export type Highlight = TextSpan & {
  /** Accessible description of the highlight, e.g. "placeholder value". */
  label?: string;
  className?: string;
};

export type HighlightedTextProps = {
  text: string;
  highlights: Highlight[];
};

/** Renders `text` with non-overlapping spans wrapped in `<mark>`. */
export function HighlightedText({ text, highlights }: HighlightedTextProps) {
  const sorted = highlights
    .filter((h) => h.length > 0 && h.start >= 0 && h.start < text.length)
    .sort((a, b) => a.start - b.start);
  const parts: JSX.Element[] = [];
  let cursor = 0;
  for (const h of sorted) {
    if (h.start < cursor) continue; // overlapping: keep the first
    if (h.start > cursor) parts.push(<span key={`t${cursor}`}>{text.slice(cursor, h.start)}</span>);
    const end = Math.min(text.length, h.start + h.length);
    parts.push(
      // The label is a hover hint for pointer users and, in g-sr-only, the same words for screen readers.
      <mark key={`m${h.start}`} class={h.className ?? "hit"} title={h.label}>
        {text.slice(h.start, end)}
        {h.label ? <span class="g-sr-only"> ({h.label})</span> : null}
      </mark>,
    );
    cursor = end;
  }
  if (cursor < text.length) parts.push(<span key={`t${cursor}`}>{text.slice(cursor)}</span>);
  return <>{parts}</>;
}
