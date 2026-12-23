[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$IntegrationDirectory,
    [Parameter(Mandatory=$true)][string]$BaselineManifestDirectory,
    [Parameter(Mandatory=$true)][string]$ReviewDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $IntegrationDirectory).Path
$base=(Resolve-Path -LiteralPath $BaselineManifestDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $output){throw 'Integration test output must be fresh.'}
$current="$root\cohort\manifests"
$old=@(Import-Csv -LiteralPath "$base\candidates.csv")
$new=@(Import-Csv -LiteralPath "$current\candidates.csv")
$occurrences=@(Import-Csv -LiteralPath "$current\occurrences.csv")
$assets=@(Import-Csv -LiteralPath "$current\assets.csv")
$report=Get-Content -LiteralPath "$root\integration.json" -Raw|ConvertFrom-Json
$languageMerge=Get-Content -LiteralPath "$root\language-cohort\merge.json" -Raw|ConvertFrom-Json
$bindingMerge=Get-Content -LiteralPath "$root\cohort\merge.json" -Raw|ConvertFrom-Json
$decisions=@(Import-Csv -LiteralPath "$ReviewDirectory\candidate-review.csv")
$tests=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Ok){if(!$Ok){throw "FAIL: $Name"};$tests.Add([ordered]@{Test=$Name;Passed=$true})}
function Key($Row){return $Row.Source+[char]0+$Row.SourcePath+[char]0+$Row.SourceTexture+[char]0+$Row.Palette+[char]0+$Row.OriginalId}
$byKey=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach($row in $new){if($byKey.ContainsKey((Key $row))){throw 'Duplicate current candidate identity.'};$byKey.Add((Key $row),$row)}
$changed=0;$excludedNonEnglish=0;$preservedFields=0
foreach($row in $old){
    if(!$byKey.ContainsKey((Key $row))){throw "Baseline candidate disappeared: $($row.OriginalId)"}
    $after=$byKey[(Key $row)]
    foreach($property in $row.PSObject.Properties){
        if($property.Name -in @('Language','LanguageEvidence')){continue}
        if($after.($property.Name) -cne $property.Value){throw "Changed baseline $($property.Name): $($row.Source) / $($row.SourceTexture)"}
        $preservedFields++
    }
    if($after.Language -cne $row.Language){
        $changed++
        Assert 'Only Unknown candidate language changes' ($row.Language -ceq 'Unknown' -and $after.Language -cin @('English','Neutral'))
    }
    if($row.Language -cin @('German','French','Spanish','Italian','de','fr','es','it')){
        $excludedNonEnglish++
        Assert 'Explicit non-English exclusion is unchanged' ($row.Language -ceq $after.Language -and $row.LanguageEvidence -ceq $after.LanguageEvidence)
    }
}
Assert 'All baseline candidate identities and non-language fields persist' ($preservedFields -gt $old.Count)
Assert 'All 96 native review dispositions persist' ($decisions.Count -eq 96 -and $report.Withheld -eq 28)
Assert 'Exactly 68 language decisions and four native bindings admitted' ($changed -eq 68 -and $report.LanguageAdmissions -eq 68 -and $report.BindingAdmissions -eq 4)
Assert 'Exactly four new candidate identities' ($new.Count -eq $old.Count+4)
Assert 'Unknown-language remainder is exactly 28' (@($new|Where-Object Language -CEQ 'Unknown').Count -eq 28)
Assert 'All 68 prior candidates and reviews retained in supersession lineage' ($languageMerge.ReviewedLanguageCandidatesReplaced -eq 68 -and $languageMerge.SupersededReviewRows -eq 68)
Assert 'Exactly 72 new source occurrences' ($occurrences.Count -eq 42189+72)
Assert 'Existing pilot target was not duplicated' ($report.ExistingPilotTargetsNotDuplicated -eq 1)
$pilot=@($occurrences|Where-Object Source -Match '^data\\ani\\def_icon\.pac::T00GDS0[12]\.nsbmd$')
Assert 'PAC targets use genuine original inventory IDs' ($pilot.Count -eq 4 -and @($pilot|Where-Object OriginalId -NotIn @('TEXTURE_2D:d0063828','TEXTURE_2D:d0063829')).Count -eq 0)
foreach($row in $pilot){
    $metadata=$row.ReplacementMetadata|ConvertFrom-Json
    Assert 'PAC metadata retains hashed native leaf and original ancestry' ($metadata.AncestorResources.Count -ge 2 -and $metadata.DecodedSHA256 -ceq $metadata.SourceSHA256 -and $metadata.TextureNameBytes -and $metadata.PaletteNameBytes)
}
$approvedDevelopment=@($occurrences|Where-Object {$_.Source -match '(?i)(?:^|[\\/])\.svn(?:[\\/]|$)|\.svn-base(?: > |$)' -and $_.LanguageEvidence -match 'Native parsed entries='})
Assert 'All 23 reviewed development aliases remain explicitly marked' ($approvedDevelopment.Count -eq 23 -and @($approvedDevelopment|Where-Object DevelopmentCopy -CNE 'True').Count -eq 0)
$counts=@{}
foreach($row in $occurrences){if(!$counts.ContainsKey($row.AssetId)){$counts[$row.AssetId]=0};$counts[$row.AssetId]++}
Assert 'All canonical per-asset occurrence totals agree' (@($assets|Where-Object {[int]$_.OccurrenceCount -ne $counts[$_.AssetId]}).Count -eq 0)
Assert 'No full-game or publication claim' (!$report.FullyExported -and !$report.PublicationPerformed -and !$bindingMerge.PublicationPerformed)
[IO.Directory]::CreateDirectory($output)|Out-Null
$tests|ConvertTo-Json -Depth 5|Set-Content -LiteralPath "$output\assertions.json" -Encoding UTF8
[ordered]@{Status='passed';Assertions=$tests.Count;ChangedLanguages=$changed;NewCandidates=4
    NewOccurrences=72;CanonicalAssets=$assets.Count;PreservedCandidateFieldsChecked=$preservedFields;OriginalPolicySHA256=$report.OriginalPolicySHA256
    ExplicitNonEnglishCandidatesPreserved=$excludedNonEnglish}|ConvertTo-Json|Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
Get-Content -LiteralPath "$output\summary.json" -Raw
