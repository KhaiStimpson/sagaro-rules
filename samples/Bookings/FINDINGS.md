# Bookings: findings

What happened when the team's standards were written as rules (see [README.md](README.md) for the app and its rules). Each finding says what the team wanted, what happened (with evidence from this sample) and the engine change we suggest. No rule was weakened to hide a finding.

First written against the engine at `26be134` (expression patterns only), then re-checked after engine part 2 (`051c5aa`: statement, attribute, `require` and `forbid` rules). With part 2 every rule fires exactly where planted (36 diagnostics then, no SR9999). F1–F3 and F5 still held on part 2; F6 and F7 were new. F1, F2, F4, F6 and F7 have since been fixed in the engine (each finding says where); F3 and F5 are open. The rule ids and line numbers in the evidence below are as they were when each finding was written; the current rules and the 38 expected diagnostics are in the README.

### F1. One team rule became four rule files

**Status: fixed** in `4778404` (`match` can be a list). SR0001–SR0004 are now one rule, SR0001, with four patterns; SR0012 and SR0013 are one rule, SR0012, with `.Result`, `.Wait()` and now `.GetAwaiter().GetResult()`. The scope exclusions differed per rule (`**/Migrations/**` on the `DateTime.UtcNow` rule, `**/SystemClock.cs` on the `DateTimeOffset.UtcNow` one); the merged rule excludes both for every pattern, which is what the team meant: the migration seed and `SystemClock` are allowed to read the clock, whatever property they use. A per-pattern `replace` (pairing each pattern with its own replacement) was not added: a list shares one `replace`, and every pattern must bind its placeholders.

**Wanted:** "Don't read the system clock; use `IClock`." One rule, one message, one id to turn down in legacy code.

**Happened:** a rule has exactly one `match`, so it's four files: SR0001 `DateTime.UtcNow`, SR0002 `DateTime.Now`, SR0003 `DateTimeOffset.UtcNow`, SR0004 `DateTimeOffset.Now`. That's four ids in the Error List, four lines in any `.editorconfig` override, four baselines and four docs pages, and a scope (excluding `SystemClock.cs`) has to be repeated on each rule that needs it. Our first draft had three files and missed `DateTimeOffset.Now`, which `LegacyRefundCalculator` uses; one rule with a list would have made the gap obvious.

Sync-over-async is the same: `.Result` and `.Wait()` are two rules (SR0012, SR0013), and `.GetAwaiter().GetResult()` would be a third.

**Suggest:** let `match` take a list of patterns that share the rule's id, message, severity and scope (for ban rules at least; a replace rule could pair each pattern with its own `replace`). The message can use placeholders that every pattern binds.

### F2. A typed placeholder only matches that exact type

**Status: fixed** in `36b8d8a`. A typed placeholder matches by identity, reference or boxing conversion (derived types, interfaces, `Task<T>` for `Task`); `Task<>` / `IEnumerable<>` match any construction; a type that doesn't resolve is one SR9999 per rule per project. SR0012 now says `$task:System.Threading.Tasks.Task<>$.Result`, and `.Wait()` on a `Task<T>` (planted in `LegacyRefundCalculator.WarmRates`) is reported. Still open: an SR9999 when a typed member-access pattern can't bind at all (`Task` has no `Result`), and `ValueTask<T>`, which needs its own pattern in the list.

**Wanted:** "Don't block on a task": `.Result` on any `Task<T>`, `.Wait()` on any task, without flagging our own types that happen to have a `Result` member.

**Happened** (each variant of SR0012 built against this sample):

| `match` | Reported |
|---|---|
| `$task$.Result` | the 3 real hits **and** `charge.Result` in `PaymentGatewayClient.cs:42`, a string property of the payment provider's response DTO. An untyped receiver adds no constraint, because the symbol check substitutes the candidate's own receiver. |
| `$task:System.Threading.Tasks.Task$.Result` | **nothing, and no warning.** The constraint compares `OriginalDefinition`s for equality, so a `Task<int>` isn't a `Task`. |
| `$task:System.Threading.Tasks.Task<T>$.Result` (or `<TResult>`) | the 3 real hits only. This works by accident: `T` doesn't resolve, binds to an error type, and the original definition of `Task<error>` is `Task<TResult>`. Nothing documents it. SR0012 uses this form for now. |

SR0013 (`$task:System.Threading.Tasks.Task$.Wait()`) catches `Task.Wait()` but would silently miss `.Wait()` on a `Task<T>`. `ValueTask<T>.Result` needs yet another rule.

**Suggest:**
1. Match a type constraint by assignability: the bound expression's type, or one of its base types or interfaces, has the constraint's original definition. Then `$task:System.Threading.Tasks.Task$` covers `Task<T>`, and `$items:System.Collections.Generic.IEnumerable<T>$` covers lists.
2. A documented spelling for open generics (`Task<>`), instead of relying on an unresolved type argument.
3. SR9999 when a placeholder's type doesn't resolve, and when a typed member-access pattern can't bind at all (`Task` has no `Result`). Today such a rule loads and never fires.

### F3. Examples must be whole methods when placeholders are untyped

**Status: open.** Examples with untyped placeholders still need to be method-shaped. Left for the examples runner work (noted in `docs/design.md` §13).

**Wanted:** examples that read like the code they catch: `if (name == null) throw new ArgumentNullException(nameof(name));`, `bool any = bookings.Count() > 0;`.

**Happened:** the example runner makes an undeclared name a parameter only when its placeholder has a type. `$x$` (SR0014), `$source$` (SR0015) and the typed-by-accident `Task<TResult>` (SR0012) don't give it one it can use, so those examples are written as methods (`bool HasBookings(List<int> bookings) => bookings.Count() > 0;`). It works, but every rule author will hit "doesn't compile" first.

**Suggest:** when an undeclared name binds to an untyped placeholder, infer a type from how the snippet uses it, or fall back to `object` when that's enough to bind. At least say in the failure message that a typed placeholder or a method-shaped example fixes it.

### F4. An unsupported rule is reported once per project

**Status: fixed for tools** in `b8940a9`. The analyzer still reports a broken rule once per project (the IDE needs it there); `RuleLoadError.Key` (path, line, message) lets the CLI and IDE panels show it once, and `docs/diagnostics/SR9999.md` says it repeats.

**Happened** (before engine part 2)**:** while statement and binary patterns weren't supported, each such rule file got an SR9999 in every project (five copies of the same warnings in the `dotnet build` output). Normal for an analyzer, but a team with 30 projects sees 30 copies.

**Suggest:** nothing in the analyzer (Roslyn has no per-solution reporting). Make `sagaro-rules test` (and the IDE panels) the place a broken rule is reported once, and say in the SR9999 docs that it repeats per project.

### F5. Planted errors hide the rest of the solution

**Status: open.** A CLI concern (analyze each project's compilation regardless of severity); noted in `docs/design.md` §13.

**Happened:** `dotnet build` stops at the first project with an error-severity diagnostic (SR0011 in `Bookings.Application`), so Infrastructure and Api never compile and their diagnostics never appear. That's the compiler, but it means one error rule hides every other rule's findings downstream. This sample needs `-p:BookingsVerify=true` (a global analyzer config that makes SR0011/SR0021 warnings) to see everything.

**Suggest:** the CLI should report across the solution regardless of severity (analyze each project's compilation itself rather than read a build), and the docs could suggest `warning` in rule files plus a CI-only `.globalconfig` for teams that want errors only in CI.

### F6. A custom `message` on `forbid` and `require` drops what was found

**Status: fixed** in `e882166`. A `forbid` message can use `$symbol$`, `$namespace$` and `$project$`; a `require` message `$target$` and `$attributes$`. SR0020 and SR0021 use them.

**Wanted:** the team's own wording ("configure persistence in Bookings.Infrastructure") *and* what the leak was.

**Happened:** without `message`, SR0020 says `Bookings.Domain must not use Microsoft.EntityFrameworkCore (OwnedAttribute)` and SR0021 names the controller. With a `message` the whole text is replaced, so both `Money.cs` diagnostics read the same and don't say which type leaked; SR0021 doesn't say which controller (the squiggle does, the Error List doesn't). Match rules can put `$placeholders$` in their message; these kinds have nothing to put in.

**Suggest:** built-in placeholders for `forbid` and `require` messages, e.g. `$project$`, `$namespace$`, `$symbol$` for `forbid`, and `$target$`, `$attributes$` for `require`. Or keep the generated sentence and append the rule's `message` as the "what to do instead".

### F7. `fix(bad) == good` fails for method-shaped examples with ordinary names

**Status: fixed** in `3482fcd`. Root cause: `fix(bad) == good` compared with `SyntaxFactory.AreEquivalent`, which walks green nodes. The parser stored the local function's one-statement block body as a one-element list node, while the rewritten (fixed) tree stored the bare statement, so identical code compared unequal; whether the parser took that path depended on the snippet, hence the name-length pattern. The runner now compares token streams. SR0014 and SR0015's example tests run again.

**Happened:** SR0014 and SR0015 fail their example test with "Fixing the bad example doesn't give the good one", while the `fixed:` and `good:` lines it prints are identical. A minimal probe through `RuleExampleRunner.Run` (rule `$source$.Count() > 0` → `$source$.Any()`, `usings: System.Linq`, no extra sources):

| bad example (good is the same with `.Any()`) | Result |
|---|---|
| `bool M(List<int> b) => b.Count() > 0;` | passes |
| `bool HasBookings(List<int> b) => b.Count() > 0;` | **fails** |
| `bool M(List<int> bookings) => bookings.Count() > 0;` | **fails** |
| `bool M(List<int> source) => source.Count() > 0;` | **fails** |

The same rule with a statement-shaped example passes, and so does SR0010 (a statement example). The fix itself is right (the build's code fix and the printed text agree), so the suspect is the comparison or the tree the runner fixes: failing depends on how long the names are, which smells like a span from one tree being applied to another (`Fix` finds edits with a model of `compilation` but the wrapped tree for a method-shaped example may not be the exact tree in that compilation), or a replacement that prints the same but isn't structurally equivalent. `SameCode` compares only the compilation unit's members, so the difference is inside the class.

**Suggest:** a regression test in `RuleExampleRunnerTests` with the four rows above; check that `Runner.Fix` analyzes the same `SyntaxTree` instance it rewrites for member-shaped examples. `BookingsRuleExampleTests` skips SR0014 and SR0015 with this finding as the reason, rather than dropping them.

### Notes (no engine change)

- Generated code is skipped (`GeneratedCodeAnalysisFlags.None`), so EF's `*.Designer.cs` migration files are never analyzed. The migration's main file has no `<auto-generated>` header, so `scope.exclude: ["**/Migrations/**"]` is still needed. Worth a line in the docs.
- The `.editorconfig` override (SR0015 → suggestion in `Legacy/`) worked first time with a plain `[src/Bookings.Application/Legacy/**]` section.
- `scope.exclude` with a file glob (`**/SystemClock.cs`) is a natural way to say "the one place that may do X".
