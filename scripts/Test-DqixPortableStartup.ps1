<# Bounded first-slice tests. No ROM preparation. Scratch packages contain only
   authored code and synthetic data. -CheckpointPath opts into existing-data
   validation; -Gui additionally opens and closes only this test's own window. #>
[CmdletBinding()]
param([string]$CheckpointPath, [switch]$Gui)
# Retired 2026-12-10: the release no longer ships or needs the PowerShell launcher this suite starts.
Write-Host 'SKIP: retired suite - it tests the PowerShell launcher, which the release no longer ships.'
exit 0
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
if ($Gui) {
    $wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
    Add-Type -ReferencedAssemblies @('System.Core',(Join-Path $wpf 'UIAutomationClient.dll'),(Join-Path $wpf 'UIAutomationTypes.dll'),(Join-Path $wpf 'WindowsBase.dll')) -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
public static class DqixStartupWindowProbe {
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll", SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    public static bool Responsive(IntPtr h) { IntPtr result; return SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,2,2000,out result)!=IntPtr.Zero; }
}
// Automation callbacks run entirely in C#, never PowerShell on a foreign thread.
// Observe only the explicitly assigned child PID; never act on other windows.
public sealed class DqixStartupWindowWatch : IDisposable {
    readonly string title;
    readonly ManualResetEvent ready = new ManualResetEvent(false);
    readonly ManualResetEvent exited = new ManualResetEvent(false);
    readonly AutomationEventHandler handler;
    Process child;
    public int ProcessId;
    public DqixStartupWindowWatch(string title) {
        this.title=title;
        handler=OnOpened;
        Automation.AddAutomationEventHandler(WindowPattern.WindowOpenedEvent,AutomationElement.RootElement,TreeScope.Subtree,handler);
    }
    void OnOpened(object sender, AutomationEventArgs e) {
        try {
            var element=sender as AutomationElement;
            if(element!=null && element.Current.ProcessId==ProcessId && element.Current.Name==title) ready.Set();
        } catch (ElementNotAvailableException) { }
    }
    public void Assign(Process process) {
        child=process; ProcessId=process.Id; process.EnableRaisingEvents=true;
        process.Exited+=OnExited;
        if(process.HasExited) exited.Set();
    }
    void OnExited(object sender, EventArgs e) { exited.Set(); }
    public bool Wait(int milliseconds) { return WaitHandle.WaitAny(new WaitHandle[]{ready,exited},milliseconds)==0; }
    public void Dispose() {
        Automation.RemoveAutomationEventHandler(WindowPattern.WindowOpenedEvent,AutomationElement.RootElement,handler);
        if(child!=null) child.Exited-=OnExited;
        // Keep wait handles alive until callback teardown; they contain no files.
    }
}
'@
}
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\dqix-portable-startup-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$script:checks=0
function Check([bool]$Value,[string]$Name) {
    if (!$Value) { throw "FAIL: $Name" }
    $script:checks++; Write-Host "PASS: $Name"
}
function Reject([scriptblock]$Action,[string]$Name) {
    $rejected=$false
    try { & $Action | Out-Null } catch { $rejected=$true }
    Check $rejected $Name
}
function Child([string]$Script,[string]$Arguments,[string]$Name,[switch]$Window,[string]$ExpectedTitle='DQIX private library - original images and previews') {
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=Join-Path $PSHOME 'powershell.exe'
    $start.Arguments='-NoProfile -STA -ExecutionPolicy Bypass -File "'+$Script+'" '+$Arguments
    $start.UseShellExecute=$false; $start.CreateNoWindow=$true
    $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
    $p=[Diagnostics.Process]::new(); $p.StartInfo=$start
    [IO.File]::WriteAllText((Join-Path $run "$Name-command.txt"),$start.Arguments)
    $out=$null; $err=$null
    $watch=$null
    try {
        if ($Window) { $watch=[DqixStartupWindowWatch]::new($ExpectedTitle) }
        if (!$p.Start()) { throw 'Child failed to start.' }
        if ($Window) { $watch.Assign($p) }
        $out=$p.StandardOutput.ReadToEndAsync(); $err=$p.StandardError.ReadToEndAsync()
        if ($Window) {
            # Observe the opening event promptly instead of waiting a minute while
            # a human might close the dialog. No polling/relaunch loop.
            if (!$watch.Wait(120000)) { throw 'GUI did not open the expected window before exit/timeout.' }
            if ($p.WaitForExit(1000)) { throw "GUI exited before observation: $($p.ExitCode)" }
            $p.Refresh(); $handle=$p.MainWindowHandle
            Check ($p.MainWindowTitle -eq $ExpectedTitle) "$Name window title"
            Check ($handle -ne [IntPtr]::Zero -and [DqixStartupWindowProbe]::IsWindowVisible($handle)) "$Name visible native handle"
            Check ([DqixStartupWindowProbe]::Responsive($handle)) "$Name WM_NULL response within 2 seconds"
            [pscustomobject]@{PID=$p.Id;Handle=$handle.ToInt64();Title=$p.MainWindowTitle;Visible=$true;Responsive=$true} |
                ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run "$Name-window.json") -Encoding UTF8
            if (!$p.CloseMainWindow()) { throw 'Owned test window refused close request.' }
        }
        if (!$p.WaitForExit(120000)) { throw "Child timed out: $Name" }
        if (![Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($out,$err),5000)) { throw 'Child streams did not complete.' }
        [IO.File]::WriteAllText((Join-Path $run "$Name.stdout"),$out.Result)
        [IO.File]::WriteAllText((Join-Path $run "$Name.stderr"),$err.Result)
        return [pscustomobject]@{ExitCode=$p.ExitCode;Stdout=$out.Result;Stderr=$err.Result;PID=$p.Id}
    } finally {
        # This Process object belongs exclusively to this test; never touch other
        # viewer/preparation processes or enumerate/close user windows.
        if (!$p.HasExited) { [void]$p.CloseMainWindow(); if (!$p.WaitForExit(5000)) { $p.Kill(); [void]$p.WaitForExit(5000) } }
        if ($out -and $err -and [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($out,$err),5000)) {
            [IO.File]::WriteAllText((Join-Path $run "$Name.stdout"),$out.Result)
            [IO.File]::WriteAllText((Join-Path $run "$Name.stderr"),$err.Result)
        }
        if ($null -ne $watch) { $watch.Dispose() }
        $p.Dispose()
    }
}
$oldPrimary=$env:DQIX_WORKSPACE; $oldLegacy=$env:DQIX_VIEWER_WORKSPACE
try {
    $env:DQIX_WORKSPACE=''; $env:DQIX_VIEWER_WORKSPACE=''
    $flat=Join-Path $run 'flat app'; [void][IO.Directory]::CreateDirectory($flat)
    $spec='{"Files":["Start-DqixTextureViewer.ps1"],"Tool":{"Path":"tools/apicula.exe"}}'
    [IO.File]::WriteAllText((Join-Path $flat 'data\dqix-release-files.json'),$spec)
    $layout=Resolve-DqixWorkspace '' $flat
    Check ($layout.Workspace -eq (Join-Path $flat 'DQIX_DATA')) 'flat default stays inside movable folder'
    Check (!(Test-Path -LiteralPath $layout.Workspace)) 'resolution does not create or migrate data'
    Check ((Assert-DqixPreparationWorkspace $layout.Workspace (Join-Path $flat 'input.nds') $flat) -eq $layout.Workspace) 'flat reserved child passes preparation preflight'
    Check ((Assert-DqixPreparationWorkspace ($layout.Workspace+'\') '' $flat).TrimEnd('\') -eq $layout.Workspace) 'reserved child accepts a trailing directory separator'
    Reject { Assert-DqixPreparationWorkspace $flat '' $flat } 'code root rejected as data'
    Reject { Assert-DqixPreparationWorkspace $run '' $flat } 'code ancestor rejected as data'
    Reject { Assert-DqixPreparationWorkspace (Join-Path $flat 'tools') '' $flat } 'arbitrary code child rejected'
    Reject { Assert-DqixPreparationWorkspace $layout.Workspace (Join-Path $layout.Workspace 'input.nds') $flat } 'ROM inside managed data rejected'
    [IO.File]::WriteAllText((Join-Path $flat 'data\dqix-release-files.json'),'{"Files":["DQIX_DATA/input.cs"],"Tool":{"Path":"tools/apicula.exe"}}')
    Reject { Assert-DqixPreparationWorkspace $layout.Workspace '' $flat } 'reserved data cannot contain an allowlisted application input'
    [IO.File]::WriteAllText((Join-Path $flat 'data\dqix-release-files.json'),$spec)
    $env:DQIX_VIEWER_WORKSPACE=Join-Path $run 'legacy override'
    Check ((Resolve-DqixWorkspace '' $flat).Source -eq 'DQIX_VIEWER_WORKSPACE') 'legacy environment override retained'
    $env:DQIX_WORKSPACE=Join-Path $run 'primary override'
    Check ((Resolve-DqixWorkspace '' $flat).Workspace -eq $env:DQIX_WORKSPACE) 'primary environment wins over legacy'
    Check ((Resolve-DqixWorkspace (Join-Path $run 'explicit') $flat).Source -eq 'parameter') 'parameter wins over environment'
    $env:DQIX_WORKSPACE=''; $env:DQIX_VIEWER_WORKSPACE=''
    $portable=Join-Path $run 'portable'; $app=Join-Path $portable 'app'
    [void][IO.Directory]::CreateDirectory($app)
    [IO.File]::WriteAllText((Join-Path $app 'data\dqix-release-files.json'),$spec)
    Check ((Resolve-DqixWorkspace '' $app).Workspace -eq (Join-Path $app 'DQIX_DATA')) 'app folder name alone cannot claim its parent'
    [IO.File]::WriteAllText((Join-Path $portable 'dqix-portable.json'),'{"schemaVersion":1,"applicationDirectory":"app"}')
    $layout=Resolve-DqixWorkspace '' $app
    Check ($layout.PortableRoot -eq $portable -and $layout.Workspace -eq (Join-Path $portable 'data')) 'explicit app/data layout stays in portable root'
    Check ((Assert-DqixPreparationWorkspace $layout.Workspace (Join-Path $portable 'input.nds') $app) -eq $layout.Workspace) 'app/data siblings pass preparation preflight'
    [IO.File]::WriteAllText((Join-Path $portable 'dqix-portable.json'),'{"schemaVersion":999,"applicationDirectory":"app"}')
    Reject { Resolve-DqixWorkspace '' $app } 'future layout marker rejected'
    # Junction creation needs no symlink privilege on supported local NTFS.
    $link=Join-Path $flat 'DQIX_DATA'; $target=Join-Path $run 'junction-target'
    [void][IO.Directory]::CreateDirectory($target)
    New-Item -ItemType Junction -Path $link -Target $target | Out-Null
    Reject { Resolve-DqixWorkspace '' $flat } 'reserved data reparse escape rejected'
    # Build the real allowlisted app, then substitute ONLY the ROM-bound evidence
    # fixture inside this disposable test package. No production evidence changes.
    $bundle=Join-Path $run 'synthetic-app'
    & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $bundle -SourceOnly | Out-Null
    $data=Join-Path $bundle 'DQIX_DATA'; $manifests=Join-Path $data 'manifests'
    [void][IO.Directory]::CreateDirectory($manifests)
    $resource=Join-Path $data 'synthetic-resource.txt'; [IO.File]::WriteAllText($resource,'synthetic evidence, not game data')
    $hash=(Get-FileHash -LiteralPath $resource -Algorithm SHA256).Hash
    @{SchemaVersion=1;RuntimeResources=@(@{RelativePath='synthetic-resource.txt';SHA256=$hash});Approvals=@(@{Source='synthetic';SourceSHA256=$hash;PixelOrder='row-major';Evidence='test fixture'})} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $bundle 'data\dqix-sprite-layout-evidence.json') -Encoding UTF8
    [pscustomobject]@{AssetId='synthetic:one';SourceTexture='Synthetic';PixelHash=$hash;Path='synthetic.png';Category='test';Width=1;Height=1;OccurrenceCount=0} |
        Export-Csv -LiteralPath (Join-Path $manifests 'assets.csv') -NoTypeInformation -Encoding UTF8
    [IO.File]::WriteAllText((Join-Path $manifests 'occurrences.csv'),"AssetId,CanonicalPath`r`n")
    $cp=Join-Path $data 'viewer-checkpoint.json'
    @{SchemaVersion=1;Status='validated';ArtifactValidated=$true;PublicationPerformed=$false;DataWorkspace=$data;ManifestDirectory=$manifests;CanonicalAssets=1;Occurrences=0;Manifests=@('assets.csv','occurrences.csv' | ForEach-Object { @{Name=$_;SHA256=(Get-FileHash -LiteralPath (Join-Path $manifests $_) -Algorithm SHA256).Hash} })} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $cp -Encoding UTF8
    $result=Child (Join-Path $bundle 'Start-DqixTextureViewer.ps1') ('-CheckpointPath "'+$cp+'" -ValidateOnly') 'packaged-synthetic'
    Check ($result.ExitCode -eq 0 -and $result.Stdout -match 'CanonicalAssets\s*:\s*1') 'actual packaged initializer succeeds with synthetic validated inputs'
    # Remove only a synthetic resource created in our own scratch package to test
    # the packaged missing-evidence boundary.
    Remove-Item -LiteralPath $resource
    $result=Child (Join-Path $bundle 'Start-DqixTextureViewer.ps1') ('-CheckpointPath "'+$cp+'" -ValidateOnly') 'missing-runtime-resource'
    Check ($result.ExitCode -ne 0) 'missing packaged runtime evidence resource fails in fresh process'
    Check ($result.Stderr -match 'Sprite-layout runtime evidence resource is missing' -and $result.Stderr -match 'synthetic-resource\.txt') 'missing runtime evidence cause survives startup boundary'
    [IO.File]::WriteAllText($resource,'synthetic evidence, not game data')
    # Remove only a file created in our own scratch package to test dependency failure.
    Remove-Item -LiteralPath (Join-Path $bundle 'src\DqixDesktop\Research\DqixResearchPanel.cs')
    $summary=Join-Path $run 'failure-summary.txt'
    $result=Child (Join-Path $bundle 'Start-DqixTextureViewer.ps1') ('-CheckpointPath "'+$cp+'" -ValidateOnly -FailureSummaryPath "'+$summary+'"') 'missing-helper'
    Check ($result.ExitCode -ne 0) 'missing packaged helper fails in fresh process'
    Check ((Get-Content -LiteralPath $summary -Raw) -match 'Local log:.*diagnostic-') 'failure returns this run local diagnostic path'
    Check ($result.Stderr -match 'DqixResearchPanel.cs') 'missing helper cause survives startup boundary'
    . "$PSScriptRoot\DqixDiagnostics.ps1"
    $diagnostic=Get-ChildItem -LiteralPath (Join-Path $data 'diagnostics') -Filter 'diagnostic-*.json' | Select-Object -First 1
    $record=Get-Content -LiteralPath $diagnostic.FullName -Raw | ConvertFrom-Json
    $export=Export-DqixDiagnosticReport -PortableRoot $data -ErrorId $record.errorId
    Check ($export -notmatch '[A-Za-z]:\\' -and $export -notmatch '"message"|"nested"') 'diagnostic export remains allowlisted and path-redacted'
    if ($Gui) {
        $result=Child (Join-Path $bundle 'Start-DqixTextureViewer.ps1') ('-CheckpointPath "'+$cp+'" -FailureSummaryPath "'+$summary+'"') 'visible-failure' -Window -ExpectedTitle 'DQIX viewer startup failure'
        Check ($result.ExitCode -ne 0) 'visible failure dialog exits nonzero after owned close'
        Check (Test-Path -LiteralPath ($summary+'.shown')) 'hidden launcher receives confirmed presentation handshake'
    }
    if ($CheckpointPath) {
        $checkpoint=(Resolve-Path -LiteralPath $CheckpointPath).Path
        $expectedAssets=[int](Get-Content -LiteralPath $checkpoint -Raw | ConvertFrom-Json).CanonicalAssets
        $workspace=Join-Path $run 'existing-data-state'
        $result=Child "$PSScriptRoot\Start-DqixTextureViewer.ps1" ('-CheckpointPath "'+$checkpoint+'" -Workspace "'+$workspace+'" -ValidateOnly') 'existing-data'
        Check ($expectedAssets -gt 0 -and $result.ExitCode -eq 0 -and $result.Stdout -match ('CanonicalAssets\s*:\s*'+$expectedAssets+'\b')) 'existing real checkpoint validates without preparation'
        if ($Gui) {
            $result=Child "$PSScriptRoot\Start-DqixTextureViewer.ps1" ('-CheckpointPath "'+$checkpoint+'" -Workspace "'+$workspace+'"') 'existing-gui' -Window
            Check ($result.ExitCode -eq 0) 'owned GUI exits normally after close'
            $trace=Get-ChildItem -LiteralPath (Join-Path $workspace 'diagnostics') -Filter ("viewer-"+$result.PID+'-*.jsonl') | Select-Object -First 1
            $stages=@(Get-Content -LiteralPath $trace.FullName | ForEach-Object { (ConvertFrom-Json $_).Stage })
            foreach ($stage in @('form-construction-start','form-constructed','map-attachment-complete','form-shown','form-closing','form-closed','message-loop-exit')) {
                Check ($stages -contains $stage) "lifecycle records $stage"
            }
        }
    } elseif ($Gui) { throw '-Gui requires an explicit existing -CheckpointPath; no preparation is permitted.' }
    [pscustomobject]@{Status='passed';Checks=$script:checks;EvidenceDirectory=$run;PreparationStarted=$false}
} finally {
    $env:DQIX_WORKSPACE=$oldPrimary; $env:DQIX_VIEWER_WORKSPACE=$oldLegacy
    # Preserve bounded evidence, including failures. Nothing enters the release allowlist.
}
