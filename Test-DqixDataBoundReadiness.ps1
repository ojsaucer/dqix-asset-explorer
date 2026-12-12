<# .SYNOPSIS
Data-bound Windows gate; runs the suites that need ROM-derived input, and defers one whose input is
absent with a printed line that names the missing file.

A deferred suite is not a pass. The gate exits 0 only when every suite either passed or named a
missing input, and it prints the counts so a deferred run cannot read as a green run.
#>
[CmdletBinding()]
param(
    # A suite that never returns is a failed gate, not a reason to wait forever.
    [ValidateRange(1, 240)][int]$SuiteTimeoutMinutes = 20
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Each suite declares the input it reads. Paths are relative to the repository root.
$suites = @(
    @{ File = 'Test-DqixFontSealedExport.ps1'; Inputs = @('FONT_MASK_LIBRARY\manifest.json') },
    @{ File = 'Test-DqixPreviewBackground.ps1'; Inputs = @('FONT_MASK_LIBRARY\manifest.json') },
    @{ File = 'Test-DqixGpcVerifier.ps1'; Inputs = @('UNPACKED\data\data\effect\ev99_liner.gp1') },
    @{ File = 'Test-DqixOverlayEvidence.ps1'; Inputs = @('UNPACKED\y9.bin') },
    @{ File = 'Test-DqixTextureEvidence.ps1'; Inputs = @('UNPACKED\data\data\ani\arrow0.spr') },
    @{ File = 'Test-DqixLanguageEvidence.ps1'; Inputs = @('TEXTURE_2D\files.csv') },
    # Measured on the integration branch: this suite passes with no ROM-derived input and no
    # converter file, so it declares none and always runs in this gate.
    @{ File = 'Test-DqixDarkMode.ps1'; Inputs = @() },
    @{ File = 'Test-DqixPlayerPreviewRealSample.ps1'; Inputs = @('DQIX_DATA\evidence\player-model-samples-full-v2\manifest.json', 'DQIX_DATA\evidence\index\equipment-inventory-index.json') },
    @{ File = 'Test-DqixPlayerPreviewWorkspaceInventory.ps1'; Inputs = @('DQIX_DATA\evidence\index\equipment-inventory-index.json') },
    # These construct the model resource layer, which refuses to start without the reviewed
    # Apicula converter. The converter is a build input, not part of a clean repository checkout.
    @{ File = 'Test-DqixModelViewportResize.ps1'; Inputs = @('apicula-latest-windows\apicula.exe') },
    @{ File = 'Test-DqixModelAutoLoad.ps1'; Inputs = @('apicula-latest-windows\apicula.exe') },
    @{ File = 'Test-DqixModelThumbnails.ps1'; Inputs = @('apicula-latest-windows\apicula.exe') }
)

function Invoke-Suite([string]$File) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    $command = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot $File) + '"'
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
                return @{ Code = -1; Text = "$File did not finish within $SuiteTimeoutMinutes minutes." }
            }
        }
        $text = (@($stdout.Result, $stderr.Result) | Where-Object { ![string]::IsNullOrWhiteSpace($_) })
        return @{ Code = $process.ExitCode; Text = ($text -join "`n") }
    }
    finally { $process.Dispose() }
}

$script:passed = @()
$script:deferred = @()
$script:failed = @()
foreach ($suite in $suites) {
    $missing = @($suite.Inputs | Where-Object { !(Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) })
    if ($missing.Count -gt 0) {
        foreach ($path in $missing) { Write-Output ("DEFERRED: " + $suite.File + ": missing " + $path) }
        $script:deferred += $suite.File
        continue
    }
    Write-Output ("Running " + $suite.File)
    $result = Invoke-Suite $suite.File
    if (![string]::IsNullOrWhiteSpace($result.Text)) { Write-Output $result.Text.TrimEnd() }
    if ($result.Code -eq 0) { $script:passed += $suite.File }
    else {
        Write-Output ("FAILED: " + $suite.File + " (exit " + $result.Code + ")")
        $script:failed += $suite.File
    }
}
Write-Output ("RESULT: " + $suites.Count + " data-bound suite(s); " + $script:passed.Count + " passed; " + $script:deferred.Count + " deferred; " + $script:failed.Count + " failed.")
if ($script:deferred.Count -gt 0) { Write-Output "A deferred suite is not a pass: its input is missing on this machine." }
if ($script:failed.Count -gt 0) { exit 1 }
Write-Output "OK: every data-bound suite passed or named its missing input. A deferred suite is not a pass."
