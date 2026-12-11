// Renders assets/icon/*.svg to the PNG sizes and draws assets/icon/contact-sheet.png.
// Usage (from docs/site): npm install && npx playwright install chromium && npm run icons
// CHROMIUM_PATH=<chrome.exe> uses an existing Chromium instead of the one Playwright downloads.
// SAGARO_BRAND_ICONS=<sagaro-site/brand/icons> copies the brand set's PNGs (16-1024) instead of rendering
// them, so they stay byte-identical to the site; only the sizes the brand set lacks (200, 512) are rendered.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const here = path.dirname(fileURLToPath(import.meta.url));
const iconDir = path.resolve(here, '../../../assets/icon');
const full = fs.readFileSync(path.join(iconDir, 'sagaro-rules.svg'), 'utf8');
const small = fs.readFileSync(path.join(iconDir, 'sagaro-rules-small.svg'), 'utf8');

// 16-32 px use the small variant (tile colour + plain rust square); 48 px and up the full icon.
const sizes = [
  { size: 16, svg: small },
  { size: 32, svg: small },
  { size: 48, svg: full },
  { size: 64, svg: full },
  { size: 128, svg: full },
  { size: 200, svg: full },
  { size: 256, svg: full },
  { size: 1024, svg: full },
  // The Claude Code plugin icon (512 x 512).
  { size: 512, svg: full, out: path.resolve(here, '../../../extensions/claude/.claude-plugin/icon.png') },
];
// Brand-set file names for the sizes the site ships (16 and 32 px are its -small variants).
const brandName = { 16: 'rules-small-16.png', 32: 'rules-small-32.png', 48: 'rules-48.png', 64: 'rules-64.png', 128: 'rules-128.png', 256: 'rules-256.png', 1024: 'rules-1024.png' };
const brandDir = process.env.SAGARO_BRAND_ICONS;

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
const page = await browser.newPage({ deviceScaleFactor: 1 });

for (const { size, svg, out } of sizes) {
  const target = out ?? path.join(iconDir, `sagaro-rules-${size}.png`);
  if (brandDir && brandName[size]) {
    fs.copyFileSync(path.join(brandDir, brandName[size]), target);
    continue;
  }
  const sized = svg.replace('width="1024" height="1024"', `width="${size}" height="${size}"`);
  await page.setViewportSize({ width: size, height: size });
  await page.setContent(`<!doctype html><html><head><style>html,body{margin:0;background:transparent}svg{display:block}</style></head><body>${sized}</body></html>`);
  await page.locator('svg').screenshot({ path: target, omitBackground: true });
}

const img = (size, zoom = 1) =>
  `<figure><img src="data:image/png;base64,${fs.readFileSync(path.join(iconDir, `sagaro-rules-${size}.png`)).toString('base64')}" width="${size * zoom}" height="${size * zoom}" style="image-rendering:${zoom > 1 ? 'pixelated' : 'auto'}"><figcaption>${size} px${zoom > 1 ? ` &times;${zoom}` : ''}</figcaption></figure>`;
const row = (bg, fg) => `
  <section style="background:${bg};color:${fg}">
    <div class="sizes">${[256, 128, 64, 48, 32, 16].map(s => img(s)).join('')}</div>
    <div class="sizes">${img(48, 4)}${img(32, 4)}${img(16, 8)}</div>
  </section>`;
await page.setViewportSize({ width: 1200, height: 800 });
await page.setContent(`<!doctype html><html><head><style>
  body{margin:0;font-family:Georgia,serif}
  section{padding:32px 40px}
  .sizes{display:flex;align-items:flex-end;gap:40px;margin-bottom:28px}
  figure{margin:0;display:flex;flex-direction:column;align-items:center;gap:10px}
  figcaption{font:13px ui-monospace,Consolas,monospace;opacity:.8}
  h1{margin:0;padding:28px 40px 0;font-size:26px;background:#F4EFE5;color:#34495A}
  h1 i{font-weight:normal}
</style></head><body>
  <h1>Sagaro Rules. <i>icon, fig. 1</i></h1>
  ${row('#F4EFE5', '#34495A')}
  ${row('#1E1E1E', '#F4EFE5')}
</body></html>`);
await page.waitForLoadState('networkidle');
await page.screenshot({ path: path.join(iconDir, 'contact-sheet.png'), fullPage: true });
await browser.close();
console.log(`${brandDir ? 'Copied the brand PNGs, rendered the rest' : `Rendered ${sizes.length} PNGs`} and drew contact-sheet.png in ${iconDir}`);
