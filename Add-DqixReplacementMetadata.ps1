<#
.SYNOPSIS
Adds portable, content-verified source identities and native replacement metadata.
.DESCRIPTION
Mapping does not imply encoding support. Unknown offsets/dependencies remain explicit.
AdditionalInventoryPaths retains optional extracted-source ancestry by namespace.
Per-tile palette mappings are recomputed from byte-hashed screen references. A -1
bank is only valid for an unreferenced all-zero transparent tile; no opaque editing
or blanket palette-bank selection is authorized by this read-only mapping.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CandidateDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string[]]$AdditionalResourcesPaths=@(),
    [string[]]$AdditionalInventoryPaths=@(),
    [switch]$VerifiedRawMaterialContexts,
    [string]$Workspace,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if($VerifiedRawMaterialContexts){
    & "$PSScriptRoot\Add-DqixVerifiedRawMetadata.ps1" -CandidateDirectory $CandidateDirectory -OutputDirectory $OutputDirectory
    return
}
Add-Type -AssemblyName System.Drawing
foreach ($helper in @('DqixAssetContainers','DqixGraphics','DqixTextureEvidence')) {
    if (!($helper -as [type])) {
        if ($helper -eq 'DqixAssetContainers') { Add-Type -Path "$PSScriptRoot\$helper.cs" }
        else { Add-Type -Path "$PSScriptRoot\$helper.cs" -ReferencedAssemblies System.Drawing }
    }
}
if (!$Workspace) { $Workspace = $PSScriptRoot }
$root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
$inputRoot=(Resolve-Path -LiteralPath $CandidateDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Choose a fresh metadata directory: $output" }
$rows=@(Import-Csv -LiteralPath "$inputRoot\candidates.csv")
$inventory=@{}
foreach ($export in @('TEXTURE_EXPORT','TEXTURE_EFFECTS','TEXTURE_2D')) {
    if ($export -eq 'TEXTURE_EFFECTS' -and !(Test-Path -LiteralPath "$root\$export\files.csv")) { continue }
    foreach ($record in (Import-Csv -LiteralPath "$root\$export\files.csv")) {
        $id=if ($export -eq 'TEXTURE_2D') { $record.Id } else { $record.Id }
        $inventory[$export+':'+$id]=$record
    }
}
foreach ($path in $AdditionalInventoryPaths) {
    $path=(Resolve-Path -LiteralPath $path).Path
    $namespace=[IO.Path]::GetFileName([IO.Path]::GetDirectoryName($path))
    foreach ($record in (Import-Csv -LiteralPath $path)) {
        $key=$namespace+':'+$record.Id
        if ($inventory.ContainsKey($key)) { throw "Duplicate additional inventory identity: $key" }
        $inventory[$key]=$record
    }
}
$bySourcePath=@{}
foreach ($record in $inventory.Values) {
    if ($record.PSObject.Properties['Extension']) { $bySourcePath[$record.Path]=$record }
}
$extra=@{}
foreach ($path in $AdditionalResourcesPaths) {
    foreach ($record in (Import-Csv -LiteralPath $path)) { $extra[$record.Key]=$record }
}
$hashes=@{}; $resources=@{}; $sprites=@{}; $tiles=@{}
$reviews=[Collections.Generic.List[object]]::new()
foreach ($review in (Import-Csv -LiteralPath "$inputRoot\review.csv")) { $reviews.Add($review) }
function ResolvePath([string]$Path) {
    if ([string]::IsNullOrEmpty($Path)) { return $Path }
    if (![IO.Path]::IsPathRooted($Path)) { return [IO.Path]::GetFullPath((Join-Path $root ($Path -replace '/', '\'))) }
    $full=[IO.Path]::GetFullPath($Path)
    if ($full.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase) -or $full -ieq $root) { return $full }
    $parts=$full.Replace('\','/').Split([char[]]@('/'),[StringSplitOptions]::RemoveEmptyEntries)
    $anchors=@('UNPACKED','FONT_MASK_LIBRARY','SYMBOL_LIBRARY_ROM','TEXTURE_EXPORT','TEXTURE_2D','TEXTURE_MAPS','TEXTURE_WRAPPED','TEXTURE_CANDIDATES','TEXTURE_CONTEXT','TEXTURE_METADATA','TEXTURE_LIBRARY','checkpoint','UNIVERSAL_INVENTORY')
    for ($start=0; $start -lt $parts.Length; $start++) {
        if ($anchors -contains $parts[$start]) {
            return [IO.Path]::GetFullPath((Join-Path $root ($parts[$start..($parts.Length-1)] -join '\')))
        }
    }
    return $full
}
function Relative([string]$Path) {
    $full=ResolvePath $Path
    if (!$full.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)) {
        throw "Source lies outside the portable workspace root: $full"
    }
    return $full.Substring($root.Length+1)
}
function FileHash([string]$Path) {
    $Path=ResolvePath $Path
    if (!$hashes.ContainsKey($Path)) { $hashes[$Path]=[DqixAssetContainers]::Hash([IO.File]::ReadAllBytes($Path)) }
    return $hashes[$Path]
}
$mapped=0; $blocked=0
foreach ($row in $rows) {
    $CancellationToken.ThrowIfCancellationRequested()
    $sourceKey=[DqixAssetContainers]::Hash([Text.Encoding]::UTF8.GetBytes($row.Source))
    $sourcePath=ResolvePath $row.SourcePath
    $imagePath=ResolvePath $row.ImagePath
    $paletteSourcePath=if ($row.PalettePath) { ResolvePath $row.PalettePath } else { '' }
    $relative=Relative $sourcePath
    $sourceHash=FileHash $sourcePath
    $chain=@($row.Source -split ' > ')
    $metadata=[ordered]@{
        SchemaVersion=1; Source=$row.Source; SourceSHA256=$sourceHash; Kind=$row.Kind
        OriginalArchiveMembers=$chain; ArchiveMemberIndicesVerified=$false
        StableTargetKey=[DqixAssetContainers]::Hash([Text.Encoding]::UTF8.GetBytes(
            ($row.Source+'|'+$row.SourceTexture+'|'+$row.Palette+'|'+$row.Kind+'|'+$row.Layout)))
        SharedPaletteMustNotBeGloballyReplaced=$true
        PaletteSource=$row.PaletteSource; PaletteRelativePath=''; PaletteSHA256=''
        ApprovedImageRelativePath=Relative $imagePath
        NativeLayout=$row.Layout; Bindings=($row.Bindings -replace [regex]::Escape($root+'\'),''); EncodingVerified=$false
    }
    $readiness='MappedReadOnly'
    try {
        if ($paletteSourcePath) {
            $metadata.PaletteRelativePath=Relative $paletteSourcePath
            $metadata.PaletteSHA256=FileHash $paletteSourcePath
        }
        $decoded=$sourcePath
        $originId=$row.OriginalId
        if ($originId.Contains(':alias:')) {
            $originId=$originId.Substring($originId.IndexOf(':alias:')+7)
            if (!$inventory.ContainsKey($originId)) { throw 'Archive alias canonical member metadata unavailable.' }
            $decoded=ResolvePath $inventory[$originId].Path
            $metadata.ArchiveAliasOf=$inventory[$originId].Source
        }
        if ($row.PSObject.Properties['DecodedSourcePath'] -and $row.DecodedSourcePath) { $decoded=ResolvePath $row.DecodedSourcePath }
        elseif ($extra.ContainsKey($row.OriginalId)) { $decoded=ResolvePath $extra[$row.OriginalId].Decoded }
        elseif ($inventory.ContainsKey($originId) -and $originId.StartsWith('TEXTURE_EXPORT:')) {
            $record=$inventory[$originId]
            if ($record.Status -eq 'unresolved' -and $record.Extension -in @('.nsbmd','.nsbtx','.nsbtp')) {
                $decoded="$root\TEXTURE_COMPRESSED\$($record.Parent)\input\$($record.Id)$($record.Extension)"
                $metadata.Compression='LZ10'
            }
        }
        $metadata.DecodedRelativePath=Relative $decoded
        $metadata.DecodedSHA256=FileHash $decoded
        if ($extra.ContainsKey($row.OriginalId)) {
            $metadata.WrapperChain=$extra[$row.OriginalId].WrapperChain
            $originId=$extra[$row.OriginalId].RootOriginalId
        }
        $ancestors=[Collections.Generic.List[object]]::new()
        $visited=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $ancestorId=$originId
        while ($inventory.ContainsKey($ancestorId)) {
            if (!$visited.Add($ancestorId)) { throw 'Archive ancestry cycle in source inventory.' }
            $ancestor=$inventory[$ancestorId]
            $ancestors.Add([ordered]@{
                Source=$ancestor.Source; RelativePath=Relative $ancestor.Path
                SHA256=FileHash $ancestor.Path; ArchiveIndexVerified=$false
            })
            if (!$ancestor.Parent) { break }
            $namespace=$ancestorId.Substring(0,$ancestorId.IndexOf(':'))
            $ancestorId=$namespace+':'+$ancestor.Parent
        }
        $metadata.AncestorResources=@($ancestors.ToArray())
        if ($row.Kind -eq 'nitro-texture') {
            if (!$resources.ContainsKey($decoded)) { $resources[$decoded]=[DqixTextureEvidence]::Read($decoded) }
            $resource=$resources[$decoded]
            $texture=$null; $matches=0
            foreach ($entry in $resource.Textures) {
                if ($entry.Name -ceq $row.SourceTexture) { $texture=$entry; $matches++ }
            }
            if ($matches -ne 1) { throw 'Texture name does not uniquely identify an entry; exact entry identity is required.' }
            $metadata.TextureEntryIndex=$texture.EntryIndex
            $metadata.TextureNameBytes=[Convert]::ToBase64String($texture.NameBytes)
            $metadata.TextureBlockOffset=$texture.BlockOffset
            $metadata.PixelOffset=$texture.DataOffset
            $metadata.PixelLength=$texture.Data.Length
            $metadata.ExtraOffset=$texture.ExtraOffset
            $metadata.ExtraLength=$texture.Extra.Length
            $metadata.DSFormat=$texture.Format
            $metadata.TextureParameters=$texture.Params
            $metadata.Width=$texture.Width; $metadata.Height=$texture.Height
            $metadata.ColorZeroTransparent=(($texture.Params -band (1 -shl 29)) -ne 0)
            if ($texture.Format -ne 7) {
                $palettePath=$paletteSourcePath
                if ($bySourcePath.ContainsKey($row.PalettePath)) {
                    $bySourcePathKey=$row.PalettePath
                    $pr=$bySourcePath[$bySourcePathKey]
                    if ($pr.PSObject.Properties['Extension'] -and $pr.Extension -in @('.nsbmd','.nsbtx') -and $pr.Status -eq 'unresolved') {
                        $palettePath="$root\TEXTURE_COMPRESSED\$($pr.Parent)\input\$($pr.Id)$($pr.Extension)"
                    }
                }
                if ($inventory.ContainsKey(($row.OriginalId)) -and $palettePath -eq $sourcePath) { $palettePath=$decoded }
                # Palette source may itself be a decoded compressed Nitro resource.
                if ([IO.Path]::GetExtension($palettePath) -notin @('.nsbmd','.nsbtx') -or
                    [DqixAssetContainers]::Signature([IO.File]::ReadAllBytes($palettePath)) -notin @('BMD0','BTX0')) {
                    if ($row.PaletteSource -ceq $row.Source) { $palettePath=$decoded }
                    else { throw 'Palette needs its exact decoded-resource mapping.' }
                }
                if (!$resources.ContainsKey($palettePath)) { $resources[$palettePath]=[DqixTextureEvidence]::Read($palettePath) }
                $palette=$null; $matches=0
                foreach ($entry in $resources[$palettePath].Palettes) {
                    if ($entry.Name -ceq $row.Palette) { $palette=$entry; $matches++ }
                }
                if ($matches -ne 1) { throw 'Palette name does not uniquely identify a native entry.' }
                $metadata.PaletteDecodedRelativePath=Relative $palettePath
                $metadata.PaletteEntryIndex=$palette.EntryIndex
                $metadata.PaletteNameBytes=[Convert]::ToBase64String($palette.NameBytes)
                $metadata.PaletteOffset=$palette.DataOffset
            }
        }
        elseif ($row.Kind -eq 'sprite-part') {
            if ($row.Layout -notmatch 'frame=(\d+); part=(\d+)') { throw 'Native sprite frame/part indices missing.' }
            $f=[int]$Matches[1]; $p=[int]$Matches[2]
            if (!$sprites.ContainsKey($decoded)) { $sprites[$decoded]=[DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes($decoded)) }
            $sprite=$sprites[$decoded]; $part=$sprite.Frames[$f].Parts[$p]
            $metadata.FrameIndex=$f; $metadata.PartIndex=$p; $metadata.Bits=$sprite.Bits
            $metadata.PixelOffset=$part.PixelOffset; $metadata.PixelLength=$part.Pixels.Length
            $metadata.Width=$part.Width; $metadata.Height=$part.Height
            $metadata.PaletteOffset=$sprite.PaletteOffset+4
            $metadata.PaletteColorCount=$sprite.Palette.Length
            $metadata.PixelOrder='row-major-low-nibble-first'
        }
        elseif ($row.Kind -eq 'obg-tile') {
            if (!$tiles.ContainsKey($decoded)) { $tiles[$decoded]=[DqixObg]::Read([IO.File]::ReadAllBytes($decoded)) }
            $native=$tiles[$decoded]
            $binding=$row.Bindings|ConvertFrom-Json
            $tileIndex=0
            if(![int]::TryParse([string]$binding.TileIndex,[ref]$tileIndex)){throw 'OBG native tile index must be an integer.'}
            if($binding.SchemaVersion -ne 1 -or $binding.Kind -cne 'obg-native-tile' -or
                $binding.SourceSHA256 -ine $sourceHash -or $paletteSourcePath -ine $decoded -or
                $row.Palette -cne 'embedded:0' -or $binding.TileIndex -lt 0 -or $binding.TileIndex -ge $native.TileCount){
                throw 'OBG native tile binding differs from verified source.'
            }
            $expectedName=[IO.Path]::GetFileNameWithoutExtension($decoded)+('_tile{0:D4}' -f $tileIndex)
            $expectedLayout="native 8x8; tile=$tileIndex; bits=4; pixelOffset=$(40+32*$tileIndex)"
            if($row.SourceTexture -cne $expectedName -or $row.Layout -cne $expectedLayout){
                throw 'OBG native tile binding differs from candidate name/layout.'
            }
            [DqixObg]::VerifyTileImage($native,$tileIndex,$imagePath)
            $metadata.TileIndex=$tileIndex
            $metadata.PixelOffset=40+32*$metadata.TileIndex; $metadata.PixelLength=32
            $metadata.Width=8; $metadata.Height=8; $metadata.Bits=4
            $metadata.PaletteOffset=8; $metadata.PaletteLength=32; $metadata.PaletteColorCount=16
            $paletteData=[byte[]]::new(32)
            [Array]::Copy([IO.File]::ReadAllBytes($decoded),8,$paletteData,0,32)
            $metadata.PaletteDataSHA256=[DqixAssetContainers]::Hash($paletteData)
            $metadata.ScreenOffset=$native.ScreenOffset; $metadata.ScreenLength=$native.Entries.Length*2
            $metadata.ScreenWidth=$native.WidthTiles*8; $metadata.ScreenHeight=$native.HeightTiles*8
            $metadata.HeaderByte3=$native.HeaderByte3; $metadata.ColorZeroTransparent=$true
            $metadata.PixelOrder='8x8-tile-row-major-low-nibble-first'
            $metadata.AssembledPreviewIsReplacementAsset=$false
        }
        elseif ($row.Kind -eq 'native-tile-sheet') {
            if (!$tiles.ContainsKey($decoded)) {
                $bytes=[IO.File]::ReadAllBytes($decoded)
                $tiles[$decoded]=if ([DqixAssetContainers]::Signature($bytes) -eq 'RGCN') { [DqixGraphics]::ReadNcgr($bytes) } else { [DqixGraphics]::ReadTiles($bytes) }
            }
            $native=$tiles[$decoded]
            $metadata.PixelOffset=$native.PixelOffset; $metadata.PixelLength=$native.Pixels.Length
            $metadata.Bits=$native.Bits; $metadata.Linear=$native.Linear
            $metadata.Width=$native.Width*8; $metadata.Height=$native.Height*8
            $metadata.PaletteBank=$row.Palette; $metadata.PixelOrder=if ($native.Linear) {'linear'} else {'8x8-tile-row-major-low-nibble-first'}
            if ($row.Palette -eq 'per-tile:screen-evidenced') {
                $binding=$row.Bindings|ConvertFrom-Json
                if ($binding.SchemaVersion -ne 1 -or $binding.Kind -ne 'native-tile-palette-map' -or !$binding.Screens) {
                    throw 'Invalid native tile-palette provenance.'
                }
                $screens=[Collections.Generic.List[DqixGraphics+Screen]]::new()
                $screenMappings=[Collections.Generic.List[object]]::new()
                foreach ($screen in $binding.Screens) {
                    if ((FileHash $screen.SourcePath) -ine $screen.SHA256) { throw 'Referenced native tilemap changed.' }
                    $screens.Add([DqixGraphics]::ReadScreen([IO.File]::ReadAllBytes($screen.SourcePath)))
                    $screenMappings.Add(@{Source=$screen.Source;RelativePath=(Relative $screen.SourcePath);SHA256=$screen.SHA256})
                }
                $resolvedBanks=[DqixGraphics]::ResolveTileBanks($native,$screens.ToArray())
                if (($resolvedBanks -join ',') -cne ($binding.TileBanks -join ',')) { throw 'Native tile bank-map differs from verified screen references.' }
                $palette=[DqixGraphics]::ReadPalette([IO.File]::ReadAllBytes($palettePath))
                $image=[DqixGraphics]::RenderTiles($native,$palette,$resolvedBanks)
                $image.Dispose()
                $metadata.TilePaletteBanks=$resolvedBanks
                $metadata.PaletteIndependentTransparentBankSentinel=-1
                $metadata.ScreenReferences=@($screenMappings.ToArray())
                $metadata.PaletteOffset=12
                $metadata.PaletteColorCount=$palette.Length
            }
        }
        else { throw 'Unsupported native image kind.' }
        $mapped++
    }
    catch {
        $readiness='MappingBlocked'; $blocked++
        $metadata.MappingBlocker=$_.Exception.Message
        $reviews.Add([pscustomobject]@{ Source=$row.Source; SourcePath=$row.SourcePath
            OriginalId=$row.OriginalId; Reason='Replacement mapping blocked: '+$_.Exception.Message })
    }
    $row | Add-Member -NotePropertyName StableSourceKey -NotePropertyValue $sourceKey -Force
    $row | Add-Member -NotePropertyName SourceRelativePath -NotePropertyValue $relative -Force
    $row | Add-Member -NotePropertyName SourceSHA256 -NotePropertyValue $sourceHash -Force
    $row | Add-Member -NotePropertyName ArchiveChain -NotePropertyValue (ConvertTo-Json -InputObject $chain -Compress) -Force
    $row | Add-Member -NotePropertyName ReplacementMetadata -NotePropertyValue ($metadata|ConvertTo-Json -Depth 8 -Compress) -Force
    $row | Add-Member -NotePropertyName ReplacementReadiness -NotePropertyValue $readiness -Force
}
[IO.Directory]::CreateDirectory($output)|Out-Null
$rows|Export-Csv -LiteralPath "$output\candidates.csv" -NoTypeInformation -Encoding UTF8
$reviews|Export-Csv -LiteralPath "$output\review.csv" -NoTypeInformation -Encoding UTF8
[ordered]@{ CandidateOccurrences=$rows.Count; MappedReadOnly=$mapped; MappingBlocked=$blocked
    EncodingVerified=$false; ArchiveReassemblyVerified=$false; Complete=$false }|
    ConvertTo-Json|Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
Get-Content -LiteralPath "$output\summary.json"
