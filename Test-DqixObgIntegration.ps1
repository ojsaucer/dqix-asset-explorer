<#
.SYNOPSIS
Read-only OBG census, collected-candidate metadata and owned-window map tests.
.DESCRIPTION
Run in a fresh Windows PowerShell STA process:
  powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixObgIntegration.ps1 -RequireCollection
Never runs the collector or changes originals, manifests, or existing selections.
Metadata fixtures and reports stay in a fresh TEST_OBG_INTEGRATION run directory.
Without -RequireCollection, missing collector outputs skip metadata/UI tests and
produce a partial report; summary.json is the collector completion marker. If the
research source-layout proof CSV is unavailable the corpus census is skipped; use
-RequireCorpus to require it.
#>
[CmdletBinding()]
param(
    [string]$CandidateDirectory,
    [string]$CheckpointPath,
    [string]$ProofCsv,
    [switch]$RequireCollection,
    [switch]$RequireCorpus
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$CandidateDirectory) { $CandidateDirectory = Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\candidates' }
if (!$CheckpointPath) { $CheckpointPath = Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\binding-review-checkpoint-20261013\viewer-checkpoint.json' }
if (!$ProofCsv) { $ProofCsv = Join-Path $PSScriptRoot 'regional-map-evidence\obg-source-layout-proof.csv' }
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if ('DqixGraphics' -as [type]) { throw 'Run in a fresh PowerShell process.' }
$run = Join-Path $PSScriptRoot ('TEST_OBG_INTEGRATION\run_' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$checks = [Collections.Generic.List[object]]::new()
$originalHashes = @{}
$corpusSources = 0; $corpusTargets = 0; $candidateCount = 0
$metadataRows = 0; $mapsReady = 0; $collectionReady = $false
function Check([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (!$Value) { Write-Warning "FAIL: $Name" }
}
function Reject([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = ''
    try { & $Action | Out-Null } catch { $message = $_.Exception.ToString() }
    Check $Name ($message -match $Pattern)
}
function Hash([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Remember([string]$Path) {
    if (!$originalHashes.ContainsKey($Path)) {
        $originalHashes[$Path] = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
}
function W16([byte[]]$Bytes, [int]$Offset, [int]$Value) {
    $Bytes[$Offset] = $Value -band 255
    $Bytes[$Offset + 1] = ($Value -shr 8) -band 255
}
function Inspect([byte[]]$Bytes) {
    return [DqixTextureGapAnalysis]::Inspect((Join-Path $run 'synthetic.obg'), $Bytes, 'OBG')
}
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$helpers = @(
    'DqixAssetContainers.cs', 'DqixGraphics.cs', 'DqixTextureEvidence.cs',
    'DqixGpcVerifier.cs', 'DqixGp2Extractor.cs', 'DqixRuntimeResourceRoles.cs', 'DqixCoverage.cs', 'DqixTextureGapAnalysis.cs',
    'DqixTextureCatalog.cs', 'DqixSpritePreview.cs', 'DqixTextureExport.cs',
    'DqixTextureViewer.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs', 'DqixPreviewTiming.cs', 'DqixSavedSelections.cs', 'DqixViewerStartup.cs',
    'DqixRawMaterialContext.cs', 'DqixModelGeometry.cs', 'DqixModelResources.cs', 'DqixAreaScenes.cs', 'DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs', 'DqixModelPreview.cs', 'DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs', 'DqixFonts.cs', 'DqixSymbols.cs',
    'DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs'
) | ForEach-Object { Join-Path $PSScriptRoot $_ }
$helpers += @('DqixAllFilesBrowser.cs')
Add-Type -Path $helpers -ReferencedAssemblies @(
    'System.Drawing', 'System.Windows.Forms', 'System.Core', 'System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF\WindowsBase.dll'),
    (Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF\PresentationCore.dll'),
    (Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF\PresentationFramework.dll'),
    (Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF\WindowsFormsIntegration.dll'),
    [Management.Automation.PSObject].Assembly.Location
)

# Three native tiles, a two-cell screen referencing only tile 0, and arbitrary byte 3.
$bytes = New-Object byte[] 140
$bytes[0] = 2; $bytes[1] = 1; $bytes[3] = 0xbd; $bytes[4] = 3
W16 $bytes 8 0xffff; W16 $bytes 10 0x801f; W16 $bytes 12 0x03e0
for ($i = 0; $i -lt 32; $i++) {
    $bytes[40 + $i] = 0x21
    $bytes[72 + $i] = 0x21
    $bytes[104 + $i] = 0x12
}
W16 $bytes 138 0xc00
$inspection = Inspect $bytes
Check 'synthetic native census counts unreferenced and duplicate tiles' ($inspection.Disposition -eq 'native-pixel-bearing' -and $inspection.Targets.Count -eq 3)
$palette = New-Object byte[] 32; [Array]::Copy($bytes, 8, $palette, 0, 32)
for ($i = 0; $i -lt 3; $i++) {
    $target = $inspection.Targets[$i]
    $pixels = New-Object byte[] 32; [Array]::Copy($bytes, (40 + 32 * $i), $pixels, 0, 32)
    $expectedHash = Hash ([Text.Encoding]::UTF8.GetBytes(('OBG|4|8|8|' + (Hash $pixels) + '|' + (Hash $palette))))
    Check "synthetic target $i identity and native bounds" (
        $target.Id -ceq "obg-tile:$i" -and $target.Kind -ceq 'obg-tile' -and
        $target.Index -eq $i -and $target.Offset -eq (40 + 32 * $i) -and
        $target.Length -eq 32 -and $target.Width -eq 8 -and $target.Height -eq 8 -and
        !$target.RawInspection -and !$target.Need
    )
    Check "synthetic target $i independent content hash" ($target.ContentHash -ceq $expectedHash)
}
Check 'duplicate content retains different target identities' (
    $inspection.Targets[0].ContentHash -ceq $inspection.Targets[1].ContentHash -and
    $inspection.Targets[0].Id -cne $inspection.Targets[1].Id -and
    $inspection.Targets[2].ContentHash -cne $inspection.Targets[0].ContentHash
)
$changed = [byte[]]$bytes.Clone(); $changed[72] = 0
$pixelChanged = Inspect $changed
Check 'pixel edit changes only the corresponding target content hash' (
    $pixelChanged.Targets[0].ContentHash -ceq $inspection.Targets[0].ContentHash -and
    $pixelChanged.Targets[1].ContentHash -cne $inspection.Targets[1].ContentHash -and
    $pixelChanged.Targets[2].ContentHash -ceq $inspection.Targets[2].ContentHash
)
$changed = [byte[]]$bytes.Clone(); $changed[8] = 0
$paletteChanged = Inspect $changed
Check 'native palette zero participates in census identity despite preview transparency' (
    $paletteChanged.Targets[0].ContentHash -cne $inspection.Targets[0].ContentHash -and
    $paletteChanged.Targets[1].ContentHash -cne $inspection.Targets[1].ContentHash -and
    $paletteChanged.Targets[2].ContentHash -cne $inspection.Targets[2].ContentHash
)
$changed = [byte[]]$bytes.Clone(); $changed[3] = 0; W16 $changed 138 2
$layoutChanged = Inspect $changed
Check 'header and screen composition are not native tile pixel content' (
    ($layoutChanged.Targets.ContentHash -join ',') -ceq ($inspection.Targets.ContentHash -join ',')
)
$changed[2] = 1
Reject 'census rejects unsupported OBG mode' { Inspect $changed } 'Only OBG mode 0'
Check 'synthetic census leaves input bytes untouched' ($bytes[3] -eq 0xbd -and $bytes[8] -eq 255 -and $bytes[72] -eq 0x21 -and $bytes[138] -eq 0)

if (Test-Path -LiteralPath $ProofCsv -PathType Leaf) {
    $proof = @(Import-Csv -LiteralPath $ProofCsv)
    Check 'research corpus has 268 source records' ($proof.Count -eq 268)
    foreach ($source in $proof) {
        Remember $source.SourcePath
        $nativeBytes = [IO.File]::ReadAllBytes($source.SourcePath)
        $nativeInspection = [DqixTextureGapAnalysis]::Inspect($source.SourcePath, $nativeBytes, 'OBG')
        $expectedCount = [int]$source.TileCount
        Check "actual source census $($source.Source)" (
            $nativeInspection.Targets.Count -eq $expectedCount -and
            $nativeInspection.Targets[0].Offset -eq 40 -and
            $nativeInspection.Targets[$expectedCount - 1].Offset -eq (40 + 32 * ($expectedCount - 1)) -and
            $nativeInspection.Targets[$expectedCount - 1].Length -eq 32
        )
        $corpusSources++; $corpusTargets += $nativeInspection.Targets.Count
    }
    Check 'actual corpus contains exactly 97930 native tile targets' ($corpusSources -eq 268 -and $corpusTargets -eq 97930)
} elseif ($RequireCorpus) {
    throw "Research source-layout proof CSV not accessible: $ProofCsv"
} else {
    Write-Warning "Corpus validation skipped: research source-layout proof CSV not accessible: $ProofCsv"
}
if ($RequireCorpus) { Check 'required corpus validated' ($corpusSources -eq 268 -and $corpusTargets -eq 97930) }

$collectionReady = (Test-Path -LiteralPath "$CandidateDirectory\summary.json" -PathType Leaf) -and
    (Test-Path -LiteralPath "$CandidateDirectory\candidates.csv" -PathType Leaf) -and
    (Test-Path -LiteralPath "$CandidateDirectory\obg-sources.csv" -PathType Leaf)
if ($collectionReady) {
    foreach ($name in @('summary.json', 'candidates.csv', 'obg-sources.csv', 'review.csv')) {
        Remember (Join-Path $CandidateDirectory $name)
    }
    $summary = Get-Content -LiteralPath "$CandidateDirectory\summary.json" -Raw | ConvertFrom-Json
    Check 'collector reports 268 sources, 97930 native targets and no admissions' (
        $summary.Sources -eq 268 -and $summary.NativeTileTargets -eq 97930 -and
        $summary.InspectionPreviews -eq 268 -and $summary.NativeAdmissions -eq 0 -and
        !$summary.AssembledPreviewsAreReplacementAssets
    )
    $index = @(Import-Csv -LiteralPath "$CandidateDirectory\obg-sources.csv")
    $bySource = @{}
    foreach ($source in $index) { $bySource[$source.Source] = $source }
    Check 'collector source index has 268 distinct identities' ($index.Count -eq 268 -and $bySource.Count -eq 268)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $badCandidates = 0; $sample = $null
    Import-Csv -LiteralPath "$CandidateDirectory\candidates.csv" | ForEach-Object {
        $candidateCount++
        $binding = $_.Bindings | ConvertFrom-Json
        $source = $bySource[$_.Source]
        if ($null -eq $source -or $_.Kind -cne 'obg-tile' -or $_.Palette -cne 'embedded:0' -or
            $binding.Kind -cne 'obg-native-tile' -or $binding.SchemaVersion -ne 1 -or
            $binding.SourceSHA256 -ine $source.SourceSHA256 -or
            $binding.TileIndex -lt 0 -or $binding.TileIndex -ge [int]$source.TileCount -or
            !$seen.Add($_.Source + [char]0 + $binding.TileIndex)) { $badCandidates++ }
        if ($_.Source -ceq 'data\pack_lv5\minimap.gp2 > F01M0001.obg' -and $binding.TileIndex -eq 7) {
            $sample = $_.PSObject.Copy()
        }
    }
    Check 'all collected target identities are distinct, bounded and source-pinned' (
        $candidateCount -eq 97930 -and $seen.Count -eq 97930 -and $badCandidates -eq 0
    )
    if ($null -eq $sample) { throw 'Collector sample F01M0001 tile 7 is missing.' }
    Remember $sample.ImagePath
    $swappedPath = Join-Path $run 'swapped-candidate.png'
    $swapped = [Drawing.Bitmap]::new($sample.ImagePath)
    try {
        $replacement = [Drawing.Color]::Magenta
        if ($swapped.GetPixel(0,0).ToArgb() -eq $replacement.ToArgb()) { $replacement = [Drawing.Color]::Cyan }
        $swapped.SetPixel(0,0,$replacement)
        $swapped.Save($swappedPath, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $swapped.Dispose() }
    $input = Join-Path $run 'metadata-input'
    [IO.Directory]::CreateDirectory($input) | Out-Null
    $metadataCases = [Collections.Generic.List[object]]::new()
    $metadataCases.Add($sample)
    foreach ($case in @('wrong-hash', 'past-end-index', 'negative-index', 'wrong-kind', 'wrong-schema', 'wrong-palette', 'fractional-index', 'conflicting-layout', 'swapped-candidate-png')) {
        $row = $sample.PSObject.Copy()
        $binding = $row.Bindings | ConvertFrom-Json
        switch ($case) {
            'wrong-hash' { $binding.SourceSHA256 = '0' * 64 }
            'past-end-index' { $binding.TileIndex = [int]$bySource[$sample.Source].TileCount }
            'negative-index' { $binding.TileIndex = -1 }
            'wrong-kind' { $binding.Kind = 'assembled-map' }
            'wrong-schema' { $binding.SchemaVersion = 2 }
            'wrong-palette' { $row.Palette = 'embedded:1' }
            'fractional-index' { $binding.TileIndex = 7.5 }
            'conflicting-layout' { $binding.TileIndex = 8 }
            'swapped-candidate-png' { $row.ImagePath = $swappedPath }
        }
        $row.Bindings = $binding | ConvertTo-Json -Compress
        $row | Add-Member -NotePropertyName IntegrationCase -NotePropertyValue $case
        $metadataCases.Add($row)
    }
    $sample | Add-Member -NotePropertyName IntegrationCase -NotePropertyValue 'valid'
    $metadataCases | Export-Csv -LiteralPath "$input\candidates.csv" -NoTypeInformation -Encoding UTF8
    [IO.File]::WriteAllText("$input\review.csv", '"Source","SourcePath","OriginalId","Reason"' + "`r`n")
    & "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -CandidateDirectory $input -OutputDirectory "$run\metadata-output" | Out-Null
    $mapped = @(Import-Csv -LiteralPath "$run\metadata-output\candidates.csv")
    $metadataRows = $mapped.Count
    $valid = $mapped[0]
    $metadata = $valid.ReplacementMetadata | ConvertFrom-Json
    $obg = [DqixObg]::Read([IO.File]::ReadAllBytes($sample.SourcePath))
    Check 'sample metadata preserves exact tile identity and pixel offset' (
        $valid.ReplacementReadiness -eq 'MappedReadOnly' -and
        $metadata.TileIndex -eq 7 -and $metadata.PixelOffset -eq 264 -and $metadata.PixelLength -eq 32 -and
        $metadata.Width -eq 8 -and $metadata.Height -eq 8 -and $metadata.Bits -eq 4
    )
    Check 'sample metadata preserves palette, screen and opaque header evidence' (
        $metadata.PaletteOffset -eq 8 -and $metadata.PaletteLength -eq 32 -and $metadata.PaletteColorCount -eq 16 -and
        $metadata.HeaderByte3 -eq $obg.HeaderByte3 -and $metadata.ScreenOffset -eq $obg.ScreenOffset -and
        $metadata.ScreenLength -eq ($obg.Entries.Length * 2) -and
        $metadata.ScreenWidth -eq ($obg.WidthTiles * 8) -and $metadata.ScreenHeight -eq ($obg.HeightTiles * 8) -and
        $metadata.ColorZeroTransparent -and !$metadata.AssembledPreviewIsReplacementAsset -and
        !$metadata.EncodingVerified -and $metadata.PixelOrder -ceq '8x8-tile-row-major-low-nibble-first'
    )
    Check 'sample metadata pins actual source and palette bytes' (
        $metadata.SourceSHA256 -ieq $bySource[$sample.Source].SourceSHA256 -and
        $metadata.DecodedSHA256 -ieq $metadata.SourceSHA256 -and
        $metadata.PaletteSHA256 -ieq $metadata.SourceSHA256
    )
    $embeddedPalette = New-Object byte[] 32
    [Array]::Copy([IO.File]::ReadAllBytes($sample.SourcePath), 8, $embeddedPalette, 0, 32)
    Check 'sample metadata separately hashes exact embedded RGB555 bytes' (
        $metadata.PaletteDataSHA256 -ceq (Hash $embeddedPalette)
    )
    $native = [DqixObg]::RenderTile($obg, 7)
    $collected = [Drawing.Bitmap]::new($sample.ImagePath)
    try {
        $samePixels = $collected.Width -eq 8 -and $collected.Height -eq 8
        for ($y = 0; $y -lt 8 -and $samePixels; $y++) {
            for ($x = 0; $x -lt 8; $x++) {
                if ($native.GetPixel($x,$y).ToArgb() -ne $collected.GetPixel($x,$y).ToArgb()) { $samePixels = $false }
            }
        }
        Check 'sample candidate PNG equals its exact metadata-bound native tile' $samePixels
    } finally { $native.Dispose(); $collected.Dispose() }
    foreach ($invalid in $mapped | Select-Object -Skip 1) {
        Check "metadata rejects binding $($invalid.IntegrationCase)" ($invalid.ReplacementReadiness -eq 'MappingBlocked')
        if ($invalid.IntegrationCase -eq 'swapped-candidate-png') {
            $blocker = $invalid.ReplacementMetadata | ConvertFrom-Json
            Check 'PNG swap is rejected specifically for pixel identity, not missing file or dimensions' (
                $blocker.MappingBlocker -match 'OBG candidate pixels differ from the bound native tile'
            )
        }
    }
    Write-Host "Metadata phase complete: $metadataRows cases."

    Remember $CheckpointPath
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
    $manifests = $checkpoint.ManifestDirectory
    foreach ($name in @('assets.csv', 'occurrences.csv', 'candidates.csv', 'review.csv')) { Remember "$manifests\$name" }
    . "$PSScriptRoot\DqixGraphicsAdmission.ps1"
    $approvals = Read-DqixSpriteLayoutEvidence "$PSScriptRoot\dqix-sprite-layout-evidence.json" $PSScriptRoot $true
    $keys = @($approvals.Values | ForEach-Object { $_.Source + [char]0 + $_.SourceSHA256.ToLowerInvariant() })
    $library = [DqixViewerLibrary]::new(
        @(Import-Csv -LiteralPath "$manifests\assets.csv"),
        @(Import-Csv -LiteralPath "$manifests\occurrences.csv"), $manifests, $keys
    )
    # Map rows are absolute legacy paths in this historical fixture; give the reader
    # the explicit test-owned containment root instead of relying on an implicit one.
    $library.ModelOptions = [DqixModelOptions]::new()
    $library.ModelOptions.Workspace = $PSScriptRoot
    Check 'UI loads existing 24800-asset baseline without OBG admissions' (
        $library.Items.Count -eq 24800 -and
        @($library.Occurrences | Where-Object { [DqixViewerLibrary]::Field($_, 'Kind') -eq 'obg-tile' }).Count -eq 0
    )
    $mapSamples = @($index | Where-Object { $_.Name -in @('F01M0001', 'F02M0001', 'O00M0001') })
    Check 'three requested real map source samples are available' ($mapSamples.Count -eq 3)
    $fixturePath = Join-Path $run 'hash-change.obg'
    [IO.File]::WriteAllBytes($fixturePath, $bytes)
    $fixture = [pscustomobject]@{
        Name = 'isolated-hash-change'; Source = 'integration-fixture > hash-change.obg'
        SourcePath = $fixturePath; SourceSHA256 = (Hash $bytes)
        Width = 16; Height = 8; TileCount = 3; Disposition = 'inspection-only-test-fixture'
    }
    $viewer = [DqixTextureViewer]::new($library, "$run\selections")
    $viewer.SuppressErrorDialogs = $true
    function Pump([scriptblock]$Condition, [string]$Label) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        do {
            [Windows.Forms.Application]::DoEvents()
            if ($viewer.LastError) { throw "Viewer error during ${Label}: $($viewer.LastError)" }
            if (& $Condition) { return }
            if ($clock.Elapsed.TotalSeconds -gt 30) { throw "UI timeout: $Label" }
            Start-Sleep -Milliseconds 25
        } while ($true)
    }
    try {
        $viewer.Show()
        Pump { $viewer.InspectorReady } 'initial native inspector'
        $viewer.Selection.Set($library.Items[0].Id, $true)
        $viewer.Selection.Set($library.Items[1].Id, $true)
        $selectionBefore = $viewer.Selection.AssetIds() -join ','
        $viewer.AttachMaps([Management.Automation.PSObject[]](@($mapSamples) + @($fixture)))
        Check 'AttachMaps creates exactly four review-only sources' ($viewer.MapBrowser.SourceCount -eq 4)
        $tabs = $viewer.Controls.Find('InspectorTabs', $true)[0]
        $tabs.SelectedTab = $tabs.TabPages['MapTab']
        foreach ($mapSource in $mapSamples) {
            $viewer.MapBrowser.SelectSource($mapSource.Source)
            Pump { $viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError } $mapSource.Name
            Check "map preview ready $($mapSource.Name)" (
                $viewer.MapBrowser.PreviewReady -and !$viewer.MapBrowser.LastError -and
                $viewer.MapBrowser.CurrentSource -ceq $mapSource.Source
            )
            if ($viewer.MapBrowser.PreviewReady) { $mapsReady++ }
            Check "review-only map cannot select native tile $($mapSource.Name)" (!$viewer.Controls.Find('InspectMapTile', $true)[0].Enabled)
            Check "map selection leaves native export picks untouched $($mapSource.Name)" (
                ($viewer.Selection.AssetIds() -join ',') -ceq $selectionBefore
            )
        }
        $viewer.MapBrowser.SelectSource($fixture.Source)
        Pump { $viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError } 'unchanged isolated fixture'
        Check 'isolated fixture initially previews with pinned bytes' ($viewer.MapBrowser.PreviewReady -and !$viewer.MapBrowser.LastError)
        $changedFixture = [byte[]]$bytes.Clone(); $changedFixture[40] = 0x22
        [IO.File]::WriteAllBytes($fixturePath, $changedFixture)
        $viewer.MapBrowser.SelectSource($mapSamples[0].Source)
        Pump { $viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError } 'switch away from fixture'
        $viewer.MapBrowser.SelectSource($fixture.Source)
        Pump { $viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError } 'changed isolated fixture'
        Check 'map browser rejects changed fixture hash and clears preview' (
            !$viewer.MapBrowser.PreviewReady -and $viewer.MapBrowser.LastError -match 'hash changed'
        )
        Check 'hash rejection leaves native export picks untouched' (($viewer.Selection.AssetIds() -join ',') -ceq $selectionBefore)
        $viewer.MapBrowser.SelectSource($mapSamples[0].Source)
        Pump { $viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError } 'valid source after rejected hash'
        Check 'valid source recovers after hash rejection' ($viewer.MapBrowser.PreviewReady -and !$viewer.MapBrowser.LastError)
        $viewer.SaveWindowImage("$run\owned-map-window.png")
        Write-Host 'UI previews, selection preservation and hash rejection complete.'
        Reject 'map browser rejects unknown source identity' { $viewer.MapBrowser.SelectSource('missing-map-source') } 'Unknown map source'
    } finally {
        Write-Host 'Closing owned integration window.'
        $viewer.Close(); $viewer.Dispose(); [Windows.Forms.Application]::DoEvents()
        Write-Host 'Owned integration window closed.'
    }
} else {
    Write-Warning 'Collection completion marker/CSVs are absent; collector was not regenerated. Metadata/UI pending.'
    if ($RequireCollection) { Check 'required collection inputs available' $false }
}
Write-Host "Checking unchanged hashes of $($originalHashes.Count) original files."
foreach ($path in $originalHashes.Keys) {
    Check "read-only original preserved $path" ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ceq $originalHashes[$path])
}
$failed = @($checks | Where-Object { !$_.Passed })
$report = [pscustomobject]@{
    Status = $(if ($failed.Count) { 'failed' } elseif (!$collectionReady) { 'partial' } else { 'passed' })
    Assertions = $checks.Count; Failures = $failed.Count
    CorpusSources = $corpusSources; CensusNativeTargets = $corpusTargets
    CollectedCandidates = $candidateCount; MetadataCases = $metadataRows
    RealMapPreviewsReady = $mapsReady; OriginalFilesUnchanged = $originalHashes.Count
    CollectionComplete = $collectionReady; OutputDirectory = $run
    FailedTests = @($failed | ForEach-Object { $_.Test })
}
$checks | Export-Csv -LiteralPath "$run\assertions.csv" -NoTypeInformation -Encoding UTF8
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$run\test-report.json" -Encoding UTF8
$report
if ($failed.Count) { throw "$($failed.Count) OBG integration assertion(s) failed; see $run\test-report.json" }
