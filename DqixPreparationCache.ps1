<#
.SYNOPSIS
Preparation cache helpers (Wave 4 F1).
#>
if (!('DqixPreparationCache' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'DqixPreparationCache.cs') -ReferencedAssemblies @('System.Core')
}

function New-DqixPreparationCache {
    [CmdletBinding()]
    param([string]$Root)
    if ($Root) { return New-Object DqixPreparationCache -ArgumentList $Root }
    return New-Object DqixPreparationCache
}

function Test-DqixPreparationReceipt {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Receipt,
        [string]$SourceHash,
        [string]$DependencyVersion,
        [string]$ToolVersion
    )
    $cache = New-Object DqixPreparationCache
    return $cache.IsValidReceipt($Receipt, $SourceHash, $DependencyVersion, $ToolVersion)
}