Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    "$PSScriptRoot\Set-DqixCandidateContext.ps1", [ref]$tokens, [ref]$errors)
if ($errors.Count -gt 0) { throw 'Context script syntax error.' }
$function = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Get-DqixContext'
}, $true)
. ([scriptblock]::Create($function.Extent.Text))
$assertions = 0
foreach ($slot in @('m','b','g','p','r','w','s')) {
    $result = Get-DqixContext "data\pack_lv5\chara_pc.gp2 > p_${slot}001.nsbmd" 'Characters'
    if ($result.Category -ne 'Items_Equipment') { throw "Equipment slot $slot not classified." }
    $assertions++
}
foreach ($slot in @('m','b','g','p','r','c','w','s','i')) {
    $result = Get-DqixContext "data\ani\d_${slot}001.spr" 'Unclassified'
    if ($result.Category -ne 'Items_Equipment') { throw "Icon slot $slot not classified." }
    $assertions++
}
foreach ($member in @('d_a001.nsbmd','d_f001.nsbmd','d_h001.nsbmd','wing001.nsbmd','coffin001.nsbmd')) {
    $result = Get-DqixContext "data\pack_lv5\chara_pd.gp2 > $member" 'Characters'
    if ($result.Category -ne 'Characters') { throw "Non-equipment member $member misclassified." }
    $assertions++
}
$result = Get-DqixContext 'data\pack_lv5\chara_pd.gp2 > d_g000.nsbmd' 'Characters'
if ($result.Category -ne 'Items_Equipment' -or $result.ClassificationEvidence -notmatch 'gloves') {
    throw 'Verified chara_pd glove source not classified.'
}
$assertions++
$result = Get-DqixContext 'data\pack_lv5\chara_pd.gp2 > d_r090.nsbmd' 'Characters'
if ($result.Category -ne 'Items_Equipment' -or $result.ClassificationEvidence -notmatch 'footwear') {
    throw 'Verified chara_pd footwear source not classified.'
}
$assertions++
$result = Get-DqixContext 'data\pack_lv5\chara_pc.gp2 > p_a001.nsbmd > p_g000_00.nsbtx' 'Characters'
if ($result.Category -ne 'Characters') { throw 'Nested internal name used instead of original equipment member.' }
$assertions++
$result = Get-DqixContext 'data\enemy\p_g001.chr > skin.nsbmd' 'Monsters'
if ($result.Category -ne 'Monsters') { throw 'Equipment-like name in unrelated archive misclassified.' }
$assertions++
$result = Get-DqixContext 'data\menu\d_i001.spr' 'UI'
if ($result.Category -ne 'UI') { throw 'Icon-like name outside documented directory misclassified.' }
$assertions++
$result = Get-DqixContext 'data\ani\unknown.spr' 'Unclassified'
if ($result.ClassificationConfidence -ne 'Unclassified') { throw 'Unknown category given false confidence.' }
$assertions++
Write-Host "$assertions context classification assertions passed."
$rules=Get-Content -LiteralPath "$PSScriptRoot\..\data\dqix-context-rules.json" -Raw|ConvertFrom-Json
if ($rules.SchemaVersion -ne 1) { throw 'Rule schema mismatch.' }
foreach ($rule in $rules.Rules) { $null=[regex]::new($rule.Pattern) }
$enemy=@($rules.Rules|Where-Object { 'data\pack_lv5\enemy.gp2 > b003a.mon > member[0000]' -match $_.Pattern })
if ($enemy.Count -ne 1 -or $enemy[0].Category -ne 'Monsters') { throw 'Enemy archive context rule missing.' }
$minimap=@($rules.Rules|Where-Object { 'data\pack_lv5\minimapt.gp2 > tile.nsbtx' -match $_.Pattern })
if ($minimap.Count -ne 1 -or $minimap[0].Subcategory -ne 'Minimap') { throw 'Minimap archive rule missing.' }
Write-Host '3 editable-context rule assertions passed.'

# The reviewed language record stores workspace-relative source paths. Verify the context stage
# resolves that path under -Workspace even when PowerShell's current directory is elsewhere.
$relativeEvidence = Get-Content -LiteralPath "$PSScriptRoot\..\data\dqix-language-evidence.json" -Raw | ConvertFrom-Json
$knownApproval = @($relativeEvidence.Approvals | Where-Object { $_.Source -eq 'data\bin\icon.nsarc > kanoke.nsbmd' }) | Select-Object -First 1
if ($null -eq $knownApproval -or $knownApproval.SourcePath -cne 'TEXTURE_EXPORT\assets\a001449\files\kanoke.nsbmd') {
    throw 'The expected workspace-relative language evidence fixture changed.'
}
$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-context-relative-path-' + [Guid]::NewGuid().ToString('N'))
$fixtureWorkspace = Join-Path $fixtureRoot 'workspace'
$candidateDirectory = Join-Path $fixtureWorkspace 'TEXTURE_CANDIDATES'
$texture2dDirectory = Join-Path $fixtureWorkspace 'TEXTURE_2D'
$fixtureOutput = Join-Path $fixtureWorkspace 'TEXTURE_CONTEXT'
$fixtureEvidence = Join-Path $fixtureRoot 'language-evidence.json'
$fixtureSource = Join-Path $fixtureWorkspace $knownApproval.SourcePath
[IO.Directory]::CreateDirectory((Split-Path -Parent $fixtureSource)) | Out-Null
[IO.Directory]::CreateDirectory($candidateDirectory) | Out-Null
[IO.Directory]::CreateDirectory($texture2dDirectory) | Out-Null
try {
    [IO.File]::WriteAllBytes($fixtureSource, [Text.Encoding]::UTF8.GetBytes('synthetic workspace-relative source'))
    $fixtureHash = (Get-FileHash -LiteralPath $fixtureSource -Algorithm SHA256).Hash
    @([pscustomobject]@{
        Source = $knownApproval.Source; SourcePath = $knownApproval.SourcePath; Category = 'Unclassified'
        Language = 'Neutral'; Kind = 'nitro-texture'; OriginalId = 'fixture:relative-source'
    }) | Export-Csv -LiteralPath (Join-Path $candidateDirectory 'candidates.csv') -NoTypeInformation -Encoding UTF8
    'Source,SourcePath,OriginalId,Reason' | Set-Content -LiteralPath (Join-Path $candidateDirectory 'review.csv') -Encoding UTF8
    'Id,Source,Path,Status,Detail' | Set-Content -LiteralPath (Join-Path $texture2dDirectory 'files.csv') -Encoding UTF8
    [ordered]@{ SchemaVersion = 1; Approvals = @([ordered]@{
        Source = $knownApproval.Source; SourcePath = $knownApproval.SourcePath; SourceSHA256 = $fixtureHash
        Language = 'English'; Evidence = 'Synthetic byte-bound path-resolution regression fixture.'
    }) } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $fixtureEvidence -Encoding UTF8

    $previousLocation = Get-Location
    try {
        Set-Location -LiteralPath $fixtureRoot
        & "$PSScriptRoot\Set-DqixCandidateContext.ps1" -Workspace $fixtureWorkspace `
            -CandidateDirectory $candidateDirectory -OutputDirectory $fixtureOutput -LanguageEvidencePath $fixtureEvidence | Out-Null
    } finally {
        Set-Location -LiteralPath $previousLocation
    }
    $resultRow = Import-Csv -LiteralPath (Join-Path $fixtureOutput 'candidates.csv') | Select-Object -First 1
    if ($null -eq $resultRow -or $resultRow.Language -cne 'English' -or $resultRow.SourcePath -cne $knownApproval.SourcePath) {
        throw 'Workspace-relative reviewed source did not hash and classify from a different current directory.'
    }
    Write-Host 'PASS: workspace-relative reviewed SourcePath resolves under -Workspace from a different current directory.'
} finally {
    if (Test-Path -LiteralPath $fixtureRoot) { Remove-Item -LiteralPath $fixtureRoot -Recurse -Force }
}
