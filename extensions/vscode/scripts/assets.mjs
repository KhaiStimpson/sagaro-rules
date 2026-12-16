// Copies what the extension ships from elsewhere in the repo, so each keeps one source of truth:
//   ../webview/dist/webview.{js,css}  -> media/webview/   (builds the webview first)
//   ../../schema/sagaro-rule.schema.json -> schema/
//   ../../assets/icon/sagaro-rules-128.png -> images/icon.png
//   ../../artifacts/server/            -> server/          (the published `sagaro-rules serve`, if present)
//   ../../LICENSE, ../../THIRD-PARTY-NOTICES.md -> ./     (the licence and notices every Sagaro artifact carries)
//
// --require-server: fail when artifacts/server/sagaro-rules.dll is missing (npm run package).
// --skip-webview-build: copy the webview's existing dist/ without rebuilding it.
import { spawnSync } from "node:child_process";
import { cpSync, existsSync, mkdirSync, rmSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const root = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const repo = resolve(root, "../..");
const webview = resolve(root, "../webview");
const args = new Set(process.argv.slice(2));

function run(command, cwd) {
  console.log(`> ${command}  (in ${cwd})`);
  const result = spawnSync(command, { cwd, stdio: "inherit", shell: true });
  if (result.status !== 0) {
    console.error(`"${command}" failed with exit code ${result.status}.`);
    process.exit(result.status ?? 1);
  }
}

function fresh(dir) {
  rmSync(dir, { recursive: true, force: true });
  mkdirSync(dir, { recursive: true });
}

// 1. Webview
if (!args.has("--skip-webview-build")) {
  if (!existsSync(join(webview, "node_modules"))) run("npm ci", webview);
  run("npm run build", webview);
}
const media = join(root, "media", "webview");
fresh(media);
// The bundles only: their source maps would add ~320 KB to the VSIX.
for (const file of ["webview.js", "webview.css"]) {
  const from = join(webview, "dist", file);
  if (!existsSync(from)) {
    console.error(`Missing ${from}. Build the webview (extensions/webview: npm run build).`);
    process.exit(1);
  }
  cpSync(from, join(media, file));
}

// 2. Schema
fresh(join(root, "schema"));
cpSync(join(repo, "schema", "sagaro-rule.schema.json"), join(root, "schema", "sagaro-rule.schema.json"));

// 3. Icon
fresh(join(root, "images"));
cpSync(join(repo, "assets", "icon", "sagaro-rules-128.png"), join(root, "images", "icon.png"));

// 4. Licence and third-party notices
for (const file of ["LICENSE", "THIRD-PARTY-NOTICES.md"]) cpSync(join(repo, file), join(root, file));

// 5. Server
const published = join(repo, "artifacts", "server");
const server = join(root, "server");
rmSync(server, { recursive: true, force: true });
if (existsSync(join(published, "sagaro-rules.dll"))) {
  cpSync(published, server, {
    recursive: true,
    // Debug symbols and XML docs only add weight to the VSIX.
    filter: (source) => !source.endsWith(".pdb") && !source.endsWith(".xml"),
  });
  console.log(`Bundled the server from ${published}.`);
} else if (args.has("--require-server")) {
  console.error(
    `No published server at ${published}.\n` +
      "Run: dotnet publish src/Sagaro.Rules.Cli -c Release -o artifacts/server -p:SatelliteResourceLanguages=en",
  );
  process.exit(1);
} else {
  console.warn(`No published server at ${published}; the extension will look for sagaro-rules on PATH.`);
}
