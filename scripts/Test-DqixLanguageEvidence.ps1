[CmdletBinding()]
param(
    [string]$ArtifactDirectory
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$ArtifactDirectory){$ArtifactDirectory=Get-DqixTestRoot 'le';$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$run = Join-Path $ArtifactDirectory ([Guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $ArtifactDirectory -Quiet}; throw $failure }
[IO.Directory]::CreateDirectory("$run\input") | Out-Null
# The context script carries today's known 2D failures from TEXTURE_2D\files.csv. This suite is
# synthetic, so it hands the script an empty table of its own instead of the developer's prepared tree.
[IO.Directory]::CreateDirectory("$run\workspace\TEXTURE_2D") | Out-Null
[IO.File]::WriteAllText("$run\workspace\TEXTURE_2D\files.csv", ('"Id","Source","Path","Status","Detail"' + "`r`n"))
$sourcePath = Join-Path "$run\workspace" 'source.bin'
[IO.File]::WriteAllText($sourcePath,'synthetic non-text image source')
$source = 'data\bin\icon.nsarc > tsubo_01.spr'
$row = [pscustomobject]@{
    ImagePath='synthetic.png';Source=$source;SourcePath=$sourcePath;SourceTexture='synthetic'
    Palette='embedded';Evidence='synthetic';Kind='sprite-part';Category='Unclassified'
    Language='Neutral';OriginalId='synthetic'
}
function Save-Input {
    $row | Export-Csv -LiteralPath "$run\input\candidates.csv" -NoTypeInformation -Encoding UTF8
}
Save-Input
[IO.File]::WriteAllText("$run\input\review.csv",'"Source","SourcePath","OriginalId","Reason"'+"`r`n")
$approval = [pscustomobject]@{
    Source=$source;SourceSHA256=(Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
    Language='Neutral';Evidence='Synthetic explicit visual-review proof.'
}
function Save-Evidence {
    @{SchemaVersion=1;Approvals=@($approval)} | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath "$run\evidence.json" -Encoding UTF8
}
Save-Evidence
$results = [Collections.Generic.List[object]]::new()
function Assert([string]$name,[bool]$condition) {
    if (!$condition) { throw "FAIL: $name" }
    $results.Add([pscustomobject]@{Test=$name;Passed=$true})
}
Assert 'Synthetic reviewed source stays inside the supplied workspace' ([IO.Path]::GetFullPath($sourcePath).StartsWith([IO.Path]::GetFullPath("$run\workspace").TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase))
function Context([string]$name) {
    & "$PSScriptRoot\Set-DqixCandidateContext.ps1" -CandidateDirectory "$run\input" `
        -OutputDirectory "$run\$name" -LanguageEvidencePath "$run\evidence.json" -Workspace "$run\workspace" | Out-Null
}
function Reject([string]$name,[string]$expected) {
    $failed=$false
    try { Context $name } catch { $failed=$_.Exception.Message -like $expected }
    Assert $name $failed
}
Context 'approved'
$actual = Import-Csv -LiteralPath "$run\approved\candidates.csv"
Assert 'Hash-bound proof restores neutrality after conservative UI language review' ($actual.Language -eq 'Neutral')
Assert 'Runtime context uses exact source membership rather than opaque texture names' ($actual.Category -eq 'UI' -and $actual.Subcategory -eq 'Field icons and props')
Assert 'Language provenance records explicit evidence and source hash' ($actual.LanguageEvidence -like '*Synthetic explicit visual-review proof*source SHA256=*')
[IO.File]::AppendAllText($sourcePath,'changed')
Reject 'changed-source' '*Reviewed neutral-language source bytes changed*'
[IO.File]::WriteAllText($sourcePath,'synthetic non-text image source')
$row.Language='de'; Save-Input
Reject 'conflicting-language' '*conflicts with an explicit language marker*'
$row.Language='Neutral'; Save-Input
$approval.Language='English'; Save-Evidence
Context 'reviewed-english'
$actual=Import-Csv -LiteralPath "$run\reviewed-english\candidates.csv"
Assert 'Hash-bound readable English proof can resolve an unmarked UI source' ($actual.Language -eq 'English')
$approval.Language='de'; Save-Evidence
Reject 'invalid-approval-policy' '*Invalid hash-bound reviewed-language evidence*'
$approval.Language='Neutral'; Save-Evidence
$failed=$false
try {
    & "$PSScriptRoot\Set-DqixCandidateContext.ps1" -CandidateDirectory "$run\input" `
        -OutputDirectory "$run\missing-evidence" -LanguageEvidencePath "$run\missing.json" | Out-Null
}
catch { $failed=$_.Exception.Message -like '*Explicit language-evidence file is missing*' }
Assert 'Explicit missing approval file is not silently ignored' $failed
$row.Source='data\bin\icon.nsarc > field_satori.spr'; Save-Input
Context 'unapproved-book'
$actual = Import-Csv -LiteralPath "$run\unapproved-book\candidates.csv"
Assert 'Unreviewed UI asset remains language-unknown despite runtime category context' ($actual.Language -eq 'Unknown')
$results | Export-Csv -LiteralPath "$run\assertions.csv" -NoTypeInformation -Encoding UTF8
Write-Host "$($results.Count) language-evidence assertions passed. Artifacts: $run"
if($ownTestRoot){Clear-DqixTestRun -Path $ArtifactDirectory -Quiet}
