[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\..\scripts\DqixCandidateBatchSelection.ps1')

$checks = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "FAIL: $Message" }
    $script:checks++
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('dqix-candidate-selector-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try {
    $relativePath = Join-Path $root 'inputs\one.nsbmd'
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($relativePath))
    [IO.File]::WriteAllBytes($relativePath, [byte[]]@(1, 2, 3))
    $resolvedRelative = Resolve-DqixCandidateBatchPath $root 'inputs\one.nsbmd'
    $resolvedAbsolute = Resolve-DqixCandidateBatchPath $root $relativePath
    Assert ($resolvedRelative -ceq [IO.Path]::GetFullPath($relativePath)) 'Relative manifest path did not resolve beneath the workspace.'
    Assert ($resolvedAbsolute -ceq [IO.Path]::GetFullPath($relativePath)) 'Absolute manifest path was incorrectly joined beneath the workspace.'
    Assert (Test-Path -LiteralPath $resolvedAbsolute -PathType Leaf) 'Resolved manifest file does not exist.'

    $threw = $false
    try {
        Assert-DqixCandidateBatchCount -SelectedCount 0 -RequestedCount 4 -ManifestRows 12 -ScannedCount 0
    } catch {
        $threw = $_.Exception.Message -match 'returned 0 of 4 requested contexts.*manifest rows=12, scanned contexts=0'
    }
    Assert $threw 'A zero-result request did not fail with requested, manifest and scanned counts.'
    Assert-DqixCandidateBatchCount -SelectedCount 4 -RequestedCount 4 -ManifestRows 12 -ScannedCount 6
    Write-Output "PASS: $checks candidate batch selector checks."
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
