import type { ServerSnapshot } from "../protocol";

export type RuleCounts = { rules: number; problems: number };

export type StatusText = { text: string; tooltip: string; error: boolean };

function plural(n: number, word: string): string {
  return `${n} ${word}${n === 1 ? "" : "s"}`;
}

/**
 * The status bar item: "Sagaro Rules: loading 12/32 projects…", "Sagaro Rules: 3 rules", …
 * `started` is false while the server hasn't been asked for yet (it starts on first use).
 */
export function statusText(
  snapshot: ServerSnapshot,
  counts: RuleCounts | undefined,
  started: boolean,
): StatusText {
  switch (snapshot.status) {
    case "starting":
      return {
        text: "$(sync~spin) Sagaro Rules: starting…",
        tooltip: "Starting the Sagaro Rules server.",
        error: false,
      };
    case "loading": {
      const p = snapshot.progress;
      const detail =
        p && p.total !== undefined && p.done !== undefined
          ? `loading ${p.done}/${p.total} projects…`
          : "loading the solution…";
      return {
        text: `$(sync~spin) Sagaro Rules: ${detail}`,
        tooltip: p?.message ?? "Loading the solution.",
        error: false,
      };
    }
    case "ready": {
      const loaded = snapshot.workspaceLoaded;
      const partial = loaded?.projectsNotLoaded?.length ?? 0;
      const lines = [
        loaded
          ? `${plural(loaded.projectCount, "project")} loaded from ${loaded.workspace}.`
          : "Solution loaded.",
      ];
      if (partial > 0) lines.push(`${plural(partial, "project")} didn't load fully: run dotnet build.`);
      if (counts && counts.problems > 0) lines.push(`${plural(counts.problems, "rule file")} with problems.`);
      lines.push("Click for Sagaro Rules commands.");
      const rules = counts ? plural(counts.rules, "rule") : "ready";
      const warn = partial > 0 || (counts?.problems ?? 0) > 0;
      return {
        text: `${warn ? "$(warning)" : "$(check)"} Sagaro Rules: ${rules}`,
        tooltip: lines.join("\n"),
        error: false,
      };
    }
    case "failed":
      return {
        text: "$(error) Sagaro Rules: stopped",
        tooltip: `${snapshot.message ?? "The server stopped."}\nClick to restart or see the log.`,
        error: true,
      };
    case "stopped":
      return started
        ? {
            text: "$(circle-slash) Sagaro Rules: off",
            tooltip: `${snapshot.message ?? "The server isn't running."}\nClick for Sagaro Rules commands.`,
            error: false,
          }
        : {
            text: "Sagaro Rules",
            tooltip: "The server starts when you first use a Sagaro Rules command.\nClick for commands.",
            error: false,
          };
  }
}
