param(
    [string]$DataDirectory = (Join-Path $env:LOCALAPPDATA 'AnkiStats'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "../.tools/common-tags/$(Get-Date -Format 'yyyyMMdd-HHmmss-fff')"),
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $repository '.tools/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$commandArguments = @('run', '--project', (Join-Path $repository 'tests/AnkiStats.Checks'), '-c', 'Release', '--',
    '--common-tags', $DataDirectory, $OutputDirectory)
if ($Apply) { $commandArguments += '--apply' }
& $dotnet @commandArguments
if ($LASTEXITCODE -ne 0) { throw 'Common tagging stopped. Inspect the error and any receipts before running again.' }
Write-Host "Common tagging report: $OutputDirectory"
