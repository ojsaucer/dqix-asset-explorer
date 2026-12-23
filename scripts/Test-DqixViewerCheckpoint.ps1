param([string]$OutputDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$OutputDirectory){$OutputDirectory=Join-Path $env:TEMP ('opencode\dqix-viewer-checkpoint-test-'+[guid]::NewGuid().ToString('N'))}
$root=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $root){throw 'Test output must be fresh.'}
foreach($name in @('base','next','images')){[IO.Directory]::CreateDirectory((Join-Path $root $name))|Out-Null}
Add-Type -AssemblyName System.Drawing
if(!('DqixTextureCatalog' -as [type])){
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'))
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
$script:notRun=@()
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
# Existing relative ImagePath spellings retain process-current-directory semantics
# and must not rewrite source identity or the captured occurrence manifest.
$previousOccurrenceCwd=[Environment]::CurrentDirectory
try{
    [Environment]::CurrentDirectory=$root
    $relativeOccurrence=$occurrence.PSObject.Copy();$relativeOccurrence.ImagePath='images\native.png'
    Write-Fixture $base $asset $relativeOccurrence
    Write-Fixture $next $asset $relativeOccurrence
    $relativeManifest=Join-Path $next 'occurrences.csv'
    $relativeHash=(Get-FileHash -LiteralPath $relativeManifest -Algorithm SHA256).Hash
    $relativeResult=Run-Checkpoint
    $preserved=Import-Csv -LiteralPath $relativeManifest
    Assert ($relativeResult.ApprovedCandidateImagesChecked -eq 1 -and $relativeResult.PreservedBaselineOccurrences -eq 1) 'Ordinary relative occurrence image did not validate.'
    Assert ((Get-FileHash -LiteralPath $relativeManifest -Algorithm SHA256).Hash -eq $relativeHash -and $preserved.ImagePath -ceq $relativeOccurrence.ImagePath -and $preserved.Source -ceq $occurrence.Source -and $preserved.SourcePath -ceq $occurrence.SourcePath -and $preserved.OriginalId -ceq $occurrence.OriginalId) 'Occurrence path or source identity was rewritten.'
}finally{
    [Environment]::CurrentDirectory=$previousOccurrenceCwd
    Write-Fixture $base $asset $occurrence
    Write-Fixture $next $asset $occurrence
}
# The link itself is lexically inside SourceRoot; its matching native image is
# outside that root. A reparse-specific refusal proves this is not a pixel or
# baseline-provenance failure after following the junction.
$occurrenceSource=Join-Path $root 'images'
$outsideImages=Join-Path $root 'outside-images'
[void][IO.Directory]::CreateDirectory($outsideImages)
Copy-Item -LiteralPath $imagePath -Destination (Join-Path $outsideImages 'native.png')
$occurrenceJunction=Join-Path $occurrenceSource 'linked'
$occurrenceJunctionCreated=$false
try{
    try{
        $null=New-Item -ItemType Junction -Path $occurrenceJunction -Target $outsideImages -ErrorAction Stop
        $occurrenceJunctionCreated=$true
    }catch{
        if($_.Exception -is [UnauthorizedAccessException] -or $_.Exception.Message -match 'privilege|access.*denied|permission'){
            $script:notRun+='occurrence-junction: OS permission unavailable'
            Write-Warning 'NOT RUN: occurrence junction refusal (OS permission unavailable).'
        }else{throw}
    }
    if($occurrenceJunctionCreated){
        $linkedOccurrence=$occurrence.PSObject.Copy()
        $linkedOccurrence.ImagePath=Join-Path $occurrenceJunction 'native.png'
        Assert ($linkedOccurrence.ImagePath.StartsWith($occurrenceSource+'\',[StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $linkedOccurrence.ImagePath -PathType Leaf)) 'Junction fixture does not exercise an existing lexically contained occurrence image.'
        Write-Fixture $base $asset $linkedOccurrence
        Write-Fixture $next $asset $linkedOccurrence
        Reject {& "$PSScriptRoot\New-DqixViewerCheckpoint.ps1" -ManifestDirectory $next -BaselineManifestDirectory $base -SourceRoot $occurrenceSource -OutputDirectory (Join-Path $root ([guid]::NewGuid().ToString('N')))} 'Reparse-point path rejected'
    }
}finally{
    if($occurrenceJunctionCreated){[IO.Directory]::Delete($occurrenceJunction)}
    Write-Fixture $base $asset $occurrence
    Write-Fixture $next $asset $occurrence
}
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
# A language outside the accepted set (English, Neutral, de, es, fr, it, Unknown) must still be refused.
$asset.Language='Japanese'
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
$mapDirectory=Join-Path $root 'maps';[void][IO.Directory]::CreateDirectory($mapDirectory)
$mapSha=[Security.Cryptography.SHA256]::Create()
try{
$mapRows=@(for($i=0;$i -lt 268;$i++){
    $bytes=[byte[]]::new(74);$bytes[0]=1;$bytes[1]=1;$bytes[4]=1
    $bytes[40]=$i -band 255;$bytes[41]=($i -shr 8) -band 255
    $path=Join-Path $mapDirectory ("map$i.obg");[IO.File]::WriteAllBytes($path,$bytes)
    $hash=[BitConverter]::ToString($mapSha.ComputeHash($bytes)).Replace('-','')
    [pscustomobject]@{Source="minimap > map$i.obg";Id="id$i";OriginalId="maps:id$i";SourcePath="maps\map$i.obg";SourceSHA256=$hash;Width=8;Height=8;TileCount=1;PaletteOffset=8;PixelOffset=40;ScreenOffset=72}
})
}finally{$mapSha.Dispose()}
$mapIndex=Join-Path $next 'obg-sources.csv'
function Write-Maps { $mapRows | Export-Csv -LiteralPath $mapIndex -NoTypeInformation }
Write-Maps
$mapped=Run-Checkpoint
Assert ($mapped.DataWorkspace -eq $root -and $mapped.Inputs.ContainsKey($mapIndex)) 'Map receipt is not bound to the data root.'
Reject {& "$PSScriptRoot\New-DqixViewerCheckpoint.ps1" -ManifestDirectory $next -BaselineManifestDirectory $base -OutputDirectory (Join-Path $root 'implicit-map-root')} 'explicit prepared data SourceRoot'
$mapRows | Select-Object -First 267 | Export-Csv -LiteralPath $mapIndex -NoTypeInformation
Reject {Run-Checkpoint} '268-source'
foreach($field in @('Source','Id','OriginalId')){
    $saved=$mapRows[1].$field;$mapRows[1].$field=$mapRows[0].$field;Write-Maps
    Reject {Run-Checkpoint} 'duplicate'
    $mapRows[1].$field=$saved
}
$saved=$mapRows[0].SourceSHA256;$mapRows[0].SourceSHA256=$mapRows[1].SourceSHA256;Write-Maps
Reject {Run-Checkpoint} 'source identity'
$mapRows[0].SourceSHA256=$saved
$savedPath=$mapRows[1].SourcePath;$savedHash=$mapRows[1].SourceSHA256
foreach($duplicatePath in @($mapRows[0].SourcePath,((Join-Path $root $mapRows[0].SourcePath).ToUpperInvariant().Replace('\','/')))){
    $mapRows[1].SourcePath=$duplicatePath;$mapRows[1].SourceSHA256=$mapRows[0].SourceSHA256;Write-Maps
    Reject {Run-Checkpoint} 'duplicate resolved source paths'
}
$mapRows[1].SourcePath=$savedPath;$mapRows[1].SourceSHA256=$savedHash
$mapRows[0].Width='8.1';Write-Maps
Reject {Run-Checkpoint} 'native layout'
$mapRows[0].Width=8
foreach($field in @('Width','Height','TileCount','PaletteOffset','PixelOffset','ScreenOffset')){
    $saved=$mapRows[0].$field;$mapRows[0].$field=999;Write-Maps
    Reject {Run-Checkpoint} 'native layout'
    $mapRows[0].$field=$saved
}
foreach($bad in @('..\maps\map0.obg','maps\..\maps\map0.obg','\maps\map0.obg','C:map0.obg','maps\map0.obg:stream','maps\NUL.obg','maps\COM1.obg','maps\CONIN$.obg',('maps\COM'+[char]0xb9+'.obg'),(Join-Path $env:TEMP 'outside-map.obg'),($root+'\maps\..\maps\map0.obg'))){
    $mapRows[0].SourcePath=$bad;Write-Maps
    Reject {Run-Checkpoint} 'relative path|unsafe path|escapes|local drive'
}
# Drive-relative and root-relative spellings must be rejected even when the
# process current directory would resolve C:map0.obg to a real contained file.
$previousCwd=[Environment]::CurrentDirectory
try{
    [Environment]::CurrentDirectory=$mapDirectory
    foreach($bad in @('C:map0.obg','\maps\map0.obg')){
        $mapRows[0].SourcePath=$bad;Write-Maps
        Reject {Run-Checkpoint} 'fully qualified local drive'
    }
}finally{[Environment]::CurrentDirectory=$previousCwd}
$mapRows[0].SourcePath=Join-Path $mapDirectory 'map0.obg';Write-Maps
$null=Run-Checkpoint
Assert $true 'Contained legacy absolute map paths did not validate.'
$mapRows[0].SourcePath='maps\map0.obg'
$nativePath=Join-Path $mapDirectory 'map0.obg';$nativeBytes=[IO.File]::ReadAllBytes($nativePath)
foreach($kind in @('length','mode','dimensions','tile-count','palette-bank','tile-index')){
    $badBytes=[byte[]]$nativeBytes.Clone()
    switch($kind){
        'length' {$badBytes=[byte[]]($badBytes+0)}
        'mode' {$badBytes[2]=1}
        'dimensions' {$badBytes[0]=0}
        'tile-count' {$badBytes[4]=0}
        'palette-bank' {$badBytes[73]=16}
        'tile-index' {$badBytes[72]=1}
    }
    [IO.File]::WriteAllBytes($nativePath,$badBytes)
    $mapRows[0].SourceSHA256=(Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash;Write-Maps
    Reject {Run-Checkpoint} 'OBG'
}
[IO.File]::WriteAllBytes($nativePath,$nativeBytes)
$mapRows[0].SourceSHA256=(Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash
$junction=Join-Path $root 'linked-maps'
$null=New-Item -ItemType Junction -Path $junction -Target $mapDirectory
try{
    $mapRows[0].SourcePath='linked-maps\map0.obg';Write-Maps
    Reject {Run-Checkpoint} 'Reparse-point'
}finally{[IO.Directory]::Delete($junction)}
$mapRows[0].SourcePath='maps\map0.obg';Write-Maps
$null=Run-Checkpoint
$mapRows | Select-Object Source,SourcePath,SourceSHA256,Width,Height,TileCount | Export-Csv -LiteralPath $mapIndex -NoTypeInformation
$null=Run-Checkpoint
Assert $true 'Legacy rows without identity/offset columns did not validate.'
Write-Maps
# The additive dispatch must not be an escape hatch around map validation.
$baselineCheckpoint=Join-Path $root 'additive-baseline.json'
@{Status='validated';ArtifactValidated=$true;ManifestDirectory=$base;CanonicalAssets=1;Occurrences=1;Manifests=@()} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $baselineCheckpoint -Encoding UTF8
$summaryPath=Join-Path $next 'summary.json';$summaryBytes=[IO.File]::ReadAllBytes($summaryPath)
@{ArtifactValidated=$true;PreservedBaselineCells=$true;BaseInputs=@{};BaseCanonicalAssets=1;BaseOccurrences=1;CanonicalAssets=1;Occurrences=1;ArtifactValidationMode='synthetic'} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
function Run-Additive {
    & "$PSScriptRoot\New-DqixViewerCheckpoint.ps1" -ManifestDirectory $next -BaselineManifestDirectory $base -SourceRoot $root -OutputDirectory (Join-Path $root ([guid]::NewGuid().ToString('N'))) -AdditiveBaselineCheckpointPath $baselineCheckpoint
}
try{
    $additive=Run-Additive
    Assert ($additive.DataWorkspace -eq $root -and @($additive.Manifests | Where-Object {$_.Name -eq 'obg-sources.csv'}).Count -eq 1) 'Additive map checkpoint did not bind the validated data root and map manifest.'
    # B1b regression: delete the map index after the viewer's pre-delegation
    # hash. The delegated producer must fail closed instead of omitting it.
    $global:viewerMapIndexPath=$mapIndex
    $global:viewerDeleteMap=$true
    $global:viewerMapHashes=0
    function Get-FileHash {
        [CmdletBinding(DefaultParameterSetName='LiteralPath')]
        param(
            [Parameter(Mandatory=$true,ParameterSetName='LiteralPath')][string]$LiteralPath,
            [Parameter(Mandatory=$true,ParameterSetName='Path')][string]$Path,
            [string]$Algorithm='SHA256'
        )
        if($PSCmdlet.ParameterSetName -eq 'Path'){
            $result=Microsoft.PowerShell.Utility\Get-FileHash -Path $Path -Algorithm $Algorithm
            $target=$Path
        }else{
            $result=Microsoft.PowerShell.Utility\Get-FileHash -LiteralPath $LiteralPath -Algorithm $Algorithm
            $target=$LiteralPath
        }
        if($global:viewerDeleteMap -and [IO.Path]::GetFullPath($target) -ieq [IO.Path]::GetFullPath($global:viewerMapIndexPath)){
            $global:viewerMapHashes++
            if($global:viewerMapHashes -eq 2){Remove-Item -LiteralPath $global:viewerMapIndexPath -Force}
        }
        return $result
    }
    try{
        Reject {Run-Additive} 'disappeared'
        Assert ($global:viewerMapHashes -ge 2 -and !(Test-Path -LiteralPath $mapIndex)) 'Regression did not remove the map index during delegation.'
    }finally{
        $global:viewerDeleteMap=$false
        Remove-Item function:Get-FileHash -ErrorAction SilentlyContinue
        Write-Maps
    }
    Assert $true 'A map index deleted during additive delegation fails closed.'
    $mapRows[1].Source=$mapRows[0].Source;Write-Maps
    Reject {Run-Additive} 'duplicate Source'
    $mapRows[1].Source='minimap > map1.obg';Write-Maps
    Reject {& "$PSScriptRoot\New-DqixViewerCheckpoint.ps1" -ManifestDirectory $next -BaselineManifestDirectory $base -OutputDirectory (Join-Path $root 'implicit-additive-root') -AdditiveBaselineCheckpointPath $baselineCheckpoint} 'explicit prepared data SourceRoot'
}finally{[IO.File]::WriteAllBytes($summaryPath,$summaryBytes)}
$bitmap=[Drawing.Bitmap]::new(2,2)
try{$bitmap.SetPixel(0,0,[Drawing.Color]::Blue);$bitmap.Save($imagePath,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
Reject {Run-Checkpoint} 'Invalid dimensions, pixels'
$report=[pscustomobject]@{Status=$(if($script:notRun.Count){'passed-with-not-run'}else{'passed'});Assertions=$script:checks;NotRun=@($script:notRun);Output=$root}
$report|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $root 'test-report.json') -Encoding UTF8
$report
