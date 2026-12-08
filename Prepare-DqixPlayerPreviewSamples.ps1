<#
.SYNOPSIS
    Validates and stages the bounded, metadata-only player preview sample record.

.DESCRIPTION
    This is a metadata boundary, not an asset exporter.  It reads JSON and hashes
    an already-existing DAE when one is available; it never copies ROM bytes,
    archive members, or DAE files.  The output is written at a workspace-relative
    evidence path so consumers do not have to trust an absolute input path.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [Alias('ManifestPath', 'InputPath')]
    [string] $InputManifestPath,

    [Parameter(Mandatory = $true)]
    [Alias('Workspace')]
    [string] $WorkspaceRoot,

    [string] $OutputRelativePath = 'evidence/player-preview-samples/player-preview-samples-manifest.json'
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function Get-AbsolutePath {
    param([string] $Path)
    return [IO.Path]::GetFullPath($Path)
}

function Get-Sha256 {
    param([string] $Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-PropertyValue {
    param([object] $Object, [string] $Name, [string] $Label)
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property -or $null -eq $property.Value) {
        throw "$Label is missing required property '$Name'."
    }
    return $property.Value
}

function Convert-ToWorkspacePath {
    param([string] $Path, [string] $Workspace)
    if ([string]::IsNullOrWhiteSpace($Path)) { return $Path }
    try {
        $full = [IO.Path]::GetFullPath($Path)
        $root = [IO.Path]::GetFullPath($Workspace).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
        if ($full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
            return $full.Substring($root.Length).Replace('\', '/')
        }
    } catch {
        # Preserve an opaque metadata reference; validation below still applies
        # if it resolves to a file.
    }
    return $Path
}

$inputPath = Get-AbsolutePath $InputManifestPath
if (!(Test-Path -LiteralPath $inputPath -PathType Leaf)) {
    throw "Input sample manifest does not exist: $InputManifestPath"
}
$workspace = Get-AbsolutePath $WorkspaceRoot
$outputRelative = $OutputRelativePath.Replace('\', '/').TrimStart('/')
if ([string]::IsNullOrWhiteSpace($outputRelative) -or $outputRelative.Contains('..')) {
    throw 'OutputRelativePath must be a non-empty workspace-relative path without parent traversal.'
}
$outputPath = Join-Path $workspace ($outputRelative.Replace('/', [IO.Path]::DirectorySeparatorChar))

try {
    $manifest = [IO.File]::ReadAllText($inputPath) | ConvertFrom-Json
} catch {
    throw "Input sample manifest is malformed JSON: $($_.Exception.Message)"
}
if ($null -eq $manifest -or $manifest -is [Array] -or $manifest -is [ValueType]) {
    throw 'Input sample manifest must be a JSON object.'
}

$schema = Get-PropertyValue $manifest 'schemaVersion' 'Input sample manifest'
if ($schema -isnot [int] -and $schema -isnot [long]) { throw 'Input sample manifest schemaVersion must be an integer.' }
if ([int64]$schema -ne 1) { throw "Unsupported player preview sample schemaVersion $schema; only schemaVersion 1 is accepted." }
$kind = [string](Get-PropertyValue $manifest 'kind' 'Input sample manifest')
if ($kind -cne 'bounded-dqix-player-equipment-sample-manifest') { throw "Unsupported player preview sample kind '$kind'." }
$scope = [string](Get-PropertyValue $manifest 'scope' 'Input sample manifest')
if ($scope -notmatch 'metadata' -or $scope -notmatch 'no-ROM-or-asset-copy') { throw 'Sample manifest is not explicitly metadata-only and ROM-free.' }
$manifestSkeleton = [string](Get-PropertyValue $manifest 'skeletonStatus' 'Input sample manifest')
if ([string]::IsNullOrWhiteSpace($manifestSkeleton) -or $manifestSkeleton -match '^(unknown|unresolved|unverified|incompatible|rejected)$') {
    throw "Input sample manifest has non-admissible skeleton status '$manifestSkeleton'; refusing preview admission."
}

$samples = @((Get-PropertyValue $manifest 'samples' 'Input sample manifest'))
if ($samples.Count -ne 2) { throw "Expected exactly two sword/shield samples; found $($samples.Count)." }
$seen = @{}
foreach ($sample in $samples) {
    $sampleKind = [string](Get-PropertyValue $sample 'kind' 'Sample')
    if ($sampleKind -notin @('Sword', 'Shield')) { throw "Unexpected sample kind '$sampleKind'." }
    if ($seen.ContainsKey($sampleKind)) { throw "Duplicate $sampleKind sample." }
    $seen[$sampleKind] = $true
    $sampleStatus = [string](Get-PropertyValue $sample 'status' "$sampleKind sample")
    if ($sampleStatus -ne 'accepted') { throw "$sampleKind sample is not accepted (status '$sampleStatus')." }
    $skeleton = [string](Get-PropertyValue $sample 'skeletonStatus' "$sampleKind sample")
    if ([string]::IsNullOrWhiteSpace($skeleton) -or $skeleton -match '^(unknown|unresolved|unverified)$') {
        throw "$sampleKind sample has unknown skeleton compatibility; refusing preview admission."
    }
    if ($skeleton -match '^(incompatible|rejected)$') { throw "$sampleKind sample has incompatible skeleton status '$skeleton'." }
    $dae = Get-PropertyValue $sample 'dae' "$sampleKind sample"
    $daePath = [string](Get-PropertyValue $dae 'path' "$sampleKind DAE")
    $expectedHash = [string](Get-PropertyValue $dae 'daeSHA256' "$sampleKind DAE")
    if ($expectedHash -notmatch '^[0-9a-fA-F]{64}$') { throw "$sampleKind DAE hash is not a SHA-256 value." }

    # A missing private DAE is allowed: this record is metadata-only.  If it is
    # present, however, a mismatch is never downgraded to an unknown status.
    if (!(Test-Path -LiteralPath $daePath -PathType Leaf)) {
        $candidate = Join-Path (Split-Path -Parent $inputPath) $daePath
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $daePath = (Resolve-Path -LiteralPath $candidate).Path }
    }
    if (Test-Path -LiteralPath $daePath -PathType Leaf) {
        $actualHash = Get-Sha256 $daePath
        if ($actualHash -ine $expectedHash) { throw "$sampleKind DAE hash mismatch; refusing to write the workspace manifest." }
    }
}
if (!$seen.ContainsKey('Sword') -or !$seen.ContainsKey('Shield')) { throw 'Both Sword and Shield samples are required.' }

$output = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-player-preview-samples-workspace-manifest'
    status = 'validated-metadata-only;preview-blocked-until-runtime-admission'
    sourceManifest = Convert-ToWorkspacePath $inputPath $workspace
    samples = $samples
    limitations = @('No ROM, archive member, or DAE bytes were copied.', 'Existing DAE hashes were checked only when the referenced path existed.', 'Skeleton status is recorded evidence; this manifest is not an in-game compatibility admission.')
}
$parent = Split-Path -Parent $outputPath
if (!(Test-Path -LiteralPath $parent -PathType Container)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
[IO.File]::WriteAllText($outputPath, ($output | ConvertTo-Json -Depth 16), (New-Object Text.UTF8Encoding($false)))
[ordered]@{ ManifestPath = $outputPath; RelativePath = $outputRelative; Status = $output.status }
