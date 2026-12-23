<# Diagnostic only: actual packaged GUI, existing prepared data, isolated writable state.
   Cold means fresh application cache, NOT cold OS/disk/JIT caches. No ROM preparation.
   UIA snapshots are evidence only, not a first-useful-result assertion. #>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$AppDirectory,
    [Parameter(Mandatory=$true)][string]$PreparedPointer,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [ValidateRange(1,120)][int]$TimeoutSeconds=120,
    [switch]$Warm
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $OutputRoot){throw 'OutputRoot must be new; existing caches are never reused or removed.'}
$pointer=Get-Content -LiteralPath $PreparedPointer -Raw | ConvertFrom-Json
$checkpoint=[IO.Path]::GetFullPath($pointer.Checkpoint)
if(!(Test-Path -LiteralPath $checkpoint -PathType Leaf)){throw 'Existing checkpoint required.'}
$before=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
if($before -ne $pointer.CheckpointSHA256){throw 'Prepared pointer checkpoint hash mismatch.'}
$launcher=Join-Path $AppDirectory 'Start-DqixTextureViewer.ps1'
if(!(Test-Path -LiteralPath $launcher -PathType Leaf)){throw 'Packaged script missing.'}
[void][IO.Directory]::CreateDirectory($OutputRoot)
$cache=Join-Path $OutputRoot 'app-cache'
$selections=Join-Path $OutputRoot 'selections'
$workspace=Join-Path $OutputRoot 'workspace'
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class DqixTimingNative {
 public delegate bool EnumProc(IntPtr h, IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 public class Window { public long Handle; public string Title; }
 public static Window[] Visible(int pid) {
  var a=new List<Window>(); EnumWindows(delegate(IntPtr h,IntPtr p) {
   uint owner; GetWindowThreadProcessId(h,out owner);
   if(owner==(uint)pid && IsWindowVisible(h)) {var s=new StringBuilder(2048);GetWindowText(h,s,s.Capacity);a.Add(new Window{Handle=h.ToInt64(),Title=s.ToString()});}return true;
  },IntPtr.Zero); return a.ToArray();
 }
 public static bool Close(long handle,int pid) {uint owner;var h=new IntPtr(handle);GetWindowThreadProcessId(h,out owner);return owner==(uint)pid && PostMessage(h,0x0010,IntPtr.Zero,IntPtr.Zero);}
}
'@
$results=@()
$runs=@('cold-app-cache');if($Warm){$runs+= 'warm-app-cache'}
foreach($run in $runs){
    $runRoot=Join-Path $OutputRoot $run;[void][IO.Directory]::CreateDirectory($runRoot)
    $arguments='-NoProfile -STA -ExecutionPolicy Bypass -File "{0}" -CheckpointPath "{1}" -Workspace "{2}" -CacheDirectory "{3}" -SavedSelectionDirectory "{4}"' -f $launcher,$checkpoint,$workspace,$cache,$selections
    $origin=[DateTime]::UtcNow;$clock=[Diagnostics.Stopwatch]::StartNew()
    $process=Start-Process -FilePath "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList $arguments -WindowStyle Normal -PassThru -RedirectStandardOutput (Join-Path $runRoot 'stdout.txt') -RedirectStandardError (Join-Path $runRoot 'stderr.txt')
    $record=[ordered]@{Run=$run;ProcessId=$process.Id;OriginUtc=$origin.ToString('o');Origin='Immediately before Start-Process invocation';Arguments=$arguments;LoadingVisibleMs=$null;MainVisibleMs=$null;FirstUsefulResultMs=$null;FirstUsefulResultClaimed=$false;PollMs=100;Windows=@();UiaStatus='not attempted';ClosePosted=$false;Exited=$false}
    $seen=@{};$main=$null
    try {
        while($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds -and !$process.HasExited){
            foreach($window in [DqixTimingNative]::Visible($process.Id)){
                $key=[string]$window.Handle+'|'+$window.Title
                if(!$seen.ContainsKey($key)){$seen[$key]=$true;$record.Windows+=@{Handle=$window.Handle;Title=$window.Title;VisibleMs=$clock.ElapsedMilliseconds}}
                if($window.Title -like 'DQIX private viewer*loading*' -and $null -eq $record.LoadingVisibleMs){$record.LoadingVisibleMs=$clock.ElapsedMilliseconds}
                if($window.Title -eq 'DQIX private library - original images and previews'){$main=$window;if($null -eq $record.MainVisibleMs){$record.MainVisibleMs=$clock.ElapsedMilliseconds}}
            }
            if($null -ne $main){break}
            Start-Sleep -Milliseconds 100
        }
        if($null -ne $main){
            # Isolate potentially blocking UIA provider calls in a bounded background job.
            $job=Start-Job -ArgumentList $main.Handle,$process.Id -ScriptBlock {
                param($handle,$ownedPid)
                Add-Type -AssemblyName UIAutomationClient
                Add-Type -AssemblyName UIAutomationTypes
                $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
                if($root.Current.ProcessId -ne $ownedPid){throw 'UIA PID mismatch'}
                $all=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)
                $rows=@();for($i=0;$i -lt [Math]::Min($all.Count,450);$i++){
                    $e=$all.Item($i);$c=$e.Current
                    $rows+= [ordered]@{Name=$c.Name;AutomationId=$c.AutomationId;Type=$c.ControlType.ProgrammaticName;Enabled=$c.IsEnabled;Offscreen=$c.IsOffscreen}
                }
                [ordered]@{Utc=[DateTime]::UtcNow.ToString('o');TotalDescendants=$all.Count;Captured=$rows.Count;Elements=$rows}|ConvertTo-Json -Depth 6
            }
            if(Wait-Job $job -Timeout 12){
                $uia=Receive-Job $job -ErrorAction Continue
                $uia | Set-Content -LiteralPath (Join-Path $runRoot 'uia.json') -Encoding UTF8
                $record.UiaStatus=[string]$job.State
            }else{$record.UiaStatus='timeout (12s)';Stop-Job $job}
            Remove-Job $job
        }
    } finally {
        # No process kill, broad window close, or unrelated window action.
        foreach($window in [DqixTimingNative]::Visible($process.Id)){
            if($window.Title -like 'DQIX*'){$record.ClosePosted=[DqixTimingNative]::Close($window.Handle,$process.Id) -or $record.ClosePosted}
        }
        if(!$process.HasExited){[void]$process.WaitForExit(10000)}
        $process.Refresh();$record.Exited=$process.HasExited
        if($process.HasExited){$record.ExitCode=$process.ExitCode}
        $record.ElapsedMs=$clock.ElapsedMilliseconds
        $record|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $runRoot 'timing.json') -Encoding UTF8
        $results+= [pscustomobject]$record
    }
    if(!$process.HasExited){break} # never stack an additional launch on a surviving owned GUI
}
$after=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
[ordered]@{AppDirectory=$AppDirectory;LauncherSHA256=(Get-FileHash -LiteralPath $launcher -Algorithm SHA256).Hash;PreparedPointer=$PreparedPointer;Checkpoint=$checkpoint;CheckpointHashBefore=$before;CheckpointHashAfter=$after;CheckpointUnchanged=($before -eq $after);OutputRoot=$OutputRoot;Runs=$results;Limitations=@('Cold application cache only; OS caches uncontrolled.','Visibility is PID-filtered IsWindowVisible, not proof of unobscured pixels.','UIA snapshots do not prove thumbnail pixels or a first useful result.','Only direct PS1 launch measured; no CMD/VBS or mandatory-budget claim.')}|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $OutputRoot 'summary.json') -Encoding UTF8
$results|Select-Object Run,ProcessId,LoadingVisibleMs,MainVisibleMs,UiaStatus,Exited
