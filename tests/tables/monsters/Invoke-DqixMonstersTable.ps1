# Read-only monster table pass. It reads the raw members the caller copied from the ROM into
# -Raw and writes monsters.csv, monsters.json and monsters-summary.json to -Out.
[CmdletBinding()]
param(
    [string]$Raw = (Join-Path $env:TEMP 'a03-tables\raw'),
    [string]$Out = (Join-Path $env:TEMP 'a03-tables\monsters')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixMonstersTable.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$summary = [DqixMonstersTable]::Run($Raw, $Out)
Get-Content -LiteralPath $summary -Raw | Write-Host
Write-Host ('summary: ' + $summary)
