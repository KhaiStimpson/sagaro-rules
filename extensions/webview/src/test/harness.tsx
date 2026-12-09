import { act, render } from "@testing-library/preact";
import axe from "axe-core";
import type { ComponentChildren } from "preact";
import { vi } from "vitest";
import { HostContext } from "../app/hostContext";
import { HostClient } from "../bridge/client";
import { PROJECTS, ROOT } from "../dev/fixtures";
import type { MockHost, MockHostOptions } from "../dev/mockHost";
import { createMockHost } from "../dev/mockHost";

export function renderWithHost(ui: ComponentChildren, options: MockHostOptions = {}) {
  const host: MockHost = createMockHost({ latencyMs: 10, ...options });
  const client = new HostClient(host);
  const result = render(
    <HostContext.Provider value={{ client, projects: PROJECTS, workspaceRoot: ROOT }}>
      {ui}
    </HostContext.Provider>,
  );
  return { ...result, host, client };
}

/**
 * Advances fake timers and lets promises and Preact effects settle. `act` only flushes effects
 * when it ends, so time moves in small steps, as it would with a browser painting frames.
 */
export async function advance(ms: number, step = 10): Promise<void> {
  for (let left = ms; left > 0; left -= step) {
    await act(async () => {
      await vi.advanceTimersByTimeAsync(Math.min(step, left));
    });
  }
}

/**
 * Runs axe on a container. jsdom can't compute colours, so `color-contrast` is checked in a real
 * browser by scripts/screenshots.mjs instead.
 */
export async function axeViolations(container: Element): Promise<string[]> {
  // axe schedules its own timers; run it on real ones.
  vi.useRealTimers();
  const results = await axe.run(container, {
    rules: { "color-contrast": { enabled: false } },
  });
  return results.violations.map(
    (v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(" ")).join(", ")})`,
  );
}

export const THEMES = ["dark", "light"] as const;

export function setTheme(theme: (typeof THEMES)[number]): void {
  document.documentElement.dataset["theme"] = theme;
}
