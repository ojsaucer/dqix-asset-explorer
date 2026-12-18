[CmdletBinding()]
param(
    [string]$TestRoot = '',
    [string]$App = '',
    [string]$Dotnet = ''
)
# Headless playback test for cell animations. Runs the real desktop viewer off screen against a
# synthetic NCER/NCGR/NCLR/NANR bank and checks play/pause, stepping, shared speed controls, stop on
# leaving or switching tabs, and release on close.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ownRoot = $false
if ([string]::IsNullOrWhiteSpace($TestRoot)) {
    $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-cell-playback-' + [guid]::NewGuid().ToString('N'))
    $ownRoot = $true
}
[void][IO.Directory]::CreateDirectory($TestRoot)
try {
    $result = & (Join-Path $PSScriptRoot 'Invoke-DqixViewerProbe.ps1') -Mode 'cell' -WorkspaceRoot $TestRoot -App $App -Dotnet $Dotnet -Repo $repo
    $lines = @($result.Lines)
    foreach ($line in $lines) { Write-Host $line }
    $passLines = @($lines | Where-Object { $_ -like 'PASS|*' })
    $failLines = @($lines | Where-Object { $_ -like 'FAIL|*' })
    $required = @(
        'cell playback controls are present',
        'synthetic cell bank is listed',
        'cell bank binds its sequence and frame 0',
        'step forward draws the next cell frame',
        'step back draws the previous cell frame',
        'Faster cell control sets 120 ticks/s and 2x',
        'Normal cell control returns to 60 ticks/s and 1x',
        'Play starts cell playback and changes the button to Pause',
        'Playback advances through all frames and loops in repeat mode',
        'Pause stops cell playback on the current frame',
        'Leaving the Sprites view stops cell playback',
        'Switching away from the Sprites tab stops cell playback',
        'Closing stops playback and releases the timer and cell view'
    )
    $missing = @($required | Where-Object {
        $name = $_
        @($passLines | Where-Object { $_ -like ("PASS|" + $name + "|*") }).Count -eq 0
    })
    if ($result.ExitCode -ne 0 -or $failLines.Count -gt 0 -or $missing.Count -gt 0) {
        throw ("FAIL: cell playback checks failed (exit {0}, passed {1}, failed {2}, missing {3}): {4}" -f $result.ExitCode,
            $passLines.Count, $failLines.Count, ($missing -join ', '), ($failLines -join '; '))
    }
    Write-Host ("PASS: {0} cell playback checks passed, 0 failed (denominator {0})." -f $passLines.Count)
    exit 0
}
finally {
    if ($ownRoot -and (Test-Path -LiteralPath $TestRoot)) {
        try { Remove-Item -LiteralPath $TestRoot -Recurse -Force } catch { }
    }
}
