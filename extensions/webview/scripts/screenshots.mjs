// Renders dev/index.html (the UI against the mock host) in headless Chromium and saves
// screenshots of each view in both themes, wide (1280x800) and narrow (360px). Every scenario also gets
// a real-browser axe pass (with colour contrast), a 320px overflow check for narrow ones, and an axe
// pass with forced colours emulated (Sagaro app standard §12.5).
// Usage: npm run screenshots   (builds first)   [-- --only=<name-substring>]
//        npm run a11y          (same checks, writes no PNGs)
import { mkdir } from "node:fs/promises";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { chromium } from "playwright";

const here = dirname(fileURLToPath(import.meta.url));
const page = pathToFileURL(resolve(here, "../dev/index.html")).href;
const out = resolve(here, "../dev/screenshots");
const only = process.argv.find((a) => a.startsWith("--only="))?.slice(7);
const checkOnly = process.argv.includes("--check");

const WIDE = { width: 1280, height: 800 };
const NARROW = { width: 360, height: 760 };

/** @type {{ name: string; query: string; sizes?: ("wide"|"narrow")[]; themes?: ("dark"|"light")[]; act?: (p: import("playwright").Page) => Promise<void> }[]} */
const scenarios = [
  {
    name: "editor-create",
    query: "view=create",
    sizes: ["wide", "narrow"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("string.IsNullOrWhiteSpace($value:string$)");
      await p.getByLabel("Replace with…").fill("$value$.IsBlank()");
      await p.getByLabel("Title").fill("Use IsBlank() instead of string.IsNullOrWhiteSpace");
      await p.getByLabel("Before", { exact: true }).fill("string.IsNullOrWhiteSpace(customer.Name)");
      await p.getByLabel("After", { exact: true }).fill("customer.Name.IsBlank()");
      await p.getByText("Matches 7 places in 3 files in 2 projects.").waitFor();
      await p.getByText("Inferred rule").waitFor();
    },
  },
  {
    name: "editor-inference-ambiguous",
    query: "view=create",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("string.IsNullOrWhiteSpace($value:string$)");
      await p.getByLabel("Before", { exact: true }).fill("Math.Max(order.Total, order.Total)");
      await p.getByLabel("After", { exact: true }).fill("Clamp(order.Total)");
      await p.getByText("Should every copy").waitFor();
      await p.locator(".editor-side").evaluate((el) => el.scrollIntoView());
    },
  },
  {
    name: "editor-edit",
    query: "view=edit",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByText("Matches 4 places").waitFor();
    },
  },
  {
    name: "editor-pattern-error",
    query: "view=create",
    sizes: ["wide"],
    themes: ["dark"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("string.IsNullOrWhiteSpace($value");
      await p.getByText("The pattern has a problem.").waitFor();
    },
  },
  {
    name: "editor-truncated",
    query: "view=create",
    sizes: ["wide"],
    themes: ["dark"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("$x$.ToString()");
      await p.getByText(/Showing the first 200/).waitFor();
      await p.locator(".match-files").evaluate((el) => {
        el.scrollTop = el.scrollHeight;
      });
    },
  },
  {
    name: "editor-created",
    query: "view=create",
    sizes: ["wide"],
    themes: ["dark"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("System.DateTime.Now");
      await p.getByLabel("Title").fill("Don't use DateTime.Now");
      await p.getByRole("button", { name: "Create rule" }).click();
      await p.getByText(/Created/).waitFor();
    },
  },
  {
    name: "editor-store-layer",
    query: "view=create",
    sizes: ["wide", "narrow"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("System.DateTime.UtcNow");
      await p.getByLabel("Title").fill("Use IClock.Now instead of DateTime.UtcNow");
      await p.getByRole("radio", { name: "This project" }).check();
    },
  },
  {
    name: "editor-repo-layers-only",
    query: "view=create&store=off",
    sizes: ["wide"],
    themes: ["dark"],
  },
  {
    name: "rules",
    query: "view=rules",
    sizes: ["wide", "narrow"],
    act: async (p) => {
      await p.getByText("9 rules, 2 from rule packs, 4 from your store").waitFor();
    },
  },
  {
    name: "rules-focus",
    query: "view=rules&focus=SR4003",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByText("Shadowed by").waitFor();
    },
  },
  {
    name: "editor-preview-loading",
    query: "view=create&slow=previewMatches",
    sizes: ["wide"],
    themes: ["dark"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("System.DateTime.Now");
      await p.getByText("Finding matches…", { exact: true }).first().waitFor();
      await p.waitForTimeout(700);
    },
  },
  {
    name: "discovery",
    query: "view=discovery",
    sizes: ["wide", "narrow"],
    act: async (p) => {
      await p.getByText("4 suggestions").waitFor();
    },
  },
  {
    name: "discovery-dismiss",
    query: "view=discovery",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByRole("button", { name: "Dismiss" }).nth(1).click();
      await p.getByLabel("Reason (optional)").fill("Local times are fine in reminder emails");
    },
  },
  {
    name: "discovery-empty",
    query: "view=discovery&empty=1",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByText("No suggestions.").waitFor();
    },
  },
  {
    name: "discovery-error",
    query: "view=discovery&fail=discover",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByText("Couldn't look for suggestions.").waitFor();
    },
  },
  {
    name: "status-loading",
    query: "view=discovery&server=loading&slow=discover",
    sizes: ["wide"],
    themes: ["dark"],
    act: async (p) => {
      await p.waitForTimeout(800);
    },
  },
  {
    name: "status-partial",
    query: "view=discovery&server=partial",
    sizes: ["wide", "narrow"],
    themes: ["dark"],
    act: async (p) => {
      await p.getByText("4 suggestions").waitFor();
    },
  },
  {
    name: "status-partial-projects",
    query: "view=discovery&server=partial",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByText("4 suggestions").waitFor();
      await p.getByRole("button", { name: "Show projects" }).click();
      await p.waitForTimeout(200);
    },
  },
  {
    name: "status-failed",
    query: "view=create&server=failed&fail=previewMatches",
    sizes: ["wide"],
    act: async (p) => {
      await p.getByLabel("Match pattern").fill("System.DateTime.Now");
      await p.getByText("Couldn't preview the pattern.").waitFor();
    },
  },
];

/**
 * @param {import("playwright").Page} p
 * @param {{ forced?: boolean }} [options]
 */
async function runAxe(p, { forced = false } = {}) {
  return p.evaluate(async (forced) => {
    const results = await window.axe.run(document, {
      runOnly: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"],
      // Under forced colours the system palette sets text and background. axe still reads the authored
      // colours (for example accent-ink on the primary button) against the forced Canvas, so its contrast
      // numbers are wrong there (Chromium renders ButtonText on Canvas). The other rules still run.
      rules: forced ? { "color-contrast": { enabled: false } } : {},
    });
    return results.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`);
  }, forced);
}

if (!checkOnly) await mkdir(out, { recursive: true });
const axePath = createRequire(import.meta.url).resolve("axe-core/axe.min.js");
const browser = await chromium.launch();
let count = 0;
let axeFailures = 0;
try {
  for (const s of scenarios) {
    if (only && !s.name.includes(only)) continue;
    for (const theme of s.themes ?? ["dark", "light"]) {
      for (const size of s.sizes ?? ["wide"]) {
        const context = await browser.newContext({
          viewport: size === "wide" ? WIDE : NARROW,
          colorScheme: theme,
          reducedMotion: "reduce",
          bypassCSP: true, // only so axe can be injected after the screenshot
          deviceScaleFactor: 1,
        });
        const p = await context.newPage();
        const errors = [];
        p.on("pageerror", (e) => errors.push(String(e)));
        p.on("console", (m) => {
          // axe tries to read stylesheets over file://; that refusal is expected.
          if (m.type() === "error" && !/CORS|ERR_FAILED/.test(m.text())) errors.push(m.text());
        });
        await p.goto(`${page}?${s.query}&theme=${theme}`);
        await p.locator("main.view").waitFor();
        if (s.act) await s.act(p);
        if (size === "narrow") {
          // Show the top of the view rather than wherever the last filled field scrolled to.
          await p.evaluate(() => {
            if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
            const view = document.querySelector("main.view");
            if (view) view.scrollTop = 0;
          });
        }
        await p.waitForTimeout(150);
        const file = join(out, `${s.name}-${theme}-${size}.png`);
        if (!checkOnly) await p.screenshot({ path: file });
        // Real-browser axe pass, including colour contrast (jsdom can't compute colours).
        await p.addScriptTag({ path: axePath });
        const violations = await runAxe(p);
        if (violations.length) {
          axeFailures++;
          console.warn(`AXE ${s.name}-${theme}-${size}: ${violations.join(" | ")}`);
        }
        if (size === "wide" && theme === "dark") {
          // Forced colours (Windows contrast themes): the system palette replaces Gauge's.
          await p.emulateMedia({ forcedColors: "active" });
          await p.waitForTimeout(50);
          const forced = await runAxe(p, { forced: true });
          await p.emulateMedia({ forcedColors: "none" });
          if (forced.length) {
            axeFailures++;
            console.warn(`AXE ${s.name}-forced-colors: ${forced.join(" | ")}`);
          }
        }
        if (size === "narrow") {
          // Gauge: everything fits at 320px wide, with no sideways scrolling.
          await p.setViewportSize({ width: 320, height: NARROW.height });
          const overflow = await p.evaluate(() =>
            [document.documentElement, document.querySelector("main.view")]
              .filter((el) => el && el.scrollWidth > el.clientWidth)
              .map((el) => `${el.tagName} ${el.scrollWidth}px`),
          );
          if (overflow.length) {
            axeFailures++;
            console.warn(`OVERFLOW ${s.name}-${theme} at 320px: ${overflow.join(", ")}`);
          }
        }
        if (errors.length) console.warn(`${s.name}: ${errors.join("; ")}`);
        console.log(checkOnly ? `checked ${s.name}-${theme}-${size}` : file);
        count++;
        await context.close();
      }
    }
  }
} finally {
  await browser.close();
}
console.log(
  `${count} ${checkOnly ? "views checked" : "screenshots"}, ${axeFailures} with axe, forced-colours or 320px-overflow problems`,
);
if (axeFailures) process.exitCode = 1;
