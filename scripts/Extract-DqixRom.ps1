<#
.SYNOPSIS
Extracts an NDS ROM into a managed, ROM-hash-scoped workspace using DqixRomImport.
.PARAMETER RomPath
Path to a supported DQIX ROM (.nds).
.PARAMETER Workspace
Optional managed workspace root. Defaults to %LOCALAPPDATA%\DqixViewer\<romhash>.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$RomPath,
    [string]$Workspace,
    [string]$DataWorkspace,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$refs = @('System.Drawing','System.Core')
$helpers = @('DqixRomImport.cs')
if (!('DqixRomImport' -as [type])) { Add-Type -Path @($helpers | ForEach-Object { $n=$_; $dqixHit=@(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $n -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root $n } }) -ReferencedAssemblies $refs }
$identity = [DqixRomImport]::Read($RomPath)
if (-not $identity.Supported) { throw $identity.Reason }
$ws = if ($DataWorkspace) { [IO.Path]::GetFullPath($DataWorkspace) } else { [DqixRomImport]::ResolveWorkspace($identity, $Workspace) }
Write-Host "ROM: $($identity.Title) ($($identity.GameCode)) SHA256=$($identity.SHA256)"
Write-Host "Workspace: $ws"
$count = [DqixRomImport]::ExtractRom($identity, $RomPath, $ws, $CancellationToken, [Action[string]]{ param($m) Write-Host $m })
Write-Host "Extracted $count files to $ws\UNPACKED"
[pscustomobject]@{ RomSHA256=$identity.SHA256; DataWorkspace=$ws; InputDirectory=(Join-Path $ws 'UNPACKED\data'); Files=$count }
