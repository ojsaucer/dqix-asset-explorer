<#
.SYNOPSIS
Refines source-context labels and carries known export failures into review.
.DESCRIPTION
Creates a separate manifest directory without changing candidates or raw images.
Equipment slots are labels, not claims about individual item identities.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CandidateDirectory,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$RulesPath,
    [string]$LanguageEvidencePath,
    [string]$Workspace
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$RulesPath){$RulesPath=(Join-Path $PSScriptRoot '..\data\dqix-context-rules.json')}
if(!$LanguageEvidencePath){$LanguageEvidencePath=(Join-Path $PSScriptRoot '..\data\dqix-language-evidence.json')}
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DqixWorkspaceSourcePaths.ps1')
$workspaceRoot = [IO.Path]::GetFullPath($Workspace)

function Get-DqixContext([string]$Source, [string]$Category) {
    $slots = @{
        m = 'headgear'; b = 'armor'; g = 'gloves'; p = 'legwear'
        r = 'footwear'; w = 'weapons'; s = 'shields'; c = 'accessories'
        i = 'items'
    }
    $result = [ordered]@{
        Category = $Category
        ClassificationEvidence = 'Original source/archive context; individual asset identity not mapped.'
        ClassificationConfidence = 'Context only'
        Subcategory = 'Unresolved context'
    }
    if (($Source -match '(?i)\\chara_pc\.gp2 > p_([mbgprws])\d{3}\.nsb(?:md|tx)(?: > |$)') -or
        ($Source -match '(?i)\\chara_pd\.gp2 > d_([mbgprws])\d{3}\.nsb(?:md|tx)(?: > |$)')) {
        $slot = $slots[$Matches[1].ToLowerInvariant()]
        $result.Category = 'Items_Equipment'
        $result.ClassificationEvidence = "Character-parts member naming: $slot slot; source member, not shared internal texture name. https://github.com/DQIX/wiki/blob/master/Character-Parts.md"
        $result.ClassificationConfidence = 'Documented naming convention'
        $result.Subcategory = 'Equipment - ' + $slot
    }
    elseif ($Source -match '(?i)(?:^|[\\ >])data\\ani\\d_([mbgprcwsi])\d{3}\.spr(?: > |$)') {
        $slot = $slots[$Matches[1].ToLowerInvariant()]
        $result.Category = 'Items_Equipment'
        $result.ClassificationEvidence = "Item-icon source naming: $slot slot; numeric item identity not mapped. https://github.com/DQIX/wiki/blob/master/Item-Icons.md"
        $result.ClassificationConfidence = 'Documented naming convention'
        $result.Subcategory = 'Item icons - ' + $slot
    }
    elseif ($Category -eq 'Unclassified') {
        $result.ClassificationEvidence = 'No verified category mapping for original source context.'
        $result.ClassificationConfidence = 'Unclassified'
    }
    return [pscustomobject]$result
}

$inputRoot = (Resolve-Path -LiteralPath $CandidateDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Choose a new context manifest directory: $output" }
$candidates = @(Import-Csv -LiteralPath "$inputRoot\candidates.csv")
$rules=(Get-Content -LiteralPath $RulesPath -Raw|ConvertFrom-Json)
if ($rules.SchemaVersion -ne 1) { throw 'Unsupported context rule schema.' }
foreach ($rule in $rules.Rules) {
    if ($rule.Category -notin @('UI','Items_Equipment','Characters','Monsters','Environments','Effects','Unclassified')) {
        throw 'Invalid context rule category.'
    }
    $null=[regex]::new($rule.Pattern)
}
$languageApprovals = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$approvedSourceHashes = @{}
if (Test-Path -LiteralPath $LanguageEvidencePath -PathType Leaf) {
    $languageRules = Get-Content -LiteralPath $LanguageEvidencePath -Raw | ConvertFrom-Json
    if ($languageRules.SchemaVersion -ne 1) { throw 'Unsupported language-evidence schema.' }
    foreach ($approval in $languageRules.Approvals) {
        if (!$approval.Source -or $approval.SourceSHA256 -notmatch '^[0-9a-fA-F]{64}$' -or
            $approval.Language -notin @('Neutral','English') -or !$approval.Evidence) {
            throw 'Invalid hash-bound reviewed-language evidence.'
        }
        if ($languageApprovals.ContainsKey($approval.Source)) { throw 'Duplicate language-evidence source.' }
        $languageApprovals.Add($approval.Source,$approval)
    }
}
elseif ($PSBoundParameters.ContainsKey('LanguageEvidencePath')) {
    throw 'Explicit language-evidence file is missing.'
}
$reviews = [Collections.Generic.List[object]]::new()
foreach ($row in (Import-Csv -LiteralPath "$inputRoot\review.csv")) {
    $reviews.Add($row)
}
foreach ($row in $candidates) {
    $context = Get-DqixContext $row.Source $row.Category
    if ($context.Category -ne 'Items_Equipment') {
        foreach ($rule in $rules.Rules) {
            if ($row.Source -match $rule.Pattern) {
                $context.Category=$rule.Category; $context.Subcategory=$rule.Subcategory
                $context.ClassificationEvidence=$rule.Evidence
                $context.ClassificationConfidence='Source context'
                break
            }
        }
    }
    $languageEvidence='Filename heuristic only; Neutral is not a guarantee about unrecognized text.'
    if ($row.Language -eq 'English') { $languageEvidence='Explicit English filename/archive marker; individual text still requires review if conflicting evidence appears.' }
    elseif ($row.Language -notin @('Neutral','Unknown')) { $languageEvidence='Explicit non-English marker; excluded by library language policy.' }
    if ($row.Language -eq 'Neutral' -and
        ($context.Category -eq 'UI' -and $context.Subcategory -ne 'Navigation graphics' -or
         $row.Source -match '(?i)(font|message|mes_|word|text|label|title|skillname|credits)')) {
        $row.Language='Unknown'
        $languageEvidence='Potential text-bearing context without verified language; withheld pending review.'
    }
    elseif ($row.Language -eq 'Neutral' -and $context.Category -in @('Items_Equipment','Monsters','Environments')) {
        $languageEvidence='Non-text source context inferred from evidenced asset family; unknown text remains reviewable.'
    }
    if ($languageApprovals.ContainsKey($row.Source)) {
        $approval = $languageApprovals[$row.Source]
        if ($row.Language -notin @('Neutral','Unknown') -and $row.Language -ne $approval.Language) {
            throw 'Neutral-language evidence conflicts with an explicit language marker.'
        }
        if (!$approvedSourceHashes.ContainsKey($row.SourcePath)) {
            $sourcePath = Resolve-DqixWorkspaceSourcePath -Workspace $workspaceRoot -SourcePath $row.SourcePath
            $approvedSourceHashes[$row.SourcePath] = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
        }
        if ($approvedSourceHashes[$row.SourcePath] -ine $approval.SourceSHA256) {
            throw "Reviewed neutral-language source bytes changed: $($row.Source)"
        }
        $row.Language = $approval.Language
        $languageEvidence = $approval.Evidence + '; source SHA256=' + $approval.SourceSHA256
    }
    $row.Category = $context.Category
    $row | Add-Member -NotePropertyName ClassificationEvidence -NotePropertyValue $context.ClassificationEvidence -Force
    $row | Add-Member -NotePropertyName ClassificationConfidence -NotePropertyValue $context.ClassificationConfidence -Force
    $row | Add-Member -NotePropertyName Subcategory -NotePropertyValue $context.Subcategory -Force
    $row | Add-Member -NotePropertyName LanguageEvidence -NotePropertyValue $languageEvidence -Force
}
$failed = @(Import-Csv -LiteralPath (Join-Path $Workspace 'TEXTURE_2D\files.csv') | Where-Object Status -eq 'failed')
$recoveredIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($candidate in $candidates) {
    if ($candidate.Kind -eq 'sprite-part') { $null=$recoveredIds.Add($candidate.OriginalId) }
}
$failuresCarried=0
foreach ($row in $failed) {
    if ($recoveredIds.Contains('TEXTURE_2D:'+$row.Id)) { continue }
    $failuresCarried++
    $reviews.Add([pscustomobject]@{
        Source = $row.Source; SourcePath = $row.Path; OriginalId = 'TEXTURE_2D:' + $row.Id
        Reason = 'Deferred existing 2D source failure: ' + $row.Detail
    })
}
[IO.Directory]::CreateDirectory($output) | Out-Null
if ($candidates.Count -eq 0) { throw 'No candidates to classify.' }
$candidates | Export-Csv -LiteralPath "$output\candidates.csv" -NoTypeInformation -Encoding UTF8
$reviews | Export-Csv -LiteralPath "$output\review.csv" -NoTypeInformation -Encoding UTF8
$summary = [ordered]@{
    CandidateOccurrences = $candidates.Count; ReviewItems = $reviews.Count
    Existing2DFailuresCarriedIntoReview = $failuresCarried
    Existing2DFailuresSupersededByNativeRecovery = $failed.Count-$failuresCarried
    Categories = @($candidates | Group-Object Category | Select-Object Name,Count)
    SourceImagesDirectory = $inputRoot; CompleteGameCoverageClaimed = $false
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
$summary | Format-List
