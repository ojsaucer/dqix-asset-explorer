<# .SYNOPSIS
Removes the previous job's output from this job's own working directory.

.DESCRIPTION
A shell-executor runner reuses one build folder, so a job can inherit the last job's test
output. That output is large, and its generated paths are long enough that a later checkout
cannot clean them. This script removes the suite output folders before a build step, and it
fails the job when a removal fails instead of reporting a clean workspace it does not have.

It removes, from the repository root, every folder named TEST_* (the suite output folders)
and every folder whose name ends in .work, with Remove-Item -LiteralPath -Recurse -Force and
-ErrorAction Stop. Nothing else is touched: no tracked file, no source folder, no build output.

.PARAMETER RepoRoot
The tree to clean. Defaults to the parent of this script's folder.
.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Clear-DqixJobOutput.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path

try {
    $folders = @(Get-ChildItem -LiteralPath $RepoRoot -Directory -Force -ErrorAction Stop |
        Where-Object { $_.Name -like 'TEST_*' -or $_.Name -like '*.work' } |
        Sort-Object -Property Name)
    $removed = 0
    foreach ($folder in $folders) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force -ErrorAction Stop
        $removed++
        Write-Host ('removed ' + $folder.Name)
    }
    Write-Host ('CLEAN: PASS (' + $removed + ' output folder(s) removed from this job)')
    exit 0
} catch {
    Write-Host 'CLEAN: FAIL'
    Write-Host ('A previous job''s output could not be removed: ' + $_.Exception.Message)
    exit 1
}
