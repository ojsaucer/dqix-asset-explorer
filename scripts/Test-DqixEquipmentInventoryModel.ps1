[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs') -ReferencedAssemblies @('System.Core')
function Assert([string]$Name,[bool]$Ok){if(!$Ok){throw "FAIL: $Name"}}
$model=[DqixEquipmentInventoryModel]::new()
$model.Add([DqixEquipmentInventoryRow]@{RowId='weapon';DisplayName='Rusty Sword';Slot='weapon';SlotStatus='proven';ThreeDStatus='3d-compatible';Compatibility='yes';ResourcePath='p_w024.nsbmd'})
$model.Add([DqixEquipmentInventoryRow]@{RowId='unknown';DisplayName='Unclassified Item';Slot='unknown';SlotStatus='unknown';ThreeDStatus='unknown';Compatibility='unknown';Detail='not yet correlated'})
$model.Add([DqixEquipmentInventoryRow]@{RowId='accessory';DisplayName='Accessory';Slot='accessory';SlotStatus='candidate';ThreeDStatus='non-3d';Compatibility='not-applicable'})
Assert 'rows preserved' ($model.Rows.Count -eq 3)
$model.SetFilter([DqixEquipmentInventoryFilter]@{SlotStatus='unknown'})
Assert 'unknown rows filter' ($model.VisibleRows.Count -eq 1)
$model.SetFilter([DqixEquipmentInventoryFilter]@{Query='rusty'})
Assert 'query filter' ($model.VisibleRows.Count -eq 1)
$page=$model.Page(0,2)
Assert 'page stable' ($page.Count -eq 1)
$model.SetFilter([DqixEquipmentInventoryFilter]::new())
Assert 'non3d preserved' ((@($model.VisibleRows)|? RowId -eq 'accessory').Count -eq 1)
Write-Host 'Equipment inventory model test passed.'
