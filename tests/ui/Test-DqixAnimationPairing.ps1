[CmdletBinding()]
param(
    [string]$TestRoot = '',
    [string]$App = '',
    [string]$Dotnet = ''
)
# Headless pairing test for the Animations viewer. Uses the synthetic NSBMD/NSBCA pair and checks
# that a model is paired only when the clip's tracks bind to its nodes and pose its mesh, never by
# file name; ambiguous, missing and unreadable sibling models are refused and fall back to the
# decoded channel graph.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ownRoot = $false
if ([string]::IsNullOrWhiteSpace($TestRoot)) {
    $TestRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-anim-pairing-' + [guid]::NewGuid().ToString('N'))
    $ownRoot = $true
}
[void][IO.Directory]::CreateDirectory($TestRoot)
try {
    $synthetic = Join-Path $repo 'tests\qa\synthetic'
    $renamed = Join-Path $TestRoot 'pair\renamed'
    [void][IO.Directory]::CreateDirectory($renamed)
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbca') -Destination (Join-Path $renamed 'unit.nsbca')
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbmd') -Destination (Join-Path $renamed 'unrelated-model.nsbmd')
    $ambiguous = Join-Path $TestRoot 'pair\ambiguous'
    [void][IO.Directory]::CreateDirectory($ambiguous)
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbca') -Destination (Join-Path $ambiguous 'unit.nsbca')
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbmd') -Destination (Join-Path $ambiguous 'a.nsbmd')
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbmd') -Destination (Join-Path $ambiguous 'b.nsbmd')
    $none = Join-Path $TestRoot 'pair\none'
    [void][IO.Directory]::CreateDirectory($none)
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbca') -Destination (Join-Path $none 'unit.nsbca')
    $incompatible = Join-Path $TestRoot 'pair\incompatible'
    [void][IO.Directory]::CreateDirectory($incompatible)
    Copy-Item -LiteralPath (Join-Path $synthetic 'unit.nsbca') -Destination (Join-Path $incompatible 'unit.nsbca')
    [IO.File]::WriteAllText((Join-Path $incompatible 'other.nsbmd'), 'not a model')
    $result = & (Join-Path $PSScriptRoot 'Invoke-DqixViewerProbe.ps1') -Mode 'pairing' -WorkspaceRoot $TestRoot -App $App -Dotnet $Dotnet -Repo $repo
    $lines = @($result.Lines)
    foreach ($line in $lines) { Write-Host $line }
    $passLines = @($lines | Where-Object { $_ -like 'PASS|*' })
    $failLines = @($lines | Where-Object { $_ -like 'FAIL|*' })
    $required = @(
        'verified pairing finds a compatible model with a different file name',
        'verified pairing renders the posed model',
        'pairing description names the verified model',
        'two compatible models are refused as ambiguous',
        'ambiguous pairing falls back to the channel graph, not model playback',
        'a clip with no sibling model is not paired',
        'an unreadable sibling model is rejected, not paired'
    )
    $missing = @($required | Where-Object {
        $name = $_
        @($passLines | Where-Object { $_ -like ("PASS|" + $name + "|*") }).Count -eq 0
    })
    if ($result.ExitCode -ne 0 -or $failLines.Count -gt 0 -or $missing.Count -gt 0) {
        throw ("FAIL: pairing checks failed (exit {0}, passed {1}, failed {2}, missing {3}): {4}" -f $result.ExitCode,
            $passLines.Count, $failLines.Count, ($missing -join ', '), ($failLines -join '; '))
    }
    Write-Host ("PASS: {0} animation pairing checks passed, 0 failed (denominator {0})." -f $passLines.Count)
    exit 0
}
finally {
    if ($ownRoot -and (Test-Path -LiteralPath $TestRoot)) {
        try { Remove-Item -LiteralPath $TestRoot -Recurse -Force } catch { }
    }
}
