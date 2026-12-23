# Sagaro.Rules.Essentials

A [rule pack](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/packs.md) for [Sagaro Rules](https://github.com/KhaiStimpson/sagaro-rules): five rules most .NET repos want, as warnings in `dotnet build` and the IDE. It holds YAML files and no code.

| Id | Reports | Default |
|---|---|---|
| [SR5000](#sr5000) | Reading the system clock: `DateTime.Now`, `UtcNow` and `Today`, `DateTimeOffset.Now` and `UtcNow` | warning |
| [SR5010](#sr5010) | `Thread.Sleep` | warning |
| [SR5011](#sr5011) | Blocking on a task: `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` | warning |
| [SR5020](#sr5020) | `new HttpClient(...)` | warning |
| [SR5030](#sr5030) | `Console.Write` and `Console.WriteLine` | off |

## Install

Reference both packages in the root `Directory.Build.props`. The pack needs `Sagaro.Rules` 0.2.0 or later:

```xml
<ItemGroup>
  <PackageReference Include="Sagaro.Rules" Version="0.2.0" PrivateAssets="all" />
  <PackageReference Include="Sagaro.Rules.Essentials" Version="0.2.0" PrivateAssets="all" />
</ItemGroup>
```

In a repo that already breaks some of the rules, `sagaro-rules baseline --all` records today's findings, so the build only reports new ones.

To make new findings fail the build, name the rules in the same `Directory.Build.props`. Baselined findings don't fail it (from `Sagaro.Rules` 0.2.1):

```xml
<PropertyGroup>
  <WarningsAsErrors>$(WarningsAsErrors);SR5000;SR5010;SR5011;SR5020;SR5030</WarningsAsErrors>
</PropertyGroup>
```

## What it checks

- **Test code is left out**: every file under a folder named `test`, `tests`, `*.Test`, `*.Tests`, `*.UnitTests` and so on.
- **Generated code is left out**, as with every Sagaro rule.
- **Console programs, samples and benchmarks are checked.** Turn a rule off where it doesn't fit, in `.editorconfig`:

  ```ini
  [benchmarks/**.cs]
  dotnet_diagnostic.SR5011.severity = none
  ```

  `WarningsAsErrors` wins over this. If a rule is off in some folders and an error elsewhere, set `severity = error` in `.editorconfig` too, instead of naming it in `WarningsAsErrors`.

- To allow one line, use `#pragma warning disable SR5011` with the reason in a comment.
- To switch a rule off or replace it for the whole repo, see [Change what a pack does](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/packs.md#change-what-a-pack-does). To check tests too, replace the rule with a copy that has no `scope`.

## Rules

### SR5000

**Don't read the system clock.** Code that reads it can't be tested at a chosen time. Inject a `TimeProvider` and call `GetUtcNow()` or `GetLocalNow()`, or take the time as a parameter. To measure how long something took, use `Stopwatch` or `TimeProvider.GetTimestamp()`.

`TimeProvider` is part of .NET 8 and later. On .NET Framework 4.6.2+ and .NET Standard 2.0, either:

- take the time as a parameter (a `DateTimeOffset`, or a `Func<DateTimeOffset>` when the code needs it more than once), which needs no package, or
- reference [`Microsoft.Bcl.TimeProvider`](https://www.nuget.org/packages/Microsoft.Bcl.TimeProvider), which adds the same type.

Something at the edge of the app still has to read the clock. With a `Func<DateTimeOffset>`, that is one line with a `#pragma`.

### SR5010

**Don't block a thread with `Thread.Sleep`.** Await `Task.Delay`, or better, wait for the event itself. Code that can't be async, such as a short retry on the clipboard, can suppress it with a reason.

### SR5011

**Don't block on a task.** It ties up a thread and can deadlock where there is a synchronization context (WPF, WinForms, WinUI, classic ASP.NET). Make the method async and await the task.

- **It also reports `.Result` on a task that has already finished**, such as after `if (task.IsCompletedSuccessfully)` or inside `ContinueWith`. That doesn't block, but a rule can't tell. Await the task where you can, and suppress the line where you can't.
- It doesn't report `ValueTask<T>.Result`, `Task.WaitAll` or `Task.WaitAny`. `GetAwaiter().GetResult()` is reported on any awaitable.

### SR5020

**Don't create an `HttpClient`.** A client per call uses up sockets, and one kept forever misses DNS changes. Inject an `HttpClient`, or get one from `IHttpClientFactory` ([`Microsoft.Extensions.Http`](https://www.nuget.org/packages/Microsoft.Extensions.Http), which also supports .NET Framework and .NET Standard 2.0). An app without dependency injection can create its one shared client in one place and suppress the rule there.

### SR5030

**Don't write to the console.** Off by default, because console apps do. In a desktop app or service, where nobody sees the output, switch it on for the repo or for one project with `.sagaro/rules/SR5030-on.yaml`:

```yaml
id: SR5030
enabled: true
```

It covers `Write` and `WriteLine`, not `Console.Out` or `Console.Error`.
