<#
.SYNOPSIS
    Self-test for the bounded player-preview sample workspace boundary.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
$prepare = Join-Path $PSScriptRoot 'Prepare-DqixPlayerPreviewSamples.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-preview-test-' + [guid]::NewGuid().ToString('N'))

function Assert-Fails {
    param([scriptblock] $Action, [string] $Name)
    $failed = $false
    try { & $Action } catch { $failed = $true }
    if (!$failed) { throw "Expected failure: $Name" }
}
function New-Manifest([string] $DaePath, [string] $Hash, [int] $Schema = 1, [string] $Skeleton = 'verified') {
    $sample = {
        param([string] $Kind)
        [ordered]@{ id = "player-$($Kind.ToLowerInvariant())-sample"; kind = $Kind; status = 'accepted'; skeletonStatus = $Skeleton; dae = [ordered]@{ path = $DaePath; daeSHA256 = $Hash } }
    }
    [ordered]@{ schemaVersion = $Schema; kind = 'bounded-dqix-player-equipment-sample-manifest'; scope = 'research-only-metadata; sword-and-shield; no-ROM-or-asset-copy'; skeletonStatus = $Skeleton; samples = @((& $sample 'Sword'), (& $sample 'Shield')) }
}

try {
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    $dae = Join-Path $root 'sample.dae'
    [IO.File]::WriteAllText($dae, 'synthetic DAE metadata fixture')
    $hash = (Get-FileHash -LiteralPath $dae -Algorithm SHA256).Hash.ToLowerInvariant()
    $input = Join-Path $root 'input.json'
    (New-Manifest $dae $hash | ConvertTo-Json -Depth 10) | Set-Content -LiteralPath $input -Encoding UTF8

    & $prepare -InputManifestPath $input -WorkspaceRoot $root | Out-Null
    $output = Join-Path $root 'evidence/player-preview-samples/player-preview-samples-manifest.json'
    if (!(Test-Path -LiteralPath $output -PathType Leaf)) { throw 'Validated workspace manifest was not written.' }
    $written = Get-Content -LiteralPath $output -Raw | ConvertFrom-Json
    if ($written.status -notmatch 'preview-blocked') { throw 'Workspace output did not retain the fail-closed preview status.' }

    $mismatch = Join-Path $root 'mismatch.json'
    (New-Manifest $dae ('0' * 64) | ConvertTo-Json -Depth 10) | Set-Content -LiteralPath $mismatch -Encoding UTF8
    Assert-Fails { & $prepare -InputManifestPath $mismatch -WorkspaceRoot $root | Out-Null } 'DAE hash mismatch'

    $future = Join-Path $root 'future.json'
    (New-Manifest $dae $hash 2 | ConvertTo-Json -Depth 10) | Set-Content -LiteralPath $future -Encoding UTF8
    Assert-Fails { & $prepare -InputManifestPath $future -WorkspaceRoot $root | Out-Null } 'future schema'

    $unknown = Join-Path $root 'unknown-skeleton.json'
    (New-Manifest $dae $hash 1 'unknown' | ConvertTo-Json -Depth 10) | Set-Content -LiteralPath $unknown -Encoding UTF8
    Assert-Fails { & $prepare -InputManifestPath $unknown -WorkspaceRoot $root | Out-Null } 'unknown skeleton'
    Write-Output 'PASS: player preview sample workspace fail-closed checks'
}
finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
