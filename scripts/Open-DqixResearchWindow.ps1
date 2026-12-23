<#
.SYNOPSIS
Launches the DQIX research workbench window (standalone).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with -STA.' }
$root = Split-Path -Parent $PSScriptRoot
$files = @('DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixExportRules.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $root $_) -PathType Leaf) { Join-Path $root $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $_) } ) }) }
if (!('DqixResearchWindow' -as [type])) {
    . "$PSScriptRoot\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root $root -Paths $files
}
. "$PSScriptRoot\DqixPortableProject.ps1"
. "$PSScriptRoot\DqixDiagnostics.ps1"
. "$PSScriptRoot\DqixResearchStore.ps1"
. "$PSScriptRoot\DqixBrowserShellModel.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$store = [DqixResearchStore]::Create()
$shell = [DqixBrowserShellModel]::Create()
$win = New-Object DqixResearchWindow
$win.Attach($store, $shell)
$win.ReferenceIndexPath = Join-Path $root 'data\reference-index\reference-index.json'
[System.Windows.Forms.Application]::Run($win)
