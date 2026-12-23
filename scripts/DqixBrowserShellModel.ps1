<#
.SYNOPSIS
Shared browsing shell model helpers (Wave 3 U1).
#>
$adapter = @('DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) }
$shell = Join-Path $PSScriptRoot '..\src\DqixDesktop\Shell\DqixBrowserShellModel.cs'
$files = @()
if (Test-Path -LiteralPath $adapter) { $files += $adapter }
$files += $shell
if (!('DqixBrowserShellModel' -as [type])) {
    Add-Type -Path $files -ReferencedAssemblies @('System.Core','System.Drawing','System.Web.Extensions')
}
