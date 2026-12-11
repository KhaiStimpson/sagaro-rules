# Sagaro Rules icon

The Sagaro Rules product icon: the Sagaro kelpie head, giving eye to a rust **set square**, on a **heather** tile.

![Contact sheet: every size on cream and on charcoal](contact-sheet.png)

## What it is

Every Sagaro product icon is the same kelpie head crop, staring at one small rust symbol on a tile colour of its own. The symbol is "the finding" for that product.

| | |
|---|---|
| Symbol | A drafting set square: a 45° right triangle with a triangular cut-out and two tick marks on its upright edge. Rust `#A4513B`, flat, no outline. |
| Why a set square | Rules are about the code being *square*: a team's standards, drawn once and then used to check every line against. A set square is the drafting tool you check a right angle with, so it reads as "checked against the rule" without being a tick or a warning sign. The hypotenuse faces the kelpie, so its stare lands on the edge. |
| Tile colour | **Heather `#CDB9D6`**, a muted lilac. The other product tiles: Review `#C5D0AE`, Verdict `#EFE6D2`, PlanLens `#D9B77E`, QuerySense `#B4C9D8`, Scout `#E6B9AB`. |
| Coat, points | Slate `#34495A`, sand `#ECD9B8`, as on every Sagaro icon. |
| Size rule | 48 px and up use the full icon. At 16–32 px only the tile colour changes: the head is cropped closer and the symbol becomes the plain rust square, as on every other Sagaro product. |

The symbol is about 1.5× the size of the first product-icon drafts (200 units on the 1024 grid against 136), per the brand page's open fix.

## Files

| File | Use |
|---|---|
| `sagaro-rules.svg` | Full icon (1024 grid, rounded tile `rx=190`). A copy of the brand set's `sagaro-site/brand/icons/rules.svg`. |
| `sagaro-rules-small.svg` | 16–32 px variant: tile colour + plain rust square. A copy of `rules-small.svg`. |
| `sagaro-rules-{48,64,256,1024}.png` | Copies of the brand set's `rules-{size}.png`. |
| `sagaro-rules-{16,32}.png` | Copies of the brand set's `rules-small-{size}.png`: favicons, tool windows, the Error List. |
| `sagaro-rules-128.png` | VS Code Marketplace and the NuGet package icon (the package already points at this path). A copy of `rules-128.png`. |
| `sagaro-rules-200.png` | Visual Studio Marketplace / VSIX icon. Rendered here: the brand set has no 200 px size. |
| `extensions/claude/.claude-plugin/icon.png` | Claude Code plugin icon, 512 px. Rendered here: the brand set has no 512 px size. |
| `contact-sheet.png` | All sizes on cream and charcoal, with 16/32/48 px blown up so the pixels can be checked. |

The tile corners are transparent, so the icon sits on light and dark pages alike.

## Regenerate the PNGs

The icon is drawn once, in the Sagaro brand set (`sagaro-site/brand/icons/`). Don't redraw it here: copy the brand SVGs over the two `sagaro-rules*.svg` files, then copy the brand PNGs and render the two sizes the brand set lacks with headless Chromium:

```powershell
cd docs/site
npm install
npx playwright install chromium     # or set CHROMIUM_PATH to an existing chrome.exe
$env:SAGARO_BRAND_ICONS = 'C:\Dev\repos\sagaro-site\brand\icons'   # copy 16-1024 px from the brand set
npm run icons                       # renders 200 px and the 512 px plugin icon, redraws contact-sheet.png
```

Then look at `contact-sheet.png`: the set square should still read as a triangle with a hole at 48 px, and the rust square should be clear at 16 px.
