[CmdletBinding()]
param()

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('dqix-equipment-workspace-' + [Guid]::NewGuid().ToString('N'))
$workspace = Join-Path $temporary 'workspace'
$inputPath = Join-Path $temporary 'equipment-index.json'
$romPath = Join-Path $temporary 'game.nds'

function Assert-DqixWorkspaceTest {
    param([bool] $Condition, [string] $Message)
    if (-not $Condition) { throw "Workspace test failed: $Message" }
}

New-Item -ItemType Directory -Path $temporary -Force | Out-Null
try {
    # Unknown rows are valid evidence and must survive byte-for-byte staging.
    $input = [ordered]@{
        schemaVersion = 1
        indexId = 'equipment-test'
        sourceSetHash = 'sha256:test'
        generatedAt = '2026-01-01T00:00:00Z'
        coverage = [ordered]@{ candidateCount = 1; complete = $false }
        rows = @([ordered]@{
            rowId = 'sha256:unknown-row'
            displayName = $null
            candidateKind = 'unknown'
            semantic = [ordered]@{ slot = 'unknown'; status = 'unknown'; confidence = 'unknown' }
            rendering = [ordered]@{ threeDStatus = 'unknown'; nativeSignature = 'unknown' }
            provenance = @([ordered]@{ type = 'user-selection'; claim = 'unresolved'; status = 'unknown' })
        })
        sources = @('synthetic-metadata-only')
    }
    ($input | ConvertTo-Json -Depth 8) | Set-Content -LiteralPath $inputPath -Encoding UTF8
    [byte[]]$gameBytes = 0..15
    [IO.File]::WriteAllBytes($romPath, $gameBytes)

    $result = & (Join-Path $PSScriptRoot 'Build-DqixEquipmentInventoryWorkspace.ps1') -InputIndexPath $inputPath -WorkspaceRoot $workspace
    $staged = Join-Path $workspace 'evidence\index\equipment-inventory-index.json'
    $manifestPath = Join-Path $workspace 'evidence\index\equipment-inventory-workspace-manifest.json'
    Assert-DqixWorkspaceTest (Test-Path -LiteralPath $staged -PathType Leaf) 'metadata index was not staged'
    Assert-DqixWorkspaceTest (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'manifest was not written'

    $stagedJson = Get-Content -LiteralPath $staged -Raw | ConvertFrom-Json
    Assert-DqixWorkspaceTest ($stagedJson.rows.Count -eq 1) 'row count changed'
    Assert-DqixWorkspaceTest ($stagedJson.rows[0].candidateKind -eq 'unknown') 'unknown row was not retained'
    Assert-DqixWorkspaceTest ($stagedJson.rows[0].semantic.slot -eq 'unknown') 'unknown semantic value changed'

    $files = @(Get-ChildItem -LiteralPath $workspace -File -Recurse)
    Assert-DqixWorkspaceTest ($files.Count -eq 2) 'workspace contains files beyond metadata and manifest'
    Assert-DqixWorkspaceTest (@($files | Where-Object { $_.Extension -in @('.nds', '.bin', '.rom', '.png', '.nsbmd') }).Count -eq 0) 'game or asset bytes were copied'
    Assert-DqixWorkspaceTest (-not (Test-Path -LiteralPath (Join-Path $workspace 'game.nds'))) 'game bytes appeared in workspace'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    Assert-DqixWorkspaceTest ($manifest.sourceSha256 -match '^sha256:[0-9a-f]{64}$') 'manifest source hash is missing or malformed'

    Write-Host 'Equipment inventory workspace test passed.'
}
finally {
    Remove-Item -LiteralPath $temporary -Recurse -Force -ErrorAction SilentlyContinue
}
