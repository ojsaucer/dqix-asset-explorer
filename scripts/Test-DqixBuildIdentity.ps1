[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# A build must not carry a stage folder that nothing accounts for. This suite proves the refusal on real
# folders: one folder with no receipt, one receipt from a different stage key, and a build whose every
# folder is accounted for.
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixPreparationStages.ps1"
$checks = 0
function Assert([bool]$Ok, [string]$Message) { if (!$Ok) { throw $Message }; $script:checks++ }
$registry = Get-DqixPreparationRegistry
$root = Join-Path $env:TEMP ('dqix-build-identity-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)

$unrecorded = Join-Path $root 'unrecorded'
[void][IO.Directory]::CreateDirectory((Join-Path $unrecorded 'UNPACKED'))
$message = ''
try { Assert-DqixBuildStageFolders -Build $unrecorded -Registry $registry } catch { $message = $_.Exception.Message }
Assert ($message -match 'UNPACKED has no receipt stage-extraction\.json') "An unrecorded stage folder was not refused by name: $message"

$correct = Join-Path $root 'accounted'
[void][IO.Directory]::CreateDirectory((Join-Path $correct 'UNPACKED'))
$receipt = @{ SchemaVersion = 1; Stage = 'extraction'; StageKey = 'abc123'; Directory = 'UNPACKED'; Files = @() }
$receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $correct 'stage-extraction.json') -Encoding UTF8
$message = ''
try { Assert-DqixBuildStageFolders -Build $correct -Registry $registry -StageKeys @{ extraction = 'abc123' } } catch { $message = $_.Exception.Message }
Assert ($message -eq '') "An accounted folder was refused: $message"

$message = ''
try { Assert-DqixBuildStageFolders -Build $correct -Registry $registry -StageKeys @{ extraction = 'def456' } } catch { $message = $_.Exception.Message }
Assert ($message -match 'UNPACKED was written by a different stage key') "A receipt from another stage key was not refused: $message"

Assert ($registry.Contains('extraction')) 'The stage registry does not name the extraction stage.'
Write-Host "PASS: $($checks) build identity checks; an unrecorded folder and a foreign stage key are both refused by name, and an accounted folder is accepted"
