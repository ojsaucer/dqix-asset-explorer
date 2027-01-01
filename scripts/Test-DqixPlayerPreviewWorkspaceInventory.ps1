[CmdletBinding()] param(
    [string]$IndexPath,
    [string]$Workspace=''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')
if ([string]::IsNullOrEmpty($IndexPath)) {
    if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace=[string]$env:DQIX_PREPARED_WORKSPACE }
    if ([string]::IsNullOrWhiteSpace($Workspace)) { $IndexPath = Join-Path (Get-Location) 'DQIX_DATA\evidence\index\equipment-inventory-index.json' }
    else { $IndexPath = Join-Path ([IO.Path]::GetFullPath($Workspace)) 'evidence\index\equipment-inventory-index.json' }
}
# The index is built from the ROM during normal preparation into local workspace evidence and is not committed.
if (!(Test-Path -LiteralPath $IndexPath)) {
    Write-Output ('SKIP the equipment inventory index is not in this checkout (' + $IndexPath + '). It is built from the ROM and is not committed, so the inventory panel cases did not run.')
    return
}
$browser = [DqixPlayerPreviewBrowser]::new()
$loaded = $browser.TryLoadIndex($IndexPath)
$status = ([System.Windows.Forms.Label]$browser.Controls.Find('PlayerPreviewStatus', $true)[0]).Text
$list = [System.Windows.Forms.ListBox]$browser.Controls.Find('EquipmentRows', $true)[0]
if (!$loaded) { throw "Inventory load failed: $status" }
if ($list.Items.Count -eq 0) { throw "Inventory loaded but no visible rows: $status" }
$search = [System.Windows.Forms.TextBox]$browser.Controls.Find('InventorySearch', $true)[0]
$search.Text = 'Rusty Sword'
if ($list.Items.Count -ne 1) { throw "Rusty Sword search returned $($list.Items.Count) rows" }
$sword = [DqixEquipmentInventoryRow]$list.Items[0]
if ($sword.ThreeDStatus -ne '3d-compatible' -or $sword.Compatibility -ne 'yes') { throw 'controlled Rusty Sword sample was not promoted' }
$list.SelectedIndex = 0
$status = ([System.Windows.Forms.Label]$browser.Controls.Find('PlayerPreviewStatus', $true)[0]).Text
if ($status -notmatch 'Rusty Sword selected') { throw "Rusty Sword selection failed: $status" }
Write-Output "PASS: Player Preview loaded $($list.Items.Count) promoted Rusty Sword row"
