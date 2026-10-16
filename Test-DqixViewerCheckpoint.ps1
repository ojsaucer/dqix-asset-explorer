param([string]$OutputDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$OutputDirectory){$OutputDirectory=Join-Path $PSScriptRoot ('TEXTURE_LIBRARY_V2.work\checkpoint-test-'+[guid]::NewGuid().ToString('N'))}
$root=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $root){throw 'Test output must be fresh.'}
foreach($name in @('base','next','images')){[IO.Directory]::CreateDirectory((Join-Path $root $name))|Out-Null}
Add-Type -AssemblyName System.Drawing
if(!('DqixTextureCatalog' -as [type])){
    Add-Type -Path "$PSScriptRoot\DqixTextureCatalog.cs" -ReferencedAssemblies @('System.Drawing',[Management.Automation.PSObject].Assembly.Location)
}
$imagePath=Join-Path $root 'images\native.png'
$bitmap=[Drawing.Bitmap]::new(2,2)
try{$bitmap.SetPixel(0,0,[Drawing.Color]::Red);$bitmap.Save($imagePath,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
$image=[DqixTextureCatalog]::Read($imagePath)
$asset=[pscustomobject]@{
    AssetId='native';PixelHash=$image.Hash;Path='..\images\native.png';ThumbnailPath='..\images\native.png'
    Width=2;Height=2;OccurrenceCount=1;Language='Neutral';Kind='sprite-part'
    Source='archive > native.spr';OriginalId='test:1';Evidence='fixture';Layout='row-major; frame=0; part=0'
}
$occurrence=[pscustomobject]@{
    AssetId='native';PixelHash=$image.Hash;CanonicalPath='..\images\native.png';Width=2;Height=2
    Source='archive > native.spr';SourcePath='fixture-source';OriginalId='test:1';Evidence='fixture';ImagePath=$imagePath
}
function Write-Fixture([string]$Folder,$Asset,$Occurrence){
    $Asset|Export-Csv -LiteralPath (Join-Path $Folder 'assets.csv') -NoTypeInformation
    $Occurrence|Export-Csv -LiteralPath (Join-Path $Folder 'occurrences.csv') -NoTypeInformation
    $Asset|Export-Csv -LiteralPath (Join-Path $Folder 'candidates.csv') -NoTypeInformation
    [IO.File]::WriteAllText((Join-Path $Folder 'review.csv'),'"Source","Reason"')
    [IO.File]::WriteAllText((Join-Path $Folder 'summary.json'),'{}')
}
$base=Join-Path $root 'base';$next=Join-Path $root 'next'
Write-Fixture $base $asset $occurrence
Write-Fixture $next $asset $occurrence
$script:checks=0
function Assert([bool]$Value,[string]$Message){if(!$Value){throw $Message};$script:checks++}
function Run-Checkpoint{
    & "$PSScriptRoot\New-DqixViewerCheckpoint.ps1" -ManifestDirectory $next -BaselineManifestDirectory $base -SourceRoot $root -OutputDirectory (Join-Path $root ([guid]::NewGuid().ToString('N')))
}
function Reject([scriptblock]$Action,[string]$Pattern){
    $caught=$false
    try{& $Action|Out-Null}catch{if($_.Exception.Message -notmatch $Pattern){throw};$caught=$true}
    Assert $caught "Expected rejection: $Pattern"
}
$result=Run-Checkpoint
Assert ($result.Status -eq 'validated' -and $result.PreservedBaselineOccurrences -eq 1) 'Preserved checkpoint validates.'
Assert (!$result.CoverageAudited -and !$result.FullyExported -and !$result.PublicationPerformed) 'Artifact validation does not imply coverage or publication.'
$legacy=$occurrence|Select-Object -Property AssetId,CanonicalPath,Source,SourcePath,OriginalId,Evidence,ImagePath
Write-Fixture $base $asset $legacy
Write-Fixture $next $asset $legacy
$legacyResult=Run-Checkpoint
Assert ($legacyResult.ApprovedCandidateImagesChecked -eq 1) 'Real occurrence schema verifies approved pixels without invented hash/dimension columns.'
$alternatePath=Join-Path $root 'images\alternate.png'
$bitmap=[Drawing.Bitmap]::new(2,2)
try{$bitmap.SetPixel(0,0,[Drawing.Color]::Blue);$bitmap.Save($alternatePath,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
$legacy.ImagePath=$alternatePath
Write-Fixture $next $asset $legacy
Reject {Run-Checkpoint} 'Occurrence pixel identity'
$legacy.ImagePath=Join-Path ([IO.Path]::GetPathRoot($root)) 'outside-native.png'
Write-Fixture $next $asset $legacy
Reject {Run-Checkpoint} 'escapes source root'
Write-Fixture $base $asset $occurrence
Write-Fixture $next $asset $occurrence
$occurrence.Source='different-source'
Write-Fixture $next $asset $occurrence
Reject {Run-Checkpoint} 'Baseline occurrence provenance'
$occurrence.Source='archive > native.spr'
$occurrence.PixelHash=('0'*64)
Write-Fixture $next $asset $occurrence
Reject {Run-Checkpoint} 'Occurrence pixel identity'
$occurrence.PixelHash=$image.Hash
$asset.OccurrenceCount=2
Write-Fixture $next $asset $occurrence
Reject {Run-Checkpoint} 'occurrence count'
$asset.OccurrenceCount=1
$asset.Language='Unknown'
Write-Fixture $next $asset $occurrence
Reject {Run-Checkpoint} 'Invalid native canonical'
$asset.Language='Neutral'
$asset.Path=$imagePath
Write-Fixture $next $asset $occurrence
Reject {Run-Checkpoint} 'must be relative'
$asset.Path='..\images\native.png'
Write-Fixture $next $asset $occurrence
$assetCopy=$asset.PSObject.Copy()
$assetCopy.AssetId='duplicate'
@($asset,$assetCopy)|Export-Csv -LiteralPath (Join-Path $next 'assets.csv') -NoTypeInformation
Reject {Run-Checkpoint} 'duplicate canonical'
Write-Fixture $next $asset $occurrence
$bitmap=[Drawing.Bitmap]::new(2,2)
try{$bitmap.SetPixel(0,0,[Drawing.Color]::Blue);$bitmap.Save($imagePath,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
Reject {Run-Checkpoint} 'Invalid dimensions, pixels'
$report=[pscustomobject]@{Status='passed';Assertions=$script:checks;Output=$root}
$report|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $root 'test-report.json') -Encoding UTF8
$report
