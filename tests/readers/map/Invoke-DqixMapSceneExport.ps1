# Batch driver for the assembled glTF map scene export (DqixMapGeometryExport.ExportScene, -MapScene).
#
# Two run modes:
#   -Exe <DQIXAssetExplorer.exe built from a commit that contains -MapScene>
#   -InProcess   (loads the helper sources in this checkout; no exe build needed)
#
# Inputs:
#   -Workspace <prepared workspace root or prepared build folder with UNPACKED/data/data/map>
#   -Areas "C01M14,F02,..."  default six representative areas; or -AllManifest for all 669 surveyed areas
#   -Out <folder; per-area scenes go to <Out>/areas/<area>, results to <Out>/results/<area>.json>
#   Optional -NoCollision, -ManifestPath, -ShardIndex/-ShardCount (in-process parallelism),
#   -Resume (skip areas whose result JSON already exists), -MergeOnly (build CSV + summary only).
#
# Writes <Out>/map-scene-export.csv and <Out>/map-scene-export-summary.json (deterministic order
# and hashes; the Seconds column is a runtime measurement and is excluded from the digest).
# Never writes the workspace sources or the source archives.
[CmdletBinding()]
param(
    [string]$Exe,
    [string]$Workspace,
    [string]$Areas = 'C01M14,F02,B01M05,S03,D17M03,D13M02',
    [Parameter(Mandatory = $true)][string]$Out,
    [switch]$NoCollision,
    [switch]$InProcess,
    [switch]$AllManifest,
    [string]$ManifestPath,
    [int]$ShardIndex = 0,
    [int]$ShardCount = 1,
    [switch]$Resume,
    [switch]$MergeOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($ShardCount -lt 1 -or $ShardIndex -lt 0 -or $ShardIndex -ge $ShardCount) { throw 'Need 0 <= ShardIndex < ShardCount.' }
$outRoot = [IO.Path]::GetFullPath($Out)
$resultsDir = Join-Path $outRoot 'results'
$areasDir = Join-Path $outRoot 'areas'
if (!$MergeOnly) {
    if ([string]::IsNullOrWhiteSpace($Workspace)) { throw 'Pass -Workspace <prepared workspace or build>.' }
    if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
    if (!$InProcess -and [string]::IsNullOrWhiteSpace($Exe)) { throw 'Pass -Exe <path> or -InProcess.' }
    if (!$InProcess -and !(Test-Path -LiteralPath $Exe -PathType Leaf)) { throw "Executable not found: $Exe" }
    $repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
    . (Join-Path $repo 'scripts\Initialize-DqixSymbolsHelpers.ps1')
    $mapTree = [DqixAreaScenes]::MapFolder($Workspace)
    $buildDir = Split-Path (Split-Path (Split-Path (Split-Path $mapTree)))
    [void][IO.Directory]::CreateDirectory($resultsDir)
    [void][IO.Directory]::CreateDirectory($areasDir)
}
if ($MergeOnly) {
    # No helper load needed for the merge.
    $outRoot = [IO.Path]::GetFullPath($Out)
    $resultsDir = Join-Path $outRoot 'results'
} else {
    if ([string]::IsNullOrWhiteSpace($ManifestPath)) {
        $candidate = Join-Path $buildDir 'AREA_MODEL_MANIFEST\dqix-area-model-manifest.json'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $ManifestPath = $candidate }
    }
}

function Get-Sha256Lower([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-ManifestLookup([string]$Path) {
    $lookup = @{}
    if ($Path -and (Test-Path -LiteralPath $Path -PathType Leaf)) {
        $manifest = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
        foreach ($entry in @($manifest.Areas)) {
            $lookup[[string]$entry.Area] = $entry
        }
    }
    return $lookup
}

function Normalize-Error([string]$Message) {
    if ([string]::IsNullOrEmpty($Message)) { return '' }
    $m = ($Message -replace "`r|`n", ' ').Trim()
    $pattern = '^Exception calling "[^"]+" with "\d+" argument\(s\): "(.+?)"(?: \1)?$'
    if ($m -match $pattern) { return $Matches[1].Trim() }
    return $m
}

function Get-ErrorCause([string]$Error) {
    $e = Normalize-Error $Error
    if ([string]::IsNullOrEmpty($e)) { return '' }
    if ($e -match 'Missing BMBL shared texture bank:') { return 'missing-shared-texture-bank' }
    if ($e -match 'The BMDJ record') { return 'bmdj-record' }
    if ($e -match 'Missing BMBL') { return 'missing-bmbl' }
    if ($e -match 'No supported visible model geometry') { return 'no-visible-model-geometry' }
    if ($e -match 'The map decoded no visible model geometry') { return 'no-visible-model-geometry' }
    if ($e -match 'geometry limit|Assembled scene geometry limit|texture memory limit') { return 'scene-limit' }
    if ($e -match 'Missing/ambiguous scene-scoped texture or palette') { return 'missing-texture-or-palette' }
    if ($e -match 'startup-bound') { return 'helper-binding' }
    if ($e -match 'already holds') { return 'destination-exists' }
    if ($e -match 'not finite|does not exist|No BMBL companion|No such file') { return 'missing-file' }
    return 'other'
}

function New-FailureResult([string]$Area, $ManifestEntry, [string]$Message, [double]$Seconds, [bool]$ExpectedBlocked) {
    $supported = $null
    $blockers = @()
    if ($null -ne $ManifestEntry) {
        $supported = [bool]$ManifestEntry.Supported
        $blockers = @($ManifestEntry.Blockers)
    }
    $clean = Normalize-Error $Message
    return [ordered]@{
        Area = $Area; ManifestSupported = $supported; ManifestBlockers = $blockers; ExpectedBlocked = $ExpectedBlocked
        Status = 'fail'; Error = $clean; Cause = (Get-ErrorCause $clean); Seconds = [Math]::Round($Seconds, 2)
        ReportPath = ''; GltfPath = ''; ReportSHA256 = ''; GltfSHA256 = ''; BinSHA256 = ''; SceneBytes = 0
        Nodes = 0; Meshes = 0; Materials = 0; Images = 0; Textures = 0
        ModelParts = 0; ModelVertices = 0; ModelTriangles = 0
        CollisionNodes = 0; CollisionParts = 0; CollisionTriangles = 0
        MissingComponents = 0; MissingMarkers = 0; OmittedRotations = 0; Missing = @()
    }
}

function Test-ExpectedBlocked($ManifestEntry, [string]$Message) {
    if ($null -eq $ManifestEntry -or [bool]$ManifestEntry.Supported) { return $false }
    foreach ($b in @($ManifestEntry.Blockers)) {
        if ([string]::IsNullOrWhiteSpace([string]$b)) { continue }
        if ($Message.IndexOf(([string]$b).Trim(), [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
    }
    return $false
}

function Get-ResultFromReport([string]$Area, $ManifestEntry, [string]$Dest, [double]$Seconds) {
    $supported = $null; $blockers = @()
    if ($null -ne $ManifestEntry) { $supported = [bool]$ManifestEntry.Supported; $blockers = @($ManifestEntry.Blockers) }
    $reportPath = Join-Path $Dest ($Area + '.scene.json')
    $gltfPath = Join-Path $Dest ($Area + '.gltf')
    $binPath = Join-Path $Dest ($Area + '.bin')
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    $missing = @()
    foreach ($m in @($report.Missing)) {
        $missing += [ordered]@{ Kind = [string]$m.Kind; Name = [string]$m.Name; Model = [string]$m.Model; Material = [string]$m.Material; Texture = [string]$m.Texture; PlacementKey = [int]$m.PlacementKey; Marker = [bool]$m.Marker; Detail = [string]$m.Detail }
    }
    $bytes = 0
    foreach ($f in [IO.Directory]::GetFiles($Dest, '*', [IO.SearchOption]::AllDirectories)) { $bytes += (New-Object IO.FileInfo($f)).Length }
    $status = if ([int]$report.Counts.MissingComponents -gt 0) { 'pass-missing' } else { 'pass' }
    return [ordered]@{
        Area = $Area; ManifestSupported = $supported; ManifestBlockers = $blockers; ExpectedBlocked = $false
        Status = $status; Error = ''; Cause = ''; Seconds = [Math]::Round($Seconds, 2)
        ReportPath = $reportPath; GltfPath = $gltfPath
        ReportSHA256 = (Get-Sha256Lower $reportPath); GltfSHA256 = (Get-Sha256Lower $gltfPath); BinSHA256 = (Get-Sha256Lower $binPath)
        SceneBytes = $bytes
        Nodes = [int]$report.Counts.Nodes; Meshes = [int]$report.Counts.Meshes; Materials = [int]$report.Counts.Materials
        Images = [int]$report.Counts.Images; Textures = [int]$report.Counts.Textures
        ModelParts = [int]$report.Counts.ModelParts; ModelVertices = [int]$report.Counts.ModelVertices; ModelTriangles = [int]$report.Counts.ModelTriangles
        CollisionNodes = [int]$report.Counts.CollisionNodes; CollisionParts = [int]$report.Counts.CollisionParts; CollisionTriangles = [int]$report.Counts.CollisionTriangles
        MissingComponents = [int]$report.Counts.MissingComponents; MissingMarkers = [int]$report.Counts.MissingMarkers; OmittedRotations = [int]$report.Counts.OmittedRotations
        Missing = $missing
    }
}

if (!$MergeOnly) {
    $manifestLookup = Get-ManifestLookup $ManifestPath
    $names = New-Object System.Collections.Generic.List[string]
    if ($AllManifest) {
        if (!$ManifestPath -or !(Test-Path -LiteralPath $ManifestPath -PathType Leaf)) { throw 'AllManifest needs the area manifest (pass -ManifestPath).' }
        foreach ($entry in $manifestLookup.Keys) { $names.Add([string]$entry) }
    } else {
        foreach ($a in ($Areas -split ',')) { $a = $a.Trim(); if ($a) { $names.Add($a) } }
    }
    $sorted = @($names | Sort-Object @{ Expression = { $_.ToLowerInvariant() } }, @{ Expression = { $_ } } -Unique)
    $selected = New-Object System.Collections.Generic.List[string]
    for ($i = 0; $i -lt $sorted.Count; $i++) { if (($i % $ShardCount) -eq $ShardIndex) { $selected.Add($sorted[$i]) } }

    if ($InProcess) {
        $scratch = Join-Path $buildDir ('Staging\area-scene-batch-' + [Guid]::NewGuid().ToString('N'))
        [void][IO.Directory]::CreateDirectory($scratch)
        $options = [DqixModelOptions]::new()
        $options.Workspace = $buildDir; $options.CodeDirectory = $repo; $options.CacheDirectory = Join-Path $scratch 'cache'
        foreach ($name in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) {
            $options.HelperHashes.Add($name, (Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $repo $name) -PathType Leaf) { Join-Path $repo $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $repo ('src\DqixDesktop\' + $name) } ) }))).Hash)
        }
        $token = [Threading.CancellationToken]::None
    }
    Write-Host ("batch shard {0}/{1}: {2} area(s), inProcess={3}, out={4}" -f $ShardIndex, $ShardCount, $selected.Count, $InProcess, $outRoot)
    $done = 0
    try {
        foreach ($area in $selected) {
            $resultPath = Join-Path $resultsDir ($area + '.json')
            $dest = Join-Path $areasDir $area
            $entry = $null; if ($manifestLookup.ContainsKey($area)) { $entry = $manifestLookup[$area] }
            if ($Resume -and (Test-Path -LiteralPath $resultPath -PathType Leaf)) { $done++; continue }
            $watch = [Diagnostics.Stopwatch]::StartNew()
            $result = $null
            try {
                if (Test-Path -LiteralPath $dest) { throw "Destination already exists: $dest" }
                if ($InProcess) {
                    [void][DqixMapGeometryExport]::ExportScene($options, $area, $dest, $token, (-not $NoCollision))
                } else {
                    $stdout = Join-Path $resultsDir ($area + '.out.txt')
                    $stderr = Join-Path $resultsDir ($area + '.err.txt')
                    $arguments = @('-MapScene', $area, '-Workspace', ('"' + $Workspace + '"'), '-Out', ('"' + $dest + '"'))
                    if ($NoCollision) { $arguments += '-NoCollision' }
                    $started = Start-Process -FilePath $Exe -Wait -PassThru -WindowStyle Hidden -ArgumentList $arguments -RedirectStandardOutput $stdout -RedirectStandardError $stderr
                    if ($started.ExitCode -ne 0) {
                        $text = @((Get-Content -LiteralPath $stdout -ErrorAction SilentlyContinue), (Get-Content -LiteralPath $stderr -ErrorAction SilentlyContinue)) -join ' '
                        throw ("exporter exit {0}: {1}" -f $started.ExitCode, $text.Trim())
                    }
                    Remove-Item -LiteralPath $stdout, $stderr -Force -ErrorAction SilentlyContinue
                }
                $watch.Stop()
                $result = Get-ResultFromReport $area $entry $dest $watch.Elapsed.TotalSeconds
            } catch {
                $watch.Stop()
                $message = $_.Exception.Message
                if ($_.Exception.InnerException -and !$InProcess) { $message = $message + ' ' + $_.Exception.InnerException.Message }
                elseif ($_.Exception.InnerException -and $_.Exception.InnerException.Message) { $message = $_.Exception.InnerException.Message }
                $result = New-FailureResult $area $entry $message $watch.Elapsed.TotalSeconds (Test-ExpectedBlocked $entry $message)
            }
            $jsonText = ($result | ConvertTo-Json -Depth 6)
            $tmp = Join-Path $resultsDir ($area + '.json.tmp')
            [IO.File]::WriteAllText($tmp, $jsonText, (New-Object System.Text.UTF8Encoding($false)))
            if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath -Force }
            Move-Item -LiteralPath $tmp -Destination $resultPath
            $done++
            Write-Host ("[{0}/{1}] {2} {3} {4:n1}s parts={5} nodes={6} missing={7} markers={8} {9}" -f $done, $selected.Count, $area, $result.Status, $result.Seconds, $result.ModelParts, $result.Nodes, $result.MissingComponents, $result.MissingMarkers, $result.Error)
        }
    } finally {
        if ($InProcess -and (Test-Path -LiteralPath $scratch)) { Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

if ($MergeOnly -or $ShardCount -eq 1) {
    $files = @(Get-ChildItem -LiteralPath $resultsDir -Filter '*.json' -File | Sort-Object Name)
    if ($files.Count -eq 0) { throw "No result JSON files found in $resultsDir" }
    $rows = @()
    foreach ($file in $files) { $rows += [pscustomobject](Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json) }
    $rows = @($rows | Sort-Object @{ Expression = { $_.Area.ToLowerInvariant() } }, @{ Expression = { $_.Area } })
    function CsvField([object]$Value) {
        $s = if ($null -eq $Value) { '' } else { [string]$Value }
        if ($s.IndexOfAny([char[]]@(',', '"', "`r", "`n")) -ge 0) { return '"' + $s.Replace('"', '""') + '"' }
        return $s
    }
    $columns = @('Area','ManifestSupported','ExpectedBlocked','Status','Cause','Error','Seconds','Nodes','Meshes','Materials','Images','Textures','ModelParts','ModelVertices','ModelTriangles','CollisionNodes','CollisionParts','CollisionTriangles','MissingComponents','MissingMarkers','MissingSummary','OmittedRotations','SceneBytes','ReportSHA256','GltfSHA256','BinSHA256','ReportPath')
    $csv = New-Object System.Text.StringBuilder
    [void]$csv.Append((($columns | ForEach-Object { CsvField $_ }) -join ',')).Append("`r`n")
    $digest = New-Object System.Text.StringBuilder
    $statusCounts = @{}; $missingByKind = @{}; $failureAreas = @{}
    $missingList = New-Object System.Collections.Generic.List[object]
    foreach ($r in $rows) {
        $errorText = if ($r.Status -eq 'fail') { Normalize-Error ([string]$r.Error) } else { '' }
        $cause = if ($r.Status -eq 'fail') { Get-ErrorCause $errorText } else { '' }
        $missingSummary = (@($r.Missing | ForEach-Object { [string]$_.Kind + ':' + [string]$_.Name }) -join ';')
        $vals = @($r.Area, $r.ManifestSupported, $r.ExpectedBlocked, $r.Status, $cause, $errorText, $r.Seconds, $r.Nodes, $r.Meshes, $r.Materials, $r.Images, $r.Textures, $r.ModelParts, $r.ModelVertices, $r.ModelTriangles, $r.CollisionNodes, $r.CollisionParts, $r.CollisionTriangles, $r.MissingComponents, $r.MissingMarkers, $missingSummary, $r.OmittedRotations, $r.SceneBytes, $r.ReportSHA256, $r.GltfSHA256, $r.BinSHA256, $r.ReportPath)
        [void]$csv.Append((($vals | ForEach-Object { CsvField $_ }) -join ',')).Append("`r`n")
        if (!$statusCounts.ContainsKey([string]$r.Status)) { $statusCounts[[string]$r.Status] = 0 }
        $statusCounts[[string]$r.Status] = [int]$statusCounts[[string]$r.Status] + 1
        if ($r.Status -eq 'fail') {
            if (!$failureAreas.ContainsKey($cause)) { $failureAreas[$cause] = New-Object System.Collections.Generic.List[string] }
            $failureAreas[$cause].Add([string]$r.Area)
        }
        foreach ($m in @($r.Missing)) {
            $kind = [string]$m.Kind
            if (!$missingByKind.ContainsKey($kind)) { $missingByKind[$kind] = 0 }
            $missingByKind[$kind] = [int]$missingByKind[$kind] + 1
            $missingList.Add([ordered]@{ Area = $r.Area; Kind = $kind; Name = $m.Name; Model = $m.Model; Material = $m.Material; Texture = $m.Texture; PlacementKey = $m.PlacementKey; Marker = $m.Marker; Detail = $m.Detail })
        }
        [void]$digest.Append((($r.Area, $r.ManifestSupported, $r.ExpectedBlocked, $r.Status, $cause, $errorText, $r.Nodes, $r.Meshes, $r.Materials, $r.Images, $r.ModelParts, $r.ModelVertices, $r.ModelTriangles, $r.CollisionNodes, $r.CollisionTriangles, $r.MissingComponents, $r.MissingMarkers, $missingSummary, $r.OmittedRotations, $r.ReportSHA256, $r.GltfSHA256, $r.BinSHA256) -join '|')).Append("`n")
    }
    $csvPath = Join-Path $outRoot 'map-scene-export.csv'
    $csvText = $csv.ToString()
    [IO.File]::WriteAllText($csvPath, $csvText, (New-Object System.Text.UTF8Encoding($false)))
    $sha = [Security.Cryptography.SHA256]::Create()
    $digestHex = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($digest.ToString())))).Replace('-', '').ToLowerInvariant()
    $csvHash = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($csvText)))).Replace('-', '').ToLowerInvariant()
    $sha.Dispose()
    $supportedCount = @($rows | Where-Object { $_.ManifestSupported -eq $true }).Count
    $blockedCount = @($rows | Where-Object { $_.ManifestSupported -eq $false }).Count
    $supportedFails = @($rows | Where-Object { $_.Status -eq 'fail' -and $_.ManifestSupported -eq $true }).Count
    $blockedFails = @($rows | Where-Object { $_.Status -eq 'fail' -and $_.ManifestSupported -eq $false }).Count
    $blockedUnexpected = @($rows | Where-Object { $_.Status -eq 'fail' -and $_.ManifestSupported -eq $false -and !$_.ExpectedBlocked }).Count
    $manifestHash = if ($ManifestPath -and (Test-Path -LiteralPath $ManifestPath -PathType Leaf)) { Get-Sha256Lower $ManifestPath } else { '' }
    $summary = [ordered]@{
        SchemaVersion = 1; Kind = 'dqix-map-scene-batch-1'
        AreaCount = $rows.Count; Supported = $supportedCount; Blocked = $blockedCount
        StatusCounts = $statusCounts
        SupportedFailures = $supportedFails; BlockedFailures = $blockedFails; BlockedUnexpectedError = $blockedUnexpected
        MissingComponents = [int](@($rows | Measure-Object -Property MissingComponents -Sum).Sum)
        MissingMarkers = [int](@($rows | Measure-Object -Property MissingMarkers -Sum).Sum)
        MissingByKind = $missingByKind
        FailureCauses = @($failureAreas.Keys | Sort-Object | ForEach-Object { [ordered]@{ Cause = $_; Count = $failureAreas[$_].Count; Areas = @($failureAreas[$_] | Sort-Object) } })
        DeterministicDigestSHA256 = $digestHex
        CsvSHA256 = $csvHash
        ManifestPath = [string]$ManifestPath; ManifestSHA256 = $manifestHash
        TotalModelParts = [int](@($rows | Measure-Object -Property ModelParts -Sum).Sum)
        TotalModelVertices = [int](@($rows | Measure-Object -Property ModelVertices -Sum).Sum)
        TotalModelTriangles = [int](@($rows | Measure-Object -Property ModelTriangles -Sum).Sum)
        TotalCollisionNodes = [int](@($rows | Measure-Object -Property CollisionNodes -Sum).Sum)
        TotalCollisionTriangles = [int](@($rows | Measure-Object -Property CollisionTriangles -Sum).Sum)
        TotalImages = [int](@($rows | Measure-Object -Property Images -Sum).Sum)
        TotalSceneBytes = [int64](@($rows | Measure-Object -Property SceneBytes -Sum).Sum)
        Missing = @($missingList | Sort-Object @{ Expression = { $_.Area.ToLowerInvariant() } }, @{ Expression = { $_.Kind } }, @{ Expression = { $_.Name } }, @{ Expression = { $_.PlacementKey } })
    }
    $summaryPath = Join-Path $outRoot 'map-scene-export-summary.json'
    [IO.File]::WriteAllText($summaryPath, ($summary | ConvertTo-Json -Depth 8), (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ("Merged {0} area(s): pass={1} pass-missing={2} fail={3} (supported fails={4}, blocked fails={5}, blocked unexpected error={6})." -f $rows.Count, [int]$statusCounts['pass'], [int]$statusCounts['pass-missing'], [int]$statusCounts['fail'], $supportedFails, $blockedFails, $blockedUnexpected)
    Write-Host ("CSV: {0} (SHA256 {1})" -f $csvPath, $csvHash)
    Write-Host ("Summary: {0} (digest {1})" -f $summaryPath, $digestHex)
    if ($supportedFails -gt 0) { exit 1 }
}
