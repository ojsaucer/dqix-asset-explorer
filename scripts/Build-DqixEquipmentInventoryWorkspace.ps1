<#
.SYNOPSIS
    Stages the equipment inventory metadata in a ROM-free workspace.
.DESCRIPTION
    Only the supplied JSON index is copied.  Paths named by the index are
    metadata and are deliberately not resolved or acquired by this script.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [Alias('InputIndex', 'IndexPath')]
    [string] $InputIndexPath,

    [Parameter(Mandatory = $true)]
    [Alias('Workspace')]
    [string] $WorkspaceRoot
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function Read-DqixEquipmentInventoryIndex {
    param([string] $Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Input index does not exist: $Path"
    }

    try {
        $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Path).Path)
        if ([string]::IsNullOrWhiteSpace($text)) { throw 'Input index is empty.' }
        $index = $text | ConvertFrom-Json
    }
    catch {
        throw "Input index is malformed JSON: $($_.Exception.Message)"
    }

    if ($null -eq $index -or $index -is [Array] -or $index -is [ValueType]) {
        throw 'Input index must be a JSON object.'
    }

    $versionProperty = $index.PSObject.Properties['schemaVersion']
    if ($null -eq $versionProperty -or $null -eq $versionProperty.Value) {
        throw 'Input index has no schemaVersion; refusing to guess its schema.'
    }
    if ($versionProperty.Value -isnot [int] -and $versionProperty.Value -isnot [long]) {
        throw 'Input index schemaVersion must be an integer.'
    }
    if ([int64]$versionProperty.Value -ne 1) {
        throw "Unsupported input index schemaVersion $($versionProperty.Value); only schemaVersion 1 is accepted."
    }

    return $index
}

$source = (Resolve-Path -LiteralPath $InputIndexPath).Path
$index = Read-DqixEquipmentInventoryIndex -Path $source
$workspace = [IO.Path]::GetFullPath($WorkspaceRoot)
$destinationDirectory = Join-Path $workspace 'evidence\index'
$destination = Join-Path $destinationDirectory 'equipment-inventory-index.json'
$manifestPath = Join-Path $destinationDirectory 'equipment-inventory-workspace-manifest.json'

# Validate and hash before creating or changing anything in the workspace.
$sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
$null = $index # Keep validation explicit even when the copied bytes are preserved verbatim.

if (-not (Test-Path -LiteralPath $destinationDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $destinationDirectory -Force | Out-Null
}
Copy-Item -LiteralPath $source -Destination $destination -Force

$manifest = [ordered]@{
    schemaVersion = 1
    artifact = 'dqix-equipment-inventory-workspace'
    metadataPath = 'evidence/index/equipment-inventory-index.json'
    sourceSha256 = 'sha256:' + $sourceHash
    copiedFiles = @('evidence/index/equipment-inventory-index.json', 'evidence/index/equipment-inventory-workspace-manifest.json')
}
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 4))

[ordered]@{
    IndexPath = $destination
    ManifestPath = $manifestPath
    SourceSha256 = 'sha256:' + $sourceHash
}
