[CmdletBinding()]
param([string]$Workspace, [string]$OutputDirectory, [switch]$SkipUI)
# The real-area checks of Test-DqixAreaScenes.ps1: they read the unpacked map tree, so they need a
# prepared workspace and cannot be a ROM-free gate entry. This entry gives them their own record.
# The checks themselves live in one place; this script only refuses a run with no workspace and
# passes the exit code through, so a missing tree still says NOT RUN with exit 2.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$given = @(@($Workspace, $env:DQIX_WORKSPACE, $env:DQIX_VIEWER_WORKSPACE) | Where-Object { $_ })
if ($given.Count -eq 0) {
    Write-Host 'NOT RUN: the real-area checks need a prepared workspace, and none was given.'
    Write-Host 'Pass -Workspace, or set DQIX_WORKSPACE to one.'
    exit 2
}
$arguments = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'Test-DqixAreaScenes.ps1'))
if ($Workspace) { $arguments += @('-Workspace', $Workspace) }
if ($OutputDirectory) { $arguments += @('-OutputDirectory', $OutputDirectory) }
if ($SkipUI) { $arguments += '-SkipUI' }
& (Join-Path $PSHOME 'powershell.exe') @arguments
exit $LASTEXITCODE
