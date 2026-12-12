# The first-run path as one unattended script: a new workspace, a new ROM copy, the real window, then
# each step a first-time user takes. One line per step: PASS, FAIL or BLOCKED, with one receipt.
#
# Every step has a budget. A step that prints no line inside its budget FAILS with its own name, so a
# silent hang can never pass as "incomplete". Nothing is clicked: the window is started on a private
# Windows desktop so it never appears on the desktop in use, its text is read with WM_GETTEXT, and
# only the process tree this run started is killed.
#
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/qa/Run-DqixFreshUser.ps1 `
#     -Artifact <build>\DQIXAssetExplorer.exe -Rom <rom.nds> -Root <new empty folder> `
#     -Receipt <evidence>\fresh-user.txt [-HeadlessPrepare] [-Keep]
#
# Two facts this script states instead of hiding:
#   - A fresh workspace opens the ROM picker, and the picker needs a click. Without -HeadlessPrepare
#     the prepare step is BLOCKED, not passed. -HeadlessPrepare runs the app's own -Prepare instead and
#     says so on the line.
#   - Opening a texture and playing a sound have no switch and take a click in the window, so those
#     steps are BLOCKED until the app offers a switch or an input path exists.
param(
    [Parameter(Mandatory = $true)][string]$Artifact,
    [Parameter(Mandatory = $true)][string]$Rom,
    [Parameter(Mandatory = $true)][string]$Root,
    [string]$Receipt,
    [string]$Model,
    [int]$WindowSeconds = 45,
    [int]$PageSeconds = 90,
    [int]$ExportSeconds = 300,
    [int]$PrepareSeconds = 2700,
    [switch]$HeadlessPrepare,
    [switch]$Keep
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Artifact = [IO.Path]::GetFullPath($Artifact)
$Rom = [IO.Path]::GetFullPath($Rom)
$root = [IO.Path]::GetFullPath($Root)
if (!(Test-Path -LiteralPath $Artifact)) { throw "No executable at $Artifact" }
if (!(Test-Path -LiteralPath $Rom)) { throw "No ROM at $Rom" }
if (Test-Path -LiteralPath $root) { throw "The root must be new: $root already exists." }
$log = [Collections.Generic.List[string]]::new()
$results = [Collections.Generic.List[object]]::new()
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }
function Step([string]$Name, [string]$State, [string]$Detail) {
    $line = "[$State] $Name`: $Detail"
    Say $line
    $results.Add([pscustomobject]@{ Name = $Name; State = $State; Detail = $Detail })
}

Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class DqixFreshWindow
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
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, StringBuilder lParam);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string application, string commandLine, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint flags, IntPtr environment, string currentDirectory, ref STARTUPINFO startup, out PROCESS_INFORMATION process);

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
        startup.wShowWindow = 0;
        PROCESS_INFORMATION process;
        string line = "\"" + exe + "\" " + arguments;
        bool started = CreateProcess(exe, line, IntPtr.Zero, IntPtr.Zero, false, CreateNoWindow, IntPtr.Zero, directory, ref startup, out process);
        if (!started) { error = "CreateProcess failed: " + Marshal.GetLastWin32Error(); return 0; }
        error = null;
        return process.dwProcessId;
    }

    public static string[] Windows(IntPtr desktop)
    {
        List<string> lines = new List<string>();
        EnumProc callback = delegate(IntPtr window, IntPtr parameter)
        {
            StringBuilder name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            StringBuilder text = new StringBuilder(4096);
            SendMessage(window, 0x000D, new IntPtr(text.Capacity), text); // WM_GETTEXT
            string value = (text.ToString() ?? "").Replace("\r\n", "\n");
            if (value.Length > 0)
                lines.Add(name.ToString() + " | " + value.Replace("\n", " / "));
            return true;
        };
        EnumDesktopWindows(desktop, callback, IntPtr.Zero);
        return lines.ToArray();
    }
}
'@

# 1. A new empty workspace. This is the folder a first-time user points the app at.
$workspace = Join-Path $root 'workspace'
[void][IO.Directory]::CreateDirectory($workspace)
$leftovers = @(Get-ChildItem -LiteralPath $workspace -Force -ErrorAction SilentlyContinue)
if ($leftovers.Count -eq 0) { Step '1 fresh workspace' 'PASS' "$workspace is empty" }
else { Step '1 fresh workspace' 'FAIL' ("$workspace already holds " + $leftovers.Count + " item(s)") }

# 2. A new ROM copy, so the run cannot depend on the original file's path.
$romDir = Join-Path $root 'rom'
[void][IO.Directory]::CreateDirectory($romDir)
$romCopy = Join-Path $romDir (Split-Path -Leaf $Rom)
Copy-Item -LiteralPath $Rom -Destination $romCopy -Force
$sourceHash = (Get-FileHash -LiteralPath $Rom -Algorithm SHA256).Hash
$copyHash = (Get-FileHash -LiteralPath $romCopy -Algorithm SHA256).Hash
if ($sourceHash -eq $copyHash) { Step '2 rom copy' 'PASS' ("$romCopy, SHA-256 " + $copyHash.ToLowerInvariant() + " equals the source") }
else { Step '2 rom copy' 'FAIL' ("SHA-256 differs: source $sourceHash, copy $copyHash") }

# 3. The real window, on a private desktop. The user's start is a double click on this exe.
$desktopName = 'DQIXFRESH-' + [guid]::NewGuid().ToString('N')
$desktop = [DqixFreshWindow]::Open($desktopName)
$guiPid = 0
$viewer = $false
$dialog = $null
if ($desktop -eq [IntPtr]::Zero) {
    Step '3 window start' 'FAIL' ("could not open a private desktop (Win32 " + [Runtime.InteropServices.Marshal]::GetLastWin32Error() + ")")
} else {
    $startError = $null
    $arguments = '-RomPath "' + $romCopy + '" -Workspace "' + $workspace + '"'
    $guiPid = [DqixFreshWindow]::Start($desktop, $desktopName, $Artifact, $arguments, (Split-Path -Parent $Artifact), [ref]$startError)
    Say ('  COMMAND: "' + $Artifact + '" ' + $arguments)
    Say ("  DESKTOP: " + $desktopName + " (not the desktop in use)")
    if ($guiPid -eq 0) {
        Step '3 window start' 'FAIL' $startError
    } else {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $lines = @()
        while ($watch.Elapsed.TotalSeconds -lt $WindowSeconds) {
            Start-Sleep -Seconds 2
            $lines = @([DqixFreshWindow]::Windows($desktop))
            $viewer = @($lines | Where-Object { $_ -match 'private library' }).Count -gt 0
            $dialog = @($lines | Where-Object { $_ -match '^(#32770|WindowsForms) \| .*(could not|Cannot|refuse|error)' -or $_ -match '^(#32770) \| ' }) | Select-Object -First 1
            if ($viewer -or $dialog) { break }
            if (!(Get-Process -Id $guiPid -ErrorAction SilentlyContinue)) { break }
        }
        $alive = [bool](Get-Process -Id $guiPid -ErrorAction SilentlyContinue)
        Say ("  PID " + $guiPid + " alive=" + $alive + " after " + [Math]::Round($watch.Elapsed.TotalSeconds, 0) + " s, windows=" + $lines.Count)
        foreach ($line in $lines) { Say ("    " + $line) }
        $shown = @($lines | Where-Object { $_ -match '^WindowsForms' })
        if ($viewer) { Step '3 window start' 'PASS' ("the viewer window opened after " + [Math]::Round($watch.Elapsed.TotalSeconds, 0) + " s") }
        elseif ($dialog) { Step '3 window start' 'FAIL' ("a dialog blocks the start: " + $dialog) }
        elseif ($shown.Count -gt 0) { Step '3 window start' 'BLOCKED' ("a window opened but the viewer needs a click first: " + $shown[0]) }
        else { Step '3 window start' 'FAIL' ("no window with text within " + $WindowSeconds + " s" + $(if ($alive) { ' (process alive)' } else { ' (process gone)' })) }
    }
}

# 4. The page list: the library names a first-time user sees. Read from the window, not from a log.
if (!$viewer) {
    Step '4 page list (from the window)' 'BLOCKED' 'step 3 did not reach the viewer'
} else {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $found = @()
    while ($watch.Elapsed.TotalSeconds -lt $PageSeconds) {
        Start-Sleep -Seconds 2
        $lines = @([DqixFreshWindow]::Windows($desktop))
        $found = @($lines | Where-Object { $_ -match 'Textures|Sprites|Maps|Models|Audio|Movies|Animations|Fonts' })
        if ($found.Count -gt 0) { break }
    }
    if ($found.Count -gt 0) { Step '4 page list (from the window)' 'PASS' ((($found | Select-Object -First 4) -join ' ; ')) }
    else { Step '4 page list (from the window)' 'FAIL' ("no page list line within " + $PageSeconds + " s") }
}

# The window has done its part. Kill only this tree, then close the private desktop.
if ($guiPid -ne 0) { & taskkill /T /F /PID $guiPid 2>&1 | Out-Null }
if ($desktop -ne [IntPtr]::Zero) { [DqixFreshWindow]::Close($desktop) }
Say '  (window closed: only the tree this run started)'

# 5. Preparation. The first-run picker needs a click, so the unattended equivalent is -HeadlessPrepare.
$checkpoint = @(Get-ChildItem -LiteralPath $workspace -Recurse -Filter 'viewer-checkpoint.json' -ErrorAction SilentlyContinue | Select-Object -First 1)
if ($HeadlessPrepare -and $checkpoint.Count -eq 0) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $Artifact
    $info.Arguments = '-Prepare -RomPath "' + $romCopy + '" -Workspace "' + $workspace + '"'
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $finished = $process.WaitForExit($PrepareSeconds * 1000)
    if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
    $text = $out.Result + $err.Result
    $last = @($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -Last 3)
    foreach ($line in $last) { Say ("  prepare: " + $line) }
    $checkpoint = @(Get-ChildItem -LiteralPath $workspace -Recurse -Filter 'viewer-checkpoint.json' -ErrorAction SilentlyContinue | Select-Object -First 1)
    if (!$finished) { Step '5 prepare (first run)' 'FAIL' ("no exit within " + $PrepareSeconds + " s after " + [Math]::Round($watch.Elapsed.TotalMinutes, 1) + " min") }
    elseif ($checkpoint.Count -eq 0) { Step '5 prepare (first run)' 'FAIL' ("exit " + $process.ExitCode + " and no checkpoint") }
    else { Step '5 prepare (first run)' 'PASS' ("headless -Prepare, exit " + $process.ExitCode + ", checkpoint found after " + [Math]::Round($watch.Elapsed.TotalMinutes, 1) + " min (not the window's picker)") }
} elseif ($checkpoint.Count -gt 0) {
    Step '5 prepare (first run)' 'PASS' ("a checkpoint is already present: " + $checkpoint[0].FullName)
} else {
    Step '5 prepare (first run)' 'BLOCKED' 'the first-run ROM picker needs a click; pass -HeadlessPrepare to use the app''s -Prepare instead'
}

# 6. Open a model. With a prepared workspace this runs the app's own export switch.
if ($checkpoint.Count -eq 0) {
    Step '6 open model' 'BLOCKED' 'no prepared workspace'
} elseif ([String]::IsNullOrEmpty($Model)) {
    Step '6 open model' 'BLOCKED' 'pass -Model <path.nsbmd> to open one'
} else {
    $outDir = Join-Path $root 'export-model'
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $Artifact
    $info.Arguments = '-Gltf "' + $Model + '" -Out "' + $outDir + '"'
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $finished = $process.WaitForExit($ExportSeconds * 1000)
    if (!$finished) { try { $process.Kill() } catch { } }
    $made = @(Get-ChildItem -LiteralPath $outDir -Recurse -File -ErrorAction SilentlyContinue)
    if (!$finished) { Step '6 open model' 'FAIL' ("no line within " + $ExportSeconds + " s") }
    elseif ($made.Count -eq 0) { Step '6 open model' 'FAIL' ("exit " + $process.ExitCode + " and no file in $outDir") }
    else { Step '6 open model' 'PASS' ("one file written: " + $made[0].Name) }
}

# 7 and 8. These take a click in the window and have no switch, so they cannot be claimed here.
Step '7 open a texture' 'BLOCKED' 'no switch and no input path; needs a click in the window'
Step '8 play a sound' 'BLOCKED' 'no switch and no input path; needs a click in the window'

# 9. One export of each kind, through the app's own check mode, with its own budget.
if ($checkpoint.Count -eq 0) {
    Step '9 export one of each' 'BLOCKED' 'no prepared workspace'
} else {
    $saveRoot = Join-Path $root 'export-all'
    [void][IO.Directory]::CreateDirectory($saveRoot)
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $Artifact
    $info.Arguments = '-Workspace "' + $workspace + '" -ExportChecks -Out "' + $saveRoot + '"'
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $finished = $process.WaitForExit($ExportSeconds * 1000)
    if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
    $text = $out.Result + $err.Result
    $lines = @($text -split "`r?`n" | Where-Object { $_.Trim() })
    foreach ($line in ($lines | Select-Object -Last 3)) { Say ("  export: " + $line) }
    $made = @(Get-ChildItem -LiteralPath $saveRoot -Recurse -File -ErrorAction SilentlyContinue)
    if (!$finished) { Step '9 export one of each' 'FAIL' ("no exit within " + $ExportSeconds + " s; last line: " + $(if ($lines.Count) { $lines[-1] } else { 'none' })) }
    elseif ($made.Count -eq 0) { Step '9 export one of each' 'FAIL' ("exit " + $process.ExitCode + " and no file in $saveRoot") }
    else { Step '9 export one of each' 'PASS' ($made.Count.ToString() + ' files written') }
}

$passed = @($results | Where-Object { $_.State -eq 'PASS' }).Count
$failed = @($results | Where-Object { $_.State -eq 'FAIL' }).Count
$blocked = @($results | Where-Object { $_.State -eq 'BLOCKED' }).Count
Say ''
Say ("FRESH-USER: " + $passed + " pass, " + $failed + " fail, " + $blocked + " blocked.")
if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Fresh-user run, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", "ARTIFACT: $Artifact", "ROM: $Rom", "ROOT: $root", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say ("RECEIPT: " + [IO.Path]::GetFullPath($Receipt))
}
if (!$Keep -and (Test-Path -LiteralPath $root)) { Remove-Item -LiteralPath $root -Recurse -Force }
# Exit 0 only when every step passed. A blocked step is not a pass, and a failed step is louder still.
if ($failed -gt 0) { exit 1 }
if ($blocked -gt 0) { exit 2 }
exit 0
