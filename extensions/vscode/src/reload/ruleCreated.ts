import type { Platform } from "../paths";
import { pathKey } from "../paths";
import type { TouchReport } from "./projectTouch";

/** How long to wait for the new rule's diagnostics before offering a C# server restart. */
export const DIAGNOSTIC_WAIT_MS = 10_000;

export type RuleCreatedEvent = {
  id: string;
  path: string;
  /** The `.csproj` files to touch (`createRule`'s `projectsToReload`, or worked out for a new file). */
  projectsToReload: readonly string[];
  /** Files the rule is known to match (the last preview), to check the diagnostics in. */
  matchPaths: readonly string[];
  /** "editor": created through our rule editor. "file": a rule file appeared (e.g. the Ctrl+. action). */
  origin: "editor" | "file";
};

export type RuleCreatedDeps = {
  platform: Platform;
  enabled(): boolean;
  touch(paths: readonly string[]): Promise<TouchReport>;
  info(message: string): void;
  log(message: string): void;
  /** Paths of the documents open in an editor. */
  openDocuments(): string[];
  /** Resolves true as soon as one of `paths` has a diagnostic with code `id`, false after `timeoutMs`. */
  waitForDiagnostic(id: string, paths: readonly string[], timeoutMs: number): Promise<boolean>;
  /** Shows `message` with a "Restart C# language server" button; true when it was clicked. */
  offerRestart(message: string): Promise<boolean>;
  restartCSharp(): Promise<void>;
};

export type RuleCreatedOutcome =
  | "disabled"
  | "nothingToReload"
  | "touched" // nothing open to check
  | "confirmed" // the diagnostic showed up
  | "restartDeclined"
  | "restarted";

function plural(n: number, word: string): string {
  return `${n} ${word}${n === 1 ? "" : "s"}`;
}

/**
 * Makes VS Code pick a new rule up (design.md section 15): touch the projects it applies to,
 * then, if the rule should be visible in an open file and isn't after ~10 s, offer to restart
 * the C# language server.
 */
export async function afterRuleCreated(
  deps: RuleCreatedDeps,
  event: RuleCreatedEvent,
): Promise<RuleCreatedOutcome> {
  if (!deps.enabled()) return "disabled";
  if (event.projectsToReload.length === 0) return "nothingToReload";

  const count = plural(event.projectsToReload.length, "project");
  deps.info(
    event.origin === "editor"
      ? `Created ${event.id}. Reloading ${count} so the new rule runs…`
      : `New rule ${event.id}. Reloading ${count} so it runs…`,
  );
  const report = await deps.touch(event.projectsToReload);
  if (report.failed.length > 0) {
    deps.log(`Couldn't touch ${report.failed.map((f) => f.path).join(", ")}.`);
  }

  const open = new Set(deps.openDocuments().map((p) => pathKey(p, deps.platform)));
  const watch = event.matchPaths.filter((p) => open.has(pathKey(p, deps.platform)));
  if (watch.length === 0) return "touched";

  if (await deps.waitForDiagnostic(event.id, watch, DIAGNOSTIC_WAIT_MS)) return "confirmed";

  deps.log(
    `${event.id} produced no diagnostics in ${watch.length} open file(s) within ${DIAGNOSTIC_WAIT_MS / 1000} s.`,
  );
  const restart = await deps.offerRestart(
    `${event.id} isn't showing up yet. Restarting the C# language server usually fixes that.`,
  );
  if (!restart) return "restartDeclined";
  await deps.restartCSharp();
  return "restarted";
}

export type DismissalReloadOutcome = "disabled" | "nothingToReload" | "touched";

/**
 * The first dismissal creates `.sagaro/dismissed.yaml`, which the analyzer only sees once the
 * projects re-evaluate (the same gap as a new rule file): touch `dismissSuggestion`'s
 * `projectsToReload`. Quietly: the suggestion is already gone from the panel.
 */
export async function afterDismissalFileCreated(
  deps: Pick<RuleCreatedDeps, "enabled" | "touch" | "log">,
  projectsToReload: readonly string[],
): Promise<DismissalReloadOutcome> {
  if (!deps.enabled()) return "disabled";
  if (projectsToReload.length === 0) return "nothingToReload";
  const report = await deps.touch(projectsToReload);
  if (report.failed.length > 0) {
    deps.log(`Couldn't touch ${report.failed.map((f) => f.path).join(", ")}.`);
  }
  return "touched";
}

/** Remembers paths for a while, e.g. rule files we created, so the file watcher skips them. */
export class RecentPaths {
  private readonly seen = new Map<string, number>();

  constructor(
    private readonly platform: Platform,
    private readonly ttlMs = 30_000,
    private readonly now: () => number = Date.now,
  ) {}

  add(path: string): void {
    this.seen.set(pathKey(path, this.platform), this.now() + this.ttlMs);
  }

  has(path: string): boolean {
    const key = pathKey(path, this.platform);
    const until = this.seen.get(key);
    if (until === undefined) return false;
    if (until < this.now()) {
      this.seen.delete(key);
      return false;
    }
    return true;
  }
}
