<# .SYNOPSIS
ROM-free Windows regression gate; each suite runs in a fresh PowerShell process.
#>
[CmdletBinding()]
param(
    # A suite that never returns is a failed gate, not a reason to wait forever.
    [ValidateRange(0.01, 240)][double]$SuiteTimeoutMinutes = 20,
    # Suites are independent child processes. Default to up to 4 workers and leave at least
    # half the logical CPUs free: 12 logical CPUs -> 4 workers. Set 1 for the old serial order.
    [ValidateRange(1, 16)][int]$Workers = [int][Math]::Max(1, [Math]::Min(4, [Math]::Floor([Environment]::ProcessorCount / 2))),
    # Optional JUnit XML path written from the same suite results. CI sets dist\gate-junit.xml so
    # GitLab shows one test case per suite; GitLab does not read plain text gate-summary.txt.
    # The testsuite time is the suite wall sum; properties also record suite_sum_ms and gate_wall_ms.
    [string]$JunitPath = '',
    # Optional newline-separated suite list for a path-scoped branch or merge-request run.
    # Empty means the full gate, which enforces the full passed-suite pin and the skip allowlist.
    [string]$SuiteSelectionFile = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repoRoot=Split-Path -Parent $PSScriptRoot
$gateClock=[Diagnostics.Stopwatch]::StartNew()
$gateStarted=(Get-Date).ToString('o')
$suites=@(
    # Focus-sensitive suites run alone (see $exclusiveSuites) and warm the helper cache first.
    @{File='Test-DqixKeyboardEditing.ps1';Args=@()},
    @{File='Test-DqixResearchGuidance.ps1';Args=@()},
    # Longest suites first so the worker pool has no long tail.
    @{File='Test-DqixPreparationCleanup.ps1';Args=@()},
    @{File='Test-DqixRomCheckpoint.ps1';Args=@()},
    @{File='Test-DqixSymbols.ps1';Args=@()},
    @{File='Test-DqixExportThroughput.ps1';Args=@()},
    @{File='Test-DqixBundleReadiness.ps1';Args=@()},
    @{File='Test-DqixViewerCheckpoint.ps1';Args=@()},
    @{File='Test-DqixNavigationDpi.ps1';Args=@()},
    @{File='Test-DqixAllFilesBrowser.ps1';Args=@()},
    @{File='Test-DqixModelViewportResize.ps1';Args=@()},
    @{File='Test-DqixMapAreaAutoSelect.ps1';Args=@()},
    @{File='Test-DqixModelAutoLoad.ps1';Args=@()},
    @{File='Test-DqixClipPartAlphaFallback.ps1';Args=@()},
    @{File='Test-DqixReleaseSafety.ps1';Args=@()},
    @{File='Test-DqixEndToEndWorkflow.ps1';Args=@()},
    @{File='Test-DqixModelThumbnails.ps1';Args=@()},
    @{File='tests/agent3/Test-DqixThumbnailScheduler.ps1';Args=@()},
    @{File='Test-DqixNativeThumbnailGenerator.ps1';Args=@()},
    @{File='Test-DqixPreviewBackground.ps1';Args=@()},
    @{File='Test-DqixViewerResearchSelection.ps1';Args=@()},
    @{File='Test-DqixTextureLibrary.ps1';Args=@()},
    @{File='Test-DqixPackagedStartup.ps1';Args=@()},
    @{File='Test-DqixTextureMemberExport.ps1';Args=@()},
    @{File='tests/agent2/Test-DqixConsolidatedConversions.ps1';Args=@()},
    @{File='Test-DqixAllFilesPage.ps1';Args=@()},
    @{File='Test-DqixDurableJson.ps1';Args=@()},
    @{File='Test-DqixSecondPersonReviewPacket.ps1';Args=@()},
    @{File='Test-DqixResourceAccess.ps1';Args=@()},
    @{File='Test-DqixProjectReconnect.ps1';Args=@()},
    @{File='Test-DqixFontMasks.ps1';Args=@()},
    @{File='Test-DqixDarkMode.ps1';Args=@()},
    @{File='Test-DqixExportMenu.ps1';Args=@()},
    @{File='Test-DqixRomSymbols.ps1';Args=@()},
    @{File='Test-DqixSchemaMigration.ps1';Args=@()},
    @{File='Test-DqixSymbolNativeAudit.ps1';Args=@()},
    @{File='Test-DqixExternalDriveSimulation.ps1';Args=@()},
    @{File='Test-DqixLockConcurrency.ps1';Args=@()},
    @{File='Test-DqixExportDestination.ps1';Args=@()},
    @{File='Test-DqixOptionalFonts.ps1';Args=@()},
    @{File='Test-DqixSpriteIdentity.ps1';Args=@()},
    @{File='Test-DqixViewerShellBinding.ps1';Args=@()},
    @{File='Test-DqixModelValidation.ps1';Args=@()},
    @{File='Test-DqixExternalPathBundle.ps1';Args=@()},
    @{File='Test-DqixTextureGapAnalysis.ps1';Args=@()},
    @{File='Test-DqixResearchReviewCorrections.ps1';Args=@()},
    # Remaining suites keep their original order.
    @{File='Test-DqixHelperDrift.ps1';Args=@()},
    @{File='Test-DqixGameplayData.ps1';Args=@()},
    @{File='Test-DqixMonsterSemanticViews.ps1';Args=@()},
    @{File='Test-DqixSemanticIndex.ps1';Args=@()},
    @{File='Test-DqixFontSealedExport.ps1';Args=@()},
    @{File='Test-DqixSdatSampleDecode.ps1';Args=@()},
    @{File='Test-DqixSseqRender.ps1';Args=@()},
    @{File='Test-DqixMapGeometryContract.ps1';Args=@()},
    @{File='Test-DqixNsbcaClipExport.ps1';Args=@()},
    @{File='Test-DqixPackageMemberExtract.ps1';Args=@()},
    @{File='Test-DqixPackageExport.ps1';Args=@()},
    @{File='Test-DqixWorkers.ps1';Args=@()},
    @{File='Test-DqixGltfExternalTexture.ps1';Args=@()},
    @{File='Test-DqixLzDecompressor.ps1';Args=@()},
    @{File='Test-DqixManagedImport.ps1';Args=@()},
    @{File='Test-DqixPreparationContracts.ps1';Args=@()},
    @{File='Test-DqixReproducibility.ps1';Args=@()},
    @{File='Test-DqixPreparationIncremental.ps1';Args=@()},
    @{File='Test-DqixResourceIncremental.ps1';Args=@()},
    @{File='Test-DqixStageWiringLibrary.ps1';Args=@()},
    @{File='Test-DqixStageWiringTextures.ps1';Args=@()},
    @{File='Test-DqixStageWiringTwoD.ps1';Args=@()},
    @{File='Test-DqixStageWiringCandidates.ps1';Args=@()},
    @{File='Test-DqixPreparationRecovery.ps1';Args=@()},
    @{File='Test-DqixGp2Extractor.ps1';Args=@()},
    @{File='Test-DqixGpcVerifier.ps1';Args=@()},
    @{File='Test-DqixAudioBrowser.ps1';Args=@()},
    @{File='Test-DqixAudioWavPlayback.ps1';Args=@()},
    @{File='Test-DqixCoverageBaseline.ps1';Args=@()},
    @{File='Test-DqixAssetCoverageContracts.ps1';Args=@()},
    @{File='Test-DqixBrowserShellModel.ps1';Args=@()},
    @{File='Test-DqixPlayerAnimationSampler.ps1';Args=@()},
    @{File='Test-DqixAssetCapabilityAdapter.ps1';Args=@()},
    @{File='Test-DqixAssetCapabilityShellBinding.ps1';Args=@()},
    @{File='Test-DqixAssetCoverageMatrix.ps1';Args=@()},
    @{File='Test-DqixGraphicsAdmission.ps1';Args=@()},
    @{File='Test-DqixAssetCoverageSchemas.ps1';Args=@()},
    @{File='Test-DqixCandidateContext.ps1';Args=@()},
    @{File='Test-DqixCandidatePerformanceContract.ps1';Args=@()},
    @{File='Test-DqixDecompReference.ps1';Args=@()},
    @{File='Test-DqixDecompUpstreamFormats.ps1';Args=@()},
    @{File='Test-DqixDependenciesDefaults.ps1';Args=@()},
    @{File='Test-DqixDiagnostics.ps1';Args=@()},
    @{File='Test-DqixEquipmentInventoryJson.ps1';Args=@()},
    @{File='Test-DqixEquipmentInventoryModel.ps1';Args=@()},
    @{File='Test-DqixExplicitMeshProvider.ps1';Args=@()},
    @{File='Test-DqixLanguageEvidence.ps1';Args=@()},
    @{File='Test-DqixLibraryPipeline.ps1';Args=@()},
    @{File='Test-DqixMonsterAnimationSweep.ps1';Args=@()},
    @{File='Test-DqixMonsterNamingPilot.ps1';Args=@()},
    @{File='Test-DqixMonsterRelationshipProvider.ps1';Args=@()},
    @{File='Test-DqixObg.ps1';Args=@()},
    @{File='Test-DqixOverlayEvidence.ps1';Args=@()},
    @{File='Test-DqixPlayerAnimationCapture.ps1';Args=@()},
    @{File='Test-DqixPlayerCompatibilityReport.ps1';Args=@()},
    @{File='Test-DqixPlayerModelContextResolver.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewComposition.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewIntegratedContract.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewRealSample.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewRenderAdapter.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewRenderService.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewSamplesWorkspace.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewSession.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewUiContract.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewWorkspaceInventory.ps1';Args=@()},
    @{File='Test-DqixPlayerStage0Assembly.ps1';Args=@()},
    @{File='Test-DqixPreparationCache.ps1';Args=@()},
    @{File='Test-DqixRelocationSimulation.ps1';Args=@()},
    @{File='Test-DqixRepairRestorePathLength.ps1';Args=@()},
    @{File='Test-DqixResearchStore.ps1';Args=@()},
    @{File='Test-DqixResearchWindow.ps1';Args=@()},
    @{File='Test-DqixResearchWorkflow.ps1';Args=@()},
    @{File='Test-DqixSkeletonAttachmentPromotion.ps1';Args=@()},
    @{File='Test-DqixRawNitroNames.ps1';Args=@()},
    @{File='Test-DqixTextureCoverage.ps1';Args=@()},
    @{File='Test-DqixTextureEvidence.ps1';Args=@()},
    @{File='Test-DqixTransactionPathBudget.ps1';Args=@()},
    @{File='Test-DqixVerifiedLeaf.ps1';Args=@()},
    @{File='Test-DqixWorkbenchIntegration.ps1';Args=@()},
    @{File='Test-DqixNarc.ps1';Args=@()},
    @{File='Test-DqixTextureExportIdentity.ps1';Args=@()},
    @{File='Test-DqixOwnerBundle.ps1';Args=@()},
    @{File='Test-DqixOwnerBundleCollection.ps1';Args=@()},
    @{File='Test-DqixRomInventoryReconciliation.ps1';Args=@()},
    @{File='Test-DqixArchiveMemberReconciliation.ps1';Args=@()},
    @{File='Test-DqixSoundInventoryEvidence.ps1';Args=@()},
    @{File='Test-DqixModelInventoryEvidence.ps1';Args=@()},
    @{File='Test-DqixAreaResourceInventory.ps1';Args=@()},
    @{File='Test-DqixGraphicsFidelityInventory.ps1';Args=@()},
    @{File='Test-DqixExtensionBreakdown.ps1';Args=@()},
    @{File='Test-DqixUnknownQueue.ps1';Args=@()},
    @{File='Test-DqixValidationProcess.ps1';Args=@()},
    @{File='Test-DqixFileOwnership.ps1';Args=@()},
    @{File='Test-DqixBuildIdentity.ps1';Args=@()},
    @{File='Test-DqixRowOwnership.ps1';Args=@()},
    @{File='Test-DqixPreviewExportGuards.ps1';Args=@()},
    @{File='Test-DqixPreviewExport.ps1';Args=@()},
    @{File='Test-DqixAnimatedExport.ps1';Args=@()},
    @{File='Test-DqixViewerStartup.ps1';Args=@()},
    @{File='Test-DqixProtectedInputs.ps1';Args=@()},
    @{File='Test-DqixPreviewTiming.ps1';Args=@()},
    @{File='Test-DqixModelGeometryPreview.ps1';Args=@()},
    @{File='Test-DqixValidationSnapshot.ps1';Args=@()},
    @{File='Test-DqixTextureRoundTrip.ps1';Args=@('-SyntheticOnly')},
    @{File='Test-DqixAreaScenes.ps1';Args=@('-SkipRealAreas','-SkipUI')},
    @{File='Test-DqixResourcePackages.ps1';Args=@()},
    @{File='Test-DqixUniversalInventory.ps1';Args=@()},
    @{File='tests/audio/Test-DqixSoundEffectAudit.ps1';Args=@()},
    @{File='Test-DqixDataTableExport.ps1';Args=@()},
    @{File='Test-DqixTestOutputHygiene.ps1';Args=@()},
    @{File='Test-DqixTestRegistry.ps1';Args=@()}
)
# Full-gate pins. A skipped suite is never counted as passed: 156 suites run, 12 are on the
# explicit allowlist below and must stay skipped, and 144 suites must pass. The passed count,
# not the total, is the pin. Every allowlisted skip names its reason and is still reported.
# Agent 2 added tests/agent2/Test-DqixConsolidatedConversions.ps1 on 2026-12-28 (153->154 total, 141->142 passed).
# Agent 3 added tests/agent3/Test-DqixThumbnailScheduler.ps1 on 2026-12-28 (154->155 total, 142->143 passed).
# Agent 1 added Test-DqixNativeThumbnailGenerator.ps1 on 2026-12-28 (155->156 total, 143->144 passed).
$script:ExpectedSuiteCount = 156
$script:ExpectedPassedSuites = 144
$script:AllowedSkips = [ordered]@{
    'Test-DqixPreviewBackground.ps1' = 'font mask bank in this checkout is absent; the four font-mask export cases did not run'
    'Test-DqixSymbolNativeAudit.ps1' = 'no ROM at the checkout path; native certificate cases mutate a copy of a real ROM'
    'Test-DqixOptionalFonts.ps1' = 'private FONT_MASK_LIBRARY is absent; 2 optional-font assertions skipped'
    'Test-DqixFontSealedExport.ps1' = 'no ROM-prepared font data in this checkout'
    'Test-DqixMapGeometryContract.ps1' = 'no prepared map assets in a ROM-free checkout; map geometry and scene export cases skipped'
    'Test-DqixGpcVerifier.ps1' = 'UNPACKED ev99_liner.gp1 is absent from this checkout'
    'Test-DqixObg.ps1' = 'research proof CSV is outside this checkout; synthetic OBG checks ran'
    'Test-DqixOverlayEvidence.ps1' = 'UNPACKED y9.bin is absent from this checkout'
    'Test-DqixPlayerPreviewRealSample.ps1' = 'real player-model sample bundle and prepared workspace are absent from this checkout'
    'Test-DqixPlayerPreviewWorkspaceInventory.ps1' = 'ROM-built equipment inventory index is absent from this checkout'
    'Test-DqixTextureCoverage.ps1' = 'TEXTURE_EFFECTS ev999993200.nsbmd is absent from this checkout'
    'Test-DqixTextureEvidence.ps1' = 'UNPACKED ani arrow0.spr is absent from this checkout'
}
$isFullGate = [string]::IsNullOrWhiteSpace($SuiteSelectionFile)
if (!$isFullGate) {
    if (!(Test-Path -LiteralPath $SuiteSelectionFile -PathType Leaf)) { throw ('Suite selection file is missing: ' + $SuiteSelectionFile) }
    $wantedSuites = @(Get-Content -LiteralPath $SuiteSelectionFile -Encoding UTF8 | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
    $knownSuites = @{}
    foreach ($knownSuite in $suites) { $knownSuites[[string]$knownSuite.File] = $true }
    foreach ($wantedName in $wantedSuites) {
        if (!$knownSuites.ContainsKey($wantedName)) { throw ('Suite selection names a suite that is not in the gate: ' + $wantedName) }
    }
    $filteredSuites = @($suites | Where-Object { $wantedSuites -contains [string]$_.File })
    if ($filteredSuites.Count -eq 0) { throw 'Suite selection is empty; run the full gate instead.' }
    $suites = $filteredSuites
}
# These suites assert that their own window owns keyboard focus. A second suite that shows a
# window at the same time can take focus away, so the gate runs each one alone.
$exclusiveSuites = @('Test-DqixKeyboardEditing.ps1','Test-DqixResearchGuidance.ps1')
# Suites own their lifecycle; their stdin must never be an interactive console,
# so a stray read returns EOF instead of blocking the whole gate.
# A suite that skips a case still exits 0, so a gate pass alone does not say the case ran. Every
# skip line a suite prints is collected and reported with the pass, and the count is never hidden.
$script:skips = @()
$script:suiteTimings = New-Object System.Collections.ArrayList
$script:processWaitMs = 0.0
$script:outputScanMs = 0.0
$setupMilliseconds = $gateClock.Elapsed.TotalMilliseconds
Write-Output ("GATE-START|" + $env:COMPUTERNAME + "|" + $gateStarted + "|" + $suites.Count)
function Stop-DqixProcessTree([Diagnostics.Process]$Process) {
    if ($null -eq $Process) { return }
    $childId = 0
    try { $childId = $Process.Id } catch { $childId = 0 }
    if ($childId -gt 0) {
        $taskkill = Join-Path $env:SystemRoot 'System32\taskkill.exe'
        if (Test-Path -LiteralPath $taskkill -PathType Leaf) {
            try {
                $killInfo = [Diagnostics.ProcessStartInfo]::new()
                $killInfo.FileName = $taskkill
                $killInfo.Arguments = '/PID ' + $childId + ' /T /F'
                $killInfo.UseShellExecute = $false
                $killInfo.CreateNoWindow = $true
                $killInfo.RedirectStandardOutput = $true
                $killInfo.RedirectStandardError = $true
                $killer = [Diagnostics.Process]::new()
                $killer.StartInfo = $killInfo
                try {
                    if ($killer.Start()) { [void]$killer.WaitForExit(5000) }
                } finally { $killer.Dispose() }
            } catch { }
        }
    }
    try { if (!$Process.HasExited) { $Process.Kill() } } catch { }
    try { [void]$Process.WaitForExit(5000) } catch { }
}
function Remove-DqixCompileCache([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $true }
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        if (!(Test-Path -LiteralPath $Path)) { return $true }
        try { Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop; return $true }
        catch { if ($attempt -lt 4) { Start-Sleep -Milliseconds (100 * ($attempt + 1)) } }
    }
    if (Test-Path -LiteralPath $Path) {
        Write-Host ('GATE-WARNING|compile_cache_cleanup_failed|' + $Path)
        return $false
    }
    return $true
}
function Remove-DqixGateTestOutput([string]$Path, [string]$Base) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $true }
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    $expectedPrefix = [IO.Path]::GetFullPath($Base).TrimEnd('\', '/') + '\dqix-g-'
    if (!$full.StartsWith($expectedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        Write-Host ('GATE-WARNING|test_output_root_refused|' + $full)
        return $false
    }
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        if (!(Test-Path -LiteralPath $full)) { return $true }
        try {
            # -Force clears read-only files such as Git objects; LongPathsEnabled covers deep paths.
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop
            return $true
        } catch {
            try {
                # Fallback for deep paths: clear read-only attributes, then delete with the extended prefix.
                Get-ChildItem -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue | ForEach-Object {
                    $attributes = [IO.File]::GetAttributes($_.FullName)
                    if (($attributes -band [IO.FileAttributes]::ReadOnly) -ne 0) {
                        [IO.File]::SetAttributes($_.FullName, [IO.FileAttributes]($attributes -bxor [IO.FileAttributes]::ReadOnly))
                    }
                }
                [IO.Directory]::Delete('\\?\' + $full, $true)
                return $true
            } catch { }
            if ($attempt -lt 4) { Start-Sleep -Milliseconds (100 * ($attempt + 1)) }
        }
    }
    if (Test-Path -LiteralPath $full) {
        Write-Host ('GATE-WARNING|test_output_cleanup_failed|' + $full)
        return $false
    }
    return $true
}
function Read-SuiteResult($job) {
    $scanClock = [Diagnostics.Stopwatch]::StartNew()
    $stdoutText = $job.Stdout.Result
    $stderrText = $job.Stderr.Result
    $suiteSkips = 0
    $passLines = New-Object System.Collections.ArrayList
    $skipLines = New-Object System.Collections.ArrayList
    foreach ($text in @($stdoutText, $stderrText)) {
        if (![string]::IsNullOrWhiteSpace($text)) {
            foreach ($line in ($text -split "`r?`n")) {
                if ($line -match '^\s*PASS') { [void]$passLines.Add($line.Trim()) }
                $reported = $line -match '^\s*(SKIPPED:|SKIP:|SKIP\b)' -or $line -match '^\s*WARNING:.*\bskip'
                if (!$reported -and $line -match '(\d+) skipped') { $reported = [int]$Matches[1] -gt 0 }
                if ($reported) {
                    $suiteSkips++
                    [void]$skipLines.Add($line.Trim())
                }
            }
        }
    }
    $scanMilliseconds = $scanClock.Elapsed.TotalMilliseconds
    # Any skip line makes the suite skipped, even when other checks in it passed. A partial
    # pass is not a pass; the checks it did run stay in PassLines for the log and JUnit.
    $label = if ($suiteSkips -gt 0) { 'skipped' } else { 'ran' }
    return [pscustomobject]@{
        Index = $job.Index
        File = $job.File
        Status = $label
        WallMilliseconds = [int][Math]::Round($job.WallClock.Elapsed.TotalMilliseconds)
        WaitMilliseconds = [int][Math]::Round($job.Clock.Elapsed.TotalMilliseconds)
        ScanMilliseconds = [int][Math]::Round($scanMilliseconds)
        SkipReports = $suiteSkips
        SkipLines = @($skipLines)
        PassLines = @($passLines)
        ExitCode = [int]$job.Process.ExitCode
        Stdout = $stdoutText
        Stderr = $stderrText
    }
}
function Write-JunitReport([string]$Path, $SuiteResults, [double]$WallMilliseconds = 0) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return }
    $full = [IO.Path]::GetFullPath($Path)
    $folder = [IO.Path]::GetDirectoryName($full)
    if ($folder) { [void][IO.Directory]::CreateDirectory($folder) }
    $ordered = @($SuiteResults | Sort-Object Index)
    $failures = @($ordered | Where-Object { $_.ExitCode -ne 0 }).Count
    $skipped = @($ordered | Where-Object { $_.ExitCode -eq 0 -and $_.Status -eq 'skipped' }).Count
    $totalSeconds = 0.0
    foreach ($item in $ordered) { $totalSeconds += ([double]$item.WallMilliseconds / 1000.0) }
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Encoding = New-Object System.Text.UTF8Encoding($false)
    $settings.Indent = $true
    $settings.NewLineChars = "`r`n"
    $writer = [System.Xml.XmlWriter]::Create($full, $settings)
    try {
        $writer.WriteStartDocument()
        $writer.WriteStartElement('testsuites')
        $writer.WriteStartElement('testsuite')
        $writer.WriteAttributeString('name', 'DQIX ROM-free readiness gate')
        $writer.WriteAttributeString('tests', [string]$ordered.Count)
        $writer.WriteAttributeString('failures', [string]$failures)
        $writer.WriteAttributeString('errors', '0')
        $writer.WriteAttributeString('skipped', [string]$skipped)
        $writer.WriteAttributeString('time', $totalSeconds.ToString('0.000', $culture))
        $writer.WriteStartElement('properties')
        $writer.WriteStartElement('property')
        $writer.WriteAttributeString('name', 'suite_sum_ms')
        $writer.WriteAttributeString('value', [string][int][Math]::Round($totalSeconds * 1000.0))
        $writer.WriteEndElement()
        $writer.WriteStartElement('property')
        $writer.WriteAttributeString('name', 'gate_wall_ms')
        $writer.WriteAttributeString('value', [string][int][Math]::Round($WallMilliseconds))
        $writer.WriteEndElement()
        $writer.WriteEndElement()
        foreach ($item in $ordered) {
            $writer.WriteStartElement('testcase')
            $writer.WriteAttributeString('classname', [IO.Path]::GetFileNameWithoutExtension([string]$item.File))
            $writer.WriteAttributeString('name', [string]$item.File)
            $writer.WriteAttributeString('time', (([double]$item.WallMilliseconds / 1000.0).ToString('0.000', $culture)))
            if ($item.ExitCode -ne 0) {
                $writer.WriteStartElement('failure')
                $writer.WriteAttributeString('message', 'exit code ' + [string]$item.ExitCode)
                $text = (([string]$item.Stdout) + "`n" + ([string]$item.Stderr)).Trim()
                if ($text.Length -gt 4000) { $text = $text.Substring($text.Length - 4000) }
                $writer.WriteString($text)
                $writer.WriteEndElement()
            } elseif ($item.Status -eq 'skipped') {
                $writer.WriteStartElement('skipped')
                $message = (@($item.SkipLines) -join ' | ')
                if ([string]::IsNullOrWhiteSpace($message)) { $message = 'suite reported a skip' }
                $writer.WriteAttributeString('message', $message)
                $writer.WriteEndElement()
            }
            if (@($item.SkipLines).Count -gt 0 -and $item.Status -ne 'skipped') {
                $writer.WriteStartElement('system-err')
                $writer.WriteString((@($item.SkipLines) -join "`n"))
                $writer.WriteEndElement()
            }
            if (@($item.PassLines).Count -gt 0 -and $item.Status -eq 'skipped') {
                $writer.WriteStartElement('system-out')
                $writer.WriteString((@($item.PassLines) -join "`n"))
                $writer.WriteEndElement()
            }
            $writer.WriteEndElement()
        }
        $writer.WriteEndElement()
        $writer.WriteEndElement()
        $writer.WriteEndDocument()
    } finally { $writer.Dispose() }
}
# The desktop app is rebuilt before any suite runs, so a stale DLL or EXE can never decide a
# gate result. Both output folders are built: suites read the plain Release folder and the
# win-x64 one. A build failure stops the gate; there is no pass without current bytes.
function Invoke-DqixGateBuild {
    $project = Join-Path $repoRoot 'src\DqixDesktop\DqixDesktop.csproj'
    if (!(Test-Path -LiteralPath $project -PathType Leaf)) {
        Write-Output ('GATE-BUILD|skipped|no desktop project under ' + $repoRoot)
        return
    }
    $dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
        elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
        else { $command = Get-Command 'dotnet' -ErrorAction SilentlyContinue; if ($command) { $command.Source } else { $null } }
    if (!$dotnet) { throw 'gate build: no dotnet SDK found. Install .NET SDK 10.0.405 or set DQIX_DOTNET.' }
    $sdk = (& $dotnet --version 2>&1) -join ' '
    if ($LASTEXITCODE -ne 0) { throw ('gate build: dotnet --version failed: ' + $sdk) }
    Write-Output ('GATE-BUILD|start|sdk=' + $sdk.Trim() + '|dotnet=' + $dotnet)
    # One compile only: the plain Release output the gate suites read. CI's build:desktop job
    # already builds Release win-x64 with the same SDK, so the gate does not build it again.
    $buildArgs = @('build', $project, '-c', 'Release', '--nologo', '-v', 'minimal')
    $buildClock = [Diagnostics.Stopwatch]::StartNew()
    $buildText = @(& $dotnet @buildArgs 2>&1 | ForEach-Object { [string]$_ })
    $buildCode = $LASTEXITCODE
    if ($buildCode -ne 0) {
        foreach ($line in $buildText) { Write-Output ('GATE-BUILD|output|' + $line) }
        throw ('gate build failed for net10.0-windows (exit ' + $buildCode + ').')
    }
    Write-Output ('GATE-BUILD|done|net10.0-windows|ms=' + [int][Math]::Round($buildClock.Elapsed.TotalMilliseconds))
    foreach ($relative in @('src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll', 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe')) {
        $built = Join-Path $repoRoot $relative
        if (Test-Path -LiteralPath $built -PathType Leaf) {
            $hash = (Get-FileHash -LiteralPath $built -Algorithm SHA256).Hash.ToLowerInvariant()
            Write-Output ('GATE-BUILD|file|' + $relative + '|sha256=' + $hash.Substring(0, 12) + '|bytes=' + (Get-Item -LiteralPath $built).Length)
        } else {
            throw ('gate build did not produce ' + $relative)
        }
    }
}
Invoke-DqixGateBuild
Write-Output ("GATE-METRIC|workers|" + $Workers)
$compileCache = Join-Path ([IO.Path]::GetTempPath()) ('dqix-gate-compile-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $compileCache -Force | Out-Null
$previousCompileCache = $env:DQIX_COMPILE_CACHE
$env:DQIX_COMPILE_CACHE = $compileCache
# Every gate run gets its own short test output root, so two runs on one machine (the CI
# runner and a local gate, or two local gates) cannot clear each other's same-tag run folders.
# The helper removes earlier run folders of the same tag under this root at suite start.
$localAppDataPath = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
$gateOutputBase = if ([string]::IsNullOrWhiteSpace($localAppDataPath)) { [IO.Path]::GetTempPath().TrimEnd('\', '/') } else { Join-Path $localAppDataPath 'Temp' }
$testOutputRoot = Join-Path $gateOutputBase ('dqix-g-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
New-Item -ItemType Directory -Path $testOutputRoot -Force | Out-Null
$previousTestOutputRoot = $env:DQIX_TEST_OUTPUT_ROOT
$env:DQIX_TEST_OUTPUT_ROOT = $testOutputRoot
Write-Output ("GATE-METRIC|test_output_root|" + $testOutputRoot)
$active = New-Object System.Collections.ArrayList
$results = @{}
$nextLaunch = 0
$nextPrint = 0
$stopLaunching = $false
$gateError = $null
try {
    while ($nextPrint -lt $suites.Count) {
        while (!$stopLaunching -and $nextLaunch -lt $suites.Count) {
            $suite = $suites[$nextLaunch]
            $exclusive = $exclusiveSuites -contains $suite.File
            $activeExclusive = $false
            foreach ($job in $active) { if ($exclusiveSuites -contains $job.File) { $activeExclusive = $true; break } }
            if ($activeExclusive) { break }
            if ($exclusive) {
                if ($active.Count -gt 0) { break }
            } elseif ($active.Count -ge $Workers) { break }
            $suitePath = if ($suite.File -match '^(tests|scripts)/') { Join-Path $repoRoot $suite.File } elseif (Test-Path -LiteralPath (Join-Path $repoRoot $suite.File) -PathType Leaf) { Join-Path $repoRoot $suite.File } else { Join-Path $PSScriptRoot $suite.File }
            $command = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $suitePath + '"'
            foreach ($argument in @($suite.Args)) { if ($argument) { $command += ' ' + $argument } }
            $wallClock = [Diagnostics.Stopwatch]::StartNew()
            $startInfo = [Diagnostics.ProcessStartInfo]::new()
            $startInfo.FileName = Join-Path $PSHOME 'powershell.exe'
            $startInfo.Arguments = $command
            $startInfo.UseShellExecute = $false
            $startInfo.RedirectStandardInput = $true
            $startInfo.RedirectStandardOutput = $true
            $startInfo.RedirectStandardError = $true
            $process = [Diagnostics.Process]::new()
            $process.StartInfo = $startInfo
            try {
                if (!$process.Start()) { throw "Could not start $($suite.File)." }
            } catch {
                throw "Could not start $($suite.File)."
            }
            $process.StandardInput.Close()
            $stdoutTask = $process.StandardOutput.ReadToEndAsync()
            $stderrTask = $process.StandardError.ReadToEndAsync()
            $clock = [Diagnostics.Stopwatch]::StartNew()
            [void]$active.Add([pscustomobject]@{
                Index = $nextLaunch
                File = $suite.File
                Process = $process
                Stdout = $stdoutTask
                Stderr = $stderrTask
                Clock = $clock
                WallClock = $wallClock
            })
            $nextLaunch++
        }
        $progressed = $false
        for ($i = $active.Count - 1; $i -ge 0; $i--) {
            $job = $active[$i]
            $exited = $false
            try { $exited = $job.Process.HasExited } catch { $exited = $true }
            if (!$exited) {
                if ($job.Clock.Elapsed.TotalMinutes -gt $SuiteTimeoutMinutes) {
                    [void]$script:suiteTimings.Add([pscustomobject]@{
                        Index = $job.Index
                        File = $job.File
                        Status = 'ran'
                        WallMilliseconds = [int][Math]::Round($job.WallClock.Elapsed.TotalMilliseconds)
                        WaitMilliseconds = [int][Math]::Round($job.Clock.Elapsed.TotalMilliseconds)
                        ScanMilliseconds = 0
                        SkipReports = 0
                        SkipLines = @()
                        PassLines = @()
                        ExitCode = 124
                        Stdout = ''
                        Stderr = ('Suite timed out after ' + $SuiteTimeoutMinutes + ' minutes.')
                    })
                    Stop-DqixProcessTree $job.Process
                    throw "ROM-free release gate failed: $($job.File) did not finish within $SuiteTimeoutMinutes minutes."
                }
                continue
            }
            $result = Read-SuiteResult $job
            try { $job.Process.Dispose() } catch { }
            $active.RemoveAt($i)
            $results[$result.Index] = $result
            $script:processWaitMs += $result.WaitMilliseconds
            $script:outputScanMs += $result.ScanMilliseconds
            [void]$script:suiteTimings.Add($result)
            if ($result.ExitCode -ne 0) { $stopLaunching = $true }
            $progressed = $true
        }
        while ($results.ContainsKey($nextPrint)) {
            $result = $results[$nextPrint]
            $results.Remove($nextPrint)
            Write-Host "Running $($result.File)"
            foreach ($text in @($result.Stdout, $result.Stderr)) {
                if (![string]::IsNullOrWhiteSpace($text)) { Write-Host $text.TrimEnd() }
            }
            foreach ($line in $result.SkipLines) {
                $script:skips += [pscustomobject]@{ Suite = $result.File; Line = $line }
            }
            Write-Host ("GATE-SUITE|" + $result.File + "|" + $result.Status + "|" + $result.WallMilliseconds + "|" + $result.SkipReports + "|" + $result.ExitCode)
            $code = $result.ExitCode
            $name = $result.File
            $nextPrint++
            if ($code -ne 0) { throw "ROM-free release gate failed: $name (exit $code)." }
        }
        if (!$progressed -and $active.Count -gt 0) { Start-Sleep -Milliseconds 20 }
    }
} catch {
    $gateError = $_
} finally {
    foreach ($job in $active) {
        try { Stop-DqixProcessTree $job.Process } catch { }
        try { $job.Process.Dispose() } catch { }
    }
    if ($null -eq $previousCompileCache) { Remove-Item Env:DQIX_COMPILE_CACHE -ErrorAction SilentlyContinue } else { $env:DQIX_COMPILE_CACHE = $previousCompileCache }
    [void](Remove-DqixCompileCache $compileCache)
    if ($null -eq $previousTestOutputRoot) { Remove-Item Env:DQIX_TEST_OUTPUT_ROOT -ErrorAction SilentlyContinue } else { $env:DQIX_TEST_OUTPUT_ROOT = $previousTestOutputRoot }
    [void](Remove-DqixGateTestOutput $testOutputRoot $gateOutputBase)
}
$summaryClock = [Diagnostics.Stopwatch]::StartNew()
if($script:skips.Count -gt 0){
    $skipSuites = @($script:skips | Select-Object -ExpandProperty Suite -Unique)
    Write-Output "SKIPS: $($script:skips.Count) skip report(s) from $($skipSuites.Count) suite(s). A skip is not a verified case:"
    foreach($skip in $script:skips){ Write-Output ('  ' + $skip.Suite + ': ' + $skip.Line) }
}
$failedSuites = @($script:suiteTimings | Where-Object { $_.ExitCode -ne 0 }).Count
$skippedSuites = @($script:suiteTimings | Where-Object { $_.ExitCode -eq 0 -and $_.Status -eq 'skipped' }).Count
$passedSuites = @($script:suiteTimings | Where-Object { $_.ExitCode -eq 0 -and $_.Status -ne 'skipped' }).Count
$totalSuites = @($script:suiteTimings).Count
$skippedSuiteNames = @($script:suiteTimings | Where-Object { $_.ExitCode -eq 0 -and $_.Status -eq 'skipped' } | ForEach-Object { [string]$_.File })
$unallowedSkips = @($skippedSuiteNames | Where-Object { -not $script:AllowedSkips.Contains($_) } | Select-Object -Unique)
$missingAllowed = @()
if ($isFullGate) {
    $missingAllowed = @($script:AllowedSkips.Keys | Where-Object { $skippedSuiteNames -notcontains [string]$_ })
}
$policyFailures = @()
if ($failedSuites -gt 0) { $policyFailures += ('failed suites: ' + $failedSuites) }
if ($unallowedSkips.Count -gt 0) { $policyFailures += ('skipped suites not on the explicit allowlist: ' + ($unallowedSkips -join ', ')) }
if ($isFullGate) {
    if ($totalSuites -ne $script:ExpectedSuiteCount) { $policyFailures += ('full gate ran ' + $totalSuites + ' suites, expected ' + $script:ExpectedSuiteCount) }
    if ($passedSuites -ne $script:ExpectedPassedSuites) { $policyFailures += ('full gate passed ' + $passedSuites + ' suites, the pin is ' + $script:ExpectedPassedSuites + ' passed suites') }
    if ($skippedSuites -ne $script:AllowedSkips.Count) { $policyFailures += ('full gate skipped ' + $skippedSuites + ' suites, the allowlist has ' + $script:AllowedSkips.Count) }
    if ($missingAllowed.Count -gt 0) { $policyFailures += ('allowlisted suites did not report skipped: ' + ($missingAllowed -join ', ')) }
}
if ($null -ne $gateError) { $policyFailures += ('gate error: ' + $gateError.Exception.Message) }
$policyOk = $policyFailures.Count -eq 0
Write-Output ("GATE-COUNTS|passed=" + $passedSuites + "|skipped=" + $skippedSuites + "|failed=" + $failedSuites + "|total=" + $totalSuites + "|full=" + $(if ($isFullGate) { '1' } else { '0' }) + "|policy=" + $(if ($policyOk) { 'PASS' } else { 'FAIL' }))
if ($null -ne $gateError) {
    if (-not [string]::IsNullOrWhiteSpace($JunitPath)) { Write-JunitReport $JunitPath $script:suiteTimings $gateClock.Elapsed.TotalMilliseconds }
    throw $gateError
}
if (!$policyOk) {
    if (-not [string]::IsNullOrWhiteSpace($JunitPath)) { Write-JunitReport $JunitPath $script:suiteTimings $gateClock.Elapsed.TotalMilliseconds }
    throw ('ROM-free readiness gate policy failed: ' + ($policyFailures -join '; '))
}
Write-Output "PASS: $passedSuites passed, $skippedSuites skipped, $failedSuites failed, of $totalSuites ROM-free readiness suites; all skipped suites are on the explicit allowlist and a skipped suite is not a pass. Local-ROM clean-room validation remains a separate mandatory binary release gate."
if (-not [string]::IsNullOrWhiteSpace($JunitPath)) { Write-JunitReport $JunitPath $script:suiteTimings $gateClock.Elapsed.TotalMilliseconds }
$totalMilliseconds = $gateClock.Elapsed.TotalMilliseconds
$summaryMilliseconds = $summaryClock.Elapsed.TotalMilliseconds
$suiteRunMilliseconds = 0.0
foreach ($timing in $script:suiteTimings) { $suiteRunMilliseconds += $timing.WallMilliseconds }
Write-Output ("GATE-METRIC|setup|" + [int][Math]::Round($setupMilliseconds))
Write-Output ("GATE-METRIC|process_wait|" + [int][Math]::Round($script:processWaitMs))
Write-Output ("GATE-METRIC|output_scan|" + [int][Math]::Round($script:outputScanMs))
Write-Output ("GATE-METRIC|suite_run|" + [int][Math]::Round($script:suiteRunMilliseconds))
Write-Output ("GATE-METRIC|summary|" + [int][Math]::Round($summaryMilliseconds))
Write-Output ("GATE-METRIC|total|" + [int][Math]::Round($totalMilliseconds))
Write-Output ("GATE-END|" + (Get-Date).ToString('o') + "|" + [int][Math]::Round($totalMilliseconds) + "|" + $env:COMPUTERNAME)
