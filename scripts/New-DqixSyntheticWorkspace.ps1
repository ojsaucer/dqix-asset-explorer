# Build a small, deterministic, ROM-free synthetic workspace for the Avalonia app.
#
# The workspace contains no Dragon Quest IX data and no ROM-derived bytes. Its catalog rows,
# names, statistics, palettes and images are synthetic test fixtures. The only copied bytes are
# the three committed QA-05 synthetic fixtures under tests/qa/synthetic (unit.nsbmd, unit.nsbtx,
# unit.nsbtca), renamed with clearly synthetic model codes.
#
# Usage:
#   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\New-DqixSyntheticWorkspace.ps1 -OutputPath J:\dqix-synthetic-workspace-2026-12-31\workspace
#
# The target must be absent or empty. -Force replaces an existing folder only when it carries the
# synthetic-workspace manifest kind.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [switch]$Force
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Write-TextFile([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllText($Path, (($Text -replace "`r`n", "`n") -replace "`r", "`n"), $utf8)
}

function Write-BinaryFile([string]$Path, [byte[]]$Bytes) {
    $dir = Split-Path -Parent $Path
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllBytes($Path, $Bytes)
}

function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-Sha256Text([string]$Text) {
    return Get-Sha256Bytes ($utf8.GetBytes($Text))
}

function ConvertTo-StableJson($Value) {
    return (($Value | ConvertTo-Json -Depth 20) -replace "`r`n", "`n") + "`n"
}

# ----- deterministic PNG writer (stored deflate blocks; no timestamp, no external library) -----

[uint32]$script:CrcPoly = [uint32]3988292384
[uint32]$script:UIntMax = [uint32]::MaxValue
$script:CrcTable = New-Object 'uint32[]' 256
for ($n = 0; $n -lt 256; $n++) {
    [uint32]$c = [uint32]$n
    for ($k = 0; $k -lt 8; $k++) {
        if (($c -band [uint32]1) -ne [uint32]0) { $c = [uint32]($script:CrcPoly -bxor ($c -shr 1)) }
        else { $c = [uint32]($c -shr 1) }
    }
    $script:CrcTable[$n] = $c
}

function Get-Crc32([byte[]]$Data) {
    [uint32]$crc = $script:UIntMax
    foreach ($b in $Data) {
        $idx = [int](($crc -bxor [uint32]$b) -band [uint32]255)
        $crc = [uint32]($script:CrcTable[$idx] -bxor ($crc -shr 8))
    }
    return [uint32]($crc -bxor $script:UIntMax)
}

function Write-U32BE([IO.Stream]$Stream, [uint32]$Value) {
    $Stream.WriteByte([byte](($Value -shr 24) -band 0xFF))
    $Stream.WriteByte([byte](($Value -shr 16) -band 0xFF))
    $Stream.WriteByte([byte](($Value -shr 8) -band 0xFF))
    $Stream.WriteByte([byte]($Value -band 0xFF))
}

function Write-PngChunk([IO.Stream]$Stream, [string]$Type, [byte[]]$Data) {
    Write-U32BE $Stream ([uint32]$Data.Length)
    $typeBytes = [Text.Encoding]::ASCII.GetBytes($Type)
    $Stream.Write($typeBytes, 0, 4)
    if ($Data.Length -gt 0) { $Stream.Write($Data, 0, $Data.Length) }
    $crcInput = New-Object byte[] (4 + $Data.Length)
    [Buffer]::BlockCopy($typeBytes, 0, $crcInput, 0, 4)
    if ($Data.Length -gt 0) { [Buffer]::BlockCopy($Data, 0, $crcInput, 4, $Data.Length) }
    Write-U32BE $Stream (Get-Crc32 $crcInput)
}

function New-SyntheticPng([int]$Width, [int]$Height, [int]$Variant) {
    $palettes = @(
        @(@(0, 0, 0, 0), @(0, 214, 200, 255), @(236, 84, 208, 255), @(250, 208, 72, 255)),
        @(@(0, 0, 0, 0), @(92, 140, 255, 255), @(255, 110, 90, 255), @(120, 230, 110, 255)),
        @(@(0, 0, 0, 0), @(236, 84, 208, 255), @(250, 208, 72, 255), @(0, 214, 200, 255))
    )
    $palette = $palettes[$Variant % $palettes.Count]
    $rowBytes = 1 + ($Width * 4)
    $raw = New-Object byte[] ($rowBytes * $Height)
    for ($y = 0; $y -lt $Height; $y++) {
        $row = $y * $rowBytes
        $raw[$row] = 0
        for ($x = 0; $x -lt $Width; $x++) {
            $index = 0
            if ($x -lt 2 -or $y -lt 2 -or $x -ge ($Width - 2) -or $y -ge ($Height - 2)) {
                $index = 1
            }
            else {
                $cx = [math]::Floor(($x - 2) / 4)
                $cy = [math]::Floor(($y - 2) / 4)
                if ((($cx + $cy) % 4) -eq 0) { $index = 0 }
                else { $index = 1 + ([int](($cx * 3 + $cy * 2 + $Variant) % 3)) }
            }
            $colour = $palette[$index]
            $at = $row + 1 + ($x * 4)
            $raw[$at] = [byte]$colour[0]
            $raw[$at + 1] = [byte]$colour[1]
            $raw[$at + 2] = [byte]$colour[2]
            $raw[$at + 3] = [byte]$colour[3]
        }
    }

    # zlib stream: 0x78 0x01, one final stored deflate block, Adler-32 of the raw scanlines.
    [uint32]$a = 1
    [uint32]$b = 0
    foreach ($value in $raw) {
        $a = ($a + $value) % 65521
        $b = ($b + $a) % 65521
    }
    [uint32]$adler = [uint32](($b -shl 16) -bor $a)

    $z = New-Object IO.MemoryStream
    $z.WriteByte(0x78)
    $z.WriteByte(0x01)
    $z.WriteByte(0x01)
    $len = $raw.Length
    $z.WriteByte([byte]($len -band 0xFF))
    $z.WriteByte([byte](($len -shr 8) -band 0xFF))
    $nlen = (-bnot $len) -band 0xFFFF
    $z.WriteByte([byte]($nlen -band 0xFF))
    $z.WriteByte([byte](($nlen -shr 8) -band 0xFF))
    $z.Write($raw, 0, $raw.Length)
    Write-U32BE $z $adler
    $zlib = $z.ToArray()
    $z.Dispose()

    $ihdr = New-Object IO.MemoryStream
    Write-U32BE $ihdr ([uint32]$Width)
    Write-U32BE $ihdr ([uint32]$Height)
    $ihdr.WriteByte(8)
    $ihdr.WriteByte(6)
    $ihdr.WriteByte(0)
    $ihdr.WriteByte(0)
    $ihdr.WriteByte(0)
    $ihdrBytes = $ihdr.ToArray()
    $ihdr.Dispose()

    $png = New-Object IO.MemoryStream
    $png.Write([byte[]]@(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A), 0, 8)
    Write-PngChunk $png 'IHDR' $ihdrBytes
    Write-PngChunk $png 'IDAT' $zlib
    Write-PngChunk $png 'IEND' (New-Object byte[] 0)
    $bytes = $png.ToArray()
    $png.Dispose()
    return ,$bytes
}

# ----- target folder safety -----

$target = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $target -PathType Leaf) { throw "Output path is a file: $target" }
if (Test-Path -LiteralPath $target -PathType Container) {
    $existing = @(Get-ChildItem -LiteralPath $target -Force -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        if (!$Force) { throw "Output folder is not empty: $target . Pass -Force to replace an existing synthetic workspace." }
        $manifest = Join-Path $target 'synthetic-workspace-manifest.json'
        $kind = ''
        if (Test-Path -LiteralPath $manifest -PathType Leaf) {
            try { $kind = [string](Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json).kind } catch { $kind = '' }
        }
        if ($kind -cne 'dqix-synthetic-workspace') { throw "Refusing to replace a non-empty folder that is not a synthetic workspace: $target" }
        $extended = '\\?\' + $target
        [IO.Directory]::Delete($extended, $true)
    }
}
[void][IO.Directory]::CreateDirectory($target)

# ----- verified QA-05 synthetic fixtures -----

$repoRoot = Split-Path -Parent $PSScriptRoot
$fixtureRoot = Join-Path $repoRoot 'tests\qa\synthetic'
$fixtureManifestPath = Join-Path $fixtureRoot 'MANIFEST.json'
if (!(Test-Path -LiteralPath $fixtureManifestPath -PathType Leaf)) { throw "QA-05 synthetic fixture manifest is missing: $fixtureManifestPath" }
$fixtureManifest = Get-Content -LiteralPath $fixtureManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$fixtureBytes = @{}
foreach ($fixtureName in @('unit.nsbmd', 'unit.nsbtx', 'unit.nsbca')) {
    $entry = @($fixtureManifest.files | Where-Object { $_.path -eq $fixtureName }) | Select-Object -First 1
    if ($null -eq $entry) { throw "QA-05 fixture manifest has no entry for $fixtureName" }
    $fixturePath = Join-Path $fixtureRoot $fixtureName
    if (!(Test-Path -LiteralPath $fixturePath -PathType Leaf)) { throw "QA-05 fixture is missing: $fixturePath" }
    $bytes = [IO.File]::ReadAllBytes($fixturePath)
    $hash = Get-Sha256Bytes $bytes
    if ($bytes.Length -ne [int]$entry.bytes -or $hash -cne ([string]$entry.sha256).ToLowerInvariant()) {
        throw "QA-05 fixture $fixtureName does not match its manifest hash or size."
    }
    $fixtureBytes[$fixtureName] = $bytes
}

$syntheticRomSha = Get-Sha256Text 'dqix-synthetic-workspace:no-rom'
$written = New-Object System.Collections.ArrayList
function Add-File([string]$Relative, [byte[]]$Bytes) {
    $full = Join-Path $target ($Relative -replace '/', '\')
    Write-BinaryFile $full $Bytes
    [void]$script:written.Add([ordered]@{ path = $Relative; bytes = [long]$Bytes.Length; sha256 = (Get-Sha256Bytes $Bytes) })
}
function Add-Text([string]$Relative, [string]$Text) {
    Add-File $Relative ($utf8.GetBytes((($Text -replace "`r`n", "`n") -replace "`r", "`n")))
}

# ----- synthetic models, textures, palettes and animation fixtures -----

$models = @(
    [ordered]@{ code = 'synthA'; name = 'Synthetic Quad'; bestiary = 1; level = 1; hp = 10; mp = 2; attack = 3; defence = 4; agility = 5; experience = 6; gold = 7; textureCount = 2; pngVariant = 0; pngVariantAlt = 2 },
    [ordered]@{ code = 'synthB'; name = 'Synthetic Cube'; bestiary = 2; level = 2; hp = 20; mp = 4; attack = 6; defence = 8; agility = 10; experience = 12; gold = 14; textureCount = 1; pngVariant = 1; pngVariantAlt = 1 }
)

$textureRows = New-Object System.Collections.ArrayList
$inventoryRows = New-Object System.Collections.ArrayList
$entityList = New-Object System.Collections.ArrayList
$fixtureUse = New-Object System.Collections.ArrayList

foreach ($model in $models) {
    $code = [string]$model.code
    foreach ($suffix in @('nsbmd', 'nsbtx', 'nsbca')) {
        $fixtureName = 'unit.' + $suffix
        $dest = 'UNPACKED/synthetic/' + $code + '.' + $suffix
        Add-File $dest $fixtureBytes[$fixtureName]
        $sig = switch ($suffix) { 'nsbmd' { 'BMD0' } 'nsbtx' { 'BTX0' } default { 'BCA0' } }
        [void]$inventoryRows.Add([ordered]@{
            Id = 'synthetic:file:' + $code + '.' + $suffix
            Source = 'SYNTHETIC/' + $code + '.' + $suffix
            Path = $dest
            Extension = '.' + $suffix
            Bytes = [long]$fixtureBytes[$fixtureName].Length
            Status = 'synthetic fixture'
            Signature = $sig
            Parent = ''
            SHA256 = Get-Sha256Bytes $fixtureBytes[$fixtureName]
        })
        [void]$fixtureUse.Add([ordered]@{ workspacePath = $dest; sourceFixture = 'tests/qa/synthetic/' + $fixtureName; bytes = [long]$fixtureBytes[$fixtureName].Length; sha256 = Get-Sha256Bytes $fixtureBytes[$fixtureName] })
    }

    $entityId = 'monster:' + (9000 + [int]$model.bestiary).ToString('0000')
    $resourceList = New-Object System.Collections.ArrayList
    [void]$resourceList.Add([ordered]@{ ResourceId = 'synthetic:model:' + $code + '.nsbmd'; RelativePath = 'UNPACKED/synthetic/' + $code + '.nsbmd'; Family = 'model'; Role = 'model'; Confidence = 'synthetic'; Evidence = [ordered]@{ Source = 'synthetic test fixture'; Record = 'UNPACKED/synthetic/' + $code + '.nsbmd'; Note = 'QA-05 synthetic quad; not game data.' } })
    [void]$resourceList.Add([ordered]@{ ResourceId = 'synthetic:texture:' + $code + '.nsbtx'; RelativePath = 'UNPACKED/synthetic/' + $code + '.nsbtx'; Family = 'texture'; Role = 'texture'; Confidence = 'synthetic'; Evidence = [ordered]@{ Source = 'synthetic test fixture'; Record = 'UNPACKED/synthetic/' + $code + '.nsbtx'; Note = 'One 8x8 synthetic image; not game data.' } })
    [void]$resourceList.Add([ordered]@{ ResourceId = 'synthetic:animation:' + $code + '.nsbca'; RelativePath = 'UNPACKED/synthetic/' + $code + '.nsbca'; Family = 'animation'; Role = 'animation'; Confidence = 'synthetic'; Evidence = [ordered]@{ Source = 'synthetic test fixture'; Record = 'UNPACKED/synthetic/' + $code + '.nsbca'; Note = 'Four still frames; not game data.' } })

    [void]$entityList.Add([ordered]@{
        EntityId = $entityId
        EntityType = 'monster'
        Names = @([ordered]@{ Language = 'en'; Name = [string]$model.name; Kind = 'synthetic'; Confidence = 'synthetic' })
        Resources = @($resourceList.ToArray())
        Metadata = [ordered]@{
            SharedModelGroup = $code
            SharedModelGroupConfidence = 'synthetic'
            Level = [int]$model.level
            Family = 0
            Metal = $false
            Hp = [int]$model.hp
            Mp = [int]$model.mp
            Attack = [int]$model.attack
            Defence = [int]$model.defence
            Defense = [int]$model.defence
            Agility = [int]$model.agility
            Experience = [int]$model.experience
            Gold = [int]$model.gold
            TextureCount = [int]$model.textureCount
            AnimationCount = 1
            VariantCount = 1
            RenderingSupport = 'Synthetic fixture only; no game renderer claim.'
            ExportSupport = 'Synthetic fixture only.'
        }
        Synthetic = $true
    })

    $pngCount = if ([int]$model.textureCount -gt 1) { 2 } else { 1 }
    for ($t = 0; $t -lt $pngCount; $t++) {
        $texId = $code + '_0' + $t
        $variant = if ($t -eq 0) { [int]$model.pngVariant } else { [int]$model.pngVariantAlt }
        $pngBytes = New-SyntheticPng 32 32 $variant
        Add-File ('TEXTURE_LIBRARY/thumbnails/' + $texId + '.png') $pngBytes
        Add-File ('TEXTURE_LIBRARY/textures/' + $texId + '.png') $pngBytes
        [void]$textureRows.Add([ordered]@{
            AssetId = $texId
            SourceTexture = ([string]$model.name) + ' texture ' + $t + ' (synthetic)'
            Source = 'SYNTHETIC/enemy.gp2!' + $code + '.mon!' + $code + '.nsbmd'
            Category = 'Synthetic'
            Subcategory = 'Monster fixture'
            ThumbnailPath = 'thumbnails/' + $texId + '.png'
            Path = 'textures/' + $texId + '.png'
            SourcePath = 'UNPACKED/synthetic/' + $code + '.nsbtx'
            OriginalId = 'synthetic:texture:' + $texId
            Kind = 'synthetic-texture'
            Tags = 'synthetic'
            Palette = $texId + '_pl'
            PaletteSource = 'Synthetic 4-entry test palette (not game colors)'
            Layout = 'synthetic 32x32 tile'
            Language = 'en'
            PixelHash = Get-Sha256Bytes $pngBytes
            SourceSHA256 = Get-Sha256Bytes $fixtureBytes['unit.nsbtx']
            ReplacementReadiness = 'Synthetic test fixture only'
            ClassificationConfidence = 'Synthetic'
            Width = 32
            Height = 32
            OccurrenceCount = 1
        })
    }
}

$textureHeader = 'AssetId,SourceTexture,Source,Category,Subcategory,ThumbnailPath,Path,SourcePath,OriginalId,Kind,Tags,Palette,PaletteSource,Layout,Language,PixelHash,SourceSHA256,ReplacementReadiness,ClassificationConfidence,Width,Height,OccurrenceCount'
$textureLines = New-Object System.Collections.ArrayList
[void]$textureLines.Add($textureHeader)
foreach ($row in $textureRows) {
    $values = @($row.AssetId, $row.SourceTexture, $row.Source, $row.Category, $row.Subcategory, $row.ThumbnailPath, $row.Path, $row.SourcePath, $row.OriginalId, $row.Kind, $row.Tags, $row.Palette, $row.PaletteSource, $row.Layout, $row.Language, $row.PixelHash, $row.SourceSHA256, $row.ReplacementReadiness, $row.ClassificationConfidence, [string]$row.Width, [string]$row.Height, [string]$row.OccurrenceCount)
    foreach ($value in $values) { if (([string]$value).Contains(',')) { throw 'Synthetic texture CSV value contains a comma.' } }
    [void]$textureLines.Add(($values -join ','))
}
Add-Text 'TEXTURE_LIBRARY/assets.csv' (($textureLines -join "`n") + "`n")

$inventoryHeader = 'Id,Source,Path,Extension,Bytes,Status,Signature,Parent,SHA256'
$inventoryLines = New-Object System.Collections.ArrayList
[void]$inventoryLines.Add($inventoryHeader)
foreach ($row in $inventoryRows) {
    [void]$inventoryLines.Add((@($row.Id, $row.Source, $row.Path, $row.Extension, [string]$row.Bytes, $row.Status, $row.Signature, $row.Parent, $row.SHA256) -join ','))
}
Add-Text 'TEXTURE_EXPORT/files.csv' (($inventoryLines -join "`n") + "`n")

$semanticIndex = [ordered]@{
    Kind = 'dqix-semantic-index'
    SchemaVersion = 1
    Synthetic = $true
    ContainsGameData = $false
    Note = 'Synthetic test entities only. No Dragon Quest IX ROM or ROM-derived data is used.'
    RomSHA256 = $syntheticRomSha
    Entities = @($entityList.ToArray())
}
$semanticText = ConvertTo-StableJson $semanticIndex
Add-Text 'SEMANTIC_INDEX/semantic-index.json' $semanticText
$semanticBytes = $utf8.GetBytes($semanticText)
$semanticManifest = [ordered]@{
    Kind = 'dqix-semantic-index-manifest'
    SchemaVersion = 1
    Status = 'complete'
    Synthetic = $true
    ContainsGameData = $false
    Generator = 'scripts/New-DqixSyntheticWorkspace.ps1'
    SourceFingerprint = 'synthetic-workspace-v1'
    RomSHA256 = $syntheticRomSha
    Output = [ordered]@{ Path = 'semantic-index.json'; SHA256 = (Get-Sha256Bytes $semanticBytes); Bytes = [long]$semanticBytes.Length }
}
Add-Text 'SEMANTIC_INDEX/semantic-index.manifest.json' (ConvertTo-StableJson $semanticManifest)

Add-Text 'checkpoint/viewer-checkpoint.json' (ConvertTo-StableJson ([ordered]@{
    SchemaVersion = 1
    Kind = 'dqix-synthetic-checkpoint'
    Synthetic = $true
    ContainsGameData = $false
    RomSHA256 = $syntheticRomSha
    Note = 'Minimal synthetic checkpoint for the semantic index only. It is not an accepted game preparation checkpoint.'
}))

Add-Text 'FONT_MASK_LIBRARY/manifest.json' (ConvertTo-StableJson ([ordered]@{
    Kind = 'dqix-synthetic-font-mask-library'
    SchemaVersion = 1
    Synthetic = $true
    ContainsGameData = $false
    Entries = @()
}))

Add-Text 'SYNTHETIC_WORKSPACE.txt' @"
SYNTHETIC WORKSPACE - NO DRAGON QUEST IX DATA

This folder was made by scripts/New-DqixSyntheticWorkspace.ps1.
It contains no ROM and no ROM-derived data.
Every name, number, palette and image here is a synthetic test fixture.
Use it for automated UI and Linux testing only.
"@

$fileList = @($written.ToArray())
$totalBytes = [long]0
foreach ($item in $fileList) { $totalBytes += [long]$item.bytes }
$workspaceManifest = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-synthetic-workspace'
    synthetic = $true
    containsGameData = $false
    noRom = $true
    generatedBy = 'scripts/New-DqixSyntheticWorkspace.ps1'
    note = 'Synthetic workspace from existing QA-05 fixtures and generated catalog rows. No Dragon Quest IX ROM or ROM-derived data is used. All names, numbers, palettes and images are synthetic.'
    romSha256 = $syntheticRomSha
    sourceFixtures = @($fixtureUse.ToArray())
    fileCount = $fileList.Count
    totalBytes = $totalBytes
    files = $fileList
}
$manifestText = ConvertTo-StableJson $workspaceManifest
Add-Text 'synthetic-workspace-manifest.json' $manifestText

$manifestBytes = [IO.File]::ReadAllBytes((Join-Path $target 'synthetic-workspace-manifest.json'))
$allFiles = @(Get-ChildItem -LiteralPath $target -Recurse -File)
$allBytes = [long]0
foreach ($file in $allFiles) { $allBytes += $file.Length }
$clock.Stop()
Write-Output ('SYNTHETIC_WORKSPACE|path=' + $target + '|files=' + $allFiles.Count + '|bytes=' + $allBytes + '|elapsedMs=' + [int][Math]::Round($clock.Elapsed.TotalMilliseconds) + '|manifestSha256=' + (Get-Sha256Bytes $manifestBytes))
