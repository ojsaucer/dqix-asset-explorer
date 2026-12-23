<#
.SYNOPSIS
Tests exact-copy selection export using fresh scoped synthetic fixtures.
.DESCRIPTION
Leaves assertions.csv, benchmark.csv and reports in TEST_SELECTION\run_<guid>.
Benchmarks 128/512 IDs with 12 aliases each, proving single-pass occurrence
indexing, one hash per unique source per phase, and exact portable output.
Does not modify real libraries, native resources, shared helpers or manifests.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $TestRoot) { . "$PSScriptRoot\DqixTestOutput.ps1"; $TestRoot = Get-DqixTestRoot 'tsel' }
Add-Type -AssemblyName System.Drawing
if (-not ('DqixTextureExport' -as [type])) {
    if ('DqixTextureCatalog' -as [type]) { throw 'Run selection tests in a fresh PowerShell process (catalog and export are compiled together).' }
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureExport.cs'))
}
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
$manifest = Join-Path $run 'library\manifests'
$textures = Join-Path $run 'library\textures\UI'
$sources = Join-Path $run 'sources'
$exports = Join-Path $run 'exports'
foreach ($dir in @($manifest, $textures, $sources, $exports, (Join-Path $run 'native'))) {
    [IO.Directory]::CreateDirectory($dir) | Out-Null
}
$results = New-Object 'System.Collections.Generic.List[object]'
function Assert([string]$name, [bool]$condition) {
    if (-not $condition) { throw "FAIL: $name (artifacts: $run)" }
    $results.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function Make-Png([string]$path, [Drawing.Color]$color) {
    $bitmap = New-Object Drawing.Bitmap(2, 3)
    try {
        for ($y = 0; $y -lt 3; $y++) { for ($x = 0; $x -lt 2; $x++) { $bitmap.SetPixel($x, $y, $color) } }
        $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
}
$png1 = Join-Path $textures 'one.png'
$png2 = Join-Path $textures 'two.png'
Make-Png $png1 ([Drawing.Color]::FromArgb(120, 40, 50, 60))
Make-Png $png2 ([Drawing.Color]::Blue)
$source = Join-Path $sources 'original.bin'
[IO.File]::WriteAllBytes($source, [byte[]]@(1, 2, 3, 4))
$sourceHash = (Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant()
$assets = @(
    [pscustomobject]@{ AssetId = 'a:b'; Path = '..\textures\UI\one.png'; Width = '2'; Height = '3'; PixelHash = [DqixTextureCatalog]::Read($png1).Hash; Category = 'UI'; SourceTexture = 'CON:<bad>?'; SourcePath = $source; SourceSHA256 = $sourceHash; OccurrenceCount = '2'; Extra = "line1`nline2, `"quoted`"" },
    [pscustomobject]@{ AssetId = 'a?b'; Path = '..\textures\UI\two.png'; Width = '2'; Height = '3'; PixelHash = [DqixTextureCatalog]::Read($png2).Hash; Category = 'UI'; SourceTexture = 'CON:<bad>?'; SourcePath = $source; SourceSHA256 = $sourceHash; OccurrenceCount = '1'; Extra = 'accent-é' }
)
$occurrences = @(
    [pscustomobject]@{ AssetId = 'a:b'; Path = $assets[0].Path; CanonicalPath = $assets[0].Path; SourcePath = $source; SourceSHA256 = $sourceHash; Source = 'alias-one'; OriginalId = 'alias1'; Bindings = 'keep-binding'; Extra = "line1`nline2, `"quoted`"" },
    [pscustomobject]@{ AssetId = 'a:b'; CanonicalPath = $assets[0].Path; SourcePath = $source; SourceSHA256 = $sourceHash; Source = 'alias-two'; OriginalId = 'alias2'; Bindings = 'keep-other-binding'; Extra = 'é' },
    [pscustomobject]@{ AssetId = 'a?b'; CanonicalPath = $assets[1].Path; SourcePath = $source; SourceSHA256 = $sourceHash; Source = 'second'; OriginalId = 'alias3'; Bindings = 'keep-third-binding'; Extra = '' }
)
function Save-Manifests {
    $assets | Export-Csv -LiteralPath (Join-Path $manifest 'assets.csv') -NoTypeInformation -Encoding UTF8
    $occurrences | Export-Csv -LiteralPath (Join-Path $manifest 'occurrences.csv') -NoTypeInformation -Encoding UTF8
}
function Export-Selection([string[]]$ids = @('a:b', 'a?b'), [string]$parent = $exports, $progress = $null, $cancel = $null) {
    [DqixTextureExport]::Export($assets, $occurrences, $manifest, $ids, $parent, $progress, $cancel)
}
function Reject([string]$name, [scriptblock]$action, [string]$message, [bool]$reportExpected = $true) {
    $before = @(Get-ChildItem -LiteralPath $exports -Directory | Select-Object -ExpandProperty FullName)
    $caught = $null
    try { & $action | Out-Null } catch { $caught = $_.Exception.ToString() }
    Assert "$name throws meaningful exception" ($null -ne $caught -and $caught -match $message)
    if ($reportExpected) {
        $added = @(Get-ChildItem -LiteralPath $exports -Directory | Where-Object { $_.FullName -notin $before })
        Assert "$name retains scoped failed output" ($added.Count -eq 1)
        $report = Get-Content -LiteralPath (Join-Path $added[0].FullName 'export-report.json') -Raw | ConvertFrom-Json
        Assert "$name report never claims completion" (-not $report.Completed -and $report.Status -in @('failed','cancelled'))
        $proof = Join-Path $added[0].FullName 'verification.json'
        Assert "$name has no successful verification" (-not (Test-Path -LiteralPath $proof) -or -not ((Get-Content -LiteralPath $proof -Raw | ConvertFrom-Json).Completed))
    }
}
Save-Manifests
$originalManifestHashes = @((Get-FileHash "$manifest\assets.csv").Hash, (Get-FileHash "$manifest\occurrences.csv").Hash)
$result = Export-Selection @('a?b', 'a:b', 'a:b')
Assert 'duplicate IDs export one PNG per unique ID' ($result.AssetCount -eq 2 -and @(Get-ChildItem "$($result.OutputDirectory)\textures" -Filter '*.png').Count -eq 2)
Assert 'all source aliases exported' ($result.OccurrenceCount -eq 3)
$outAssets = @(Import-Csv "$($result.OutputDirectory)\assets.csv")
$outOccurrences = @(Import-Csv "$($result.OutputDirectory)\occurrences.csv")
Assert 'sanitized collision filenames are distinct on Windows' ($outAssets[0].Path.ToLowerInvariant() -ne $outAssets[1].Path.ToLowerInvariant())
foreach ($a in $outAssets) {
    $original = if ($a.AssetId -ceq 'a:b') { $png1 } else { $png2 }
    $copy = Join-Path $result.OutputDirectory $a.CanonicalPath
    Assert "exact PNG bytes $($a.AssetId)" ((Get-FileHash $copy).Hash -eq (Get-FileHash $original).Hash)
    Assert "decoded pixels and dimensions $($a.AssetId)" ([DqixTextureCatalog]::Equal([DqixTextureCatalog]::Read($original), [DqixTextureCatalog]::Read($copy)))
    Assert "portable asset paths $($a.AssetId)" (-not [IO.Path]::IsPathRooted($a.CanonicalPath) -and $a.Path -ceq $a.CanonicalPath -and (Test-Path $copy))
}
foreach ($o in $outOccurrences) {
    $original = @($occurrences | Where-Object OriginalId -CEQ $o.OriginalId)[0]
    foreach ($p in $original.PSObject.Properties) {
        if ($p.Name -notin @('Path', 'CanonicalPath')) { Assert "occurrence field $($o.OriginalId)/$($p.Name)" ($o.($p.Name) -ceq $p.Value) }
    }
    Assert "portable occurrence path $($o.OriginalId)" (-not [IO.Path]::IsPathRooted($o.CanonicalPath) -and (Test-Path (Join-Path $result.OutputDirectory $o.CanonicalPath)))
    if ($original.PSObject.Properties['Path']) { Assert "consistent occurrence Path/CanonicalPath $($o.OriginalId)" ($o.Path -ceq $o.CanonicalPath) }
}
$report = Get-Content "$($result.OutputDirectory)\export-report.json" -Raw | ConvertFrom-Json
$proof = Get-Content "$($result.OutputDirectory)\verification.json" -Raw | ConvertFrom-Json
Assert 'completed report and verification contain counts and pixel proofs' ($report.Completed -and $proof.Completed -and $report.AssetCount -eq 2 -and $report.OccurrenceCount -eq 3 -and @($proof.Verification).Count -eq 2)
Assert 'trusted manifest SHA256 recorded' ($report.ManifestSHA256.'assets.csv' -ceq $originalManifestHashes[0].ToLowerInvariant() -and $report.ManifestSHA256.'occurrences.csv' -ceq $originalManifestHashes[1].ToLowerInvariant())
Assert 'native source binaries not copied' (@(Get-ChildItem $result.OutputDirectory -Recurse -File | Where-Object Extension -eq '.bin').Count -eq 0)
$jsonAssets = Get-Content "$($result.OutputDirectory)\assets.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$jsonOccurrences = Get-Content "$($result.OutputDirectory)\occurrences.json" -Raw -Encoding UTF8 | ConvertFrom-Json
Assert 'JSON preserves multiline unicode and occurrence metadata' ($jsonAssets[0].Extra -ceq $assets[0].Extra -and $jsonOccurrences[1].Extra -ceq 'é')
$second = Export-Selection @('a:b', 'a?b')
$secondAssets = @(Import-Csv "$($second.OutputDirectory)\assets.csv")
Assert 'fresh export directory and deterministic names' ($result.OutputDirectory -ne $second.OutputDirectory -and $outAssets[0].Path -ceq $secondAssets[0].Path -and $outAssets[1].Path -ceq $secondAssets[1].Path)
Reject 'unknown ID' { Export-Selection @('unknown') } 'Unknown or invalid'
Reject 'null ID' { Export-Selection @($null) } 'Unknown or invalid'
Reject 'empty selection' { Export-Selection @() } 'Select at least'
Reject 'immediate cancellation before safe output allocation' { Export-Selection -cancel ([Func[bool]]{ $true }) } 'cancelled' $false
$script:cancelNow = $false
Reject 'mid-export cancellation' { Export-Selection -progress ([Action[int,int,string]]{ param($done,$total,$id); $script:cancelNow = $true }) -cancel ([Func[bool]]{ $script:cancelNow }) } 'cancelled'
$oldHash = $assets[0].PixelHash
$assets[0].PixelHash = ('0' * 64)
Save-Manifests
Reject 'stale pixel manifest' { Export-Selection } 'Stale decoded pixel hash'
$assets[0].PixelHash = $oldHash
$assets[0].Width = '99'
Save-Manifests
Reject 'stale dimensions' { Export-Selection } 'Stale decoded width'
$assets[0].Width = '2'
Save-Manifests
$originalPng = [IO.File]::ReadAllBytes($png1)
Make-Png $png1 ([Drawing.Color]::Red)
Reject 'changed PNG' { Export-Selection } 'Stale decoded pixel hash'
[IO.File]::WriteAllBytes($png1, $originalPng)
[IO.File]::WriteAllBytes($source, [byte[]]@(5, 6))
Reject 'changed source' { Export-Selection } 'Trusted source changed or is stale'
[IO.File]::WriteAllBytes($source, [byte[]]@(1, 2, 3, 4))
[IO.File]::Move($source, "$source.saved")
Reject 'missing source' { Export-Selection } 'Trusted source is missing'
[IO.File]::Move("$source.saved", $source)
[IO.File]::Move($png1, "$png1.saved")
Reject 'missing PNG' { Export-Selection } 'one.png'
[IO.File]::Move("$png1.saved", $png1)
$occurrences[1].SourceSHA256 = ('0' * 64)
Save-Manifests
Reject 'stale alias source' { Export-Selection } 'Trusted source changed or is stale'
$occurrences[1].SourceSHA256 = $sourceHash
Save-Manifests
Reject 'manifest changes during export' {
    Export-Selection -progress ([Action[int,int,string]]{ param($done,$total,$id); [IO.File]::AppendAllText("$manifest\assets.csv", "`r`n") })
} 'Trusted manifest changed or is stale'
Save-Manifests
Reject 'source changes during export' {
    Export-Selection @('a:b') -progress ([Action[int,int,string]]{ param($done,$total,$id); [IO.File]::WriteAllBytes($source, [byte[]]@(9)) })
} 'Trusted source changed or is stale'
[IO.File]::WriteAllBytes($source, [byte[]]@(1, 2, 3, 4))
Reject 'callback failure' {
    Export-Selection -progress ([Action[int,int,string]]{ param($done,$total,$id); throw 'explicit callback failure' })
} 'explicit callback failure'
Reject 'export PNG changes during progress' {
    Export-Selection @('a:b') -progress ([Action[int,int,string]]{
        param($done,$total,$id)
        $newest = Get-ChildItem -LiteralPath $exports -Directory | Sort-Object CreationTimeUtc -Descending | Select-Object -First 1
        $copy = Get-ChildItem -LiteralPath (Join-Path $newest.FullName 'textures') -Filter '*.png' | Select-Object -First 1
        [IO.File]::WriteAllBytes($copy.FullName, [byte[]]@(1, 2))
    })
} 'Export PNG changed or is stale'
Reject 'existing export destination' { Export-Selection -parent $result.OutputDirectory } 'existing export or protected' $false
foreach ($protected in @($manifest, (Join-Path $run 'library'), $textures, $sources, (Join-Path $run 'native'))) {
    Reject "protected output $protected" { Export-Selection -parent $protected } 'protected|trusted manifest/library' $false
}
Reject 'missing output parent' { Export-Selection -parent (Join-Path $run 'not-created') } 'existing directory' $false
Reject 'output parent is existing file' { Export-Selection -parent $source } 'existing directory' $false
$wrapperResult = & "$PSScriptRoot\Export-DqixTextureSelection.ps1" -ManifestDirectory $manifest -SelectedAssetIds 'a:b','a:b' -OutputParent $exports
Assert 'wrapper calls same backend and deduplicates IDs' ($wrapperResult.AssetCount -eq 1 -and $wrapperResult.OccurrenceCount -eq 2)
Assert 'fixtures remain byte exact after restoration' ((Get-FileHash $source).Hash.ToLowerInvariant() -ceq $sourceHash -and [DqixTextureCatalog]::Read($png1).Hash -ceq $oldHash)
$assets[0].OccurrenceCount = '3'
Save-Manifests
Reject 'stale occurrence count' { Export-Selection } 'Stale occurrence count'
$assets[0].OccurrenceCount = '2'
Save-Manifests

# Operation counts are the linearity assertion; elapsed time is informational only.
$benchmarkDirectory = Join-Path $run 'benchmark\manifests'
[IO.Directory]::CreateDirectory($benchmarkDirectory) | Out-Null
$benchmarkSource = Join-Path $sources 'benchmark.bin'
[IO.File]::WriteAllBytes($benchmarkSource, (New-Object byte[] (4 * 1024 * 1024)))
$benchmarkSourceHash = (Get-FileHash $benchmarkSource).Hash.ToLowerInvariant()
$pngHash = (Get-FileHash $png1).Hash
$benchmarks = New-Object 'System.Collections.Generic.List[object]'
$benchmarkLargeAssets = $null
$benchmarkLargeOccurrences = $null
foreach ($size in @(128, 512)) {
    $benchAssets = New-Object 'System.Collections.Generic.List[object]'
    $benchOccurrences = New-Object 'System.Collections.Generic.List[object]'
    for ($i = 0; $i -lt $size; $i++) {
        $id = 'benchmark_{0:d6}' -f $i
        $benchAssets.Add([pscustomobject]@{
            AssetId = $id; Path = $png1; CanonicalPath = $png1; Width = '2'; Height = '3'
            PixelHash = $oldHash; Category = 'UI'; SourceTexture = 'shared:name'
            SourcePath = $benchmarkSource; SourceSHA256 = $benchmarkSourceHash; OccurrenceCount = '12'
        })
        for ($j = 0; $j -lt 12; $j++) {
            $benchOccurrences.Add([pscustomobject]@{
                AssetId = $id; OriginalId = "$id/alias_$j"; Path = $png1; CanonicalPath = $png1
                Width = '2'; Height = '3'; PixelHash = $oldHash
                SourcePath = $benchmarkSource; SourceSHA256 = $benchmarkSourceHash
                Bindings = "exact-binding-$j"; Extra = "line1`nline2, `"alias$j`""
            })
        }
    }
    $benchAssets | Export-Csv "$benchmarkDirectory\assets.csv" -NoTypeInformation -Encoding UTF8
    $benchOccurrences | Export-Csv "$benchmarkDirectory\occurrences.csv" -NoTypeInformation -Encoding UTF8
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $benchResult = [DqixTextureExport]::Export($benchAssets.ToArray(), $benchOccurrences.ToArray(),
        $benchmarkDirectory, [string[]]@($benchAssets | Select-Object -ExpandProperty AssetId), $exports, $null, $null)
    $watch.Stop()
    $benchReport = Get-Content "$($benchResult.OutputDirectory)\export-report.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $benchOutAssets = @(Import-Csv "$($benchResult.OutputDirectory)\assets.csv")
    $benchOutOccurrences = @(Import-Csv "$($benchResult.OutputDirectory)\occurrences.csv")
    Assert "benchmark $size exact asset and alias counts" ($benchResult.AssetCount -eq $size -and $benchResult.OccurrenceCount -eq ($size * 12) -and $benchOutOccurrences.Count -eq ($size * 12))
    Assert "benchmark $size single index pass and selected alias visits" ($benchReport.Work.OccurrenceIndexRows -eq ($size * 12) -and $benchReport.Work.SelectedOccurrenceRows -eq ($size * 12))
    Assert "benchmark $size shared source hashed once per validation and final verification" ($benchReport.Work.SourceValidationHashes -eq 1 -and $benchReport.Work.SourceVerificationHashes -eq 1)
    Assert "benchmark $size deduplicated protection roots" ($benchReport.Work.ProtectedDirectoryChecks -eq 2)
    $pathsById = @{}
    $allExact = $true
    foreach ($a in $benchOutAssets) {
        $pathsById[$a.AssetId] = $a.CanonicalPath
        $copy = Join-Path $benchResult.OutputDirectory $a.CanonicalPath
        $allExact = $allExact -and $a.Path -ceq $a.CanonicalPath -and -not [IO.Path]::IsPathRooted($a.Path) -and
            (Get-FileHash $copy).Hash -ceq $pngHash -and
            [DqixTextureCatalog]::Read($copy).Hash -ceq $oldHash -and [int]$a.OccurrenceCount -eq 12
    }
    Assert "benchmark $size every PNG exact bytes and decoded pixels with portable links" $allExact
    $allAliasesExact = $true
    $aliasIds = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($o in $benchOutOccurrences) {
        $alias = [int]($o.OriginalId.Split('_')[-1])
        $allAliasesExact = $allAliasesExact -and $aliasIds.Add($o.OriginalId) -and
            $o.CanonicalPath -ceq $pathsById[$o.AssetId] -and $o.Path -ceq $o.CanonicalPath -and
            $o.Bindings -ceq "exact-binding-$alias" -and $o.Extra -ceq "line1`nline2, `"alias$alias`"" -and
            $o.SourcePath -ceq $benchmarkSource -and $o.SourceSHA256 -ceq $benchmarkSourceHash -and $o.PixelHash -ceq $oldHash
    }
    Assert "benchmark $size every alias retained with exact metadata and consistent links" $allAliasesExact
    $benchmarks.Add([pscustomobject]@{
        Assets = $size; Occurrences = $size * 12; ElapsedSeconds = [Math]::Round($watch.Elapsed.TotalSeconds, 3)
        OccurrenceIndexRows = $benchReport.Work.OccurrenceIndexRows
        SelectedOccurrenceRows = $benchReport.Work.SelectedOccurrenceRows
        SourceValidationHashes = $benchReport.Work.SourceValidationHashes
        SourceVerificationHashes = $benchReport.Work.SourceVerificationHashes
        ProtectedDirectoryChecks = $benchReport.Work.ProtectedDirectoryChecks
        OutputDirectory = $benchResult.OutputDirectory
    })
    $benchmarkLargeAssets = $benchAssets.ToArray()
    $benchmarkLargeOccurrences = $benchOccurrences.ToArray()
}
Assert '4x IDs and aliases cause exactly 4x occurrence operations, not 16x' (
    $benchmarks[1].OccurrenceIndexRows -eq (4 * $benchmarks[0].OccurrenceIndexRows) -and
    $benchmarks[1].SelectedOccurrenceRows -eq (4 * $benchmarks[0].SelectedOccurrenceRows))
$subsetIds=[string[]]@($benchmarkLargeAssets[0].AssetId,$benchmarkLargeAssets[1].AssetId)
$subset=[DqixTextureExport]::Export($benchmarkLargeAssets,$benchmarkLargeOccurrences,
    $benchmarkDirectory,$subsetIds,$exports,$null,$null)
$subsetReport=Get-Content "$($subset.OutputDirectory)\export-report.json" -Raw|ConvertFrom-Json
Assert 'small selection materializes only selected complete asset and occurrence rows' (
    $subsetReport.Work.AssetRowsMaterialized -eq 2 -and $subsetReport.Work.OccurrenceRowsMaterialized -eq 24)
Assert 'small selection still validates the whole occurrence identity index' (
    $subsetReport.Work.OccurrenceIndexRows -eq $benchmarkLargeOccurrences.Count -and
    $subset.AssetCount -eq 2 -and $subset.OccurrenceCount -eq 24)
$unselectedProtected=$benchmarkLargeAssets[-1].PSObject.Copy()
$unselectedProtected.SourcePath=Join-Path $exports 'unselected-native.bin'
Reject 'unselected asset source still protects destination' {
    [DqixTextureExport]::Export(@($benchmarkLargeAssets[0..($benchmarkLargeAssets.Count-2)])+@($unselectedProtected),
        $benchmarkLargeOccurrences,$benchmarkDirectory,$subsetIds,$exports,$null,$null)
} 'protected source/library directory' $false
$unselectedUnknown=$benchmarkLargeOccurrences[-1].PSObject.Copy()
$unselectedUnknown.AssetId='unselected_unknown'
Reject 'unknown unselected occurrence is still rejected' {
    [DqixTextureExport]::Export($benchmarkLargeAssets,@($benchmarkLargeOccurrences)+@($unselectedUnknown),
        $benchmarkDirectory,$subsetIds,$exports,$null,$null)
} 'Unknown or empty occurrence AssetId'
Reject 'duplicate unselected asset is still rejected' {
    [DqixTextureExport]::Export(@($benchmarkLargeAssets)+@($benchmarkLargeAssets[-1]),$benchmarkLargeOccurrences,
        $benchmarkDirectory,$subsetIds,$exports,$null,$null)
} 'duplicate manifest AssetId'
$script:preprocessCalls = 0
Reject 'large preprocessing cancellation' {
    [DqixTextureExport]::Export($benchmarkLargeAssets, $benchmarkLargeOccurrences, $benchmarkDirectory,
        [string[]]@($benchmarkLargeAssets | Select-Object -ExpandProperty AssetId), $exports, $null,
        [Func[bool]]{ $script:preprocessCalls++; return $script:preprocessCalls -gt 20 })
} 'cancelled' $false
$script:verificationOutput = ''
$script:verificationCalls = 0
Reject 'large verification cancellation' {
    [DqixTextureExport]::Export($benchmarkLargeAssets, $benchmarkLargeOccurrences, $benchmarkDirectory,
        [string[]]@($benchmarkLargeAssets | Select-Object -ExpandProperty AssetId), $exports,
        [Action[int,int,string]]{
            param($done,$total,$id)
            if ($done -eq $total) {
                $script:verificationOutput = (Get-ChildItem $exports -Directory | Sort-Object CreationTimeUtc -Descending | Select-Object -First 1).FullName
            }
        },
        [Func[bool]]{
            if ($script:verificationOutput -and (Test-Path (Join-Path $script:verificationOutput 'occurrences.json'))) {
                $script:verificationCalls++
            }
            return $script:verificationCalls -gt 8
        })
} 'cancelled'
$benchmarks | Export-Csv -LiteralPath (Join-Path $run 'benchmark.csv') -NoTypeInformation -Encoding UTF8
$results | Export-Csv -LiteralPath (Join-Path $run 'assertions.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{ Passed = $results.Count; Artifacts = $run }
$benchmarks | Select-Object Assets, Occurrences, ElapsedSeconds, OccurrenceIndexRows, SelectedOccurrenceRows, SourceValidationHashes, SourceVerificationHashes, ProtectedDirectoryChecks | Format-Table -AutoSize
