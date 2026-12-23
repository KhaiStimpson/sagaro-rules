# Rule format v1

One rule per file in a `.sagaro/rules/` folder, named `<id>-<slug>.yaml`. The repo root's folder applies to every project; a project's own folder applies only to that project. The same id in both: the project's file wins. A [rule pack](packs.md) brings more rules, which both can override.

```yaml
id: SR0001                     # required, SR0001–SR4999 (SR5000–SR8999 in a rule pack)
title: Use IsBlank() instead of string.IsNullOrWhiteSpace   # defaults to the id
severity: warning              # error | warning | info | hidden (default warning)
message: "Use $value$.IsBlank()"   # optional; $placeholders$ are filled with the matched code
enabled: true                  # false switches the rule (or an inherited one with the same id) off
helpUrl: https://example.com/SR0001  # optional; shown as the diagnostic's help link

# Exactly one of match / require / forbid:
match: "string.IsNullOrWhiteSpace($value:string$)"   # expression, statement or attribute pattern (or a list of them)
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

## Several patterns, one rule

`match` can be a list. Every pattern shares the rule's id, title, message, severity, scope and examples, so one team rule is one rule file, one id in the Error List and one line in `.editorconfig`:

```yaml
id: SR0001
title: "Don't read the system clock"
message: "Use IClock instead of reading the system clock"
match: [System.DateTime.Now, System.DateTime.UtcNow, System.DateTimeOffset.Now, System.DateTimeOffset.UtcNow]
scope:
  exclude: ["**/SystemClock.cs"]
```

A block list (`- pattern` lines) works too. In a `[a, b]` list, quote a pattern that contains a comma (`"System.Math.Round($value$, $digits$)"`); in a block list, quote one that starts with `[` (an attribute pattern). With a list:

- Code that more than one pattern matches is reported once (for the first pattern in the list).
- `replace` applies to every pattern, so each pattern must bind every placeholder `replace` uses and be the same kind as it (all expressions, all statements or all attributes). The same goes for placeholders in `message`. A problem names the pattern: `Pattern 2 of 'match' (...): ...`.
- `examples.bad` must still give exactly one finding: show one of the patterns.

## Pattern kinds (`match`)

| Kind | Example |
|---|---|
| Expression | `string.IsNullOrWhiteSpace($value:string$)`, `System.DateTime.Now`, `new System.Net.Http.HttpClient()`, `$s$?.Trim()`, `await $t$.ConfigureAwait(false)`, `$source$.Count() > 0`, `!string.IsNullOrEmpty($s$)`, `""`, `$x$ == null` |
| Statement (one, ending with `;` or a block) | `if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));` → `replace: "System.ArgumentNullException.ThrowIfNull($x$);"` |
| Attribute (one, in `[...]`) | `[System.Obsolete]`, `[System.Obsolete($message$)]` |

Placeholders: `$name$` (any expression) or `$name:Type$` (an expression of that type or one that converts to it; see below). The same name twice must bind to equivalent code. In a type position (`System.Linq.Enumerable.Empty<$T$>()`, `new System.Collections.Generic.List<$T$>()`) a placeholder binds a type. `replace` must be the same kind as `match`: an expression, one statement, or one attribute in brackets.

### How patterns match

Types and members in a pattern are matched by symbol, not by text: every call, member access, `new` and attribute in the pattern is bound at the candidate's position (with the placeholders' code plugged in) and must mean the same method, member, constructor or attribute. So `string.`, `String.`, `System.String.`, `using static` and aliases all match, and a lookalike type with the same name doesn't.

- **Typed placeholders** (`$task:System.Threading.Tasks.Task$`): the bound code's type must convert to the type by identity, reference or boxing conversion, so derived classes, implemented interfaces and boxed values count (`Task` covers `Task<T>`; `object` covers everything) but numeric and user-defined conversions don't (`$x:long$` doesn't take an `int`). Write the type's full name (or a keyword such as `string`); it is looked up in the project's references, not through the file's usings. An **open generic** (`System.Threading.Tasks.Task<>`, `System.Collections.Generic.IEnumerable<>`, `System.Collections.Generic.Dictionary<,>`) matches any construction of it, directly or through a base type or interface (`IEnumerable<>` covers `List<string>` and `int[]`). A closed one (`IEnumerable<int>`) must convert exactly. A type that doesn't resolve in a project is an SR9999 there, once per rule ("`$task:Task$` names a type that doesn't exist here: Task. Use the full name, e.g. System.Threading.Tasks.Task."), and the rule never fires in that project.
- **`?.`** A pattern written with `?.` (`$s$?.Trim()`) matches only `?.` code, and its replacement keeps the `?.` you write in `replace`. A pattern written with `.` matches `.` code, and also `a?.M()` when the rule has no `replace` (it still calls `M`, so a ban rule reports it); a replace rule only rewrites code that uses the same operator as its pattern.
- **Arguments** match by parameter, not position: `System.Math.Round($value$, $digits$)` matches `Math.Round(digits: 2, value: x)`, and `replace` gets each placeholder's own code. An optional parameter the pattern leaves out matches a call that leaves it out or passes its default value (`Log.Write($m$)` matches `Log.Write("a", level: 0)` but not `Log.Write("a", 2)`).
- **Target-typed `new()`** matches `new T()` patterns: `HttpClient c = new();` is `new System.Net.Http.HttpClient()`. (Not when the pattern's type has a placeholder type argument.)
- **Object initializers**: `new System.Net.Http.HttpClient()` also matches `new HttpClient { Timeout = t }` when the rule has no `replace`. A replace rule matches only code without an initializer, or with the one its pattern spells out.
- **Method groups**: a call pattern matches calls. To cover the method passed as a delegate too (`Action<int> pause = Thread.Sleep;`), add its bare name to the list: `match: [System.Threading.Thread.Sleep($time$), System.Threading.Thread.Sleep]`. The bare name covers every overload, and doesn't match calls.
- **Generics**: a pattern without type arguments matches calls with or without them (`$q$.Select($f$)` matches `q.Select<int, int>(f)`); a pattern with type arguments needs the call to write the same number.
- **Lambdas**: a placeholder can bind a whole lambda (`$list$.ForEach($action$)`). A lambda written in the pattern matches the same shape with any parameter names (`$q$.Select(x => x)` matches `items.Select(i => i)`, not `items.Select(i => k)`); code inside it is compared by structure, not by symbol. Locals a statement pattern declares work the same way.
- **Comparisons** also match the mirrored form: `$x$ == null` matches `null == x`, and `$s$.Count() > 0` matches `0 < s.Count()`. A pattern needs a fixed part: `$a$ + $b$` is rejected.
- **Constants**: where C# needs a compile-time constant (attribute arguments, `const` initializers, `case` labels and patterns, default parameter values, enum member values) a literal pattern (`""`) never matches, and a replace rule only fires when its replacement is a literal.
- **Statements**: a statement pattern matches one statement; `{ s; }` and `s` are the same body, and an `if` without `else` doesn't match one with an `else`. A pattern of several statements is rejected. Replacing a statement keeps its comments and indentation.
- **Attributes** match the attribute type in any spelling (`Obsolete`, `ObsoleteAttribute`, an alias, inside `[A, Obsolete]`). Without an argument list (`[System.Obsolete]`) any arguments match; with one (`[System.Obsolete()]`, `[System.Obsolete($message$)]`) the constructor and arguments must match, so `[System.Obsolete()]` → `[System.Obsolete("Use X")]` doesn't fire again on its own result.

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

- **Targets**: `on: class` checks class declarations (a partial class once, on its first part); `on: method` checks public, non-static, non-abstract ordinary methods.
- **`derivesFrom`** is transitive and sees through generic bases (`CrudController<T> : ControllerBase`) and interfaces; write the type without type arguments. With `derivesFrom`, abstract classes are skipped (their concrete subclasses are checked), and for `on: method` so are methods of abstract classes. For `on: method` it filters the method's class.
- **`withAttribute`** filters the target itself (the class, or the method).
- **`anyAttribute`**: names with or without the `Attribute` suffix; an attribute class derived from one counts (`[Admin] : AuthorizeAttribute`). A class counts the attributes it inherits from base classes (those whose `[AttributeUsage]` says `Inherited`, the default). A method counts its own, those on methods it overrides, and its class's, so `[Authorize]` on a controller covers all its actions.
- **Report**: on the class or method name, e.g. `OrdersController has neither [Authorize] nor [AllowAnonymous]. Add one (SR0010, SR0010-x.yaml)`, or the rule's `message`, which can use `$target$` (the class or method name) and `$attributes$` (`[Authorize] or [AllowAnonymous]`): `message: "$target$ needs $attributes$"`. Any other placeholder is an SR9999. The code fix offers "Add [X]" for each attribute in `anyAttribute` and adds its `using` when needed.

## Layer rules (`forbid`)

```yaml
forbid:
  namespaces: [Microsoft.EntityFrameworkCore]   # any use of a type/member in these namespaces (or below)
scope:
  projects: ["Contoso.Domain*"]
```

Every name that refers to a namespace, type or member in a forbidden namespace (or one below it, not one that merely starts with the same text) is reported: types in declarations (fields, parameters, base lists, generic arguments), member access, attributes, `typeof`, `using` directives (the directive once, and then each use), and extension method calls whose class is in the namespace. A dotted name (`Microsoft.EntityFrameworkCore.DbContext`) is one finding. `var` and locals of a forbidden type are not uses. Message: `Contoso.Domain must not use Microsoft.EntityFrameworkCore (DbContext). (SR0011, SR0011-x.yaml)`, or the rule's `message`, which can use `$symbol$` (the type or member used, `DbContext`), `$namespace$` (the forbidden namespace it is in) and `$project$` (the assembly name): `message: "$symbol$ is from $namespace$; map it in Infrastructure"`. Any other placeholder is an SR9999. There is no code fix.

## YAML subset

The engine ships with no dependencies, so it reads a YAML subset: `key: value` scalars (plain, `"double"` or `'single'` quoted), `|` block scalars, `- item` lists and `[a, b]` flow lists, and one level of nested maps (`examples`, `scope`, `require`, `forbid`). Comments start with `#`. Unknown keys are reported (SR9999, as a warning in the message) but don't stop the rule loading.

Editors get autocomplete and validation from [`schema/sagaro-rule.schema.json`](../schema/sagaro-rule.schema.json).
Rule files the tools write (the IDE extensions, the code action, `pr-scan --create`, the PR bot) start with its
modeline, so editors without a schema mapping for `.sagaro/rules` (notably Visual Studio 2026, whose YAML editor honours
nothing else) still get it; the "Created by" comment follows on line 2:

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json
# Created by Sagaro Rules
id: SR0004
```

## Details the engine pins down

These were left open by the spec above; the engine (v1, part 1) settles them like this.

- **Keys and severities are case-sensitive**, as in the schema: `helpUrl`, not `HelpUrl` (a misspelt key is an unknown-key warning that suggests the right one), and `severity` is exactly one of `error`, `warning`, `info`, `hidden`. The id is upper-cased, so `sr0001` still works.
- **Double-quoted strings use YAML escapes** (`\\`, `\"`, `\n`, `\t`, `\uXXXX`), like every YAML tool, so a backslash in a pattern is written `\\` (or use single quotes, where `''` is a quote and nothing else is special). Plain values that start with `@`, a backtick, `&`, `*`, `!` or `%`, or contain `: ` must be quoted. `>` folded blocks, `{...}` maps, multi-line `[...]` lists and a third level of nesting are not supported and are reported.
- **Lists** (`match`, `usings`, `scope.*`, `require.anyAttribute`, `forbid.namespaces`) also accept a single value: `usings: Contoso.Extensions`.
- **A file that only switches a rule off** (`id` + `enabled: false`) needs no `match`/`require`/`forbid`.
- **A file that only switches a rule on** has exactly `id` and `enabled: true`. The rule with that id in the next layer down that has one runs as written there, even if it says `enabled: false`. Any other key makes it an error, as does an id no lower layer has (for a rule pack's id: a warning, and only when the project references that pack). A file in the repo can't switch on a rule from the user store.
- **Problems.** Unknown keys and an unusable `helpUrl` are warnings: the rule still loads. Everything else (missing id, id outside SR0001–SR8999 (packs: outside SR5000–SR8999; the store: outside SR0001–SR4999), the same id claimed by two files at the same layer, bad YAML, unknown severity, none or more than one of match/require/forbid, a bad glob, a pattern or `replace` that isn't valid C#, a placeholder used in `replace` or `message` that `match` doesn't bind, or a `forbid`/`require` message placeholder that kind doesn't have) stops the rule, and a broken project rule does not fall back to the repo rule with its id. The schema is stricter in one place: it rejects unknown keys outright, so editors flag them.
- **Globs**: `*` is any characters within one folder or file name, `**` (a whole path segment) any number of folders, `?` one character; matching ignores case and treats `\` as `/`. A glob without `/` matches only at the top level (`*.cs` is files directly in the folder; write `**/*.cs` for any depth). Absolute paths, `..`, `[ ]`, `{ }` and `!` are rejected. A file outside the folder that holds `.sagaro/` never matches `include`. `projects` globs match the project's assembly name; when the assembly name is unknown, a rule with `projects` doesn't run.
- **Examples as tests** work for every rule kind (for `require` and `forbid`, write type or member declarations, e.g. a controller class without attributes as the bad example; the fix check applies to `replace` rules only). Statements are wrapped in a method of a generated class with `using System;` and the rule's `usings`; member declarations go in a class; type declarations are used as they are. A name the bad example uses without declaring becomes a parameter of that method when the pattern gives its type (`name` bound to `$value:string$` is a `string`), so `if (string.IsNullOrWhiteSpace(name)) return;` works as written. The good example doesn't have to compile (it only must not be flagged); a bad example that doesn't compile is reported with the compiler's error when it produces no finding. `fix(bad) == good` compares code ignoring whitespace and comments.
