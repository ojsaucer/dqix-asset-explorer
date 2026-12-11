# Read-only look at the battle-action records that fail their tag check. It reads the record CSV the
# battle-action reader wrote and prints the failing rows and the shape histogram. Writes only to -Out.
[CmdletBinding()]
param(
    [string]$Records = (Join-Path $env:TEMP 'a03-battleaction\battle-action-records.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-battletag')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixBattleTagProbe.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$code = [DqixBattleTagProbe]::Main(@($Records, $Out))
exit $code
