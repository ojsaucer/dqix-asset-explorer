# Read-only opcode and tag census. It compiles the per-file resolver and the names tool, then walks
# every event-script and battle-action occurrence. Writes only to -Out.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-opcodes'),
    [string]$BattleRecords = (Join-Path $env:TEMP 'a03-battleaction\battle-action-records.csv')
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
Add-Type -Path @(
    (Join-Path $root 'tests\perfile\DqixPerFilePass.cs'),
    (Join-Path $PSScriptRoot 'DqixOpcodeNames.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$argv = @((Resolve-Path $Rom).Path, (Resolve-Path $Census).Path, (Resolve-Path $Out).Path)
if ($BattleRecords -and (Test-Path -LiteralPath $BattleRecords)) { $argv += (Resolve-Path $BattleRecords).Path }
[Environment]::Exit([DqixOpcodeNames]::Main($argv))
