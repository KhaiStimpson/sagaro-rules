// Integration tests: a real VS Code with ONLY this extension (--disable-extensions; never C# Dev
// Kit, whose test discovery triggers firewall prompts), an isolated user-data dir under
// .vscode-test/, and samples/ as the workspace. Needs the published server
// (artifacts/server, copied to server/ by scripts/assets.mjs) and opens a GUI window.
import { mkdirSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { setDefaultAutoSelectFamilyAttemptTimeout } from "node:net";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { runTests } from "@vscode/test-electron";
import { build } from "esbuild";

// Node gives each address of a host 250 ms to connect. CI runners have no IPv6 to fall back on, so one slow IPv4
// connection failed the VS Code download with ETIMEDOUT.
setDefaultAutoSelectFamilyAttemptTimeout(10_000);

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

// The suite writes rule files named *sagaro-integration-test* into samples/; never leave them behind.
function removeTestRules() {
  for (const dir of [
    join(samples, ".sagaro", "rules"),
    join(samples, "Contoso.Orders", ".sagaro", "rules"),
  ]) {
    for (const name of readdirSync(dir)) {
      if (name.includes("sagaro-integration-test")) rmSync(join(dir, name), { force: true });
    }
  }
}
removeTestRules();

// A user store of its own, so the suite never reads or writes the real ~/.sagaro.
const storeHome = join(testRoot, "sagaro-home");
rmSync(storeHome, { recursive: true, force: true });
mkdirSync(storeHome, { recursive: true });

try {
  await runTests({
    version: process.env.VSCODE_TEST_VERSION ?? "stable",
    extensionDevelopmentPath: root,
    extensionTestsPath: join(root, "out", "integration", "index.js"),
    extensionTestsEnv: { SAGARO_HOME: storeHome },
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
  process.exitCode = 1;
} finally {
  removeTestRules();
  rmSync(storeHome, { recursive: true, force: true });
}
