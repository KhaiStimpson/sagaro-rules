/*
 * How the UI names rule layers (docs/store.md). Shared by the rule editor's picker, the rules list
 * and the VS Code host's hover, so a layer reads the same everywhere.
 */
import type { RuleLayer } from "../protocol/types";
import { isStoreLayer } from "../protocol/types";

export type LayerText = {
  /** The picker's label. */
  label: string;
  /** One line under the label: where the file goes and what it reaches. */
  hint: string;
  /** The short badge in the rules list. */
  badge: string;
};

export const LAYER_TEXT: Record<RuleLayer, LayerText> = {
  repo: { label: "Repo", hint: "Committed, every project", badge: "Repo" },
  project: { label: "Project", hint: "Committed, this project", badge: "Project" },
  userRepo: { label: "This repo", hint: "Your store, every project in this repo", badge: "Store: this repo" },
  userProject: { label: "This project", hint: "Your store, this project only", badge: "Store: this project" },
  global: { label: "Global", hint: "Your store, every repo", badge: "Store: global" },
};

/** The order the picker offers layers in: the usual choice first, the widest reach last. */
export const PICKER_ORDER: readonly RuleLayer[] = ["repo", "project", "userRepo", "userProject", "global"];

/** Where a new rule file goes, for the editor's heading. */
export function layerFolder(layer: RuleLayer): string {
  return isStoreLayer(layer) ? "Rule file in your store (~/.sagaro)" : "Rule file in .sagaro/rules";
}
