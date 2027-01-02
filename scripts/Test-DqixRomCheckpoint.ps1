[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $env:TEMP ('opencode\dqix-checkpoint-tests-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
Add-Type -AssemblyName System.Drawing
$png=Join-Path $run 'native.png';$bitmap=[Drawing.Bitmap]::new(2,2)
try{$bitmap.SetPixel(0,0,[Drawing.Color]::Red);$bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
$candidate=Join-Path $run 'candidates.csv'
[pscustomobject]@{ImagePath=$png;Source='synthetic-native';SourcePath='native.png';SourceSHA256=(Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash;SourceTexture='synthetic';Palette='embedded';Evidence='synthetic fixture';Kind='sprite-part';Category='UI';Language='English';OriginalId='fixture:1';Layout='row-major'} |
    Export-Csv -LiteralPath $candidate -NoTypeInformation
$library=Join-Path $run 'library'
& "$PSScriptRoot\..\Build-DqixTextureLibrary.ps1" -CandidatePath $candidate -OutputDirectory $library | Out-Null
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Checkpoint {
    $foreignWorkingDirectory = Join-Path $env:TEMP ('opencode\dqix-checkpoint-cwd-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($foreignWorkingDirectory)
    Push-Location -LiteralPath $foreignWorkingDirectory
    try { & "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory $library -SourceRoot $run -OutputDirectory (Join-Path $run ('checkpoint-'+[guid]::NewGuid().ToString('N'))) -RomSHA256 ('a'*64) }
    finally { Pop-Location; Remove-Item -LiteralPath $foreignWorkingDirectory -Force -Recurse }
}
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};Assert ($message -match $Pattern) "Expected '$Pattern', got '$message'."}
# Library builder emits review/summary, but checkpoint also requires the candidates receipt.
Copy-Item -LiteralPath $candidate -Destination (Join-Path $library 'candidates.csv')
$valid=Checkpoint
Assert ($valid.Status -ceq 'validated' -and $valid.CanonicalAssets -eq 1 -and $valid.Occurrences -eq 1) 'Singleton catalog did not validate.'
$occurrencePath=Join-Path $library 'occurrences.csv';$assetPath=Join-Path $library 'assets.csv'
$occurrenceBytes=[IO.File]::ReadAllBytes($occurrencePath);$assetBytes=[IO.File]::ReadAllBytes($assetPath)
$row=Import-Csv -LiteralPath $occurrencePath
$row.AssetId='missing';$row|Export-Csv -LiteralPath $occurrencePath -NoTypeInformation
Reject {Checkpoint} 'no canonical asset'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$row=Import-Csv -LiteralPath $occurrencePath;$row.CanonicalPath='missing.png';$row|Export-Csv -LiteralPath $occurrencePath -NoTypeInformation
Reject {Checkpoint} 'canonical path differs'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$row=Import-Csv -LiteralPath $occurrencePath;$row.ImagePath=Join-Path $run 'missing.png';$row|Export-Csv -LiteralPath $occurrencePath -NoTypeInformation
Reject {Checkpoint} 'Missing native input'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.OccurrenceCount=2;$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'occurrence count differs'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;@($asset,$asset)|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'duplicate canonical'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.Path='..\native.png';$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'escapes manifests'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.PixelHash='0'*64;$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'pixel identity'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.SourceSHA256='0'*64;$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'source hash differs'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
[IO.File]::WriteAllText($occurrencePath,'"AssetId","CanonicalPath"'+"`r`n")
Reject {Checkpoint} 'must contain assets and occurrences'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject {& "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory $library -SourceRoot $run -OutputDirectory (Join-Path $run 'cancelled') -CancellationToken $cancel.Token} 'cancel'}finally{$cancel.Dispose()}
$null=Checkpoint
Assert $true 'Valid data did not recover after negative fixtures.'
# A complete synthetic map cohort has distinct bytes, so swapping hashes cannot
# accidentally pass as it would with 268 copies of the same OBG fixture.
$mapDirectory=Join-Path $run 'maps';[void][IO.Directory]::CreateDirectory($mapDirectory)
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
$mapIndex=Join-Path $library 'obg-sources.csv'
function Write-Maps { $mapRows | Export-Csv -LiteralPath $mapIndex -NoTypeInformation }
Write-Maps
$mapped=Checkpoint
Assert ($mapped.DataWorkspace -eq '.' -and $mapped.ManifestDirectory -eq 'library' -and $mapped.Inputs.ContainsKey('obg-sources.csv')) 'Map receipt is not bound to the relative data root.'
Reject {& "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory $library -OutputDirectory (Join-Path $run 'implicit-map-root')} 'explicit prepared data SourceRoot'
$mapRows | Select-Object -First 267 | Export-Csv -LiteralPath $mapIndex -NoTypeInformation
Reject {Checkpoint} '268-source'
foreach($field in @('Source','Id','OriginalId')){
    $saved=$mapRows[1].$field;$mapRows[1].$field=$mapRows[0].$field;Write-Maps
    Reject {Checkpoint} 'duplicate'
    $mapRows[1].$field=$saved
}
$saved=$mapRows[0].SourceSHA256;$mapRows[0].SourceSHA256=$mapRows[1].SourceSHA256;Write-Maps
Reject {Checkpoint} 'source identity'
$mapRows[0].SourceSHA256=$saved
$savedPath=$mapRows[1].SourcePath;$savedHash=$mapRows[1].SourceSHA256
foreach($duplicatePath in @($mapRows[0].SourcePath,((Join-Path $run $mapRows[0].SourcePath).ToUpperInvariant().Replace('\','/')))){
    $mapRows[1].SourcePath=$duplicatePath;$mapRows[1].SourceSHA256=$mapRows[0].SourceSHA256;Write-Maps
    Reject {Checkpoint} 'duplicate resolved source paths'
}
$mapRows[1].SourcePath=$savedPath;$mapRows[1].SourceSHA256=$savedHash
$mapRows[0].Width='8.1';Write-Maps
Reject {Checkpoint} 'native layout'
$mapRows[0].Width=8
foreach($field in @('Width','Height','TileCount','PaletteOffset','PixelOffset','ScreenOffset')){
    $saved=$mapRows[0].$field;$mapRows[0].$field=999;Write-Maps
    Reject {Checkpoint} 'native layout'
    $mapRows[0].$field=$saved
}
foreach($bad in @('..\maps\map0.obg','maps\..\maps\map0.obg','\maps\map0.obg','C:map0.obg','maps\map0.obg:stream','maps\NUL.obg','maps\COM1.obg','maps\CONIN$.obg',('maps\COM'+[char]0xb9+'.obg'),(Join-Path $env:TEMP 'outside-map.obg'),($run+'\maps\..\maps\map0.obg'))){
    $mapRows[0].SourcePath=$bad;Write-Maps
    Reject {Checkpoint} 'relative path|unsafe path|escapes|local drive'
}
# Drive-relative and root-relative spellings must be rejected even when the
# process current directory would resolve C:map0.obg to a real contained file.
$previousCwd=[Environment]::CurrentDirectory
try{
    [Environment]::CurrentDirectory=$mapDirectory
    foreach($bad in @('C:map0.obg','\maps\map0.obg')){
        $mapRows[0].SourcePath=$bad;Write-Maps
        Reject {Checkpoint} 'fully qualified local drive'
    }
}finally{[Environment]::CurrentDirectory=$previousCwd}
$mapRows[0].SourcePath=Join-Path $mapDirectory 'map0.obg';Write-Maps
$null=Checkpoint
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
    Reject {Checkpoint} 'OBG'
}
[IO.File]::WriteAllBytes($nativePath,$nativeBytes)
$mapRows[0].SourceSHA256=(Get-FileHash -LiteralPath $nativePath -Algorithm SHA256).Hash
$junction=Join-Path $run 'linked-maps'
$null=New-Item -ItemType Junction -Path $junction -Target $mapDirectory
try{
    $mapRows[0].SourcePath='linked-maps\map0.obg';Write-Maps
    Reject {Checkpoint} 'Reparse-point'
}finally{[IO.Directory]::Delete($junction)}
$mapRows[0].SourcePath='maps\map0.obg';Write-Maps
$null=Checkpoint
$mapRows | Select-Object Source,SourcePath,SourceSHA256,Width,Height,TileCount | Export-Csv -LiteralPath $mapIndex -NoTypeInformation
$null=Checkpoint
Assert $true 'Legacy rows without identity/offset columns did not validate.'
Write-Maps
# B1 regression: delete a captured manifest after its initial hash and before
# the final re-hash. The checkpoint must fail closed, not silently omit it.
$summaryPath=Join-Path $library 'summary.json'
$summaryBytes=[IO.File]::ReadAllBytes($summaryPath)
$global:romSummaryPath=$summaryPath
$global:romDeleteSummary=$true
$global:romSummaryHashes=0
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
    if($global:romDeleteSummary -and [IO.Path]::GetFullPath($target) -ieq [IO.Path]::GetFullPath($global:romSummaryPath)){
        $global:romSummaryHashes++
        if($global:romSummaryHashes -eq 1){Remove-Item -LiteralPath $global:romSummaryPath -Force}
    }
    return $result
}
try{
    Reject {Checkpoint} 'disappeared'
    Assert ($global:romSummaryHashes -ge 1 -and !(Test-Path -LiteralPath $summaryPath)) 'Regression did not remove the captured manifest.'
}finally{
    $global:romDeleteSummary=$false
    Remove-Item function:Get-FileHash -ErrorAction SilentlyContinue
    [IO.File]::WriteAllBytes($summaryPath,$summaryBytes)
}
Assert $true 'A captured manifest deleted before the final re-hash fails closed.'
Write-Output "PASS: $checks checkpoint integrity checks. Synthetic fixtures retained: $run"
