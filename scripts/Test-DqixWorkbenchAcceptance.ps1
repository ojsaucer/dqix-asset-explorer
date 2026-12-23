<#
.SYNOPSIS
Master acceptance runner for workbench synthetic tests (Wave 4 Q1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Continue'
$root=Split-Path -Parent $PSScriptRoot
$tests=@(
  'tests\workbench\contracts\Test-WorkbenchContracts.ps1',
  'Test-DqixAssetCoverageSchemas.ps1',
  'Test-DqixAssetCoverageContracts.ps1',
  'Test-DqixAssetCapabilityAdapter.ps1',
  'Test-DqixAssetCapabilityShellBinding.ps1',
  'Test-DqixAssetCoverageMatrix.ps1',
  'Test-DqixAudioWavPlayback.ps1',
  'Test-DqixPlayerPreviewComposition.ps1',
  'Test-DqixRuntimeAnimationEvidence.ps1',
  'Test-DqixPlayerPreviewSamplesWorkspace.ps1',
  'Test-DqixSkeletonAttachmentPromotion.ps1',
  'Test-DqixAnimationSamplingAcceptance.ps1',
  'Test-DqixPlayerPreviewIntegratedContract.ps1',
  'Test-DqixPlayerAnimationSampler.ps1',
  'Test-DqixPlayerCompatibilityReport.ps1',
  'Test-DqixPlayerAnimationCapture.ps1',
  'Test-DqixEquipmentInventoryWorkspace.ps1',
  'Test-DqixAudioWavPlayback.ps1',
  'Test-DqixPlayerPreviewComposition.ps1',
  'Test-DqixDiagnostics.ps1',
  'Test-DqixDependenciesDefaults.ps1',
  'Test-DqixMapSources.ps1',
  'Test-DqixPortableProject.ps1',
  'Test-DqixDurableJson.ps1',
  'Test-DqixTransactionPathBudget.ps1',
  'Test-DqixDecompReference.ps1',
  'Test-DqixResearchStore.ps1',
  'Test-DqixMonsterRelationshipProvider.ps1',
  'Test-DqixMonsterNamingPilot.ps1',
  'Test-DqixBrowserShellModel.ps1',
  'Test-DqixResearchWorkflow.ps1',
  'Test-DqixPreparationCache.ps1',
  'Test-DqixRelocationSimulation.ps1',
  'Test-DqixWorkspaceRelocation.ps1',
  'Test-DqixPortableMapRelocation.ps1',
  'Test-DqixRepairReviewCorrections.ps1',
  'Test-DqixRepairRestorePathLength.ps1',
  'Test-DqixProjectReconnect.ps1',
  'Test-DqixSchemaMigration.ps1',
  'Test-DqixSourceRepairUi.ps1',
  'Test-DqixWorkbenchIntegration.ps1',
  'Test-DqixLockConcurrency.ps1',
  'Test-DqixPackagedStartup.ps1',
  'Test-DqixExternalPathBundle.ps1',
  'Test-DqixExternalDriveSimulation.ps1',
  'Test-DqixDecompUpstreamFormats.ps1',
  'Test-DqixResearchWindow.ps1',
  'Test-DqixResearchGuidance.ps1',
  'Test-DqixViewerResearchSelection.ps1',
  'Test-DqixViewerShellBinding.ps1',
  'Test-DqixNavigation.ps1',
  'Test-DqixPreviewTiming.ps1',
  'Test-DqixKeyboardEditing.ps1',
  'Test-DqixNavigationDpi.ps1',
  'Test-DqixOptionalFonts.ps1',
  'Test-DqixModelViewportResize.ps1',
  'Test-DqixFontMasks.ps1',
  'Test-DqixDarkMode.ps1',
  'Test-DqixResearchNavigationAcceptance.ps1',
  'Test-DqixResearchReviewCorrections.ps1',
  'Test-DqixCandidatePerformanceContract.ps1',
  'Test-DqixThumbnailShutdown.ps1',
  'Test-DqixEndToEndWorkflow.ps1',
  'Test-DqixSecondPersonReviewPacket.ps1',
  'Test-DqixCitationCheck.ps1'
)
$results=@()
foreach ($t in $tests) {
    $path=Join-Path $root $t
    if (!(Test-Path -LiteralPath $path)) { $results+=[pscustomobject]@{Test=$t;Status='MISSING'}; continue }
    $psi=New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName='powershell.exe'
    $psi.Arguments="-NoProfile -STA -ExecutionPolicy Bypass -File `"$path`""
    $psi.WorkingDirectory=$root
    $psi.RedirectStandardOutput=$true
    $psi.RedirectStandardError=$true
    $psi.UseShellExecute=$false
    $p=[System.Diagnostics.Process]::Start($psi)
    # Drain both streams concurrently to avoid deadlock on verbose output.
    $outTask=$p.StandardOutput.ReadToEndAsync()
    $errTask=$p.StandardError.ReadToEndAsync()
    # This suite now creates/interrupts independent transactions at every commit
    # boundary plus recovery/concurrency probes. Its orchestration bound is not
    # an application performance budget; retain TIMEOUT and drained diagnostics.
    $bound = if ($t -eq 'Test-DqixPortableMapRelocation.ps1') { 900000 } else { 300000 }
    if (-not $p.WaitForExit($bound)) {
        $p.Kill(); $p.WaitForExit()
        Write-Host "TIMEOUT: $t ($bound ms)"
        Write-Host $outTask.Result; Write-Host $errTask.Result
        $results+=[pscustomobject]@{Test=$t;Status='TIMEOUT';ExitCode=-1}
        $p.Dispose()
        continue
    }
    $out=$outTask.Result
    $err=$errTask.Result
    $status=if ($p.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
    $results+=[pscustomobject]@{Test=$t;Status=$status;ExitCode=$p.ExitCode}
    if ($status -ne 'PASS') { Write-Host "FAIL: $t"; Write-Host $err }
    $p.Dispose()
}
Write-Host ''
$results | Format-Table -AutoSize
$failed=@($results | Where-Object { $_.Status -ne 'PASS' })
if ($failed.Count -gt 0) { Write-Host "FAILED: $($failed.Count)"; exit 1 }
Write-Host "ALL WORKBENCH TESTS PASSED"
