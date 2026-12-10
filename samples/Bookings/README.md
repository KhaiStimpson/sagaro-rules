# Bookings: the Sagaro Rules dogfood app

**A small tour-booking system written the way our teams write C#, with the team's real coding standards as Sagaro rules and the violations a real codebase has.** We use it to find out whether the rule format can say what a team means, and the result is pinned by `tests/Sagaro.Rules.Samples.Tests`.

What went wrong or couldn't be said, and what was fixed, is in [FINDINGS.md](FINDINGS.md).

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
| SR0001 | ban, four patterns | no `DateTime.Now`/`UtcNow`, `DateTimeOffset.Now`/`UtcNow`; use `IClock` | warning | excludes `**/Migrations/**`, `**/SystemClock.cs` | 13 (10 in `Legacy/`, baselined; +1 in a migration and +1 in `SystemClock`, excluded) |
| SR0010 | replace | `string.IsNullOrWhiteSpace(x)` → `x.IsBlank()` | info | | 3 |
| SR0011 | ban | no `new HttpClient()` | **error** | | 2 |
| SR0012 | ban, three patterns | no `.Result` on a `Task<T>`, `.Wait()` or `.GetAwaiter().GetResult()` on a task | warning | | 6 (+1 lookalike DTO `.Result`, not reported) |
| SR0014 | replace (statement) | `if (x == null) throw new ArgumentNullException(nameof(x));` → `ArgumentNullException.ThrowIfNull(x);` | info | | 4 |
| SR0015 | replace (binary) | `x.Count() > 0` → `x.Any()` | warning; suggestion in `Legacy/` (`.editorconfig`) | | 4 (2 in `Legacy/`) |
| SR0016 | ban | no `Console.WriteLine(...)` | warning | excludes `tools/**` | 2 (+3 in `tools/`, excluded) |
| SR0020 | forbid (message names the leak), with examples | `Bookings.Domain` uses no `Microsoft.EntityFrameworkCore` / `Microsoft.AspNetCore` | warning | `projects: Bookings.Domain` | 1 leak (`[Owned]` on `Money`) = 2 diagnostics |
| SR0021 | require, with examples | every controller has `[Authorize]` or `[AllowAnonymous]` | **error** | | 1 (`PaymentWebhooksController`) |
| SR0030 | ban (statement), **project rule** in `src/Bookings.Domain/.sagaro/rules/` | no `throw new InvalidOperationException(...)` in the Domain; return a `Result` | warning | Domain only | 1 |

Conforming code sits next to every planted violation: `IsBlank()` and `ThrowIfNull` used correctly, `IClock` everywhere else, a typed `HttpClient`, controllers with `[Authorize]`/`[AllowAnonymous]`/`[Authorize(Policy = "staff")]`, a `throw` *expression* in `Result<T>.Value` (not a statement, so SR0030 leaves it alone), `Console.Error.WriteLine` in the tool. `StringExtensions` also has an `EqualsIgnoreCase()` wrapper that newer code bypasses with `string.Equals(..., OrdinalIgnoreCase)`; discovery doesn't find it (FINDINGS F8).

Also here:

- [`.editorconfig`](.editorconfig) turns SR0015 down to `suggestion` in `src/Bookings.Application/Legacy/`.
- [`.sagaro/baseline/SR0001.json`](.sagaro/baseline/SR0001.json) baselines the 10 clock reads in `Legacy/`: they're reported as hidden. `sagaro-rules baseline SR0001` recorded all 13; the 3 outside `Legacy/` (newer code the team wants fixed, not hidden) were removed from the file by hand, since a baseline can't be limited to a folder (FINDINGS F9).
- [`.sagaro/dismissed.yaml`](.sagaro/dismissed.yaml) dismisses discovery's one suggestion ("use `string.Empty` instead of `""`"), with the reason.

## Expected diagnostics

`dotnet build Bookings.slnx` fails on purpose: SR0011 is an error in `Bookings.Application` and SR0021 in `Bookings.Api`, and the first one stops Infrastructure and Api compiling. To see every diagnostic in one go:

```powershell
dotnet build samples/Bookings/Bookings.slnx -p:BookingsVerify=true
```

`BookingsVerify` (see `Directory.Build.props`) turns SR0011 and SR0021 down to warnings through `verify.globalconfig`, so every project compiles, writes each project's diagnostics, info level included, to `obj/sagaro.sarif`, and turns off the shared compiler server (one started from another checkout can serve a stale `Sagaro.Rules.Core.dll`). `tests/Sagaro.Rules.Samples.Tests` runs exactly this and compares the SARIF with the table below (SARIF level `note` = info or suggestion).

| Rule | File | Line | Level |
|---|---|---|---|
| SR0001 | src/Bookings.Infrastructure/Persistence/BookingsDbContext.cs | 30 | warning |
| SR0001 | src/Bookings.Api/Controllers/SlotsController.cs | 27 | warning |
| SR0001 | src/Bookings.Application/Legacy/LegacyBookingReport.cs | 25, 44, 50, 58 | hidden (baselined) |
| SR0001 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 20, 23, 38 | hidden (baselined) |
| SR0001 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 30, 43, 54 | hidden (baselined) |
| SR0001 | src/Bookings.Application/Slots/SlotAvailabilityService.cs | 21 | warning |
| SR0010 | src/Bookings.Application/Customers/RegisterCustomer.cs | 38 | note |
| SR0010 | src/Bookings.Domain/Customers/Customer.cs | 47 | note |
| SR0010 | src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs | 12 | note |
| SR0011 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 33 | error |
| SR0011 | src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs | 17 | error |
| SR0012 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 34 (`.Result`), 41 (`Task<string>.Wait()`) | warning |
| SR0012 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 36 (`.Result`), 48 (`.GetAwaiter().GetResult()`), 55 (`.Wait()`) | warning |
| SR0012 | src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs | 18 | warning |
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

38 diagnostics in all: 28 reported and 10 hidden by the baseline (hidden ones aren't in the SARIF); no SR9999. Not reported, on purpose: the migration's `DateTime.UtcNow`, `SystemClock`'s `DateTimeOffset.UtcNow`, the console tool's `Console.WriteLine`s, the payment DTO's own `Result` property and `Result<T>.Value`'s throw expression.

## The CLI on this sample

Real output of each command, run from `samples/Bookings` with the CLI built from `src/Sagaro.Rules.Cli`, is saved in [`cli-output/`](cli-output):

| Command | Output | What it showed |
|---|---|---|
| `sagaro-rules test` | [test.txt](cli-output/test.txt) | All 10 rules pass their examples, including the `forbid` and `require` examples (run with each project's references). |
| `sagaro-rules discover` | [discover.txt](cli-output/discover.txt) | One suggestion: use `string.Empty` instead of `""` (83% of 6 uses). Every other convention the heuristics look for is already a rule here. |
| `sagaro-rules discover --dismiss <id> --reason "..."` | [discover-dismiss.txt](cli-output/discover-dismiss.txt), [discover-after-dismiss.txt](cli-output/discover-after-dismiss.txt) | Written to `.sagaro/dismissed.yaml`; the next `discover` finds nothing new. |
| `sagaro-rules baseline SR0001` | [baseline.txt](cli-output/baseline.txt) | Recorded 13 violations in 6 files; trimmed to the 10 in `Legacy/` (F9). |
| `sagaro-rules baseline status` | [baseline-status.txt](cli-output/baseline-status.txt) | 10 of 10 remain; the 3 outside `Legacy/` are reported as not baselined. |
| `sagaro-rules fix-all --dry-run` | [fix-all-dry-run.txt](cli-output/fix-all-dry-run.txt) | 11 fixes in 10 files: SR0010 ×3, SR0014 ×4, SR0015 ×4, as a unified diff. |

An excerpt of the dry run:

```diff
Would make 11 fixes in 10 files (dry run: nothing was changed).

  SR0010: 3 fixes
  SR0014: 4 fixes
  SR0015: 4 fixes

--- a/src/Bookings.Application/Bookings/CancelBooking.cs
+++ b/src/Bookings.Application/Bookings/CancelBooking.cs
@@ -20,10 +20,7 @@
     public async Task<Result<CancelBookingResult>> HandleAsync(CancelBookingCommand command, CancellationToken cancellationToken)
     {
-        if (command == null)
-        {
-            throw new ArgumentNullException(nameof(command));
-        }
+        ArgumentNullException.ThrowIfNull(command);
 
--- a/src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs
+++ b/src/Bookings.Infrastructure/Rates/CurrencyRatesClient.cs
@@ -1,4 +1,5 @@
 using System.Globalization;
+using Bookings.Domain.Common;
 
 namespace Bookings.Infrastructure.Rates;
@@ -9,7 +10,7 @@
     public decimal GetRate(string from, string to)
     {
-        if (string.IsNullOrWhiteSpace(from) || from == to)
+        if (from.IsBlank() || from == to)
         {
```