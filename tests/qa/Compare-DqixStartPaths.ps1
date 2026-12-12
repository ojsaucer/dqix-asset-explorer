# Compare the two start paths of one build on one workspace: the normal (GUI) start and -SelfTest.
#
# The GUI start of a one-file build shows its refusal in a dialog. To keep that dialog off the
# owner's screen, the process is started on a private Windows desktop; its windows are read with
# WM_GETTEXT and the process tree is then killed. Nothing is clicked, and no window appears on the
# desktop in use.
#
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/qa/Compare-DqixStartPaths.ps1 `
#     -Exe <artefact>\DQIXAssetExplorer.exe -Workspace <prepared ws> -Seconds 30
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [int]$Seconds = 30,
    [int]$SelfTestSeconds = 240,
    [string]$Receipt
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Exe = [IO.Path]::GetFullPath($Exe)
$workspace = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $Exe)) { throw "No executable at $Exe" }
if (!(Test-Path -LiteralPath $workspace)) { throw "No workspace at $workspace" }
$log = [Collections.Generic.List[string]]::new()
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }

Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class DqixHiddenStart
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
    static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, StringBuilder lParam);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string application, string commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint flags, IntPtr environment, string currentDirectory, ref STARTUPINFO startup, out PROCESS_INFORMATION process);

    // GENERIC_ALL on a desktop this process creates for itself.
    const uint DesktopAll = 0x10000000;
    const uint CreateNoWindow = 0x08000000;
    const uint StartfUseShowWindow = 0x00000001;

    public static IntPtr Open(string name) { return CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, DesktopAll, IntPtr.Zero); }
    public static void Close(IntPtr desktop) { CloseDesktop(desktop); }

    public static int Start(IntPtr desktop, string desktopName, string exe, string arguments, string directory, out string error)
    {
        STARTUPINFO startup = new STARTUPINFO();
        startup.cb = Marshal.SizeOf(typeof(STARTUPINFO));
        startup.lpDesktop = desktopName;
        startup.dwFlags = (int)StartfUseShowWindow;
        startup.wShowWindow = 0; // SW_HIDE
        PROCESS_INFORMATION process;
        string line = "\"" + exe + "\" " + arguments;
        bool started = CreateProcess(exe, line, IntPtr.Zero, IntPtr.Zero, false, CreateNoWindow, IntPtr.Zero, directory, ref startup, out process);
        if (!started)
        {
            error = "CreateProcess failed: " + Marshal.GetLastWin32Error();
            return 0;
        }
        error = null;
        return process.dwProcessId;
    }

    static List<string> Read(IntPtr desktop, bool children)
    {
        List<string> lines = new List<string>();
        EnumProc callback = delegate(IntPtr window, IntPtr parameter)
        {
            StringBuilder name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            StringBuilder text = new StringBuilder(2048);
            SendMessage(window, 0x000D, new IntPtr(text.Capacity), text); // WM_GETTEXT
            string label = name.ToString();
            string value = (text.ToString() ?? "").Replace("\r\n", "\n");
            if (value.Length > 0 || label == "#32770")
                lines.Add(label + " | " + value.Replace("\n", " / "));
            if (label == "#32770")
            {
                EnumProc childCallback = delegate(IntPtr child, IntPtr unused)
                {
                    StringBuilder childText = new StringBuilder(4096);
                    SendMessage(child, 0x000D, new IntPtr(childText.Capacity), childText);
                    StringBuilder childClass = new StringBuilder(256);
                    GetClassName(child, childClass, childClass.Capacity);
                    string childValue = childText.ToString() ?? "";
                    if (childValue.Length > 0)
                        lines.Add("  " + childClass + " | " + childValue.Replace("\r\n", " / "));
                    return true;
                };
                EnumChildWindows(window, childCallback, IntPtr.Zero);
            }
            return true;
        };
        if (children) { }
        EnumDesktopWindows(desktop, callback, IntPtr.Zero);
        return lines;
    }

    public static string[] Windows(IntPtr desktop) { return Read(desktop, true).ToArray(); }
}
'@

Say "EXE: $Exe"
Say ("EXE SIZE: " + (Get-Item -LiteralPath $Exe).Length + " bytes")
Say ("EXE SHA256: " + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant())
Say "WORKSPACE: $workspace"
Say ''

# 1. The normal start, on a private desktop. This is the call a user makes by double-clicking.
$desktopName = 'DQIXQA-' + [guid]::NewGuid().ToString('N')
$desktop = [DqixHiddenStart]::Open($desktopName)
if ($desktop -eq [IntPtr]::Zero) {
    Say "GUI START: FAILED TO OPEN A PRIVATE DESKTOP (WIN32 $([Runtime.InteropServices.Marshal]::GetLastWin32Error()))"
} else {
    # $error is an automatic PowerShell variable, so the out value goes into its own name.
    $startError = $null
    $guiPid = [DqixHiddenStart]::Start($desktop, $desktopName, $Exe, ('-Workspace "' + $workspace + '"'), (Split-Path -Parent $Exe), [ref]$startError)
    Say "GUI COMMAND: \"$Exe\" -Workspace \"$workspace\""
    Say "GUI DESKTOP: $desktopName (not the desktop in use)"
    if ($guiPid -eq 0) {
        Say "GUI START: $startError"
    } else {
        # Framework windows appear before the app's own window, so wait for a real one: the refusal
        # dialog (#32770) or the viewer (a WindowsForms window). Any other class is ignored.
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $windows = @()
        while ($watch.Elapsed.TotalSeconds -lt $Seconds) {
            Start-Sleep -Seconds 2
            $windows = [DqixHiddenStart]::Windows($desktop)
            $real = @($windows | Where-Object { $_ -match '^(#32770|WindowsForms)' })
            if ($real.Count -gt 0) { break }
            if (!(Get-Process -Id $guiPid -ErrorAction SilentlyContinue)) { break }
        }
        $alive = Get-Process -Id $guiPid -ErrorAction SilentlyContinue
        Say ("GUI PID: " + $guiPid + " alive=" + [bool]$alive + " after " + [Math]::Round($watch.Elapsed.TotalSeconds, 0) + " s")
        if ($windows.Count -eq 0) {
            Say 'GUI WINDOWS: none'
        } else {
            Say 'GUI WINDOWS:'
            foreach ($line in $windows) { Say ("  " + $line) }
        }
        # Only the tree this run started is killed.
        & taskkill /T /F /PID $guiPid 2>&1 | Out-Null
        Say ("GUI TREE KILLED: " + $guiPid)
    }
    [DqixHiddenStart]::Close($desktop)
}
Say ''

# 2. The self-test on the same workspace, capture only, with no window.
$report = Join-Path $workspace 'Diagnostics\SELFTEST.txt'
$info = New-Object System.Diagnostics.ProcessStartInfo
$info.FileName = $Exe
$info.Arguments = '-Workspace "' + $workspace + '" -SelfTest'
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
Say "SELFTEST COMMAND: \"$Exe\" -Workspace \"$workspace\" -SelfTest"
$stamp = Get-Date
$process = [Diagnostics.Process]::Start($info)
$out = $process.StandardOutput.ReadToEndAsync()
$err = $process.StandardError.ReadToEndAsync()
$finished = $process.WaitForExit($SelfTestSeconds * 1000)
if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
$text = $out.Result + $err.Result
$selftest = @($text -split "`r?`n" | Where-Object { $_.Trim() })
Say ("SELFTEST FINISHED: " + $finished + "  EXIT: " + $(if ($finished) { $process.ExitCode } else { 'killed' }))
Say ("SELFTEST OUTPUT CHARS: " + ($text.Length))
foreach ($line in ($selftest | Select-Object -First 6)) { Say ("  " + $line) }
$fresh = (Test-Path -LiteralPath $report) -and ((Get-Item -LiteralPath $report).LastWriteTime -ge $stamp.AddSeconds(-2))
Say ("SELFTEST REPORT: " + $report + " written_this_run=" + $fresh)
if ($fresh) {
    $body = Get-Content -LiteralPath $report
    foreach ($line in @($body | Where-Object { $_ -match 'Result|Time' })) { Say ("  " + $line.Trim()) }
}
Say ''
Say 'SAME EXE: yes. SAME WORKSPACE: yes. THE ONLY DIFFERENCE IS THE -SelfTest SWITCH.'

if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Start-path comparison, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
}
