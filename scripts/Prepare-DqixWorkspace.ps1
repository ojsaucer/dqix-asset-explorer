<#
.SYNOPSIS
Prepares a hash-scoped local ROM workspace without overwriting earlier builds.
.DESCRIPTION
All required stages and actual launcher validation must pass before activation.
Verified stages resume; -Force starts a fresh build and retains previous output.
-Plan prints the per-stage cache decision without writing anything and takes no lock.
Actual preparation takes the shared heavy-operation lock as operation rom-prep.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RomPath,
    [string]$Workspace,
    [switch]$Force,
    [switch]$NoGui,
    [switch]$Plan,
    [switch]$SkipExclusiveLock
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
$Workspace = (Resolve-DqixWorkspace $Workspace).Workspace
$Workspace = Assert-DqixPreparationWorkspace $Workspace $RomPath
$lockLease = $null
try {
    if (!$Plan -and !$SkipExclusiveLock) {
        $lockHelper = Join-Path $PSScriptRoot '..\ci\Invoke-DqixExclusive.ps1'
        if (!(Test-Path -LiteralPath $lockHelper -PathType Leaf)) {
            throw "Shared exclusive-operation lock helper is missing: $lockHelper"
        }
        . $lockHelper
        $lockLease = Enter-DqixExclusive -Name 'rom-prep' -Operation 'full ROM preparation'
    }
    # -Plan reports which stages would be verified, reused or executed and writes
    # nothing. It never prepares implicitly and never replaces a GUI decision.
    if ($NoGui -or $Plan) {
        & "$PSScriptRoot\Invoke-DqixRomPreparation.ps1" -RomPath $RomPath -Workspace $Workspace -Force:$Force -Plan:$Plan
        return
    }
    Add-Type -AssemblyName System.Windows.Forms
    $cancel = [Threading.CancellationTokenSource]::new()
    $state = [hashtable]::Synchronized(@{Phase='Checking ROM and dependencies'})
    $form = [Windows.Forms.Form]::new()
    $worker = $null; $async = $null
    try {
        $form.Text='DQIX ROM preparation'; $form.Width=600; $form.Height=170; $form.StartPosition='CenterScreen'
        $label=[Windows.Forms.Label]::new(); $label.SetBounds(12,12,555,50); $label.Text=$state.Phase
        $bar=[Windows.Forms.ProgressBar]::new(); $bar.SetBounds(12,65,555,18); $bar.Style='Marquee'
        $button=[Windows.Forms.Button]::new(); $button.SetBounds(450,92,112,28); $button.Text='Cancel'
        $button.Add_Click({$cancel.Cancel();$button.Enabled=$false;$label.Text='Cancelling safely; incomplete output will be retained.'})
        $form.Add_FormClosing({param($sender,$event) if($async -and !$async.IsCompleted){$event.Cancel=$true;$cancel.Cancel()}})
        $form.Controls.AddRange([Windows.Forms.Control[]]@($label,$bar,$button)); $form.Show()
        $worker=[PowerShell]::Create()
        [void]$worker.AddCommand("$PSScriptRoot\Invoke-DqixRomPreparation.ps1").AddParameter('RomPath',$RomPath).AddParameter('Workspace',$Workspace).AddParameter('Force',$Force).AddParameter('ProgressState',$state).AddParameter('CancellationToken',$cancel.Token)
        $async=$worker.BeginInvoke()
        while(!$async.IsCompleted){if(!$cancel.IsCancellationRequested){$label.Text=$state.Phase};[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 75}
        $result=$worker.EndInvoke($async)
        if($worker.HadErrors){throw $worker.Streams.Error[0].Exception}
        $cancel.Token.ThrowIfCancellationRequested()
        if($result.Count -ne 1){throw 'Preparation did not return a unique verified workspace.'}
        $result[0]
    } finally {
        if($worker){$worker.Dispose()}; $cancel.Dispose(); $form.Dispose()
    }
} finally {
    if ($null -ne $lockLease) { Exit-DqixExclusive -Lease $lockLease }
}
