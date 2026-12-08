[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
function HashFile([string]$p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant() }
function C([string]$p) { @((Import-Csv -LiteralPath $p)).Count }
$cp=(Resolve-Path $CheckpointPath).Path; $checkpoint=Get-Content $cp -Raw | ConvertFrom-Json
if($checkpoint.Status -ne 'validated' -or !$checkpoint.ArtifactValidated){throw 'Checkpoint is not validated.'}
$data=(Resolve-Path $checkpoint.DataWorkspace).Path
$manifest=(Resolve-Path $checkpoint.ManifestDirectory).Path
$summaryPath=Join-Path $manifest 'summary.json';$assetsPath=Join-Path $manifest 'assets.csv';$occPath=Join-Path $manifest 'occurrences.csv';$obgPath=Join-Path $manifest 'obg-sources.csv'
$summary=Get-Content $summaryPath -Raw | ConvertFrom-Json
$occurrenceRows=@(Import-Csv $occPath)
$spriteCount=@($occurrenceRows | Where-Object {$_.Kind -eq 'sprite-part'} | Group-Object SourceSHA256).Count
$mapCount=C $obgPath
$geometryPath=Join-Path (Split-Path $PSScriptRoot -Parent) 'DQIX_DATA\evidence\player-model-geometry-validation-v2.json'
if(!(Test-Path $geometryPath)){ $geometryPath=Join-Path (Get-Location) 'DQIX_DATA\evidence\player-model-geometry-validation-v2.json' }
$conversionPath=Join-Path (Get-Location) 'DQIX_DATA\evidence\player-model-conversion-summary.json'
$geometry=Get-Content $geometryPath -Raw | ConvertFrom-Json
$conversion=Get-Content $conversionPath -Raw | ConvertFrom-Json
$parsedCount=@($geometry | Where-Object {$_.status -eq 'parsed'}).Count
$failedCount=@($geometry | Where-Object {$_.status -ne 'parsed'}).Count
$fontManifest=Join-Path $data 'FONT_MASK_LIBRARY\manifest.json';$symbolManifest=Join-Path $data 'SYMBOL_LIBRARY_ROM\manifest.json'
$font=Get-Content $fontManifest -Raw | ConvertFrom-Json;$symbol=Get-Content $symbolManifest -Raw | ConvertFrom-Json
$sound=@(Get-ChildItem (Join-Path $data 'UNPACKED\data\data\sound') -File -ErrorAction SilentlyContinue | Where-Object {$_.Extension -match '^\.(sdat|strm|swav|swar|sseq|ssar|ssbr|sbnk|wav)$'})
$families=@(
 [ordered]@{family='texture';assets=[int]$checkpoint.CanonicalAssets;occurrences=[int]$checkpoint.Occurrences;viewable=[int]$summary.VerifiedCopies;metadataOnly=0;unsupported=0;corrupted=[int]$summary.InvalidImages;assemblyRequired=0;statusBasis='prepared TEXTURE_LIBRARY assets.csv/occurrences.csv/summary.json'},
 [ordered]@{family='model';assets=$parsedCount;occurrences=$parsedCount;viewable=$parsedCount;metadataOnly=0;unsupported=0;corrupted=$failedCount;assemblyRequired=0;statusBasis='player-model-geometry-validation-v2 parsed rows'},
 [ordered]@{family='player-part';assets=[int]$conversion.totalConverted;occurrences=[int]$conversion.totalConverted;viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=[int]$conversion.totalConverted;statusBasis='all converted player models retain unknown skeleton/semantic status'},
 [ordered]@{family='sprite';assets=$spriteCount;occurrences=$spriteCount;viewable=0;metadataOnly=$spriteCount;unsupported=0;corrupted=0;assemblyRequired=0;statusBasis='distinct sprite-part SourceSHA256 values in validated occurrences.csv; no capability classification attached'},
 [ordered]@{family='map';assets=$mapCount;occurrences=$mapCount;viewable=0;metadataOnly=$mapCount;unsupported=0;corrupted=0;assemblyRequired=0;statusBasis='validated obg-sources.csv rows; no capability classification attached'},
 [ordered]@{family='font';assets=[int]$font.EntryCount;occurrences=[int]$font.EntryCount;viewable=[int]$font.PngCount;metadataOnly=([int]$font.EntryCount-[int]$font.PngCount);unsupported=0;corrupted=0;assemblyRequired=0;statusBasis='ROM-bound FONT_MASK_LIBRARY manifest'},
 [ordered]@{family='audio';assets=$sound.Count;occurrences=$sound.Count;viewable=0;metadataOnly=$sound.Count;unsupported=0;corrupted=0;assemblyRequired=0;statusBasis='prepared sound files; native decoder intentionally not approved'},
 [ordered]@{family='symbol';assets=@($symbol.Entries).Count;occurrences=@($symbol.Entries).Count;viewable=0;metadataOnly=@($symbol.Entries).Count;unsupported=0;corrupted=0;assemblyRequired=0;statusBasis='ROM-bound candidate symbol manifest'}
)
$totals=[ordered]@{assets=0;occurrences=0;viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=0}
foreach($f in $families){foreach($k in @('assets','occurrences','viewable','metadataOnly','unsupported','corrupted','assemblyRequired')){$totals[$k]+=[int]$f[$k]}}
$report=[ordered]@{
 schemaVersion=1;reportId='g2-full-family-prepared-checkpoint-receipt';status='measured-with-explicit-classification-boundaries'
 checkpoint=[ordered]@{path=$cp;sha256=(HashFile $cp);romSha256=$checkpoint.RomSHA256;dataWorkspace=$data;manifestDirectory=$manifest;canonicalAssets=$checkpoint.CanonicalAssets;occurrences=$checkpoint.Occurrences}
 inputHashes=[ordered]@{assetsCsv=(HashFile $assetsPath);occurrencesCsv=(HashFile $occPath);summaryJson=(HashFile $summaryPath);obgSourcesCsv=(HashFile $obgPath);geometryValidation=(HashFile $geometryPath);conversionSummary=(HashFile $conversionPath);fontManifest=(HashFile $fontManifest);symbolManifest=(HashFile $symbolManifest)}
 totals=$totals;families=$families
 unmeasured=@();limitations=@('Sprite/map rows are measured source counts and are metadata-only because no per-row capability classifier is attached.','Native audio is metadata-only by decision.','Player-part rows are assembly-required because skeleton/attachment compatibility is not proven.','Family totals intentionally count cross-family evidence surfaces separately; they are not a deduplicated global asset count.')
 provenance='prepared checkpoint plus hash-bound DQIX_DATA evidence artifacts';generatedAt=[DateTime]::UtcNow.ToString('o')
}
$dir=Split-Path -Parent $OutputPath;if($dir -and !(Test-Path $dir)){New-Item -ItemType Directory $dir -Force|Out-Null};$report|ConvertTo-Json -Depth 12|Set-Content $OutputPath -Encoding UTF8
Write-Output "Wrote full-family G2 receipt: $OutputPath"
