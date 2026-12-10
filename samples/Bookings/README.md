# Bookings: the Sagaro Rules dogfood app

**A small tour-booking system written the way our teams write C#, with the team's real coding standards as Sagaro rules and the violations a real codebase has.** We use it to find out whether the rule format can say what a team means, and the result is pinned by `tests/Sagaro.Rules.Samples.Tests`.

What went wrong or couldn't be said is under [Findings](#findings) below.

## The app

| Project | What's in it |
|---|---|
| `src/Bookings.Domain` | `Customer`, `Tour`, `Slot`, `Booking`, `Money`; `Result`/`Error` for expected failures; `IClock`; the `IsBlank()` wrapper (with `[NotNullWhen(false)]`). Has its own `.sagaro/rules/` (SR0030). |
| `src/Bookings.Application` | Handlers (`CreateBooking`, `CancelBooking`, `RegisterCustomer`, …) with `[LoggerMessage]` logging, repository and gateway abstractions. `Legacy/` is old code full of violations, used for the baseline. |
| `src/Bookings.Infrastructure` | EF Core `BookingsDbContext` and configurations (SQLite), a migration, a typed `HttpClient` payment gateway, a hastily written currency client, `SystemClock`. |
| `src/Bookings.Api` | ASP.NET Core controllers. |
| `tools/Bookings.Seed` | A console app that prints seed SQL. |

`Bookings.slnx` builds it all. It is not part of `SagaroRules.sln`: its planted errors (SR0011, SR0021) would fail `dotnet build SagaroRules.sln`. The sample uses the `samples/` wiring (Sagaro Rules from source, no central package management), so package versions are in each csproj.

## The rules

Repo rules are in [`.sagaro/rules/`](.sagaro/rules). This folder is the root for the Bookings projects because it's the nearest folder with a `.sagaro` (it shadows `samples/.sagaro`). The source of each rule is the team's .NET standards.

| Id | Kind | Enforces | Severity | Scope | Planted |
|---|---|---|---|---|---|
| SR0001 | ban (expression) | no `DateTime.UtcNow`; use `IClock` | warning | excludes `**/Migrations/**` | 1 (+1 in a migration, excluded) |
| SR0002 | ban | no `DateTime.Now` | warning | | 10 (9 in `Legacy/`, baselined) |
| SR0003 | ban | no `DateTimeOffset.UtcNow` | warning | excludes `**/SystemClock.cs` | 1 (+1 in `SystemClock`, excluded) |
| SR0004 | ban | no `DateTimeOffset.Now` | warning | | 1 |
| SR0010 | replace | `string.IsNullOrWhiteSpace(x)` → `x.IsBlank()` | info | | 3 |
| SR0011 | ban | no `new HttpClient()` | **error** | | 2 |
| SR0012 | ban | no `task.Result` (typed `Task<TResult>`) | warning | | 3 (+1 lookalike DTO `.Result`, not reported) |
| SR0013 | ban | no `task.Wait()` | warning | | 1 |
| SR0014 | replace (statement) | `if (x == null) throw new ArgumentNullException(nameof(x));` → `ArgumentNullException.ThrowIfNull(x);` | info | | 4 |
| SR0015 | replace (binary) | `x.Count() > 0` → `x.Any()` | warning; suggestion in `Legacy/` (`.editorconfig`) | | 4 (2 in `Legacy/`) |
| SR0016 | ban | no `Console.WriteLine(...)` | warning | excludes `tools/**` | 2 (+3 in `tools/`, excluded) |
| SR0020 | forbid | `Bookings.Domain` uses no `Microsoft.EntityFrameworkCore` / `Microsoft.AspNetCore` | warning | `projects: Bookings.Domain` | 1 leak (`[Owned]` on `Money`) = 2 diagnostics |
| SR0021 | require | every controller has `[Authorize]` or `[AllowAnonymous]` | **error** | | 1 (`PaymentWebhooksController`) |
| SR0030 | ban (statement), **project rule** in `src/Bookings.Domain/.sagaro/rules/` | no `throw new InvalidOperationException(...)` in the Domain; return a `Result` | warning | Domain only | 1 |

Conforming code sits next to every planted violation: `IsBlank()` and `ThrowIfNull` used correctly, `IClock` everywhere else, a typed `HttpClient`, controllers with `[Authorize]`/`[AllowAnonymous]`/`[Authorize(Policy = "staff")]`, a `throw` *expression* in `Result<T>.Value` (not a statement, so SR0030 leaves it alone), `Console.Error.WriteLine` in the tool.

Also here:

- [`.editorconfig`](.editorconfig) turns SR0015 down to `suggestion` in `src/Bookings.Application/Legacy/`.
- `.sagaro/baseline/SR0002.json` records the `Legacy/` `DateTime.Now` calls (made with `sagaro-rules baseline SR0002`).
- `.sagaro/dismissed.yaml` dismisses one discovery suggestion, with a reason.

## Expected diagnostics

`dotnet build Bookings.slnx` fails on purpose: SR0011 is an error in `Bookings.Application` and SR0021 in `Bookings.Api`, and the first one stops Infrastructure and Api compiling. To see every diagnostic in one go:

```powershell
dotnet build samples/Bookings/Bookings.slnx -p:BookingsVerify=true
```

`BookingsVerify` (see `Directory.Build.props`) turns SR0011 and SR0021 down to warnings through `verify.globalconfig`, so every project compiles, writes each project's diagnostics, info level included, to `obj/sagaro.sarif`, and turns off the shared compiler server (one started from another checkout can serve a stale `Sagaro.Rules.Core.dll`). `tests/Sagaro.Rules.Samples.Tests` runs exactly this and compares the SARIF with the table below (SARIF level `note` = info or suggestion).

| Rule | File | Line | Level |
|---|---|---|---|
| SR0001 | src/Bookings.Infrastructure/Persistence/BookingsDbContext.cs | 30 | warning |
| SR0002 | src/Bookings.Api/Controllers/SlotsController.cs | 27 | warning |
| SR0002 | src/Bookings.Application/Legacy/LegacyBookingReport.cs | 25, 44, 50, 58 | warning (baselined) |
| SR0002 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 23, 38 | warning (baselined) |
| SR0002 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 30, 43, 54 | warning (baselined) |
| SR0003 | src/Bookings.Application/Slots/SlotAvailabilityService.cs | 21 | warning |
| SR0004 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 20 | warning |
| SR0010 | src/Bookings.Application/Customers/RegisterCustomer.cs | 38 | note |
| SR0010 | src/Bookings.Domain/Customers/Customer.cs | 47 | note |
| SR0010 | src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs | 12 | note |
| SR0011 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 33 | error |
| SR0011 | src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs | 17 | error |
| SR0012 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 34 | warning |
| SR0012 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 36 | warning |
| SR0012 | src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs | 18 | warning |
| SR0013 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 55 | warning |
| SR0014 | src/Bookings.Application/Bookings/CancelBooking.cs | 23 | note |
| SR0014 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 13 | note |
| SR0014 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 26 | note |
| SR0014 | src/Bookings.Infrastructure/Payments/PaymentGatewayClient.cs | 25 | note |
| SR0015 | src/Bookings.Api/Controllers/CustomersController.cs | 36 | warning |
| SR0015 | src/Bookings.Application/Bookings/CreateBooking.cs | 45 | warning |
| SR0015 | src/Bookings.Application/Legacy/LegacyBookingReport.cs | 32, 64 | note (`.editorconfig`) |
| SR0016 | src/Bookings.Api/Controllers/BookingsController.cs | 36 | warning |
| SR0016 | src/Bookings.Application/Legacy/LegacyBookingReport.cs | 70 | warning |
| SR0020 | src/Bookings.Domain/Common/Money.cs | 1 (`using`), 6 (`[Owned]`) | warning |
| SR0021 | src/Bookings.Api/Controllers/PaymentWebhooksController.cs | 12 | error |
| SR0030 | src/Bookings.Domain/Bookings/Booking.cs | 100 | warning |

36 diagnostics in all; no SR9999. Not reported, on purpose: the migration's `DateTime.UtcNow`, `SystemClock`'s `DateTimeOffset.UtcNow`, the console tool's `Console.WriteLine`s, the payment DTO's own `Result` property, `Result<T>.Value`'s throw expression, and `.GetAwaiter().GetResult()` in `LegacyReminderJob` (no rule for it yet; see F1).

## Findings

What happened when the team's standards were written as rules. Each finding says what the team wanted, what happened (with evidence from this sample) and the engine change we suggest. No rule was weakened to hide a finding.

First written against the engine at `26be134` (expression patterns only), then re-checked after engine part 2 (`051c5aa`: statement, attribute, `require` and `forbid` rules). With part 2 every rule fires exactly where planted (the 36 diagnostics above, no SR9999). F1–F3 and F5 still hold on part 2; F6 and F7 are new. The CLI steps (`test`, `discover`, `baseline`, `fix-all`) are still to come.

### F1. One team rule became four rule files

**Wanted:** "Don't read the system clock; use `IClock`." One rule, one message, one id to turn down in legacy code.

**Happened:** a rule has exactly one `match`, so it's four files: SR0001 `DateTime.UtcNow`, SR0002 `DateTime.Now`, SR0003 `DateTimeOffset.UtcNow`, SR0004 `DateTimeOffset.Now`. That's four ids in the Error List, four lines in any `.editorconfig` override, four baselines and four docs pages, and a scope (excluding `SystemClock.cs`) has to be repeated on each rule that needs it. Our first draft had three files and missed `DateTimeOffset.Now`, which `LegacyRefundCalculator` uses; one rule with a list would have made the gap obvious.

Sync-over-async is the same: `.Result` and `.Wait()` are two rules (SR0012, SR0013), and `.GetAwaiter().GetResult()` would be a third.

**Suggest:** let `match` take a list of patterns that share the rule's id, message, severity and scope (for ban rules at least; a replace rule could pair each pattern with its own `replace`). The message can use placeholders that every pattern binds.

### F2. A typed placeholder only matches that exact type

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

**Wanted:** examples that read like the code they catch: `if (name == null) throw new ArgumentNullException(nameof(name));`, `bool any = bookings.Count() > 0;`.

**Happened:** the example runner makes an undeclared name a parameter only when its placeholder has a type. `$x$` (SR0014), `$source$` (SR0015) and the typed-by-accident `Task<TResult>` (SR0012) don't give it one it can use, so those examples are written as methods (`bool HasBookings(List<int> bookings) => bookings.Count() > 0;`). It works, but every rule author will hit "doesn't compile" first.

**Suggest:** when an undeclared name binds to an untyped placeholder, infer a type from how the snippet uses it, or fall back to `object` when that's enough to bind. At least say in the failure message that a typed placeholder or a method-shaped example fixes it.

### F4. An unsupported rule is reported once per project

**Happened** (before engine part 2)**:** while statement and binary patterns weren't supported, each such rule file got an SR9999 in every project (five copies of the same warnings in the `dotnet build` output). Normal for an analyzer, but a team with 30 projects sees 30 copies.

**Suggest:** nothing in the analyzer (Roslyn has no per-solution reporting). Make `sagaro-rules test` (and the IDE panels) the place a broken rule is reported once, and say in the SR9999 docs that it repeats per project.

### F5. Planted errors hide the rest of the solution

**Happened:** `dotnet build` stops at the first project with an error-severity diagnostic (SR0011 in `Bookings.Application`), so Infrastructure and Api never compile and their diagnostics never appear. That's the compiler, but it means one error rule hides every other rule's findings downstream. This sample needs `-p:BookingsVerify=true` (a global analyzer config that makes SR0011/SR0021 warnings) to see everything.

**Suggest:** the CLI should report across the solution regardless of severity (analyze each project's compilation itself rather than read a build), and the docs could suggest `warning` in rule files plus a CI-only `.globalconfig` for teams that want errors only in CI.

### F6. A custom `message` on `forbid` and `require` drops what was found

**Wanted:** the team's own wording ("configure persistence in Bookings.Infrastructure") *and* what the leak was.

**Happened:** without `message`, SR0020 says `Bookings.Domain must not use Microsoft.EntityFrameworkCore (OwnedAttribute)` and SR0021 names the controller. With a `message` the whole text is replaced, so both `Money.cs` diagnostics read the same and don't say which type leaked; SR0021 doesn't say which controller (the squiggle does, the Error List doesn't). Match rules can put `$placeholders$` in their message; these kinds have nothing to put in.

**Suggest:** built-in placeholders for `forbid` and `require` messages, e.g. `$project$`, `$namespace$`, `$symbol$` for `forbid`, and `$target$`, `$attributes$` for `require`. Or keep the generated sentence and append the rule's `message` as the "what to do instead".

### F7. `fix(bad) == good` fails for method-shaped examples with ordinary names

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
