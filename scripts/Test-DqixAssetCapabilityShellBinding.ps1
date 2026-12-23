[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Core\DqixAssetCapability.cs'),
    (Join-Path $root 'src\DqixDesktop\Shell\DqixBrowserAdapter.cs'),
    (Join-Path $root 'src\DqixDesktop\Shell\DqixBrowserShellModel.cs')
) -ReferencedAssemblies @('System.Drawing','System.Core','System.Web.Extensions')
$descriptor=[DqixBrowserItemDescriptor]::new()
$descriptor.Identity='asset-1'; $descriptor.Label='Synthetic'; $descriptor.State=[DqixBrowserItemState]::Unavailable
$descriptor.AssetCapability=[DqixAssetCapability]::FromFailure('asset-1','hash','model','MDL','missing-geometry','synthetic','test','candidate')
$entry=[DqixBrowserEntry]::FromDescriptor($descriptor)
if($null -eq $entry.AssetCapability){throw 'capability was not copied into shell entry'}
if($entry.AssetCapability.ReasonCode -ne 'missing-geometry'){throw 'capability reason was not preserved'}
$roundTrip=$entry.ToDescriptor()
if($null -eq $roundTrip.AssetCapability -or $roundTrip.AssetCapability.AssetId -ne 'asset-1'){throw 'capability was not preserved on round trip'}
Write-Host 'Asset capability shell binding test passed.'
