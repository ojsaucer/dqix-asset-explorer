<#
.SYNOPSIS
Builds the public source-level map index from the prepared 2D OBG inventory.
.DESCRIPTION
Requires the complete 268-source minimap OBG corpus and binds each row to the
current source bytes by SHA256. This is a browse-only index: it does not create
native tile admissions, private audit coverage, assembled replacement assets, or
inspection PNGs. The viewer renders the assembled preview directly from each
hash-verified OBG source.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$InventoryPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixFileSafety.ps1"
$inventory = Get-DqixLocalPath $InventoryPath
if (!(Test-Path -LiteralPath $inventory -PathType Leaf)) { throw "Map source inventory missing: $inventory" }
$output = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) { throw 'Map source output must be fresh.' }
$records = @(Import-Csv -LiteralPath $inventory | Where-Object {
    $_.Source -match '^data\\pack_lv5\\minimap\.gp2 > [^>]+\.obg$'
} | Sort-Object Source)
if ($records.Count -ne 268) { throw "Expected the complete 268-source minimap OBG corpus; found $($records.Count)." }
Add-Type -AssemblyName System.Drawing
if (!('DqixObg' -as [type])) { Add-Type -Path "$PSScriptRoot\DqixGraphics.cs" -ReferencedAssemblies System.Drawing }
$namespace = Split-Path (Split-Path $inventory -Parent) -Leaf
$sources = [Collections.Generic.List[object]]::new()
foreach ($record in $records) {
    if ([string]::IsNullOrWhiteSpace($record.Id)) { throw "Map source row has no inventory id: $($record.Source)" }
    if (![IO.Path]::IsPathRooted($record.Path)) { throw "Map source path is not rooted: $($record.Source)" }
    if (!(Test-Path -LiteralPath $record.Path -PathType Leaf)) { throw "Map source file missing: $($record.Path)" }
    $bytes = [IO.File]::ReadAllBytes($record.Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
    $native = [DqixObg]::Read($bytes)
    $sources.Add([pscustomobject][ordered]@{
        Source = $record.Source
        SourcePath = $record.Path
        SourceSHA256 = $hash
        OriginalId = $namespace + ':' + $record.Id
        Name = [IO.Path]::GetFileNameWithoutExtension($record.Path)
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
    InventorySHA256 = (Get-FileHash -LiteralPath $inventory -Algorithm SHA256).Hash.ToLowerInvariant()
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'summary.json') -Encoding UTF8
$summary | ConvertTo-Json -Depth 4
