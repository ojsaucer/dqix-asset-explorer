<# .SYNOPSIS
Copy-only restore of missing prepared workspace outputs.

.DESCRIPTION
Reads the active workspace stage-*.json manifests and copies listed outputs that are
missing on disk from a complete reference workspace copy. It holds the shared
'workspace' lock while it reads, checks and writes. Existing files are never overwritten.
Each copy creates a new target, computes the SHA-256 while copying, and checks the
bytes and hash against the manifest entry. A missing source or a copy error stops the
restore. It never changes a stage manifest or the ROM.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$Source
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path $repoRoot 'ci\Invoke-DqixExclusive.ps1')

function Read-DqixManifestFiles {
    param([string]$ManifestPath)
    $text = [IO.File]::ReadAllText($ManifestPath, [Text.Encoding]::UTF8)
    $filesMatch = [regex]::Match($text, '"Files"\s*:\s*\[', [Text.RegularExpressions.RegexOptions]::CultureInvariant)
    if (!$filesMatch.Success) { throw ('Manifest has no Files array: ' + $ManifestPath) }
    $tail = $text.Substring($filesMatch.Index + $filesMatch.Length)
    $pathFields = [regex]::Matches($tail, '"Path"\s*:', [Text.RegularExpressions.RegexOptions]::CultureInvariant).Count
    $pattern = '\{\s*"Path"\s*:\s*"(?<path>(?:[^"\\]|\\.)*)"\s*,\s*"SHA256"\s*:\s*"(?<sha>[0-9A-Fa-f]{64})"\s*,\s*"Bytes"\s*:\s*(?<bytes>\d+)\s*\}'
    $entries = New-Object 'System.Collections.Generic.List[object]'
    foreach ($match in [regex]::Matches($tail, $pattern, [Text.RegularExpressions.RegexOptions]::CultureInvariant)) {
        $path = $match.Groups['path'].Value.Replace('\\', '\').Replace('\"', '"')
        [void]$entries.Add([pscustomobject]@{
            Path = $path
            Sha256 = $match.Groups['sha'].Value.ToLowerInvariant()
            Bytes = [int64]$match.Groups['bytes'].Value
        })
    }
    if ($entries.Count -ne $pathFields -or $entries.Count -eq 0) {
        throw ('Manifest {0}: parsed {1} file entries but found {2} Path fields.' -f $ManifestPath, $entries.Count, $pathFields)
    }
    return $entries.ToArray()
}

function Test-DqixSafeRelativePath {
    param([string]$Path)
    return ($Path.Length -gt 0 -and $Path -notmatch '^[\\/]' -and $Path -notmatch '^[A-Za-z]:' -and $Path -notmatch '(^|\\)\.\.(\\|$)')
}

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Security.Cryptography;

public static class DqixWorkspaceRestoreFiles
{
    [ThreadStatic] private static SHA256 hasher;

    public static bool Exists(string path)
    {
        return File.Exists(path);
    }

    public static int SourceSizeState(string path, long expectedBytes)
    {
        if (!File.Exists(path)) return 0;
        return new FileInfo(path).Length == expectedBytes ? 1 : 2;
    }

    public static void CopyMissingVerified(string source, string target, string expectedSha, long expectedBytes)
    {
        string directory = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
        if (hasher == null) hasher = SHA256.Create();
        hasher.Initialize();
        bool complete = false;
        FileStream output = null;
        try
        {
            using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                byte[] buffer = new byte[65536];
                long total = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    hasher.TransformBlock(buffer, 0, read, buffer, 0);
                    total += read;
                }
                hasher.TransformFinalBlock(new byte[0], 0, 0);
                output.Dispose();
                output = null;
                if (total != expectedBytes)
                    throw new IOException("Copied byte count differs from manifest for " + target);
                string hash = BitConverter.ToString(hasher.Hash).Replace("-", "").ToLowerInvariant();
                if (!string.Equals(hash, expectedSha, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Copied SHA-256 differs from manifest for " + target);
            }
            complete = true;
        }
        finally
        {
            if (output != null) output.Dispose();
            if (!complete)
            {
                try { if (File.Exists(target)) File.Delete(target); } catch { }
            }
        }
    }
}
'@ -Language CSharp

$workspaceRoot = (Resolve-Path -LiteralPath $Workspace).Path
$sourceRoot = (Resolve-Path -LiteralPath $Source).Path
if (!(Test-Path -LiteralPath $workspaceRoot -PathType Container)) { throw ('Workspace folder not found: ' + $workspaceRoot) }
if (!(Test-Path -LiteralPath $sourceRoot -PathType Container)) { throw ('Source folder not found: ' + $sourceRoot) }
if ($workspaceRoot.TrimEnd('\') -ieq $sourceRoot.TrimEnd('\')) { throw 'Workspace and Source must be different folders.' }

$manifests = @(Get-ChildItem -LiteralPath $workspaceRoot -Filter 'stage-*.json' -File -ErrorAction Stop | Sort-Object Name)
if ($manifests.Count -eq 0) { throw ('No stage-*.json manifests found in ' + $workspaceRoot) }

$lockLease = $null
$exitCode = 0
try {
    $lockLease = Enter-DqixExclusive -Name 'workspace' -Operation 'Restore missing workspace outputs from reference copy (copy only)' -TimeoutSeconds 0
    Write-Output ('WORKSPACE: ' + $workspaceRoot)
    Write-Output ('SOURCE: ' + $sourceRoot)
    Write-Output 'LOCK: workspace'

    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $missingEntries = New-Object 'System.Collections.Generic.List[object]'
    $errors = New-Object 'System.Collections.Generic.List[string]'
    $totalListed = 0
    $existingSkipped = 0
    $checkedCount = 0

    foreach ($manifest in $manifests) {
        $entries = @(Read-DqixManifestFiles -ManifestPath $manifest.FullName)
        foreach ($entry in $entries) {
            $norm = $entry.Path.Replace('/', '\')
            if (!(Test-DqixSafeRelativePath $norm)) {
                [void]$errors.Add(('unsafe manifest path in {0}: {1}' -f $manifest.Name, $entry.Path))
                continue
            }
            $key = $norm.ToLowerInvariant()
            if (!$seen.Add($key)) { continue }
            $totalListed++
            $checkedCount++
            $target = [IO.Path]::Combine($workspaceRoot, $norm)
            if ([DqixWorkspaceRestoreFiles]::Exists($target)) {
                $existingSkipped++
            } else {
                $sourcePath = [IO.Path]::Combine($sourceRoot, $norm)
                $sourceState = [DqixWorkspaceRestoreFiles]::SourceSizeState($sourcePath, $entry.Bytes)
                if ($sourceState -eq 0) { [void]$errors.Add(('source file missing for {0}' -f $entry.Path)) }
                elseif ($sourceState -ne 1) { [void]$errors.Add(('source size differs for {0}' -f $entry.Path)) }
                else { [void]$missingEntries.Add([pscustomobject]@{ Entry = $entry; Target = $target; SourcePath = $sourcePath }) }
            }
            if (($checkedCount % 10000) -eq 0) {
                Write-Output ('PROGRESS checked={0} existing={1} to_copy={2} errors={3}' -f $checkedCount, $existingSkipped, $missingEntries.Count, $errors.Count)
            }
        }
    }

    Write-Output ('LISTED: ' + $totalListed)
    Write-Output ('EXISTING_SKIPPED: ' + $existingSkipped)
    Write-Output ('MISSING_TO_COPY: ' + $missingEntries.Count)
    if ($errors.Count -gt 0) {
        foreach ($problem in $errors) { Write-Output ('ERROR: ' + $problem) }
        Write-Output ('FAIL: preflight found ' + $errors.Count + ' path(s) that cannot be restored; no file was written.')
        $exitCode = 1
    } else {
        $copied = 0
        foreach ($item in $missingEntries) {
            [DqixWorkspaceRestoreFiles]::CopyMissingVerified($item.SourcePath, $item.Target, $item.Entry.Sha256, $item.Entry.Bytes)
            $copied++
            if (($copied % 2000) -eq 0) { Write-Output ('COPY_PROGRESS copied={0} of {1}' -f $copied, $missingEntries.Count) }
        }
        Write-Output ('COPIED_MISSING: ' + $copied)
        Write-Output ('REPLACED_MISMATCHED: 0')
        Write-Output ('REPLACED_PATHS_COUNT: 0')
        Write-Output 'PASS: restore copy completed; stage manifests were not changed.'
    }
} catch {
    Write-Output ('FAIL: ' + $_.Exception.Message)
    $exitCode = 1
} finally {
    if ($null -ne $lockLease) { Exit-DqixExclusive -Lease $lockLease }
}
exit $exitCode
