// Builds the Sagaro Rules docs into a static site: docs/diagnostics/*.md and docs/rules/**/*.md
// become docs/site/dist/**/*.html with the Sagaro look (sagaro.css). No framework: marked + a template.
// Usage (from docs/site): npm install && npm run build
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { Marked } from 'marked';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '../..');
const dist = path.join(here, 'dist');
const github = 'https://github.com/KhaiStimpson/sagaro-rules/blob/main/';

// Source (repo-relative, forward slashes) → output (dist-relative).
const pages = new Map();
const add = (folder, map) => {
  for (const name of fs.readdirSync(path.join(repo, folder)).filter(f => f.endsWith('.md')).sort()) {
    pages.set(`${folder}/${name}`, map(name));
  }
};
add('docs/diagnostics', name => (name === 'README.md' ? 'index.html' : name.replace(/\.md$/, '.html')));
add('docs/rules', name => (name === 'README.md' ? 'rules/index.html' : `rules/${name.replace(/\.md$/, '.html')}`));
add('docs/rules/examples', name => `rules/${name.replace(/\.md$/, '.html')}`);

/** A link in `source` (repo-relative) to where it should point from `output` (dist-relative). */
function rewrite(href, source, output) {
  let target;
  if (href.startsWith(github)) {
    target = href.slice(github.length);
  } else if (/^[a-z][a-z0-9+.-]*:/i.test(href) || href.startsWith('#')) {
    return href;
  } else {
    target = path.posix.normalize(path.posix.join(path.posix.dirname(source), href));
  }

  const [file, hash] = target.split('#');
  const built = pages.get(file);
  if (!built) {
    return github + target; // not part of the site (design.md, rule-format.md, ...): link to GitHub
  }

  const relative = path.posix.relative(path.posix.dirname(output), built) || path.posix.basename(built);
  return relative + (hash ? `#${hash}` : '');
}

const escapeHtml = s => s.replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);

function template({ title, body, output }) {
  const root = path.posix.relative(path.posix.dirname(output), '.') || '.';
  const href = p => `${root}/${p}`;
  return `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>${escapeHtml(title)} · Sagaro Rules</title>
<link rel="icon" href="${href('favicon.png')}">
<link rel="stylesheet" href="${href('sagaro.css')}">
</head>
<body>
<header class="masthead">
  <a class="wordmark" href="${href('index.html')}">Sagaro Rules<span class="stop" aria-hidden="true"></span></a>
  <nav aria-label="Docs"><a href="${href('index.html')}">diagnostics</a><a href="${href('rules/index.html')}">rule pages</a></nav>
</header>
<main>
<article>
${body}
</article>
</main>
<footer class="colophon">fig. ${escapeHtml(title.split(':')[0])} &middot; <em>Plain answers first, the evidence one click away.</em></footer>
</body>
</html>
`;
}

fs.rmSync(dist, { recursive: true, force: true });
for (const [source, output] of pages) {
  const markdown = fs.readFileSync(path.join(repo, source), 'utf8');
  const marked = new Marked({ gfm: true });
  marked.use({
    walkTokens(token) {
      if (token.type === 'link' && token.href) {
        token.href = rewrite(token.href, source, output);
      }
    },
  });

  let body = marked.parse(markdown);
  // The plain answer: the first paragraph after the title.
  body = body.replace(/(<\/h1>\s*)<p>/, '$1<p class="answer">');
  body = body.replace(/<table>/g, '<div class="table-wrap"><table>').replace(/<\/table>/g, '</table></div>');
  const title = (markdown.match(/^# (.+)$/m)?.[1] ?? path.basename(source, '.md')).replace(/\\(.)/g, '$1');

  const file = path.join(dist, output);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, template({ title, body, output }));
}

fs.copyFileSync(path.join(here, 'sagaro.css'), path.join(dist, 'sagaro.css'));
fs.copyFileSync(path.join(repo, 'assets/icon/sagaro-rules-32.png'), path.join(dist, 'favicon.png'));
console.log(`Built ${pages.size} pages into ${path.relative(repo, dist)}`);
