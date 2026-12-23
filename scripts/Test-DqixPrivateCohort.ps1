[CmdletBinding()]
param([string]$ArtifactDirectory)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$ArtifactDirectory){$ArtifactDirectory=(Join-Path $PSScriptRoot 'TEST_2D')}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $ArtifactDirectory ('cohort_'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory("$run\base")|Out-Null
[IO.Directory]::CreateDirectory("$run\input")|Out-Null
$sourceRoot="$PSScriptRoot\TEXTURE_LIBRARY_V2.work\runtime-icon-audit-input"
$asset=Import-Csv -LiteralPath "$sourceRoot\assets.csv"|Select-Object -First 1
$occurrence=Import-Csv -LiteralPath "$sourceRoot\occurrences.csv"|Where-Object AssetId -eq $asset.AssetId|Select-Object -First 1
$asset.Path=[IO.Path]::GetFullPath((Join-Path $sourceRoot $asset.Path))
$asset.ThumbnailPath=[IO.Path]::GetFullPath((Join-Path $sourceRoot $asset.ThumbnailPath))
$asset.OccurrenceCount='1'
$occurrence.CanonicalPath=$asset.Path
$asset|Export-Csv "$run\base\assets.csv" -NoTypeInformation -Encoding UTF8
$occurrence|Export-Csv "$run\base\occurrences.csv" -NoTypeInformation -Encoding UTF8
$candidate=$occurrence.PSObject.Copy()
$candidate|Export-Csv "$run\base\candidates.csv" -NoTypeInformation -Encoding UTF8
[IO.File]::WriteAllText("$run\base\review.csv",'"Source","SourcePath","Reason","Detail","OriginalReview"'+"`r`n")
$alias=$candidate.PSObject.Copy()
$alias.Source+=' > synthetic-test-alias'
$alias.Category='UI'
$meta=$alias.ReplacementMetadata|ConvertFrom-Json
$meta.Source=$alias.Source
$alias.ReplacementMetadata=$meta|ConvertTo-Json -Depth 12 -Compress
$alias|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
$before=(Get-FileHash "$run\base\assets.csv" -Algorithm SHA256).Hash
& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\merged"|Out-Null
$summary=Get-Content "$run\merged\merge.json" -Raw|ConvertFrom-Json
$merged=Import-Csv "$run\merged\manifests\assets.csv"
$rows=@(Import-Csv "$run\merged\manifests\occurrences.csv")
$tests=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){if(!$Condition){throw "FAIL: $Name"};$tests.Add(@{Test=$Name;Passed=$true})}
Assert 'Exact RGBA alias does not add a canonical image' ($summary.CanonicalAssets -eq 1 -and $summary.NewCanonicalAssets -eq 0 -and $summary.ExistingImageAliases -eq 1)
Assert 'All source occurrences and per-asset counts are retained' ($rows.Count -eq 2 -and [int]$merged.OccurrenceCount -eq 2)
Assert 'Alias context adds a tag without changing primary classification' ($merged.Category -eq $asset.Category -and ($merged.Tags -split ';') -contains 'UI')
Assert 'Union links resolve to the untouched original canonical PNG' ((Get-Item -LiteralPath (Join-Path "$run\merged\manifests" $merged.Path)).FullName -eq $asset.Path)
Assert 'Input manifest hash is unchanged' ((Get-FileHash "$run\base\assets.csv" -Algorithm SHA256).Hash -eq $before)
Assert 'An alias-only merge never creates a texture-copy directory' (!(Test-Path "$run\merged\supplement"))
Assert 'Unvalidated cohort cannot claim publication or coverage' (!$summary.ArtifactValidated -and !$summary.CoverageAudited -and !$summary.PublicationPerformed)
$failed=$false
try{& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\merged"|Out-Null}catch{$failed=$_.Exception.Message -like '*must be fresh*'}
Assert 'Existing outputs cannot be overwritten' $failed
$development=$alias.PSObject.Copy()
$development.Source='data\bin\fixture.nsarc > .svn\text-base\fixture.chr.svn-base > fixture.nsbmd'
$developmentMetadata=$development.ReplacementMetadata|ConvertFrom-Json
$developmentMetadata.Source=$development.Source
$development.ReplacementMetadata=$developmentMetadata|ConvertTo-Json -Depth 12 -Compress
$development|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\development-alias"|Out-Null
$developmentRows=@(Import-Csv "$run\development-alias\manifests\occurrences.csv")
Assert 'Exact development aliases retain their explicit development-copy disposition' ($developmentRows.Count -eq 2 -and $developmentRows[1].DevelopmentCopy -ceq 'True')
$bitmap=New-Object Drawing.Bitmap 1,1
try{$bitmap.SetPixel(0,0,[Drawing.Color]::FromArgb(255,1,2,3));$bitmap.Save("$run\development-only.png",[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
$development.ImagePath="$run\development-only.png"
$development|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
$failed=$false
try{& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\development-only"|Out-Null}catch{$failed=$_.Exception.Message -like '*Development-only unique*'}
Assert 'Language approval cannot admit a unique development-only image' $failed
$alias.SourceSHA256='0'*64
$alias|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
$failed=$false
try{& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\changed-source"|Out-Null}catch{$failed=$_.Exception.Message -like '*source identity*'}
Assert 'Forged source hashes cannot inherit an existing image alias' $failed
$alias.SourceSHA256=$candidate.SourceSHA256
$alias.Language='Neutral'
$approval=@{Source=$alias.Source;SourceSHA256=$alias.SourceSHA256;Language='Neutral';Evidence='Explicit owner review of synthetic non-text fixture.'}
$alias.LanguageEvidence=$approval.Evidence
$prior=$alias.PSObject.Copy()
$prior.Language='Unknown'
$prior.LanguageEvidence='Unreviewed fixture.'
@($candidate,$prior)|Export-Csv "$run\base\candidates.csv" -NoTypeInformation -Encoding UTF8
$review=$prior.PSObject.Copy()
$review|Add-Member -NotePropertyName Reason -NotePropertyValue 'language-unknown-review' -Force
$review|Add-Member -NotePropertyName Detail -NotePropertyValue '' -Force
$review|Export-Csv "$run\base\review.csv" -NoTypeInformation -Encoding UTF8
$alias|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
@{SchemaVersion=1;Approvals=@($approval)}|ConvertTo-Json -Depth 5|Set-Content "$run\language.json" -Encoding UTF8
$failed=$false
try{& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\unreviewed-duplicate"|Out-Null}catch{$failed=$_.Exception.Message -like '*explicit reviewed-language replacement*'}
Assert 'Duplicate candidate replacement requires explicit evidence opt-in' $failed
& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\language-merged" -ReviewedLanguageEvidencePath "$run\language.json"|Out-Null
$languageSummary=Get-Content "$run\language-merged\merge.json" -Raw|ConvertFrom-Json
$languageCandidates=@(Import-Csv "$run\language-merged\manifests\candidates.csv")
Assert 'Reviewed unknown candidate is replaced, not duplicated' ($languageSummary.ReviewedLanguageCandidatesReplaced -eq 1 -and $languageCandidates.Count -eq 2 -and @($languageCandidates|Where-Object Language -eq 'Unknown').Count -eq 0)
Assert 'Language review adds an occurrence without duplicating pixels' ($languageSummary.CanonicalAssets -eq 1 -and $languageSummary.Occurrences -eq 2)
Assert 'Resolved language review and original candidate remain preserved' ($languageSummary.SupersededReviewRows -eq 1 -and $languageSummary.ReviewRows -eq 0 -and (Get-Content "$run\language-merged\superseded-candidates.json" -Raw|ConvertFrom-Json).Language -eq 'Unknown')
$alias.Layout+='; changed'
$alias|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
$failed=$false
try{& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\changed-layout" -ReviewedLanguageEvidencePath "$run\language.json"|Out-Null}catch{$failed=$_.Exception.Message -like '*changes native Layout*'}
Assert 'Language review cannot approve changed native geometry' $failed
$alias.Layout=$prior.Layout
$alias|Export-Csv "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
$prior.Language='Neutral'
@($candidate,$prior)|Export-Csv "$run\base\candidates.csv" -NoTypeInformation -Encoding UTF8
$failed=$false
try{& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$run\base" -CandidateDirectory "$run\input" -OutputDirectory "$run\already-admitted" -ReviewedLanguageEvidencePath "$run\language.json"|Out-Null}catch{$failed=$_.Exception.Message -like '*explicit reviewed-language replacement*'}
Assert 'Language review cannot silently replace an already approved candidate' $failed
$tests|ConvertTo-Json -Depth 4|Set-Content "$run\assertions.json" -Encoding UTF8
Write-Host "$($tests.Count) private cohort assertions passed. Artifacts: $run"
