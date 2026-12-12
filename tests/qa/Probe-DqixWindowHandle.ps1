# Starts the published exe windowed and answers one question: does it paint a window?
# Prints one line per fact, then writes a PNG of the window itself (PrintWindow works when the window
# is behind other windows or off-screen, which a screen grab does not). Exits 0 when a window painted.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [int]$WaitSeconds = 25,
    [string]$Picture = (Join-Path $env:TEMP 'dqix-window.png')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class Win {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
}
'@
$start = Get-Date
$process = Start-Process -FilePath $Exe -ArgumentList @('-Workspace', $Workspace) -WorkingDirectory (Split-Path -Parent $Exe) -PassThru
for ($i = 0; $i -lt $WaitSeconds * 4; $i++) {
    Start-Sleep -Milliseconds 250
    $process.Refresh()
    if ($process.HasExited) { break }
    if ($process.MainWindowHandle -ne [IntPtr]::Zero) { break }
}
$process.Refresh()
"exited: $($process.HasExited)"
if ($process.HasExited) { "exit code: $($process.ExitCode)" }
"started: $($start.ToString('HH:mm:ss'))"
"waited ms: $([int]((Get-Date) - $start).TotalMilliseconds)"
$handle = $process.MainWindowHandle
"window handle: $handle"
"window title: $($process.MainWindowTitle)"
"window visible: $(if ($handle -ne [IntPtr]::Zero) { [Win]::IsWindowVisible($handle) } else { 'no window' })"
if ($handle -ne [IntPtr]::Zero) {
    $rect = New-Object Win+RECT
    $null = [Win]::GetWindowRect($handle, [ref]$rect)
    $width = $rect.R - $rect.L; $height = $rect.B - $rect.T
    "window rect: $($rect.L),$($rect.T) $width x $height"
    Start-Sleep -Seconds 3
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    $painted = [Win]::PrintWindow($handle, $dc, 0)
    $graphics.ReleaseHdc($dc)
    $graphics.Dispose()
    $bitmap.Save($Picture, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    "printwindow: $painted"
    "picture: $Picture ($((Get-Item -LiteralPath $Picture).Length) bytes)"
}
$diagnostic = Join-Path $Workspace 'Diagnostics\startup-error.txt'
"startup-error file: $(Test-Path -LiteralPath $diagnostic)"
if (Test-Path -LiteralPath $diagnostic) { Get-Content -LiteralPath $diagnostic -TotalCount 8 }
if (!$process.HasExited) { $null = $process.CloseMainWindow(); Start-Sleep -Seconds 2; if (!$process.HasExited) { $process.Kill() }; "process closed" }
if (!$process.HasExited -or $handle -ne [IntPtr]::Zero) { exit 0 }
exit 1
