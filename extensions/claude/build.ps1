# Builds the Claude Code plugin: publishes the sagaro-rules CLI (the same framework-dependent build the IDE extensions
# bundle) into extensions/claude/server/, and zips the plugin to artifacts/sagaro-rules-claude-plugin.zip.
#   ./extensions/claude/build.ps1            # then: claude plugin marketplace add . ; claude plugin install sagaro-rules@sagaro
param([string] $Configuration = 'Release', [switch] $NoZip)
$ErrorActionPreference = 'Stop'
$plugin = $PSScriptRoot
$repo = (Resolve-Path (Join-Path $plugin '..\..')).Path
dotnet publish (Join-Path $repo 'src/Sagaro.Rules.Cli') -c $Configuration -p:PublishProfile=server
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$server = Join-Path $plugin 'server'
if (Test-Path $server) { Remove-Item $server -Recurse -Force }
Copy-Item (Join-Path $repo 'artifacts/server') $server -Recurse
if (-not (Test-Path (Join-Path $server 'sagaro-rules.dll'))) { throw "the publish didn't produce sagaro-rules.dll" }
Write-Host "Bundled the CLI in $server"
# The licence and third-party notices every Sagaro artifact carries (copies; the sources are at the repo root).
foreach ($file in 'LICENSE', 'THIRD-PARTY-NOTICES.md') { Copy-Item (Join-Path $repo $file) (Join-Path $plugin $file) -Force }
if (-not $NoZip) {
  $zip = Join-Path $repo 'artifacts/sagaro-rules-claude-plugin.zip'
  New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
  if (Test-Path $zip) { Remove-Item $zip }
  # ZipFile includes dotfiles (.claude-plugin/, .mcp.json) on every OS; Compress-Archive skips them on Linux.
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [IO.Compression.ZipFile]::CreateFromDirectory($plugin, $zip)
  Write-Host "Packed $zip"
}
