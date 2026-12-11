# Read-only battle-action reader. It compiles one file with Add-Type, reads the retail ROM and the
# census CSV, and writes only to -Out. It never writes to the ROM or a prepared workspace.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-battleaction'),
    [string]$Capture = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixBattleActionTable.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixBattleActionTable]::Main(@($Rom, $Census, $Out, $Capture))
exit $code
