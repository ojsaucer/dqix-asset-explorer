<# .SYNOPSIS
Read-only prepared workspace completeness checker.

.DESCRIPTION
Reads every stage-*.json manifest in a prepared workspace build directory and checks
that every output path listed in Files exists on disk. It prints total listed outputs,
present, missing, missing paths grouped by folder, and the first 50 missing paths with
the count of the rest. Use -Subtree (alias -Folder) to check one folder subtree only.
It writes nothing and does not repair the workspace. It fails when any listed output
is missing.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Alias('Folder')][string]$Subtree = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-DqixFolderGroup {
    param([string]$RelativePath)
    $parts = $RelativePath.Split('\')
    if ($parts.Length -ge 3) { return ($parts[0] + '\' + $parts[1]) }
    if ($parts.Length -eq 2) { return $parts[0] }
    return '.'
}

function Read-DqixManifestPaths {
    param([string]$ManifestPath)
    $text = [IO.File]::ReadAllText($ManifestPath, [Text.Encoding]::UTF8)
    $filesMatch = [regex]::Match($text, '"Files"\s*:\s*\[', [Text.RegularExpressions.RegexOptions]::CultureInvariant)
    if (!$filesMatch.Success) { throw ('Manifest has no Files array: ' + $ManifestPath) }
    $tail = $text.Substring($filesMatch.Index + $filesMatch.Length)
    $paths = New-Object 'System.Collections.Generic.List[string]'
    foreach ($match in [regex]::Matches($tail, '"Path"\s*:\s*"((?:[^"\\]|\\.)*)"', [Text.RegularExpressions.RegexOptions]::CultureInvariant)) {
        $value = $match.Groups[1].Value.Replace('\\', '\').Replace('\"', '"')
        [void]$paths.Add($value)
    }
    return $paths.ToArray()
}

$workspaceRoot = (Resolve-Path -LiteralPath $Workspace).Path
if (!(Test-Path -LiteralPath $workspaceRoot -PathType Container)) {
    throw ('Workspace folder not found: ' + $workspaceRoot)
}
$manifests = @(Get-ChildItem -LiteralPath $workspaceRoot -Filter 'stage-*.json' -File -ErrorAction Stop | Sort-Object Name)
if ($manifests.Count -eq 0) {
    throw ('No stage-*.json prepared workspace manifests found in ' + $workspaceRoot)
}

$filter = ''
if (![string]::IsNullOrWhiteSpace($Subtree)) {
    $filter = $Subtree.Trim().Replace('/', '\').TrimStart('\').TrimEnd('\')
    if ($filter.Length -eq 0 -or $filter -match '(^|\\)\.\.(\\|$)' -or $filter -match '^[A-Za-z]:' -or $filter -match '[:\*\?<>|"]') {
        throw ('Subtree must be one safe relative folder under the workspace: ' + $Subtree)
    }
}

Write-Output ('WORKSPACE: ' + $workspaceRoot)
if ($filter.Length -gt 0) { Write-Output ('SUBTREE: ' + $filter) } else { Write-Output 'SUBTREE: (all manifests)' }

$seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$totalListed = 0
$uniqueListed = 0
$duplicates = 0
$present = 0
$missing = New-Object 'System.Collections.Generic.List[string]'
$missingGroups = @{}

foreach ($manifest in $manifests) {
    $files = @(Read-DqixManifestPaths -ManifestPath $manifest.FullName)
    $matched = 0
    foreach ($entryPath in $files) {
        $raw = ([string]$entryPath).Trim()
        if ($raw.Length -eq 0) { continue }
        $norm = $raw.Replace('/', '\')
        $filterMatch = $true
        if ($filter.Length -gt 0) {
            $prefix = $filter.ToLowerInvariant()
            $lower = $norm.ToLowerInvariant()
            $filterMatch = ($lower -eq $prefix) -or $lower.StartsWith($prefix + '\')
        }
        if (!$filterMatch) { continue }
        $matched++
        $totalListed++
        $key = $norm.ToLowerInvariant()
        if (!$seen.Add($key)) { $duplicates++; continue }
        $uniqueListed++
        $safe = ($norm -notmatch '^[\\/]' -and $norm -notmatch '^[A-Za-z]:' -and $norm -notmatch '(^|\\)\.\.(\\|$)')
        $exists = $false
        if ($safe) {
            $full = [IO.Path]::Combine($workspaceRoot, $norm)
            $exists = [IO.File]::Exists($full)
        }
        if ($exists) { $present++ }
        else {
            [void]$missing.Add($norm)
            $group = if ($safe) { Get-DqixFolderGroup $norm } else { '<invalid path>' }
            if (!$missingGroups.ContainsKey($group)) { $missingGroups[$group] = 0 }
            $missingGroups[$group]++
        }
    }
    Write-Output ('MANIFEST {0}: files={1} matched={2} written={3}' -f $manifest.Name, $files.Count, $matched, $manifest.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
}

$missingSorted = @($missing | Sort-Object)
Write-Output ('TOTAL_LISTED: ' + $totalListed)
Write-Output ('UNIQUE_LISTED: ' + $uniqueListed)
Write-Output ('DUPLICATE_LISTED: ' + $duplicates)
Write-Output ('PRESENT: ' + $present)
Write-Output ('MISSING: ' + $missing.Count)
Write-Output 'MISSING_BY_FOLDER:'
if ($missingGroups.Count -eq 0) {
    Write-Output '  (none)'
} else {
    foreach ($group in @($missingGroups.Keys | Sort-Object)) {
        Write-Output ('  {0,7} {1}' -f $missingGroups[$group], $group)
    }
}
Write-Output 'MISSING_FIRST_50:'
$shown = 0
foreach ($path in $missingSorted) {
    if ($shown -ge 50) { break }
    Write-Output ('  ' + $path)
    $shown++
}
$rest = $missingSorted.Count - $shown
Write-Output ('MISSING_SHOWN: ' + $shown)
Write-Output ('MISSING_REST: ' + $rest)

if ($filter.Length -gt 0 -and $totalListed -eq 0) {
    Write-Output ('FAIL: subtree matches no listed output: ' + $filter)
    exit 1
}
if ($missing.Count -gt 0) {
    Write-Output ('FAIL: ' + $missing.Count + ' listed outputs are missing from ' + $workspaceRoot)
    exit 1
}
Write-Output ('PASS: all ' + $present + ' listed outputs are present.')
exit 0
