# Read-only. Compiles the spell/skill table driver and runs it against the census rows.
# It writes only to -Out. It never writes to the ROM or a prepared workspace.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v4\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-tables')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixSpellSkillTables.cs') -ReferencedAssemblies @('System.Web.Extensions') -ErrorAction Stop
$code = [DqixSpellSkillTables]::Main(@($RomPath, $Census, $Out))
exit $code
