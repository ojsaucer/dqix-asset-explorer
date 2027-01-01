<#
.SYNOPSIS
Tests library curation with synthetic PNGs only, without touching original exports.
.DESCRIPTION
Creates a fresh TEST_LIBRARY run directory (or -TestRoot) containing fixtures,
two independently built libraries, and assertions.csv. No tools are installed.
GalleryBenchmarkLibrary optionally builds a gallery-only benchmark from existing
CSV manifests, linking unchanged image folders. It never rebuilds the full library.
#>
[CmdletBinding()]
param(
    [string]$TestRoot,
    [switch]$MetadataBenchmark,
    [string]$GalleryBenchmarkLibrary
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$TestRoot){$TestRoot=Get-DqixTestRoot 'tl';$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureCatalog' -as [type])) {
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'))
}
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}; throw $failure }
$fixtures = Join-Path $run 'fixtures'
[IO.Directory]::CreateDirectory($fixtures) | Out-Null
$results = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition) {
    if (-not $condition) { throw "FAIL: $name (artifacts: $run)" }
    $results.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function Make-Png([string]$name, [int]$width, [int]$height, [Drawing.Color]$color, [bool]$rgb = $false) {
    $format = if ($rgb) { [Drawing.Imaging.PixelFormat]::Format24bppRgb } else { [Drawing.Imaging.PixelFormat]::Format32bppArgb }
    $bitmap = New-Object Drawing.Bitmap($width,$height,$format)
    try {
        for ($y = 0; $y -lt $height; $y++) { for ($x = 0; $x -lt $width; $x++) { $bitmap.SetPixel($x,$y,$color) } }
        $bitmap.Save((Join-Path $fixtures $name), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
}
Make-Png 'rgba.png' 2 2 ([Drawing.Color]::FromArgb(255,30,60,90))
Make-Png 'rgb.png' 2 2 ([Drawing.Color]::FromArgb(255,30,60,90)) $true
Make-Png 'recolor.png' 2 2 ([Drawing.Color]::FromArgb(255,90,60,30))
Make-Png 'alpha.png' 2 2 ([Drawing.Color]::FromArgb(128,30,60,90))
Make-Png 'dimensions.png' 1 4 ([Drawing.Color]::FromArgb(255,30,60,90))
Make-Png 'development.png' 3 2 ([Drawing.Color]::Red)
Make-Png 'unknown.png' 2 2 ([Drawing.Color]::Green)
Make-Png 'french.png' 2 2 ([Drawing.Color]::Yellow)
Make-Png 'neutral.png' 2 2 ([Drawing.Color]::Blue)
Make-Png 'hidden1.png' 1 1 ([Drawing.Color]::FromArgb(0,10,20,30))
Make-Png 'hidden2.png' 1 1 ([Drawing.Color]::FromArgb(0,11,20,30))
$rows = New-Object 'System.Collections.Generic.List[object]'
function Candidate([string]$image, [string]$source, [string]$path, [string]$name, [string]$category, [string]$language, [string]$id, [string]$palette = 'verified') {
    $rows.Add([pscustomobject]@{
        ImagePath = 'fixtures\' + $image; Source = $source; SourcePath = $path
        SourceTexture = $name; Palette = $palette; Evidence = 'synthetic-explicit-reference'
        Kind = 'source-layout'; Category = $category; Language = $language; OriginalId = $id
        Layout = 'native source sheet'; PaletteSource = 'original_palette'; PalettePath = 'data\palette.palt'
        Bindings = 'data\model.nsbmd:material=' + $id + ';data\animation.nsbtp:frame=2'
        ClassificationEvidence = 'synthetic source folder context'
        ClassificationConfidence = 'folder-context-only'
        StableSourceKey = 'synthetic:' + $source + ':' + $id
        SourceRelativePath = $path.Replace('\','/')
        SourceSHA256 = '0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef'
        ArchiveChain = '[{"archive":"data/fixture.gp2","member":"' + $name.Replace('"','\"') + '"}]'
        ReplacementMetadata = '{"format":"synthetic","runtimeBindingProven":false}'
        Subcategory = 'synthetic source slot'
        LanguageEvidence = '{"basis":"explicit synthetic fixture"}'
        ReplacementReadiness = 'reported synthetic template (not verified)'
    })
}
Candidate 'rgb.png' 'Z_EXPORT' 'data\enemy\original.tex' 'alias-monster' 'Monsters' 'Neutral' 'a000001'
$rows[0].Subcategory = 'alias-only monster slot'
$rows[0].ReplacementReadiness = '{"state":"alias-only","proven":false}'
Candidate 'rgba.png' 'A_EXPORT' 'data\menu\original.tex' 'original-name' 'UI' 'English' 'a000001'
Candidate 'rgba.png' '00_DEV' 'data\menu\.svn\text-base\original.tex.svn-base' 'dev-alias' 'UI' 'English' 'dev0001'
Candidate 'recolor.png' 'A_EXPORT' 'data\pack_lv5\chara_pc.gp2 > p_b007.nsbmd' 'verified-recolor' 'Items_Equipment' 'Neutral' 'a000002' 'actual-second-palette'
$rows[$rows.Count - 1].ClassificationEvidence = 'synthetic documented worn-part prefix'
$rows[$rows.Count - 1].ClassificationConfidence = 'source-prefix-convention'
Candidate 'alpha.png' 'A_EXPORT' 'data\effect\original.tex' 'alpha-variant' '' 'Neutral' 'a000003'
Candidate 'dimensions.png' 'A_EXPORT' 'data\tmap\original.tex' 'dimension-variant' '' 'Neutral' 'TEXTURE_EXPORT:a000004'
Candidate 'development.png' 'A_EXPORT' 'data\.svn\text-base\unique.tex.svn-base' 'unique-dev' '' 'English' 'a000005'
Candidate 'unknown.png' 'A_EXPORT' 'data\menu\text.tex' 'unknown-text' 'UI' 'Unknown' 'a000006'
Candidate 'french.png' 'A_EXPORT' 'data\menu\fr\text.tex' 'french-text' 'UI' 'fr' 'a000007'
$danger = '</script><img src=x onerror=alert(1)> & " ../CON:' + [char]0xe9 + '?'
Candidate 'neutral.png' 'A & </script>' 'data\ani\generic.tex' $danger '' 'Neutral' 'opaque<&"'
Candidate 'hidden1.png' 'A_EXPORT' 'data\ani\a.tex' 'transparent-RGB-1' '' 'Neutral' 'a000008'
Candidate 'hidden2.png' 'A_EXPORT' 'data\ani\b.tex' 'transparent-RGB-2' '' 'Neutral' 'a000009'
$manifest = Join-Path $run 'candidates.csv'
$rows | Export-Csv -LiteralPath $manifest -NoTypeInformation -Encoding UTF8
$reviewPath = Join-Path $run 'input-review.csv'
@([pscustomobject]@{ Source = 'collector'; SourcePath = 'data\uncertain.tex'; OriginalId = 'review1'; Reason = 'ambiguous-palette'; ExtraEvidence = 'keep-this-field'; Bindings = 'data\uncertain.nsbmd:material=review'
    StableSourceKey = 'synthetic:collector:review1'; SourceRelativePath = 'data/uncertain.tex'
    SourceSHA256 = 'review-hash-verbatim'; ArchiveChain = '["fixture.gp2","uncertain.tex"]'
    ReplacementMetadata = '{"supported":false}'; Subcategory = 'uncertain slot'
    LanguageEvidence = 'unknown'; ReplacementReadiness = 'blocked by ambiguity' }) |
    Export-Csv -LiteralPath $reviewPath -NoTypeInformation -Encoding UTF8
$first = Join-Path $run 'library'
$second = Join-Path $run 'library_reversed'
$builder = Join-Path $PSScriptRoot '..\Build-DqixTextureLibrary.ps1'
& $builder -CandidatePath $manifest -ReviewPath $reviewPath -OutputDirectory $first | Out-Null
$workspaceRelativeRoot = Join-Path $run 'workspace-relative-path'
$workspaceRelativeCandidates = Join-Path $workspaceRelativeRoot 'TEXTURE_METADATA\candidates.csv'
$workspaceRelativeImage = Join-Path $workspaceRelativeRoot 'TEXTURE_CANDIDATES\images\source.png'
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($workspaceRelativeCandidates)) | Out-Null
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($workspaceRelativeImage)) | Out-Null
Copy-Item -LiteralPath (Join-Path $fixtures 'rgba.png') -Destination $workspaceRelativeImage
$workspaceRelativeRow = $rows[1].PSObject.Copy()
$workspaceRelativeRow.ImagePath = 'TEXTURE_CANDIDATES\images\source.png'
$workspaceRelativeRow | Export-Csv -LiteralPath $workspaceRelativeCandidates -NoTypeInformation -Encoding UTF8
$workspaceRelativeOutput = Join-Path $run 'workspace-relative-library'
& $builder -CandidatePath $workspaceRelativeCandidates -OutputDirectory $workspaceRelativeOutput | Out-Null
$workspaceRelativeSummary = Get-Content -LiteralPath (Join-Path $workspaceRelativeOutput 'summary.json') -Raw | ConvertFrom-Json
Assert 'workspace-relative candidate image paths resolve from the workspace root when absent beside the manifest' ($workspaceRelativeSummary.InvalidImages -eq 0 -and $workspaceRelativeSummary.CanonicalAssets -eq 1 -and $workspaceRelativeSummary.VerifiedCopies -eq 1)
$assets = @(Import-Csv -LiteralPath (Join-Path $first 'assets.csv'))
$occurrences = @(Import-Csv -LiteralPath (Join-Path $first 'occurrences.csv'))
$review = @(Import-Csv -LiteralPath (Join-Path $first 'review.csv'))
$summary = Get-Content -LiteralPath (Join-Path $first 'summary.json') -Raw | ConvertFrom-Json
Assert 'different PNG encodings have different file hashes' ((Get-FileHash -LiteralPath (Join-Path $fixtures 'rgba.png')).Hash -ne (Get-FileHash -LiteralPath (Join-Path $fixtures 'rgb.png')).Hash)
Assert 'different PNG encodings have equal decoded pixels' ([DqixTextureCatalog]::Equal([DqixTextureCatalog]::Read((Join-Path $fixtures 'rgb.png')), [DqixTextureCatalog]::Read((Join-Path $fixtures 'rgba.png'))))
Assert 'unique color alpha dimensions and hidden RGB retained' ($assets.Count -eq 7)
Assert 'all runtime and development duplicate occurrences preserved' ($occurrences.Count -eq 9)
$original = @($assets | Where-Object { $_.SourceTexture -ceq 'original-name' })
Assert 'canonical prefers runtime and English ahead of sources' ($original.Count -eq 1 -and $original[0].Source -ceq 'A_EXPORT')
Assert 'cross-category aliases tagged without copies' ($original[0].Tags -ceq 'UI;Monsters' -and [int]$original[0].OccurrenceCount -eq 3)
Assert 'original IDs have distinct source namespaces' (@($occurrences | Where-Object { $_.OriginalId -ceq 'a000001' }).Count -eq 2 -and @($occurrences | Where-Object { $_.NamespaceId -ceq 'Z_EXPORT:a000001' }).Count -eq 1)
Assert 'already namespaced IDs are not double prefixed' (@($assets | Where-Object { $_.OriginalId -ceq 'TEXTURE_EXPORT:a000004' -and $_.NamespaceId -ceq 'TEXTURE_EXPORT:a000004' }).Count -eq 1 -and @($occurrences | Where-Object { $_.OriginalId -ceq 'TEXTURE_EXPORT:a000004' -and $_.NamespaceId -ceq 'TEXTURE_EXPORT:a000004' }).Count -eq 1)
Assert 'canonical bindings retained' ($original[0].Bindings -ceq 'data\model.nsbmd:material=a000001;data\animation.nsbtp:frame=2')
Assert 'all occurrence bindings retained' (@($occurrences | Where-Object { -not $_.Bindings }).Count -eq 0 -and @($occurrences | Where-Object { $_.Source -ceq '00_DEV' -and $_.Bindings -like '*material=dev0001*' }).Count -eq 1)
Assert 'excluded and imported review bindings retained' (@($review | Where-Object { $_.Reason -ceq 'language-unknown-review' -and $_.Bindings -like '*material=a000006*' }).Count -eq 1 -and @($review | Where-Object { $_.Reason -ceq 'collector-review' -and $_.Bindings -ceq 'data\uncertain.nsbmd:material=review' }).Count -eq 1)
Assert 'real recolor palette association retained' (@($assets | Where-Object { $_.Palette -ceq 'actual-second-palette' }).Count -eq 1)
Assert 'English and neutral accepted while unknown and nonenglish reviewed' ($summary.LanguageExcluded -eq 2 -and @($review | Where-Object { $_.Reason -ceq 'language-unknown-review' }).Count -eq 1 -and @($review | Where-Object { $_.Reason -ceq 'non-English-excluded' }).Count -eq 1)
Assert 'development unique excluded and alias preserved' ($summary.DevelopmentOnlyExcluded -eq 1 -and $summary.DevelopmentAliases -eq 1)
Assert 'collector review preserves arbitrary fields' (@($review | Where-Object { $_.OriginalReview -like '*keep-this-field*' }).Count -eq 1)
Assert 'folder inference is conservative' (@($assets | Where-Object { $_.SourceTexture -ceq $danger -and $_.Category -ceq 'Unclassified' }).Count -eq 1 -and @($assets | Where-Object { $_.Category -ceq 'Items_Equipment' }).Count -eq 1)
Assert 'explicit equipment category counted with prefix-level justification only' ($summary.Categories.Items_Equipment -eq 1 -and @($assets | Where-Object { $_.Category -ceq 'Items_Equipment' -and $_.ClassificationConfidence -ceq 'source-prefix-convention' }).Count -eq 1)
$readme = Get-Content -LiteralPath (Join-Path $first 'README.md') -Encoding UTF8 -Raw
Assert 'README distinguishes slot context from individual identity and runtime binding' ($readme.Contains('source-context slot only') -and $readme.Contains('do not map an individual item number or name') -and $readme.Contains('prove a runtime substitution'))
Assert 'specific environment/effect inference' (@($assets | Where-Object { $_.Category -ceq 'Environments' }).Count -eq 1 -and @($assets | Where-Object { $_.Category -ceq 'Effects' }).Count -eq 1)
$html = Get-Content -LiteralPath (Join-Path $first 'gallery.html') -Encoding UTF8 -Raw
Assert 'dangerous metadata escaped in embedded JSON' (-not $html.Contains($danger) -and $html.Contains('\u003c/script\u003e'))
Assert 'gallery uses embedded data lazy images and safe text rendering' ($html.Contains('application/json') -and $html.Contains("image.loading='lazy'") -and $html.Contains('textContent=text') -and -not $html.Contains('fetch(') -and -not $html.Contains('innerHTML'))
Assert 'gallery bounds cards to 100 with pagination and full match counts' ($html.Contains('pageSize=100') -and $html.Contains('matches.slice(start,end)') -and $html.Contains('${matches.length} / ${data.Assets.length}') -and $html.Contains('id="previous"') -and $html.Contains('id="next"'))
Assert 'gallery occurrence details are populated only when expanded' ($html.Contains("details.addEventListener('toggle'") -and $html.Contains('if(details.open&&!details.dataset.loaded)'))
$embedded = [regex]::Match($html, '(?s)<script id="catalog" type="application/json">(.*?)</script>').Groups[1].Value | ConvertFrom-Json
Assert 'escaped catalog round trips original names' (@($embedded.Assets | Where-Object { $_.SourceTexture -ceq $danger }).Count -eq 1)
$shardText = Get-Content -LiteralPath (Join-Path $first 'details\assets-0000.js') -Raw -Encoding UTF8
$details = [regex]::Match($shardText, '(?s)^window\.dqixDetails\(\d+,(.*)\);$').Groups[1].Value | ConvertFrom-Json
$originalDetail = $details.PSObject.Properties[$original[0].AssetId].Value
$detailOccurrences = @($details.PSObject.Properties | ForEach-Object { $_.Value.Occurrences })
Assert 'gallery details shards preserve all bindings' (@($detailOccurrences | Where-Object { -not $_.Bindings }).Count -eq 0 -and $originalDetail.Asset.Bindings -ceq $original[0].Bindings)
Assert 'classification context retained in canonical and occurrences' ($original[0].ClassificationEvidence -ceq 'synthetic source folder context' -and $original[0].ClassificationConfidence -ceq 'folder-context-only' -and @($occurrences | Where-Object { $_.ClassificationConfidence -ceq 'folder-context-only' }).Count -eq 8)
Assert 'classification context retained in review and gallery details' (@($review | Where-Object { $_.Reason -ceq 'language-unknown-review' -and $_.ClassificationConfidence -ceq 'folder-context-only' }).Count -eq 1 -and @($detailOccurrences | Where-Object { $_.ClassificationEvidence -ceq 'synthetic source folder context' }).Count -eq 8)
Assert 'schema2 completion claims remain explicitly unproven' ($summary.SchemaVersion -eq 2 -and -not $summary.Complete -and -not $summary.ArtifactValidated -and -not $summary.CoverageAudited -and -not $summary.FullyExported)
Assert 'startup index does not contain full occurrences or provenance' ($embedded.PSObject.Properties.Name -notcontains 'Occurrences' -and $embedded.Assets[0].PSObject.Properties.Name -notcontains 'Bindings' -and $embedded.Assets[0].PSObject.Properties.Name -notcontains 'ReplacementMetadata')
$compactOriginal = @($embedded.Assets | Where-Object { $_.AssetId -ceq $original[0].AssetId })[0]
$compactKeywords = @($compactOriginal.Keywords | ForEach-Object { $embedded.Keywords[$_] })
Assert 'compact search preserves every alias source ID and name' (@($compactOriginal.Sources).Count -eq 3 -and $compactKeywords -ccontains 'alias-monster' -and $compactKeywords -ccontains 'dev-alias' -and $compactKeywords -ccontains 'z_export:a000001')
Assert 'compact index interns shared search keywords rather than repeating provenance' ($embedded.Keywords.Count -gt 0 -and $compactOriginal.Keywords[0] -is [int])
Assert 'native mapping JSON is not duplicated into startup search terms' ($embedded.Keywords -cnotcontains $rows[1].ReplacementMetadata.ToLowerInvariant())
Assert 'language evidence JSON remains outside startup search terms' ($embedded.Keywords -cnotcontains $rows[1].LanguageEvidence.ToLowerInvariant())
Assert 'compact reported filters preserve alias-only subcategory and JSON readiness' (@($compactOriginal.Subcategories) -ccontains 'alias-only monster slot' -and @($compactOriginal.Readiness) -ccontains '{"state":"alias-only","proven":false}')
$contextOccurrence=$occurrences[0].PSObject.Copy()
foreach($field in @{SourceContextCategory='UI';SourceContextSubcategory='Alias-specific UI use';SourceContextEvidence='synthetic source context proof';SourceContextConfidence='Synthetic';ContextRefinementRule='synthetic-rule';ContextRefinementReason='Keep conflicting primary classification explicit'}.GetEnumerator()){
    $contextOccurrence|Add-Member -NotePropertyName $field.Key -NotePropertyValue $field.Value -Force
}
$contextAsset=($assets|Where-Object AssetId -eq $contextOccurrence.AssetId|Select-Object -First 1).PSObject.Copy()
$contextAsset.Tags='Unclassified';$contextAsset.Category='Unclassified'
$contextBundle=[DqixTextureCatalog]::Gallery([System.Management.Automation.PSObject[]]@($contextAsset),[System.Management.Automation.PSObject[]]@($contextOccurrence),[System.Management.Automation.PSObject[]]@())
$contextCard=$contextBundle.Index['Assets'][0]
Assert 'Evidenced source-context category supplements filters without forcing canonical category' (($contextCard['Tags'] -split ';') -contains 'UI' -and ($contextCard['Tags'] -split ';') -contains 'Unclassified' -and $contextAsset.Category -eq 'Unclassified')
Assert 'Source-context subcategory and evidence remain searchable across conflicts' ($contextCard['Subcategories'] -contains 'Alias-specific UI use' -and $contextBundle.Index['Keywords'] -contains 'synthetic source context proof')
$contextPrepared=[DqixTextureCatalog]::Prepare([System.Management.Automation.PSObject[]]@($contextOccurrence))
Assert 'All refinement provenance fields survive catalog preparation' ($contextPrepared[0].Provenance()['ContextRefinementRule'] -eq 'synthetic-rule' -and $contextPrepared[0].Provenance()['SourceContextCategory'] -eq 'UI')
Assert 'review linkage is exact and not assumed approval' (@($embedded.Assets | Where-Object { $_.ReviewReasons -ccontains 'classification-unresolved' }).Count -eq 3 -and $html.Contains('No linked review row (not approval)'))
Assert 'static local shards use scripts not local fetch or network' ($html.Contains('document.head.append(script)') -and $html.Contains('loadShard(asset.Shard)') -and -not $html.Contains('fetch(') -and -not $html.Contains('https://') -and -not $html.Contains('http://'))
Assert 'reports expose complete CSV JSON and on-demand review shards' ((Test-Path -LiteralPath (Join-Path $first 'reports.html')) -and (Test-Path -LiteralPath (Join-Path $first 'review.json')) -and (Test-Path -LiteralPath (Join-Path $first 'details\review-0000.js')))
$reviewText = Get-Content -LiteralPath (Join-Path $first 'details\review-0000.js') -Raw -Encoding UTF8
$reviewShard = ConvertFrom-Json -InputObject ([regex]::Match($reviewText, '(?s)^window\.dqixReview\(\d+,(.*)\);$').Groups[1].Value)
Assert 'review shards include all excluded and imported rows' ($reviewShard.Count -eq $review.Count -and @($reviewShard | Where-Object { $_.OriginalReview -like '*keep-this-field*' }).Count -eq 1)
$metadataColumns = @('StableSourceKey','SourceRelativePath','SourceSHA256','ArchiveChain','ReplacementMetadata','Subcategory','LanguageEvidence','ReplacementReadiness')
foreach ($column in $metadataColumns) {
    Assert ('portable metadata canonical and shard ' + $column) ($original[0].$column -ceq $rows[1].$column -and $originalDetail.Asset.$column -ceq $rows[1].$column)
    Assert ('portable metadata occurrence aliases ' + $column) (@($occurrences | Where-Object { $_.NamespaceId -ceq 'Z_EXPORT:a000001' })[0].$column -ceq $rows[0].$column)
    Assert ('portable metadata excluded review ' + $column) (@($review | Where-Object { $_.Reason -ceq 'language-unknown-review' })[0].$column -ceq $rows[7].$column)
    Assert ('portable metadata collector review ' + $column) (@($review | Where-Object { $_.Reason -ceq 'collector-review' })[0].$column -ceq $reviewShard[0].$column)
}
Assert 'detail scripts escape adversarial metadata safely' (-not $shardText.Contains('</script>') -and $shardText.Contains('\u003c/script\u003e'))
Assert 'full-resolution counts equal verified canonical copies' ($summary.FullResolutionPngs -eq $assets.Count -and $summary.VerifiedCopies -eq $assets.Count -and $summary.CopyFailures -eq 0 -and @(Get-ChildItem -LiteralPath (Join-Path $first 'textures') -Recurse -File -Filter '*.png').Count -eq $assets.Count)
Assert 'canonical exact pixel identities are unique' (@($assets.PixelHash | Sort-Object -Unique).Count -eq $assets.Count)
foreach ($asset in $assets) {
    Assert ('ASCII safe filename ' + $asset.AssetId) ($asset.AssetId -cmatch '^[A-Za-z0-9_-]+$')
    $canonical = Join-Path $first $asset.Path.Replace('/','\')
    Assert ('original pixels and bytes preserved ' + $asset.AssetId) ((Get-FileHash -LiteralPath $canonical).Hash -eq (Get-FileHash -LiteralPath (Join-Path $run $asset.ImagePath)).Hash)
    Assert ('separate thumbnail ' + $asset.AssetId) (Test-Path -LiteralPath (Join-Path $first $asset.ThumbnailPath.Replace('/','\')))
}
$before = (Get-FileHash -LiteralPath (Join-Path $first 'assets.csv')).Hash
$rejected = $false
try { & $builder -CandidatePath $manifest -OutputDirectory $first | Out-Null } catch { $rejected = $true }
Assert 'existing output overwrite refused' ($rejected -and $before -eq (Get-FileHash -LiteralPath (Join-Path $first 'assets.csv')).Hash)
$reversed = @($rows.ToArray())
[array]::Reverse($reversed)
$reversed | Export-Csv -LiteralPath $manifest -NoTypeInformation -Encoding UTF8
& $builder -CandidatePath $manifest -ReviewPath $reviewPath -OutputDirectory $second | Out-Null
foreach ($name in @('assets.csv','assets.json','occurrences.csv','occurrences.json','review.csv','review.json','summary.json','gallery.html','reports.html','details\manifest.json','details\assets-0000.js','details\review-0000.js')) {
    Assert ('deterministic reverse-input rerun ' + $name) ((Get-FileHash -LiteralPath (Join-Path $first $name)).Hash -eq (Get-FileHash -LiteralPath (Join-Path $second $name)).Hash)
}
$relocated = Join-Path $run 'relocated_root'
[IO.Directory]::CreateDirectory($relocated) | Out-Null
Copy-Item -LiteralPath $fixtures -Destination $relocated -Recurse
Copy-Item -LiteralPath $manifest,$reviewPath -Destination $relocated
$relocatedLibrary = Join-Path $relocated 'library'
& $builder -CandidatePath (Join-Path $relocated 'candidates.csv') -ReviewPath (Join-Path $relocated 'input-review.csv') -OutputDirectory $relocatedLibrary | Out-Null
foreach ($name in @('assets.csv','occurrences.csv','review.csv','gallery.html','details\assets-0000.js')) {
    Assert ('root relocation preserves portable manifests ' + $name) ((Get-FileHash -LiteralPath (Join-Path $first $name)).Hash -eq (Get-FileHash -LiteralPath (Join-Path $relocatedLibrary $name)).Hash)
}
$emptyManifest = Join-Path $run 'empty.csv'
[IO.File]::WriteAllText($emptyManifest, ((@('ImagePath','Source','SourcePath','SourceTexture','Palette','Evidence','Kind','Category','Language','OriginalId') -join ',') + "`r`n"))
$empty = Join-Path $run 'library_empty'
& $builder -CandidatePath $emptyManifest -OutputDirectory $empty | Out-Null
Assert 'empty catalog writes valid JSON arrays' ((Get-Content -LiteralPath (Join-Path $empty 'assets.json') -Raw) -match '^\[\s*\]$' -and (Get-Content -LiteralPath (Join-Path $empty 'occurrences.json') -Raw) -match '^\[\s*\]$')
$emptyAssets = Import-Csv -LiteralPath (Join-Path $empty 'assets.csv')
$emptyHeader = Get-Content -LiteralPath (Join-Path $empty 'assets.csv') -First 1
Assert 'empty schema retains all optional metadata columns' (@($metadataColumns | Where-Object { -not $emptyHeader.Contains('"' + $_ + '"') }).Count -eq 0)
$legacyManifest = Join-Path $run 'legacy_columns.csv'
$reversed | Where-Object { $_.SourceTexture -ceq 'original-name' } |
    Select-Object ImagePath,Source,SourcePath,SourceTexture,Palette,Evidence,Kind,Category,Language,OriginalId |
    Export-Csv -LiteralPath $legacyManifest -NoTypeInformation -Encoding UTF8
$legacyLibrary = Join-Path $run 'library_legacy_columns'
& $builder -CandidatePath $legacyManifest -OutputDirectory $legacyLibrary | Out-Null
$legacyAssets = @(Import-Csv -LiteralPath (Join-Path $legacyLibrary 'assets.csv'))
$legacyOccurrences = @(Import-Csv -LiteralPath (Join-Path $legacyLibrary 'occurrences.csv'))
$legacyHtml = Get-Content -LiteralPath (Join-Path $legacyLibrary 'gallery.html') -Raw -Encoding UTF8
$legacyIndex = [regex]::Match($legacyHtml, '(?s)<script id="catalog" type="application/json">(.*?)</script>').Groups[1].Value | ConvertFrom-Json
Assert 'legacy ten-column candidates remain admitted with blank portable metadata' ($legacyAssets.Count -eq 1 -and @($metadataColumns | Where-Object { $legacyAssets[0].$_ -cne '' -or $legacyOccurrences[0].$_ -cne '' }).Count -eq 0)
Assert 'legacy metadata never acquires guessed subcategory or readiness' (@($legacyIndex.Assets[0].Subcategories).Count -eq 0 -and @($legacyIndex.Assets[0].Readiness).Count -eq 0 -and $legacyIndex.Sources[0] -ceq 'A_EXPORT')
Assert 'legacy metadata still writes local provenance as array occurrences' ((Get-Content -LiteralPath (Join-Path $legacyLibrary 'details\assets-0000.js') -Raw).Contains('"Occurrences":['))
$failureManifest = Join-Path $run 'copy_failure.csv'
$rows[1] | Export-Csv -LiteralPath $failureManifest -NoTypeInformation -Encoding UTF8
$failureLibrary = Join-Path $run 'library_copy_failure'
function Copy-Item {
    [CmdletBinding()]
    param([string]$LiteralPath,[string]$Destination)
    [IO.File]::WriteAllText($Destination, 'deliberately corrupted synthetic copy')
}
try { & $builder -CandidatePath $failureManifest -OutputDirectory $failureLibrary | Out-Null }
finally { Remove-Item -LiteralPath Function:\Copy-Item }
$failureSummary = Get-Content -LiteralPath (Join-Path $failureLibrary 'summary.json') -Raw | ConvertFrom-Json
$failureReviews = @(Import-Csv -LiteralPath (Join-Path $failureLibrary 'review.csv'))
Assert 'corrupt copied PNG is reviewed not admitted' ($failureSummary.CopyFailures -eq 1 -and $failureSummary.CanonicalAssets -eq 0 -and $failureSummary.Occurrences -eq 0 -and $failureSummary.VerifiedCopies -eq 0 -and @($failureReviews | Where-Object { $_.Reason -ceq 'copy-integrity-failed' }).Count -eq 1)
Assert 'corrupt copied PNG is removed' (@(Get-ChildItem -LiteralPath (Join-Path $failureLibrary 'textures') -Recurse -File).Count -eq 0)
Assert 'singleton review shard remains a JSON array' ((Get-Content -LiteralPath (Join-Path $failureLibrary 'details\review-0000.js') -Raw).StartsWith('window.dqixReview(0,['))
$wrongPixelLibrary = Join-Path $run 'library_wrong_pixels'
function Copy-Item {
    [CmdletBinding()]
    param([string]$LiteralPath,[string]$Destination)
    [IO.File]::Copy((Join-Path $fixtures 'alpha.png'), $Destination)
}
try { & $builder -CandidatePath $failureManifest -OutputDirectory $wrongPixelLibrary | Out-Null }
finally { Remove-Item -LiteralPath Function:\Copy-Item }
$wrongSummary = Get-Content -LiteralPath (Join-Path $wrongPixelLibrary 'summary.json') -Raw | ConvertFrom-Json
$wrongReviews = @(Import-Csv -LiteralPath (Join-Path $wrongPixelLibrary 'review.csv'))
Assert 'readable PNG with different pixels fails candidate equality' ($wrongSummary.CopyFailures -eq 1 -and $wrongSummary.CanonicalAssets -eq 0 -and @($wrongReviews | Where-Object { $_.Reason -ceq 'copy-integrity-failed' -and $_.Detail -like '*pixels do not equal*' }).Count -eq 1 -and @(Get-ChildItem -LiteralPath (Join-Path $wrongPixelLibrary 'textures') -Recurse -File).Count -eq 0)
$rows.Clear()
for ($i = 0; $i -lt 105; $i++) {
    $name = 'page_' + $i + '.png'
    Make-Png $name 1 1 ([Drawing.Color]::FromArgb(255,$i,17,23))
    Candidate $name 'PAGE_EXPORT' ('data\menu\page_' + $i + '.tex') ('page_' + $i) 'UI' 'Neutral' ('PAGE_EXPORT:' + $i)
}
$pageManifest = Join-Path $run 'pagination.csv'
$rows | Export-Csv -LiteralPath $pageManifest -NoTypeInformation -Encoding UTF8
$pageLibrary = Join-Path $run 'library_pagination'
& $builder -CandidatePath $pageManifest -OutputDirectory $pageLibrary | Out-Null
$pageHtml = Get-Content -LiteralPath (Join-Path $pageLibrary 'gallery.html') -Encoding UTF8 -Raw
$pageData = [regex]::Match($pageHtml, '(?s)<script id="catalog" type="application/json">(.*?)</script>').Groups[1].Value | ConvertFrom-Json
Assert 'pagination fixture preserves all 105 compact catalog assets' (@($pageData.Assets).Count -eq 105 -and $pageData.PSObject.Properties.Name -notcontains 'Occurrences')
Assert 'pagination partitions provenance into deterministic bounded shards' ((Test-Path -LiteralPath (Join-Path $pageLibrary 'details\assets-0000.js')) -and (Test-Path -LiteralPath (Join-Path $pageLibrary 'details\assets-0001.js')) -and @(Get-ChildItem -LiteralPath (Join-Path $pageLibrary 'details') -Filter 'assets-*.js').Count -eq 2)
$privateGallery = Join-Path $run 'private-gallery'
$sourceManifestHash = (Get-FileHash -LiteralPath (Join-Path $first 'occurrences.csv')).Hash
& "$PSScriptRoot\New-DqixPrivateGallery.ps1" -LibraryDirectory $first -OutputDirectory $privateGallery | Out-Null
$privateHtml = Get-Content -LiteralPath (Join-Path $privateGallery 'gallery.html') -Raw -Encoding UTF8
$privateIndex = [regex]::Match($privateHtml, '(?s)<script id="catalog" type="application/json">(.*?)</script>').Groups[1].Value | ConvertFrom-Json
$privateReport = Get-Content -LiteralPath (Join-Path $privateGallery 'private-gallery.json') -Raw | ConvertFrom-Json
Assert 'gallery-only regeneration preserves all canonical and source records' ($privateReport.CanonicalAssets -eq 7 -and $privateReport.SourceOccurrences -eq 9 -and @($privateIndex.Assets).Count -eq 7)
Assert 'gallery-only regeneration references original full-resolution PNGs and thumbnails' (@($privateIndex.Assets | Where-Object { !$_.Path.StartsWith('../library/textures/') -or !$_.ThumbnailPath.StartsWith('../library/thumbnails/') }).Count -eq 0)
Assert 'gallery-only regeneration uses original full native provenance shards' ($privateHtml.Contains('../library/details/assets-') -and !$privateReport.ProvenanceRewritten -and $sourceManifestHash -ceq (Get-FileHash -LiteralPath (Join-Path $first 'occurrences.csv')).Hash)
Assert 'gallery-only regeneration neither rebuilds images nor publishes' (!$privateReport.ImagesRebuilt -and !$privateReport.PublicationPerformed -and !$privateReport.PublicPublicationAuthorized)
$privateReports = Get-Content -LiteralPath (Join-Path $privateGallery 'reports.html') -Raw -Encoding UTF8
Assert 'private reports preserve relative manifest and review-shard links' ($privateReports.Contains('href="../library/assets.csv"') -and $privateReports.Contains('../library/details/review-') -and $privateReports.Contains('href="gallery.html"'))
$refused = $false
try { & "$PSScriptRoot\New-DqixPrivateGallery.ps1" -LibraryDirectory $first -OutputDirectory $privateGallery | Out-Null }
catch { $refused = $_.Exception.Message -like '*fresh directory*' }
Assert 'gallery-only regeneration refuses overwriting an existing output' $refused
$refused = $false
try { & "$PSScriptRoot\New-DqixPrivateGallery.ps1" -LibraryDirectory $first -OutputDirectory (Join-Path $first 'nested-gallery') | Out-Null }
catch { $refused = $_.Exception.Message -like '*inside the original library*' }
Assert 'gallery-only regeneration cannot create files inside its source library' $refused
$generatedDetails = Join-Path $run 'private-union-view'
& "$PSScriptRoot\New-DqixPrivateGallery.ps1" -LibraryDirectory $first -OutputDirectory $generatedDetails -GenerateDetails | Out-Null
$generatedHtml = Get-Content -LiteralPath (Join-Path $generatedDetails 'gallery.html') -Raw -Encoding UTF8
$generatedReport = Get-Content -LiteralPath (Join-Path $generatedDetails 'private-gallery.json') -Raw | ConvertFrom-Json
Assert 'private union view generates local complete provenance without copying PNGs' ($generatedReport.NewProvenanceShardsGenerated -and !$generatedReport.ImagesRebuilt -and $generatedReport.SourceOccurrences -eq 9)
Assert 'private union detail scripts stay local while canonical links reference source PNGs' ($generatedHtml.Contains('script.src=`details/assets-') -and $generatedHtml.Contains('../library/textures/'))
Assert 'private union view writes bounded asset and review shard manifests' ((Test-Path -LiteralPath (Join-Path $generatedDetails 'details\assets-0000.js')) -and (Test-Path -LiteralPath (Join-Path $generatedDetails 'details\review-0000.js')) -and (Test-Path -LiteralPath (Join-Path $generatedDetails 'details\manifest.json')))
if ($MetadataBenchmark) {
    $synthetic = New-Object System.Management.Automation.PSObject[] 38000
    for ($i = 0; $i -lt $synthetic.Length; $i++) {
        $record = $reversed[$i % $reversed.Length].PSObject.Copy()
        $record.OriginalId = 'SYNTHETIC:' + $i.ToString('D6')
        $synthetic[$i] = $record
    }
    function Benchmark-Field($row, [string]$name) {
        $property = $row.PSObject.Properties[$name]
        if ($null -eq $property) { return '' }
        return [string]$property.Value
    }
    $baselineKeys = New-Object 'System.Collections.Generic.List[string]'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    for ($i = 0; $i -lt 512; $i++) {
        $row = $synthetic[$i]
        $development = ((Benchmark-Field $row 'SourcePath') + '\' + (Benchmark-Field $row 'Source')) -match '(?i)(^|[\\/])\.svn([\\/]|$)|\.svn-base($|[\\/])'
        $runtime = if ($development) { '1' } else { '0' }
        $language = if ((Benchmark-Field $row 'Language') -ieq 'English') { '0' } else { '1' }
        $parts = @($runtime,$language) + @(@('Source','SourcePath','SourceTexture','OriginalId','Palette','Kind','Category','Evidence','Layout','PaletteSource','PalettePath','Bindings','ClassificationEvidence','ClassificationConfidence','ImagePath') + $metadataColumns + @('SourceContextCategory','SourceContextSubcategory','SourceContextEvidence','SourceContextConfidence','ContextRefinementRule','ContextRefinementReason') | ForEach-Object { Benchmark-Field $row $_ })
        $baselineKeys.Add(($parts -join [char]0))
    }
    $clock.Stop()
    $baselineSeconds = $clock.Elapsed.TotalSeconds
    $clock.Restart()
    $prepared = [DqixTextureCatalog]::Prepare($synthetic)
    $order = [DqixTextureCatalog]::OrderPrepared($prepared)
    $clock.Stop()
    $optimizedSeconds = $clock.Elapsed.TotalSeconds
    $same = $true
    for ($i = 0; $i -lt $baselineKeys.Count; $i++) {
        if ($baselineKeys[$i] -cne $prepared[$i].Key) { $same = $false; break }
    }
    Assert 'compiled metadata produces identical old keys' $same
    Assert 'metadata sorts all 38000 synthetic rows' ($order.Length -eq 38000)
    $benchmark = [ordered]@{
        SyntheticRows = 38000; BaselineSampleRows = 512
        BaselineSampleSeconds = [math]::Round($baselineSeconds,3)
        BaselineProjected38000Seconds = [math]::Round($baselineSeconds * 38000 / 512,3)
        Optimized38000PrepareAndSortSeconds = [math]::Round($optimizedSeconds,3)
        ProjectedSpeedup = [math]::Round(($baselineSeconds * 38000 / 512) / [math]::Max(0.001,$optimizedSeconds),1)
        KeysEquivalent = $same
    }
    $benchmark | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'metadata-benchmark.json') -Encoding UTF8
    Write-Output ($benchmark | ConvertTo-Json -Compress)
}
if ($GalleryBenchmarkLibrary) {
    # Re-index existing full-data manifests only; never decode/copy or rebuild library images.
    $existingLibrary = (Resolve-Path -LiteralPath $GalleryBenchmarkLibrary).Path
    $benchmarkOutput = Join-Path $run 'gallery_benchmark'
    [IO.Directory]::CreateDirectory((Join-Path $benchmarkOutput 'details')) | Out-Null
    $existingAssets = @(Import-Csv -LiteralPath (Join-Path $existingLibrary 'assets.csv'))
    $existingOccurrences = @(Import-Csv -LiteralPath (Join-Path $existingLibrary 'occurrences.csv'))
    $existingReviews = @(Import-Csv -LiteralPath (Join-Path $existingLibrary 'review.csv'))
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $galleryBundle = [DqixTextureCatalog]::Gallery([System.Management.Automation.PSObject[]]$existingAssets, [System.Management.Automation.PSObject[]]$existingOccurrences, [System.Management.Automation.PSObject[]]$existingReviews)
    $clock.Stop()
    $indexSeconds = $clock.Elapsed.TotalSeconds
    function Benchmark-ScriptJson($value) {
        $json = ConvertTo-Json -InputObject $value -Depth 30 -Compress
        return $json.Replace('&','\u0026').Replace('<','\u003c').Replace('>','\u003e').Replace([string][char]0x2028,'\u2028').Replace([string][char]0x2029,'\u2029')
    }
    $builderText = Get-Content -LiteralPath $builder -Raw -Encoding UTF8
    $galleryTemplate = [regex]::Match($builderText, '(?s)\$html = @''\r?\n(.*?)\r?\n''@').Groups[1].Value
    Assert 'full-data benchmark uses actual builder gallery template' ($galleryTemplate.Contains('__CATALOG__') -and $galleryTemplate.Contains('loadShard(asset.Shard)'))
    [IO.File]::WriteAllText((Join-Path $benchmarkOutput 'gallery.html'), $galleryTemplate.Replace('__CATALOG__',(Benchmark-ScriptJson $galleryBundle.Index)), [Text.UTF8Encoding]::new($false))
    for ($i = 0; $i -lt $galleryBundle.Shards.Count; $i++) {
        $script = 'window.dqixDetails(' + $i + ',' + (Benchmark-ScriptJson $galleryBundle.Shards[$i]) + ');'
        [IO.File]::WriteAllText((Join-Path $benchmarkOutput ("details\assets-{0:D4}.js" -f $i)), $script, [Text.UTF8Encoding]::new($false))
    }
    foreach ($folder in @('textures','thumbnails')) {
        New-Item -ItemType Junction -Path (Join-Path $benchmarkOutput $folder) -Target (Join-Path $existingLibrary $folder) | Out-Null
    }
    $oldBytes = (Get-Item -LiteralPath (Join-Path $existingLibrary 'gallery.html')).Length
    $newBytes = (Get-Item -LiteralPath (Join-Path $benchmarkOutput 'gallery.html')).Length
    $shardBytes = (Get-ChildItem -LiteralPath (Join-Path $benchmarkOutput 'details') -File | Measure-Object -Property Length -Sum).Sum
    $benchmark = [ordered]@{
        ExistingLibrary = $existingLibrary; Gallery = (Join-Path $benchmarkOutput 'gallery.html')
        CanonicalAssets = $existingAssets.Count; Occurrences = $existingOccurrences.Count
        BaselineEmbeddedGalleryBytes = $oldBytes; CompactGalleryBytes = $newBytes
        OnDemandProvenanceBytes = $shardBytes; DetailShards = $galleryBundle.Shards.Count
        StartupBytesReductionPercent = [math]::Round((1 - $newBytes / $oldBytes) * 100,2)
        IndexBuildSeconds = [math]::Round($indexSeconds,3)
        ImageRebuildPerformed = $false
    }
    $benchmark | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'gallery-benchmark.json') -Encoding UTF8
    Assert 'full-data benchmark retains canonical count and all source aliases' ($galleryBundle.Index['Assets'].Count -eq $existingAssets.Count -and $galleryBundle.Index['Sources'].Count -eq @($existingOccurrences.Source | Sort-Object -Unique).Count)
    $detailAssetCount = 0; $detailOccurrenceCount = 0
    foreach ($shard in $galleryBundle.Shards) {
        $detailAssetCount += $shard.Count
        foreach ($key in $shard.Keys) { $detailOccurrenceCount += $shard[$key]['Occurrences'].Count }
    }
    Assert 'full-data shards retain every canonical and occurrence record' ($detailAssetCount -eq $existingAssets.Count -and $detailOccurrenceCount -eq $existingOccurrences.Count)
    Write-Output ($benchmark | ConvertTo-Json -Compress)
}
$results | Export-Csv -LiteralPath (Join-Path $run 'assertions.csv') -NoTypeInformation -Encoding UTF8
Write-Output ("PASS: {0} assertions. Artifacts: {1}" -f $results.Count, $run)
if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}
