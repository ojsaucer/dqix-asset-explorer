[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$ContextListPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if (!(Test-Path -LiteralPath $CheckpointPath -PathType Leaf)) { throw "Checkpoint does not exist: $CheckpointPath" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($output.StartsWith('\\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputDirectory must be a local drive.' }
[IO.Directory]::CreateDirectory($output) | Out-Null
$run = Join-Path $output ('run-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$token = [Threading.CancellationToken]::None
$startup = $null; $library = $null
try {
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $checkpointBuild = Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    if (![IO.Path]::IsPathRooted([string]$checkpoint.DataWorkspace)) { $checkpoint.DataWorkspace = [IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.DataWorkspace))) }
    if (![IO.Path]::IsPathRooted([string]$checkpoint.ManifestDirectory)) { $checkpoint.ManifestDirectory = [IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.ManifestDirectory))) }
    if ($checkpoint.PSObject.Properties['ResourcePackages']) { $checkpoint.PSObject.Properties.Remove('ResourcePackages') }
    $startupCheckpoint = Join-Path $run 'viewer-checkpoint.json'
    $checkpoint | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
    $startup = & (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint `
        -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) `
        -CancellationToken $token
    $library = $startup.Library
    $options = $library.ModelOptions
    $options.CacheDirectory = 'VIEWER_USER_DATA\model-cache'
    $options.ConverterPath = Join-Path $run 'apicula-not-installed.exe'
    $resources = [DqixModelResources]::new($library, $options)
    $index = $resources.BuildIndex($token, $null)
    $contexts = @()
    if ($ContextListPath) {
        if (!(Test-Path -LiteralPath $ContextListPath -PathType Leaf)) { throw "Context list does not exist: $ContextListPath" }
        $saved = Get-Content -LiteralPath $ContextListPath -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($entry in $saved.contexts) {
            $match = $index.Contexts | Where-Object { $_.NativePath -eq [string]$entry.nativePath -and $_.NativeSHA256 -eq [string]$entry.nativeSha256 } | Select-Object -First 1
            if (!$match) { throw "Saved context no longer resolves exactly: $($entry.nativePath)" }
            $contexts += [pscustomobject]@{ category=[string]$entry.category; context=$match }
        }
    } else {
        $available = @($index.Contexts | Where-Object { $_.NativePath -and (Test-Path -LiteralPath $_.NativePath -PathType Leaf) -and !$_.IndexError })
        $sourceOf = { param($c) (([string]$c.Source) + ' ' + [string]$c.NativePath).ToLowerInvariant() }
        $spread = { param($items, [int]$count)
            $sorted = @($items | Sort-Object NativePath,NativeSHA256)
            if ($sorted.Count -lt $count) { throw "Need $count candidates but only $($sorted.Count) are available." }
            $picked = @()
            for ($i=0; $i -lt $count; $i++) {
                $at = if ($count -eq 1) { [int][Math]::Floor(($sorted.Count-1)/2) } else { [int][Math]::Floor($i * ($sorted.Count-1) / ($count-1)) }
                $picked += $sorted[$at]
            }
            return ,$picked
        }
        $monsterPool = @($available | Where-Object { (& $sourceOf $_) -match '\.mon(?:\s|$|>)' -or (& $sourceOf $_) -match 'enemy\.gp2' })
        foreach ($c in (& $spread $monsterPool 40)) { $contexts += [pscustomobject]@{ category='monster'; context=$c } }
        foreach ($code in @('chara_pd','chara_pc')) {
            $pool = @($available | Where-Object { (& $sourceOf $_).Contains($code) })
            foreach ($c in (& $spread $pool 5)) { $contexts += [pscustomobject]@{ category=$code; context=$c } }
        }
        $used = @($contexts | ForEach-Object { $_.context.NativePath })
        $mapPool = @($available | Where-Object {
            $s = & $sourceOf $_
            !$used.Contains($_.NativePath) -and $_.Animations.Count -gt 0 -and
            $s -match '(?:field|map|area|zone|ambl|amdj)'
        })
        foreach ($c in (& $spread $mapPool 10)) { $contexts += [pscustomobject]@{ category='map-object'; context=$c } }
        if ($contexts.Count -ne 60) { throw "Sample assembly produced $($contexts.Count) contexts, expected 60." }
        $list = [ordered]@{ schemaVersion=1; selection='40 spread .mon/enemy package models, 5 chara_pd, 5 chara_pc, 10 animated map/area contexts'; contexts=@($contexts | ForEach-Object { [ordered]@{ category=$_.category; nativePath=$_.context.NativePath; nativeSha256=$_.context.NativeSHA256; source=$_.context.Source } }) }
        $list | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'native-skin-contexts.json') -Encoding UTF8
        $ContextListPath = Join-Path $output 'native-skin-contexts.json'
    }

    if ($contexts.Count -ne 60) { throw "Resolved context list has $($contexts.Count) entries, expected 60." }
    Write-Output ("Resolved {0} contexts. Apicula path absent: {1}" -f $contexts.Count, !(Test-Path -LiteralPath $options.ConverterPath))
    $rows = [Collections.Generic.List[object]]::new()
    $ordinal = 0
    foreach ($entry in $contexts) {
        $ordinal++
        $c = $entry.context
        $cache = Join-Path $run ('native-' + $ordinal.ToString('D2'))
        $nativeLoaded = $false; $skin = $false; $clips = 0; $movement = 0.0; $moveClip = $null; $refusal = $null
        try {
            $result = $resources.LoadNative($c, $cache, $token, $null)
            $nativeLoaded = $result -and $result.Mesh -and $result.Mesh.Vertices -gt 0 -and $result.Mesh.Triangles -gt 0
            if (!$nativeLoaded) { throw 'Native loader returned no drawable mesh.' }
            $mesh = $result.Mesh
            $skin = [DqixModelSkin]::Supported($mesh)
            $clips = $mesh.Clips.Count
            if ($skin) {
                for ($ci=0; $ci -lt $mesh.Clips.Count; $ci++) {
                    $clip = $mesh.Clips[$ci]
                    $frames = [DqixModelSkin]::Frames($clip); $rate = [DqixModelSkin]::SampleRate($clip)
                    if ($frames -lt 2 -or $rate -le 0) { continue }
                    $end = ($frames - 1) / $rate
                    [DqixModelSkin]::Pose($mesh, $ci, 0.0)
                    $a = @($mesh.Parts[0].Positions)
                    [DqixModelSkin]::Pose($mesh, $ci, $end)
                    $b = @($mesh.Parts[0].Positions)
                    $max = 0.0
                    for ($v=0; $v -lt [Math]::Min($a.Count,$b.Count); $v++) {
                        $dx=$b[$v].X-$a[$v].X; $dy=$b[$v].Y-$a[$v].Y; $dz=$b[$v].Z-$a[$v].Z
                        $d=[Math]::Sqrt($dx*$dx+$dy*$dy+$dz*$dz); if ($d -gt $max) { $max=$d }
                    }
                    if ($max -gt $movement) { $movement=$max; $moveClip=$clip.Name }
                }
            }
        } catch {
            $refusal = $_.Exception.GetBaseException().Message
            if ($refusal -match 'no render-script draws') {
                try {
                    $rawModel = [DqixNsbmd]::ReadGeometry([IO.File]::ReadAllBytes($c.NativePath), $c.NativePath)
                    $rawVertices = 0; $rawTriangles = 0
                    foreach ($shape in $rawModel.Shapes) { $rawVertices += $shape.Positions.Count; $rawTriangles += [int]($shape.Triangles.Count / 3) }
                    $refusal += " (decoded nodes=$($rawModel.Nodes.Count), shapes=$($rawModel.Shapes.Count), vertices=$rawVertices, shapeTriangles=$rawTriangles, materials=$($rawModel.Materials.Count), renderDraws=$($rawModel.RenderDraws.Count))"
                } catch { $refusal += ' (diagnostic read failed: ' + $_.Exception.GetBaseException().Message + ')' }
            }
        }
        finally { if (Test-Path -LiteralPath $cache) { Remove-Item -LiteralPath $cache -Recurse -Force } }
        $rows.Add([ordered]@{ ordinal=$ordinal; category=$entry.category; source=$c.Source; nativePath=$c.NativePath; nativeSha256=$c.NativeSHA256; nativeLoad=$nativeLoaded; skinSupported=$skin; clipCount=$clips; maxVertexDisplacement=$movement; movementClip=$moveClip; refusal=$refusal })
        Write-Output ("{0,2}/60 {1,-10} load={2} skin={3} clips={4} displacement={5:0.######} {6}" -f $ordinal,$entry.category,$nativeLoaded,$skin,$clips,$movement,$c.NativePath)
    }
    $refusals = @($rows | Where-Object { !$_.nativeLoad -or !$_.skinSupported -or ($_.clipCount -gt 0 -and $_.maxVertexDisplacement -le 0) })
    $reasonGroups = @($rows | Where-Object { $_.refusal } | Group-Object { if ($_.refusal -match 'nested skin blend') { 'nested blend' } elseif ($_.refusal -match 'conflicting inverse-bind|mixes direct') { 'inverse-bind conflict' } elseif ($_.refusal -match 'skin has no render-script expression') { 'missing render-script skin expression' } elseif ($_.refusal -match 'no render-script draws') { 'no decoded shapes, materials, or render draws' } elseif ($_.refusal -match 'no decoded pixels') { 'native material lacks decoded pixels' } else { 'other: ' + $_.refusal } } | ForEach-Object { [ordered]@{ reason=$_.Name; count=$_.Count } })
    $report = [ordered]@{ schemaVersion=1; result='completed'; sampleCount=$rows.Count; apiculaPathExists=(Test-Path -LiteralPath $options.ConverterPath); contextListPath=$ContextListPath; counts=[ordered]@{ nativeLoad=@($rows | Where-Object nativeLoad).Count; skinSupported=@($rows | Where-Object skinSupported).Count; animationMoves=@($rows | Where-Object { $_.maxVertexDisplacement -gt 0.000001 }).Count; refusals=@($rows | Where-Object refusal).Count }; refusalGroups=$reasonGroups; rows=$rows.ToArray(); outputRoot=$run }
    $reportPath = Join-Path $output ('native-skin-coverage-' + [IO.Path]::GetFileName($run) + '.json')
    $report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $reportPath -Encoding UTF8
    Write-Output ("Counts: native={0}/60 skin={1}/60 moving={2}/60; report={3}" -f $report.counts.nativeLoad,$report.counts.skinSupported,$report.counts.animationMoves,$reportPath)
} finally {
    if ($library -and $library.Catalog) { $library.Catalog.Dispose() }
}
