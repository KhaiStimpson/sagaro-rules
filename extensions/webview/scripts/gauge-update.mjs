// Re-vendors Gauge from a local clone of KhaiStimpson/gauge-design-kit at a pinned commit.
// Copies theme.css and components.css (with a two-line provenance header), tokens.json and
// check-contrast.py (byte for byte), then writes GAUGE_COMMIT and gauge.sha256, the hash
// manifest that `npm run gauge-check` verifies in CI (the kit repo is private, so public CI
// can't fetch it; whoever runs this script is the trust anchor for the manifest).
//
// Usage: node scripts/gauge-update.mjs --kit <path-to-kit-clone> --commit <sha>
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
export const GAUGE_DIR = resolve(here, "../src/styles/gauge");
/** Kit files that get a header, and kit files copied whole (JSON can't carry a comment). */
export const HEADERED = ["theme.css", "components.css"];
export const WHOLE = ["tokens.json", "check-contrast.py"];
export const HEADER_LINES = 2;

export function header(file, sha) {
  return (
    `/* Vendored from Gauge (github.com/KhaiStimpson/gauge-design-kit), ${file} at commit ${sha}.\n` +
    "   Do not edit here: change the kit, then copy the file again (scripts/gauge-update.mjs). */\n"
  );
}

export const sha256 = (buf) => createHash("sha256").update(buf).digest("hex");

/** The kit file's committed bytes at `sha` (not the working copy, which may have CRLF). */
export function kitFile(kit, sha, file) {
  return execFileSync("git", ["-C", kit, "show", `${sha}:${file}`], { maxBuffer: 1 << 26 });
}

function arg(name) {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 ? process.argv[i + 1] : undefined;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const kit = arg("kit");
  const commit = arg("commit");
  if (!kit || !commit) {
    console.error("Usage: node scripts/gauge-update.mjs --kit <path-to-kit-clone> --commit <sha>");
    process.exit(2);
  }
  const sha = execFileSync("git", ["-C", kit, "rev-parse", `${commit}^{commit}`])
    .toString()
    .trim();
  const lines = [];
  for (const file of [...HEADERED, ...WHOLE]) {
    const body = kitFile(kit, sha, file);
    lines.push(`${sha256(body)}  ${file}`);
    const out = HEADERED.includes(file) ? Buffer.concat([Buffer.from(header(file, sha)), body]) : body;
    writeFileSync(join(GAUGE_DIR, file), out);
  }
  writeFileSync(join(GAUGE_DIR, "GAUGE_COMMIT"), `${sha}\n`);
  writeFileSync(join(GAUGE_DIR, "gauge.sha256"), `${lines.join("\n")}\n`);
  console.log(`Vendored Gauge ${sha} into ${GAUGE_DIR}. Now run: npm run gauge-check`);
}
