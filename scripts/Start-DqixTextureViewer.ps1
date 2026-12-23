<#
.SYNOPSIS
Opens the private native-PNG, sprite and map viewer with responsive verified loading.
.DESCRIPTION
Windows PowerShell 5.1 / STA, no SDK install or upload. A rebuildable private cache
is bound to actual manifest, checkpoint, helper and policy bytes. Full provenance
is resolved on demand. Native images and source mappings are never altered.
#>
[CmdletBinding()]
param(
    [string]$CheckpointPath,
    [string]$ManifestDirectory,
    [string]$SavedSelectionDirectory,
    [string]$CacheDirectory,
    [string]$Workspace,
    [string]$RomPath,
    [string]$SymbolPackageRelative = '',
    [string]$SymbolManifestSHA256,
    [switch]$ValidateOnly,
    [switch]$AllowLegacyCheckpoint,
    [string]$FailureSummaryPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$startupStage='startup-script'
$lifecyclePath=$null
function Write-DqixViewerLifecycle([string]$Stage, [string]$Detail = '') {
    $script:startupStage=$Stage
    if (!$script:lifecyclePath) { return }
    $record=[ordered]@{Utc=[DateTime]::UtcNow.ToString('o');ProcessId=$PID;Stage=$Stage;Detail=$Detail}
    [IO.File]::AppendAllText((Get-DqixLocalPath $script:lifecyclePath), (($record | ConvertTo-Json -Compress) + [Environment]::NewLine))
}
trap {
    $failure=$_
    $failureLog=''
    try {
        # Pending repair must fail without mutating the selected workspace,
        # including through this failure-diagnostic path.
        if (!(Get-Command Get-DqixUserDataRoot -ErrorAction SilentlyContinue)) { . "$PSScriptRoot\DqixWorkspace.ps1" }
        $diagRoot=if ($failure.Exception.Message -match 'RecoveryRequired') { Join-Path $env:TEMP 'opencode\viewer-diagnostics' } elseif ($Workspace) { $Workspace } else { Get-DqixUserDataRoot }
        try { $diagRoot=Get-DqixLocalPath $diagRoot; [void][IO.Directory]::CreateDirectory((Join-Path $diagRoot 'diagnostics')) }
        catch { $diagRoot=Join-Path ([IO.Path]::GetTempPath()) 'DqixViewerDiagnostics' }
        if (!(Get-Command Write-DqixDiagnostic -ErrorAction SilentlyContinue)) { . "$PSScriptRoot\DqixDiagnostics.ps1" }
        try {
            $rec=Write-DqixDiagnostic -PortableRoot $diagRoot -Stage $startupStage -Message $failure.Exception.ToString() -Nested @($failure.ScriptStackTrace)
        } catch {
            $diagRoot=Join-Path ([IO.Path]::GetTempPath()) 'DqixViewerDiagnostics'
            $rec=Write-DqixDiagnostic -PortableRoot $diagRoot -Stage $startupStage -Message $failure.Exception.ToString() -Nested @($failure.ScriptStackTrace)
        }
        $failureLog=Join-Path $diagRoot $rec.logPath
    } catch { $failureLog='Diagnostic writing failed: '+$_.Exception.Message }
    $dataRootLine=if ($Workspace) { $Workspace } else { $null }
    $summary="DQIX viewer failed at $startupStage.`r`n$($failure.Exception.Message)`r`nData workspace: $dataRootLine`r`nLocal log: $failureLog"
    if ($FailureSummaryPath) {
        try { [IO.File]::WriteAllText([IO.Path]::GetFullPath($FailureSummaryPath),$summary,[Text.Encoding]::Unicode) } catch { Write-Warning 'Launcher summary could not be written.' }
    }
    Write-Error -Message $summary -ErrorAction Continue
    try { Write-DqixViewerLifecycle 'failure-presentation' ('ValidateOnly='+$ValidateOnly) } catch { }
    if (!$ValidateOnly) {
        try {
            Add-Type -AssemblyName System.Windows.Forms
            if (!('DqixViewerShell.WindowNative' -as [type])) {
                Add-Type -Namespace DqixViewerShell -Name WindowNative -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr hWnd, int nCmdShow);'
            }
            # An explicit managed form can be re-shown after SW_HIDE and owns its
            # message loop independently of the disposed loading shell.
            $errorForm=[Windows.Forms.Form]::new()
            try {
                $errorForm.Text='DQIX viewer startup failure'; $errorForm.Width=720; $errorForm.Height=300; $errorForm.StartPosition='CenterScreen'
                $errorText=[Windows.Forms.TextBox]::new(); $errorText.Multiline=$true; $errorText.ReadOnly=$true; $errorText.ScrollBars='Vertical'; $errorText.Dock='Fill'; $errorText.Text=$summary
                $errorClose=[Windows.Forms.Button]::new(); $errorClose.Text='Close'; $errorClose.Dock='Bottom'; $errorClose.Height=32
                $errorClose.add_Click({ $errorForm.Close() })
                $errorForm.Controls.Add($errorText); $errorForm.Controls.Add($errorClose)
                $errorForm.add_Shown({
                    param($sender,$e)
                    [void][DqixViewerShell.WindowNative]::ShowWindow($sender.Handle,5)
                    Write-DqixViewerLifecycle 'failure-form-shown' ('Handle='+$sender.Handle)
                    if ($FailureSummaryPath) {
                        try { [IO.File]::WriteAllText($FailureSummaryPath+'.shown','shown') } catch { Write-Warning 'Launcher presentation handshake could not be written.' }
                    }
                })
                [Windows.Forms.Application]::Run($errorForm)
                Write-DqixViewerLifecycle 'failure-form-loop-exit'
            } finally { $errorForm.Dispose() }
        }
        catch { Write-Warning 'Could not display startup failure; see stderr/local diagnostic.' }
    }
    exit 1
}
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
if('DqixTextureViewer' -as [type]){throw 'Start the viewer in a fresh PowerShell process to avoid stale helpers.'}
. "$PSScriptRoot\DqixWorkspace.ps1"
$diagScript=Join-Path $PSScriptRoot 'DqixDiagnostics.ps1'
if (Test-Path -LiteralPath $diagScript) { . $diagScript }
# Source-repair helpers are dot-sourced for the one-shot relocation prompt below.
# The script's main guard keeps dot-sourcing from opening the repair dialog.
$sourceRepairScript=Join-Path $PSScriptRoot 'Open-DqixSourceRepair.ps1'
if (Test-Path -LiteralPath $sourceRepairScript -PathType Leaf) { . $sourceRepairScript }
$explicitWorkspace = [bool]$Workspace -or [bool]$env:DQIX_WORKSPACE -or [bool]$env:DQIX_VIEWER_WORKSPACE
$layout=Resolve-DqixWorkspace $Workspace
$Workspace=$layout.Workspace
Assert-DqixWorkspaceNoPendingRepair $Workspace
[void][IO.Directory]::CreateDirectory((Get-DqixLocalPath (Join-Path $Workspace 'diagnostics')))
$lifecyclePath=Join-Path $Workspace ('diagnostics\viewer-'+$PID+'-'+[guid]::NewGuid().ToString('N')+'.jsonl')
Write-DqixViewerLifecycle 'workspace-resolved' ($layout.Source+': '+$Workspace)
Write-DqixViewerLifecycle 'checkpoint-discovery'
$romHash = $null
# One explicit repair offer and one retry, and only for the relocation-required
# message. Declining, an ineligible plan or an unrepaired failure rethrows the
# original error below, so the existing failure presentation is unchanged.
$discoveryAttempt=0
$discoveryDone=$false
while(!$discoveryDone){
    $discoveryAttempt++
    try {
        if ($RomPath) {
            $RomPath = Get-DqixLocalPath $RomPath
            $romHash = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
            if (!$CheckpointPath) {
                $prepared = Read-DqixPreparedWorkspace (Get-DqixRomScope $Workspace $romHash) $romHash
                if ($prepared) { $CheckpointPath = $prepared.Checkpoint }
            }
        }
        if (!$CheckpointPath -and !$RomPath) {
            $legacy = Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'
            if ($AllowLegacyCheckpoint -and !$explicitWorkspace -and (Test-Path -LiteralPath $legacy)) { $CheckpointPath = $legacy }
            else { $CheckpointPath = Find-DqixCheckpoint $Workspace }
        }
        $discoveryDone=$true
    } catch {
        $discoveryFailure=$_
        if ($discoveryAttempt -ge 2 -or
            $discoveryFailure.Exception.Message -notmatch 'relocation is required|relocation or reconnect is required' -or
            !(Get-Command Request-DqixStartupRepair -ErrorAction SilentlyContinue)) { throw $discoveryFailure }
        Write-DqixViewerLifecycle 'checkpoint-repair-prompt' $discoveryFailure.Exception.Message
        $discoveryRepairScope=$Workspace
        if ($romHash) { $discoveryRepairScope=Get-DqixRomScope $Workspace $romHash }
        # Non-interactive runs never block and never repair automatically: the
        # confirmation declines, so no write happens. A suppression hook cannot
        # change service behavior.
        $discoveryRepairConfirm={ param([string]$Text) return $false }
        if (!$ValidateOnly -and $env:DQIX_SOURCE_REPAIR_PROMPT -ne 'suppress') {
            Add-Type -AssemblyName System.Windows.Forms
            $discoveryRepairConfirm={
                param([string]$Text)
                return ([Windows.Forms.MessageBox]::Show($Text,'DQIX prepared workspace relocation',[Windows.Forms.MessageBoxButtons]::YesNo,[Windows.Forms.MessageBoxIcon]::Question) -eq [Windows.Forms.DialogResult]::Yes)
            }
        }
        $discoveryRepair=$null
        try { $discoveryRepair=Request-DqixStartupRepair -Scope $discoveryRepairScope -RomSHA256 $romHash -Confirm $discoveryRepairConfirm }
        catch { Write-DqixViewerLifecycle 'checkpoint-repair-error' $_.Exception.Message }
        if($null -eq $discoveryRepair -or !$discoveryRepair.Applied){
            Write-DqixViewerLifecycle 'checkpoint-repair-declined' $(if($discoveryRepair){'Status='+$discoveryRepair.Status}else{'no-result'})
            throw $discoveryFailure
        }
        Write-DqixViewerLifecycle 'checkpoint-repair-applied' ('Status='+$discoveryRepair.Status)
        $CheckpointPath=$null
    }
}
if (!$CheckpointPath) {
    if ($ValidateOnly) { throw 'No prepared checkpoint. Run Prepare-DqixWorkspace.ps1 first or pass -CheckpointPath.' }
    if (!$RomPath) {
        Add-Type -AssemblyName System.Windows.Forms
        $dialog = [Windows.Forms.OpenFileDialog]::new()
        try {
            $dialog.Title = 'Select a supported DQIX ROM to prepare locally'
            $dialog.Filter = 'Nintendo DS ROM (*.nds)|*.nds'
            if ($dialog.ShowDialog() -ne [Windows.Forms.DialogResult]::OK) { throw 'No ROM selected.' }
            $RomPath = $dialog.FileName
        } finally { $dialog.Dispose() }
        $romHash = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    Write-DqixViewerLifecycle 'rom-preparation'
    & (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File "$PSScriptRoot\Prepare-DqixWorkspace.ps1" -RomPath $RomPath -Workspace $Workspace
    if ($LASTEXITCODE -ne 0) { throw "ROM preparation failed (exit $LASTEXITCODE)." }
    $prepared = Read-DqixPreparedWorkspace (Get-DqixRomScope $Workspace $romHash) $romHash
    if (!$prepared) { throw 'Preparation did not produce a verified workspace receipt.' }
    $CheckpointPath = $prepared.Checkpoint
}
Write-DqixViewerLifecycle 'checkpoint-reading'
$CheckpointPath = Get-DqixLocalPath $CheckpointPath
Assert-DqixNoPendingRepair ([IO.Path]::GetDirectoryName($CheckpointPath))
$selectedCheckpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($romHash -and (!$selectedCheckpoint.PSObject.Properties['RomSHA256'] -or $selectedCheckpoint.RomSHA256 -cne $romHash)) { throw 'Selected checkpoint does not belong to the supplied ROM.' }
$checkpointBuild = Split-Path -Parent (Split-Path -Parent $CheckpointPath)
$dataWorkspace = (Split-Path -Parent $PSScriptRoot)
if ($selectedCheckpoint.PSObject.Properties['DataWorkspace'] -and $selectedCheckpoint.DataWorkspace) {
    $recordedDataWorkspace = [string]$selectedCheckpoint.DataWorkspace
    if (![IO.Path]::IsPathRooted($recordedDataWorkspace)) { $recordedDataWorkspace = Join-Path $checkpointBuild $recordedDataWorkspace }
    $dataWorkspace = Get-DqixLocalPath $recordedDataWorkspace
}
Assert-DqixNoPendingRepair $dataWorkspace
if ($selectedCheckpoint.PSObject.Properties['ManifestDirectory'] -and $selectedCheckpoint.ManifestDirectory) {
    $recordedManifestDirectory = [string]$selectedCheckpoint.ManifestDirectory
    if (![IO.Path]::IsPathRooted($recordedManifestDirectory)) { $recordedManifestDirectory = Join-Path $checkpointBuild $recordedManifestDirectory }
    Assert-DqixNoPendingRepair $recordedManifestDirectory
}
if(!$SavedSelectionDirectory){$SavedSelectionDirectory=Join-Path $dataWorkspace 'VIEWER_USER_DATA\selections'}
if(!$CacheDirectory){$CacheDirectory=Join-Path $dataWorkspace 'VIEWER_USER_DATA\startup-cache'}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (!$ValidateOnly) { [Windows.Forms.Application]::SetUnhandledExceptionMode([Windows.Forms.UnhandledExceptionMode]::ThrowException) }
$state=[hashtable]::Synchronized(@{Phase='Starting verified private viewer';Notice=''})
$cancellation=[Threading.CancellationTokenSource]::new()
$shell=$null;$worker=$null;$library=$null;$viewer=$null;$result=$null
$label=$null;$bar=$null;$cancel=$null;$async=$null
$events=[Collections.Generic.List[object]]::new()
$lastPhase=''
try {
    if(!$ValidateOnly){
        [Windows.Forms.Application]::EnableVisualStyles()
        if(!('DqixViewerShell.WindowNative' -as [type])){
            Add-Type -Namespace DqixViewerShell -Name WindowNative -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr hWnd, int nCmdShow);'
        }
        $shell=[Windows.Forms.Form]::new()
        $shell.Text='DQIX private viewer — loading';$shell.Width=620;$shell.Height=195;$shell.StartPosition='CenterScreen'
        $label=[Windows.Forms.Label]::new();$label.SetBounds(14,14,575,65);$label.Text=$state.Phase
        $bar=[Windows.Forms.ProgressBar]::new();$bar.SetBounds(14,84,575,18);$bar.Style='Blocks';$bar.Minimum=0;$bar.Maximum=12;$bar.Value=0
        $cancel=[Windows.Forms.Button]::new();$cancel.SetBounds(480,110,109,28);$cancel.Text='Cancel'
        $cancel.add_Click({$cancellation.Cancel();$cancel.Enabled=$false;$label.Text='Cancelling safely…'})
        $shell.add_FormClosing({
            param($sender,$e)
            # Cancellation is honored before the worker is assigned too. Closing the loading
            # window during checkpoint reading must not dispose the shell under the startup
            # script; the worker will observe the canceled token at its first checkpoint.
            if($null -eq $worker -or $null -eq $async -or !$async.IsCompleted){$e.Cancel=$true;$cancellation.Cancel();$label.Text='Cancelling safely…'}
        })
        $shell.Controls.AddRange([Windows.Forms.Control[]]@($label,$bar,$cancel))
        $shell.Show();$shell.Refresh();[Windows.Forms.Application]::DoEvents()
        # A hidden launcher sets the process startup state to SW_HIDE, which Windows applies
        # to this window's first ShowWindow call. Re-show explicitly so the loading UI is
        # always visible; this is a no-op when the window is already visible.
        [void][DqixViewerShell.WindowNative]::ShowWindow($shell.Handle,5);[Windows.Forms.Application]::DoEvents()
    }
    Write-DqixViewerLifecycle 'catalog-initialization'
    $worker=[PowerShell]::Create()
    [void]$worker.AddCommand((Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1')).AddParameter('CheckpointPath',$CheckpointPath).AddParameter('ManifestDirectory',$ManifestDirectory).AddParameter('DataWorkspace',$dataWorkspace).AddParameter('CacheDirectory',$CacheDirectory).AddParameter('ProgressState',$state).AddParameter('CancellationToken',$cancellation.Token)
    if(!$ValidateOnly){[void]$worker.AddParameter('SavedSelectionDirectory',$SavedSelectionDirectory)}
    $async=$worker.BeginInvoke()
    while(!$async.IsCompleted){
        if($state.Phase -cne $lastPhase){
            $lastPhase=$state.Phase
            Write-DqixViewerLifecycle 'catalog-initialization' $lastPhase
            $events.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Phase=$lastPhase})
            if($null -ne $shell){$label.Text=$state.Notice+"`r`n"+$lastPhase}
            if($null -ne $bar -and $bar.Value -lt $bar.Maximum){$bar.Value=[Math]::Min($bar.Maximum,$bar.Value+1)}
        }
        if($null -ne $shell){[Windows.Forms.Application]::DoEvents()}
        Start-Sleep -Milliseconds 15
    }
    try { $output=$worker.EndInvoke($async) }
    catch {
        # PowerShell wraps a worker-side OperationCanceledException in EndInvoke. Classify it
        # from the explicit cancellation request rather than reporting a startup failure.
        if($cancellation.IsCancellationRequested){
            Write-DqixViewerLifecycle 'startup-cancelled' 'catalog-initialization: cancellation requested'
            if($null -ne $shell){$shell.Hide()}
            exit 0
        }
        throw
    }
    if($output.Count -eq 1){$result=$output[0];$library=$result.Library}
    if($worker.HadErrors){throw $worker.Streams.Error[0].Exception}
    $cancellation.Token.ThrowIfCancellationRequested()
    if($output.Count -ne 1){throw 'Startup worker returned no unique verified catalog.'}
    Write-DqixViewerLifecycle 'catalog-verified'
    $result=$output[0];$library=$result.Library;$mapSources=$result.Maps
    $checkpointFile=$result.Checkpoint;$manifests=$result.ManifestDirectory
    $log=Join-Path $CacheDirectory ("startup-{0}.json" -f $PID)
    [DqixViewerStartup]::PrivateDirectory([IO.Path]::GetFullPath($CacheDirectory));[DqixViewerStartup]::NoLinks($log)
    [ordered]@{Status='verified';CacheState=$result.CacheState;Fingerprint=$result.Fingerprint;Notice=$state.Notice;Events=$events.ToArray();FullRowsResolved=$library.Catalog.ResolvedRows} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $log -Encoding UTF8
    if($state.Notice){Write-Warning $state.Notice}
    if($null-ne $result.ResourcePackages){
        if(($SymbolPackageRelative -and $SymbolPackageRelative-cne $result.SymbolPackageRelative) -or ($SymbolManifestSHA256 -and $SymbolManifestSHA256-ine $result.SymbolManifestSHA256)){
            throw 'Symbol override differs from the ROM checkpoint resource binding.'
        }
        $SymbolPackageRelative=$result.SymbolPackageRelative;$SymbolManifestSHA256=$result.SymbolManifestSHA256
    }
    if($ValidateOnly){
        [pscustomobject]@{CanonicalAssets=$library.Items.Count;Occurrences=$library.OccurrenceCount;SpriteSources=$library.SpriteSources.Count;MapSources=$mapSources.Count;Checkpoint=$checkpointFile;PrivateOnly=$true;CacheState=$result.CacheState;Fingerprint=$result.Fingerprint;FullRowsResolved=$library.Catalog.ResolvedRows;FontEntries=$result.FontEntries;SymbolEntries=$result.SymbolEntries}
        return
    }
    Write-DqixViewerLifecycle 'form-construction-start'
    $label.Text='Creating native controls and first-page inspection';$shell.Refresh()
    $viewer=[DqixTextureViewer]::new($library,$result.SavedSelections)
    Write-DqixViewerLifecycle 'form-constructed'
    $viewer.FontWorkspace=$result.DataWorkspace
    $viewer.FontManifestSHA256=$result.FontManifestSHA256
    $viewer.SymbolWorkspace=$result.DataWorkspace
    $viewer.SymbolPackageRelative=$SymbolPackageRelative
    $viewer.SymbolManifestSHA256=$SymbolManifestSHA256
    Write-DqixViewerLifecycle 'map-attachment-start'
    if($mapSources.Count){$viewer.AttachMaps($mapSources)}
    if($result.DataWorkspace){
        $viewer.AttachPackages((Join-Path $result.DataWorkspace 'UNPACKED'))
        $viewer.AttachGameFonts($result.DataWorkspace)
    }
    Write-DqixViewerLifecycle 'map-attachment-complete'
    $viewer.add_Shown({ Write-DqixViewerLifecycle 'form-shown' ('Handle='+$viewer.Handle+'; Visible='+$viewer.Visible) })
    $viewer.add_FormClosing({ param($sender,$e) Write-DqixViewerLifecycle 'form-closing' ('Reason='+$e.CloseReason+'; Cancel='+$e.Cancel) })
    $viewer.add_FormClosed({ param($sender,$e) Write-DqixViewerLifecycle 'form-closed' ('Reason='+$e.CloseReason) })
    $shell.Close();$shell.Dispose();$shell=$null
    Write-DqixViewerLifecycle 'message-loop-start'
    try{
        [Windows.Forms.Application]::Run($viewer)
        Write-DqixViewerLifecycle 'message-loop-exit'
    }
    finally{$viewer.Dispose();$viewer=$null}
} catch {
    $failure=$_.Exception
    # A user-requested cancellation is a normal outcome, not a startup failure. Do not write a
    # failure diagnostic, show an error form, retry, or claim cache recovery for this path.
    if($cancellation.IsCancellationRequested){
        try { Write-DqixViewerLifecycle 'startup-cancelled' ($startupStage+': cancellation requested') } catch { }
        if($null -ne $shell){try { $shell.Hide() } catch { }}
        exit 0
    }
    $failedStage=$startupStage
    try { Write-DqixViewerLifecycle 'failure' ($failedStage+': '+$failure.ToString()) }
    catch { Write-Warning 'Could not append lifecycle failure record.' }
    $startupStage=$failedStage
    try {
        if(('DqixViewerStartup' -as [type]) -and (Test-Path -LiteralPath $CacheDirectory)){
            [DqixViewerStartup]::PrivateDirectory([IO.Path]::GetFullPath($CacheDirectory))
            $log=Join-Path $CacheDirectory ("startup-{0}.json" -f $PID)
            if('DqixViewerStartup' -as [type]){[DqixViewerStartup]::NoLinks($log)}
            [ordered]@{Status='failed-or-cancelled';Error=$failure.ToString();Events=$events.ToArray()}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath $log -Encoding UTF8
        }
    } catch { Write-Warning "Could not write startup diagnostic: $_" }
    if ($null -ne $shell) { $shell.Hide() }
    throw $failure
} finally {
    if($null -ne $viewer){$viewer.Dispose()}
    if($null -ne $worker){$worker.Dispose()}
    if($null -ne $shell){$shell.Dispose()}
    if($null -ne $library -and $null -ne $library.Catalog){$library.Catalog.Dispose()}
    $cancellation.Dispose()
}
