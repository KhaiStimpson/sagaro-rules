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
| SR0001 | ban, four patterns | no `DateTime.Now`/`UtcNow`, `DateTimeOffset.Now`/`UtcNow`; use `IClock` | warning | excludes `**/Migrations/**`, `**/SystemClock.cs` | 13 (9 in `Legacy/`; +1 in a migration and +1 in `SystemClock`, excluded) |
| SR0010 | replace | `string.IsNullOrWhiteSpace(x)` → `x.IsBlank()` | info | | 3 |
| SR0011 | ban | no `new HttpClient()` | **error** | | 2 |
| SR0012 | ban, three patterns | no `.Result` on a `Task<T>`, `.Wait()` or `.GetAwaiter().GetResult()` on a task | warning | | 6 (+1 lookalike DTO `.Result`, not reported) |
| SR0014 | replace (statement) | `if (x == null) throw new ArgumentNullException(nameof(x));` → `ArgumentNullException.ThrowIfNull(x);` | info | | 4 |
| SR0015 | replace (binary) | `x.Count() > 0` → `x.Any()` | warning; suggestion in `Legacy/` (`.editorconfig`) | | 4 (2 in `Legacy/`) |
| SR0016 | ban | no `Console.WriteLine(...)` | warning | excludes `tools/**` | 2 (+3 in `tools/`, excluded) |
| SR0020 | forbid (message names the leak) | `Bookings.Domain` uses no `Microsoft.EntityFrameworkCore` / `Microsoft.AspNetCore` | warning | `projects: Bookings.Domain` | 1 leak (`[Owned]` on `Money`) = 2 diagnostics |
| SR0021 | require | every controller has `[Authorize]` or `[AllowAnonymous]` | **error** | | 1 (`PaymentWebhooksController`) |
| SR0030 | ban (statement), **project rule** in `src/Bookings.Domain/.sagaro/rules/` | no `throw new InvalidOperationException(...)` in the Domain; return a `Result` | warning | Domain only | 1 |

Conforming code sits next to every planted violation: `IsBlank()` and `ThrowIfNull` used correctly, `IClock` everywhere else, a typed `HttpClient`, controllers with `[Authorize]`/`[AllowAnonymous]`/`[Authorize(Policy = "staff")]`, a `throw` *expression* in `Result<T>.Value` (not a statement, so SR0030 leaves it alone), `Console.Error.WriteLine` in the tool.

Also here:

- [`.editorconfig`](.editorconfig) turns SR0015 down to `suggestion` in `src/Bookings.Application/Legacy/`.
- The `Legacy/` `DateTime.Now` calls are the ones to baseline (`sagaro-rules baseline SR0001`).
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
| SR0001 | src/Bookings.Api/Controllers/SlotsController.cs | 27 | warning |
| SR0001 | src/Bookings.Application/Legacy/LegacyBookingReport.cs | 25, 44, 50, 58 | warning |
| SR0001 | src/Bookings.Application/Legacy/LegacyRefundCalculator.cs | 20, 23, 38 | warning |
| SR0001 | src/Bookings.Application/Legacy/LegacyReminderJob.cs | 30, 43, 54 | warning |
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

38 diagnostics in all; no SR9999. Not reported, on purpose: the migration's `DateTime.UtcNow`, `SystemClock`'s `DateTimeOffset.UtcNow`, the console tool's `Console.WriteLine`s, the payment DTO's own `Result` property and `Result<T>.Value`'s throw expression.
