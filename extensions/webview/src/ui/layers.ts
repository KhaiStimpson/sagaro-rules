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
  /** The short name: the rules list, its layer filter, the QuickPick and the hover. */
  short: string;
};

export const LAYER_TEXT: Record<RuleLayer, LayerText> = {
  repo: { label: "Repo", hint: "Committed, every project", short: "Repo" },
  project: { label: "Project", hint: "Committed, this project", short: "Project" },
  pack: { label: "Rule pack", hint: "From NuGet, every project that references it", short: "Rule pack" },
  userRepo: { label: "This repo", hint: "Your store, every project in this repo", short: "Store: this repo" },
  userProject: { label: "This project", hint: "Your store, this project only", short: "Store: this project" },
  global: { label: "Global", hint: "Your store, every repo", short: "Store: global" },
};

/** The order the picker offers layers in: the usual choice first, the widest reach last. Not packs: their files can't be edited. */
export const PICKER_ORDER: readonly RuleLayer[] = ["repo", "project", "userRepo", "userProject", "global"];

/** Where a new rule file goes, for the editor's heading. */
export function layerFolder(layer: RuleLayer): string {
  return isStoreLayer(layer) ? "Rule file in your store (~/.sagaro)" : "Rule file in .sagaro/rules";
}
