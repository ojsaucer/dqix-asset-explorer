<#
.SYNOPSIS
Portable project helpers (Wave 2 P1).
#>
if (!('DqixPortableProject' -as [type])) {
    Add-Type -Path @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Core\DqixDurableJson.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Core\DqixPortableProject.cs')) -ReferencedAssemblies @('System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml')
}
$projectVersion=[DqixPortableProject].GetField('ImplementationVersion')
$durableType='DqixDurableJson' -as [type]
$durableVersion=if ($durableType) { $durableType.GetField('ImplementationVersion') } else { $null }
if (!$projectVersion -or $projectVersion.GetRawConstantValue() -cne 'dqix-project-storage-3' -or !$durableVersion -or $durableVersion.GetRawConstantValue() -cne 'dqix-durable-json-1') {
    throw 'Stale storage helpers are loaded. Start a fresh PowerShell process before project operations.'
}
if (!(Get-Variable -Name DqixProjectLeases -Scope Script -ErrorAction SilentlyContinue)) {
    $script:DqixProjectLeases=@{}
}

function New-DqixPortableRoot {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)
    return [DqixPortableProject]::CreatePortableRoot($Path)
}

function New-DqixProject {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Root,
        [string]$DisplayName = 'Project'
    )
    return [DqixPortableProject]::CreateProject($Root, $DisplayName)
}

function Test-DqixPortablePath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$RelativePath
    )
    try {
        [DqixPortableProject]::ResolveRelative($Root, $RelativePath) | Out-Null
        return $true
    } catch { return $false }
}

function Resolve-DqixPortablePath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$RelativePath
    )
    return [DqixPortableProject]::ResolveRelative($Root, $RelativePath)
}

function Invoke-DqixProjectBackup {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDir,
        [Parameter(Mandatory)][string]$BackupRoot
    )
    return [DqixPortableProject]::BackupProject($ProjectDir, $BackupRoot)
}

function Restore-DqixProjectBackup {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$BackupDir,
        [Parameter(Mandatory)][string]$TargetDir
    )
    [DqixPortableProject]::RestoreProject($BackupDir, $TargetDir)
}

function New-DqixProjectLock {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDir,
        [switch]$RecoverStale
    )
    $key=[DqixDurableJson]::SafePath($ProjectDir).TrimEnd('\')
    if ($script:DqixProjectLeases.ContainsKey($key)) { throw 'This process already holds the project lease.' }
    $lease=[DqixPortableProject]::AcquireLock($key,[bool]$RecoverStale)
    $script:DqixProjectLeases[$key]=$lease
    return $lease.LockPath
}

function Remove-DqixProjectLock {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ProjectDir)
    $key=[DqixDurableJson]::SafePath($ProjectDir).TrimEnd('\')
    if (!$script:DqixProjectLeases.ContainsKey($key)) { throw 'This scope does not own the project lease; lock retained.' }
    $lease=$script:DqixProjectLeases[$key]
    $lease.Release($lease.Token)
    $script:DqixProjectLeases.Remove($key)
}

function Open-DqixProject {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ProjectDir)
    return [DqixPortableProject]::OpenProject($ProjectDir)
}
function Save-DqixProject {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ProjectDir,[Parameter(Mandatory)][string]$Json)
    $key=[DqixDurableJson]::SafePath($ProjectDir).TrimEnd('\')
    if ($script:DqixProjectLeases.ContainsKey($key)) {
        return [DqixPortableProject]::SaveProject($script:DqixProjectLeases[$key],$Json,$null,$false)
    }
    return [DqixPortableProject]::SaveProject($key,$Json)
}

function Get-DqixProjectSourceStatus {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ProjectDir)
    return [DqixPortableProject]::GetProjectSourceStatus($ProjectDir)
}

function Set-DqixProjectRomSource {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDir,
        [Parameter(Mandatory)][ValidateSet('external-link','owned-copy')][string]$Kind,
        [Parameter(Mandatory)][string]$RelativePath,
        [Parameter(Mandatory)][string]$FullHash,
        [Parameter(Mandatory)][long]$SizeBytes
    )
    $key=[DqixDurableJson]::SafePath($ProjectDir).TrimEnd('\')
    if ($script:DqixProjectLeases.ContainsKey($key)) {
        [DqixPortableProject]::SetProjectRomSource($script:DqixProjectLeases[$key],$Kind,$RelativePath,$FullHash,$SizeBytes)
        return
    }
    $lease=[DqixPortableProject]::AcquireLock($key)
    try { [DqixPortableProject]::SetProjectRomSource($lease,$Kind,$RelativePath,$FullHash,$SizeBytes) }
    finally { $lease.Dispose() }
}

function Clear-DqixProjectRomSource {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$ProjectDir)
    $key=[DqixDurableJson]::SafePath($ProjectDir).TrimEnd('\')
    if ($script:DqixProjectLeases.ContainsKey($key)) {
        [DqixPortableProject]::ClearProjectRomSource($script:DqixProjectLeases[$key])
        return
    }
    $lease=[DqixPortableProject]::AcquireLock($key)
    try { [DqixPortableProject]::ClearProjectRomSource($lease) }
    finally { $lease.Dispose() }
}

function Connect-DqixProjectRomSource {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ProjectDir,
        [Parameter(Mandatory)][string]$ExplicitPath
    )
    $key=[DqixDurableJson]::SafePath($ProjectDir).TrimEnd('\')
    if ($script:DqixProjectLeases.ContainsKey($key)) {
        return [DqixPortableProject]::ReconnectProjectRomSource($script:DqixProjectLeases[$key],$ExplicitPath)
    }
    return [DqixPortableProject]::ReconnectProjectRomSource($key,$ExplicitPath)
}
