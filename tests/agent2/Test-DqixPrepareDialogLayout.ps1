[CmdletBinding()]
param([string]$SourceRoot = '')
& (Join-Path $PSScriptRoot 'Test-DqixFirstRunHandoff.ps1') -Mode layout -SourceRoot $SourceRoot
