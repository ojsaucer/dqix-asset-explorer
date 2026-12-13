# Starts a fresh copy of the file of record with no arguments and no -Workspace, and answers whether
# it finds a workspace by itself and opens the library. The copy lives in its own empty folder, so
# nothing beside it can name a workspace. It lists every window the run opens, prints whether it said
# "No workspace was chosen.", closes what it started, and exits 0 only when the library opened and the
# sentence did not appear.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$ExpectedSHA256,
    [int]$WindowSeconds = 45
)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
public static class NoPathWin {
    public delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    public static string[] Titles(uint[] ids) {
        List<string> found = new List<string>();
        EnumWindows(delegate(IntPtr window, IntPtr parameter) {
            uint id; GetWindowThreadProcessId(window, out id);
            bool wanted = false;
            foreach (uint candidate in ids) if (candidate == id) wanted = true;
            if (!wanted) return true;
            StringBuilder text = new StringBuilder(512);
            GetWindowText(window, text, text.Capacity);
            string value = text.ToString();
            if (!String.IsNullOrEmpty(value)) found.Add((IsWindowVisible(window) ? "visible" : "hidden") + " | " + value);
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }
}
'@
function Say([string]$Line) { Write-Output $Line }
function ReadShared([string]$Path) {
    if (!(Test-Path -LiteralPath $Path)) { return '' }
    try {
        $stream = New-Object IO.FileStream($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        $reader = New-Object IO.StreamReader($stream)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose(); $stream.Dispose() }
    }
    catch { return '' }
}

$Exe = [IO.Path]::GetFullPath($Exe)
if (!(Test-Path -LiteralPath $Exe)) { Say "NO FILE: $Exe"; exit 2 }
$hash = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
Say "source file: $Exe"
Say "sha256: $hash"
if ($hash -ne $ExpectedSHA256.ToLowerInvariant()) { Say 'REFUSED: this is not the file of record.'; exit 2 }

$root = Join-Path $env:TEMP ('dqix-nopath-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $root 'app'
[void][IO.Directory]::CreateDirectory($app)
$copy = Join-Path $app 'DQIXAssetExplorer.exe'
Copy-Item -LiteralPath $Exe -Destination $copy
Say "copy: $copy"
Say "copy sha256: $((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant())"
Say "files beside the copy: $(@(Get-ChildItem -LiteralPath $app -Force).Count)"
Say 'arguments: none'
Say "workspace variables: DQIX_WORKSPACE='$($env:DQIX_WORKSPACE)' DQIX_VIEWER_WORKSPACE='$($env:DQIX_VIEWER_WORKSPACE)'"

$out = Join-Path $root 'stdout.txt'
$err = Join-Path $root 'stderr.txt'
$titles = @()
$parent = $null
try {
    $parent = Start-Process -FilePath $copy -WorkingDirectory $app -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt $WindowSeconds) {
        Start-Sleep -Milliseconds 500
        $ids = @(Get-Process -Name DQIXAssetExplorer -ErrorAction SilentlyContinue | Where-Object {
            try { $_.MainModule.FileName -eq $copy } catch { $false }
        } | ForEach-Object { [uint32]$_.Id })
        if ($ids.Count -gt 0) {
            $titles = @([NoPathWin]::Titles($ids))
            if (@($titles | Where-Object { $_ -match 'private library' }).Count -gt 0) { break }
        }
        if ($parent.HasExited -and $ids.Count -eq 0) { break }
    }
    Say "elapsed seconds: $([int]$watch.Elapsed.TotalSeconds)"
    Say "launched process exited: $($parent.HasExited)"
    if ($parent.HasExited) { Say "launched exit code: $($parent.ExitCode)" }
    $stdoutText = ReadShared $out
    $stderrText = ReadShared $err
    $all = $stdoutText + "`r`n" + $stderrText
    Say 'windows opened by this run:'
    if ($titles.Count -eq 0) { Say '  none' }
    foreach ($line in $titles) { Say ('  ' + $line) }
    Say "printed 'No workspace was chosen.': $($all -match 'No workspace was chosen')"
    $lines = @($all -split "`r?`n" | Where-Object { $_.Trim() })
    if ($lines.Count -eq 0) { Say 'output: none' }
    foreach ($line in ($lines | Select-Object -First 8)) { Say ('  output: ' + $line) }
    $opened = @($titles | Where-Object { $_ -match 'private library' }).Count -gt 0
    $said = $all -match 'No workspace was chosen'
    Say "RESULT: $(if ($opened -and !$said) { 'PASS' } else { 'FAIL' })"
}
finally {
    foreach ($candidate in @(Get-Process -Name DQIXAssetExplorer -ErrorAction SilentlyContinue)) {
        try { if ($candidate.MainModule.FileName -eq $copy) { if (!$candidate.HasExited) { $candidate.Kill(); $candidate.WaitForExit(5000) | Out-Null } } } catch { }
    }
    Start-Sleep -Seconds 1
    $left = @(Get-Process -Name DQIXAssetExplorer -ErrorAction SilentlyContinue | Where-Object { try { $_.MainModule.FileName -eq $copy } catch { $false } }).Count
    Say "closed: $($left -eq 0)"
}
if ((@($titles | Where-Object { $_ -match 'private library' }).Count -gt 0) -and !((ReadShared $out) + (ReadShared $err) -match 'No workspace was chosen')) { exit 0 }
exit 1
