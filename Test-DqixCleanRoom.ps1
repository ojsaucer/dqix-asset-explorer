<# .SYNOPSIS
Mandatory local-ROM integration gate: build an isolated public bundle, prepare
a fresh data workspace, and validate the actual launcher. No optional success path.
#>
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$RomPath, [string]$Workspace, [ValidateRange(1,720)][int]$TimeoutMinutes=120)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixValidationProcess.ps1"
$RomPath = Get-DqixLocalPath $RomPath
if (!$Workspace) { $Workspace = Join-Path $env:LOCALAPPDATA ('DqixViewerValidation\dc-' + [guid]::NewGuid().ToString('N').Substring(0,8)) }
$run = Assert-DqixFreshOutput $Workspace @($PSScriptRoot, [IO.Path]::GetDirectoryName($RomPath))
[void][IO.Directory]::CreateDirectory($run)
$bundle = & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath (Join-Path $run 'app')
$dataRoot = Join-Path $run 'data'
$log = Join-Path $run 'preparation.log'
function Child([string]$Arguments, [string]$LogPath) {
    $result=Invoke-DqixValidationProcess $Arguments $LogPath ($TimeoutMinutes*60000)
    if ($result.ExitCode -ne 0) { throw "Clean-room child failed (exit $($result.ExitCode)); see $LogPath.stderr and $LogPath.stdout" }
}
Child ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$bundle.OutputDirectory+'\Prepare-DqixWorkspace.ps1" -RomPath "'+$RomPath+'" -Workspace "'+$dataRoot+'" -NoGui') $log
$romHash = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
$prepared = Read-DqixPreparedWorkspace (Get-DqixRomScope $dataRoot $romHash) $romHash
if (!$prepared) { throw 'Clean-room preparation did not produce a verified checkpoint receipt.' }
$checkpoint = Get-Content -LiteralPath $prepared.Checkpoint -Raw | ConvertFrom-Json
if ($checkpoint.Status -cne 'validated' -or !$checkpoint.ArtifactValidated -or $checkpoint.CanonicalAssets -lt 1 -or $checkpoint.Occurrences -lt 1) { throw 'Clean-room catalog is empty or unvalidated.' }
if(!$checkpoint.PSObject.Properties['ResourcePackages']){throw 'Clean-room checkpoint omitted ROM-generated fonts/symbols.'}
. "$PSScriptRoot\DqixResourcePackages.ps1"
Confirm-DqixResourcePackages $prepared.DataWorkspace $romHash $checkpoint.ResourcePackages
Child ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$bundle.OutputDirectory+'\Start-DqixTextureViewer.ps1" -CheckpointPath "'+$prepared.Checkpoint+'" -RomPath "'+$RomPath+'" -ValidateOnly') (Join-Path $run 'launcher.log')
foreach ($private in @('UNPACKED','FONT_MASK_LIBRARY','SYMBOL_LIBRARY','VIEWER_USER_DATA','TEXTURE_EXPORT')) {
    if (Test-Path -LiteralPath (Join-Path $bundle.OutputDirectory $private)) { throw "Application bundle contaminated by private output: $private" }
}
[pscustomobject]@{Status='passed';Run=$run;CanonicalAssets=$checkpoint.CanonicalAssets;Occurrences=$checkpoint.Occurrences;LauncherValidated=$true;ResourcePackagesValidated=$true;GameAssetsPublished=$false}
