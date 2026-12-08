<# .SYNOPSIS
ROM-free Windows regression gate; each suite runs in a fresh PowerShell process.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$suites=@(
    @{File='Test-DqixLzDecompressor.ps1';Args=@()},
    @{File='Test-DqixManagedImport.ps1';Args=@()},
    @{File='Test-DqixPreparationContracts.ps1';Args=@()},
    @{File='Test-DqixValidationProcess.ps1';Args=@()},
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
    @{File='Test-DqixResourcePackages.ps1';Args=@()}
)
foreach($suite in $suites){
    Write-Host "Running $($suite.File)"
    & (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $suite.File) @($suite.Args)
    if($LASTEXITCODE -ne 0){throw "ROM-free release gate failed: $($suite.File) (exit $LASTEXITCODE)."}
}
Write-Output "PASS: all $($suites.Count) ROM-free readiness suites. Local-ROM clean-room validation remains a separate mandatory binary release gate."
