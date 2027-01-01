<#
.SYNOPSIS
Builds the public source-level map index from the prepared 2D OBG inventory.
.DESCRIPTION
Requires 268 distinct minimap OBG inventory rows and resolved source paths, and
binds each row to the current source bytes by SHA256. The supplied inventory is
the label-to-file authority; no independent corpus provenance is verified.
This is a browse-only index: it does not create
native tile admissions, private audit coverage, assembled replacement assets, or
inspection PNGs. The viewer renders the assembled preview directly from each
hash-verified OBG source.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$InventoryPath,
    [Parameter(Mandatory=$true)][string]$OutputPath,
    [Parameter(Mandatory=$true)][string]$DataRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
$inventory = Get-DqixLocalPath $InventoryPath
if (!(Test-Path -LiteralPath $inventory -PathType Leaf)) { throw "Map source inventory missing: $inventory" }
$data = Get-DqixLocalPath $DataRoot
if (!(Test-Path -LiteralPath $data -PathType Container)) { throw "Prepared data workspace missing: $data" }
$output = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) { throw 'Map source output must be fresh.' }
$records = @(Import-Csv -LiteralPath $inventory | Where-Object {
    $_.Source -match '^data\\pack_lv5\\minimap\.gp2 > [^>]+\.obg$'
} | Sort-Object Source)
if ($records.Count -ne 268) { throw "Expected a 268-source minimap OBG inventory; found $($records.Count)." }
function Read-DqixObgHeader([byte[]]$Bytes) {
    if ($Bytes.Length -lt 8) { throw 'Truncated OBG header.' }
    if ($Bytes[0] -eq 0 -or $Bytes[1] -eq 0) { throw 'OBG dimensions must be 1..255 tiles.' }
    if ($Bytes[2] -ne 0) { throw 'Only OBG mode 0 is supported.' }
    [long]$count = [long]$Bytes[4] -bor ([long]$Bytes[5] -shl 8) -bor ([long]$Bytes[6] -shl 16) -bor ([long]$Bytes[7] -shl 24)
    if ($count -lt 1 -or $count -gt 1024) { throw 'OBG tile count must be 1..1024.' }
    [int]$screenOffset = 40 + [int]$count * 32
    [int]$entries = [int]$Bytes[0] * [int]$Bytes[1]
    [int]$length = $screenOffset + $entries * 2
    if ($Bytes.Length -ne $length) { throw 'OBG length does not exactly match its native layout.' }
    for ($i = 0; $i -lt $entries; $i++) {
        [int]$entry = [int]$Bytes[$screenOffset + $i * 2] -bor ([int]$Bytes[$screenOffset + $i * 2 + 1] -shl 8)
        if (($entry -band 0xf000) -ne 0) { throw 'OBG screen entries must use palette bank 0.' }
        if (($entry -band 0x03ff) -ge $count) { throw 'OBG screen tile index exceeds its tile bank.' }
    }
    return [pscustomobject]@{ WidthTiles = [int]$Bytes[0]; HeightTiles = [int]$Bytes[1]; TileCount = [int]$count; ScreenOffset = $screenOffset }
}
$namespace = Split-Path (Split-Path $inventory -Parent) -Leaf
$sources = [Collections.Generic.List[object]]::new()
$sourceKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$idKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$pathKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($record in $records) {
    if ([string]::IsNullOrWhiteSpace($record.Id)) { throw "Map source row has no inventory id: $($record.Source)" }
    if (!$sourceKeys.Add($record.Source) -or !$idKeys.Add($record.Id)) { throw 'Map inventory contains duplicate Source or Id identities.' }
    if ([IO.Path]::IsPathRooted($record.Path)) {
        # Keep accepting legacy absolute paths, but only fully qualified local
        # drive paths. Drive-relative and root-relative spellings depend on CWD.
        if ($record.Path -notmatch '^[A-Za-z]:[\\/]') { throw 'Map source path must be a fully qualified local drive path.' }
        # Validate before GetFullPath can erase traversal.
        $pathRoot = [IO.Path]::GetPathRoot($record.Path)
        if (!(Test-DqixSafeRelativePath $record.Path.Substring($pathRoot.Length))) { throw 'Map source path contains unsafe path segments.' }
        $sourcePath = Get-DqixLocalPath $record.Path
    }
    else {
        # Current 2D inventories use build-relative paths. Resolve them only
        # against DataRoot and reject traversal/device/reparse-unsafe segments.
        $sourcePath = Resolve-DqixSafeRelativePath $data $record.Path 'Map source path'
    }
    if (!(Test-DqixInside $sourcePath $data)) { throw "Map source escapes the prepared data workspace: $($record.Source)" }
    if (!(Test-Path -LiteralPath $sourcePath -PathType Leaf)) { throw "Map source file missing: $sourcePath" }
    $relativePath = Get-DqixSafeRelativePath $sourcePath $data 'Map SourcePath'
    if (!$pathKeys.Add($sourcePath)) { throw 'Map inventory contains duplicate resolved source paths.' }
    $bytes = [IO.File]::ReadAllBytes($sourcePath)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
    $native = Read-DqixObgHeader $bytes
    $sources.Add([pscustomobject][ordered]@{
        Source = $record.Source
        SourcePath = $relativePath
        SourceSHA256 = $hash
        OriginalId = $namespace + ':' + $record.Id
        Name = [IO.Path]::GetFileNameWithoutExtension($sourcePath)
        Width = $native.WidthTiles * 8
        Height = $native.HeightTiles * 8
        TileCount = $native.TileCount
        PaletteOffset = 8
        PixelOffset = 40
        ScreenOffset = $native.ScreenOffset
        PreviewPath = ''
        Category = 'Environments'
        Language = 'Unknown'
        Disposition = 'source-preview-only'
    })
}
[void][IO.Directory]::CreateDirectory($output)
$sources | Export-Csv -LiteralPath (Join-Path $output 'obg-sources.csv') -NoTypeInformation -Encoding UTF8
$summary = [ordered]@{
    SchemaVersion = 1
    Kind = 'dqix-public-map-sources'
    Sources = $sources.Count
    NativeTileTargets = 0
    InspectionPreviews = 0
    NativeAdmissions = 0
    PaletteGuesses = 0
    AssembledPreviewsAreReplacementAssets = $false
    Scope = 'source-preview-only'
    SourcePathRoot = 'prepared-data-workspace'
    InventorySHA256 = (Get-FileHash -LiteralPath $inventory -Algorithm SHA256).Hash.ToLowerInvariant()
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding UTF8
$summary | ConvertTo-Json -Depth 4
