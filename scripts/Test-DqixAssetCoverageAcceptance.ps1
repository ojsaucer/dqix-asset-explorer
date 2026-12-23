<#
.SYNOPSIS
Acceptance runner for asset coverage schema + contract tests.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Continue'
$root=Split-Path -Parent $PSScriptRoot
$tests=@('Test-DqixAssetCoverageSchemas.ps1','Test-DqixAssetCoverageContracts.ps1','Test-DqixAssetCapabilityAdapter.ps1','Test-DqixAssetCapabilityShellBinding.ps1','Test-DqixAssetCoverageMatrix.ps1','Test-DqixAudioWavPlayback.ps1','Test-DqixAudioBrowser.ps1','Test-DqixPlayerPreviewComposition.ps1','Test-DqixEquipmentInventoryModel.ps1','Test-DqixEquipmentInventoryJson.ps1','Test-DqixPlayerPreviewSession.ps1','Test-DqixPlayerCompatibilityReport.ps1','Test-DqixPlayerAnimationCapture.ps1','Test-DqixPlayerPreviewRenderAdapter.ps1','Test-DqixPlayerPreviewRenderService.ps1','Test-DqixPlayerModelContextResolver.ps1','Test-DqixExplicitMeshProvider.ps1','Test-DqixPlayerPreviewUiContract.ps1','Test-DqixRuntimeAnimationEvidence.ps1','Test-DqixPlayerPreviewSamplesWorkspace.ps1','Test-DqixSkeletonAttachmentPromotion.ps1','Test-DqixAnimationSamplingAcceptance.ps1','Test-DqixPlayerPreviewIntegratedContract.ps1','Test-DqixPlayerAnimationSampler.ps1','Test-DqixPlayerPreviewWorkspaceInventory.ps1','Test-DqixPlayerPreviewRealSample.ps1')
$results=@()
foreach ($t in $tests) {
    $path=Join-Path $root $t
    if (!(Test-Path -LiteralPath $path)) {
        $results+=[pscustomobject]@{Test=$t;Status='MISSING';ExitCode=-1}
        continue
    }
    $psi=New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName='powershell.exe'
    $psi.Arguments="-NoProfile -STA -ExecutionPolicy Bypass -File `"$path`""
    $psi.WorkingDirectory=$root
    $psi.RedirectStandardOutput=$true
    $psi.RedirectStandardError=$true
    $psi.UseShellExecute=$false
    $p=[System.Diagnostics.Process]::Start($psi)
    $outTask=$p.StandardOutput.ReadToEndAsync()
    $errTask=$p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(300000)) {
        $p.Kill(); $p.WaitForExit()
        Write-Host "TIMEOUT: $t"
        $results+=[pscustomobject]@{Test=$t;Status='TIMEOUT';ExitCode=-1}
        $p.Dispose()
        continue
    }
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
Write-Host 'ASSET COVERAGE ACCEPTANCE PASSED'
