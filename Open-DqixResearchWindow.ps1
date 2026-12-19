<#
.SYNOPSIS
Launches the DQIX research workbench window (standalone).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with -STA.' }
$root = $PSScriptRoot
$files = @('DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixExportRules.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixResearchWindow.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $root $_) -PathType Leaf) { Join-Path $root $_ } else { Join-Path $root ('src\DqixDesktop\' + $_) }) }
if (!('DqixResearchWindow' -as [type])) {
    . "$root\DqixHostCompile.ps1"
    Add-DqixHostCoreTypes -Root $root -Paths $files
}
. "$root\DqixPortableProject.ps1"
. "$root\DqixDiagnostics.ps1"
. "$root\DqixResearchStore.ps1"
. "$root\DqixBrowserShellModel.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$store = [DqixResearchStore]::Create()
$shell = [DqixBrowserShellModel]::Create()
$win = New-Object DqixResearchWindow
$win.Attach($store, $shell)
$win.ReferenceIndexPath = Join-Path $root 'data\reference-index\reference-index.json'
[System.Windows.Forms.Application]::Run($win)
