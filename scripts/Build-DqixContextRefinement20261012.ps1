[CmdletBinding()]
param(
    [string]$InputDirectory,
    [string]$OutputDirectory,
    [string]$EvidenceDirectory,
    [string]$RulesPath,
    [datetime]$DeadlineUtc = [datetime]'2026-10-12T20:45:50Z'
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$InputDirectory){$InputDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\runtime-icon-audit-input')}
if(!$OutputDirectory){$OutputDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\manifests')}
if(!$EvidenceDirectory){$EvidenceDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence')}
if(!$RulesPath){$RulesPath=(Join-Path $PSScriptRoot '..\data\dqix-context-refinement-20261012.json')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
function Assert-Time { if ([datetime]::UtcNow -ge $DeadlineUtc.ToUniversalTime()) { throw 'Context refinement deadline reached; inputs remain unchanged.' } }
Assert-Time
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a fresh manifest output directory.' }
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixContextRefinement20261012.cs")
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing
$inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
$outputRoot=[IO.Path]::GetFullPath($OutputDirectory)
$config=Get-Content -LiteralPath $RulesPath -Raw | ConvertFrom-Json
if ($config.SchemaVersion -ne 1 -or $config.DecompCommit -ne 'cfa6f3853d38bec8283798dde99c1dc13ead5c13') { throw 'Unexpected context evidence version.' }
$rules=@{}
foreach ($rule in $config.Rules) { $rules[$rule.Id]=$rule; if ($rule.PSObject.Properties.Name -contains 'Pattern') { $null=[regex]::new($rule.Pattern) } }
$cast=@{}
foreach ($row in (Import-Csv -LiteralPath "$EvidenceDirectory\cast-records.csv")) {
    if (!$row.SpriteSource) { continue }
    if (!$cast.ContainsKey($row.SpriteSource)) { $cast[$row.SpriteSource]=[Collections.Generic.List[object]]::new() }
    $cast[$row.SpriteSource].Add($row)
}
$tables=@{}
$inputHashes=@{}
foreach ($name in 'assets','occurrences','candidates') {
    Assert-Time
    $path="$inputRoot\$name.csv"
    $inputHashes[$name]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $tables[$name]=[DqixContextRefinement20261012+CsvTable]::Read($path)
}
$inputHashes['review']=(Get-FileHash -LiteralPath "$inputRoot\review.csv" -Algorithm SHA256).Hash
$assets=$tables.assets; $occurrences=$tables.occurrences; $candidates=$tables.candidates
$unknown=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach ($row in $assets.Rows) {
    if ($assets.Get($row,'Category') -eq 'Unclassified') { $unknown.Add($assets.Get($row,'AssetId'),$row) }
}
$sourceContexts=@{}
$sourceEvidence=[Collections.Generic.List[object]]::new()
$sourceHashes=@{}
function Get-SourceContext($table,[string[]]$row) {
    $source=$table.Get($row,'Source')
    if ($sourceContexts.ContainsKey($source)) { return $sourceContexts[$source] }
    $context=[ordered]@{ Category='Unclassified'; Subcategory='Unresolved source context'; Rule=''; Evidence=''; Reason='No verified source-family usage mapping.' }
    $matched=$null; $hash=''; $animations=''; $castReferences=''
    $path=$table.Get($row,'SourcePath')
    if ($cast.ContainsKey($source)) {
        $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if (@($cast[$source] | Where-Object SpriteSHA256 -eq $hash).Count -eq 0) { throw "Cast evidence source hash mismatch: $source" }
        $matched=$rules['exact-usa-area-cast']
        $castReferences=(@($cast[$source] | ForEach-Object { "$($_.Source)#member=$($_.MemberIndex);record=$($_.RecordOffset);castId=$($_.CharacterId)" }) -join ' | ')
    }
    elseif ($source -match $rules['numbered-directional-character-sprites'].Pattern) {
        $bytes=[IO.File]::ReadAllBytes($path)
        $hash=[DqixAssetContainers]::Hash($bytes)
        try {
            $sprite=[DqixGraphics]::ReadSprite($bytes)
            $names=[DqixContextRefinement20261012]::ReadSpriteAnimations($bytes,$bytes.Length-$sprite.TrailingBytes,$sprite.Frames.Count)
            $directional=@($names | Where-Object { $_ -match '^(?:stand|walk|sleep|talk)_(?:[lr]_)?(?:up|down|left|right)$' } | Select-Object -Unique)
            $animations=$names -join ';'
            if ($directional.Count -ge 3) { $matched=$rules['numbered-directional-character-sprites'] }
            else { $context.Reason='Numbered SPR family has no exact USA area-cast link and fewer than three evidenced directional character animation names.' }
        }
        catch { $context.Reason='Numbered SPR animation table is not fully verified: '+$_.Exception.Message }
        $context.Subcategory='Numbered SPR family - usage unverified'
    }
    if (!$matched) {
        foreach ($rule in $config.Rules) {
            if ($rule.Id -in @('exact-usa-area-cast','numbered-directional-character-sprites')) { continue }
            if ($source -match $rule.Pattern) { $matched=$rule; break }
        }
    }
    if ($matched) {
        if (!$hash) { $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
        $context.Category=$matched.Category; $context.Subcategory=$matched.Subcategory
        $context.Rule=$matched.Id; $context.Evidence=$matched.Evidence+' Exact source: '+$source+'; source SHA256='+$hash+'.'
        $context.Reason=''
    }
    elseif ($source -match '^data\\bin\\btarc\.nsarc > .*\.chr') {
        $context.Subcategory='Battle-archive CHR model resources'
        $context.Reason='Pinned battle archive loader establishes CHR model resource context, but no verified semantic category or individual model identity.'
    }
    elseif ($source -match '^data\\event_lv5\\') {
        $context.Subcategory='Event-lv5 CHR model resource family'
        $context.Reason='Exact event archive/member provenance retained; source family does not establish character, scenery or effect identity.'
    }
    elseif ($source -match '^data\\ani\\([^\\ >]+)\.pac::') {
        $context.Subcategory='Unresolved sprite pack: '+$Matches[1]+'.pac'
        $context.Reason='Exact sprite-pack/member provenance exists but no verified use for this member family.'
    }
    else {
        $context.Subcategory='Standalone SPR source - usage unverified'
        $context.Reason='Exact source name is retained; its use is not verified by cast, animation-family or bounded runtime/archive evidence.'
    }
    if (!$context.Evidence) { $context.Evidence=$context.Reason+' Exact source: '+$source+'.' }
    $obj=[pscustomobject]$context
    $sourceContexts[$source]=$obj
    if ($hash) { $sourceHashes[$path]=$hash }
    $sourceEvidence.Add([pscustomobject]@{
        Source=$source; SourcePath=$path; SourceSHA256=$hash; Category=$obj.Category
        Subcategory=$obj.Subcategory; Rule=$obj.Rule; Evidence=$obj.Evidence
        Reason=$obj.Reason; CastReferences=$castReferences; AnimationNames=$animations
    })
    return $obj
}
$aliases=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
foreach ($row in $occurrences.Rows) {
    $id=$occurrences.Get($row,'AssetId')
    if (!$unknown.ContainsKey($id)) { continue }
    if (!$aliases.ContainsKey($id)) { $aliases.Add($id,[Collections.Generic.List[object]]::new()) }
    $aliases[$id].Add($row)
    $null=Get-SourceContext $occurrences $row
}
$decisions=@{}
$changes=[Collections.Generic.List[object]]::new()
$remaining=[Collections.Generic.List[object]]::new()
foreach ($id in $unknown.Keys) {
    Assert-Time
    $row=$unknown[$id]
    $representative=Get-SourceContext $assets $row
    $categories=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $applied=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($alias in $aliases[$id]) {
        $context=Get-SourceContext $occurrences $alias
        if ($context.Category -ne 'Unclassified') { $null=$categories.Add($context.Category); $null=$applied.Add($context.Rule) }
        $prior=$occurrences.Get($alias,'Category')
        if ($prior -ne 'Unclassified') { $null=$categories.Add($prior) }
    }
    $decision=[pscustomobject]@{
        Category=$representative.Category; Subcategory=$representative.Subcategory
        Rule=($applied | Sort-Object) -join ';'; Evidence=$representative.Evidence; Reason=$representative.Reason
    }
    if ($categories.Count -gt 1) {
        $decision.Category='Unclassified'; $decision.Subcategory='Shared canonical image - conflicting source categories'
        $decision.Reason='Pixel-identical aliases have multiple source categories: '+(($categories | Sort-Object) -join ', ')+'. Source contexts are retained separately; no forced category.'
        $decision.Evidence=$decision.Reason
    }
    $decisions[$id]=$decision
    $record=[pscustomobject]@{ AssetId=$id; Source=$assets.Get($row,'Source'); Before='Unclassified'; After=$decision.Category; Subcategory=$decision.Subcategory; Rules=$decision.Rule; Reason=$decision.Reason }
    if ($decision.Category -eq 'Unclassified') { $remaining.Add($record) } else { $changes.Add($record) }
}
$extra=@('ContextRefinementRule','ContextRefinementReason','SourceContextCategory','SourceContextSubcategory','SourceContextEvidence','SourceContextConfidence')
foreach ($table in $tables.Values) { $table.AddColumns($extra) }
function Set-Context($table,[string[]]$row,$decision,$sourceContext) {
    $table.Set($row,'SourceContextCategory',$table.Get($row,'Category'))
    $table.Set($row,'SourceContextSubcategory',$table.Get($row,'Subcategory'))
    $table.Set($row,'SourceContextEvidence',$table.Get($row,'ClassificationEvidence'))
    $table.Set($row,'SourceContextConfidence',$table.Get($row,'ClassificationConfidence'))
    if ($sourceContext.Category -ne 'Unclassified') {
        $table.Set($row,'SourceContextCategory',$sourceContext.Category)
        $table.Set($row,'SourceContextSubcategory',$sourceContext.Subcategory)
        $table.Set($row,'SourceContextEvidence',$sourceContext.Evidence)
        $table.Set($row,'SourceContextConfidence','Evidence-backed source family')
    }
    $table.Set($row,'Category',$decision.Category); $table.Set($row,'Subcategory',$decision.Subcategory)
    $table.Set($row,'ClassificationEvidence',$decision.Evidence)
    $table.Set($row,'ClassificationConfidence',$(if ($decision.Category -eq 'Unclassified') { 'Unclassified' } else { 'Evidence-backed source family' }))
    $table.Set($row,'ContextRefinementRule',$decision.Rule); $table.Set($row,'ContextRefinementReason',$decision.Reason)
    if ($table.Columns.ContainsKey('Tags')) { $table.Set($row,'Tags',($table.Get($row,'Tags') -replace '\bUnclassified\b',$decision.Category)) }
}
$candidateLinks=@{}
foreach ($row in $assets.Rows) {
    $id=$assets.Get($row,'AssetId')
    if ($decisions.ContainsKey($id)) { Set-Context $assets $row $decisions[$id] (Get-SourceContext $assets $row) }
}
foreach ($row in $occurrences.Rows) {
    $id=$occurrences.Get($row,'AssetId')
    if (!$decisions.ContainsKey($id)) { continue }
    Set-Context $occurrences $row $decisions[$id] (Get-SourceContext $occurrences $row)
    $key=($occurrences.Get($row,'OriginalId')+"`0"+$occurrences.Get($row,'SourceTexture')+"`0"+$occurrences.Get($row,'Palette')+"`0"+$occurrences.Get($row,'ImagePath'))
    if ($candidateLinks.ContainsKey($key) -and $candidateLinks[$key] -ne $id) { throw 'Ambiguous candidate/canonical join.' }
    $candidateLinks[$key]=$id
}
$updatedCandidates=0
foreach ($row in $candidates.Rows) {
    $key=($candidates.Get($row,'OriginalId')+"`0"+$candidates.Get($row,'SourceTexture')+"`0"+$candidates.Get($row,'Palette')+"`0"+$candidates.Get($row,'ImagePath'))
    if ($candidateLinks.ContainsKey($key)) {
        Set-Context $candidates $row $decisions[$candidateLinks[$key]] (Get-SourceContext $candidates $row)
        $updatedCandidates++
    }
}
Assert-Time
[IO.Directory]::CreateDirectory($outputRoot) | Out-Null
foreach ($name in 'assets','occurrences','candidates') {
    $tables[$name].RebasePaths($inputRoot,$outputRoot)
    $tables[$name].Write("$outputRoot\$name.csv")
}
[IO.File]::Copy("$inputRoot\review.csv","$outputRoot\review.csv")
$changes | Export-Csv -LiteralPath "$outputRoot\context-changes.csv" -NoTypeInformation -Encoding UTF8
$remaining | Export-Csv -LiteralPath "$outputRoot\remaining-unclassified.csv" -NoTypeInformation -Encoding UTF8
$sourceEvidence | Export-Csv -LiteralPath "$EvidenceDirectory\source-context-evidence.csv" -NoTypeInformation -Encoding UTF8
$counts=@($changes | Group-Object After,Subcategory | ForEach-Object { [pscustomobject]@{ Category=$_.Group[0].After; Subcategory=$_.Group[0].Subcategory; CanonicalAssets=$_.Count } })
$counts | Export-Csv -LiteralPath "$outputRoot\category-moves.csv" -NoTypeInformation -Encoding UTF8
$groups=@($remaining | Group-Object Subcategory | Sort-Object Count -Descending | ForEach-Object { [pscustomobject]@{ Family=$_.Name; CanonicalAssets=$_.Count; Reason=$_.Group[0].Reason } })
$groups | Export-Csv -LiteralPath "$outputRoot\remaining-groups.csv" -NoTypeInformation -Encoding UTF8
foreach ($name in $inputHashes.Keys) {
    if ((Get-FileHash -LiteralPath "$inputRoot\$name.csv" -Algorithm SHA256).Hash -cne $inputHashes[$name]) { throw 'Input manifest changed during refinement.' }
}
foreach ($path in $sourceHashes.Keys) {
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $sourceHashes[$path]) { throw 'Raw source changed during context refinement.' }
}
if ((Get-FileHash -LiteralPath "$outputRoot\review.csv" -Algorithm SHA256).Hash -cne $inputHashes.review) { throw 'Review/blocker bytes changed.' }
[ordered]@{
    SchemaVersion=1; Status='Complete'; InputDirectory=$inputRoot; OutputDirectory=$outputRoot
    Assets=$assets.Rows.Count; Occurrences=$occurrences.Rows.Count; Candidates=$candidates.Rows.Count
    BeforeUnclassified=$unknown.Count; AfterUnclassified=$remaining.Count; ReclassifiedCanonicalAssets=$changes.Count
    ContextUpdatedCandidateRows=$updatedCandidates; Rules=$config.Rules.Count; EvidencedSources=$sourceEvidence.Count
    CategoryMoves=$counts; RemainingGroups=$groups; InputSHA256=$inputHashes
    SourceEvidencePath="$EvidenceDirectory\source-context-evidence.csv"
    PublicationPerformed=$false; NewCanonicalImages=0; GalleryGenerated=$false; ReviewCopiedByteForByte=$true
    LanguageAdmissionPaletteNativeMappingUnchanged=$true
    Limitations=$config.Limitations; CompletedUTC=[datetime]::UtcNow.ToString('o')
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$outputRoot\summary.json" -Encoding UTF8
Write-Host "Refined $($changes.Count) canonical contexts; $($remaining.Count) remain Unclassified. No images copied or published."
