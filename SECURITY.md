# Security policy

## Reporting a vulnerability

Please **don't open a public issue** for security problems. Report them privately through GitHub's
[private vulnerability reporting](https://github.com/KhaiStimpson/sagaro-rules/security/advisories/new) instead.

Include what you found, how to reproduce it, and what an attacker could do with it. You'll get a reply within a week,
and a fix or a plan once the report is confirmed.

## Scope

Of most interest:

- The PR bot (`src/Sagaro.Rules.PrBot`): webhook signature checks, GitHub App key handling, anything that lets a comment run code or write outside the rules folder.
- Rule files: a rule file that makes the analyzer or CLI run code, read files outside the repo, or hang the build.
- The IDE extensions and the `serve` protocol: anything that lets a workspace or webview do more than edit rule files.

## Supported versions

Only the latest release gets security fixes.
