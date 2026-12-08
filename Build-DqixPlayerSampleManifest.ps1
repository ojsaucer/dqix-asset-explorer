<#!
.SYNOPSIS
Builds a bounded, metadata-only sword/shield research sample.

.DESCRIPTION
Reads converter manifests and runtime evidence only. It never copies ROM bytes,
archive members, or DAE files and never edits an input. The default names are the
first numbered weapon/shield samples used by the existing player-model evidence;
use the name parameters to select a different, explicitly reviewed pair.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ConvertedManifestPath,
    [Parameter(Mandatory=$true)][string]$RuntimeEvidencePath,
    [Parameter(Mandatory=$true)][string]$OutputPath,
    [string]$SwordMemberName = 'p_w024.nsbmd',
    [string]$ShieldMemberName = 'p_s009.nsbmd',
    [double[]]$SwordTranslation = @(0, 0, 0),
    [double[]]$SwordRotationDegrees = @(0, 0, 0),
    [double[]]$SwordScale = @(1, 1, 1),
    [double[]]$ShieldTranslation = @(0, 0, 0),
    [double[]]$ShieldRotationDegrees = @(0, 0, 0),
    [double[]]$ShieldScale = @(1, 1, 1)
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

function Resolve-File([string]$Path, [string]$Label) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw "$Label not found: $Path" }
    return (Resolve-Path -LiteralPath $Path).Path
}
function Assert-Vector([double[]]$Value, [string]$Name, [bool]$NonZero) {
    if ($null -eq $Value -or $Value.Count -ne 3) { throw "$Name must contain exactly three numbers." }
    if ($NonZero -and ($Value -contains 0)) { throw "$Name scale components must be non-zero." }
}
function Hash-File([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Find-Dae([object]$Row) {
    $dir = [string]$Row.outputDirectory
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { return $null }
    $files = @(Get-ChildItem -LiteralPath $dir -Filter '*.dae' -File)
    if ($files.Count -eq 0) { return $null }
    $preferred = Join-Path $dir (([IO.Path]::GetFileNameWithoutExtension([string]$Row.memberName)) + '.dae')
    if (Test-Path -LiteralPath $preferred -PathType Leaf) { return (Resolve-Path -LiteralPath $preferred).Path }
    if ($files.Count -eq 1) { return $files[0].FullName }
    return $null
}
function New-Sample([object]$Row, [string]$Kind, [double[]]$Translation, [double[]]$Rotation, [double[]]$Scale, [string]$ManifestPath) {
    $dae = Find-Dae $Row
    $reasons = [Collections.Generic.List[string]]::new()
    if ([string]$Row.status -ne 'converted') { $reasons.Add('converter status is not converted') }
    if ($null -eq $dae) { $reasons.Add('exactly one DAE output could not be resolved') }
    $sourcePath = [string]$Row.sourcePath
    if (!(Test-Path -LiteralPath $sourcePath -PathType Leaf)) { $reasons.Add('member source path is unavailable') }
    $sourceHash = [string]$Row.archiveSHA256
    $memberHash = [string]$Row.memberSHA256
    $daeHash = $null
    if ($null -ne $dae) { $daeHash = Hash-File $dae }
    $status = 'accepted'
    if ($reasons.Count -gt 0) { $status = 'rejected' }
    return [ordered]@{
        id = ('player-' + $Kind.ToLowerInvariant() + '-sample')
        kind = $Kind
        status = $status
        rejectionReasons = @($reasons.ToArray())
        semanticStatus = 'unknown'
        skeletonStatus = 'unknown'
        source = [ordered]@{ archive = [string]$Row.archive; archiveSHA256 = $sourceHash; sourceSHA256 = $memberHash; manifestPath = $ManifestPath }
        member = [ordered]@{ name = [string]$Row.memberName; path = $sourcePath; memberSHA256 = $memberHash; bytes = [int64]$Row.memberBytes }
        dae = [ordered]@{ path = $dae; daeSHA256 = $daeHash }
        transform = [ordered]@{
            translation = @($Translation)
            rotationDegrees = @($Rotation)
            scale = @($Scale)
            coordinateSpace = 'research-explicit-local-transform'
        }
        provenance = [ordered]@{
            type = 'hash-bound-converted-model-and-runtime-evidence'
            converterProvenance = [string]$Row.provenance
            sourceManifest = $ManifestPath
            sourceManifestSHA256 = Hash-File $ManifestPath
            claim = 'Metadata-only sample; no replacement or in-game compatibility claim.'
        }
    }
}

Assert-Vector $SwordTranslation 'SwordTranslation' $false; Assert-Vector $SwordRotationDegrees 'SwordRotationDegrees' $false; Assert-Vector $SwordScale 'SwordScale' $true
Assert-Vector $ShieldTranslation 'ShieldTranslation' $false; Assert-Vector $ShieldRotationDegrees 'ShieldRotationDegrees' $false; Assert-Vector $ShieldScale 'ShieldScale' $true
$runtime = Resolve-File $RuntimeEvidencePath 'Runtime evidence'
$runtimeObject = Get-Content -LiteralPath $runtime -Raw | ConvertFrom-Json
if ($null -eq $runtimeObject.SchemaVersion) { throw 'Runtime evidence is not a recognized hash-bound evidence report.' }
$hasRuntimeRows = ($null -ne $runtimeObject.rows) -or ($null -ne $runtimeObject.Overlays)
if (!$hasRuntimeRows) { throw 'Runtime evidence contains neither rows nor overlays.' }
$rows = [Collections.Generic.List[object]]::new()
foreach ($pathValue in $ConvertedManifestPath) {
    foreach ($path in ($pathValue -split ',')) {
        if ([string]::IsNullOrWhiteSpace($path)) { continue }
        $manifest = Resolve-File $path 'Converted model manifest'
        $items = @(Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json | ForEach-Object { $_ })
        foreach ($item in $items) { $rows.Add([pscustomobject]@{ Model = $item; MemberName = [string]$item.memberName; Manifest = $manifest }) }
    }
}
function Select-Row([string]$Name) {
    $matches = [Collections.Generic.List[object]]::new()
    if ($rows.Count -eq 0) { throw 'Converted model manifests contained no rows.' }
    foreach ($candidate in $rows) {
        if ([string]$candidate.MemberName -ieq $Name) { $matches.Add($candidate) | Out-Null }
    }
    if ($matches.Count -ne 1) { throw "Expected exactly one converted-manifest row for $Name; found $($matches.Count) among $($rows.Count) rows (first=$($rows[0].MemberName))." }
    return $matches[0]
}
$swordRow = Select-Row $SwordMemberName; $shieldRow = Select-Row $ShieldMemberName
$samples = @(
    (New-Sample $swordRow.Model 'Sword' $SwordTranslation $SwordRotationDegrees $SwordScale $swordRow.Manifest),
    (New-Sample $shieldRow.Model 'Shield' $ShieldTranslation $ShieldRotationDegrees $ShieldScale $shieldRow.Manifest)
)
$output = [IO.Path]::GetFullPath($OutputPath)
$parent = Split-Path -Parent $output
if ($parent -and !(Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
$decompCommit = ''
if ($runtimeObject.PSObject.Properties['DecompCommit']) { $decompCommit = [string]$runtimeObject.DecompCommit }
$manifest = [ordered]@{
    schemaVersion = 1
    kind = 'bounded-dqix-player-equipment-sample-manifest'
    scope = 'research-only-metadata; sword-and-shield; no-ROM-or-asset-copy'
    status = if (@($samples | Where-Object status -eq 'rejected').Count -eq 0) { 'accepted-sample' } else { 'partially-rejected-sample' }
    skeletonStatus = 'unknown'
    runtimeEvidence = [ordered]@{ path = $runtime; sha256 = Hash-File $runtime; schemaVersion = [int]$runtimeObject.SchemaVersion; decompCommit = $decompCommit }
    samples = $samples
    provenance = [ordered]@{ builder = 'Build-DqixPlayerSampleManifest.ps1'; generatedAtUtc = [DateTime]::UtcNow.ToString('o'); inputManifests = @($rows | ForEach-Object { $_.Manifest } | Sort-Object -Unique); runtimeEvidencePath = $runtime; limitations = @('Semantic identity is not established by filename alone.', 'Skeleton compatibility remains unknown.', 'This manifest contains paths and hashes only; it is not an asset package.') }
}
[IO.File]::WriteAllText($output, ($manifest | ConvertTo-Json -Depth 12), (New-Object Text.UTF8Encoding($false)))
Write-Output "Wrote metadata-only sword/shield sample manifest: $output"
