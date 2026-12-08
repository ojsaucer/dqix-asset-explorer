<# .SYNOPSIS
Opt-in review-packet safety checks against an identified app/checkpoint.
Does not open the viewer, change display settings, or copy game assets.
#>
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$AppDirectory,[Parameter(Mandatory=$true)][string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
$app=Get-DqixLocalPath $AppDirectory;$checkpoint=Get-DqixLocalPath $CheckpointPath
$before=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\rpt-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($run)
$script:checks=0
function Check([bool]$ok,[string]$why){if(!$ok){throw "FAIL: $why"};$script:checks++;Write-Host "PASS: $why"}
function Reject([scriptblock]$action,[string]$why){$rejected=$false;try{& $action|Out-Null}catch{$rejected=$true};Check $rejected $why}
$packet=& "$PSScriptRoot\New-DqixReleaseReviewPacket.ps1" -AppDirectory $app -CheckpointPath $checkpoint -OutputRoot (Join-Path $run 'packet')
$build=Get-Content -LiteralPath (Join-Path $packet.Directory 'review-build.json') -Raw|ConvertFrom-Json
Check ($build.CheckpointSHA256-ceq $before) 'Review pins exact completed checkpoint'
Check ($build.ReleaseManifestSHA256-ceq (Get-FileHash -LiteralPath (Join-Path $app 'release-manifest.json') -Algorithm SHA256).Hash) 'Review pins exact code release manifest'
Check (!$build.GameAssetsCopied -and @(Get-ChildItem -LiteralPath $packet.Directory -Recurse -File).Count-eq 4) 'Packet includes only launcher, metadata and checklist'
$errors=$null;$tokens=$null
$null=[Management.Automation.Language.Parser]::ParseFile((Join-Path $packet.Directory 'Open-Review.ps1'),[ref]$tokens,[ref]$errors)
Check (@($errors).Count-eq 0) 'Generated launcher parses in Windows PowerShell'
$launcher=Get-Content -LiteralPath (Join-Path $packet.Directory 'Open-Review.ps1') -Raw
Check ($launcher-match 'CheckpointSHA256' -and $launcher-match 'ReleaseManifestSHA256' -and $launcher-match 'Review application file changed') 'Launcher checks pins and individual app hashes before opening'
Check ($launcher-match '-SavedSelectionDirectory' -and $launcher-match '-CacheDirectory' -and $launcher-match '-Workspace' -and $launcher-notmatch '-RomPath') 'Launcher uses explicit fresh state and no ROM preparation parameter'
$sentinel=Join-Path $packet.Directory 'keep.txt';[IO.File]::WriteAllText($sentinel,'keep')
Reject {& "$PSScriptRoot\New-DqixReleaseReviewPacket.ps1" -AppDirectory $app -CheckpointPath $checkpoint -OutputRoot $packet.Directory} 'Existing packet refused'
Check ([IO.File]::ReadAllText($sentinel)-ceq 'keep') 'Refusal preserves existing review work'
Reject {& "$PSScriptRoot\New-DqixReleaseReviewPacket.ps1" -AppDirectory $app -CheckpointPath $checkpoint -OutputRoot (Join-Path $app 'must-not-create')} 'Output inside application rejected'
Check (!(Test-Path -LiteralPath (Join-Path $app 'must-not-create'))) 'Rejected application output was never created'
$bad=Get-Content -LiteralPath $checkpoint -Raw|ConvertFrom-Json;$bad.ArtifactValidated=$false
$badPath=Join-Path $run 'invalid-checkpoint.json';$bad|ConvertTo-Json -Depth 15|Set-Content -LiteralPath $badPath -Encoding UTF8
Reject {& "$PSScriptRoot\New-DqixReleaseReviewPacket.ps1" -AppDirectory $app -CheckpointPath $badPath -OutputRoot (Join-Path $run 'invalid')} 'Unvalidated checkpoint refused before packet creation'
$target=Join-Path $run 'junction-target';[void][IO.Directory]::CreateDirectory($target)
$alias=Join-Path $run 'alias';$null=New-Item -ItemType Junction -Path $alias -Target $target
Reject {& "$PSScriptRoot\New-DqixReleaseReviewPacket.ps1" -AppDirectory $app -CheckpointPath $checkpoint -OutputRoot (Join-Path $alias 'packet')} 'Ancestor junction output refused'
Check ((Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash-ceq $before) 'Original checkpoint remains byte-identical'
Write-Host "PASS: $script:checks review-packet checks. Evidence: $run"
