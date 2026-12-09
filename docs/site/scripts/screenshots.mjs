// Screenshots of the built site (run `npm run build` first): the SR9999 page and a generated rule page,
// in light and dark, at desktop width. Writes docs/site/screenshots/*.png.
// CHROMIUM_PATH=<chrome.exe> uses an existing Chromium instead of the one Playwright downloads.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { chromium } from 'playwright';

const here = path.dirname(fileURLToPath(import.meta.url));
const dist = path.resolve(here, '../dist');
const out = path.resolve(here, '../screenshots');
fs.mkdirSync(out, { recursive: true });

const shots = [
  { name: 'sr9999', page: 'SR9999.html' },
  { name: 'rule-page', page: 'rules/SR0002-no-datetime-now.html' },
];

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
for (const scheme of ['light', 'dark']) {
  const context = await browser.newContext({ viewport: { width: 1280, height: 960 }, deviceScaleFactor: 1, colorScheme: scheme });
  const page = await context.newPage();
  for (const shot of shots) {
    await page.goto(pathToFileURL(path.join(dist, shot.page)).href);
    await page.screenshot({ path: path.join(out, `${shot.name}-${scheme}.png`) });
    await page.screenshot({ path: path.join(out, `${shot.name}-${scheme}-full.png`), fullPage: true });
  }

  await context.close();
}

await browser.close();
console.log(`Wrote ${shots.length * 4} screenshots into ${out}`);
