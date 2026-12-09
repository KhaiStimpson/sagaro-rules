# Rule format v1

One rule per file in a `.sagaro/rules/` folder, named `<id>-<slug>.yaml`. The repo root's folder applies to every project; a project's own folder applies only to that project. The same id in both: the project's file wins.

```yaml
id: SR0001                     # required, SR0001–SR4999
title: Use IsBlank() instead of string.IsNullOrWhiteSpace   # defaults to the id
severity: warning              # error | warning | info | hidden (default warning)
message: "Use $value$.IsBlank()"   # optional; $placeholders$ are filled with the matched code
enabled: true                  # false switches the rule (or an inherited one with the same id) off
helpUrl: https://example.com/SR0001  # optional; shown as the diagnostic's help link

# Exactly one of match / require / forbid:
match: "string.IsNullOrWhiteSpace($value:string$)"   # expression, statement or attribute pattern
replace: "$value$.IsBlank()"   # optional: omit for a ban rule
usings:                        # namespaces the replacement needs; added only when missing
  - Contoso.Orders.Extensions

examples:                      # docs + tests: bad → exactly one diagnostic, good → none, fix(bad) == good
  bad: |
    if (string.IsNullOrWhiteSpace(name)) return;
  good: |
    if (name.IsBlank()) return;

scope:                         # optional
  include: ["src/**"]          # file globs, relative to the folder that holds .sagaro/
  exclude: ["**/Generated/**", "**/*.Designer.cs"]
  projects: ["Contoso.Domain*"]  # assembly-name globs
```

## Pattern kinds (`match`)

| Kind | Example |
|---|---|
| Expression | `string.IsNullOrWhiteSpace($value:string$)`, `System.DateTime.Now`, `new System.Net.Http.HttpClient()` |
| Statement (ends with `;` or is a block statement) | `if ($x$ == null) throw new System.ArgumentNullException($name$);` → `replace: "System.ArgumentNullException.ThrowIfNull($x$);"` |
| Attribute (in `[...]`) | `[System.Obsolete]` |

Placeholders: `$name$` (any expression) or `$name:Type$` (an expression of that type). The same name twice must bind to equivalent code.

## "Must have" rules (`require`)

```yaml
require:
  on: class                                   # class | method
  derivesFrom: Microsoft.AspNetCore.Mvc.ControllerBase   # optional filter
  withAttribute: Microsoft.AspNetCore.Mvc.ApiControllerAttribute  # optional filter
  anyAttribute:                               # the target must carry at least one
    - Microsoft.AspNetCore.Authorization.AuthorizeAttribute
    - Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute
```

## Layer rules (`forbid`)

```yaml
forbid:
  namespaces: [Microsoft.EntityFrameworkCore]   # any use of a type/member in these namespaces (or below)
scope:
  projects: ["Contoso.Domain*"]
```

## YAML subset

The engine ships with no dependencies, so it reads a YAML subset: `key: value` scalars (plain, `"double"` or `'single'` quoted), `|` block scalars, `- item` lists and `[a, b]` flow lists, and one level of nested maps (`examples`, `scope`, `require`, `forbid`). Comments start with `#`. Unknown keys are reported (SR9999, as a warning in the message) but don't stop the rule loading.

Editors get autocomplete and validation from [`schema/sagaro-rule.schema.json`](../schema/sagaro-rule.schema.json).

## Details the engine pins down

These were left open by the spec above; the engine (v1, part 1) settles them like this.

- **Keys and severities are case-sensitive**, as in the schema: `helpUrl`, not `HelpUrl` (a misspelt key is an unknown-key warning that suggests the right one), and `severity` is exactly one of `error`, `warning`, `info`, `hidden`. The id is upper-cased, so `sr0001` still works.
- **Double-quoted strings use YAML escapes** (`\\`, `\"`, `\n`, `\t`, `\uXXXX`), like every YAML tool, so a backslash in a pattern is written `\\` (or use single quotes, where `''` is a quote and nothing else is special). Plain values that start with `@`, a backtick, `&`, `*`, `!` or `%`, or contain `: ` must be quoted. `>` folded blocks, `{...}` maps, multi-line `[...]` lists and a third level of nesting are not supported and are reported.
- **Lists** (`usings`, `scope.*`, `require.anyAttribute`, `forbid.namespaces`) also accept a single value: `usings: Contoso.Extensions`.
- **A file that only switches a rule off** (`id` + `enabled: false`) needs no `match`/`require`/`forbid`.
- **Problems.** Unknown keys and an unusable `helpUrl` are warnings: the rule still loads. Everything else (missing id, id outside SR0001–SR4999, the same id claimed by two files at the same layer, bad YAML, unknown severity, none or more than one of match/require/forbid, a bad glob, a pattern or `replace` that isn't valid C#, a placeholder used in `replace` or `message` that `match` doesn't bind) stops the rule, and a broken project rule does not fall back to the repo rule with its id. The schema is stricter in one place: it rejects unknown keys outright, so editors flag them.
- **Globs**: `*` is any characters within one folder or file name, `**` (a whole path segment) any number of folders, `?` one character; matching ignores case and treats `\` as `/`. A glob without `/` matches only at the top level (`*.cs` is files directly in the folder; write `**/*.cs` for any depth). Absolute paths, `..`, `[ ]`, `{ }` and `!` are rejected. A file outside the folder that holds `.sagaro/` never matches `include`. `projects` globs match the project's assembly name; when the assembly name is unknown, a rule with `projects` doesn't run.
- **Examples as tests**: statements are wrapped in a method of a generated class with `using System;` and the rule's `usings`; member declarations go in a class; type declarations are used as they are. A name the bad example uses without declaring becomes a parameter of that method when the pattern gives its type (`name` bound to `$value:string$` is a `string`), so `if (string.IsNullOrWhiteSpace(name)) return;` works as written. The good example doesn't have to compile (it only must not be flagged); a bad example that doesn't compile is reported with the compiler's error when it produces no finding. `fix(bad) == good` compares code ignoring whitespace and comments.
- **Not yet enforced**: statement and attribute patterns, `require` and `forbid` are parsed and validated, but this engine version doesn't run them yet (a statement or attribute `match` is reported as not supported yet).
