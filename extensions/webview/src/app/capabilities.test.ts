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

  it("takes the layers from a v2 server with the store on, lowest precedence first", () => {
    const layers = ["project", "repo", "userProject", "userRepo", "global", "team"];
    expect(layersFromInitialize(initialize(2, { storeLayers: true, layers }))).toEqual([
      "global",
      "userRepo",
      "userProject",
      "repo",
      "project",
    ]);
  });

  it("falls back to repo and project for a v1 server, the store off, or no answer", () => {
    expect(layersFromInitialize(initialize(1, { storeLayers: true, layers: ["global"] }))).toEqual([
      "repo",
      "project",
    ]);
    expect(layersFromInitialize(initialize(2, { storeLayers: false, layers: ["repo", "project"] }))).toEqual([
      "repo",
      "project",
    ]);
    expect(layersFromInitialize(undefined)).toEqual(["repo", "project"]);
  });
});

describe("parseCapabilities", () => {
  it("keeps known layers in precedence order", () => {
    expect(parseCapabilities({ storeLayers: true, layers: ["repo", "global", "bogus"] })).toEqual({
      storeLayers: true,
      layers: ["global", "repo"],
    });
  });

  it("treats anything malformed or without the store as v1", () => {
    for (const value of [
      undefined,
      null,
      "x",
      {},
      { storeLayers: true, layers: [] },
      { layers: ["global"] },
    ]) {
      expect(parseCapabilities(value)).toEqual(V1_CAPABILITIES);
    }
  });
});
