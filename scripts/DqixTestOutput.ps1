# Shared short external output root for test and helper runs.
#
# A test run writes below <TEMP>\dqix-t\<tag>\r<8 hex> so generated paths stay short and
# outside the repository. Set DQIX_TEST_OUTPUT_ROOT to a short folder to move the root.
# Get-DqixTestRoot and New-DqixTestRun remove stale run folders of the same tag first, so
# an interrupted or failed earlier run does not keep old generated files.

function Get-DqixTestOutputRoot {
    $root = $env:DQIX_TEST_OUTPUT_ROOT
    if ([string]::IsNullOrWhiteSpace($root)) {
        # Do not use $env:TEMP: suites redirect TEMP while they compile. The LocalApplicationData
        # Temp folder is the same short user temp folder and does not change during a run.
        $local = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
        if ([string]::IsNullOrWhiteSpace($local)) { $local = [IO.Path]::GetTempPath() }
        $root = Join-Path $local 'Temp\dqix-t'
    }
    $root = [IO.Path]::GetFullPath($root)
    if (!(Test-Path -LiteralPath $root)) { [void][IO.Directory]::CreateDirectory($root) }
    return $root
}

function Test-DqixPathInsideRepository {
    param([Parameter(Mandatory = $true)][string]$Path, [Parameter(Mandatory = $true)][string]$RepoRoot)
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    $repo = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')
    if ($full.Equals($repo, [StringComparison]::OrdinalIgnoreCase)) { return $true }
    return $full.StartsWith($repo + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}

function Clear-DqixTestRun {
    param([Parameter(Mandatory = $true)][string]$Path, [switch]$Quiet)
    try {
        if ([string]::IsNullOrWhiteSpace($Path)) { return }
        $full = [IO.Path]::GetFullPath($Path)
        $root = Get-DqixTestOutputRoot
        $prefix = $root.TrimEnd('\') + [IO.Path]::DirectorySeparatorChar
        if (!$full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw ('Refusing to remove a path outside the test output root: ' + $full)
        }
        if (!(Test-Path -LiteralPath $full)) { return }
        # Extended-length prefix so deep generated paths remove cleanly under Windows PowerShell 5.1.
        $extended = '\\?\' + $full
        for ($attempt = 0; $attempt -lt 3; $attempt++) {
            try { [IO.Directory]::Delete($extended, $true); break }
            catch { Start-Sleep -Milliseconds 150 }
        }
        if ([IO.Directory]::Exists($extended)) { throw ('Could not remove test run folder: ' + $full) }
    } catch {
        if (!$Quiet) { throw }
        if ($env:DQIX_TEST_OUTPUT_DEBUG -eq '1') { Write-Warning ('Clear-DqixTestRun ' + $Path + ': ' + $_.Exception.Message) }
    }
}

function Get-DqixTestRoot {
    param([Parameter(Mandatory = $true)][string]$Tag)
    $root = Get-DqixTestOutputRoot
    $tag = ($Tag -replace '[^A-Za-z0-9]', '')
    if ($tag.Length -eq 0) { throw 'A short test tag is required.' }
    if ($tag.Length -gt 10) { throw ('Test tag is longer than 10 characters: ' + $tag) }
    $suiteRoot = Join-Path $root $tag
    if (Test-Path -LiteralPath $suiteRoot) {
        foreach ($old in @(Get-ChildItem -LiteralPath $suiteRoot -Directory -ErrorAction SilentlyContinue)) {
            Clear-DqixTestRun -Path $old.FullName -Quiet
        }
    }
    if (!(Test-Path -LiteralPath $suiteRoot)) { [void][IO.Directory]::CreateDirectory($suiteRoot) }
    return $suiteRoot
}

function New-DqixTestRun {
    param([Parameter(Mandatory = $true)][string]$Tag, [switch]$PathOnly)
    $suiteRoot = Get-DqixTestRoot -Tag $Tag
    $run = Join-Path $suiteRoot ('r' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    if (!$PathOnly) { [void][IO.Directory]::CreateDirectory($run) }
    return $run
}
