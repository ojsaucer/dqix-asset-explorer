[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [string[]]$Models = @('T00GDS01','ev155000800','s106','eb0000','B01M1601','S04M0003'),
    [string]$TEXTUREExportRoot
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
if (!('DqixGltfExport' -as [type])) { & (Join-Path $root 'scripts\CompileAll2.ps1') 6>$null }
$Workspace = (Resolve-Path -LiteralPath $Workspace).Path
if (!$TEXTUREExportRoot) { $TEXTUREExportRoot = Join-Path $Workspace 'TEXTURE_EXPORT\assets' }
if (Test-Path -LiteralPath $OutputRoot) {
    if (@(Get-ChildItem -LiteralPath $OutputRoot -Force).Count -gt 0) { throw "OutputRoot must be new or empty: $OutputRoot" }
} else { [void][IO.Directory]::CreateDirectory($OutputRoot) }

$options = [DqixModelOptions]::new()
$options.Workspace = $Workspace
[DqixGltfExport]::Options = $options

function Find-Model([string]$Stem) {
    # Prefer the BMD0 row from the workspace inventory (map models also have an LZ-compressed
    # wrapper and a decoded.nsbmd sibling; the reader needs the BMD0 file).
    $csv = Join-Path $Workspace 'TEXTURE_EXPORT\files.csv'
    if (Test-Path -LiteralPath $csv -PathType Leaf) {
        foreach ($line in [IO.File]::ReadLines($csv)) {
            if ($line -notmatch ('> ' + [regex]::Escape($Stem) + '\.nsbmd') -or $line -notmatch '"BMD0"') { continue }
            $match = [regex]::Match($line, '"([^"]*\\TEXTURE_EXPORT\\[^"]*)"')
            if (!$match.Success) { continue }
            $value = $match.Groups[1].Value
            $index = $value.IndexOf('TEXTURE_EXPORT\')
            $candidate = Join-Path $Workspace $value.Substring($index)
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { return Get-Item -LiteralPath $candidate }
        }
    }
    $hits = @(Get-ChildItem -LiteralPath $TEXTUREExportRoot -Recurse -File -Filter ($Stem + '.nsbmd') -ErrorAction Stop | Sort-Object FullName)
    foreach ($hit in $hits) {
        $head = New-Object byte[] 4
        $stream = [IO.File]::OpenRead($hit.FullName)
        try { $null = $stream.Read($head, 0, 4) } finally { $stream.Dispose() }
        if ([Text.Encoding]::ASCII.GetString($head) -ceq 'BMD0') { return $hit }
    }
    if ($hits.Count -eq 0) { throw "No $Stem.nsbmd under $TEXTUREExportRoot" }
    throw "Only a compressed wrapper was found for $Stem.nsbmd; no decoded BMD0 row in files.csv"
}

$report = [ordered]@{ workspace = $Workspace; blender = 'Blender 5.3.1'; exportedAt = [DateTime]::UtcNow.ToString('o'); models = @() }
foreach ($stem in $Models) {
    $path = Find-Model $stem
    $clip = Join-Path $path.DirectoryName ($stem + '.nsbca')
    if (!(Test-Path -LiteralPath $clip -PathType Leaf)) { $clip = $null }
    $entry = [ordered]@{
        name = $stem; source = $path.FullName; sourceBytes = $path.Length
        sourceSha256 = (Get-FileHash -LiteralPath $path.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        clip = $clip; clipSha256 = if ($clip) { (Get-FileHash -LiteralPath $clip -Algorithm SHA256).Hash.ToLowerInvariant() } else { $null }
        obj = $null; gltf = $null; glb = $null
    }
    $objDir = Join-Path $OutputRoot ($stem + '-obj')
    $objSummary = [DqixNsbmdExport]::Export($path.FullName, $objDir, $Workspace, $null, [Threading.CancellationToken]::None)
    $entry.obj = [ordered]@{
        summary = $objSummary
        files = @(Get-ChildItem -LiteralPath $objDir -File | Sort-Object Name | ForEach-Object { [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() } })
    }
    $gltfDir = Join-Path $OutputRoot ($stem + '-gltf')
    $gltf = [DqixGltfExport]::Export($path.FullName, $clip, $gltfDir)
    $entry.gltf = [ordered]@{
        summary = $gltf.Summary; nodes = $gltf.Nodes; meshes = $gltf.Meshes; skins = $gltf.Skins; joints = $gltf.Joints
        vertices = $gltf.Vertices; triangles = $gltf.Triangles; images = $gltf.Images; materials = $gltf.Materials
        texturedMeshes = $gltf.TexturedMeshes; untexturedMeshes = $gltf.UntexturedMeshes
        animations = $gltf.Animations; animationChannels = $gltf.AnimationChannels; skippedChannels = $gltf.SkippedChannels
        files = @(Get-ChildItem -LiteralPath $gltfDir -File | Sort-Object Name | ForEach-Object { [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() } })
    }
    $glbDir = Join-Path $OutputRoot ($stem + '-glb')
    $glb = [DqixGltfExport]::ExportGlb($path.FullName, $clip, $glbDir)
    $entry.glb = [ordered]@{
        summary = $glb.Summary; nodes = $glb.Nodes; meshes = $glb.Meshes; skins = $glb.Skins; joints = $glb.Joints
        vertices = $glb.Vertices; triangles = $glb.Triangles; images = $glb.Images; materials = $glb.Materials
        texturedMeshes = $glb.TexturedMeshes; untexturedMeshes = $glb.UntexturedMeshes
        animations = $glb.Animations; animationChannels = $glb.AnimationChannels; skippedChannels = $glb.SkippedChannels
        glbPath = $glb.GlbPath; glbBytes = $glb.GlbBytes
        files = @(Get-ChildItem -LiteralPath $glbDir -File | Sort-Object Name | ForEach-Object { [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() } })
    }
    $report.models += $entry
    Write-Host ("EXPORTED {0}: OBJ [{1}] | glTF [{2}] | GLB [{3}]" -f $stem, $objSummary, $gltf.Summary, $glb.Summary)
}
$reportPath = Join-Path $OutputRoot 'samples.json'
[IO.File]::WriteAllText($reportPath, ($report | ConvertTo-Json -Depth 8))
Write-Host "REPORT $reportPath"
