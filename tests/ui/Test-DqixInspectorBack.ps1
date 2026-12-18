[CmdletBinding()]
param(
    [string]$TestRoot = '',
    [string]$App = '',
    [string]$Dotnet = ''
)
# Headless inspector navigation test. Runs the real desktop viewer off screen against a synthetic
# inventory, opens a script and a table from page 2 of All Files with a search and filter set, then
# checks the back action returns to All Files and preserves page, search, filter and selection.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ownRoot = $false
if ([string]::IsNullOrWhiteSpace($TestRoot)) {
    $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-inspector-back-' + [guid]::NewGuid().ToString('N'))
    $ownRoot = $true
}
[void][IO.Directory]::CreateDirectory($TestRoot)
try {
    $result = & (Join-Path $PSScriptRoot 'Invoke-DqixViewerProbe.ps1') -Mode 'back' -WorkspaceRoot $TestRoot -App $App -Dotnet $Dotnet -Repo $repo
    $lines = @($result.Lines)
    foreach ($line in $lines) { Write-Host $line }
    $passLines = @($lines | Where-Object { $_ -like 'PASS|*' })
    $failLines = @($lines | Where-Object { $_ -like 'FAIL|*' })
    $required = @(
        'All Files browser is constructed',
        'synthetic inventory loads all 602 rows',
        'All Files starts on its tab with no back action',
        'browse state is set on page 2 with search and filter',
        'script row is selected on page 2',
        'Back to All Files control exists',
        'Back action is hidden while All Files is shown',
        'script row opens in the Scripts inspector',
        'Back to All Files is visible and clear in the Scripts inspector',
        'Back returns from the Scripts inspector to All Files',
        'Back keeps page, search, filter and selection after Scripts',
        'table row is selected on page 2',
        'table row opens in the Data tables inspector',
        'Back to All Files is visible in the Data tables inspector',
        'Back returns from the Data tables inspector and keeps browse state',
        'All Files navigation also returns from the inspector with state kept'
    )
    $missing = @($required | Where-Object {
        $name = $_
        @($passLines | Where-Object { $_ -like ("PASS|" + $name + "|*") }).Count -eq 0
    })
    if ($result.ExitCode -ne 0 -or $failLines.Count -gt 0 -or $missing.Count -gt 0) {
        throw ("FAIL: inspector back checks failed (exit {0}, passed {1}, failed {2}, missing {3}): {4}" -f $result.ExitCode,
            $passLines.Count, $failLines.Count, ($missing -join ', '), ($failLines -join '; '))
    }
    Write-Host ("PASS: {0} inspector back checks passed, 0 failed (denominator {0})." -f $passLines.Count)
    exit 0
}
finally {
    if ($ownRoot -and (Test-Path -LiteralPath $TestRoot)) {
        try { Remove-Item -LiteralPath $TestRoot -Recurse -Force } catch { }
    }
}
