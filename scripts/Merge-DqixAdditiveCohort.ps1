param([string]$BaseManifestDirectory,[string]$CandidateDirectory,[string]$OutputDirectory,[string]$ReviewedLanguageEvidencePath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $OutputDirectory){throw 'Streaming additive output must be fresh.'}
$base=(Resolve-Path -LiteralPath $BaseManifestDirectory).Path
$inputRoot=(Resolve-Path -LiteralPath $CandidateDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory)
$rows=@(Import-Csv -LiteralPath "$inputRoot\candidates.csv")
if($rows.Count -eq 0 -or $rows.Count -gt 256){throw 'Streaming addition is bounded to256 reviewed targets.'}
if(!$ReviewedLanguageEvidencePath){throw 'Streaming addition requires explicit accepted language evidence.'}
$language=Get-Content -LiteralPath $ReviewedLanguageEvidencePath -Raw|ConvertFrom-Json
if($language.SchemaVersion -ne 1){throw 'Invalid additive language evidence.'}
$inputs=@("$base\assets.csv","$base\occurrences.csv","$base\candidates.csv","$base\review.csv","$base\summary.json",
    "$inputRoot\candidates.csv",$ReviewedLanguageEvidencePath)
$hashes=@{};foreach($p in $inputs){$hashes[$p]=(Get-FileHash -LiteralPath $p).Hash}
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\DqixTextureCatalog.cs","$PSScriptRoot\..\src\DqixDesktop\DqixViewerStartup.cs",
    "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixAdditiveCohort.cs") -ReferencedAssemblies @('System.Drawing','System.Core',[Management.Automation.PSObject].Assembly.Location)
foreach($row in $rows){
    $approval=@($language.Approvals|Where-Object Source -CEQ $row.Source)
    $m=$row.ReplacementMetadata|ConvertFrom-Json
    if($approval.Count -ne 1 -or !$approval[0].NativeCoverageComplete -or $approval[0].Issues.Count -ne 0 -or
        $row.Language -cne $approval[0].Language -or $row.Language -notin @('Neutral','English') -or
        $row.SourceSHA256 -ine $approval[0].SourceSHA256 -or $row.ReplacementReadiness -cne 'MappedReadOnly' -or
        $m.EncodingVerified -or $m.Source -cne $row.Source -or $m.SourceSHA256 -ine $row.SourceSHA256 -or
        (Get-FileHash -LiteralPath $row.SourcePath).Hash -ine $row.SourceSHA256){throw 'Additive source/language/read-only proof differs.'}
    $pixels=[DqixTextureCatalog]::Read($row.ImagePath)
    if($pixels.Hash -cne $row.PixelHash -or $pixels.Width -ne [int]$row.Width -or $pixels.Height -ne [int]$row.Height){
        throw 'Additive native image identity differs.'
    }
}
$matches=[DqixAdditiveCohort]::Matches("$base\assets.csv",[string[]]$rows.PixelHash)
$known=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($a in $matches){
    $null=$known.Add($a['PixelHash'])
    $path=[IO.Path]::GetFullPath((Join-Path $base $a['Path']))
    foreach($r in @($rows|Where-Object PixelHash -CEQ $a['PixelHash'])){
        if(![DqixTextureCatalog]::Equal([DqixTextureCatalog]::Read($path),[DqixTextureCatalog]::Read($r.ImagePath))){throw 'Canonical hash match is not exact RGBA.'}
    }
}
$new=@($rows|Where-Object {!$known.Contains($_.PixelHash)})
[IO.Directory]::CreateDirectory("$output\inputs")|Out-Null
$new|Export-Csv -LiteralPath "$output\inputs\new-images.csv" -NoTypeInformation -Encoding UTF8
& powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\..\Build-DqixTextureLibrary.ps1" -CandidatePath "$output\inputs\new-images.csv" -OutputDirectory "$output\supplement" | Out-Null
if($LASTEXITCODE -ne 0){throw 'Additive native library builder failed.'}
$progress=[Action[string]]{
    param($stage)
    [ordered]@{Stage=$stage;Utc=[DateTime]::UtcNow.ToString('o');BoundedNewTargets=$rows.Count}|
        ConvertTo-Json|Set-Content -LiteralPath "$output\progress.json" -Encoding UTF8
}
$result=[DqixAdditiveCohort]::Merge($base,"$output\supplement","$inputRoot\candidates.csv","$output\manifests",$progress)
[DqixAdditiveCohort]::VerifyPreservedCells($base,"$output\manifests",$progress)
foreach($p in $inputs){if((Get-FileHash -LiteralPath $p).Hash -cne $hashes[$p]){throw 'Input changed during additive merge.'}}
$summary=[ordered]@{
    SchemaVersion=2;CanonicalAssets=$result.Assets;Occurrences=$result.Occurrences
    BaseCanonicalAssets=$result.BaseAssets;BaseOccurrences=$result.BaseOccurrences;NewCanonicalAssets=$result.NewAssets
    NewOccurrences=$rows.Count;ExistingImageAliases=$result.Aliases;CandidateRows=$result.CandidateRows;ReviewRows=$result.ReviewRows
    ArtifactValidated=$true;ArtifactValidationMode='Exact checked delta plus streamed preservation of every historical cell; no repeated all-image decode'
    CoverageAudited=$false;FullyExported=$false;PublicationPerformed=$false;DefaultActivated=$false
    BaselineManifestDirectory=$base;BaseInputs=$hashes;PreservedBaselineCells=$true
    IntentionalHistoricalCellChanges=@('Relative view paths rebased with identical resolved paths','OccurrenceCount increased only for added aliases')
}
$summary|ConvertTo-Json -Depth 10|Set-Content -LiteralPath "$output\manifests\summary.json" -Encoding UTF8
$summary|ConvertTo-Json -Depth 10|Set-Content -LiteralPath "$output\merge.json" -Encoding UTF8
$summary
