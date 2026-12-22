import { createContext } from "preact";
import { useContext, useEffect, useState } from "preact/hooks";
import type { HostClient } from "../bridge/client";
import type { HostCapabilities } from "../bridge/messages";
import type { RuleLayer } from "../protocol/types";
import { isRuleLayer, REPO_LAYERS, WRITABLE_LAYERS } from "../protocol/types";

/** A v1 server, or one that hasn't initialized yet: repo and project only. */
export const V1_CAPABILITIES: HostCapabilities = { storeLayers: false, layers: [...REPO_LAYERS] };

/** Validates what a host sent; anything malformed falls back to v1. */
export function parseCapabilities(value: unknown): HostCapabilities {
  if (typeof value !== "object" || value === null) return V1_CAPABILITIES;
  const record = value as Record<string, unknown>;
  const raw = record["layers"];
  const offered: RuleLayer[] = Array.isArray(raw) ? raw.filter(isRuleLayer) : [];
  if (record["storeLayers"] !== true || offered.length === 0) return V1_CAPABILITIES;
  return { storeLayers: true, layers: WRITABLE_LAYERS.filter((l) => offered.includes(l)) };
}

export const CapabilitiesContext = createContext<HostCapabilities>(V1_CAPABILITIES);

export function useCapabilities(): HostCapabilities {
  return useContext(CapabilitiesContext);
}

/** The host's capabilities: from `InitialState`, then each `host/capabilities` (a restarted server). */
export function useHostCapabilities(client: HostClient, initial: unknown): HostCapabilities {
  const [capabilities, setCapabilities] = useState<HostCapabilities>(() => parseCapabilities(initial));
  useEffect(
    () => client.onNotification("host/capabilities", (next) => setCapabilities(parseCapabilities(next))),
    [client],
  );
  return capabilities;
}
