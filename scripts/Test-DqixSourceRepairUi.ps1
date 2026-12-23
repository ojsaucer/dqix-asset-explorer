<#
.SYNOPSIS
Synthetic source repair/reconnect UI and helper tests (relocation area).
.DESCRIPTION
No ROM, game data or preparation. Fixtures are authored metadata under unique temp
directories. The dialog is launched in a child STA process and observed or driven only
through UIAutomation on that child's own window (exact control AutomationIds, bounded
waits, no enumeration of other windows). External project sources are synthetic 1 KB
files; identity is always their full lowercase SHA256.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh PowerShell STA process.'}
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    # Dot-sourcing the dialog must not open a form. The project source wrappers stay
    # unpublished until a project function needs them (checked in section B).
    . "$PSScriptRoot\Open-DqixSourceRepair.ps1"
} finally { Pop-Location }

$script:checks=0
function Check([bool]$Ok,[string]$Name){
    if(!$Ok){throw "FAIL: $Name"}
    $script:checks++;Write-Host "PASS: $Name"
}
function Write-Utf8([string]$Path,[string]$Text){
    $directory=[IO.Path]::GetDirectoryName($Path);[void][IO.Directory]::CreateDirectory($directory)
    [IO.File]::WriteAllText($Path,$Text,(New-Object Text.UTF8Encoding($false)))
}
function Snapshot([string]$Root){
    if(!(Test-Path -LiteralPath $Root -PathType Container)){return ''}
    return (@(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length).TrimStart('\'),$_.Length,(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }) -join "`n")
}
function Assert-NoResidue([string]$Root){
    $residue=@(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Where-Object {
        $_.Name -match '\.tmp$|\.dqix-journal\.json$|\.recovery\.json$|\.partial$'
    })
    Check ($residue.Count -eq 0) "No temp/journal residue ($(@($residue|ForEach-Object FullName) -join ', '))"
}
function New-RepairFixture {
    param([string]$Run,[string]$Name,[string]$RomSHA256)
    $root=Join-Path $Run $Name
    $scope=Join-Path $root $RomSHA256.Substring(0,16)
    $data=Join-Path $scope 'b-relocation-build'
    $manifests=Join-Path $data 'manifests'
    $baseline=Join-Path $data 'baseline'
    $checkpoint=Join-Path $data 'checkpoint\viewer-checkpoint.json'
    [void][IO.Directory]::CreateDirectory($manifests);[void][IO.Directory]::CreateDirectory($baseline)
    [IO.File]::WriteAllText((Join-Path $baseline 'keep.txt'),'synthetic baseline')
    Write-Utf8 (Join-Path $scope 'rom-identity.json') ([ordered]@{SchemaVersion=1;Kind='dqix-rom-scope';RomSHA256=$RomSHA256}|ConvertTo-Json)
    Write-Utf8 (Join-Path $manifests 'assets.csv') ("AssetId,SourceTexture,PixelHash,Path,Category,Width,Height,OccurrenceCount`r`nAsset:repair,Synthetic,deadbeef,synthetic.png,test,1,1,0`r`n")
    Write-Utf8 (Join-Path $manifests 'occurrences.csv') "AssetId,CanonicalPath`r`n"
    $assetsHash=(Get-FileHash -LiteralPath (Join-Path $manifests 'assets.csv') -Algorithm SHA256).Hash
    $occurrencesHash=(Get-FileHash -LiteralPath (Join-Path $manifests 'occurrences.csv') -Algorithm SHA256).Hash
    Write-Utf8 $checkpoint ([ordered]@{
        SchemaVersion=1;Status='validated';ArtifactValidated=$true;PublicationPerformed=$false
        DataWorkspace=$data;ManifestDirectory=$manifests;RomSHA256=$RomSHA256
        CanonicalAssets=1;Occurrences=0;PreservedBaselineAssets=0;PreservedBaselineOccurrences=0
        BaselineManifestDirectory=$baseline
        Inputs=[ordered]@{(Join-Path $manifests 'assets.csv')=$assetsHash;'external-note.txt'='preserve-external-key'}
        Sentinel='must-survive-repair'
        Manifests=@([ordered]@{Name='assets.csv';SHA256=$assetsHash},[ordered]@{Name='occurrences.csv';SHA256=$occurrencesHash})
    }|ConvertTo-Json -Depth 10)
    Write-Utf8 (Join-Path $scope 'prepared-workspace.json') ([ordered]@{
        SchemaVersion=1;Kind='dqix-prepared-workspace';RomSHA256=$RomSHA256;Fingerprint='synthetic-repair'
        DataWorkspace=$data;Checkpoint=$checkpoint
        CheckpointSHA256=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
    }|ConvertTo-Json -Depth 6)
    return [pscustomobject]@{Root=$root;Scope=$scope;Data=$data;Checkpoint=$checkpoint;RomSHA256=$RomSHA256}
}
function Move-RepairFixture {
    param($Fixture,[string]$Destination)
    Move-Item -LiteralPath $Fixture.Root -Destination $Destination
    $scope=Join-Path $Destination $Fixture.RomSHA256.Substring(0,16)
    return [pscustomobject]@{
        Root=$Destination;Scope=$scope;Data=(Join-Path $scope 'b-relocation-build')
        Checkpoint=(Join-Path $scope 'b-relocation-build\checkpoint\viewer-checkpoint.json');RomSHA256=$Fixture.RomSHA256
    }
}
function Start-DqixTestChild {
    param([string]$Script,[string]$Arguments,[int]$TimeoutMs=240000)
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=Join-Path $PSHOME 'powershell.exe'
    $start.Arguments='-NoProfile -STA -ExecutionPolicy Bypass -File "'+$Script+'" '+$Arguments
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$start
    try {
        if(!$process.Start()){throw 'Child process failed to start.'}
        $out=$process.StandardOutput.ReadToEndAsync();$err=$process.StandardError.ReadToEndAsync()
        if(!$process.WaitForExit($TimeoutMs)){$process.Kill();throw "Child timed out: $Script"}
        [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($out,$err),10000)
        return [pscustomobject]@{ExitCode=$process.ExitCode;Stdout=$out.Result;Stderr=$err.Result}
    } finally {
        if(!$process.HasExited){$process.Kill()}
        $process.Dispose()
    }
}

# Bounded UIAutomation helpers. Every lookup is scoped to the exact child PID's own
# window element; other windows are never enumerated or reported.
$wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
Add-Type -ReferencedAssemblies @('System.Core',(Join-Path $wpf 'UIAutomationClient.dll'),(Join-Path $wpf 'UIAutomationTypes.dll'),(Join-Path $wpf 'WindowsBase.dll')) -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;
public sealed class DqixSourceRepairWindowWatch : IDisposable {
    readonly ManualResetEvent ready = new ManualResetEvent(false);
    readonly ManualResetEvent exited = new ManualResetEvent(false);
    readonly AutomationEventHandler handler;
    Process child;
    public readonly string ExpectedTitle;
    public int ProcessId;
    public AutomationElement Window;
    public DqixSourceRepairWindowWatch(string title) {
        ExpectedTitle = title;
        handler = OnOpened;
        Automation.AddAutomationEventHandler(WindowPattern.WindowOpenedEvent, AutomationElement.RootElement, TreeScope.Subtree, handler);
    }
    void OnOpened(object sender, AutomationEventArgs e) {
        try {
            var element = sender as AutomationElement;
            if (element != null && element.Current.ProcessId == ProcessId && element.Current.Name == ExpectedTitle) { Window = element; ready.Set(); }
        } catch (ElementNotAvailableException) { }
    }
    public void Assign(Process process) {
        child = process; ProcessId = process.Id; process.EnableRaisingEvents = true;
        process.Exited += OnExited;
        if (process.HasExited) exited.Set();
    }
    void OnExited(object sender, EventArgs e) { exited.Set(); }
    public bool Wait(int milliseconds) { return WaitHandle.WaitAny(new WaitHandle[] { ready, exited }, milliseconds) == 0; }
    public void Dispose() {
        Automation.RemoveAutomationEventHandler(WindowPattern.WindowOpenedEvent, AutomationElement.RootElement, handler);
        if (child != null) child.Exited -= OnExited;
    }
}
'@
function Start-RepairDialog {
    param([string]$Arguments)
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=Join-Path $PSHOME 'powershell.exe'
    $start.Arguments='-NoProfile -STA -ExecutionPolicy Bypass -File "'+(Join-Path $PSScriptRoot 'Open-DqixSourceRepair.ps1')+'" '+$Arguments
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$start
    if(!$process.Start()){throw 'The repair dialog process failed to start.'}
    $watch=[DqixSourceRepairWindowWatch]::new('DQIX source repair and reconnect')
    $watch.Assign($process)
    return [pscustomobject]@{Process=$process;Watch=$watch;Out=$process.StandardOutput.ReadToEndAsync();Err=$process.StandardError.ReadToEndAsync()}
}
function Stop-RepairDialog {
    param($Dialog,[string]$Name)
    $process=$Dialog.Process
    try {
        if(!$process.HasExited){
            [void]$process.CloseMainWindow()
            if(!$process.WaitForExit(15000)){$process.Kill();[void]$process.WaitForExit(5000)}
        }
        [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($Dialog.Out,$Dialog.Err),10000)
        if($process.ExitCode -ne 0){Write-Host "DIALOG $Name exit=$($process.ExitCode) stderr=$($Dialog.Err.Result)"}
    } finally {
        if(!$process.HasExited){$process.Kill()}
        $Dialog.Watch.Dispose()
        $process.Dispose()
    }
}
function Find-RepairControl([Windows.Automation.AutomationElement]$Window,[string]$Name){
    $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Name)
    return $Window.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
}
function Get-RepairControl([Windows.Automation.AutomationElement]$Window,[string]$Name){
    $control=Find-RepairControl $Window $Name
    if($null -eq $control){throw "The repair dialog does not expose control '$Name'."}
    return $control
}
function Get-RepairStatusText([Windows.Automation.AutomationElement]$Window){
    return (Get-RepairControl $Window 'SourceRepairReady').Current.Name
}
function Wait-DqixProbe([scriptblock]$Probe,[string]$Name,[int]$TimeoutMs=60000){
    $deadline=[DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    while([DateTime]::UtcNow -lt $deadline){
        if(& $Probe){return}
        Start-Sleep -Milliseconds 250
    }
    throw "Timed out waiting for $Name."
}
function Invoke-RepairControl([Windows.Automation.AutomationElement]$Window,[string]$Name){
    $control=Get-RepairControl $Window $Name
    if(!$control.Current.IsEnabled){throw "Control '$Name' is disabled."}
    [void]$control.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Wait-NoRepairWindow([int]$ProcessId,[int]$TimeoutMs=30000){
    $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$ProcessId)
    $deadline=[DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    while([DateTime]::UtcNow -lt $deadline){
        try {
            if($null -eq [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,$condition)){return $true}
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    return $false
}
function Initialize-RepairPanelTypes {
    if('DqixResearchWindow' -as [type]){return}
    $files=@('DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixExportRules.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs')
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @($files|ForEach-Object{$(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $_)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $_) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $_) } ) })})
}

$run=Join-Path $env:TEMP ('opencode\dqix-source-repair-ui-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($run)
$rom='a'*64
$savedPrompt=$env:DQIX_SOURCE_REPAIR_PROMPT
try {
    # A. The script is dot-sourceable; dot-sourcing did not open the dialog or publish
    #    the project wrappers eagerly.
    foreach($name in @('Get-DqixSourceRepairPlan','Invoke-DqixSourceRepairApply','Request-DqixStartupRepair','Open-DqixSourceRepairForm','Connect-DqixSourceRepairSource','Clear-DqixSourceRepairSource','Initialize-DqixSourceRepairProjectHelpers')){
        Check ($null -ne (Get-Command $name -ErrorAction SilentlyContinue)) "dot-sourcing defines $name"
    }
    Check ($null -eq (Get-Command Get-DqixProjectSourceStatus -ErrorAction SilentlyContinue)) 'project wrappers are not loaded before first project use'

    # B. Panel and standalone host wiring: explicit Sources… request, no crash. This
    #    compiles the shipped research sources first, exactly as Open-DqixResearchWindow.ps1
    #    does, and the lazy project-helper import later reuses those loaded types.
    Initialize-RepairPanelTypes
    $hostWindow=[DqixResearchWindow]::new()
    try {
        $hostWindow.Show();[Windows.Forms.Application]::DoEvents()
        $panel=$hostWindow.Panel
        Check ($panel.Controls.Find('OpenSourceRepair',$true).Length -eq 1) 'the research panel exposes one Sources… control'
        $raised=[Collections.Generic.List[string]]::new()
        $panel.add_SourceRepairRequested([Action]{ $raised.Add('requested') })
        $sourcesButton=$panel.Controls.Find('OpenSourceRepair',$true)[0]
        $sourcesButton.PerformClick();[Windows.Forms.Application]::DoEvents()
        Check ($raised.Count -eq 1) 'the Sources… button raises SourceRepairRequested'
    } finally { $hostWindow.Close();$hostWindow.Dispose() }
    $standalone=[DqixResearchWindow]::new()
    try {
        $standalone.Show();[Windows.Forms.Application]::DoEvents()
        $standaloneButton=$standalone.Panel.Controls.Find('OpenSourceRepair',$true)[0]
        $crashed=$false
        try { $standaloneButton.PerformClick();[Windows.Forms.Application]::DoEvents() } catch { $crashed=$true }
        Check (!$crashed -and $standalone.Visible) 'an unhandled Sources… request never crashes the standalone host'
        Check ($standalone.Panel.StatusText -match 'not hosted') 'the standalone host reports the request locally'
    } finally { $standalone.Close();$standalone.Dispose() }

    # C. Plan is read-only; a scope, data workspace or workspace root all resolve.
    $origin=New-RepairFixture -Run $run -Name 'fixture origin' -RomSHA256 $rom
    $moved=Move-RepairFixture $origin (Join-Path $run 'workspace moved with spaces')
    $before=Snapshot $run
    $plan=Get-DqixSourceRepairPlan -Scope $moved.Scope
    Check ($plan.Prepared.Status -eq 'Relocatable' -and $plan.Repairable) "plan reports Relocatable ($($plan.Prepared.Status): $($plan.Prepared.Reason))"
    Check ($plan.Summary -match 'Relocatable' -and $plan.Summary -match [regex]::Escape($moved.Data)) 'plan summary shows status and proposed data workspace'
    $dataPlan=Get-DqixSourceRepairPlan -Scope $moved.Data
    Check ($dataPlan.Prepared.Status -eq 'Relocatable' -and $dataPlan.Scope -ieq $moved.Scope) 'a prepared data workspace resolves to its ROM scope'
    $rootPlan=Get-DqixSourceRepairPlan -Scope $moved.Root
    Check ($rootPlan.Prepared.Status -eq 'Relocatable' -and $rootPlan.Scope -ieq $moved.Scope) 'a workspace root discovers its single prepared scope'
    $noScopePlan=Get-DqixSourceRepairPlan -Scope ''
    Check ($null -eq $noScopePlan.Prepared -and $noScopePlan.Error -match 'required') 'an empty scope is refused without a service call'
    $badHashPlan=Get-DqixSourceRepairPlan -Scope $moved.Scope -RomSHA256 ('A'*64)
    Check ($null -eq $badHashPlan.Prepared -and $badHashPlan.Error -match 'lowercase ROM SHA256') 'an uppercase ROM hash is refused before any service call'
    Check ((Snapshot $run) -ceq $before) 'planning is read-only'

    # C. Declined apply: the confirmation receives a human-readable summary and no
    #    byte changes.
    $script:declinedText=''
    $declined=Invoke-DqixSourceRepairApply -Scope $moved.Scope -Confirm { param($Text) $script:declinedText=$Text; return $false }
    Check (!$declined.Applied -and $declined.Error -match 'declined') "a declined apply writes nothing ($($declined.Error))"
    Check ($declinedText -match 'Relocatable' -and $declinedText -match 'backups') 'the confirmation receives a human-readable plan/action summary'
    Check ((Snapshot $run) -ceq $before) 'a declined apply leaves every file byte-identical'

    # D. Accepted apply repairs once with retained backups and reports Current.
    $applied=Invoke-DqixSourceRepairApply -Scope $moved.Data -Confirm { return $true }
    Check ($applied.Applied -and $applied.Status -eq 'Current') "the apply reports Current ($($applied.Status): $($applied.Error))"
    Check (@($applied.Backups).Count -eq 2 -and @($applied.Backups|Where-Object{Test-Path -LiteralPath $_ -PathType Leaf}).Count -eq 2) 'the apply reports two retained backup files'
    Check (@($applied.Writes).Count -eq 2) 'the apply reports the pointer and checkpoint writes'
    Check ((Get-DqixSourceRepairPlan -Scope $moved.Scope).Prepared.Status -eq 'Current') 'the plan is Current after the applied repair'
    Check (@(Get-ChildItem -LiteralPath $moved.Root -Recurse -File | Where-Object Name -like '*.bak-*').Count -eq 2) 'exactly two backup copies exist on disk'
    $repaired=Read-DqixPreparedWorkspace $moved.Scope $rom
    Check ($repaired.Checkpoint -ieq $moved.Checkpoint -and $repaired.DataWorkspace -ieq $moved.Data) 'the repaired v2 pointer resolves in place'
    $noop=Invoke-DqixSourceRepairApply -Scope $moved.Scope -Confirm { return $true }
    Check (!$noop.Applied -and $noop.Status -eq 'Current' -and @($noop.Backups).Count -eq 0) 'a second apply on Current is an idempotent no-op'

    # E. Request-DqixStartupRepair: no-op for Current, declined, then accepted.
    $currentBefore=Snapshot $run
    $startupCurrent=Request-DqixStartupRepair -Scope $moved.Scope -Confirm { throw 'the confirmation must not run for a Current plan' }
    Check (!$startupCurrent.Applied -and $startupCurrent.Status -eq 'Current' -and $null -eq $startupCurrent.Error) 'startup repair is a no-op for Current and never asks for confirmation'
    Check ((Snapshot $run) -ceq $currentBefore) 'the Current no-op changed nothing'
    $secondOrigin=New-RepairFixture -Run $run -Name 'second origin' -RomSHA256 $rom
    $second=Move-RepairFixture $secondOrigin (Join-Path $run 'second workspace moved')
    $secondBefore=Snapshot $run
    $startupDeclined=Request-DqixStartupRepair -Scope $second.Scope -Confirm { return $false }
    Check (!$startupDeclined.Applied -and $startupDeclined.Status -eq 'Relocatable' -and $startupDeclined.Error -match 'declined') 'a declined startup repair stops at the plan'
    Check ((Snapshot $run) -ceq $secondBefore) 'a declined startup repair wrote nothing'
    $startupApplied=Request-DqixStartupRepair -Scope $second.Scope -Confirm { return $true }
    Check ($startupApplied.Applied -and $startupApplied.Status -eq 'Current') "an accepted startup repair applies once ($($startupApplied.Error))"
    Check ($startupApplied.Summary -match 'Current') 'the startup outcome reports the refreshed Current status'

    # F. Disconnected without a located workspace refuses; a located under-scope
    #    workspace is the only path to apply.
    $disconnectedOrigin=New-RepairFixture -Run $run -Name 'disconnected origin' -RomSHA256 $rom
    $disconnected=Move-RepairFixture $disconnectedOrigin (Join-Path $run 'disconnected moved')
    $detached=Join-Path $run 'disconnected-detached-data'
    Move-Item -LiteralPath $disconnected.Data -Destination $detached
    $disconnectedBefore=Snapshot $run
    $disconnectedPlan=Get-DqixSourceRepairPlan -Scope $disconnected.Scope
    Check ($disconnectedPlan.Prepared.Status -eq 'Disconnected' -and !$disconnectedPlan.Repairable) 'a missing data workspace plans Disconnected without a repair'
    $refused=Invoke-DqixSourceRepairApply -Scope $disconnected.Scope -Confirm { throw 'the confirmation must not run without a located workspace' }
    Check (!$refused.Applied -and $refused.Error -match 'Refusing') 'apply refuses a Disconnected plan without a located workspace'
    $startupRefused=Request-DqixStartupRepair -Scope $disconnected.Scope -Confirm { throw 'the confirmation must not run without a located workspace' }
    Check (!$startupRefused.Applied -and $startupRefused.Status -eq 'Disconnected') 'startup repair never writes for a Disconnected plan'
    Check ((Snapshot $run) -ceq $disconnectedBefore) 'refused Disconnected repairs wrote nothing'
    $located=Join-Path $disconnected.Scope 'located-build'
    Move-Item -LiteralPath $detached -Destination $located
    $locatedPlan=Get-DqixSourceRepairPlan -Scope $disconnected.Scope -SourceDataWorkspace $located
    Check ($locatedPlan.Prepared.Status -eq 'Relocatable' -and $locatedPlan.Repairable) 'a located under-scope workspace makes the plan relocatable'
    $locatedApply=Invoke-DqixSourceRepairApply -Scope $disconnected.Scope -SourceDataWorkspace $located -Confirm { return $true }
    Check ($locatedApply.Applied -and $locatedApply.Status -eq 'Current') "a located workspace applies through the service ($($locatedApply.Error))"

    # G. Project section: lazy helper publish, session-only external connect, clear.
    Initialize-DqixSourceRepairProjectHelpers
    Check ($null -ne (Get-Command Get-DqixProjectSourceStatus -ErrorAction SilentlyContinue)) 'project wrappers are published on first project use'
    New-DqixPortableRoot (Join-Path $run 'project root') | Out-Null
    $projectId=New-DqixProject -Root (Join-Path $run 'project root') -DisplayName 'Repair "UI" fixture'
    $projectDir=Join-Path $run ('project root\projects\'+$projectId)
    [void][IO.Directory]::CreateDirectory((Join-Path $projectDir 'rom'))
    $sourceBytes=New-Object byte[] 1024
    for($i=0;$i -lt 1024;$i++){$sourceBytes[$i]=[byte](($i*3)%251)}
    [IO.File]::WriteAllBytes((Join-Path $projectDir 'rom\game.nds'),$sourceBytes)
    $sourceHash=[DqixDurableJson]::Hash((Join-Path $projectDir 'rom\game.nds'))
    Set-DqixProjectRomSource -ProjectDir $projectDir -Kind owned-copy -RelativePath 'rom\game.nds' -FullHash $sourceHash -SizeBytes 1024
    [IO.File]::WriteAllText((Join-Path $projectDir 'research\kept.txt'),'KEPT RESEARCH')
    Remove-Item -LiteralPath (Join-Path $projectDir 'rom\game.nds')
    $externalDir=Join-Path $run 'external source directory'
    [void][IO.Directory]::CreateDirectory($externalDir)
    [IO.File]::WriteAllBytes((Join-Path $externalDir 'game.nds'),$sourceBytes)
    $manifestPath=Join-Path $projectDir 'project.json'
    $manifestBefore=[IO.File]::ReadAllText($manifestPath)
    $researchBefore=Snapshot (Join-Path $projectDir 'research')
    $projectPlan=Get-DqixSourceRepairPlan -Scope $moved.Scope -ProjectDirectory $projectDir
    Check ($null -ne $projectPlan.Project -and $projectPlan.Project.Reason -eq 'missing' -and $projectPlan.Summary -match 'Project source') 'the plan includes the project source status when a project is supplied'

    $connectDeclined=Connect-DqixSourceRepairSource -ProjectDirectory $projectDir -ExplicitPath (Join-Path $externalDir 'game.nds') -Confirm { return $false }
    Check (!$connectDeclined.Accepted -and $connectDeclined.Error -match 'declined') 'a declined connect writes nothing'
    Check ([IO.File]::ReadAllText($manifestPath) -ceq $manifestBefore) 'the declined connect left project.json byte-identical'
    $connect=Connect-DqixSourceRepairSource -ProjectDirectory $projectDir -ExplicitPath (Join-Path $externalDir 'game.nds') -Confirm { return $true }
    Check ($connect.Accepted -and !$connect.Persisted) 'an external source is accepted for the session only'
    Check ($connect.Note -match 'not persisted' -and $connect.Note -match [regex]::Escape((Join-Path $externalDir 'game.nds'))) 'the external acceptance carries a visible not-persisted note'
    Check ([IO.File]::ReadAllText($manifestPath) -ceq $manifestBefore) 'an external connect persists nothing'
    Check ([IO.File]::ReadAllText($manifestPath) -notmatch [regex]::Escape($externalDir)) 'no external absolute path appears in the project manifest'
    Check ((Get-DqixProjectSourceStatus -ProjectDir $projectDir).Reason -eq 'missing') 'a later status still reports disconnected until reconnected'

    $inProjectSource=Join-Path $projectDir 'rom\reconnected.nds'
    [IO.File]::WriteAllBytes($inProjectSource,$sourceBytes)
    $connectInside=Connect-DqixSourceRepairSource -ProjectDirectory $projectDir -ExplicitPath $inProjectSource -Confirm { return $true }
    Check ($connectInside.Accepted -and $connectInside.Persisted) "an in-project source is verified and persisted ($($connectInside.Error))"
    $insideStatus=Get-DqixProjectSourceStatus -ProjectDir $projectDir
    Check ($insideStatus.Reason -eq 'connected' -and $insideStatus.RelativePath -eq 'rom\reconnected.nds') 'the persisted in-project source is connected under its verified relative path'
    Check ((Open-DqixProject $projectDir).WriteAllowed) 'the project still opens writable after the connect'

    $clearDeclined=Clear-DqixSourceRepairSource -ProjectDirectory $projectDir -Confirm { return $false }
    Check (!$clearDeclined.Cleared -and $clearDeclined.Error -match 'declined') 'a declined clear writes nothing'
    Check ((Get-DqixProjectSourceStatus -ProjectDir $projectDir).Reason -eq 'connected') 'the declined clear kept the stored source'
    $clear=Clear-DqixSourceRepairSource -ProjectDirectory $projectDir -Confirm { return $true }
    Check ($clear.Cleared) 'the clear reports success'
    $cleared=[DqixDurableJson]::Parse((Open-DqixProject $projectDir).Json)
    Check ($cleared.ContainsKey('romSource') -and $null -eq $cleared['romSource']) 'clear removes only the romSource field'
    Check ($cleared['projectId'] -ceq $projectId) 'clear keeps the project identity'
    Check ((Snapshot (Join-Path $projectDir 'research')) -ceq $researchBefore) 'clear keeps research bytes'
    Check (Test-Path -LiteralPath $inProjectSource) 'clear leaves the source file untouched'
    Check ((Get-DqixProjectSourceStatus -ProjectDir $projectDir).Reason -eq 'no-source') 'the cleared project reports no-source'

    # G2. Cross-process lease conflict: while another owner holds the project lease
    #     (exactly what the viewer process does while a project is open), the
    #     child-dialog/helper path must fail closed and write nothing. This is why
    #     project source connect/clear moved into the in-process Research tab.
    Set-DqixProjectRomSource -ProjectDir $projectDir -Kind owned-copy -RelativePath 'rom\reconnected.nds' -FullHash $sourceHash -SizeBytes 1024
    $leaseManifestBefore=[IO.File]::ReadAllText($manifestPath)
    $leaseResearchBefore=Snapshot (Join-Path $projectDir 'research')
    $blockingLease=[DqixPortableProject]::AcquireLock([DqixDurableJson]::SafePath($projectDir).TrimEnd('\'))
    try {
        $connectBlocked=Connect-DqixSourceRepairSource -ProjectDirectory $projectDir -ExplicitPath $inProjectSource -Confirm { return $true }
        Check (!$connectBlocked.Persisted -and $connectBlocked.Error -match 'used by another process') "the helper connect fails closed while another owner holds the project lease ($($connectBlocked.Error))"
        Check ([IO.File]::ReadAllText($manifestPath) -ceq $leaseManifestBefore) 'the blocked helper connect wrote nothing'
        $clearBlocked=$null
        try { Clear-DqixSourceRepairSource -ProjectDirectory $projectDir -Confirm { return $true } | Out-Null } catch { $clearBlocked=$_ }
        Check ($null -ne $clearBlocked -and $clearBlocked.Exception.Message -match 'used by another process') "the helper clear fails closed while another owner holds the project lease ($($clearBlocked.Exception.Message))"
        Check ([IO.File]::ReadAllText($manifestPath) -ceq $leaseManifestBefore) 'the blocked helper clear wrote nothing'
        Check ((Snapshot (Join-Path $projectDir 'research')) -ceq $leaseResearchBefore) 'the blocked helper path kept research bytes'
    } finally { $blockingLease.Dispose() }
    Check ((Get-DqixProjectSourceStatus -ProjectDir $projectDir).Reason -eq 'connected') 'the blocked helper path kept the verified source identity'

    # G3. Dialog project section: status and guidance only; no cross-process mutation
    #     controls, because the dialog cannot share the open project's lease.
    $projectDialog=Start-RepairDialog ('-Scope "'+$moved.Scope+'" -ProjectDirectory "'+$projectDir+'" -SuppressConfirmations')
    $projectDialogChecks=$false
    try {
        Check ($projectDialog.Watch.Wait(120000)) 'the project-status dialog opened its own window'
        $projectWindow=$projectDialog.Watch.Window
        Wait-DqixProbe { (Get-RepairControl $projectWindow 'ProjectSourceStatus').Current.Name -match 'connected' } 'the dialog project section shows the live stored status'
        Check ($null -eq (Find-RepairControl $projectWindow 'ConnectSource') -and $null -eq (Find-RepairControl $projectWindow 'ClearSource')) 'the dialog offers no cross-process project mutation controls'
        Check ((Get-RepairControl $projectWindow 'ProjectSourceStatus').Current.Name -match 'Research tab') "the dialog points project source changes to the viewer's Research tab"
        Invoke-RepairControl $projectWindow 'Close'
        Check ($projectDialog.Process.WaitForExit(60000)) 'the project-status dialog exited after Close'
        Check (Wait-NoRepairWindow $projectDialog.Process.Id) 'no project-status dialog window was left behind'
        $projectDialogChecks=$true
    } finally {
        Stop-RepairDialog $projectDialog 'project status'
        if(!$projectDialogChecks -and $projectDialog.Process.HasExited -and $projectDialog.Out.IsCompleted){Write-Host "dialog stdout=$($projectDialog.Out.Result)"}
    }

    # H. The dialog in a child STA process: plan text, gating, repair, close.
    $uiOrigin=New-RepairFixture -Run $run -Name 'ui origin' -RomSHA256 $rom
    $ui=Move-RepairFixture $uiOrigin (Join-Path $run 'ui workspace with spaces')
    $dialog=Start-RepairDialog ('-Scope "'+$ui.Data+'" -SuppressConfirmations')
    $relocatableChecks=$false
    try {
        Check ($dialog.Watch.Wait(120000)) "the repair dialog opened its own window (exit=$($dialog.Process.HasExited))"
        $window=$dialog.Watch.Window
        Check ($window.Current.Name -eq 'DQIX source repair and reconnect') 'the dialog window title is exact'
        Wait-DqixProbe { (Get-RepairStatusText $window) -match 'Relocatable' } 'the dialog shows the Relocatable plan'
        Check ((Get-RepairControl $window 'RepairNow').Current.IsEnabled) 'RepairNow is enabled for a Relocatable plan'
        Check (!(Get-RepairControl $window 'LocateData').Current.IsEnabled) 'LocateData is disabled for a Relocatable plan'
        Check ((Get-RepairControl $window 'ProjectSourceStatus').Current.Name -match 'No project') 'the project section shows no project when none was supplied'
        Invoke-RepairControl $window 'RepairNow'
        Wait-DqixProbe { (Get-RepairStatusText $window) -match 'Repair applied' -and (Get-RepairStatusText $window) -match 'Current' } 'invoking repair updates the status to Current'
        Wait-DqixProbe { !(Get-RepairControl $window 'RepairNow').Current.IsEnabled } 'RepairNow is disabled after the repair'
        Invoke-RepairControl $window 'Close'
        Check ($dialog.Process.WaitForExit(60000)) 'the dialog process exited after Close'
        Check (Wait-NoRepairWindow $dialog.Process.Id) 'no dialog window was left behind'
        $relocatableChecks=$true
    } finally {
        Stop-RepairDialog $dialog 'relocatable'
        if(!$relocatableChecks -and $dialog.Process.HasExited -and $dialog.Out.IsCompleted){Write-Host "dialog stdout=$($dialog.Out.Result)"}
    }
    Check ((Get-DqixSourceRepairPlan -Scope $ui.Scope).Prepared.Status -eq 'Current') 'the UI repair left the fixture Current'
    Check (@(Get-ChildItem -LiteralPath $ui.Root -Recurse -File | Where-Object Name -like '*.bak-*').Count -eq 2) 'the UI repair retained two backups'

    # I. The dialog against the already repaired workspace: Current, repair disabled.
    $currentDialog=Start-RepairDialog ('-Scope "'+$ui.Scope+'" -SuppressConfirmations')
    $currentChecks=$false
    try {
        Check ($currentDialog.Watch.Wait(120000)) 'the second dialog opened its own window'
        $currentWindow=$currentDialog.Watch.Window
        Wait-DqixProbe { (Get-RepairStatusText $currentWindow) -match 'Current' } 'the dialog shows the Current plan'
        Check (!(Get-RepairControl $currentWindow 'RepairNow').Current.IsEnabled) 'RepairNow is disabled for a Current plan'
        Check (!(Get-RepairControl $currentWindow 'LocateData').Current.IsEnabled) 'LocateData is disabled for a Current plan'
        Invoke-RepairControl $currentWindow 'Close'
        Check ($currentDialog.Process.WaitForExit(60000)) 'the second dialog exited after Close'
        Check (Wait-NoRepairWindow $currentDialog.Process.Id) 'no second dialog window was left behind'
        $currentChecks=$true
    } finally {
        Stop-RepairDialog $currentDialog 'current'
        if(!$currentChecks -and $currentDialog.Process.HasExited -and $currentDialog.Out.IsCompleted){Write-Host "dialog stdout=$($currentDialog.Out.Result)"}
    }

    # J. Startup integration: the suppressed/ValidateOnly prompt never blocks, never
    #    writes and keeps the existing relocation failure presentation.
    $romFile=Join-Path $run 'synthetic input.nds'
    $romBytes=New-Object byte[] 1024
    for($i=0;$i -lt 1024;$i++){$romBytes[$i]=[byte](($i*5+17)%253)}
    [IO.File]::WriteAllBytes($romFile,$romBytes)
    $romHash=(Get-FileHash -LiteralPath $romFile -Algorithm SHA256).Hash.ToLowerInvariant()
    $startupOrigin=New-RepairFixture -Run $run -Name 'startup origin' -RomSHA256 $romHash
    $startupMoved=Move-RepairFixture $startupOrigin (Join-Path $run 'startup moved with spaces')
    $startupBefore=Snapshot $startupMoved.Scope
    $env:DQIX_SOURCE_REPAIR_PROMPT='suppress'
    $failureSummary=Join-Path $run 'startup-failure-summary.txt'
    $startupRun=Start-DqixTestChild (Join-Path $PSScriptRoot 'Start-DqixTextureViewer.ps1') ('-Workspace "'+$startupMoved.Root+'" -RomPath "'+$romFile+'" -FailureSummaryPath "'+$failureSummary+'" -ValidateOnly') 240000
    Check ($startupRun.ExitCode -eq 1) 'a non-interactive startup failure keeps its exit code'
    Check ($startupRun.Stderr -match 'relocation') 'the relocation-required failure presentation is unchanged'
    Check ((Snapshot $startupMoved.Scope) -ceq $startupBefore) 'the suppressed startup prompt wrote nothing'
    # Native stderr wraps long paths; prove actual file containment using the raw
    # launcher summary rather than a substring in formatted console presentation.
    Check (Test-Path -LiteralPath $failureSummary -PathType Leaf) 'startup wrote the requested unformatted failure summary'
    $failureText=[IO.File]::ReadAllText($failureSummary)
    $logMatch=[regex]::Match($failureText,'(?m)^Local log: (.+)\r?$')
    Check ($logMatch.Success) 'the unformatted summary reports a diagnostic path'
    $diagnosticPath=$logMatch.Groups[1].Value.TrimEnd("`r")
    Check (Test-Path -LiteralPath $diagnosticPath -PathType Leaf) 'the reported startup diagnostic actually exists'
    $diagnosticParent=[IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($diagnosticPath))
    $expectedDiagnosticParent=[IO.Path]::GetFullPath((Join-Path $startupMoved.Root 'diagnostics'))
    Check ($diagnosticParent.Equals($expectedDiagnosticParent,[StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($diagnosticPath) -match '^diagnostic-[a-fA-F0-9-]{36}\.json$') 'the failure diagnostic stayed directly inside the resolved workspace diagnostics directory'
    $failureRecord=Get-Content -LiteralPath $diagnosticPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Check ($failureRecord.message -match 'relocation' -and $failureRecord.stage -match '^checkpoint-(discovery|repair-declined)$') 'the contained diagnostic records the actual checkpoint relocation failure'
    $env:DQIX_SOURCE_REPAIR_PROMPT=$savedPrompt

    Assert-NoResidue $run
    Write-Output "PASS: $script:checks source repair UI/reconnect checks. Synthetic evidence: $run"
} finally {
    $env:DQIX_SOURCE_REPAIR_PROMPT=$savedPrompt
    Get-ChildItem -LiteralPath $run -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Attributes='Normal' } catch { }
    }
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
