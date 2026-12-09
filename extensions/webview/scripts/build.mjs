// Bundles the webview into dist/webview.js + dist/webview.css (what the extensions ship), and the
// dev harness into dev/dist/dev.js + dev.css (mock host included; never shipped).
import { build } from "esbuild";

const shared = {
  bundle: true,
  format: "iife",
  target: ["chrome120"],
  jsx: "automatic",
  jsxImportSource: "preact",
  legalComments: "none",
  logLevel: "info",
  loader: { ".css": "css" },
};

await Promise.all([
  build({
    ...shared,
    entryPoints: { webview: "src/main.tsx" },
    outdir: "dist",
    minify: true,
    sourcemap: "linked",
  }),
  build({
    ...shared,
    entryPoints: { dev: "src/dev/devMain.tsx" },
    outdir: "dev/dist",
    minify: false,
    sourcemap: "inline",
  }),
]);
