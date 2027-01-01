<#
.SYNOPSIS
Builds a fresh, exact-pixel-deduplicated offline library from evidence-approved PNG candidates.
.DESCRIPTION
CandidatePath is a CSV with ImagePath,Source,SourcePath,SourceTexture,Palette,
Evidence,Kind,Category,Language,OriginalId. Layout,PaletteSource,PalettePath,Bindings,
ClassificationEvidence,ClassificationConfidence,StableSourceKey,SourceRelativePath,
SourceSHA256,ArchiveChain,ReplacementMetadata,Subcategory,LanguageEvidence,
ReplacementReadiness are optional and forwarded verbatim (including JSON strings).
Relative ImagePath values resolve against the candidate CSV, not the working directory.
The evidence collector is responsible for source-layout/palette eligibility. This builder
admits English/Neutral runtime records, and sprite parts in French, Spanish, German or
Italian, because the ROM ships those languages; the candidates stage drops a non-English
sprite part when its bytes equal the English member's bytes. Unknown language and unique
development copies enter review. Existing output directories are never overwritten.
ReviewPath optionally imports collector review rows, preserving their complete fields
inside OriginalReview. No raw exports are changed and no full extraction is performed.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][Alias('CandidatesPath')][string]$CandidatePath,
    [string]$ReviewPath,
    [string]$OutputDirectory,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$OutputDirectory){$OutputDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureCatalog' -as [type])) {
    . "$PSScriptRoot\DqixHostCompile.ps1"; Add-DqixHostCoreTypes -Root $PSScriptRoot -Paths @((Join-Path $PSScriptRoot 'src\DqixDesktop\DqixTextureCatalog.cs'))
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Output must be a fresh directory: $output" }
$manifest = (Resolve-Path -LiteralPath $CandidatePath).Path
$basePath = Split-Path -Parent $manifest
$workspacePath = Split-Path -Parent $basePath
$workspacePath = [IO.Path]::GetFullPath($workspacePath)
$rows = @(Import-Csv -LiteralPath $manifest)
$required = @('ImagePath','Source','SourcePath','SourceTexture','Palette','Evidence','Kind','Category','Language','OriginalId')
$optional = @('Layout','PaletteSource','PalettePath','Bindings','ClassificationEvidence','ClassificationConfidence','StableSourceKey','SourceRelativePath','SourceSHA256','ArchiveChain','ReplacementMetadata','Subcategory','LanguageEvidence','ReplacementReadiness','SourceContextCategory','SourceContextSubcategory','SourceContextEvidence','SourceContextConfidence','ContextRefinementRule','ContextRefinementReason')
if ($rows.Count -gt 0) {
    foreach ($column in $required) {
        if ($rows[0].PSObject.Properties.Name -notcontains $column) { throw "Candidate CSV missing column: $column" }
    }
}
$upstreamReview = @()
if ($ReviewPath) { $upstreamReview = @(Import-Csv -LiteralPath (Resolve-Path -LiteralPath $ReviewPath).Path) }
$categories = @('UI','Items_Equipment','Characters','Monsters','Environments','Effects','Unclassified')
$assets = New-Object 'System.Collections.Generic.List[object]'
$occurrences = New-Object 'System.Collections.Generic.List[object]'
$reviews = New-Object 'System.Collections.Generic.List[object]'
$groups = @{}
$usedNames = @{}
$counts = @{ LanguageExcluded = 0; DevelopmentOnly = 0; InvalidImages = 0; CopyFailures = 0; VerifiedCopies = 0; RuntimeAdmitted = 0; DevelopmentAliases = 0; NonEnglishSpriteParts = 0 }
function Field($row, [string]$name) {
    $property = $row.PSObject.Properties[$name]
    if ($null -eq $property) { return '' }
    return [string]$property.Value
}
function Provenance($row) {
    return $row.Provenance()
}
function Review($row, [string]$reason, [string]$detail = '', [string]$original = '') {
    $record = Provenance $row
    $record['Reason'] = $reason; $record['Detail'] = $detail; $record['OriginalReview'] = $original
    $reviews.Add([pscustomobject]$record)
}
$preparedReviews = [DqixTextureCatalog]::Prepare([System.Management.Automation.PSObject[]]$upstreamReview)
for ($i = 0; $i -lt $upstreamReview.Count; $i++) {
    $row = $upstreamReview[$i]
    Review $preparedReviews[$i] 'collector-review' (Field $row 'Reason') (ConvertTo-Json -InputObject $row -Depth 10 -Compress)
}
$prepared = [DqixTextureCatalog]::Prepare([System.Management.Automation.PSObject[]]$rows)
$pixelCache = [DqixTexturePixelCache]::new(64MB)
[IO.Directory]::CreateDirectory($output) | Out-Null
foreach ($category in $categories) { [IO.Directory]::CreateDirectory((Join-Path $output ('textures\' + $category))) | Out-Null }
[IO.Directory]::CreateDirectory((Join-Path $output 'thumbnails')) | Out-Null
foreach ($index in [DqixTextureCatalog]::OrderPrepared($prepared)) {
    $CancellationToken.ThrowIfCancellationRequested()
    $row = $prepared[$index]
    $language = $row.Language
    # A sprite part in French, Spanish, German or Italian is an applicable resource. The candidates stage
    # already dropped the ones whose bytes equal the English member's bytes.
    $readableLanguage = ($language -ieq 'English' -or $language -ieq 'Neutral')
    if (!$readableLanguage -and $row.Kind -ne 'sprite-part') {
        $counts.LanguageExcluded++
        $reason = if ($language -ieq 'Unknown' -or -not $language) { 'language-unknown-review' } else { 'non-English-excluded' }
        Review $row $reason
        continue
    }
    if (!$readableLanguage) { $counts.NonEnglishSpriteParts++ }
    $image = $row.ImagePath
    if (-not [IO.Path]::IsPathRooted($image)) {
        $candidateRelative = [IO.Path]::GetFullPath((Join-Path $basePath $image))
        if (Test-Path -LiteralPath $candidateRelative -PathType Leaf) { $image = $candidateRelative }
        else {
            $workspaceRelative = [IO.Path]::GetFullPath((Join-Path $workspacePath $image))
            $image = if (Test-Path -LiteralPath $workspaceRelative -PathType Leaf) { $workspaceRelative } else { $candidateRelative }
        }
    } else { $image = [IO.Path]::GetFullPath($image) }
    try { $pixels = [DqixTextureCatalog]::Read($image) }
    catch { $counts.InvalidImages++; Review $row 'image-read-failed' $_.Exception.Message; continue }
    $hash = $pixels.Hash
    $canonical = $null
    if ($groups.ContainsKey($hash)) {
        foreach ($candidate in $groups[$hash]) {
            $existing = $pixelCache.Get((Join-Path $output $candidate.Path.Replace('/','\')))
            if ([DqixTextureCatalog]::Equal($pixels, $existing)) { $canonical = $candidate; break }
        }
    }
    $development = $row.Development
    if ($development -and $null -eq $canonical) {
        $counts.DevelopmentOnly++; Review $row 'development-only-excluded'; continue
    }
    $category = $row.ResolvedCategory
    if ($null -eq $canonical) {
        $stem = $row.SourceTexture
        if (-not $stem) { $stem = [IO.Path]::GetFileNameWithoutExtension($row.SourcePath) }
        if (-not $stem) { $stem = [IO.Path]::GetFileNameWithoutExtension($image) }
        $stem = [DqixTextureCatalog]::SafeStem($stem)
        $name = $stem + '_' + $hash.Substring(0,16)
        $collision = 0
        while ($usedNames.ContainsKey($name)) { $collision++; $name = $stem + '_' + $hash + '_' + $collision }
        $usedNames[$name] = $true
        $relative = 'textures/' + $category + '/' + $name + '.png'
        $thumbnail = 'thumbnails/' + $name + '.png'
        $destination = Join-Path $output $relative.Replace('/','\')
        $thumbnailDestination = Join-Path $output $thumbnail.Replace('/','\')
        try {
            Copy-Item -LiteralPath $image -Destination $destination
            $copied = [DqixTextureCatalog]::Read($destination)
            if (-not [DqixTextureCatalog]::Equal($pixels, $copied)) {
                throw 'Copied PNG pixels do not equal the approved candidate.'
            }
            [DqixTextureCatalog]::Thumbnail($destination, $thumbnailDestination, 160)
        }
        catch {
            $counts.CopyFailures++
            Review $row 'copy-integrity-failed' $_.Exception.Message
            foreach ($failedPath in @($destination,$thumbnailDestination)) {
                if (Test-Path -LiteralPath $failedPath) { Remove-Item -LiteralPath $failedPath -Force }
            }
            $usedNames.Remove($name)
            continue
        }
        $counts.VerifiedCopies++
        $pixelCache.Store($destination, $copied)
        $record = Provenance $row
        $record['AssetId'] = $name; $record['PixelHash'] = $hash
        $record['Path'] = $relative; $record['ThumbnailPath'] = $thumbnail
        $record['Width'] = $pixels.Width; $record['Height'] = $pixels.Height
        $record['Category'] = $category; $record['Tags'] = $category; $record['OccurrenceCount'] = 0
        $canonical = [pscustomobject]$record
        $assets.Add($canonical)
        if (-not $groups.ContainsKey($hash)) { $groups[$hash] = New-Object 'System.Collections.Generic.List[object]' }
        $groups[$hash].Add($canonical)
        if ($category -eq 'Unclassified') { Review $row 'classification-unresolved' }
    }
    $record = Provenance $row
    $record['AssetId'] = $canonical.AssetId; $record['CanonicalPath'] = $canonical.Path
    $record['Category'] = $category; $record['DevelopmentCopy'] = $development
    $occurrences.Add([pscustomobject]$record)
    $canonical.OccurrenceCount++
    $tags = @($canonical.Tags -split ';')
    if ($tags -cnotcontains $category) {
        $tags += $category
        $canonical.Tags = @($categories | Where-Object { $tags -ccontains $_ }) -join ';'
    }
    if ($development) { $counts.DevelopmentAliases++ } else { $counts.RuntimeAdmitted++ }
}
function Write-Csv([string]$path, $records, [string[]]$columns) {
    if ($records.Count -gt 0) { $records | Export-Csv -LiteralPath $path -NoTypeInformation -Encoding UTF8 }
    else { [IO.File]::WriteAllText($path, '"' + ($columns -join '","') + '"' + "`r`n", [Text.UTF8Encoding]::new($false)) }
}
function Write-Json([string]$path, $value) {
    [IO.File]::WriteAllText($path, (ConvertTo-Json -InputObject $value -Depth 20), [Text.UTF8Encoding]::new($false))
}
$fullResolutionPngs = @(Get-ChildItem -LiteralPath (Join-Path $output 'textures') -Recurse -File -Filter '*.png').Count
if ($fullResolutionPngs -ne $assets.Count -or $counts.VerifiedCopies -ne $assets.Count) {
    throw "Full-resolution PNG count does not match verified canonical assets: $fullResolutionPngs / $($assets.Count)"
}
Write-Csv (Join-Path $output 'assets.csv') $assets ($required + $optional + @('NamespaceId','AssetId','PixelHash','Path','ThumbnailPath','Width','Height','Tags','OccurrenceCount'))
Write-Csv (Join-Path $output 'occurrences.csv') $occurrences ($required + $optional + @('NamespaceId','AssetId','CanonicalPath','DevelopmentCopy'))
Write-Csv (Join-Path $output 'review.csv') $reviews ($required + $optional + @('NamespaceId','Reason','Detail','OriginalReview'))
Write-Json (Join-Path $output 'assets.json') @($assets.ToArray())
Write-Json (Join-Path $output 'occurrences.json') @($occurrences.ToArray())
Write-Json (Join-Path $output 'review.json') @($reviews.ToArray())
$summary = [ordered]@{
    SchemaVersion = 2; Complete = $false
    ArtifactValidated = $false; CoverageAudited = $false; FullyExported = $false
    CandidateCount = $rows.Count
    CanonicalAssets = $assets.Count; Occurrences = $occurrences.Count
    ExactDuplicatesMerged = $occurrences.Count - $assets.Count
    RuntimeAdmitted = $counts.RuntimeAdmitted; DevelopmentAliases = $counts.DevelopmentAliases
    LanguageExcluded = $counts.LanguageExcluded; NonEnglishSpriteParts = $counts.NonEnglishSpriteParts; DevelopmentOnlyExcluded = $counts.DevelopmentOnly
    InvalidImages = $counts.InvalidImages; CollectorReview = $upstreamReview.Count; ReviewRows = $reviews.Count
    CopyFailures = $counts.CopyFailures; VerifiedCopies = $counts.VerifiedCopies; FullResolutionPngs = $fullResolutionPngs
    Categories = [ordered]@{}
}
foreach ($category in $categories) { $summary.Categories[$category] = @($assets | Where-Object { $_.Category -ceq $category }).Count }
Write-Json (Join-Path $output 'summary.json') $summary
$bundle = [DqixTextureCatalog]::Gallery([System.Management.Automation.PSObject[]]$assets.ToArray(), [System.Management.Automation.PSObject[]]$occurrences.ToArray(), [System.Management.Automation.PSObject[]]$reviews.ToArray())
function ConvertTo-GalleryJsonValue($value) {
    if ($null -eq $value) { return $null }
    if ($value -is [Dqix.Data.DqixRow]) {
        $row = [ordered]@{}
        foreach ($pair in $value) { $row[$pair.Key] = ConvertTo-GalleryJsonValue $pair.Value }
        return $row
    }
    if ($value -is [string] -or $value -is [byte[]] -or $value -is [ValueType]) { return $value }
    if ($value -is [System.Collections.IDictionary]) {
        $copy = [ordered]@{}
        foreach ($entry in $value.GetEnumerator()) { $copy[[string]$entry.Key] = ConvertTo-GalleryJsonValue $entry.Value }
        return $copy
    }
    if ($value -is [System.Collections.IEnumerable]) {
        $items = New-Object System.Collections.ArrayList
        foreach ($item in $value) { [void]$items.Add((ConvertTo-GalleryJsonValue $item)) }
        return ,$items.ToArray()
    }
    return $value
}
function Script-Json($value) {
    $json = ConvertTo-Json -InputObject (ConvertTo-GalleryJsonValue $value) -Depth 30 -Compress
    return $json.Replace('&','\u0026').Replace('<','\u003c').Replace('>','\u003e').Replace([string][char]0x2028,'\u2028').Replace([string][char]0x2029,'\u2029')
}
$catalog = Script-Json $bundle.Index
[IO.Directory]::CreateDirectory((Join-Path $output 'details')) | Out-Null
for ($i = 0; $i -lt $bundle.Shards.Count; $i++) {
    $script = 'window.dqixDetails(' + $i + ',' + (Script-Json $bundle.Shards[$i]) + ');'
    [IO.File]::WriteAllText((Join-Path $output ("details\assets-{0:D4}.js" -f $i)), $script, [Text.UTF8Encoding]::new($false))
}
for ($i = 0; $i -lt $bundle.ReviewShards.Count; $i++) {
    $script = 'window.dqixReview(' + $i + ',' + (Script-Json @($bundle.ReviewShards[$i])) + ');'
    [IO.File]::WriteAllText((Join-Path $output ("details\review-{0:D4}.js" -f $i)), $script, [Text.UTF8Encoding]::new($false))
}
Write-Json (Join-Path $output 'details\manifest.json') ([ordered]@{ SchemaVersion = 2; AssetShardCount = $bundle.Shards.Count; AssetsPerShard = 100; ReviewShardCount = $bundle.ReviewShards.Count; ReviewRowsPerShard = 500 })
$html = @'
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>DQIX source texture library</title>
<style>
body{font:15px system-ui,sans-serif;background:#20242a;color:#eee;margin:20px}input,select{padding:8px;margin:4px;max-width:100%}#grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));gap:16px}.card{background:#30363e;padding:12px;overflow-wrap:anywhere}.preview{height:170px;display:flex;align-items:center;justify-content:center;background-color:#ddd;background-image:conic-gradient(#aaa 25%,transparent 0 50%,#aaa 0 75%,transparent 0);background-size:16px 16px}.preview img{max-width:100%;max-height:160px;image-rendering:pixelated}a{color:#95d6ff}details{margin-top:8px}pre{white-space:pre-wrap;font-size:12px}h2{font-size:16px}label{display:inline-block}#status{margin:12px 0}
</style></head><body><h1>DQIX source texture library</h1>
<p>Exact source-layout images, not assembled sprites. Thumbnails are browsing derivatives. Search covers source identities and context; full native-mapping and language-evidence JSON is available in expanded provenance. No uploads or network requests.</p>
<label>Search <input id="search" type="search" placeholder="Original IDs, names, source paths"></label>
<label>Category <select id="category"><option value="">All categories</option></select></label>
<label>Source/export <select id="source"><option value="">All sources</option></select></label>
<label>Subcategory (reported) <select id="subcategory"><option value="">All subcategories</option><option value="@missing">No reported subcategory</option></select></label>
<label>Replacement readiness (reported, not verified) <select id="readiness"><option value="">All readiness values</option><option value="@missing">No reported readiness</option></select></label>
<label>Review linkage <select id="review"><option value="">All review states</option><option value="linked">Has linked review row</option><option value="unlinked">No linked review row (not approval)</option></select></label>
<p><a href="reports.html">Local artifact reports and review rows</a>. Filters preserve reported values; missing metadata is not inferred. Review linkage uses exact source/path/ID/texture/palette identity.</p>
<div id="status" role="status"></div>
<nav aria-label="Texture pages"><button id="previous" type="button">Previous page</button> <button id="next" type="button">Next page</button></nav>
<main id="grid"></main>
<script id="catalog" type="application/json">__CATALOG__</script>
<script>
'use strict';
const data=JSON.parse(document.getElementById('catalog').textContent);
const search=document.getElementById('search'),category=document.getElementById('category'),source=document.getElementById('source'),grid=document.getElementById('grid');
const subcategory=document.getElementById('subcategory'),readiness=document.getElementById('readiness'),review=document.getElementById('review');
const previous=document.getElementById('previous'),next=document.getElementById('next'),pageSize=100;
let pageIndex=0,matches=[];
const shards=new Map(),pending=new Map();
window.dqixDetails=(id,value)=>{shards.set(id,value);};
function loadShard(id){
 if(shards.has(id))return Promise.resolve(shards.get(id));
 if(pending.has(id))return pending.get(id);
 const promise=new Promise((resolve,reject)=>{
  const script=document.createElement('script');script.src=`details/assets-${String(id).padStart(4,'0')}.js`;
  script.onload=()=>{script.remove();pending.delete(id);shards.has(id)?resolve(shards.get(id)):reject(new Error('Missing shard payload'));};
  script.onerror=()=>{script.remove();pending.delete(id);reject(new Error('Cannot load local provenance shard; keep the details folder beside gallery.html.'));};
  document.head.append(script);
 });pending.set(id,promise);return promise;
}
function options(select,values,prefix=''){const fragment=document.createDocumentFragment();for(const value of [...new Set(values)].sort()){const option=document.createElement('option');option.value=prefix+value;option.textContent=value;fragment.append(option);}select.append(fragment);}
options(category,data.Assets.flatMap(a=>a.Tags.split(';')));
for(let id=0;id<data.Sources.length;id++){const option=document.createElement('option');option.value=String(id);option.textContent=data.Sources[id];source.append(option);}
options(subcategory,data.Assets.flatMap(a=>a.Subcategories),'v:');
options(readiness,data.Assets.flatMap(a=>a.Readiness),'v:');
function reported(values,selected){return !selected||(selected==='@missing'?values.length===0:values.includes(selected.slice(2)));}
function element(tag,text){const node=document.createElement(tag);if(text!==undefined)node.textContent=text;return node;}
function render(refresh=true){
 if(refresh){
  pageIndex=0;const query=search.value.toLowerCase();
  matches=data.Assets.filter(asset=>{
   return (!category.value||asset.Tags.split(';').includes(category.value))&&
    (!source.value||asset.Sources.includes(Number(source.value)))&&
    reported(asset.Subcategories,subcategory.value)&&reported(asset.Readiness,readiness.value)&&
    (!review.value||(review.value==='linked'?asset.ReviewReasons.length>0:asset.ReviewReasons.length===0))&&
    (!query||asset.Keywords.some(id=>data.Keywords[id].includes(query))||asset.AssetId.toLowerCase().includes(query));
  });
 }
 const pageCount=Math.max(1,Math.ceil(matches.length/pageSize));
 pageIndex=Math.min(Math.max(0,pageIndex),pageCount-1);grid.replaceChildren();
 const start=pageIndex*pageSize,end=Math.min(start+pageSize,matches.length);
 for(const asset of matches.slice(start,end)){
  const card=element('article');card.className='card';
  const preview=element('a');preview.className='preview';preview.href=asset.Path;
  const image=element('img');image.src=asset.ThumbnailPath;image.loading='lazy';image.alt=asset.SourceTexture||asset.OriginalId;preview.append(image);card.append(preview);
  card.append(element('h2',asset.SourceTexture||asset.OriginalId||asset.AssetId));
  card.append(element('p',`${asset.Width} x ${asset.Height} | ${asset.Tags} | ${asset.OccurrenceCount} occurrence(s)`));
  const original=element('a','Open original full-resolution PNG');original.href=asset.Path;card.append(original);
  const details=element('details');details.append(element('summary','All original occurrences and provenance'));
  details.addEventListener('toggle',async()=>{
   if(details.open&&!details.dataset.loaded){
    details.dataset.loaded='loading';const message=element('p','Loading local provenance…');details.append(message);
    try{const payload=(await loadShard(asset.Shard))[asset.AssetId];
     message.remove();details.append(element('pre',JSON.stringify(payload.Asset,null,2)));
     for(const occurrence of payload.Occurrences)details.append(element('pre',JSON.stringify(occurrence,null,2)));
     details.dataset.loaded='true';
    }catch(error){message.textContent=error.message;delete details.dataset.loaded;}
   }
  });
  card.append(details);grid.append(card);
 }
 previous.disabled=pageIndex===0;next.disabled=pageIndex>=pageCount-1;
 document.getElementById('status').textContent=`${matches.length} / ${data.Assets.length} canonical textures | Showing ${matches.length?start+1:0}-${end} | Page ${pageIndex+1} of ${pageCount}`;
}
search.addEventListener('input',()=>render());for(const select of [category,source,subcategory,readiness,review])select.addEventListener('change',()=>render());
previous.addEventListener('click',()=>{pageIndex--;render(false);});next.addEventListener('click',()=>{pageIndex++;render(false);});render();
</script></body></html>
'@
[IO.File]::WriteAllText((Join-Path $output 'gallery.html'), $html.Replace('__CATALOG__',$catalog), [Text.UTF8Encoding]::new($false))
$reports = @'
<!doctype html><html lang="en"><head><meta charset="utf-8"><title>DQIX artifact reports</title>
<style>body{font:15px system-ui;margin:20px}pre{white-space:pre-wrap;overflow-wrap:anywhere}button{margin:8px}</style></head>
<body><h1>Local artifact reports</h1><p><a href="gallery.html">Gallery</a> |
<a href="summary.json">Bounded summary (not complete-game coverage)</a> |
<a href="assets.csv">Assets CSV</a> | <a href="assets.json">Assets JSON</a> |
<a href="occurrences.csv">Occurrences CSV</a> | <a href="occurrences.json">Occurrences JSON</a> |
<a href="review.csv">Review CSV</a> | <a href="review.json">Review JSON</a> |
<a href="details/manifest.json">Static shard manifest</a></p>
<p>Review includes exclusions and unresolved records, not only admitted textures. No review row is an approval claim.
Portable metadata and original review records are preserved verbatim. Load a local review page on demand:</p><nav id="pages"></nav><main id="rows"></main>
<script>
'use strict';
const count=__REVIEW_SHARDS__,rows=document.getElementById('rows');let requested=-1;
window.dqixReview=(id,payload)=>{if(id!==requested)return;rows.replaceChildren();for(const row of payload){const pre=document.createElement('pre');pre.textContent=JSON.stringify(row,null,2);rows.append(pre);}};
for(let id=0;id<count;id++){const button=document.createElement('button');button.textContent=`Review page ${id+1}`;button.onclick=()=>{requested=id;rows.textContent='Loading local review…';const script=document.createElement('script');script.src=`details/review-${String(id).padStart(4,'0')}.js`;script.onload=()=>script.remove();script.onerror=()=>{if(requested===id)rows.textContent='Cannot load local review shard. Keep the details folder beside reports.html.';script.remove();};document.head.append(script);};document.getElementById('pages').append(button);}
if(count===0)rows.textContent='No review rows.';
</script></body></html>
'@
[IO.File]::WriteAllText((Join-Path $output 'reports.html'), $reports.Replace('__REVIEW_SHARDS__',[string]$bundle.ReviewShards.Count), [Text.UTF8Encoding]::new($false))
$readme = @'
# Curated DQIX texture library

Open gallery.html directly in a local browser. Its compact search/card index is
embedded; detailed canonical and occurrence provenance uses local static JavaScript
shards in details, loaded only when expanded. No server, local-file fetch, remote
scripts, uploads, or network resources are required. Keep the entire folder together.
The gallery displays at most 100 cards per page, retains full filtered counts,
and loads occurrence details only when expanded. Search/filter changes reset to page 1.
Search retains source identities, paths, names, palettes, bindings and contextual
labels across aliases. Native ReplacementMetadata and LanguageEvidence JSON remain
complete in manifests and on-demand provenance, but are not embedded as search terms.
Optional dqix-language-evidence.json approvals are exact-source and SHA256-bound
visual-review evidence for neutral or readable English graphics. Context alone does not exempt
UI from language review; changed reviewed bytes invalidate the approval.
Optional dqix-sprite-layout-evidence.json approvals bind exact source and USA runtime
hashes to the verified localized dqa 3D texture-image route. Unrelated wide sprites
remain withheld. Native PALT sheets may use a verified bank per source tile, without
screen composition or palette guessing. Bank -1 means an unreferenced all-zero
transparent tile; its source has no evidenced bank for future opaque replacements.
Per-tile bank arrays and hashed screen references are preserved in native mappings.
Full-resolution PNGs are in textures; thumbnails are separate browsing derivatives
and must not be used as replacement assets.

assets.csv/json identify canonical images. occurrences.csv/json preserve every
contributing source reference, original export-specific IDs, palettes, evidence,
layout, model/animation Bindings, language, and cross-category use. NamespaceId
preserves already namespaced OriginalId values; otherwise it is Source:OriginalId. Original
Source and SourcePath are never replaced with filesystem-derived guesses.
ClassificationEvidence and ClassificationConfidence preserve the collector's
category justification. Folder context is not a verified semantic identity.
SourceContextCategory/Subcategory/Evidence/Confidence retain independently evidenced
alias usage. Category and Subcategory remain canonical labels; shared images with
conflicting roles can remain Unclassified while their source-context categories
and subcategories are available in gallery filters, search and full provenance.
Documented worn-part or item-icon prefixes identify a source-context slot only;
they do not map an individual item number or name, prove a runtime substitution,
or make reconstructed frames eligible as source-layout replacement textures.
Opaque member IDs remain labels until an authoritative individual mapping exists.
Tags are semicolon-separated categories. Original paths are provenance, not links.
Review exclusions and imported collector review rows are in review.csv; imported
rows are preserved in full in OriginalReview. summary.json describes this bounded
candidate set, not complete-game coverage.
SchemaVersion is 2. ArtifactValidated, CoverageAudited and FullyExported default to
false: verified copy counts are not external artifact validation or coverage proof.
StableSourceKey, SourceRelativePath, SourceSHA256, ArchiveChain, ReplacementMetadata,
Subcategory, LanguageEvidence and ReplacementReadiness are optional reported values,
preserved verbatim in assets, occurrences and review CSV/JSON and provenance shards.
The builder does not invent portable identities, readiness or semantic subcategories.
Gallery source filtering includes every alias; subcategory/readiness filters use
distinct exact reported values across aliases. Missing values are explicitly missing.
Review linkage uses exact source/path/ID/texture/palette identity, not guessed semantics.
reports.html exposes complete manifests and on-demand local review pages.

Admission assumes the upstream collector has verified source layout and palette
association. Only English and Neutral candidates are admitted. Unknown languages
require review; non-English candidates are excluded. Runtime sources are preferred
over .svn development copies; identical development references are recorded, while
development-only unique images are excluded. Canonical order is runtime, English,
then ordinal original metadata. Rebuild into a fresh directory to reproduce results.

Deduplication uses SHA-256 of little-endian dimensions and decoded RGBA, followed
by exact pixel-buffer comparison. No perceptual, grayscale, resizing, mirroring,
or shape-based merging is used. Color, alpha and dimension variants remain separate.
Original PNG bytes are copied without resizing or repacking.
Every copied PNG is decoded and compared with its approved candidate before
admission. Failed copies enter review and are removed; summary counts distinguish
verified copies and copy failures. Full-resolution file counts must match canonical
asset counts. Aliases never create extra full-resolution copies.

Collector categories are retained. Fallback enemy/map/tmap/effect/skill/menu/chara
path rules are folder-level organizational hints, NOT exact semantic identity.
Generic ani remains Unclassified. Items_Equipment requires explicit collector
classification; opaque IDs never acquire invented item, monster or location names.
Cross-category aliases have one PNG and appear as tags and occurrence records.

This is a source-texture curation proof of concept, not an emulator texture pack,
ROM reinsertion system, or a claim of complete game-texture coverage.

## Rebuilding and validating

From the workspace containing the scripts and unchanged raw exports, choose fresh
output names for every stage, then run:

```powershell
.\Get-DqixTextureCandidates.ps1 -OutputDirectory .\TEXTURE_CANDIDATES_REBUILD
.\Set-DqixCandidateContext.ps1 -CandidateDirectory .\TEXTURE_CANDIDATES_REBUILD -OutputDirectory .\TEXTURE_CONTEXT_REBUILD
.\Build-DqixTextureLibrary.ps1 -CandidatePath .\TEXTURE_CONTEXT_REBUILD\candidates.csv -ReviewPath .\TEXTURE_CONTEXT_REBUILD\review.csv -OutputDirectory .\TEXTURE_LIBRARY_REBUILD
.\Test-CuratedDqixLibrary.ps1 -LibraryDirectory .\TEXTURE_LIBRARY_REBUILD
```

The source collector requires the installed Apicula executable. The context stage
adds documented equipment/icon slot labels and carries known 2D decoding failures
into review. Validation checks every canonical image and source occurrence, not
whether every texture in the game has been found. Preserve candidates, decoded
sources, and occurrence manifests for later replacement work.

## Resumable audited releases

Use Invoke-DqixLibraryPipeline.ps1 for portable metadata, source-hash checks,
coverage reports, validated staging and publication. Example with existing
recovered inputs (choose a fresh output name):

```powershell
.\Invoke-DqixLibraryPipeline.ps1 -OutputDirectory .\TEXTURE_LIBRARY_NEXT -SupplementalCandidateDirectory .\TEXTURE_CANDIDATES_VERIFIED_RECOVERY_V2 -RecoveryDirectory .\TEXTURE_WRAPPED_ALL
```

Alternatively use -DiscoverWrappedResources to discover and evidence-export
hidden LZ10/NARC resources automatically. That option cannot be combined with
supplied recovery directories. For an interrupted run, repeat identical options
with -Resume. Changed code, configuration, input manifests or checkpoint artifacts
are rejected instead of silently reused. Keep the sibling .work folder: provenance
may refer to its approved candidate images.

release.json distinguishes artifact validation, audited source dispositions and
fully exported graphics. Unknown containers and missing palette/layout/language
evidence remain blockers; audited does not mean fully exported.

Round-trip tests operate only on copies. Their report lists tested format
capabilities and strict constraints, not a writable claim for every occurrence.
Mappings with pending ancestor/member-index reconstruction remain read-only.
No upscaling, variable-size GP2 rebuild, ROM insertion or in-game validation is
provided by this library pipeline.

The format-reference record is dqix-decomp-leads.json in the workspace. The primary
reference is ZevyaDev/dqix-decomp's user-selected decomp-matching branch, pinned to
9d6df1df52c08f9e07cf39deb357c38e1c7e0037, not the older default main branch.
The asset-linkage record is dqix-asset-links.json in the workspace. It documents the
monster-to-model, zone-object-to-model, texture-to-model, animation-to-material and
GP2-extraction chains, the resolved ARC:/<name> naming convention and the NSBXX
texture-link function names promoted in the 2026-10-18 snapshot.
'@
[IO.File]::WriteAllText((Join-Path $output 'README.md'), $readme, [Text.UTF8Encoding]::new($false))
Write-Output ([pscustomobject]$summary)
