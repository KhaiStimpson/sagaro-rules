import type { PreviewMatch } from "../protocol/types";
import { HighlightedText } from "../ui/HighlightedText";

export type MatchRowProps = {
  match: PreviewMatch;
  fileName: string;
  onOpen: (match: PreviewMatch) => void;
};

/** Where on its first line the match sits, clipped to that line. */
function matchSpan(match: PreviewMatch): { start: number; end: number } {
  const start = Math.min(match.range.start.character, match.lineText.length);
  const sameLine = match.range.end.line === match.range.start.line;
  const end = sameLine ? Math.min(match.range.end.character, match.lineText.length) : match.lineText.length;
  return { start, end: Math.max(start, end) };
}

/** One match: the line it is on, the matched code picked out, and the result of the replacement. */
export function MatchRow({ match, fileName, onOpen }: MatchRowProps) {
  const line = match.range.start.line + 1;
  const { start, end } = matchSpan(match);
  const indent = match.lineText.length - match.lineText.trimStart().length;
  const shown = match.lineText.slice(indent).trimEnd();
  const shift = (n: number) => Math.max(0, n - indent);
  const singleLine = match.range.end.line === match.range.start.line;
  const after =
    match.replacement !== undefined && singleLine
      ? `${shown.slice(0, shift(start))}${match.replacement}${shown.slice(shift(end))}`
      : undefined;

  return (
    <li>
      <button type="button" class="match-row" onClick={() => onOpen(match)}>
        <span class="g-sr-only">
          Open {fileName} line {line}:
        </span>
        <span class="match-line" aria-hidden="true">
          {line}
        </span>
        <span class="match-code g-mono">
          <span class="code-line">
            {after !== undefined ? <span class="g-sr-only">Before: </span> : null}
            <HighlightedText
              text={shown}
              highlights={[{ start: shift(start), length: end - start, label: "matched code" }]}
            />
          </span>
          {after !== undefined && match.replacement !== undefined ? (
            <span class="code-line after">
              <span class="arrow" aria-hidden="true">
                →{" "}
              </span>
              <span class="g-sr-only">After: </span>
              <HighlightedText
                text={after}
                highlights={[
                  {
                    start: shift(start),
                    length: match.replacement.length,
                    label: "replacement",
                    className: "hit",
                  },
                ]}
              />
            </span>
          ) : null}
        </span>
      </button>
    </li>
  );
}
