param([string]$ManifestDirectory,[string]$BaselineManifestDirectory,[string]$OutputDirectory,[string]$BaselineCheckpointPath,[string]$ExpectedMapIndexSHA256)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $OutputDirectory){throw 'Additive checkpoint must be fresh.'}
$manifestNames=@('assets.csv','occurrences.csv','candidates.csv','review.csv','summary.json','obg-sources.csv')
$captured=@{}
foreach($name in $manifestNames){
    $p=Join-Path $ManifestDirectory $name
    if(Test-Path -LiteralPath $p -PathType Leaf){$captured[$name]=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash}
}
$baseline=Get-Content -LiteralPath $BaselineCheckpointPath -Raw|ConvertFrom-Json
$summary=Get-Content -LiteralPath "$ManifestDirectory\summary.json" -Raw|ConvertFrom-Json
if($baseline.Status -cne 'validated' -or !$baseline.ArtifactValidated -or
    $baseline.ManifestDirectory -ine $BaselineManifestDirectory -or !$summary.ArtifactValidated -or !$summary.PreservedBaselineCells){
    throw 'Missing validated baseline or additive preservation receipt.'
}
foreach($m in $baseline.Manifests){
    if((Get-FileHash -LiteralPath (Join-Path $BaselineManifestDirectory $m.Name)).Hash -ine $m.SHA256){
        throw 'Historical checkpoint manifest changed.'
    }
}
foreach($p in $summary.BaseInputs.PSObject.Properties){
    if((Get-FileHash -LiteralPath $p.Name).Hash -ine $p.Value){throw 'Additive receipt input changed.'}
}
if($summary.BaseCanonicalAssets -ne $baseline.CanonicalAssets -or $summary.BaseOccurrences -ne $baseline.Occurrences){
    throw 'Additive baseline accounting differs.'
}
if($ExpectedMapIndexSHA256){
    if(!$captured.ContainsKey('obg-sources.csv')){throw 'Expected map index disappeared during additive checkpoint validation.'}
    if($captured['obg-sources.csv'] -ine $ExpectedMapIndexSHA256){throw 'Manifest changed during checkpoint validation.'}
}
$manifests=@()
foreach($name in $manifestNames){
    $p=Join-Path $ManifestDirectory $name
    if($captured.ContainsKey($name)){
        # Freeze the captured set: a manifest deleted after capture must fail
        # closed instead of being silently omitted from the additive checkpoint.
        if(!(Test-Path -LiteralPath $p -PathType Leaf)){throw "Manifest disappeared during additive checkpoint validation: $name"}
        $hash=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
        if($hash -cne $captured[$name]){throw 'Manifest changed during checkpoint validation.'}
        $manifests+=@{Name=$name;SHA256=$hash}
    } elseif(Test-Path -LiteralPath $p){
        throw "Manifest appeared during additive checkpoint validation: $name"
    }
}
if($manifests.Count -ne $captured.Count){throw 'Manifest set changed during additive checkpoint validation.'}
$helpers=@()
foreach($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixExportRules.cs','DqixRawMaterialContext.cs',
    'DqixAdditiveCohort.cs','Add-DqixReplacementMetadata.ps1','Add-DqixVerifiedRawMetadata.ps1','Merge-DqixPrivateCohort.ps1',
    'Merge-DqixAdditiveCohort.ps1','New-DqixViewerCheckpoint.ps1','New-DqixAdditiveCheckpoint.ps1',
    'DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixFonts.cs','Initialize-DqixViewerStartup.ps1')){
    $helperPath=$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })
    $helpers+=@{RelativePath=$name;SHA256=(Get-FileHash -LiteralPath $helperPath).Hash}
}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
$checkpoint=[ordered]@{
    SchemaVersion=1;Status='validated';CreatedAtUTC=[DateTime]::UtcNow.ToString('o')
    ManifestDirectory=[IO.Path]::GetFullPath($ManifestDirectory);CanonicalAssets=$summary.CanonicalAssets;Occurrences=$summary.Occurrences
    ArtifactValidated=$true;ArtifactValidationMode=$summary.ArtifactValidationMode;CoverageAudited=$false;FullyExported=$false
    PublicationPerformed=$false;DefaultActivated=$false;PreservedBaselineAssets=$summary.BaseCanonicalAssets
    PreservedBaselineOccurrences=$summary.BaseOccurrences;BaselineCheckpointPath=$BaselineCheckpointPath
    BaselineCheckpointSHA256=(Get-FileHash -LiteralPath $BaselineCheckpointPath).Hash
    Manifests=$manifests;Helpers=$helpers;Note='Prepared additive candidate only; historical files and default checkpoint unchanged.'
}
$checkpoint|ConvertTo-Json -Depth 10|Set-Content -LiteralPath "$OutputDirectory\viewer-checkpoint.json" -Encoding UTF8
$checkpoint
