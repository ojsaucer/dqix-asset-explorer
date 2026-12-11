# Read-only evidence pass for the effect-table family (.beff). It compiles the tool, then reads
# every census effect-table occurrence from the ROM and tests framing hypotheses on the bytes.
# It writes only to -Out. No ROM or prepared-workspace write, no new decoder.
[CmdletBinding()]
param(
    [string]$Rom = 'C:\Users\johnn\Desktop\dqix modding\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds',
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-effects')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixEffectTables.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$code = [DqixEffectTables]::Main(@($Rom, $Census, (Resolve-Path -LiteralPath $Out).Path))
exit $code
