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
