<#
.SYNOPSIS
Shared browsing shell model helpers (Wave 3 U1).
#>
$adapter = @('DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$shell = Join-Path $PSScriptRoot 'DqixBrowserShellModel.cs'
$files = @()
if (Test-Path -LiteralPath $adapter) { $files += $adapter }
$files += $shell
if (!('DqixBrowserShellModel' -as [type])) {
    Add-Type -Path $files -ReferencedAssemblies @('System.Core','System.Drawing','System.Web.Extensions')
}
