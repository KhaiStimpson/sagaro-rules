#Requires -Version 7
<#
  Measures what Sagaro Rules adds to `dotnet build`: full rebuilds (--no-incremental) of a solution with and without
  the analyzer, alternating so caches and thermals hit both modes alike. The solution's Directory.Build.props must add
  the analyzer when -p:SagaroBench=true (see docs/performance.md). Never point this at a repo you care about: use a copy.

    ./tools/bench/build-delta.ps1 -Solution $env:TEMP/sagaro-bench-eshop/eShop.Web.slnf -Runs 3
#>
param(
    [Parameter(Mandatory)] [string] $Solution,
    [int] $Runs = 3
)

$ErrorActionPreference = 'Stop'
# Build from the solution's folder so its global.json picks the SDK, as it would for the team.
Push-Location (Split-Path -Parent (Resolve-Path $Solution))
$results = @()
foreach ($run in 1..$Runs) {
    foreach ($mode in 'false', 'true') {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $output = dotnet build $Solution --no-restore --no-incremental -p:UseSharedCompilation=false "-p:SagaroBench=$mode" -clp:NoSummary 2>&1
        $watch.Stop()
        if ($LASTEXITCODE -ne 0) { $output | Select-Object -Last 20; throw "Build failed (SagaroBench=$mode)." }
        $findings = ($output | Select-String ': (warning|error) SR\d{4}' | Select-Object -ExpandProperty Line | Sort-Object -Unique).Count
        $results += [pscustomobject]@{ Run = $run; Analyzer = $mode; Seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1); Findings = $findings }
        Write-Host ("run {0} analyzer={1}: {2:N1} s ({3} findings)" -f $run, $mode, $watch.Elapsed.TotalSeconds, $findings)
    }
}

$off = ($results | Where-Object Analyzer -eq 'false' | Measure-Object Seconds -Minimum -Average)
$on = ($results | Where-Object Analyzer -eq 'true' | Measure-Object Seconds -Minimum -Average)
Write-Host ("without: min {0:N1} s, mean {1:N1} s" -f $off.Minimum, $off.Average)
Write-Host ("with:    min {0:N1} s, mean {1:N1} s" -f $on.Minimum, $on.Average)
Write-Host ("delta (min): {0:N1} s ({1:P1})" -f ($on.Minimum - $off.Minimum), (($on.Minimum - $off.Minimum) / $off.Minimum))
Pop-Location
