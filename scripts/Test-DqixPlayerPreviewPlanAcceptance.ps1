<#!
.SYNOPSIS
Runs the bounded Player Preview implementation-plan acceptance checks.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$plan = Join-Path $root 'docs\workbench\ASSET-COVERAGE-PLAYER-PREVIEW-IMPLEMENTATION-PLAN.md'
$checks = @(
    'CompileAll2.ps1'
    'Test-DqixAssetCoverageAcceptance.ps1'
    'Test-DqixEquipmentInventoryModel.ps1'
    'Test-DqixPlayerPreviewSession.ps1'
)
$results = @()

function Invoke-Check([string]$Name) {
    $path = Join-Path $root $Name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        return [pscustomobject]@{ Check = $Name; Status = 'MISSING'; ExitCode = -1; Details = 'File not found' }
    }

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $psi.Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -File `"$path`""
    $psi.WorkingDirectory = $root
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false

    try {
        $process = [System.Diagnostics.Process]::Start($psi)
        $outTask = $process.StandardOutput.ReadToEndAsync()
        $errTask = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(300000)) {
            $process.Kill()
            $process.WaitForExit()
            $process.Dispose()
            return [pscustomobject]@{ Check = $Name; Status = 'TIMEOUT'; ExitCode = -1; Details = 'Exceeded 300 seconds' }
        }
        $stdout = $outTask.Result.Trim()
        $stderr = $errTask.Result.Trim()
        $details = if ($process.ExitCode -eq 0) { 'Completed' } elseif ($stderr) { $stderr } elseif ($stdout) { $stdout } else { 'Process failed' }
        $result = [pscustomobject]@{
            Check = $Name
            Status = if ($process.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
            ExitCode = $process.ExitCode
            Details = $details
        }
        $process.Dispose()
        return $result
    } catch {
        return [pscustomobject]@{ Check = $Name; Status = 'FAIL'; ExitCode = -1; Details = $_.Exception.Message }
    }
}

foreach ($check in $checks) {
    $results += Invoke-Check $check
}

$requiredHeadings = 0..5 | ForEach-Object { "P$_" }
if (-not (Test-Path -LiteralPath $plan -PathType Leaf)) {
    $results += [pscustomobject]@{ Check = 'Implementation plan P0-P5 headings'; Status = 'MISSING'; ExitCode = -1; Details = $plan }
} else {
    try {
        $content = [IO.File]::ReadAllText($plan)
        $missing = @($requiredHeadings | Where-Object { $content -notmatch "(?m)^###\s+$_\b" })
        if ($missing.Count -eq 0) {
            $results += [pscustomobject]@{ Check = 'Implementation plan P0-P5 headings'; Status = 'PASS'; ExitCode = 0; Details = 'P0-P5 present' }
        } else {
            $results += [pscustomobject]@{ Check = 'Implementation plan P0-P5 headings'; Status = 'FAIL'; ExitCode = 1; Details = "Missing: $($missing -join ', ')" }
        }
    } catch {
        $results += [pscustomobject]@{ Check = 'Implementation plan P0-P5 headings'; Status = 'FAIL'; ExitCode = 1; Details = $_.Exception.Message }
    }
}

Write-Host ''
$results | Format-Table Check, Status, ExitCode, Details -AutoSize
$failed = @($results | Where-Object { $_.Status -ne 'PASS' })
if ($failed.Count -gt 0) {
    Write-Host "FAILED: $($failed.Count)"
    exit 1
}
Write-Host 'PLAYER PREVIEW PLAN ACCEPTANCE PASSED'
exit 0
