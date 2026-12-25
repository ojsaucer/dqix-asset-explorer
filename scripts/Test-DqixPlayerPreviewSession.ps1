[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Add-Type -Path @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixPlayerPreviewSession.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixPlayerPreview.cs')) -ReferencedAssemblies @('System.Core')
function Assert([string]$Name,[bool]$Ok){if(!$Ok){throw "FAIL: $Name"}}
$s=[DqixPlayerPreviewSession]::new()
$s.Camera.Orbit(30,100); $s.Camera.Zoom(-5)
Assert 'camera pitch clamped' ($s.Camera.Pitch -eq 1.4)
Assert 'camera distance clamped' ($s.Camera.Distance -eq 0.1)
$unknown=[DqixEquipmentInventoryRow]@{RowId='u';Slot='weapon';Compatibility='unknown';ThreeDStatus='unknown'}
Assert 'unknown rejected' (!$s.Select($unknown))
$proven=[DqixEquipmentInventoryRow]@{RowId='w';Slot='weapon';Compatibility='yes';ThreeDStatus='3d-compatible'}
Assert 'proven selected' ($s.Select($proven))
$config=$s.CreateConfiguration('')
Assert 'configuration contains selection' ($config.Parts.Count -eq 1 -and $config.Parts[0].PartId -eq 'w')
$scene=$s.ComposeDiagnosticScene('',[Func[string,string,bool]]{param($a,$b) $true})
Assert 'diagnostic scene accepts selection' ($scene.AcceptedParts.Count -eq 1)
$png=$s.CreateCapture('png',256,192,10)
Assert 'png single frame' ($png.FrameCount -eq 1)
$gifRejected=$false;try{$s.CreateCapture('gif',256,192,10)}catch{$gifRejected=$true}
Assert 'gif blocked without animation' $gifRejected
Assert 'animation selected' ($s.SetAnimation('stand',$true))
$gif=$s.CreateCapture('gif',256,192,10)
Assert 'gif request' ($gif.FrameCount -eq 10 -and $gif.AnimationName -eq 'stand')
Write-Host 'Player preview session test passed.'
