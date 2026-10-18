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
    [string]$SymbolPackageRelative = 'SYMBOL_LIBRARY',
    [string]$SymbolManifestSHA256,
    [switch]$ValidateOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
if('DqixTextureViewer' -as [type]){throw 'Start the viewer in a fresh PowerShell process to avoid stale helpers.'}
. "$PSScriptRoot\DqixWorkspace.ps1"
$explicitWorkspace = [bool]$Workspace -or [bool]$env:DQIX_WORKSPACE -or [bool]$env:DQIX_VIEWER_WORKSPACE
if (!$Workspace) { $Workspace = $env:DQIX_WORKSPACE }
if (!$Workspace) { $Workspace = $env:DQIX_VIEWER_WORKSPACE }
if (!$Workspace) { $Workspace = Join-Path $env:LOCALAPPDATA 'DqixViewer' }
$Workspace = Get-DqixLocalPath $Workspace
$romHash = $null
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
    if (!$explicitWorkspace -and (Test-Path -LiteralPath $legacy)) { $CheckpointPath = $legacy }
    else { $CheckpointPath = Find-DqixCheckpoint $Workspace }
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
    & (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File "$PSScriptRoot\Prepare-DqixWorkspace.ps1" -RomPath $RomPath -Workspace $Workspace
    if ($LASTEXITCODE -ne 0) { throw "ROM preparation failed (exit $LASTEXITCODE)." }
    $prepared = Read-DqixPreparedWorkspace (Get-DqixRomScope $Workspace $romHash) $romHash
    if (!$prepared) { throw 'Preparation did not produce a verified workspace receipt.' }
    $CheckpointPath = $prepared.Checkpoint
}
$CheckpointPath = Get-DqixLocalPath $CheckpointPath
$selectedCheckpoint = Get-Content -LiteralPath $CheckpointPath -Raw | ConvertFrom-Json
if ($romHash -and (!$selectedCheckpoint.PSObject.Properties['RomSHA256'] -or $selectedCheckpoint.RomSHA256 -cne $romHash)) { throw 'Selected checkpoint does not belong to the supplied ROM.' }
$dataWorkspace = $PSScriptRoot
if ($selectedCheckpoint.PSObject.Properties['DataWorkspace']) { $dataWorkspace = Get-DqixLocalPath $selectedCheckpoint.DataWorkspace }
if(!$SavedSelectionDirectory){$SavedSelectionDirectory=Join-Path $dataWorkspace 'VIEWER_USER_DATA\selections'}
if(!$CacheDirectory){$CacheDirectory=Join-Path $dataWorkspace 'VIEWER_USER_DATA\startup-cache'}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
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
            if($null -ne $worker -and !$async.IsCompleted){$e.Cancel=$true;$cancellation.Cancel();$label.Text='Cancelling safely…'}
        })
        $shell.Controls.AddRange([Windows.Forms.Control[]]@($label,$bar,$cancel))
        $shell.Show();$shell.Refresh();[Windows.Forms.Application]::DoEvents()
        # A hidden launcher sets the process startup state to SW_HIDE, which Windows applies
        # to this window's first ShowWindow call. Re-show explicitly so the loading UI is
        # always visible; this is a no-op when the window is already visible.
        [void][DqixViewerShell.WindowNative]::ShowWindow($shell.Handle,5);[Windows.Forms.Application]::DoEvents()
    }
    $worker=[PowerShell]::Create()
    [void]$worker.AddCommand((Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1')).AddParameter('CheckpointPath',$CheckpointPath).AddParameter('ManifestDirectory',$ManifestDirectory).AddParameter('DataWorkspace',$dataWorkspace).AddParameter('CacheDirectory',$CacheDirectory).AddParameter('ProgressState',$state).AddParameter('CancellationToken',$cancellation.Token)
    if(!$ValidateOnly){[void]$worker.AddParameter('SavedSelectionDirectory',$SavedSelectionDirectory)}
    $async=$worker.BeginInvoke()
    while(!$async.IsCompleted){
        if($state.Phase -cne $lastPhase){
            $lastPhase=$state.Phase
            $events.Add([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Phase=$lastPhase})
            if($null -ne $shell){$label.Text=$state.Notice+"`r`n"+$lastPhase}
            if($null -ne $bar -and $bar.Value -lt $bar.Maximum){$bar.Value=[Math]::Min($bar.Maximum,$bar.Value+1)}
        }
        if($null -ne $shell){[Windows.Forms.Application]::DoEvents()}
        Start-Sleep -Milliseconds 15
    }
    $output=$worker.EndInvoke($async)
    if($output.Count -eq 1){$result=$output[0];$library=$result.Library}
    if($worker.HadErrors){throw $worker.Streams.Error[0].Exception}
    $cancellation.Token.ThrowIfCancellationRequested()
    if($output.Count -ne 1){throw 'Startup worker returned no unique verified catalog.'}
    $result=$output[0];$library=$result.Library;$mapSources=$result.Maps
    $checkpointFile=$result.Checkpoint;$manifests=$result.ManifestDirectory
    $log=Join-Path $CacheDirectory ("startup-{0}.json" -f $PID)
    [DqixViewerStartup]::PrivateDirectory([IO.Path]::GetFullPath($CacheDirectory));[DqixViewerStartup]::NoLinks($log)
    [ordered]@{Status='verified';CacheState=$result.CacheState;Fingerprint=$result.Fingerprint;Notice=$state.Notice;Events=$events.ToArray();FullRowsResolved=$library.Catalog.ResolvedRows} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $log -Encoding UTF8
    if($state.Notice){Write-Warning $state.Notice}
    if($ValidateOnly){
        [pscustomobject]@{CanonicalAssets=$library.Items.Count;Occurrences=$library.OccurrenceCount;SpriteSources=$library.SpriteSources.Count;MapSources=$mapSources.Count;Checkpoint=$checkpointFile;PrivateOnly=$true;CacheState=$result.CacheState;Fingerprint=$result.Fingerprint;FullRowsResolved=$library.Catalog.ResolvedRows}
        return
    }
    $label.Text='Creating native controls and first-page inspection';$shell.Refresh()
    $viewer=[DqixTextureViewer]::new($library,$result.SavedSelections)
    $viewer.FontWorkspace=$result.DataWorkspace
    $viewer.SymbolWorkspace=$result.DataWorkspace
    $viewer.SymbolPackageRelative=$SymbolPackageRelative
    $viewer.SymbolManifestSHA256=$SymbolManifestSHA256
    if($mapSources.Count){$viewer.AttachMaps($mapSources)}
    $shell.Close();$shell.Dispose();$shell=$null
    try{[Windows.Forms.Application]::Run($viewer)}
    finally{$viewer.Dispose();$viewer=$null}
} catch {
    $failure=$_.Exception
    if($null -ne $shell){
        $bar.Style='Blocks';$label.Text='ERROR / CANCELLED: '+$failure.Message;$cancel.Text='Close';$cancel.Enabled=$true
        $cancel.add_Click({$shell.Close()})
        $shell.Refresh()
    }
    try {
        if(('DqixViewerStartup' -as [type]) -and (Test-Path -LiteralPath $CacheDirectory)){
            [DqixViewerStartup]::PrivateDirectory([IO.Path]::GetFullPath($CacheDirectory))
            $log=Join-Path $CacheDirectory ("startup-{0}.json" -f $PID)
            if('DqixViewerStartup' -as [type]){[DqixViewerStartup]::NoLinks($log)}
            [ordered]@{Status='failed-or-cancelled';Error=$failure.ToString();Events=$events.ToArray()}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath $log -Encoding UTF8
        }
    } catch { Write-Warning "Could not write startup diagnostic: $_" }
    if($null -ne $shell){
        if($cancellation.IsCancellationRequested){$shell.Close()}
        else {while($shell.Visible){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 30}}
    }
    throw $failure
} finally {
    if($null -ne $viewer){$viewer.Dispose()}
    if($null -ne $worker){$worker.Dispose()}
    if($null -ne $shell){$shell.Dispose()}
    if($null -ne $library -and $null -ne $library.Catalog){$library.Catalog.Dispose()}
    $cancellation.Dispose()
}
