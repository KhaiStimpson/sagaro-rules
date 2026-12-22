# Performance

**Short answer: Sagaro Rules costs about 0.2 ms per document to evaluate 15 rules, under 3% on a full `dotnet build` of
eShop, and a cached rule set costs one hash.** Loading a solution in the CLI or server is the slow part (6 s for eShop's
22 web projects), and that is MSBuild, not the rules.

Measured 2026-12-10 (design section 12, brief requirement).

## Machine and method

| | |
|---|---|
| Machine | AMD Ryzen 5 7600 (6 cores, 12 threads), 31 GB RAM, Windows 11 |
| .NET | Server/CLI on .NET 10 (SDK 10.0.403, Roslyn 5.12 workspaces); eShop builds with its own `global.json` (SDK 8.0.319) |
| Code | A temp copy of `C:\Dev\repos\eShop` (robocopy without bin/obj/node_modules/.git), `eShop.Web.slnf`: 22 projects, 358 hand-written documents. Restored with `-p:NuGetAudit=false`. The MAUI/hybrid clients aren't in the filter (they need workloads). |
| Rules | `tools/bench/rules/`: 15 rules, the kind a team writes first: `DateTime.Now`, `DateTime.Today`, `DateTimeOffset.Now` (replace), `new HttpClient()` (error), `string.IsNullOrWhiteSpace` → `IsBlank()` (replace), `Console.WriteLine`, `Console.ReadLine`, `Task.Result`, `Task.Wait()`, `Thread.Sleep`, `GC.Collect()`, `Environment.Exit`, `new Random()` → `Random.Shared`, `string.Format`, `Guid.NewGuid()` (hidden). |
| Engine timings | `sagaro-rules bench eShop.Web.slnf --rules tools/bench/rules --iterations 5` (Release), three runs; the table shows the median run. |
| Build timings | `tools/bench/build-delta.ps1 -Runs 4`: full rebuilds (`--no-incremental`, `UseSharedCompilation=false`), alternating without and with the analyzer, which a `-p:SagaroBench=true` switch injected into the copy's `Directory.Build.props` adds (the Release Engine + Core DLLs as `Analyzer` items, the 15 rules as `AdditionalFiles`, and a global config that makes the one error rule a warning so the build finishes). |
| Server timings | `sagaro-rules serve` (the published `artifacts/server`) driven over stdio by a small Node client: initialize → workspaceLoaded → previewMatches twice. |

## Results

### Engine (`sagaro-rules bench`)

| Measure | eShop.Web (22 projects, 358 documents, 15 rules) |
|---|---|
| Load with MSBuildWorkspace | 6.1–6.4 s |
| Rule set compile, cold (first in the process, includes JIT) | 58 ms |
| Rule set compile, warm | 0.3–0.6 ms |
| Rule set from `CompiledRuleSetCache` (hash hit; what the analyzer pays per compilation) | 0.007 ms |
| Compile every project (Roslyn, not Sagaro) | 3.2–4.2 s |
| Evaluate 15 rules over every document | 56–61 ms total |
| Per document | mean 0.16 ms, median 0.043 ms, p95 0.82 ms, max 4.7 ms |
| Findings | 50 (28 `IsNullOrWhiteSpace`, 22 `Guid.NewGuid()`) |

Evaluation includes the semantic work it triggers (type checks and speculative binding on structural matches); the
"semantic models" step before it is near zero because Roslyn binds lazily.

### `dotnet build` with and without the analyzer

| Run | Without | With (15 rules) |
|---|---|---|
| 1 | 11.7 s | 13.8 s |
| 2 | 12.2 s | 12.1 s |
| 3 | 15.0 s | 12.0 s |
| 4 | 12.5 s | 14.4 s |
| **Best / mean** | **11.7 s / 12.8 s** | **12.0 s / 13.1 s** |

**Delta: +0.3 s on the best run (2.6%), +0.3 s on the mean**, within run-to-run noise (±1.5 s). The analyzer reported
the same 28 warnings in every run (the 22 `Guid.NewGuid()` findings are `hidden`). An earlier set of 3 runs, started
while another build was finishing, gave +0.8 s (7%) on the best run; its first runs were cold and are not used.

### Server (`serve`)

| Measure | Samples (2 projects) | eShop.Web (22 projects) |
|---|---|---|
| `initialize` answered | 0.3–0.6 s (process start included) | 0.3 s |
| `workspaceLoaded` (`loadMs`) | 2.3 s | 6.3 s |
| First `previewMatches` (while warm-up compiles in the background) | 1.3 s | 2.6 s |
| Next `previewMatches` | 2–7 ms | 12 ms |

The whole of eShop (32 projects) loads in 12.5–13.4 s, with a first preview in 2.7–3.0 s and 12 ms once warm.

### Declaring the rule pack ids

Measured 2026-12-22. [Rule packs](packs.md) raised the ids the analyzer declares up front from 4,999 to 8,999. The same
code was compiled with the analyzer from before and after that change, in alternating order, first run of each dropped:

| Measure | 4,999 ids | 8,999 ids |
|---|---|---|
| `csc`, 1 file, 1 rule (16 runs) | median 461 ms, best 405 ms | median 439 ms, best 393 ms |
| `csc`, 300 files, 15 rules, an `.editorconfig` (14 runs) | median 3,862 ms, best 3,306 ms | median 3,827 ms, best 3,146 ms |
| Full rebuild of eShop.Web, 22 projects (7 runs) | median 14.5 s, best 12.5 s | median 14.9 s, best 14.3 s |

**No measurable cost.** On 300 files the paired difference is −47 ms ± 100 ms (standard error). The eShop rebuilds vary by
±2 s from run to run, so they only rule out a large slowdown; the direct compiles are the sharper test.

## Conclusions

- **The analyzer is cheap enough to leave on everywhere.** The pre-filter (pattern root kind + key name) means a document
  with no candidate names pays a dictionary lookup per node: the median document costs 43 µs for 15 rules. The worst
  document (4.7 ms) is a large file with many `string` calls that reach the type and symbol checks.
- **Rule parsing is not a per-keystroke cost.** A cold compile of 15 rules is 58 ms once per process; after that the
  analyzer gets the compiled set from the content-hash cache in 7 µs.
- **Build impact is in the noise** for this size of solution (2.6% on the best run). Expect it to grow with the number of
  rules whose key names are common (`Format`, `Wait`, `Result`), since those reach semantic checks more often.
- **For the IDE extensions, the load dominates.** Load in the background and warm up compilations (as `serve` does);
  after that, previews are interactive (about 10 ms). Very large solutions should use a `.slnf`.

## Reproduce

```powershell
robocopy C:\Dev\repos\eShop $env:TEMP\sagaro-bench-eshop /E /XD bin obj node_modules .git
cd $env:TEMP\sagaro-bench-eshop; dotnet restore eShop.Web.slnf -p:NuGetAudit=false
dotnet <repo>/src/Sagaro.Rules.Cli/bin/Release/net10.0/sagaro-rules.dll bench eShop.Web.slnf --rules <repo>/tools/bench/rules --iterations 5
# add the SagaroBench switch to the copy's Directory.Build.props (see the method above), then:
<repo>/tools/bench/build-delta.ps1 -Solution $env:TEMP/sagaro-bench-eshop/eShop.Web.slnf -Runs 4
```

Never run these against a repo you care about: the build benchmark edits `Directory.Build.props` and rebuilds everything.
