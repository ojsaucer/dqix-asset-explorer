<# .SYNOPSIS
Removes the previous job's generated test output from this job's own working directory.

.DESCRIPTION
A shell-executor runner reuses one build folder, so a job can inherit the last job's test
output. Generated paths can be longer than the Windows 260-character limit, and a later Git
checkout then fails with "Filename too long". This script removes the suite output folders
that tests and helpers can write inside the repository: folders named TEST_*, COVERAGE_TEST_*,
SYMBOL_BUILD_WORK, or ending in .work, directly under the repository root and directly under
scripts\.

It refuses to remove a folder that contains any tracked file, so authored source and test
fixtures are never deleted, and it never touches user data, prepared workspaces, build output
or anything outside those two exact locations. Removal uses the Windows extended-length path
prefix so deep generated paths can be removed even when the repository Git config does not
enable long paths. It fails the job when a removal fails instead of reporting a clean
workspace it does not have. The real fix is that tests no longer write inside the repository;
this script is the safety net for runner folders that already hold old output. See
scripts/DqixTestOutput.ps1.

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

function Get-ExtendedPath([string]$Path) {
    return '\\?\' + $Path
}

function Get-TrackedFilesUnder([string]$Relative) {
    $git = Get-Command git -ErrorAction Stop
    $lines = @(& $git.Source -C $RepoRoot ls-files -- $Relative 2>&1)
    if ($LASTEXITCODE -ne 0) { throw ('git ls-files failed for ' + $Relative + ': ' + ($lines -join ' ')) }
    return @($lines | Where-Object { ([string]$_).Trim().Length -gt 0 })
}

try {
    if (!(Test-Path -LiteralPath (Join-Path $RepoRoot '.git'))) { throw ('Not a git checkout: ' + $RepoRoot) }
    $locations = @($RepoRoot, (Join-Path $RepoRoot 'scripts'))
    $removed = 0
    foreach ($location in $locations) {
        if (!(Test-Path -LiteralPath $location -PathType Container)) { continue }
        $folders = @(Get-ChildItem -LiteralPath $location -Directory -Force -ErrorAction Stop |
            Where-Object { $_.Name -like 'TEST_*' -or $_.Name -like 'COVERAGE_TEST_*' -or $_.Name -like '*.work' -or $_.Name -ceq 'SYMBOL_BUILD_WORK' } |
            Sort-Object -Property Name)
        foreach ($folder in $folders) {
            $relative = $folder.FullName.Substring($RepoRoot.Length + 1).Replace('\', '/')
            $tracked = @(Get-TrackedFilesUnder $relative)
            if ($tracked.Count -gt 0) {
                throw ('Refusing to remove ' + $relative + ': it contains tracked file(s), for example ' + $tracked[0])
            }
            $full = [IO.Path]::GetFullPath($folder.FullName)
            $extended = Get-ExtendedPath $full
            for ($attempt = 0; $attempt -lt 3; $attempt++) {
                try { [IO.Directory]::Delete($extended, $true); break }
                catch { Start-Sleep -Milliseconds 200 }
            }
            if ([IO.Directory]::Exists($extended)) {
                try { Remove-Item -LiteralPath $extended -Recurse -Force -ErrorAction Stop }
                catch { throw ('Could not remove generated output folder ' + $relative + ': ' + $_.Exception.Message) }
            }
            if ([IO.Directory]::Exists($extended)) { throw ('Could not remove generated output folder ' + $relative) }
            $removed++
            Write-Host ('removed ' + $relative)
        }
    }
    Write-Host ('CLEAN: PASS (' + $removed + ' output folder(s) removed from this job)')
    exit 0
} catch {
    Write-Host 'CLEAN: FAIL'
    Write-Host ('A previous job''s output could not be removed: ' + $_.Exception.Message)
    exit 1
}
