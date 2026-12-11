// The Gauge check (Sagaro app standard §12). Fails with a list of problems when any check fails:
//   1. Drift: the vendored kit files match the hash manifest for GAUGE_COMMIT (and, with GAUGE_KIT_DIR set,
//      the kit repo itself at that commit).
//   2. Contrast: python src/styles/gauge/check-contrast.py.
//   3. Literal colours in app styles and markup, and ThemeMapper.cs's bg-0 values against tokens.json.
//   4. Unknown tokens: every --gauge-* / --g-* the app uses is defined by the vendored kit.
//   5. Web surfaces: npm run a11y (axe at 1280px and 320px, both themes, forced colours).
//   6. Old names in user-visible sources and the CLI's --help.
//
// Usage: npm run gauge-check [-- --no-a11y] [-- --no-cli]
//   --no-a11y  skip check 5 (CI runs `npm run a11y` as its own step first)
//   --no-cli   skip the `dotnet run -- --help` part of check 6
import { execFileSync, spawnSync } from "node:child_process";
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { GAUGE_DIR, HEADER_LINES, HEADERED, header, kitFile, sha256, WHOLE } from "./gauge-update.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const webview = resolve(here, "..");
const repo = resolve(webview, "../..");
const args = new Set(process.argv.slice(2));
const problems = [];
const fail = (check, message) => problems.push(`[${check}] ${message}`);
const rel = (p) => relative(repo, p).replaceAll("\\", "/");

function walk(dir, exts, skip = () => false) {
  if (!existsSync(dir)) return [];
  const out = [];
  for (const name of readdirSync(dir)) {
    const full = join(dir, name);
    if (skip(full) || ["node_modules", "bin", "obj", "dist"].includes(name)) continue;
    if (statSync(full).isDirectory()) out.push(...walk(full, exts, skip));
    else if (exts.some((e) => name.endsWith(e))) out.push(full);
  }
  return out;
}
const lineOf = (text, index) => text.slice(0, index).split("\n").length;

// 1. Drift -------------------------------------------------------------------------------------
const commitFile = join(GAUGE_DIR, "GAUGE_COMMIT");
const sha = existsSync(commitFile) ? readFileSync(commitFile, "utf8").trim() : "";
if (!/^[0-9a-f]{40}$/.test(sha)) fail("drift", "src/styles/gauge/GAUGE_COMMIT must hold one full commit SHA");
const manifest = new Map(
  (existsSync(join(GAUGE_DIR, "gauge.sha256")) ? readFileSync(join(GAUGE_DIR, "gauge.sha256"), "utf8") : "")
    .split("\n")
    .filter(Boolean)
    .map((l) => {
      const [hash, file] = l.split(/\s+/);
      return [file, hash];
    }),
);
for (const file of [...HEADERED, ...WHOLE]) {
  const path = join(GAUGE_DIR, file);
  if (!existsSync(path)) {
    fail("drift", `src/styles/gauge/${file} is missing`);
    continue;
  }
  let body = readFileSync(path);
  if (HEADERED.includes(file)) {
    const text = body.toString("utf8");
    let cut = 0;
    for (let i = 0; i < HEADER_LINES; i++) cut = text.indexOf("\n", cut) + 1;
    if (text.slice(0, cut) !== header(file, sha))
      fail(
        "drift",
        `src/styles/gauge/${file}: the header must name GAUGE_COMMIT (${sha}); rerun gauge-update`,
      );
    body = body.subarray(Buffer.byteLength(text.slice(0, cut)));
  }
  const expected = manifest.get(file);
  if (!expected) fail("drift", `gauge.sha256 has no entry for ${file}`);
  else if (sha256(body) !== expected)
    fail(
      "drift",
      `src/styles/gauge/${file} differs from Gauge ${sha.slice(0, 7)} (edited by hand?). Change the kit and rerun gauge-update.`,
    );
  if (process.env.GAUGE_KIT_DIR && expected) {
    try {
      if (sha256(kitFile(process.env.GAUGE_KIT_DIR, sha, file)) !== expected)
        fail("drift", `gauge.sha256's hash for ${file} doesn't match the kit at ${sha.slice(0, 7)}`);
    } catch (e) {
      fail("drift", `couldn't read ${file} at ${sha.slice(0, 7)} from GAUGE_KIT_DIR: ${e.message}`);
    }
  }
}

// 2. Contrast ----------------------------------------------------------------------------------
{
  const script = join(GAUGE_DIR, "check-contrast.py");
  let ran = false;
  for (const py of process.platform === "win32" ? ["python", "py", "python3"] : ["python3", "python"]) {
    const r = spawnSync(py, [script], { encoding: "utf8" });
    if (r.error) continue;
    ran = true;
    if (r.status !== 0) fail("contrast", `check-contrast.py failed:\n${r.stdout}${r.stderr}`);
    break;
  }
  if (!ran) fail("contrast", "no Python found to run check-contrast.py");
}

// 3. Literal colours ---------------------------------------------------------------------------
const NAMED = new Set(
  (
    "aliceblue antiquewhite aqua aquamarine azure beige bisque black blanchedalmond blue blueviolet brown burlywood " +
    "cadetblue chartreuse chocolate coral cornflowerblue cornsilk crimson cyan darkblue darkcyan darkgoldenrod darkgray " +
    "darkgreen darkgrey darkkhaki darkmagenta darkolivegreen darkorange darkorchid darkred darksalmon darkseagreen " +
    "darkslateblue darkslategray darkslategrey darkturquoise darkviolet deeppink deepskyblue dimgray dimgrey dodgerblue " +
    "firebrick floralwhite forestgreen fuchsia gainsboro ghostwhite gold goldenrod gray green greenyellow grey honeydew " +
    "hotpink indianred indigo ivory khaki lavender lavenderblush lawngreen lemonchiffon lightblue lightcoral lightcyan " +
    "lightgoldenrodyellow lightgray lightgreen lightgrey lightpink lightsalmon lightseagreen lightskyblue lightslategray " +
    "lightslategrey lightsteelblue lightyellow lime limegreen linen magenta maroon mediumaquamarine mediumblue " +
    "mediumorchid mediumpurple mediumseagreen mediumslateblue mediumspringgreen mediumturquoise mediumvioletred " +
    "midnightblue mintcream mistyrose moccasin navajowhite navy oldlace olive olivedrab orange orangered orchid " +
    "palegoldenrod palegreen paleturquoise palevioletred papayawhip peachpuff peru pink plum powderblue purple " +
    "rebeccapurple red rosybrown royalblue saddlebrown salmon sandybrown seagreen seashell sienna silver skyblue " +
    "slateblue slategray slategrey snow springgreen steelblue tan teal thistle tomato turquoise violet wheat white " +
    "whitesmoke yellow yellowgreen"
  ).split(" "),
);
const SYSTEM = new Set(
  ["Mark", "MarkText", "Highlight", "HighlightText", "ButtonText", "Canvas", "CanvasText"].map((s) =>
    s.toLowerCase(),
  ),
);
const FUNC = /\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\(/i;
const HEX = /(?<![\w&])#(?:[0-9a-f]{8}|[0-9a-f]{6}|[0-9a-f]{3,4})(?![\w-])/i;
const stripCss = (t) => t.replace(/\/\*[\s\S]*?\*\//g, (m) => m.replace(/[^\n]/g, " "));
const stripTs = (t) =>
  t
    .replace(/\/\*[\s\S]*?\*\//g, (m) => m.replace(/[^\n]/g, " "))
    .replace(/(^|[^:"'`])\/\/.*$/gm, (m, p) => p + " ".repeat(m.length - p.length));

function checkCss(file) {
  const text = stripCss(readFileSync(file, "utf8"));
  // Track which blocks are inside @media (forced-colors: active).
  const stack = [];
  let start = 0;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (c === "{") {
      stack.push(/@media[^{]*forced-colors\s*:\s*active/.test(text.slice(start, i)));
      start = i + 1;
    } else if (c === "}" || c === ";") {
      const decl = text.slice(start, i);
      const m = /^\s*(--[\w-]+|[a-z-]+)\s*:([\s\S]*)$/i.exec(decl);
      if (m) {
        const value = m[2].replace(/var\([^)]*\)/g, "").replace(/(["'])(?:\\.|(?!\1).)*\1/g, "");
        const forced = stack.includes(true);
        const where = `${rel(file)}:${lineOf(text, start + decl.search(/\S/))}`;
        if (HEX.test(value) || FUNC.test(value))
          fail("colours", `${where}: literal colour in "${decl.trim()}"`);
        for (const word of value.match(/[a-z]+/gi) ?? []) {
          const w = word.toLowerCase();
          if (NAMED.has(w)) fail("colours", `${where}: named colour "${word}" in "${decl.trim()}"`);
          else if (SYSTEM.has(w) && !forced)
            fail("colours", `${where}: system colour "${word}" outside @media (forced-colors: active)`);
        }
      }
      if (c === "}") stack.pop();
      start = i + 1;
    }
  }
}

function checkMarkup(file) {
  const text = file.endsWith(".cs") ? readFileSync(file, "utf8") : stripTs(readFileSync(file, "utf8"));
  const lines = text.split("\n");
  lines.forEach((line, i) => {
    if (HEX.test(line) || FUNC.test(line))
      fail("colours", `${rel(file)}:${i + 1}: literal colour: ${line.trim()}`);
    // Inline colour styles (style={{ color: "red" }} or style="color: red").
    for (const m of line.matchAll(
      /(?:color|background(?:-color)?|border(?:-color)?|fill|stroke)\s*[:=]\s*["'`]?([a-z]+)/gi,
    )) {
      const w = m[1].toLowerCase();
      if (NAMED.has(w) || SYSTEM.has(w))
        fail("colours", `${rel(file)}:${i + 1}: named colour "${m[1]}": ${line.trim()}`);
    }
  });
}

const notGauge = (p) => p.startsWith(GAUGE_DIR);
const appCss = walk(join(webview, "src"), [".css"], notGauge);
const appTs = walk(join(webview, "src"), [".ts", ".tsx"], notGauge);
for (const f of appCss) checkCss(f);
for (const f of [
  ...appTs,
  join(repo, "extensions/vscode/src/webview/html.ts"),
  ...walk(join(repo, "extensions/vs/src"), ["WebviewPage.cs"]),
])
  if (existsSync(f)) checkMarkup(f);

// ThemeMapper.cs hard-codes bg-0 for WebView2's DefaultBackgroundColor; it must match tokens.json.
{
  const tokens = JSON.parse(readFileSync(join(GAUGE_DIR, "tokens.json"), "utf8"));
  const want = {
    dark: tokens.themes.dark["bg-0"].toUpperCase(),
    light: tokens.themes.light["bg-0"].toUpperCase(),
  };
  const mapper = walk(join(repo, "extensions/vs/src"), ["ThemeMapper.cs"])[0];
  if (!mapper) fail("colours", "ThemeMapper.cs not found");
  else {
    const src = readFileSync(mapper, "utf8");
    const hex = /BackgroundHexOf[^\n]*?"(#[0-9A-Fa-f]{6})"\s*:\s*"(#[0-9A-Fa-f]{6})"/.exec(src);
    const bytes = /BackgroundOf[\s\S]*?\?\s*\(([^;]*?)\)\s*:\s*\(([^;]*?)\);/.exec(src);
    const toHex = (s) =>
      `#${[...s.matchAll(/0x([0-9A-Fa-f]{2})/g)]
        .map((m) => m[1])
        .join("")
        .toUpperCase()}`;
    if (!hex || !bytes) fail("colours", `${rel(mapper)}: couldn't find BackgroundOf / BackgroundHexOf`);
    else {
      const got = {
        hexDark: hex[1].toUpperCase(),
        hexLight: hex[2].toUpperCase(),
        dark: toHex(bytes[1]),
        light: toHex(bytes[2]),
      };
      if (got.hexDark !== want.dark || got.dark !== want.dark)
        fail(
          "colours",
          `${rel(mapper)}: dark bg-0 is ${got.hexDark} / ${got.dark}, tokens.json says ${want.dark}`,
        );
      if (got.hexLight !== want.light || got.light !== want.light)
        fail(
          "colours",
          `${rel(mapper)}: light bg-0 is ${got.hexLight} / ${got.light}, tokens.json says ${want.light}`,
        );
    }
  }
}

// 4. Unknown tokens ----------------------------------------------------------------------------
{
  const kitCss = HEADERED.map((f) => readFileSync(join(GAUGE_DIR, f), "utf8")).join("\n");
  const defined = new Set([...kitCss.matchAll(/(--(?:gauge|g)-[\w-]+)\s*:/g)].map((m) => m[1]));
  // Custom properties the kit consumes but leaves to the page to set (for example --g-value on .g-progress).
  const consumed = new Set([...kitCss.matchAll(/var\((--g-[\w-]+)/g)].map((m) => m[1]));
  for (const f of [...appCss, ...appTs]) {
    const text = f.endsWith(".css") ? stripCss(readFileSync(f, "utf8")) : stripTs(readFileSync(f, "utf8"));
    for (const m of text.matchAll(/--(?:gauge|g)-[\w-]+/g)) {
      const name = m[0].replace(/-+$/, "");
      if (!defined.has(name) && !consumed.has(name))
        fail(
          "tokens",
          `${rel(f)}:${lineOf(text, m.index)}: ${name} is not defined by Gauge ${sha.slice(0, 7)}`,
        );
    }
  }
}

// 5. Web surfaces ------------------------------------------------------------------------------
if (!args.has("--no-a11y")) {
  const r = spawnSync("npm", ["run", "a11y"], {
    cwd: webview,
    stdio: "inherit",
    shell: process.platform === "win32",
  });
  if (r.status !== 0) fail("a11y", "npm run a11y failed (see the AXE / OVERFLOW lines above)");
}

// 6. Old names ---------------------------------------------------------------------------------
{
  const OLD = /\b(?:Lumen|Dump Debugger|SQL Plan Visualizer|SqlPlanViz|SqlLense|Swamee|Kelpie)\b/g;
  const exts = [
    ".ts",
    ".tsx",
    ".css",
    ".html",
    ".json",
    ".md",
    ".cs",
    ".xaml",
    ".vsct",
    ".resx",
    ".txt",
    ".yaml",
    ".yml",
  ];
  const files = [
    ...walk(join(webview, "src"), exts, notGauge),
    ...walk(join(repo, "extensions/vscode/src"), exts),
    join(repo, "extensions/vscode/package.json"),
    join(repo, "extensions/vscode/README.md"),
    ...walk(join(repo, "extensions/vs/src"), exts),
    ...walk(join(repo, "extensions/marketplace"), exts),
    ...walk(join(repo, "src/Sagaro.Rules.Cli"), exts),
  ];
  for (const f of files) {
    if (!existsSync(f)) continue;
    const text = readFileSync(f, "utf8");
    for (const m of text.matchAll(OLD))
      fail("names", `${rel(f)}:${lineOf(text, m.index)}: old name "${m[0]}"`);
  }
  if (!args.has("--no-cli")) {
    try {
      const help = execFileSync(
        "dotnet",
        ["run", "--project", join(repo, "src/Sagaro.Rules.Cli"), "--", "--help"],
        { cwd: repo, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"], maxBuffer: 1 << 24 },
      );
      for (const m of help.matchAll(OLD)) fail("names", `sagaro-rules --help: old name "${m[0]}"`);
    } catch (e) {
      fail("names", `couldn't run the CLI's --help (use --no-cli to skip): ${e.message.split("\n")[0]}`);
    }
  }
}

if (problems.length) {
  console.error(`Gauge check: ${problems.length} problem(s)\n${problems.map((p) => `  ${p}`).join("\n")}`);
  process.exit(1);
}
console.log(`Gauge check passed (Gauge ${sha.slice(0, 7)}).`);
