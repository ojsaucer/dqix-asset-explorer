<# .SYNOPSIS
ROM-free Windows regression gate; each suite runs in a fresh PowerShell process.
#>
[CmdletBinding()]
param(
    # A suite that never returns is a failed gate, not a reason to wait forever.
    [ValidateRange(1, 240)][int]$SuiteTimeoutMinutes = 20
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$gateClock=[Diagnostics.Stopwatch]::StartNew()
$gateStarted=(Get-Date).ToString('o')
$suites=@(
    @{File='Test-DqixExportDestination.ps1';Args=@()},
    @{File='Test-DqixHelperDrift.ps1';Args=@()},
    @{File='Test-DqixGameplayData.ps1';Args=@()},
    @{File='Test-DqixFontSealedExport.ps1';Args=@()},
    @{File='Test-DqixSdatSampleDecode.ps1';Args=@()},
    @{File='Test-DqixSseqRender.ps1';Args=@()},
    @{File='Test-DqixMapGeometryContract.ps1';Args=@()},
    @{File='Test-DqixMapAreaAutoSelect.ps1';Args=@()},
    @{File='Test-DqixNsbcaClipExport.ps1';Args=@()},
    @{File='Test-DqixPackageMemberExtract.ps1';Args=@()},
    @{File='Test-DqixWorkers.ps1';Args=@()},
    @{File='Test-DqixGltfExternalTexture.ps1';Args=@()},
    @{File='Test-DqixLzDecompressor.ps1';Args=@()},
    @{File='Test-DqixManagedImport.ps1';Args=@()},
    @{File='Test-DqixPreparationContracts.ps1';Args=@()},
    @{File='Test-DqixPreparationIncremental.ps1';Args=@()},
    @{File='Test-DqixPreparationRecovery.ps1';Args=@()},
    @{File='Test-DqixPreparationCleanup.ps1';Args=@()},
    @{File='Test-DqixGp2Extractor.ps1';Args=@()},
    @{File='Test-DqixGpcVerifier.ps1';Args=@()},
    @{File='Test-DqixAudioBrowser.ps1';Args=@()},
    @{File='Test-DqixAudioWavPlayback.ps1';Args=@()},
    @{File='Test-DqixCoverageBaseline.ps1';Args=@()},
    @{File='Test-DqixAssetCoverageContracts.ps1';Args=@()},
    @{File='Test-DqixBrowserShellModel.ps1';Args=@()},
    @{File='Test-DqixPlayerAnimationSampler.ps1';Args=@()},
    @{File='Test-DqixViewerShellBinding.ps1';Args=@()},
    @{File='Test-DqixAssetCapabilityAdapter.ps1';Args=@()},
    @{File='Test-DqixAssetCapabilityShellBinding.ps1';Args=@()},
    @{File='Test-DqixAssetCoverageMatrix.ps1';Args=@()},
    @{File='Test-DqixDurableJson.ps1';Args=@()},
    @{File='Test-DqixLockConcurrency.ps1';Args=@()},
    @{File='Test-DqixSchemaMigration.ps1';Args=@()},
    @{File='Test-DqixGraphicsAdmission.ps1';Args=@()},
    @{File='Test-DqixAssetCoverageSchemas.ps1';Args=@()},
    @{File='Test-DqixCandidateContext.ps1';Args=@()},
    @{File='Test-DqixCandidatePerformanceContract.ps1';Args=@()},
    @{File='Test-DqixPreviewBackground.ps1';Args=@()},
    @{File='Test-DqixDecompReference.ps1';Args=@()},
    @{File='Test-DqixDecompUpstreamFormats.ps1';Args=@()},
    @{File='Test-DqixDependenciesDefaults.ps1';Args=@()},
    @{File='Test-DqixDiagnostics.ps1';Args=@()},
    @{File='Test-DqixEndToEndWorkflow.ps1';Args=@()},
    @{File='Test-DqixEquipmentInventoryJson.ps1';Args=@()},
    @{File='Test-DqixEquipmentInventoryModel.ps1';Args=@()},
    @{File='Test-DqixExplicitMeshProvider.ps1';Args=@()},
    @{File='Test-DqixExternalDriveSimulation.ps1';Args=@()},
    @{File='Test-DqixExternalPathBundle.ps1';Args=@()},
    @{File='Test-DqixLanguageEvidence.ps1';Args=@()},
    @{File='Test-DqixLibraryPipeline.ps1';Args=@()},
    @{File='Test-DqixModelValidation.ps1';Args=@()},
    @{File='Test-DqixModelViewportResize.ps1';Args=@()},
    @{File='Test-DqixMonsterAnimationSweep.ps1';Args=@()},
    @{File='Test-DqixMonsterNamingPilot.ps1';Args=@()},
    @{File='Test-DqixMonsterRelationshipProvider.ps1';Args=@()},
    @{File='Test-DqixDarkMode.ps1';Args=@()},
    @{File='Test-DqixKeyboardEditing.ps1';Args=@()},
    @{File='Test-DqixNavigationDpi.ps1';Args=@()},
    @{File='Test-DqixObg.ps1';Args=@()},
    @{File='Test-DqixOverlayEvidence.ps1';Args=@()},
    @{File='Test-DqixPackagedStartup.ps1';Args=@()},
    @{File='Test-DqixPlayerAnimationCapture.ps1';Args=@()},
    @{File='Test-DqixPlayerCompatibilityReport.ps1';Args=@()},
    @{File='Test-DqixPlayerModelContextResolver.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewComposition.ps1';Args=@()},
    @{File='Test-DqixModelAutoLoad.ps1';Args=@()},
    @{File='Test-DqixModelThumbnails.ps1';Args=@()},
    @{File='Test-DqixOptionalFonts.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewIntegratedContract.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewRealSample.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewRenderAdapter.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewRenderService.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewSamplesWorkspace.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewSession.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewUiContract.ps1';Args=@()},
    @{File='Test-DqixPlayerPreviewWorkspaceInventory.ps1';Args=@()},
    @{File='Test-DqixPreparationCache.ps1';Args=@()},
    @{File='Test-DqixProjectReconnect.ps1';Args=@()},
    @{File='Test-DqixRelocationSimulation.ps1';Args=@()},
    @{File='Test-DqixRepairRestorePathLength.ps1';Args=@()},
    @{File='Test-DqixResearchGuidance.ps1';Args=@()},
    @{File='Test-DqixResearchReviewCorrections.ps1';Args=@()},
    @{File='Test-DqixResearchStore.ps1';Args=@()},
    @{File='Test-DqixResearchWindow.ps1';Args=@()},
    @{File='Test-DqixResearchWorkflow.ps1';Args=@()},
    @{File='Test-DqixSecondPersonReviewPacket.ps1';Args=@()},
    @{File='Test-DqixSkeletonAttachmentPromotion.ps1';Args=@()},
    @{File='Test-DqixRawNitroNames.ps1';Args=@()},
    @{File='Test-DqixSymbolNativeAudit.ps1';Args=@()},
    @{File='Test-DqixTextureCoverage.ps1';Args=@()},
    @{File='Test-DqixTextureEvidence.ps1';Args=@()},
    @{File='Test-DqixTextureLibrary.ps1';Args=@()},
    @{File='Test-DqixTextureGapAnalysis.ps1';Args=@()},
    @{File='Test-DqixTransactionPathBudget.ps1';Args=@()},
    @{File='Test-DqixVerifiedLeaf.ps1';Args=@()},
    @{File='Test-DqixViewerCheckpoint.ps1';Args=@()},
    @{File='Test-DqixViewerResearchSelection.ps1';Args=@()},
    @{File='Test-DqixWorkbenchIntegration.ps1';Args=@()},
    @{File='Test-DqixAllFilesBrowser.ps1';Args=@()},
    @{File='Test-DqixNarc.ps1';Args=@()},
    @{File='Test-DqixTextureExportIdentity.ps1';Args=@()},
    @{File='Test-DqixSpriteIdentity.ps1';Args=@()},
    @{File='Test-DqixExportThroughput.ps1';Args=@()},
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
    @{File='Test-DqixBundleReadiness.ps1';Args=@()},
    @{File='Test-DqixValidationProcess.ps1';Args=@()},
    @{File='Test-DqixFileOwnership.ps1';Args=@()},
    @{File='Test-DqixBuildIdentity.ps1';Args=@()},
    @{File='Test-DqixRowOwnership.ps1';Args=@()},
    @{File='Test-DqixReleaseSafety.ps1';Args=@()},
    @{File='Test-DqixRomCheckpoint.ps1';Args=@()},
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
    @{File='Test-DqixSymbols.ps1';Args=@()},
    @{File='Test-DqixFontMasks.ps1';Args=@()},
    @{File='Test-DqixRomSymbols.ps1';Args=@()},
    @{File='Test-DqixResourcePackages.ps1';Args=@()},
    @{File='Test-DqixUniversalInventory.ps1';Args=@()},
    @{File='Test-DqixResourceAccess.ps1';Args=@()},
    @{File='Test-DqixAllFilesPage.ps1';Args=@()},
    @{File='tests/audio/Test-DqixSoundEffectAudit.ps1';Args=@()},
    @{File='Test-DqixTestRegistry.ps1';Args=@()}
)
# Suites own their lifecycle; their stdin must never be an interactive console,
# so a stray read returns EOF instead of blocking the whole gate.
# A suite that skips a case still exits 0, so a gate pass alone does not say the case ran. Every
# skip line a suite prints is collected and reported with the pass, and the count is never hidden.
$script:skips = @()
$script:suiteTimings = New-Object System.Collections.ArrayList
$script:processWaitMs = 0.0
$script:outputScanMs = 0.0
function Invoke-Suite([string]$File, [string[]]$SuiteArguments) {
    $wallClock = [Diagnostics.Stopwatch]::StartNew()
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    $command = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot $File) + '"'
    foreach ($argument in @($SuiteArguments)) { if ($argument) { $command += ' ' + $argument } }
    $start.Arguments = $command
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    try {
        if (!$process.Start()) { throw "Could not start $File." }
        $process.StandardInput.Close()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while (!$process.WaitForExit(250)) {
            if ($clock.Elapsed.TotalMinutes -gt $SuiteTimeoutMinutes) {
                $process.Kill(); $process.WaitForExit()
                throw "ROM-free release gate failed: $File did not finish within $SuiteTimeoutMinutes minutes."
            }
        }
        $waitMilliseconds = $clock.Elapsed.TotalMilliseconds
        $scanClock = [Diagnostics.Stopwatch]::StartNew()
        $suiteSkips = 0
        $passLines = 0
        foreach ($text in @($stdout.Result, $stderr.Result)) {
            if (![string]::IsNullOrWhiteSpace($text)) {
                Write-Host $text.TrimEnd()
                foreach ($line in ($text -split "`r?`n")) {
                    if ($line -match '^PASS') { $passLines++ }
                    $reported = $line -match '^(SKIPPED:|SKIP:|SKIP )' -or $line -match '^WARNING:.*\bskip'
                    if (!$reported -and $line -match '(\d+) skipped') { $reported = [int]$Matches[1] -gt 0 }
                    if ($reported) {
                        $suiteSkips++
                        $script:skips += [pscustomobject]@{ Suite = $File; Line = $line.Trim() }
                    }
                }
            }
        }
        $scanMilliseconds = $scanClock.Elapsed.TotalMilliseconds
        $script:processWaitMs += $waitMilliseconds
        $script:outputScanMs += $scanMilliseconds
        $label = if ($suiteSkips -gt 0 -and $passLines -eq 0) { 'skipped' } else { 'ran' }
        [void]$script:suiteTimings.Add([pscustomobject]@{
            Suite = $File
            Status = $label
            WallMilliseconds = [int][Math]::Round($wallClock.Elapsed.TotalMilliseconds)
            WaitMilliseconds = [int][Math]::Round($waitMilliseconds)
            ScanMilliseconds = [int][Math]::Round($scanMilliseconds)
            SkipReports = $suiteSkips
            ExitCode = $process.ExitCode
        })
        Write-Host ("GATE-SUITE|" + $File + "|" + $label + "|" + [int][Math]::Round($wallClock.Elapsed.TotalMilliseconds) + "|" + $suiteSkips + "|" + $process.ExitCode)
        return $process.ExitCode
    } finally {
        $process.Dispose()
    }
}
$setupMilliseconds = $gateClock.Elapsed.TotalMilliseconds
Write-Output ("GATE-START|" + $env:COMPUTERNAME + "|" + $gateStarted + "|" + $suites.Count)
foreach($suite in $suites){
    Write-Host "Running $($suite.File)"
    $code = Invoke-Suite $suite.File $suite.Args
    if($code -ne 0){throw "ROM-free release gate failed: $($suite.File) (exit $code)."}
}
$summaryClock = [Diagnostics.Stopwatch]::StartNew()
if($script:skips.Count -gt 0){
    $skipSuites = @($script:skips | Select-Object -ExpandProperty Suite -Unique)
    Write-Output "SKIPS: $($script:skips.Count) skip report(s) from $($skipSuites.Count) suite(s). A skip is not a verified case:"
    foreach($skip in $script:skips){ Write-Output ('  ' + $skip.Suite + ': ' + $skip.Line) }
}
Write-Output "PASS: all $($suites.Count) ROM-free readiness suites with $($script:skips.Count) skip report(s). Local-ROM clean-room validation remains a separate mandatory binary release gate."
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
