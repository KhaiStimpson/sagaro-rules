import { describe, expect, it } from "vitest";
import type { InitializeResult } from "../protocol/types";
import { layersFromInitialize, PROTOCOL_VERSION } from "../protocol/types";
import { parseCapabilities, V1_CAPABILITIES } from "./capabilities";

function initialize(
  protocolVersion: number,
  capabilities: InitializeResult["capabilities"],
): InitializeResult {
  return { protocolVersion, serverVersion: "0.1.0", msBuildVersion: "", roslynVersion: "", capabilities };
}

describe("protocol v2", () => {
  it("is the version hosts send", () => {
    expect(PROTOCOL_VERSION).toBe(2);
  });

  const ALL = ["global", "userRepo", "userProject", "repo", "project"];
  const SHUFFLED = ["project", "repo", "userProject", "userRepo", "global", "pack", "team"];
  const V1 = ["repo", "project"];

  it.each([
    ["a v2 server with the store on", initialize(2, { storeLayers: true, layers: SHUFFLED }), ALL],
    ["a v1 server", initialize(1, { storeLayers: true, layers: ["global"] }), V1],
    ["the store off", initialize(2, { storeLayers: false, layers: V1 }), V1],
    ["no answer", undefined, V1],
  ])("takes the known layers, lowest precedence first: %s", (_case, result, layers) => {
    expect(layersFromInitialize(result)).toEqual(layers);
  });
});

describe("parseCapabilities", () => {
  it("keeps known layers in precedence order", () => {
    expect(parseCapabilities({ storeLayers: true, layers: ["repo", "global", "bogus"] })).toEqual({
      storeLayers: true,
      layers: ["global", "repo"],
    });
  });

  it.each([undefined, null, "x", {}, { storeLayers: true, layers: [] }, { layers: ["global"] }])(
    "treats anything malformed or without the store as v1: %j",
    (value) => {
      expect(parseCapabilities(value)).toEqual(V1_CAPABILITIES);
    },
  );
});
