import type { SuggestionKind } from "../protocol/types";

export const KIND_LABELS: Record<SuggestionKind, string> = {
  unusedWrapper: "Unused wrapper",
  inconsistency: "Inconsistency",
  layerLeak: "Layer leak",
  knownFootgun: "Known footgun",
};

export const KINDS: readonly SuggestionKind[] = [
  "unusedWrapper",
  "inconsistency",
  "layerLeak",
  "knownFootgun",
];

export function isSuggestionKind(value: string): value is SuggestionKind {
  return (KINDS as readonly string[]).includes(value);
}
