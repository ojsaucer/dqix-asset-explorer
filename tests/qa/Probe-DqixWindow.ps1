# Probe one packaged exe through its real window, on a private Windows desktop.
#
# It answers these questions with evidence, for one executable hash:
#   1. Does the normal start (the double-click path) paint a window?
#   2. Does it show a dialog first? The full dialog text is printed.
#   3. With -DismissDialog, does the viewer open after the dialog is answered?
#   4. What controls does the window expose (UI Automation), so a test can drive it?
#   5. Does the window paint pixels (PrintWindow), or only report a handle?
#
# Nothing appears on the desktop in use. Only the process tree this run starts is killed.
#
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/qa/Probe-DqixWindow.ps1 `
#     -Exe <folder>\DQIXAssetExplorer.exe -Workspace <prepared ws> -Out <folder> `
#     [-Seconds 90] [-DismissDialog] [-Receipt <file>] [-Prefix dialog]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$Out,
    [int]$Seconds = 90,
    # Start this program instead of the exe, with -RawArguments as its command line. Used to run the
    # exe through cmd.exe so its stderr can be written to a file.
    [string]$StartExe,
    [string]$RawArguments,
    [switch]$DismissDialog,
    # Close the window the way a user does (WM_CLOSE), wait for the process to end, and report the exit
    # code and the processes left. Without it the probe ends by killing the tree.
    [switch]$CleanClose,
    # Start the program on the private desktop and wait for it to end, without looking for a window.
    # For a headless run (-SelfCheck, -SelfTest) whose exit code is the whole result.
    [switch]$WaitExit,
    [int]$WaitSeconds = 1800,
    [int]$AfterDialogSeconds = 120,
    [string]$Prefix = 'probe',
    [string]$Receipt
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Exe = [IO.Path]::GetFullPath($Exe)
$workspace = [IO.Path]::GetFullPath($Workspace)
$outDir = [IO.Path]::GetFullPath($Out)
[void][IO.Directory]::CreateDirectory($outDir)
if (!(Test-Path -LiteralPath $Exe)) { throw "No executable at $Exe" }
if (!(Test-Path -LiteralPath $workspace)) { throw "No workspace at $workspace" }
$log = [Collections.Generic.List[string]]::new()
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }

Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class DqixWindowProbe
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct STARTUPINFO
    {
        public int cb;
        public string lpReserved;
        public string lpDesktop;
        public string lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    public delegate bool EnumProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr attributes);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool EnumDesktopWindows(IntPtr desktop, EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, StringBuilder lParam);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetDlgCtrlID(IntPtr window);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    static IntPtr gProcess = IntPtr.Zero;
    // The launcher exits after it hands over to its restarted child, so this is the final code.
    public static int WaitExit(int milliseconds)
    {
        if (gProcess == IntPtr.Zero) return -1;
        if (WaitForSingleObject(gProcess, (uint)milliseconds) != 0) return -1;
        uint code; if (!GetExitCodeProcess(gProcess, out code)) return -1;
        return (int)code;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string application, string commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint flags, IntPtr environment, string currentDirectory, ref STARTUPINFO startup, out PROCESS_INFORMATION process);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    const uint DesktopAll = 0x10000000;
    const uint CreateNoWindow = 0x08000000;
    const uint StartfUseShowWindow = 0x00000001;

    public static IntPtr Open(string name) { return CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, DesktopAll, IntPtr.Zero); }
    public static void Close(IntPtr desktop) { CloseDesktop(desktop); }

    public static int Start(string desktopName, string exe, string arguments, string directory, out string error)
    {
        STARTUPINFO startup = new STARTUPINFO();
        startup.cb = Marshal.SizeOf(typeof(STARTUPINFO));
        startup.lpDesktop = desktopName;
        startup.dwFlags = (int)StartfUseShowWindow;
        startup.wShowWindow = 5; // SW_SHOW: a real window, not a hidden one.
        PROCESS_INFORMATION process;
        string line = "\"" + exe + "\" " + arguments;
        bool started = CreateProcess(exe, line, IntPtr.Zero, IntPtr.Zero, false, CreateNoWindow, IntPtr.Zero, directory, ref startup, out process);
        if (!started) { error = "CreateProcess failed: " + Marshal.GetLastWin32Error(); return 0; }
        gProcess = process.hProcess;
        error = null;
        return process.dwProcessId;
    }

    // Every top-level window on the desktop: pid, class, title.
    public static string[] Windows(IntPtr desktop)
    {
        List<string> lines = new List<string>();
        EnumProc callback = delegate(IntPtr window, IntPtr parameter)
        {
            StringBuilder name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            StringBuilder text = new StringBuilder(2048);
            SendMessage(window, 0x000D, new IntPtr(text.Capacity), text);
            int pid; GetWindowThreadProcessId(window, out pid);
            lines.Add(pid + "\t" + name + "\t" + (text.ToString() ?? "").Replace("\r\n", " / "));
            return true;
        };
        EnumDesktopWindows(desktop, callback, IntPtr.Zero);
        return lines.ToArray();
    }

    // One dialog: its own text, then every child control's class, id and text.
    public static string[] Dialog(IntPtr dialog)
    {
        List<string> lines = new List<string>();
        StringBuilder title = new StringBuilder(512);
        SendMessage(dialog, 0x000D, new IntPtr(title.Capacity), title);
        lines.Add("DIALOG TITLE: " + title.ToString());
        EnumProc childCallback = delegate(IntPtr child, IntPtr unused)
        {
            StringBuilder class_ = new StringBuilder(256);
            GetClassName(child, class_, class_.Capacity);
            StringBuilder body = new StringBuilder(8192);
            SendMessage(child, 0x000D, new IntPtr(body.Capacity), body);
            lines.Add("  " + class_ + " id=" + GetDlgCtrlID(child) + " | " + body.ToString());
            return true;
        };
        EnumChildWindows(dialog, childCallback, IntPtr.Zero);
        return lines.ToArray();
    }

    // The largest visible top-level viewer window on the desktop. The app restarts itself, so the
    // window does not belong to the process this run started; the class, not the pid, is the test.
    public static IntPtr Viewer(IntPtr desktop)
    {
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        EnumProc callback = delegate(IntPtr window, IntPtr parameter)
        {
            if (!IsWindowVisible(window)) return true;
            StringBuilder name = new StringBuilder(256); GetClassName(window, name, name.Capacity);
            string class_ = name.ToString();
            if (class_.IndexOf("WindowsForms", StringComparison.Ordinal) != 0) return true;
            RECT r; if (!GetWindowRect(window, out r)) return true;
            long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea) { bestArea = area; best = window; }
            return true;
        };
        EnumDesktopWindows(desktop, callback, IntPtr.Zero);
        return best;
    }

    // The first visible dialog window (#32770) on the desktop, or zero.
    public static IntPtr FirstDialog(IntPtr desktop)
    {
        IntPtr found = IntPtr.Zero;
        EnumProc callback = delegate(IntPtr window, IntPtr parameter)
        {
            if (!IsWindowVisible(window)) return true;
            StringBuilder name = new StringBuilder(256); GetClassName(window, name, name.Capacity);
            if (name.ToString() == "#32770") { found = window; return false; }
            return true;
        };
        EnumDesktopWindows(desktop, callback, IntPtr.Zero);
        return found;
    }

    // Click the first button of a dialog (usually OK) and say which one was pressed.
    public static string ClickDefault(IntPtr dialog, out bool clicked)
    {
        IntPtr button = IntPtr.Zero; string label = "";
        EnumProc childCallback = delegate(IntPtr child, IntPtr unused)
        {
            StringBuilder class_ = new StringBuilder(256);
            GetClassName(child, class_, class_.Capacity);
            if (class_.ToString() == "Button" && button == IntPtr.Zero)
            {
                button = child;
                StringBuilder body = new StringBuilder(512);
                SendMessage(child, 0x000D, new IntPtr(body.Capacity), body);
                label = body.ToString();
            }
            return true;
        };
        EnumChildWindows(dialog, childCallback, IntPtr.Zero);
        clicked = false;
        if (button == IntPtr.Zero) return "";
        SendMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
        clicked = true;
        return label;
    }

    public static bool Paint(IntPtr window, IntPtr dc) { return PrintWindow(window, dc, 0); }

    // A clean close: the same message a user's close box sends.
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    // PW_RENDERFULLCONTENT asks for the composed window, which is what a screen reader sees.
    public static bool PaintFull(IntPtr window, IntPtr dc) { return PrintWindow(window, dc, 2); }
}
'@

Say "EXE: $Exe"
Say ("EXE SIZE: " + (Get-Item -LiteralPath $Exe).Length + " bytes")
Say ("EXE SHA256: " + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant())
$version = (Get-Item -LiteralPath $Exe).VersionInfo
Say ("EXE PRODUCT VERSION: " + $version.ProductVersion)
Say "WORKSPACE: $workspace"
Say ''

$desktopName = 'DQIXPROBE-' + [guid]::NewGuid().ToString('N')
$desktop = [DqixWindowProbe]::Open($desktopName)
if ($desktop -eq [IntPtr]::Zero) {
    Say ("PRIVATE DESKTOP: FAILED, Win32 " + [Runtime.InteropServices.Marshal]::GetLastWin32Error())
    return
}
Say "PRIVATE DESKTOP: $desktopName"

$startError = $null
$arguments = '-Workspace "' + $workspace + '"'
$launchExe = $Exe
if (![string]::IsNullOrEmpty($StartExe)) { $launchExe = $StartExe; $arguments = $RawArguments }
$startedPid = [DqixWindowProbe]::Start($desktopName, $launchExe, $arguments, (Split-Path -Parent $Exe), [ref]$startError)
Say "COMMAND: `"$launchExe`" $arguments"
if ($startedPid -eq 0) { Say "START: $startError"; [DqixWindowProbe]::Close($desktop); return }
Say "PID STARTED: $startedPid"

# A run whose whole result is its exit code: start it on the private desktop, wait, report the code.
if ($WaitExit) {
    $code = [DqixWindowProbe]::WaitExit($WaitSeconds * 1000)
    Say ("EXIT CODE: " + $(if ($code -ge 0) { $code } else { 'still running after ' + $WaitSeconds + ' s' }))
    Start-Sleep -Seconds 2
    $left = @(Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue)
    Say ("PROCESSES LEFT: " + $left.Count)
    foreach ($one in $left) { try { $one.Kill() } catch { } }
    [DqixWindowProbe]::Close($desktop)
    if (![String]::IsNullOrEmpty($Receipt)) {
        $header = @("Window probe, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
        [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
        Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
    }
    if ($code -eq 0) { exit 0 } else { exit 1 }
}

function Capture-Png([IntPtr]$handle, [string]$name) {
    Add-Type -AssemblyName System.Drawing
    $rect = New-Object DqixWindowProbe+RECT
    [void][DqixWindowProbe]::GetWindowRect($handle, [ref]$rect)
    $w = $rect.Right - $rect.Left; $h = $rect.Bottom - $rect.Top
    if ($w -le 0 -or $h -le 0) { Say "RECT: empty, no capture"; return }
    Say ("RECT: " + $w + "x" + $h)
    $bitmap = New-Object System.Drawing.Bitmap($w, $h)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    $painted = [DqixWindowProbe]::PaintFull($handle, $dc)
    if (-not $painted) { $painted = [DqixWindowProbe]::Paint($handle, $dc) }
    $graphics.ReleaseHdc($dc); $graphics.Dispose()
    $png = Join-Path $outDir ($Prefix + '-' + $name + '.png')
    $bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png); $bitmap.Dispose()
    $opaque = 0; $colored = 0; $sample = [System.Drawing.Bitmap]::FromFile($png)
    for ($x = 0; $x -lt $sample.Width; $x += 17) { for ($y = 0; $y -lt $sample.Height; $y += 17) { $c = $sample.GetPixel($x, $y); if ($c.A -gt 8) { $opaque++ }; if ($c.R -gt 8 -or $c.G -gt 8 -or $c.B -gt 8) { $colored++ } } }
    $sample.Dispose()
    Say ("PRINTWINDOW: " + $painted + "  PNG: " + $png)
    Say ("PIXELS: " + $opaque + " sampled points are opaque, " + $colored + " are not black")
}

$watch = [Diagnostics.Stopwatch]::StartNew()
$viewer = [IntPtr]::Zero
$dialog = [IntPtr]::Zero
# The app's own process, kept so its own exit code is the one reported, not a launcher's.
$appProcess = $null
# The launcher hands over to a restarted child and exits, so the window is awaited by time and by the
# presence of any DQIXAssetExplorer process, not by the pid this run started.
while ($watch.Elapsed.TotalSeconds -lt $Seconds) {
    Start-Sleep -Seconds 2
    $dialog = [DqixWindowProbe]::FirstDialog($desktop)
    $viewer = [DqixWindowProbe]::Viewer($desktop)
    if ($dialog -ne [IntPtr]::Zero -or $viewer -ne [IntPtr]::Zero) { break }
    $alive = @(Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue)
    if ($alive.Count -eq 0) { Say 'APP: no DQIXAssetExplorer process is alive'; break }
    if ($appProcess -eq $null) { $appProcess = $alive[0] }
}
Say ("AFTER " + [Math]::Round($watch.Elapsed.TotalSeconds, 1) + " s: DIALOG=" + $dialog + " VIEWER=" + $viewer)
if ($dialog -eq [IntPtr]::Zero -and $viewer -eq [IntPtr]::Zero) {
    $launcherCode = [DqixWindowProbe]::WaitExit(8000)
    $appCode = $null
    if ($appProcess -ne $null) { try { $appProcess.Refresh(); if ($appProcess.HasExited) { $appCode = $appProcess.ExitCode } } catch { $appCode = $null } }
    if ($appCode -ne $null) { Say ("APP EXIT CODE: " + $appCode) }
    elseif (![string]::IsNullOrEmpty($StartExe)) { Say "APP EXIT CODE: not observed; the app was started through " + [IO.Path]::GetFileName($StartExe) }
    if (![string]::IsNullOrEmpty($StartExe)) { Say ("LAUNCHER EXIT CODE: " + $(if ($launcherCode -ge 0) { $launcherCode } else { 'still running' }) + " (" + [IO.Path]::GetFileName($StartExe) + ")") }
}
Say 'WINDOW LIST (pid, class, title):'
foreach ($line in [DqixWindowProbe]::Windows($desktop)) { Say ("  " + $line) }

if ($dialog -ne [IntPtr]::Zero) {
    Say 'DIALOG TEXT:'
    foreach ($line in [DqixWindowProbe]::Dialog($dialog)) { Say ("  " + $line) }
    Capture-Png $dialog 'dialog'
    if ($DismissDialog) {
        $pressed = $false
        $label = [DqixWindowProbe]::ClickDefault($dialog, [ref]$pressed)
        Say ("DIALOG BUTTON PRESSED: " + $pressed + " `"" + $label + "`"")
        $watch2 = [Diagnostics.Stopwatch]::StartNew()
        while ($watch2.Elapsed.TotalSeconds -lt $AfterDialogSeconds) {
            Start-Sleep -Seconds 2
            $dialog2 = [DqixWindowProbe]::FirstDialog($desktop)
            $viewer = [DqixWindowProbe]::Viewer($desktop)
            if ($viewer -ne [IntPtr]::Zero -or ($dialog2 -ne [IntPtr]::Zero -and $dialog2 -ne $dialog)) { break }
        }
        Say ("AFTER DISMISS: " + [Math]::Round($watch2.Elapsed.TotalSeconds, 1) + " s, VIEWER=" + $viewer)
        if ($dialog2 -ne [IntPtr]::Zero -and $dialog2 -ne $dialog) {
            Say 'NEXT DIALOG TEXT:'
            foreach ($line in [DqixWindowProbe]::Dialog($dialog2)) { Say ("  " + $line) }
        }
        foreach ($line in [DqixWindowProbe]::Windows($desktop)) { Say ("  " + $line) }
    }
}

if ($viewer -ne [IntPtr]::Zero) {
    Capture-Png $viewer 'viewer'
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($viewer)
        Say ("UIA ROOT: " + $root.Current.Name + " | " + $root.Current.ControlType.ProgrammaticName + " | class " + $root.Current.ClassName)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        Say ("UIA CONTROLS: " + $all.Count)
        $shown = 0
        foreach ($element in $all) {
            if ($shown -ge 140) { Say '  ... (stopped at 140)'; break }
            $current = $element.Current
            $name = $current.Name
            if ([string]::IsNullOrWhiteSpace($name) -and $current.ControlType.ProgrammaticName -match 'Pane|Group|Custom') { continue }
            Say ("  " + $current.ControlType.ProgrammaticName.Replace('ControlType.', '') + " | " + $name + " | id=" + $current.AutomationId + " | class " + $current.ClassName + " | enabled=" + $current.IsEnabled)
            $shown++
        }
    } catch {
        Say ("UIA: FAILED - " + $_.Exception.Message)
    }
}

# A clean close: send the message a user's close box sends, wait for the process to end, report the code.
if ($CleanClose -and $viewer -ne [IntPtr]::Zero) {
    [void][DqixWindowProbe]::PostMessage($viewer, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
    $code = [DqixWindowProbe]::WaitExit(120000)
    Start-Sleep -Seconds 2
    $left = @(Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue)
    Say ("CLEAN CLOSE: close box sent to the window; exit code " + $(if ($code -ge 0) { $code } else { 'not seen' }))
    Say ("PROCESSES LEFT: " + $left.Count)
    foreach ($one in $left) { try { $one.Kill() } catch { } }
    [DqixWindowProbe]::Close($desktop)
    if (![String]::IsNullOrEmpty($Receipt)) {
        $header = @("Window probe, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
        [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
        Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
    }
    if ($code -eq 0) { exit 0 } else { exit 1 }
}

# The app restarts itself, so the tree is found by name and start time, not by the pid this run made.
$launchTime = $null
$launcher = Get-Process -Id $startedPid -ErrorAction SilentlyContinue
if ($launcher -and $launcher.PSObject.Properties['StartTime']) { $launchTime = $launcher.StartTime }
$victims = @(Get-Process -Name 'DQIXAssetExplorer' -ErrorAction SilentlyContinue | Where-Object { !$launchTime -or $_.StartTime -ge $launchTime.AddSeconds(-2) })
foreach ($victim in $victims) { try { $victim.Kill() } catch { } }
Say ("TREE KILLED: " + $victims.Count + " process(es), launched from pid " + $startedPid)
[DqixWindowProbe]::Close($desktop)

if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Window probe, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
}
