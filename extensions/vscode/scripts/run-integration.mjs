// Integration tests: a real VS Code with ONLY this extension (--disable-extensions; never C# Dev
// Kit, whose test discovery triggers firewall prompts), an isolated user-data dir under
// .vscode-test/, and samples/ as the workspace. Needs the published server
// (artifacts/server, copied to server/ by scripts/assets.mjs) and opens a GUI window.
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { runTests } from "@vscode/test-electron";
import { build } from "esbuild";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const samples = resolve(root, "../../samples");
const testRoot = join(root, ".vscode-test");
const userData = join(testRoot, "user-data");
const extensionsDir = join(testRoot, "extensions");

await build({
  entryPoints: ["test/integration/index.ts", "test/integration/server.test.ts"],
  outdir: "out/integration",
  bundle: true,
  platform: "node",
  format: "cjs",
  target: "node20",
  external: ["vscode", "mocha"],
  sourcemap: "inline",
  logLevel: "warning",
});

// Settings for the isolated profile: load Contoso.Orders (samples/ has no root solution), no trust
// prompt, nothing that phones home or pops up.
mkdirSync(join(userData, "User"), { recursive: true });
writeFileSync(
  join(userData, "User", "settings.json"),
  JSON.stringify(
    {
      "dotnet.defaultSolution": "Contoso.Orders/Contoso.Orders.csproj",
      "security.workspace.trust.enabled": false,
      "telemetry.telemetryLevel": "off",
      "extensions.autoUpdate": false,
      "extensions.autoCheckUpdates": false,
      "update.mode": "none",
      "workbench.startupEditor": "none",
      "git.enabled": false,
    },
    null,
    2,
  ),
);

try {
  await runTests({
    version: process.env.VSCODE_TEST_VERSION ?? "stable",
    extensionDevelopmentPath: root,
    extensionTestsPath: join(root, "out", "integration", "index.js"),
    launchArgs: [
      samples,
      "--disable-extensions",
      `--user-data-dir=${userData}`,
      `--extensions-dir=${extensionsDir}`,
      "--disable-workspace-trust",
      "--skip-welcome",
      "--skip-release-notes",
    ],
  });
} catch (error) {
  console.error("Integration tests failed:", error);
  process.exit(1);
}
