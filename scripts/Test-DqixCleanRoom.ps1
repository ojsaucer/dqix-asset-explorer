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
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'ci\Invoke-DqixExclusive.ps1')
# The ROM-free gate runs this check in a child process while it holds the shared gate lease.
# That child must not refuse itself: -AcceptEnclosingGateLease accepts only the lease held by an
# ancestor gate process on this machine. Any other holder is refused as before.
$gateLease = Enter-DqixExclusive -Name 'gate' -Operation 'local-ROM clean-room gate' -AcceptEnclosingGateLease
try {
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
# The clean-room holds the one shared operation lock (gate) for the whole run. The child
# preparation is part of that same holder, so it must not take the lock a second time.
Child ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$bundle.OutputDirectory+'\Prepare-DqixWorkspace.ps1" -RomPath "'+$RomPath+'" -Workspace "'+$dataRoot+'" -NoGui -SkipExclusiveLock') $log
$romHash = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
$prepared = Read-DqixPreparedWorkspace (Get-DqixRomScope $dataRoot $romHash) $romHash
if (!$prepared) { throw 'Clean-room preparation did not produce a verified checkpoint receipt.' }
$checkpoint = Get-Content -LiteralPath $prepared.Checkpoint -Raw | ConvertFrom-Json
if ($checkpoint.Status -cne 'validated' -or !$checkpoint.ArtifactValidated -or $checkpoint.CanonicalAssets -lt 1 -or $checkpoint.Occurrences -lt 1) { throw 'Clean-room catalog is empty or unvalidated.' }
# The retail USA YDQE ROM has a fixed expected library: 16,026 canonical assets and 21,042
# occurrences. The Nitro candidate half is produced only when the pinned apicula tool runs during
# automatic preparation; without it the counts fall to 9,505 / 11,821. A lower count is a failed
# clean-room preparation, not an accepted workspace.
$expectedAssets = 16026
$expectedOccurrences = 21042
if ($checkpoint.CanonicalAssets -ne $expectedAssets -or $checkpoint.Occurrences -ne $expectedOccurrences) {
    throw ("Clean-room checkpoint counts are {0} assets and {1} occurrences; the expected retail-ROM counts are {2} assets and {3} occurrences. A fresh preparation must reach both counts before it can pass." -f $checkpoint.CanonicalAssets, $checkpoint.Occurrences, $expectedAssets, $expectedOccurrences)
}
$contextReview = Join-Path $prepared.DataWorkspace 'TEXTURE_CONTEXT\review.csv'
if (!(Test-Path -LiteralPath $contextReview -PathType Leaf)) { throw 'Clean-room preparation wrote no TEXTURE_CONTEXT\review.csv.' }
$toolFailures = @(Select-String -LiteralPath $contextReview -SimpleMatch -Pattern 'The Nitro metadata tool could not be started' -ErrorAction SilentlyContinue)
if ($toolFailures.Count -gt 0) { throw ("Clean-room preparation could not start the Nitro metadata tool (apicula) in {0} review row(s); the fresh workspace is incomplete." -f $toolFailures.Count) }
if(!$checkpoint.PSObject.Properties['ResourcePackages']){throw 'Clean-room checkpoint omitted ROM-generated fonts/symbols.'}
. "$PSScriptRoot\DqixResourcePackages.ps1"
Confirm-DqixResourcePackages $prepared.DataWorkspace $romHash $checkpoint.ResourcePackages
Child ('-NoProfile -STA -ExecutionPolicy Bypass -File "'+$bundle.OutputDirectory+'\Start-DqixTextureViewer.ps1" -CheckpointPath "'+$prepared.Checkpoint+'" -RomPath "'+$RomPath+'" -ValidateOnly') (Join-Path $run 'launcher.log')
foreach ($private in @('UNPACKED','FONT_MASK_LIBRARY','SYMBOL_LIBRARY','VIEWER_USER_DATA','TEXTURE_EXPORT')) {
    if (Test-Path -LiteralPath (Join-Path $bundle.OutputDirectory $private)) { throw "Application bundle contaminated by private output: $private" }
}
[pscustomobject]@{Status='passed';Run=$run;CanonicalAssets=$checkpoint.CanonicalAssets;Occurrences=$checkpoint.Occurrences;LauncherValidated=$true;ResourcePackagesValidated=$true;GameAssetsPublished=$false}
} finally {
    Exit-DqixExclusive -Lease $gateLease
}
