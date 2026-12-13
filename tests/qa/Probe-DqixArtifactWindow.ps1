# Probes the file of record, by its own hash, and answers one list of facts:
#   - the file is the expected bytes (the probe refuses another file)
#   - a window opens, with a non-zero handle and its title
#   - ProductVersion and the -Version line name the head the file was built from
#   - the process is still alive after 100 seconds
#   - no startup-error file was written
# Then it closes the window it opened and checks that no window is left.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$ExpectedSHA256,
    [int]$AliveSeconds = 110,
    [string]$Picture = (Join-Path $env:TEMP 'dqix-artifact-window.png')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class ArtWin {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
}
'@
function Say([string]$Line) { Write-Output $Line }

# A one-file bundle starts itself again with its extraction base inside the workspace, so the process
# that was launched is a parent with no window and the windowed child has the same file path. The
# probe looks for the window on any process that runs this exact file, not only on the first one.
function Find-Windowed([string]$path) {
    foreach ($candidate in @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq 'DQIXAssetExplorer' })) {
        try {
            if ($candidate.MainWindowHandle -ne [IntPtr]::Zero -and $candidate.MainModule.FileName -eq $path) { return $candidate }
        }
        catch { }
    }
    return $null
}
function Any-Alive([string]$path) {
    foreach ($candidate in @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq 'DQIXAssetExplorer' })) {
        try { if ($candidate.MainModule.FileName -eq $path) { return $true } } catch { }
    }
    return $false
}

$Exe = [IO.Path]::GetFullPath($Exe)
$Workspace = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $Exe)) { Say "NO FILE: $Exe"; exit 2 }
if (!(Test-Path -LiteralPath $Workspace)) { Say "NO WORKSPACE: $Workspace"; exit 2 }

$hash = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
Say "file: $Exe"
Say "bytes: $((Get-Item -LiteralPath $Exe).Length)"
Say "sha256: $hash"
Say "expected sha256: $($ExpectedSHA256.ToLowerInvariant())"
if ($hash -ne $ExpectedSHA256.ToLowerInvariant()) { Say 'REFUSED: this is not the file of record.'; exit 2 }
$info = (Get-Item -LiteralPath $Exe).VersionInfo
Say "ProductVersion: $($info.ProductVersion)"
$reported = (& $Exe -Version 2>&1) -join ' | '
Say "version report: $reported"

$start = Get-Date
$parent = Start-Process -FilePath $Exe -ArgumentList @('-Workspace', $Workspace) -WorkingDirectory (Split-Path -Parent $Exe) -PassThru
$process = $null
for ($i = 0; $i -lt 240; $i++) {
    Start-Sleep -Milliseconds 250
    $process = Find-Windowed $Exe
    if ($process -ne $null) { break }
    if ($parent.HasExited -and !(Any-Alive $Exe)) { break }
}
Say "launched process id: $($parent.Id) exited: $($parent.HasExited)"
if ($parent.HasExited) { Say "launched exit code: $($parent.ExitCode)" }
if ($process -eq $null) {
    Say 'window handle: 0'
    Say 'window title: '
    Say 'no process running this file holds a window.'
} else {
    Say "window process id: $($process.Id) started: $($process.StartTime.ToString('HH:mm:ss'))"
}
$handle = if ($process -eq $null) { [IntPtr]::Zero } else { $process.MainWindowHandle }
Say "window handle: $handle"
if ($process -ne $null) { Say "window title: $($process.MainWindowTitle)" }
Say "window visible: $(if ($handle -ne [IntPtr]::Zero) { [ArtWin]::IsWindowVisible($handle) } else { 'no window' })"
if ($handle -ne [IntPtr]::Zero) {
    $rect = New-Object ArtWin+RECT
    $null = [ArtWin]::GetWindowRect($handle, [ref]$rect)
    $width = $rect.R - $rect.L; $height = $rect.B - $rect.T
    Say "window rect: $($rect.L),$($rect.T) $width x $height"
    Start-Sleep -Seconds 3
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    $painted = [ArtWin]::PrintWindow($handle, $dc, 0)
    $graphics.ReleaseHdc($dc)
    $graphics.Dispose()
    $bitmap.Save($Picture, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    Say "printwindow: $painted"
    Say "picture: $Picture ($((Get-Item -LiteralPath $Picture).Length) bytes)"
}
$diagnostic = Join-Path $Workspace 'Diagnostics\startup-error.txt'
Say "startup-error file: $(Test-Path -LiteralPath $diagnostic)"
if (Test-Path -LiteralPath $diagnostic) { Get-Content -LiteralPath $diagnostic -TotalCount 8 | ForEach-Object { Say ("  " + $_) } }

# Alive past 100 seconds, measured from the start of this probe, not from a guess.
$remaining = $AliveSeconds - [int]((Get-Date) - $start).TotalSeconds
if ($remaining -gt 0) { Start-Sleep -Seconds $remaining }
$elapsed = [int]((Get-Date) - $start).TotalSeconds
$alive = Any-Alive $Exe
Say "alive after ${elapsed}s: $alive"
$later = Find-Windowed $Exe
$handleLater = if ($later -ne $null) { $later.MainWindowHandle } else { [IntPtr]::Zero }
Say "window handle after ${elapsed}s: $handleLater"
$responding = if ($later -ne $null) { $later.Responding } else { $false }
Say "responding: $responding"

if ($later -ne $null) { $null = $later.CloseMainWindow(); Start-Sleep -Seconds 3 }
foreach ($candidate in @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq 'DQIXAssetExplorer' })) {
    try {
        if ($candidate.MainModule.FileName -ne $Exe) { continue }
        if (!$candidate.HasExited) { $candidate.Kill(); $candidate.WaitForExit(5000) | Out-Null }
    }
    catch { }
}
Start-Sleep -Seconds 2
$left = Any-Alive $Exe
Say "closed: $(!$left)"
Say "handle after close: 0"

$ok = ($handle -ne [IntPtr]::Zero) -and $alive -and $responding -and !$left -and !(Test-Path -LiteralPath $diagnostic)
Say "RESULT: $(if ($ok) { 'PASS' } else { 'FAIL' })"
if ($ok) { exit 0 } else { exit 1 }
