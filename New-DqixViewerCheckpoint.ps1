<#
.SYNOPSIS
Validates a fresh composite native cohort and records an immutable viewer checkpoint.
.DESCRIPTION
Verifies every canonical image, occurrence count, original asset identity and
baseline occurrence before writing a new private checkpoint. Coverage is audited
separately; this checkpoint does not claim whole-game completeness.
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
if($AdditiveBaselineCheckpointPath){
    & "$PSScriptRoot\New-DqixAdditiveCheckpoint.ps1" -ManifestDirectory $ManifestDirectory -BaselineManifestDirectory $BaselineManifestDirectory `
        -OutputDirectory $OutputDirectory -BaselineCheckpointPath $AdditiveBaselineCheckpointPath
    return
}
if(!$SourceRoot){$SourceRoot=$PSScriptRoot}
$source=(Resolve-Path -LiteralPath $SourceRoot).Path.TrimEnd('\')
$manifests=(Resolve-Path -LiteralPath $ManifestDirectory).Path.TrimEnd('\')
$baseline=(Resolve-Path -LiteralPath $BaselineManifestDirectory).Path.TrimEnd('\')
$output=[IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if(Test-Path -LiteralPath $output){throw 'Checkpoint output must be fresh.'}
foreach($inputRoot in @($manifests,$baseline)){
    if($output.Equals($inputRoot,[StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($inputRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Checkpoint output cannot be inside its manifests.'}
}
Add-Type -AssemblyName System.Drawing
if(!('DqixTextureCatalog' -as [type])){
    Add-Type -Path "$PSScriptRoot\DqixTextureCatalog.cs" -ReferencedAssemblies @('System.Drawing',[Management.Automation.PSObject].Assembly.Location)
}
function Image-Path([string]$Root,[string]$Relative){
    if(!$Relative -or [IO.Path]::IsPathRooted($Relative)){throw 'Canonical manifest paths must be relative.'}
    $path=[IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if(!$path.StartsWith($source+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Canonical image escapes source root: $path"}
    return $path
}
$inputs=@{}
$mapIndex=Join-Path $manifests 'obg-sources.csv'
if(Test-Path -LiteralPath $mapIndex){
    $inputs[$mapIndex]=(Get-FileHash -LiteralPath $mapIndex -Algorithm SHA256).Hash
    if(!('DqixObg' -as [type])){Add-Type -Path "$PSScriptRoot\DqixGraphics.cs" -ReferencedAssemblies System.Drawing}
    $maps=@(Import-Csv -LiteralPath $mapIndex)
    $mapKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($map in $maps){
        $path=[IO.Path]::GetFullPath($map.SourcePath)
        if(!$path.StartsWith($source+'\',[StringComparison]::OrdinalIgnoreCase) -or
            !$mapKeys.Add($map.Source) -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $map.SourceSHA256){
            throw 'OBG index source identity is invalid or changed.'
        }
        $native=[DqixObg]::Read([IO.File]::ReadAllBytes($path))
        if($native.WidthTiles*8 -ne [int]$map.Width -or $native.HeightTiles*8 -ne [int]$map.Height -or
            $native.TileCount -ne [int]$map.TileCount){throw 'OBG index native layout changed.'}
    }
}
foreach($root in @($manifests,$baseline)){
    foreach($name in @('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json')){
        $path=Join-Path $root $name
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
        $asset.Language -notin @('English','Neutral') -or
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
    $imagePath=[IO.Path]::GetFullPath($occurrence.ImagePath)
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
    ArtifactValidated=$true;CoverageAudited=$false;FullyExported=$false;PublicationPerformed=$false
    BaselineManifestDirectory=$baseline;PreservedBaselineAssets=$oldAssets.Count
    PreservedBaselineOccurrences=$oldOccurrences.Count;Inputs=$inputs;Manifests=$hashes
    ApprovedCandidateImagesChecked=$approved.Count
    Note='Fresh private composite cohort; all baseline IDs, native image paths and occurrence fields preserved. Independent coverage remains a separate bound companion.'
}
$checkpoint|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $output 'viewer-checkpoint.json') -Encoding UTF8
[pscustomobject]$checkpoint
