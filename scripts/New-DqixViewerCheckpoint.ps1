<#
.SYNOPSIS
Validates a fresh composite native cohort and records an immutable viewer checkpoint.
.DESCRIPTION
Verifies every canonical image, occurrence count, original asset identity and
baseline occurrence before writing a new private checkpoint. Coverage is audited
separately; this checkpoint does not claim whole-game completeness.
Map validation establishes internal row/file consistency, not source-label
provenance against an independent authoritative extraction inventory.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ManifestDirectory,
    [Parameter(Mandatory=$true)][string]$BaselineManifestDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$SourceRoot,
    [string]$AdditiveBaselineCheckpointPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixWorkspace.ps1')
$explicitSourceRoot=![string]::IsNullOrWhiteSpace($SourceRoot)
if(!$SourceRoot){$SourceRoot = (Split-Path -Parent $PSScriptRoot)}
$source=Get-DqixLocalPath (Resolve-Path -LiteralPath $SourceRoot).Path
$manifests=Get-DqixLocalPath (Resolve-Path -LiteralPath $ManifestDirectory).Path
$baseline=Get-DqixLocalPath (Resolve-Path -LiteralPath $BaselineManifestDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if(Test-Path -LiteralPath $output){throw 'Checkpoint output must be fresh.'}
foreach($inputRoot in @($manifests,$baseline)){
    if($output.Equals($inputRoot,[StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($inputRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Checkpoint output cannot be inside its manifests.'}
}
Add-Type -AssemblyName System.Drawing
if(!('DqixTextureCatalog' -as [type])){
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'))
}
function Image-Path([string]$Root,[string]$Relative){
    if(!$Relative -or [IO.Path]::IsPathRooted($Relative)){throw 'Canonical manifest paths must be relative.'}
    $path=[IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if(!$path.StartsWith($source+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Canonical image escapes source root: $path"}
    return $path
}
$inputs=@{}
$mapIndex=Join-Path $manifests 'obg-sources.csv'
$mapIndexAtStart=Test-Path -LiteralPath $mapIndex
if($mapIndexAtStart){
    if(!$explicitSourceRoot){throw 'Map rows require an explicit prepared data SourceRoot.'}
    $inputs[$mapIndex]=(Get-FileHash -LiteralPath $mapIndex -Algorithm SHA256).Hash
    if(!('DqixObg' -as [type])){Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing}
    $maps=@(Import-Csv -LiteralPath $mapIndex)
    if($maps.Count -ne 268){throw 'OBG index must contain 268-source inventory rows.'}
    $mapKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $mapIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $originalIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $mapPaths=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($map in $maps){
        if([string]::IsNullOrWhiteSpace($map.Source) -or !$mapKeys.Add($map.Source)){throw 'OBG index has missing or duplicate Source identities.'}
        foreach($identity in @('Id','OriginalId')){
            if($map.PSObject.Properties[$identity]){
                $added=if($identity -eq 'Id'){$mapIds.Add($map.$identity)}else{$originalIds.Add($map.$identity)}
                if([string]::IsNullOrWhiteSpace($map.$identity) -or !$added){throw "OBG index has missing or duplicate $identity identities."}
            }
        }
        $mapPath=$map.SourcePath
        if (!$mapPath) { throw 'OBG index row has no SourcePath.' }
        if([IO.Path]::IsPathRooted($mapPath)){
            # Accept only fully qualified local drive paths. Drive-relative
            # (C:foo) and root-relative (\foo) spellings depend on the process
            # current directory and are not the legacy absolute contract.
            if($mapPath -notmatch '^[A-Za-z]:[\\/]'){throw 'Legacy OBG SourcePath must be a fully qualified local drive path.'}
            $pathRoot=[IO.Path]::GetPathRoot($mapPath)
            if(!(Test-DqixSafeRelativePath $mapPath.Substring($pathRoot.Length))){throw 'Legacy OBG SourcePath contains unsafe path segments.'}
            $path=Get-DqixLocalPath $mapPath
            if(!(Test-DqixInside $path $source)){throw "Legacy absolute OBG source escapes the prepared data workspace: $mapPath"}
            $null=Get-DqixSafeRelativePath $path $source 'Legacy OBG SourcePath'
        } else {
            $path = Resolve-DqixSafeRelativePath $source $mapPath 'OBG SourcePath'
        }
        if(!$mapPaths.Add($path)){throw 'OBG index contains duplicate resolved source paths.'}
        if(!(Test-Path -LiteralPath $path -PathType Leaf) -or $map.SourceSHA256 -notmatch '^[a-fA-F0-9]{64}$'){
            throw 'OBG index source identity is invalid or changed.'
        }
        $bytes=[IO.File]::ReadAllBytes($path)
        $sha=[Security.Cryptography.SHA256]::Create()
        try{$hash=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')}
        finally{$sha.Dispose()}
        if($hash -ine $map.SourceSHA256){throw 'OBG index source identity is invalid or changed.'}
        $native=[DqixObg]::Read($bytes)
        foreach($field in @('Width','Height','TileCount')){
            if([string]$map.$field -notmatch '^[0-9]+$'){throw 'OBG index native layout fields must be integers.'}
        }
        if($native.WidthTiles*8 -ne [int]$map.Width -or $native.HeightTiles*8 -ne [int]$map.Height -or
            $native.TileCount -ne [int]$map.TileCount){throw 'OBG index native layout changed.'}
        foreach($field in @('PaletteOffset','PixelOffset','ScreenOffset')){
            if($map.PSObject.Properties[$field] -and ([string]$map.$field -notmatch '^[0-9]+$' -or [int]$map.$field -ne $native.$field)){throw 'OBG index native layout offsets changed.'}
        }
    }
}
if(!$mapIndexAtStart -and (Test-Path -LiteralPath $mapIndex -PathType Leaf)){
    throw 'Map index appeared during checkpoint validation; rerun against a frozen manifest set.'
}
if($AdditiveBaselineCheckpointPath){
    $mapExpected=$null
    if($mapIndexAtStart){
        $mapExpected=$inputs[$mapIndex]
        if((Get-FileHash -LiteralPath $mapIndex -Algorithm SHA256).Hash -cne $mapExpected){throw 'Manifest changed during checkpoint validation.'}
    }
    $additiveArgs=@{ManifestDirectory=$ManifestDirectory;BaselineManifestDirectory=$BaselineManifestDirectory;OutputDirectory=$OutputDirectory;BaselineCheckpointPath=$AdditiveBaselineCheckpointPath}
    if($mapExpected){$additiveArgs.ExpectedMapIndexSHA256=$mapExpected}
    $additive=[pscustomobject](& "$PSScriptRoot\New-DqixAdditiveCheckpoint.ps1" @additiveArgs)
    # Defensive binding: the delegated producer must not drop a captured map
    # manifest if the index disappears between the check above and its capture.
    if($mapExpected){
        if(@($additive.Manifests | Where-Object {$_.Name -eq 'obg-sources.csv'}).Count -ne 1){
            throw 'Additive checkpoint omitted the validated map manifest.'
        }
        if(!(Test-Path -LiteralPath $mapIndex -PathType Leaf)){throw 'Map index disappeared during additive checkpoint validation.'}
        if((Get-FileHash -LiteralPath $mapIndex -Algorithm SHA256).Hash -cne $mapExpected){throw 'Manifest changed during checkpoint validation.'}
    } elseif (Test-Path -LiteralPath $mapIndex -PathType Leaf) {
        throw 'Map index appeared during additive checkpoint validation.'
    }
    if($mapExpected){$additive | Add-Member -NotePropertyName DataWorkspace -NotePropertyValue $source -Force}
    $additive | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $output 'viewer-checkpoint.json') -Encoding UTF8
    return $additive
}
foreach($root in @($manifests,$baseline)){
    foreach($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json')){
        $path=$(if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { Join-Path $root $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $name) } ) })
        $inputs[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    }
}
$assets=@(Import-Csv -LiteralPath (Join-Path $manifests 'assets.csv'))
$occurrences=@(Import-Csv -LiteralPath (Join-Path $manifests 'occurrences.csv'))
$oldAssets=@(Import-Csv -LiteralPath (Join-Path $baseline 'assets.csv'))
$oldOccurrences=@(Import-Csv -LiteralPath (Join-Path $baseline 'occurrences.csv'))
$byId=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$pixels=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$approved=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
foreach($asset in $assets){
    if(!$asset.AssetId -or $asset.PixelHash -notmatch '^[0-9a-f]{64}$' -or
        # The same accepted set as DqixCatalogIntegrity.ps1: the library writes 65 localised sprite
        # parts tagged de, es, fr, it or Unknown, and they are valid rows.
        $asset.Language -notin @('English','Neutral','de','es','fr','it','Unknown') -or
        $asset.Kind -notin @('nitro-texture','sprite-part','native-tile-sheet','obg-tile')){throw 'Invalid native canonical asset.'}
    if(!$asset.Source -or !$asset.OriginalId -or !$asset.Evidence -or !$asset.Layout){throw 'Canonical asset lacks native provenance.'}
    $path=Image-Path $manifests $asset.Path
    $image=[DqixTextureCatalog]::Read($path)
    if($image.Hash -cne $asset.PixelHash -or $image.Width -ne [int]$asset.Width -or
        $image.Height -ne [int]$asset.Height -or !$pixels.Add($image.Hash) -or $byId.ContainsKey($asset.AssetId)){
        throw "Invalid dimensions, pixels or duplicate canonical asset: $($asset.AssetId)"
    }
    $null=[DqixTextureCatalog]::Read((Image-Path $manifests $asset.ThumbnailPath))
    $byId.Add($asset.AssetId,@{Asset=$asset;Path=$path;Count=0})
}
foreach($occurrence in $occurrences){
    if(!$byId.ContainsKey($occurrence.AssetId)){throw 'Occurrence has no canonical asset.'}
    $entry=$byId[$occurrence.AssetId]
    if((Image-Path $manifests $occurrence.CanonicalPath) -ine $entry.Path){throw 'Occurrence canonical path differs.'}
    if(!$occurrence.ImagePath){throw 'Occurrence lacks its approved native image.'}
    # Preserve existing relative-path resolution while refusing reparse ancestry
    # before opening occurrence pixels (lexical containment alone is insufficient).
    $imagePath=Get-DqixLocalPath $occurrence.ImagePath
    if(!$imagePath.StartsWith($source+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Approved native image escapes source root.'}
    if(!$approved.ContainsKey($imagePath)){
        $native=[DqixTextureCatalog]::Read($imagePath)
        $approved.Add($imagePath,@{Hash=$native.Hash;Width=$native.Width;Height=$native.Height})
    }
    $image=$approved[$imagePath]
    if($image.Hash -cne $entry.Asset.PixelHash -or $image.Width -ne [int]$entry.Asset.Width -or
        $image.Height -ne [int]$entry.Asset.Height){
        throw 'Occurrence pixel identity differs from its canonical asset.'
    }
    foreach($name in @('PixelHash','Width','Height')){
        if($occurrence.PSObject.Properties[$name] -and [string]$occurrence.$name -cne [string]$entry.Asset.$name){
            throw 'Occurrence pixel identity differs from its canonical asset.'
        }
    }
    $entry.Count++
}
foreach($entry in $byId.Values){
    if($entry.Count -ne [int]$entry.Asset.OccurrenceCount -or $entry.Count -lt 1){throw 'Canonical occurrence count differs.'}
}
foreach($old in $oldAssets){
    if(!$byId.ContainsKey($old.AssetId)){throw 'Baseline canonical asset disappeared.'}
    $entry=$byId[$old.AssetId]
    if($entry.Asset.PixelHash -cne $old.PixelHash -or [int]$entry.Asset.Width -ne [int]$old.Width -or
        [int]$entry.Asset.Height -ne [int]$old.Height -or $entry.Path -ine (Image-Path $baseline $old.Path)){
        throw 'Baseline canonical identity or original image path changed.'
    }
}
$columns=@()
if($oldOccurrences.Count){$columns=@($oldOccurrences[0].PSObject.Properties.Name|Sort-Object)}
function Occurrence-Key($Row,[string]$Root){
    $fields=[ordered]@{}
    foreach($column in $columns){
        if(!$Row.PSObject.Properties[$column]){throw "Occurrence lost baseline field: $column"}
        $fields[$column]=if($column -eq 'CanonicalPath'){Image-Path $Root $Row.$column}else{$Row.$column}
    }
    $json=$fields|ConvertTo-Json -Depth 5 -Compress
    $sha=[Security.Cryptography.SHA256]::Create()
    try{return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($json)))).Replace('-','').ToLowerInvariant()}
    finally{$sha.Dispose()}
}
$remaining=[Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
foreach($row in $occurrences){$key=Occurrence-Key $row $manifests;if($remaining.ContainsKey($key)){$remaining[$key]++}else{$remaining.Add($key,1)}}
foreach($row in $oldOccurrences){
    $key=Occurrence-Key $row $baseline
    if(!$remaining.ContainsKey($key) -or $remaining[$key] -lt 1){throw 'Baseline occurrence provenance disappeared or changed.'}
    $remaining[$key]--
}
foreach($path in $inputs.Keys){
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $inputs[$path]){throw 'Manifest changed during checkpoint validation.'}
}
$hashes=@()
if($inputs.ContainsKey($mapIndex)){$hashes+=@{Name='obg-sources.csv';SHA256=$inputs[$mapIndex]}}
foreach($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json')){
    $hashes+=@{Name=$name;SHA256=$inputs[(Join-Path $manifests $name)]}
}
[IO.Directory]::CreateDirectory($output)|Out-Null
$checkpoint=[ordered]@{
    SchemaVersion=1;Status='validated';CreatedAtUTC=[DateTimeOffset]::UtcNow.ToString('o')
    ManifestDirectory=$manifests;CanonicalAssets=$assets.Count;Occurrences=$occurrences.Count
    DataWorkspace=$source
    ArtifactValidated=$true;CoverageAudited=$false;FullyExported=$false;PublicationPerformed=$false
    BaselineManifestDirectory=$baseline;PreservedBaselineAssets=$oldAssets.Count
    PreservedBaselineOccurrences=$oldOccurrences.Count;Inputs=$inputs;Manifests=$hashes
    ApprovedCandidateImagesChecked=$approved.Count
    Note='Fresh private composite cohort; all baseline IDs, native image paths and occurrence fields preserved. Independent coverage remains a separate bound companion.'
}
$checkpoint|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $output 'viewer-checkpoint.json') -Encoding UTF8
[pscustomobject]$checkpoint
