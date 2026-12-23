[CmdletBinding()]
param(
    [string]$InputDirectory,
    [string]$OutputDirectory,
    [string]$EvidenceDirectory
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$InputDirectory){$InputDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\runtime-icon-audit-input')}
if(!$OutputDirectory){$OutputDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\manifests')}
if(!$EvidenceDirectory){$EvidenceDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixContextRefinement20261012.cs")
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing
$inputRoot=(Resolve-Path -LiteralPath $InputDirectory).Path
$outputRoot=(Resolve-Path -LiteralPath $OutputDirectory).Path
$summary=Get-Content -LiteralPath "$outputRoot\summary.json" -Raw | ConvertFrom-Json
$checks=[Collections.Generic.List[object]]::new()
function Assert-Check([bool]$Condition,[string]$Name,[string]$Detail='') {
    if (!$Condition) { throw "Context regression failed: $Name $Detail" }
    $checks.Add([pscustomobject]@{ Test=$Name; Passed=$true; Detail=$Detail })
}
$contextFields=@('Category','Subcategory','ClassificationEvidence','ClassificationConfidence','Tags')
$pathFields=@('Path','ThumbnailPath','CanonicalPath','ImagePath','SourcePath','PalettePath','DecodedSourcePath')
$allowedAdded=@('ContextRefinementRule','ContextRefinementReason','SourceContextCategory','SourceContextSubcategory','SourceContextEvidence','SourceContextConfidence')
$before=@{}; $after=@{}
foreach ($name in 'assets','occurrences','candidates') {
    $before[$name]=[DqixContextRefinement20261012+CsvTable]::Read("$inputRoot\$name.csv")
    $after[$name]=[DqixContextRefinement20261012+CsvTable]::Read("$outputRoot\$name.csv")
    $left=$before[$name]; $right=$after[$name]
    Assert-Check ($left.Rows.Count -eq $right.Rows.Count) "$name row count preserved" "$($left.Rows.Count)"
    foreach ($header in $left.Headers) { Assert-Check ($right.Columns.ContainsKey($header)) "$name retains $header" }
    foreach ($header in $right.Headers) {
        if (!$left.Columns.ContainsKey($header)) { Assert-Check ($header -in $allowedAdded) "$name added context-only field $header" }
    }
    $same=$true; $paths=$true
    for ($i=0; $i -lt $left.Rows.Count; $i++) {
        foreach ($column in $left.Headers) {
            if ($column -in $contextFields) { continue }
            $l=$left.Get($left.Rows[$i],$column); $r=$right.Get($right.Rows[$i],$column)
            if ($column -in $pathFields -and $l) {
                if ([IO.Path]::IsPathRooted($l)) { $lp=[IO.Path]::GetFullPath($l) } else { $lp=[IO.Path]::GetFullPath((Join-Path $inputRoot $l)) }
                if ([IO.Path]::IsPathRooted($r)) { $rp=[IO.Path]::GetFullPath($r) } else { $rp=[IO.Path]::GetFullPath((Join-Path $outputRoot $r)) }
                if ($lp -ine $rp) { throw "$name path target changed: row=$i field=$column" }
            }
            elseif ($l -cne $r) { throw "$name noncontext field changed: row=$i field=$column" }
        }
    }
    Assert-Check $same "$name provenance/language/admission/palette/native fields preserved"
    Assert-Check $paths "$name all path targets preserved"
}
$assetMap=@{}; $changed=@{}; $unclassifiedBefore=0; $unclassifiedAfter=0; $moved=0
for ($i=0; $i -lt $before.assets.Rows.Count; $i++) {
    $l=$before.assets.Rows[$i]; $r=$after.assets.Rows[$i]
    $id=$after.assets.Get($r,'AssetId')
    Assert-Check (!$assetMap.ContainsKey($id)) 'Unique canonical AssetId' $id
    $assetMap[$id]=$r
    $oldCategory=$before.assets.Get($l,'Category'); $newCategory=$after.assets.Get($r,'Category')
    if ($oldCategory -eq 'Unclassified') {
        $unclassifiedBefore++; $changed[$id]=$true
        if ($newCategory -ne 'Unclassified') { $moved++ }
        Assert-Check (![string]::IsNullOrWhiteSpace($after.assets.Get($r,'ClassificationEvidence'))) 'Every refined asset has evidence or reason' $id
        if ($newCategory -eq 'Unclassified') {
            Assert-Check (![string]::IsNullOrWhiteSpace($after.assets.Get($r,'ContextRefinementReason'))) 'Remaining unknown has explicit reason' $id
        }
    }
    else {
        foreach ($column in $contextFields) {
            Assert-Check ($before.assets.Get($l,$column) -ceq $after.assets.Get($r,$column)) 'Previously classified canonical context unchanged' "$id $column"
        }
    }
    if ($newCategory -eq 'Unclassified') { $unclassifiedAfter++ }
}
Assert-Check ($unclassifiedBefore -eq $summary.BeforeUnclassified -and $unclassifiedAfter -eq $summary.AfterUnclassified -and $moved -eq $summary.ReclassifiedCanonicalAssets) 'Machine counts independently agree' "$unclassifiedBefore -> $unclassifiedAfter; moved=$moved"
$join=@{}; $checkedOccurrences=0
foreach ($row in $after.occurrences.Rows) {
    $id=$after.occurrences.Get($row,'AssetId')
    Assert-Check ($assetMap.ContainsKey($id)) 'Occurrence canonical alias retained' $id
    if (!$changed.ContainsKey($id)) { continue }
    foreach ($column in @('Category','Subcategory','ClassificationEvidence','ClassificationConfidence','ContextRefinementRule','ContextRefinementReason')) {
        if ($after.occurrences.Get($row,$column) -cne $after.assets.Get($assetMap[$id],$column)) { throw "Incoherent asset/occurrence context: $id $column" }
    }
    $key=$after.occurrences.Get($row,'OriginalId')+"`0"+$after.occurrences.Get($row,'SourceTexture')+"`0"+$after.occurrences.Get($row,'Palette')+"`0"+$after.occurrences.Get($row,'ImagePath')
    $join[$key]=$id; $checkedOccurrences++
}
$checkedCandidates=0
foreach ($row in $after.candidates.Rows) {
    $key=$after.candidates.Get($row,'OriginalId')+"`0"+$after.candidates.Get($row,'SourceTexture')+"`0"+$after.candidates.Get($row,'Palette')+"`0"+$after.candidates.Get($row,'ImagePath')
    if (!$join.ContainsKey($key)) { continue }
    $id=$join[$key]
    foreach ($column in @('Category','Subcategory','ClassificationEvidence','ClassificationConfidence','ContextRefinementRule','ContextRefinementReason')) {
        if ($after.candidates.Get($row,$column) -cne $after.assets.Get($assetMap[$id],$column)) { throw "Incoherent canonical/candidate context: $id $column" }
    }
    $checkedCandidates++
}
Assert-Check ($checkedCandidates -eq $summary.ContextUpdatedCandidateRows) 'Refined candidate join coverage verified' "$checkedCandidates candidates; $checkedOccurrences occurrences"
Assert-Check ((Get-FileHash -LiteralPath "$inputRoot\review.csv" -Algorithm SHA256).Hash -ceq (Get-FileHash -LiteralPath "$outputRoot\review.csv" -Algorithm SHA256).Hash) 'Review CSV preserved byte-for-byte'
foreach ($entry in $summary.InputSHA256.PSObject.Properties) {
    Assert-Check ((Get-FileHash -LiteralPath "$inputRoot\$($entry.Name).csv" -Algorithm SHA256).Hash -ceq $entry.Value) 'Original input manifest SHA256 unchanged' $entry.Name
}
$files=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($row in $after.assets.Rows) {
    foreach ($column in 'Path','ThumbnailPath') {
        $path=$after.assets.Get($row,$column)
        $absolute=[IO.Path]::GetFullPath((Join-Path $outputRoot $path))
        if (!$files.Add($absolute)) { continue }
        if (!(Test-Path -LiteralPath $absolute -PathType Leaf)) { throw "Missing referenced image: $absolute" }
    }
}
Assert-Check ($files.Count -gt 0) 'Every rebased canonical PNG and thumbnail exists' "$($files.Count) unique existing paths"
Assert-Check (@(Get-ChildItem -LiteralPath $outputRoot -Recurse -File -Filter '*.png').Count -eq 0) 'No canonical PNG copies generated'
$evidence=Import-Csv -LiteralPath "$EvidenceDirectory\source-context-evidence.csv"
$hashCount=0; $animationCount=0; $castSources=0
foreach ($row in $evidence) {
    if ($row.SourceSHA256) {
        if ((Get-FileHash -LiteralPath $row.SourcePath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $row.SourceSHA256) { throw "Source evidence bytes changed: $($row.Source)" }
        $hashCount++
    }
    if ($row.Rule -eq 'numbered-directional-character-sprites') {
        $bytes=[IO.File]::ReadAllBytes($row.SourcePath); $sprite=[DqixGraphics]::ReadSprite($bytes)
        $names=[DqixContextRefinement20261012]::ReadSpriteAnimations($bytes,$bytes.Length-$sprite.TrailingBytes,$sprite.Frames.Count)
        Assert-Check (($names -join ';') -ceq $row.AnimationNames) 'Exact named animation table reproduced' $row.Source
        Assert-Check (@($names | Where-Object { $_ -match '^(?:stand|walk|sleep|talk)_(?:[lr]_)?(?:up|down|left|right)$' } | Select-Object -Unique).Count -ge 3) 'Directional source-family criterion verified' $row.Source
        $animationCount++
    }
    if ($row.Rule -eq 'exact-usa-area-cast') { Assert-Check (![string]::IsNullOrWhiteSpace($row.CastReferences)) 'Exact cast reference preserved' $row.Source; $castSources++ }
}
Assert-Check ($hashCount -gt 0 -and $animationCount -gt 0 -and $castSources -gt 0) 'Hash-bound source evidence reproduced' "$hashCount hashed sources; $animationCount animation-family sources; $castSources cast sources"
$archiveRows=Import-Csv -LiteralPath "$EvidenceDirectory\cast-archives.csv"
foreach ($row in $archiveRows) {
    Assert-Check ((Get-FileHash -LiteralPath $row.Path -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $row.SHA256) 'Raw USA cast archive SHA256 unchanged' $row.Source
    $cast=[DqixContextRefinement20261012]::ReadCast([IO.File]::ReadAllBytes($row.Path))
    Assert-Check ($cast.Count -eq [int]$row.NamedRecords) 'Strict cast extraction reproduced' $row.Source
}
$probe=[IO.File]::ReadAllBytes("$PSScriptRoot\UNPACKED\data\data\ani\n001a.spr")
$sprite=[DqixGraphics]::ReadSprite($probe)
$broken=[byte[]]::new($probe.Length-1); [Array]::Copy($probe,$broken,$broken.Length)
$rejected=$false
try { $null=[DqixContextRefinement20261012]::ReadSpriteAnimations($broken,$probe.Length-$sprite.TrailingBytes,$sprite.Frames.Count) } catch { $rejected=$true }
Assert-Check $rejected 'Truncated animation arrays rejected'
$bytes=[IO.File]::ReadAllBytes($archiveRows[0].Path)
$bytes[8]=$bytes[8] -bxor 1
$rejected=$false
try { $null=[DqixContextRefinement20261012]::ReadCast($bytes) } catch { $rejected=$true }
Assert-Check $rejected 'Malformed NARC size rejected'
$rules=Get-Content "$PSScriptRoot\..\data\dqix-context-refinement-20261012.json" -Raw|ConvertFrom-Json
$numbered=$rules.Rules | Where-Object Id -eq 'numbered-directional-character-sprites'
foreach ($source in 'data\ani\n001a_en.spr','data\ani\notn001a.spr','data\menu\n001a.spr','data\ani\n001a.spr > unknown') {
    Assert-Check ($source -notmatch $numbered.Pattern) 'Numbered source rule rejects unrelated family' $source
}
Assert-Check (!$summary.PublicationPerformed -and !$summary.GalleryGenerated -and $summary.NewCanonicalImages -eq 0) 'Private context-only scope preserved'
$checks | Export-Csv -LiteralPath "$outputRoot\regression-assertions.csv" -NoTypeInformation -Encoding UTF8
[ordered]@{
    Status='Passed'; Assertions=$checks.Count; BeforeUnclassified=$unclassifiedBefore; AfterUnclassified=$unclassifiedAfter
    Reclassified=$moved; CheckedOccurrences=$checkedOccurrences; CheckedCandidates=$checkedCandidates
    ResolvedImagePaths=$files.Count; HashBoundSources=$hashCount; CastArchives=$archiveRows.Count
    AnimationSources=$animationCount; CastSources=$castSources; PublicationPerformed=$false
    CompletedUTC=[datetime]::UtcNow.ToString('o')
} | ConvertTo-Json | Set-Content -LiteralPath "$outputRoot\regression-summary.json" -Encoding UTF8
Write-Host "Passed $($checks.Count) context/preservation/path/source regressions; $unclassifiedBefore -> $unclassifiedAfter Unclassified."
