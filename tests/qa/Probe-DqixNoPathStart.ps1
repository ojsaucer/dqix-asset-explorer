# Proves both starts of an exe that sits alone in a folder, with no arguments and no workspace variable:
#   A. the first start opens the folder chooser; the probe chooses the prepared workspace; the library
#      opens, and a record of that workspace appears beside the exe named workspace.json;
#   B. a second start of the same copy reads that record, opens the same workspace with no chooser, and
#      leaves the prepared files byte for byte as they were.
# The probe refuses a file whose hash is not the one given, and closes every window it opened.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$ExpectedSHA256,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [int]$WindowSeconds = 60,
    [string]$AppFolder
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
public static class NP {
    public delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    public static IntPtr FindWindowFor(uint[] ids, string mustContain) {
        IntPtr hit = IntPtr.Zero;
        EnumWindows(delegate(IntPtr window, IntPtr parameter) {
            uint id; GetWindowThreadProcessId(window, out id);
            bool wanted = false;
            foreach (uint candidate in ids) if (candidate == id) wanted = true;
            if (!wanted || !IsWindowVisible(window)) return true;
            StringBuilder text = new StringBuilder(512);
            GetWindowText(window, text, text.Capacity);
            string value = text.ToString();
            if (value.Length == 0) return true;
            if (mustContain == null || value.IndexOf(mustContain, StringComparison.OrdinalIgnoreCase) >= 0) { hit = window; return false; }
            return true;
        }, IntPtr.Zero);
        return hit;
    }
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
            if (value.Length > 0) found.Add((IsWindowVisible(window) ? "visible" : "hidden") + " | " + value);
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }
}
'@
function Say([string]$Line) { Write-Output $Line }
function Ids([string]$path) {
    @(Get-Process -Name DQIXAssetExplorer -ErrorAction SilentlyContinue | Where-Object {
        try { $_.MainModule.FileName -eq $path } catch { $false }
    } | ForEach-Object { [uint32]$_.Id })
}
function WaitFor([string]$path, [string]$titlePart, [int]$seconds) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt $seconds) {
        Start-Sleep -Milliseconds 500
        $ids = Ids $path
        if ($ids.Count -eq 0) { continue }
        $hit = [NP]::FindWindowFor($ids, $titlePart)
        if ($hit -ne [IntPtr]::Zero) { return $hit }
    }
    return [IntPtr]::Zero
}
function CloseAll([string]$path) {
    foreach ($candidate in @(Get-Process -Name DQIXAssetExplorer -ErrorAction SilentlyContinue)) {
        try {
            if ($candidate.MainModule.FileName -ne $path) continue
            if (!$candidate.HasExited) { $null = $candidate.CloseMainWindow(); Start-Sleep -Seconds 2 }
            if (!$candidate.HasExited) { $candidate.Kill(); $candidate.WaitForExit(5000) | Out-Null }
        }
        catch { }
    }
    Start-Sleep -Seconds 2
    return ((Ids $path).Count -eq 0)
}
# Every prepared file, by path, length and write time: a walk that reads no content and stays fast on a
# build of 154,000 files. The records that say what the build is get their bytes read as well, so a
# rewrite of a record cannot hide behind an unchanged length.
$skipFolders = @('Runtime')
function DataManifest([string]$root) {
    $lines = New-Object System.Collections.Generic.List[string]
    $total = 0L
    foreach ($file in [IO.Directory]::EnumerateFiles($root, '*', [IO.SearchOption]::AllDirectories)) {
        $relative = $file.Substring($root.Length).TrimStart('\')
        $top = ($relative -split '\\')[0]
        if ($skipFolders -contains $top) { continue }
        $info = New-Object IO.FileInfo($file)
        $total += $info.Length
        $lines.Add($relative + '|' + $info.Length + '|' + $info.LastWriteTimeUtc.Ticks)
    }
    $lines.Sort([StringComparer]::Ordinal)
    return [pscustomobject]@{ Text = ($lines -join "`n"); Count = $lines.Count; Bytes = $total }
}
function KeyHashes([string]$build) {
    $lines = New-Object System.Collections.Generic.List[string]
    $files = New-Object System.Collections.Generic.List[string]
    foreach ($name in @('preparation-run.json', 'preparation-identity.json', 'stage-extraction.json', 'stage-fonts.json', 'stage-symbols.json', 'stage-2d.json', 'stage-maps.json', 'stage-candidates.json', 'stage-context.json', 'stage-metadata.json', 'stage-library.json', 'stage-checkpoint.json')) {
        $path = Join-Path $build $name
        if (Test-Path -LiteralPath $path) { $files.Add($path) }
    }
    $checkpoint = Join-Path $build 'checkpoint'
    if (Test-Path -LiteralPath $checkpoint) { foreach ($f in [IO.Directory]::GetFiles($checkpoint)) { $files.Add($f) } }
    foreach ($path in $files) {
        $lines.Add([IO.Path]::GetFileName($path) + '|' + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)
    }
    $lines.Sort([StringComparer]::Ordinal)
    return [pscustomobject]@{ Text = ($lines -join "`n"); Count = $lines.Count }
}
function HashOf([string]$text) {
    if ([String]::IsNullOrEmpty($text)) { return 'empty' }
    return [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '').ToLowerInvariant()
}

$Exe = [IO.Path]::GetFullPath($Exe)
$Workspace = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $Exe)) { Say "NO FILE: $Exe"; exit 2 }
if (!(Test-Path -LiteralPath $Workspace)) { Say "NO WORKSPACE: $Workspace"; exit 2 }
$hash = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
Say "source file: $Exe"
Say "sha256: $hash"
if ($hash -ne $ExpectedSHA256.ToLowerInvariant()) { Say 'REFUSED: this is not the file of record.'; exit 2 }

if ([String]::IsNullOrEmpty($AppFolder)) { $AppFolder = Join-Path $env:TEMP ('dqix-nopath-' + [guid]::NewGuid().ToString('N')) }
$app = Join-Path $AppFolder 'app'
[void][IO.Directory]::CreateDirectory($app)
$copy = Join-Path $app 'DQIXAssetExplorer.exe'
Copy-Item -LiteralPath $Exe -Destination $copy
Say "copy: $copy"
Say "copy sha256: $((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant())"
Say "files beside the copy before any start: $(@(Get-ChildItem -LiteralPath $app -Force).Count)"
$recordFile = Join-Path $app 'workspace.json'
Say "record before any start: $(Test-Path -LiteralPath $recordFile)"
Say "workspace given to the chooser: $Workspace"
Say "workspace variables: DQIX_WORKSPACE='$($env:DQIX_WORKSPACE)' DQIX_VIEWER_WORKSPACE='$($env:DQIX_VIEWER_WORKSPACE)'"

$resultA = $false
$resultB = $false
$chooserSeen = $false
try {
    # ---- A: first start, chooser, choose the folder ----
    Say ''
    Say '--- start A: first start, no arguments ---'
    $a = Start-Process -FilePath $copy -WorkingDirectory $app -PassThru
    $chooser = WaitFor $copy 'Choose the folder DQIX Asset Explorer keeps its data in.' $WindowSeconds
    Say "chooser window handle: $chooser"
    if ($chooser -ne [IntPtr]::Zero) {
        $chooserSeen = $true
        $null = [NP]::SetForegroundWindow($chooser)
        Start-Sleep -Milliseconds 800
        [System.Windows.Forms.SendKeys]::SendWait($Workspace)
        Start-Sleep -Milliseconds 800
        [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
        Say 'chooser driven: the workspace path was typed and Enter was sent'
    }
    $libraryA = WaitFor $copy 'private library' $WindowSeconds
    Say "library window handle: $libraryA"
    if ($libraryA -ne [IntPtr]::Zero) {
        Say "library window title: $(([NP]::Titles((Ids $copy))) -join ' ; ')"
    }
    $recordWritten = Test-Path -LiteralPath $recordFile
    Say "record after start A: $recordWritten"
    if ($recordWritten) { Say ('  ' + ((Get-Content -LiteralPath $recordFile -Raw) -replace "`r?`n", ' ')) }
    $closedA = CloseAll $copy
    Say "start A closed: $closedA"
    $resultA = $chooserSeen -and ($libraryA -ne [IntPtr]::Zero) -and $recordWritten -and $closedA

    Say ''
    Say '--- data before start B ---'
    $build = @([IO.Directory]::GetDirectories((Join-Path $Workspace 'a5bbe96f69256d97')) | Select-Object -First 1)
    Say "build folder: $build"
    $before = DataManifest $Workspace
    $beforeHash = HashOf $before.Text
    Say "prepared files walked (Runtime not counted): $($before.Count)"
    Say "prepared bytes walked: $($before.Bytes)"
    Say "path/length/time manifest sha256: $beforeHash"
    $keysBefore = KeyHashes $build
    Say "records read: $($keysBefore.Count), sha256: $(HashOf $keysBefore.Text)"

    # ---- B: second start, nothing but the record ----
    Say ''
    Say '--- start B: second start, no arguments ---'
    $b = Start-Process -FilePath $copy -WorkingDirectory $app -PassThru
    $libraryB = WaitFor $copy 'private library' $WindowSeconds
    Say "library window handle: $libraryB"
    $chooserB = [NP]::FindWindowFor((Ids $copy), 'Choose the folder')
    Say "chooser seen during start B: $($chooserB -ne [IntPtr]::Zero)"
    if ($libraryB -ne [IntPtr]::Zero) {
        $titles = [NP]::Titles((Ids $copy))
        Say "window titles during start B: $($titles -join ' ; ')"
        Start-Sleep -Seconds 3
        $stillThere = [NP]::FindWindowFor((Ids $copy), 'private library')
        Say "library still there after 3 s: $($stillThere -ne [IntPtr]::Zero)"
    }
    $closedB = CloseAll $copy
    Say "start B closed: $closedB"
    $after = DataManifest $Workspace
    $afterHash = HashOf $after.Text
    Say "prepared files walked after start B: $($after.Count)"
    Say "manifest after start B sha256: $afterHash"
    Say "same paths, lengths and times: $($beforeHash -eq $afterHash)"
    $keysAfter = KeyHashes $build
    Say "records after start B sha256: $(HashOf $keysAfter.Text)"
    Say "same record bytes: $(HashOf $keysBefore.Text) -eq $(HashOf $keysAfter.Text) = $((HashOf $keysBefore.Text) -eq (HashOf $keysAfter.Text))"
    $identical = ($beforeHash -eq $afterHash) -and ((HashOf $keysBefore.Text) -eq (HashOf $keysAfter.Text))
    $resultB = ($libraryB -ne [IntPtr]::Zero) -and ($chooserB -eq [IntPtr]::Zero) -and $closedB -and $identical
}
finally {
    $null = CloseAll $copy
}
Say ''
Say "start A (chooser, choose, open, record written): $(if ($resultA) { 'PASS' } else { 'FAIL' })"
Say "start B (record read, no chooser, same files): $(if ($resultB) { 'PASS' } else { 'FAIL' })"
Say "RESULT: $(if ($resultA -and $resultB) { 'PASS' } else { 'FAIL' })"
Say "copy folder: $AppFolder"
if ($resultA -and $resultB) { exit 0 } else { exit 1 }
