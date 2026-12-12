<#
.SYNOPSIS
Builds a compact private gallery over existing manifests, PNGs and detail shards.
.DESCRIPTION
Output must be fresh. Images, source mappings and existing reports are not rewritten.
Relative links reference the original library, so keep both directories in place.
Native mapping/language JSON stays in the original on-demand provenance shards.
GenerateDetails writes new view-only shards for a private union of CSV manifests;
it still references original PNGs and never rewrites the input provenance.
Nothing is uploaded, moved to a release directory, or publicly published.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$LibraryDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [switch]$GenerateDetails,
    [string]$BaselineGalleryPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$library = (Resolve-Path -LiteralPath $LibraryDirectory).Path.TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (Test-Path -LiteralPath $output) { throw 'Gallery output must be a fresh directory.' }
if ($output.StartsWith($library + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Gallery output cannot be inside the original library.'
}
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureCatalog' -as [type])) {
    Add-Type -Path "$PSScriptRoot\DqixExportRules.cs","$PSScriptRoot\DqixTextureCatalog.cs" `
        -ReferencedAssemblies @('System.Drawing', [System.Management.Automation.PSObject].Assembly.Location)
}
$inputs = @()
$inputNames = @('assets.csv','occurrences.csv','review.csv')
if (!$GenerateDetails) { $inputNames += @('details\manifest.json','gallery.html') }
foreach ($name in $inputNames) {
    $path = Join-Path $library $name
    $inputs += @{ Path=$path; SHA256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
if ($BaselineGalleryPath) {
    $BaselineGalleryPath = (Resolve-Path -LiteralPath $BaselineGalleryPath).Path
    $inputs += @{Path=$BaselineGalleryPath;SHA256=(Get-FileHash -LiteralPath $BaselineGalleryPath -Algorithm SHA256).Hash}
}
$assets = @(Import-Csv -LiteralPath "$library\assets.csv")
$occurrences = @(Import-Csv -LiteralPath "$library\occurrences.csv")
$reviews = @(Import-Csv -LiteralPath "$library\review.csv")
$clock = [Diagnostics.Stopwatch]::StartNew()
$bundle = [DqixTextureCatalog]::Gallery(
    [System.Management.Automation.PSObject[]]$assets,
    [System.Management.Automation.PSObject[]]$occurrences,
    [System.Management.Automation.PSObject[]]$reviews)
if (!$GenerateDetails) {
    $manifest = Get-Content -LiteralPath "$library\details\manifest.json" -Raw | ConvertFrom-Json
    if ($bundle.Index['Assets'].Count -ne $assets.Count -or
        $bundle.Shards.Count -ne $manifest.AssetShardCount -or
        $bundle.ReviewShards.Count -ne $manifest.ReviewShardCount) {
        throw 'Existing provenance shard counts differ from the generated index.'
    }
    for ($i=0; $i -lt $bundle.Shards.Count; $i++) {
        if (!(Test-Path -LiteralPath (Join-Path $library ("details\assets-{0:D4}.js" -f $i)) -PathType Leaf)) {
            throw "Missing existing asset provenance shard $i."
        }
    }
    for ($i=0; $i -lt $bundle.ReviewShards.Count; $i++) {
        if (!(Test-Path -LiteralPath (Join-Path $library ("details\review-{0:D4}.js" -f $i)) -PathType Leaf)) {
            throw "Missing existing review shard $i."
        }
    }
}
$prefix = ([Uri]($output+'\')).MakeRelativeUri([Uri]($library+'\')).ToString()
foreach ($card in $bundle.Index['Assets']) {
    $card['Path'] = $prefix + $card['Path']
    $card['ThumbnailPath'] = $prefix + $card['ThumbnailPath']
}
$builder = Get-Content -LiteralPath "$PSScriptRoot\Build-DqixTextureLibrary.ps1" -Raw -Encoding UTF8
$html = [regex]::Match($builder, '(?s)\$html = @''\r?\n(.*?)\r?\n''@').Groups[1].Value
$reports = [regex]::Match($builder, '(?s)\$reports = @''\r?\n(.*?)\r?\n''@').Groups[1].Value
if (!$html.Contains('__CATALOG__') -or !$html.Contains('details/assets-') -or
    !$reports.Contains('__REVIEW_SHARDS__') -or !$reports.Contains('details/review-')) {
    throw 'Gallery/report template structure changed; refusing an incomplete regeneration.'
}
function Script-Json($value) {
    $json = ConvertTo-Json -InputObject $value -Depth 30 -Compress
    return $json.Replace('&','\u0026').Replace('<','\u003c').Replace('>','\u003e').
        Replace([string][char]0x2028,'\u2028').Replace([string][char]0x2029,'\u2029')
}
$html = $html.Replace('__CATALOG__',(Script-Json $bundle.Index))
$reports = $reports.Replace('__REVIEW_SHARDS__',[string]$bundle.ReviewShards.Count)
if (!$GenerateDetails) {
    $html = $html.Replace('details/assets-', $prefix+'details/assets-')
    $reports = $reports.Replace('details/review-', $prefix+'details/review-')
}
foreach ($name in @('assets.json','occurrences.json','review.json')) {
    if ($GenerateDetails -and !(Test-Path -LiteralPath (Join-Path $library $name))) {
        $reports = [regex]::Replace($reports,'<a href="'+[regex]::Escape($name)+'">[^<]+</a>\s*\|?\s*','')
    }
}
if ($GenerateDetails) {
    $reports = $reports.Replace('<nav id="pages">','<p>This private union view exposes CSV manifests and complete on-demand provenance JSON; it does not copy or rebuild PNGs.</p><nav id="pages">')
}
$reports = [regex]::Replace($reports, 'href="([^"]+)"', {
    param($match)
    $link = $match.Groups[1].Value
    if ($link -eq 'gallery.html' -or ($GenerateDetails -and $link.StartsWith('details/'))) { return $match.Value }
    return 'href="' + $prefix + $link + '"'
})
foreach ($input in $inputs) {
    if ((Get-FileHash -LiteralPath $input.Path -Algorithm SHA256).Hash -cne $input.SHA256) {
        throw "Original library input changed while indexing: $($input.Path)"
    }
}
[IO.Directory]::CreateDirectory($output) | Out-Null
[IO.File]::WriteAllText("$output\gallery.html", $html, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText("$output\reports.html", $reports, [Text.UTF8Encoding]::new($false))
if ($GenerateDetails) {
    [IO.Directory]::CreateDirectory("$output\details") | Out-Null
    for ($i=0; $i -lt $bundle.Shards.Count; $i++) {
        $script = 'window.dqixDetails('+ $i + ',' + (Script-Json $bundle.Shards[$i]) + ');'
        [IO.File]::WriteAllText((Join-Path $output ("details\assets-{0:D4}.js" -f $i)),$script,[Text.UTF8Encoding]::new($false))
    }
    for ($i=0; $i -lt $bundle.ReviewShards.Count; $i++) {
        $script = 'window.dqixReview('+ $i + ',' + (Script-Json @($bundle.ReviewShards[$i])) + ');'
        [IO.File]::WriteAllText((Join-Path $output ("details\review-{0:D4}.js" -f $i)),$script,[Text.UTF8Encoding]::new($false))
    }
    @{SchemaVersion=2;AssetShardCount=$bundle.Shards.Count;AssetsPerShard=100;ReviewShardCount=$bundle.ReviewShards.Count;ReviewRowsPerShard=500} |
        ConvertTo-Json | Set-Content -LiteralPath "$output\details\manifest.json" -Encoding UTF8
}
$clock.Stop()
$before = 0
if ($BaselineGalleryPath) { $before=(Get-Item -LiteralPath $BaselineGalleryPath).Length }
elseif (Test-Path -LiteralPath "$library\gallery.html") { $before=(Get-Item -LiteralPath "$library\gallery.html").Length }
$after = (Get-Item -LiteralPath "$output\gallery.html").Length
$reduction = $null
if ($before -gt 0) { $reduction=[Math]::Round((1-$after/$before)*100,2) }
$result = [ordered]@{
    SchemaVersion=1; Status='complete'; LibraryDirectory=$library; Gallery="$output\gallery.html"
    CanonicalAssets=$assets.Count; SourceOccurrences=$occurrences.Count; ReviewRows=$reviews.Count
    OriginalGalleryBytes=$before; CompactGalleryBytes=$after
    StartupBytesReductionPercent=$reduction
    GenerationSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,3)
    ImagesRebuilt=$false; ProvenanceRewritten=$false
    NewProvenanceShardsGenerated=[bool]$GenerateDetails
    PublicPublicationAuthorized=$false; PublicationPerformed=$false; OriginalInputs=$inputs
    Note='Keep the source library/manifests and referenced PNG directories in place. Private view generation does not copy PNGs or rewrite original provenance.'
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$output\private-gallery.json" -Encoding UTF8
$result | Format-List
