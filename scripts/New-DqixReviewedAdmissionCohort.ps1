<#
.SYNOPSIS
Integrates hash-bound native reviews and verified static PAC targets into a fresh private cohort.
.DESCRIPTION
Preserves previous classification and replacement mappings for language-only
decisions. Development copies can only become explicit aliases of existing
runtime images. Original source, image and manifest files are never rewritten.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$BaseManifestDirectory,
    [Parameter(Mandatory=$true)][string]$ReviewDirectory,
    [Parameter(Mandatory=$true)][string]$BindingCandidateDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [switch]$VerifiedRawMaterialAddition
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if($VerifiedRawMaterialAddition){
    $rawReport=Get-Content -LiteralPath "$ReviewDirectory\report.json" -Raw|ConvertFrom-Json
    $rawRows=@(Import-Csv -LiteralPath "$BindingCandidateDirectory\candidates.csv")
    $rawReviewed=@(Import-Csv -LiteralPath "$ReviewDirectory\proposed-occurrences.csv")
    $rawApprovals=Get-Content -LiteralPath "$ReviewDirectory\proposed-source-approvals.json" -Raw|ConvertFrom-Json
    if($rawReport.TestsPassed -lt 162 -or $rawRows.Count -ne $rawReviewed.Count -or $rawRows.Count -gt 256){
        throw 'Raw admission differs from reviewed bounded package.'
    }
    foreach($r in $rawRows){
        $reviewed=@($rawReviewed|Where-Object CandidateId -CEQ $r.CandidateId)
        $m=$r.ReplacementMetadata|ConvertFrom-Json
        if($reviewed.Count -ne 1 -or $r.Language -cne $reviewed[0].Language -or $r.Source -cne $reviewed[0].Source -or
            $r.SourceSHA256 -ine $reviewed[0].SourceSHA256 -or $r.PixelHash -cne $reviewed[0].PixelHash -or
            !$m.VerifiedRawMaterialContext -or !$m.OriginalIndexProof){throw 'Raw admission changed accepted source/pixel/context review.'}
        foreach($field in @('OriginalId','SourcePath','SourceTexture','Palette','TextureNameBytes','PaletteNameBytes',
            'TextureBlockOffset','TextureEntryIndex','ModelIndex','MaterialIndex')){
            if([string]$r.$field -cne [string]$reviewed[0].$field){throw "Raw admission changed reviewed $field."}
        }
        $reviewedMetadata=$reviewed[0].ReplacementMetadata|ConvertFrom-Json
        foreach($field in @('ModelBlockOffset','ModelIndex','MaterialIndex','TextureBlockOffset','TextureEntryIndex',
            'PaletteBlockOffset','PaletteEntryIndex','TextureNameBytes','PaletteNameBytes','DecodedSHA256','WrapperChain')){
            if([string]$m.$field -cne [string]$reviewedMetadata.$field){throw "Raw admission changed reviewed metadata $field."}
        }
    }
    $languagePath=Join-Path $BindingCandidateDirectory 'accepted-language-evidence.json'
    if(!(Test-Path -LiteralPath $languagePath)){throw 'Explicit parent-accepted language evidence is required.'}
    & "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -StreamingAdditive -BaseManifestDirectory $BaseManifestDirectory `
        -CandidateDirectory $BindingCandidateDirectory -OutputDirectory $OutputDirectory -ReviewedLanguageEvidencePath $languagePath
    return
}
$base=(Resolve-Path -LiteralPath $BaseManifestDirectory).Path
$review=(Resolve-Path -LiteralPath $ReviewDirectory).Path
$binding=(Resolve-Path -LiteralPath $BindingCandidateDirectory).Path
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $output){throw 'Reviewed admission output must be fresh.'}
Add-Type -AssemblyName System.Drawing
if(!('DqixTextureCatalog' -as [type])){
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'))
}
$policy=Get-Content -LiteralPath "$PSScriptRoot\..\data\dqix-language-evidence.json" -Raw|ConvertFrom-Json
$proposal=Get-Content -LiteralPath "$review\proposed-language-evidence.json" -Raw|ConvertFrom-Json
$verification=Get-Content -LiteralPath "$review\verification.json" -Raw|ConvertFrom-Json
$decisions=@(Import-Csv -LiteralPath "$review\candidate-review.csv")
$prior=@(Import-Csv -LiteralPath "$base\candidates.csv")
function Review-Key($Row){return $Row.Source+[char]0+$Row.SourceTexture+[char]0+$Row.OriginalId+[char]0+$Row.ImagePath}
function Target-Key($Row){return $Row.Source+[char]0+$Row.SourceTexture+[char]0+$Row.Palette}
$priorByReview=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$priorTargets=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($row in $prior){
    $key=Review-Key $row
    if($priorByReview.ContainsKey($key)){throw 'Baseline review identity is ambiguous.'}
    $priorByReview.Add($key,$row);$null=$priorTargets.Add((Target-Key $row))
}
$oldOccurrences=@(Import-Csv -LiteralPath "$base\occurrences.csv")
$assets=@(Import-Csv -LiteralPath "$base\assets.csv")
$knownPixels=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($asset in $assets){$null=$knownPixels.Add($asset.PixelHash)}
if($policy.SchemaVersion -ne 1 -or $proposal.SchemaVersion -ne 1 -or
    $verification.CandidateCount -ne $decisions.Count -or $verification.ReviewedCount -ne $decisions.Count){
    throw 'Incomplete or unsupported native review.'
}
$approvals=[Collections.Generic.List[object]]::new()
$bySource=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach($approval in @($policy.Approvals)+@($proposal.Approvals)){
    if(!$approval.Source -or $approval.SourceSHA256 -notmatch '^[0-9a-fA-F]{64}$' -or
        $approval.Language -notin @('Neutral','English') -or !$approval.Evidence -or $bySource.ContainsKey($approval.Source)){
        throw 'Invalid or duplicate source-bound approval.'
    }
    $approvals.Add($approval);$bySource.Add($approval.Source,$approval)
}
$selected=[Collections.Generic.List[object]]::new()
foreach($decision in $decisions){
    if($decision.InspectedOriginalAtNativeResolution -cne 'True'){throw 'Native image not inspected.'}
    if($decision.Status -ne 'Reviewed-Proposed'){continue}
    $approval=$bySource[$decision.Source]
    if(!$approval.NativeCoverageComplete -or $approval.Issues.Count -ne 0 -or
        $approval.ParsedNativeParts.Count -ne @($approval.ReviewedNativeParts|Select-Object Id -Unique).Count){
        throw 'Proposed source lacks complete native-part coverage.'
    }
    $key=Review-Key $decision
    if(!$priorByReview.ContainsKey($key) -or $priorByReview[$key].Language -cne 'Unknown' -or
        $priorByReview[$key].ReplacementReadiness -cne 'MappedReadOnly'){throw 'Review does not identify one mapped Unknown candidate.'}
    $row=$priorByReview[$key].PSObject.Copy()
    $pixels=[DqixTextureCatalog]::Read($row.ImagePath)
    if($pixels.Hash -cne $decision.PixelHash -or $pixels.Width -ne [int]$decision.Width -or
        $pixels.Height -ne [int]$decision.Height -or
        (Get-FileHash -LiteralPath $row.ImagePath -Algorithm SHA256).Hash -ine $decision.PNGFileSHA256 -or
        (Get-FileHash -LiteralPath $row.SourcePath -Algorithm SHA256).Hash -ine $approval.SourceSHA256 -or
        $row.SourceSHA256 -ine $approval.SourceSHA256){throw 'Reviewed native bytes or mapping changed.'}
    if($row.Source -match '(?i)(?:^|[\\/])\.svn(?:[\\/]|$)|\.svn-base(?: > |$)' -and
        !$knownPixels.Contains($pixels.Hash)){throw 'Unique development image is not eligible for runtime admission.'}
    $selected.Add($row)
}
if($selected.Count -ne $verification.ProposedCount){throw 'Proposed candidate accounting differs.'}
$pilot=@(Import-Csv -LiteralPath "$binding\candidates.csv")
$newPilot=@($pilot|Where-Object {$_.Source -match '^data\\ani\\def_icon\.pac::T00GDS0[12]\.nsbmd$'})
if($pilot.Count -ne 5 -or $newPilot.Count -ne 4){throw 'Pilot source scope changed.'}
$excluded=@($pilot|Where-Object {$newPilot -notcontains $_})
foreach($row in $excluded){
    $represented=@($oldOccurrences|Where-Object {$_.Source -ceq $row.Source -and
        $_.SourceTexture -ceq $row.SourceTexture -and $_.Palette -ceq $row.Palette -and $_.Layout -ceq $row.Layout})
    if($represented.Count -ne 1){throw 'Excluded pilot target is not already represented.'}
    $canonical=@($assets|Where-Object AssetId -CEQ $represented[0].AssetId)[0]
    if(![DqixTextureCatalog]::Equal([DqixTextureCatalog]::Read($row.ImagePath),
        [DqixTextureCatalog]::Read((Join-Path $base $canonical.Path)))){throw 'Existing pilot pixels differ.'}
}
$inventory=@(Import-Csv -LiteralPath "$PSScriptRoot\TEXTURE_2D\files.csv")
foreach($group in @($newPilot|Group-Object Source)){
    $record=@($inventory|Where-Object Source -CEQ $group.Name)
    if($record.Count -ne 1){throw 'PAC native source inventory identity is ambiguous.'}
    $hash=(Get-FileHash -LiteralPath $record[0].Path -Algorithm SHA256).Hash
    $expected=if($record[0].Id -ceq 'd0063828'){'1e551c626430e86040ca9458e7d6841ec52215c5d94a38abb4c5d3110cdf3457'}
        elseif($record[0].Id -ceq 'd0063829'){'ea869b5cf3e8a6a4a26ae5c992889de6c1ffeaa93f30470361075611cfd3fa91'}
        else{throw 'Unexpected PAC inventory record.'}
    if($hash -ine $expected -or $group.Count -ne 2){throw 'Reviewed PAC native source changed.'}
    $approval=[pscustomobject]@{Source=$group.Name;SourceSHA256=$expected;Language='Neutral'
        ReviewedBy='AI native-part visual inspection';ReviewedNativeParts=2
        Evidence='Both native texture entries visually inspected at original resolution: pictorial red/gold panels and gold-edged dark rectangles, no lettering. Exact source hash and self-contained common material-index texture/palette references; no resized or composed replacements.'}
    if($bySource.ContainsKey($approval.Source)){throw 'PAC approval already exists.'}
    $approvals.Add($approval);$bySource.Add($approval.Source,$approval)
    foreach($row in $group.Group){
        if($row.SourcePath -ine $record[0].Path){throw 'Pilot source path disagrees with original inventory.'}
        if($priorTargets.Contains((Target-Key $row))){
            throw 'PAC pilot would duplicate an existing target.'
        }
        $row.OriginalId='TEXTURE_2D:'+$record[0].Id
    }
}
[IO.Directory]::CreateDirectory("$output\language-input")|Out-Null
[IO.Directory]::CreateDirectory("$output\binding-input")|Out-Null
function Empty-Review([string]$Path){[IO.File]::WriteAllText($Path,'"Source","SourcePath","Reason","Detail"'+"`r`n")}
$policy.Approvals=$approvals.ToArray()
$policy|ConvertTo-Json -Depth 30|Set-Content -LiteralPath "$output\language-evidence.json" -Encoding UTF8
$selected|Export-Csv -LiteralPath "$output\language-input\candidates.csv" -NoTypeInformation -Encoding UTF8
Empty-Review "$output\language-input\review.csv"
& "$PSScriptRoot\Set-DqixCandidateContext.ps1" -CandidateDirectory "$output\language-input" -OutputDirectory "$output\language-context" -LanguageEvidencePath "$output\language-evidence.json"|Out-Null
$context=@(Import-Csv -LiteralPath "$output\language-context\candidates.csv")
for($i=0;$i -lt $selected.Count;$i++){
    $selected[$i].Language=$context[$i].Language
    $selected[$i].LanguageEvidence=$context[$i].LanguageEvidence
}
$selected|Export-Csv -LiteralPath "$output\language-input\candidates.csv" -NoTypeInformation -Encoding UTF8
$newPilot|Export-Csv -LiteralPath "$output\binding-input\candidates.csv" -NoTypeInformation -Encoding UTF8
Empty-Review "$output\binding-input\review.csv"
& "$PSScriptRoot\Set-DqixCandidateContext.ps1" -CandidateDirectory "$output\binding-input" -OutputDirectory "$output\binding-context" -LanguageEvidencePath "$output\language-evidence.json"|Out-Null
& "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -CandidateDirectory "$output\binding-context" -OutputDirectory "$output\binding-metadata"|Out-Null
& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory $base -CandidateDirectory "$output\language-input" -OutputDirectory "$output\language-cohort" -ReviewedLanguageEvidencePath "$output\language-evidence.json"|Out-Null
& "$PSScriptRoot\Merge-DqixPrivateCohort.ps1" -BaseManifestDirectory "$output\language-cohort\manifests" -CandidateDirectory "$output\binding-metadata" -OutputDirectory "$output\cohort" -ReviewedLanguageEvidencePath "$output\language-evidence.json"|Out-Null
[ordered]@{Reviewed=$decisions.Count;LanguageAdmissions=$selected.Count;BindingAdmissions=$newPilot.Count
    ExistingPilotTargetsNotDuplicated=$excluded.Count;Withheld=$verification.WithheldCount
    ExplicitNonEnglishNotReprocessed=84;OriginalPolicySHA256=(Get-FileHash "$PSScriptRoot\..\data\dqix-language-evidence.json" -Algorithm SHA256).Hash
    ManifestDirectory="$output\cohort\manifests";PolicyPath="$output\language-evidence.json"
    FullyExported=$false;PublicationPerformed=$false}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath "$output\integration.json" -Encoding UTF8
Get-Content -LiteralPath "$output\cohort\merge.json" -Raw
