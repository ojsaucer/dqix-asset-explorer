<#
.SYNOPSIS
Master acceptance runner for workbench synthetic tests (Wave 4 Q1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Continue'
$root=$PSScriptRoot
$tests=@(
  'tests\workbench\contracts\Test-WorkbenchContracts.ps1',
  'Test-DqixDiagnostics.ps1',
  'Test-DqixMapSources.ps1',
  'Test-DqixPortableProject.ps1',
  'Test-DqixDurableJson.ps1',
  'Test-DqixDecompReference.ps1',
  'Test-DqixResearchStore.ps1',
  'Test-DqixMonsterRelationshipProvider.ps1',
  'Test-DqixMonsterNamingPilot.ps1',
  'Test-DqixBrowserShellModel.ps1',
  'Test-DqixResearchWorkflow.ps1',
  'Test-DqixPreparationCache.ps1',
  'Test-DqixRelocationSimulation.ps1',
  'Test-DqixWorkspaceRelocation.ps1',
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
  'Test-DqixViewerResearchSelection.ps1',
  'Test-DqixViewerShellBinding.ps1',
  'Test-DqixNavigation.ps1',
  'Test-DqixDarkMode.ps1',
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
    $psi.Arguments="-NoProfile -ExecutionPolicy Bypass -File `"$path`""
    $psi.WorkingDirectory=$root
    $psi.RedirectStandardOutput=$true
    $psi.RedirectStandardError=$true
    $psi.UseShellExecute=$false
    $p=[System.Diagnostics.Process]::Start($psi)
    # Drain both streams concurrently to avoid deadlock on verbose output.
    $outTask=$p.StandardOutput.ReadToEndAsync()
    $errTask=$p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(300000)) { $p.Kill(); $results+=[pscustomobject]@{Test=$t;Status='TIMEOUT';ExitCode=-1}; continue }
    $out=$outTask.Result
    $err=$errTask.Result
    $status=if ($p.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
    $results+=[pscustomobject]@{Test=$t;Status=$status;ExitCode=$p.ExitCode}
    if ($status -ne 'PASS') { Write-Host "FAIL: $t"; Write-Host $err }
}
Write-Host ''
$results | Format-Table -AutoSize
$failed=@($results | Where-Object { $_.Status -ne 'PASS' })
if ($failed.Count -gt 0) { Write-Host "FAILED: $($failed.Count)"; exit 1 }
Write-Host "ALL WORKBENCH TESTS PASSED"
