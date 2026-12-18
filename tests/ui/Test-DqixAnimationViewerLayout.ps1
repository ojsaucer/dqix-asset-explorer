[CmdletBinding()]
param(
    [string]$TestRoot = '',
    [string]$App = '',
    [string]$Dotnet = ''
)
# Headless layout test for the Animations viewer. Runs the real desktop viewer off screen with a
# synthetic .nsbca clip and checks that the page, split panes and frame preview fill the window at
# several sizes, including 1350x850 and a 150% display scale simulation, and keep drawing.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ownRoot = $false
if ([string]::IsNullOrWhiteSpace($TestRoot)) {
    $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-anim-layout-' + [guid]::NewGuid().ToString('N'))
    $ownRoot = $true
}
[void][IO.Directory]::CreateDirectory($TestRoot)
try {
    $result = & (Join-Path $PSScriptRoot 'Invoke-DqixViewerProbe.ps1') -Mode 'layout' -WorkspaceRoot $TestRoot -App $App -Dotnet $Dotnet -Repo $repo
    $lines = @($result.Lines)
    foreach ($line in $lines) { Write-Host $line }
    $passLines = @($lines | Where-Object { $_ -like 'PASS|*' })
    $failLines = @($lines | Where-Object { $_ -like 'FAIL|*' })
    $required = New-Object System.Collections.Generic.List[string]
    $required.Add('Animations page docks to fill its tab')
    $required.Add('clip frame draws before resize')
    foreach ($label in @('1920x1080', '1366x768', '1350x850', '980x650')) {
        $required.Add("page fills the Animations tab at $label")
        $required.Add("split fills the page at $label")
        $required.Add("splitter and panes stay usable at $label")
        $required.Add("preview fills its pane at $label")
        $required.Add("frame preview redraws after resize at $label")
    }
    $required.Add('frame change after resize redraws the preview')
    $required.Add('animation transport controls are present')
    $required.Add('animation transport starts enabled for a multi-frame clip')
    $required.Add('play advances frames and pause holds the frame')
    $required.Add('step forward and back move one frame')
    $required.Add('timeline scrubbing selects the frame')
    $required.Add('loop wraps from the last frame to the first')
    $required.Add('loop off stops playback at the last frame')
    $required.Add('Animations layout holds at 150% display scale simulation')
    $missing = @($required | Where-Object {
        $name = $_
        @($passLines | Where-Object { $_ -like ("PASS|" + $name + "|*") }).Count -eq 0
    })
    if ($result.ExitCode -ne 0 -or $failLines.Count -gt 0 -or $missing.Count -gt 0) {
        throw ("FAIL: layout checks failed (exit {0}, passed {1}, failed {2}, missing {3}): {4}" -f $result.ExitCode,
            $passLines.Count, $failLines.Count, ($missing -join ', '), ($failLines -join '; '))
    }
    Write-Host ("PASS: {0} animation layout checks passed, 0 failed (denominator {0})." -f $passLines.Count)
    exit 0
}
finally {
    if ($ownRoot -and (Test-Path -LiteralPath $TestRoot)) {
        try { Remove-Item -LiteralPath $TestRoot -Recurse -Force } catch { }
    }
}
