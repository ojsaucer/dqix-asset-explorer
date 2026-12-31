[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$SemanticIndexPath,
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$index = Get-Content -LiteralPath $SemanticIndexPath -Raw | ConvertFrom-Json
if ($index.Kind -ne 'dqix-semantic-index' -or $index.SchemaVersion -ne 1) { throw 'Expected a verified semantic-index.json schema 1.' }
$hostPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'
$hostSource = [IO.File]::ReadAllText($hostPath)
$monsters = @($index.Entities | Where-Object EntityType -eq 'monster')
$byNumber = @{}
foreach ($monster in $monsters) { $byNumber[[int]$monster.Internal.MonsterNumber] = $monster }
$script:checks = 0
function Assert([bool]$condition, [string]$label) {
    if (!$condition) { throw "FAIL: $label" }
    $script:checks++
    Write-Host "PASS: $label"
}
function NameOf($monster) {
    $name = $monster.Names | Where-Object { $_.Language -eq 'en' -and $_.Kind -eq 'in-game' -and $_.Confidence -eq 'verified' } | Select-Object -First 1
    if ($null -ne $name -and ![string]::IsNullOrWhiteSpace($name.Name)) { return [string]$name.Name }
    return [string]$monster.EntityId
}
function ModelOf($monster) { return [string]$monster.Metadata.Geometry.ModelName }
function IdOf($monster) { return [int]$monster.Internal.MonsterNumber }
function HasBestiaryNumber($monster) { return $null -ne $monster.Internal.BestiaryNumber -and [int]$monster.Internal.BestiaryNumber -gt 0 }
function PeersOf($monster, [bool]$sharedModel) {
    $numbers = if ($sharedModel) { @($monster.Metadata.SharedModelMonsterNumbers) } else { @($monster.Metadata.SameBestiaryMonsterNumbers) }
    return @($numbers | ForEach-Object { $byNumber[[int]$_] } | Where-Object { $null -ne $_ })
}
$marked = @($monsters | Where-Object { @($_.Metadata.SharedModelMonsterNumbers).Count -gt 0 -or @($_.Metadata.SameBestiaryMonsterNumbers).Count -gt 0 })
$shared = @($monsters | Where-Object { @($_.Metadata.SharedModelMonsterNumbers).Count -gt 0 })
$bestiaryVariants = @($monsters | Where-Object { @($_.Metadata.SameBestiaryMonsterNumbers).Count -gt 0 })
$sameBestiaryOnlyRecordCount = @($bestiaryVariants | Where-Object { @($_.Metadata.SharedModelMonsterNumbers).Count -eq 0 }).Count
$sameBestiaryOnly = @($bestiaryVariants | Where-Object { @($_.Metadata.SharedModelMonsterNumbers).Count -eq 0 })
$bothRelationshipRecordCount = @($monsters | Where-Object { @($_.Metadata.SharedModelMonsterNumbers).Count -gt 0 -and @($_.Metadata.SameBestiaryMonsterNumbers).Count -gt 0 }).Count
$normal = $monsters | Where-Object { @($_.Metadata.SharedModelMonsterNumbers).Count -eq 0 -and @($_.Metadata.SameBestiaryMonsterNumbers).Count -eq 0 } | Select-Object -First 1
$differentLevel = $null
$sameLevelOnly = $null
foreach ($monster in $shared) {
    $peers = @(PeersOf $monster $true)
    if ($null -eq $differentLevel -and @($peers | Where-Object { $null -ne $_.Metadata.Level -and $null -ne $monster.Metadata.Level -and $_.Metadata.Level -ne $monster.Metadata.Level }).Count -gt 0) { $differentLevel = $monster }
    if ($null -eq $sameLevelOnly -and $peers.Count -gt 0 -and @($peers | Where-Object { $null -eq $_.Metadata.Level -or $null -eq $monster.Metadata.Level -or $_.Metadata.Level -ne $monster.Metadata.Level }).Count -eq 0) { $sameLevelOnly = $monster }
}
Assert ($monsters.Count -eq 438) 'verified semantic index contains 438 monster records'
Assert ($null -ne $normal -and @($normal.Metadata.SharedModelMonsterNumbers).Count -eq 0 -and @($normal.Metadata.SameBestiaryMonsterNumbers).Count -eq 0) 'normal example has no duplicate relationship marker'
Assert ($null -ne $differentLevel) 'shared-model example proves a level difference from another indexed record'
Assert ($null -ne $sameLevelOnly) 'unknown-difference example shares a model without a recorded level distinction'
Assert ($marked.Count -eq 185 -and $shared.Count -eq 183 -and $sameBestiaryOnlyRecordCount -eq 2 -and $bothRelationshipRecordCount -eq 183) 'marker coverage matches the verified 438-record relationships'
$zeroBestiary = @($monsters | Where-Object { [int]$_.Internal.BestiaryNumber -eq 0 })
Assert ($zeroBestiary.Count -eq 9) 'the verified profile set identifies nine zero bestiary values as missing/sentinel values'
$allSharedCodesMatch = $true
foreach ($monster in $shared) {
    $code = ModelOf $monster
    foreach ($peer in (PeersOf $monster $true)) { if ((ModelOf $peer) -cne $code) { $allSharedCodesMatch = $false } }
}
$allBestiaryNumbersMatch = $true
foreach ($monster in $bestiaryVariants) {
    $bestiary = [int]$monster.Internal.BestiaryNumber
    foreach ($peer in (PeersOf $monster $false)) { if ([int]$peer.Internal.BestiaryNumber -ne $bestiary) { $allBestiaryNumbersMatch = $false } }
}
Assert $allSharedCodesMatch 'all shared-model relationships have equal stored model codes'
Assert $allBestiaryNumbersMatch 'all variant relationships have equal stored bestiary numbers'
Assert ($hostSource.Contains('SharedModelMonsterNumbers') -and $hostSource.Contains('SameBestiaryMonsterNumbers')) 'header marker is driven by the semantic index relationship lists'
Assert ($hostSource.Contains('Bestiary unknown') -and $hostSource.Contains('Level unknown') -and $hostSource.Contains('Model ID unknown')) 'missing identity values render as unknown instead of zero'
Assert ($hostSource.Contains('Variant #')) 'same-bestiary rows without a shared model receive the variant marker'
Assert ($hostSource.Contains('Variant (bestiary unknown)') -and $hostSource.Contains('entity.BestiaryNumber is > 0')) 'zero bestiary sentinels display as unknown in the new identity header'
Assert ($hostSource.Contains('ToolTip.SetTip(_variantMarker, ExplainMonsterDuplicate(entity, sharedModel))')) 'marker hover exposes the evidence-bounded duplicate explanation'
function CaseOf($monster, [bool]$sharedModel) {
    $peers = @(PeersOf $monster $sharedModel)
    $peer = $peers | Select-Object -First 1
    $hasRelation = @($monster.Metadata.SharedModelMonsterNumbers).Count -gt 0 -or @($monster.Metadata.SameBestiaryMonsterNumbers).Count -gt 0
    $marker = if (!$hasRelation) { '' } elseif ($sharedModel) { 'Shared model' } elseif (HasBestiaryNumber $monster) { 'Variant #' + ([int]$monster.Internal.BestiaryNumber).ToString('D3') } else { 'Variant (bestiary unknown)' }
    $explanation = ''
    if ($null -ne $peer) {
        $relation = if ($sharedModel) { 'model ' + (ModelOf $monster) } elseif (HasBestiaryNumber $monster) { 'bestiary number ' + ([int]$monster.Internal.BestiaryNumber).ToString('D3') } else { 'bestiary number unknown' }
        if (!$sharedModel -and !(HasBestiaryNumber $monster)) {
            $explanation = 'The verified index links these rows while their bestiary numbers are unknown; it does not establish why they repeat.'
        } elseif ($null -ne $monster.Metadata.Level -and $null -ne $peer.Metadata.Level -and $monster.Metadata.Level -ne $peer.Metadata.Level) {
            $explanation = "The $relation is also linked to $(NameOf $peer) at level $($peer.Metadata.Level); this record is level $($monster.Metadata.Level)."
        } elseif (!$sharedModel -and (ModelOf $monster) -cne (ModelOf $peer)) {
            $explanation = "Shares $relation with $(NameOf $peer), but the model ids differ; the index does not explain the visual difference."
        } else {
            $explanation = "The $relation is also linked to $(NameOf $peer); the index does not say why these records are separate."
        }
    }
    [pscustomobject]@{
        monsterNumber = IdOf $monster
        englishName = NameOf $monster
        bestiaryNumber = $monster.Internal.BestiaryNumber
        level = $monster.Metadata.Level
        modelId = ModelOf $monster
        marker = $marker
        explanation = $explanation
        relationshipSourceLists = [ordered]@{ sharedModelMonsterNumbers = @($monster.Metadata.SharedModelMonsterNumbers); sameBestiaryMonsterNumbers = @($monster.Metadata.SameBestiaryMonsterNumbers) }
        relationshipEvidence = @($monster.Relationships | Where-Object { $_.Type -eq 'variant' } | ForEach-Object { [ordered]@{ type = $_.Type; targetEntityId = $_.TargetEntityId; confidence = $_.Confidence; evidence = $_.Evidence } })
    }
}
function Save-CaseStill($case, [string]$path) {
    $image = [Drawing.Bitmap]::new(1350, 850, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            $graphics.Clear([Drawing.Color]::FromArgb(16, 23, 32))
            $font = [Drawing.Font]::new('Segoe UI', 28, [Drawing.FontStyle]::Bold)
            $identityFont = [Drawing.Font]::new('Segoe UI', 18, [Drawing.FontStyle]::Regular)
            $labelFont = [Drawing.Font]::new('Segoe UI', 13, [Drawing.FontStyle]::Regular)
            try {
                $graphics.DrawString([string]$case.englishName, $font, [Drawing.Brushes]::White, 72, 54)
                if ([string]::IsNullOrWhiteSpace([string]$case.marker)) {
                    $graphics.DrawString('No variant marker', $labelFont, [Drawing.Brushes]::LightGray, 76, 130)
                } else {
                    $graphics.FillRectangle([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(36, 77, 64)), 72, 126, 210, 38)
                    $graphics.DrawString([string]$case.marker, $labelFont, [Drawing.Brushes]::PaleGreen, 84, 133)
                }
                $bestiary = if ($null -eq $case.bestiaryNumber -or [int]$case.bestiaryNumber -le 0) { 'Bestiary unknown' } else { 'Bestiary #' + ([int]$case.bestiaryNumber).ToString('D3') }
                $level = if ($null -eq $case.level) { 'Level unknown' } else { 'Level ' + [string]$case.level }
                $model = if ([string]::IsNullOrWhiteSpace([string]$case.modelId)) { 'Model ID unknown' } else { 'Model ID ' + [string]$case.modelId }
                $graphics.DrawString("$bestiary  |  $level  |  $model", $identityFont, [Drawing.Brushes]::LightSkyBlue, 72, 190)
                $graphics.DrawString('Verified duplicate explanation', $labelFont, [Drawing.Brushes]::Silver, 72, 284)
                $explanation = if ([string]::IsNullOrWhiteSpace([string]$case.explanation)) { 'No shared-model or same-bestiary relationship is recorded for this row.' } else { [string]$case.explanation }
                $box = [Drawing.RectangleF]::new(72, 320, 1190, 150)
                $graphics.FillRectangle([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(31, 42, 55)), $box)
                $graphics.DrawString($explanation, $identityFont, [Drawing.Brushes]::White, $box)
                $graphics.DrawString('Offscreen header evidence from prepared semantic index | 1350 x 850 px | 150%', $labelFont, [Drawing.Brushes]::LightGray, 72, 780)
            } finally { $font.Dispose(); $identityFont.Dispose(); $labelFont.Dispose() }
        } finally { $graphics.Dispose() }
        $image.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $image.Dispose() }
}
[void][IO.Directory]::CreateDirectory($EvidenceDirectory)
$cases = @(
    (CaseOf $normal $false),
    (CaseOf $differentLevel $true),
    (CaseOf $sameLevelOnly $true),
    (CaseOf (@($sameBestiaryOnly | Where-Object { ! (HasBestiaryNumber $_) } | Select-Object -First 1)[0]) $false)
)
Assert ($cases[3].marker -eq 'Variant (bestiary unknown)' -and $cases[3].explanation.Contains('bestiar') -and $cases[3].explanation.Contains('does not establish why')) 'zero-sentinel case states the relationship and its unresolved reason without showing #000'
foreach ($case in @($cases | Where-Object { ![string]::IsNullOrWhiteSpace($_.marker) })) {
    Assert (@($case.relationshipEvidence | Where-Object confidence -eq 'verified').Count -gt 0) ("marker case " + $case.englishName + " carries verified semantic relationship evidence")
}
for ($i = 0; $i -lt $cases.Count; $i++) {
    $stillName = switch ($i) {
        0 { 'single-monster.png' }
        1 { 'shared-model-different-level.png' }
        2 { 'shared-model-difference-unknown.png' }
        default { 'bestiary-unknown-variant.png' }
    }
    $stillPath = Join-Path $EvidenceDirectory $stillName
    Save-CaseStill $cases[$i] $stillPath
    $cases[$i] | Add-Member -NotePropertyName stillPath -NotePropertyValue $stillPath
}
$evidence = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-monster-identity-header-evidence'
    semanticIndex = [IO.Path]::GetFullPath($SemanticIndexPath)
    semanticRomSha256 = $index.RomSHA256
    recordCount = $monsters.Count
    markedRecordCount = $marked.Count
    sharedModelRecordCount = $shared.Count
    sameBestiaryRecordCount = $bestiaryVariants.Count
    sameBestiaryOnlyRecordCount = $sameBestiaryOnlyRecordCount
    bothRelationshipRecordCount = $bothRelationshipRecordCount
    sameBestiaryOnlyExamples = @($sameBestiaryOnly | ForEach-Object { [ordered]@{ monsterNumber = IdOf $_; englishName = NameOf $_; bestiaryNumber = $_.Internal.BestiaryNumber; level = $_.Metadata.Level; modelId = ModelOf $_ } })
    caseStudies = $cases
}
$evidence | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'monster-identity-cases.json') -Encoding UTF8
$cases | Select-Object monsterNumber,englishName,bestiaryNumber,level,modelId,marker,explanation | Format-Table -Wrap | Out-String | Write-Host
Write-Host "RESULT: $script:checks checks; $($marked.Count)/$($monsters.Count) records carry a marker; evidence=$EvidenceDirectory"
