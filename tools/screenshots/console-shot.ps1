# Runs commands in a real console window (conhost + pwsh) and saves a screenshot of it, for docs/proof.md.
#   ./console-shot.ps1 -Out docs/screenshots/cli-list.png -WorkDir C:\tmp\bookings -Commands 'sagaro-rules list' -Env @{ SAGARO_HOME = 'C:\tmp\home' }
# Each command is echoed as "PS <Prompt>> <command>" and run for real; `sagaro-rules` is the local build (or -Cli).
param(
  [Parameter(Mandatory)] [string] $Out,
  [Parameter(Mandatory)] [string] $WorkDir,
  [Parameter(Mandatory)] [string[]] $Commands,
  [string] $Prompt = 'demo',
  [string] $Cli = (Join-Path $PSScriptRoot '..\..\src\Sagaro.Rules.Cli\bin\Debug\net10.0\sagaro-rules.dll'),
  [hashtable] $Env = @{},
  [int] $Width = 1500,
  [int] $Height = 900,
  [int] $TimeoutSeconds = 300
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'shot.ps1')

$title = 'SAGARO-CLI-SHOT-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)
$done = Join-Path ([IO.Path]::GetTempPath()) ($title + '.done')
$script = Join-Path ([IO.Path]::GetTempPath()) ($title + '.ps1')
$cliFull = (Resolve-Path $Cli).Path
$lines = @(
  "`$Host.UI.RawUI.WindowTitle = '$title'"
  "function global:sagaro-rules { dotnet '$cliFull' @args }"
  "Set-Location -LiteralPath '$WorkDir'"
  'Clear-Host'
)
foreach ($k in $Env.Keys) { $lines += "`$env:$k = '$($Env[$k])'" }
foreach ($c in $Commands) {
  $escaped = $c.Replace("'", "''")
  $lines += "Write-Host 'PS $Prompt> $escaped'"
  $lines += $c
  $lines += "Write-Host ''"
}
$lines += "Set-Content -LiteralPath '$done' -Value ok"
Set-Content -LiteralPath $script -Value ($lines -join "`n") -Encoding utf8

$proc = Start-Process conhost.exe -ArgumentList @('pwsh', '-NoLogo', '-NoProfile', '-NoExit', '-File', $script) -PassThru
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$h = [IntPtr]::Zero
while ($h -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300; $h = Find-Window "$title*" }
if ($h -eq [IntPtr]::Zero) { throw "console window $title never appeared" }
[W32]::MoveWindow($h, 40, 40, $Width, $Height, $true) | Out-Null
while (-not (Test-Path $done) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
Start-Sleep -Milliseconds 800
$outFull = [IO.Path]::GetFullPath($Out)
Save-WindowImage $h $outFull
Get-Process -Id $proc.Id -ErrorAction SilentlyContinue | Stop-Process -Force
Get-CimInstance Win32_Process -Filter "ParentProcessId=$($proc.Id)" -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Remove-Item $done, $script -ErrorAction SilentlyContinue
