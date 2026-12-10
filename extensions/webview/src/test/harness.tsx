import { act, render } from "@testing-library/preact";
import axe from "axe-core";
import type { ComponentChildren } from "preact";
import { vi } from "vitest";
import { CapabilitiesContext, V1_CAPABILITIES } from "../app/capabilities";
import { HostContext } from "../app/hostContext";
import { HostClient } from "../bridge/client";
import type { HostCapabilities } from "../bridge/messages";
import { PROJECTS, ROOT } from "../dev/fixtures";
import type { MockHost, MockHostOptions } from "../dev/mockHost";
import { createMockHost } from "../dev/mockHost";
import { RULE_LAYERS } from "../protocol/types";

/** A v2 server with the user store on. */
export const STORE_CAPABILITIES: HostCapabilities = { storeLayers: true, layers: [...RULE_LAYERS] };

export type RenderOptions = MockHostOptions & {
  /** What the host says the server offers (default: v1, repo and project only). */
  capabilities?: HostCapabilities;
};

export function renderWithHost(ui: ComponentChildren, options: RenderOptions = {}) {
  const { capabilities, ...hostOptions } = options;
  const host: MockHost = createMockHost({ latencyMs: 10, ...hostOptions });
  const client = new HostClient(host);
  const result = render(
    <HostContext.Provider value={{ client, projects: PROJECTS, workspaceRoot: ROOT }}>
      <CapabilitiesContext.Provider value={capabilities ?? V1_CAPABILITIES}>
        {ui}
      </CapabilitiesContext.Provider>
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
