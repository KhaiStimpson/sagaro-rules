# Docs site

**The Markdown in `docs/diagnostics/` and `docs/rules/` renders on GitHub as it is. This folder builds the same pages into a small static site with the Sagaro look, for hosting later.**

```powershell
cd docs/site
npm install
npm run build          # docs/site/dist/*.html (gitignored)
```

- `build.mjs`: Node, no framework. `marked` turns each page into HTML inside one template; links between built pages become site links, links to anything else (design.md, rule-format.md) go to GitHub. The first paragraph after the title is the plain answer and gets the rust square.
- `sagaro.css`: cream paper, slate ink, Georgia headlines, rust only for marks, rules and link underlines; charcoal in dark mode. Contrast notes are at the top of the file.
- `npm run screenshots` (needs `npx playwright install chromium`, or `CHROMIUM_PATH` set to a Chromium/Chrome): rebuilds, then writes the SR9999 page and a generated rule page, light and dark, into `screenshots/` (not committed).
- `npm run icons`: re-renders `assets/icon/` (see [its README](../../assets/icon/README.md)).
