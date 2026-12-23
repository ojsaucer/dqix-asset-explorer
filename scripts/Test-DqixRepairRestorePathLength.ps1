<# Synthetic regression: rollback sibling names must fit when ordinary writes fit. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Repair-DqixPreparedWorkspace.ps1"
$run = Join-Path $env:LOCALAPPDATA ('Temp\opencode\restore-boundary-' + [guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($run)
$name = 'viewer-checkpoint.json'
$paddingLength = 216 - $run.Length - $name.Length - 2
if ($paddingLength -lt 1 -or $paddingLength -gt 255) { throw 'Fixture root cannot represent the tested path boundary.' }
$directory = Join-Path $run ('x' * $paddingLength)
[void][IO.Directory]::CreateDirectory($directory)
$target = Join-Path $directory $name
$backup = Join-Path $run 'original.json'
$original = [Text.Encoding]::UTF8.GetBytes('{"original":"retained metadata"}')
[IO.File]::WriteAllBytes($backup, $original)
[IO.File]::WriteAllText($target, '{"replacement":"metadata"}')
$oldTemporaryLength = ($target + '.' + ('a' * 32) + '.restore.tmp').Length
$writeTemporaryLength = ($target + '.' + ('a' * 32) + '.tmp').Length
if ($target.Length -ne 216 -or $writeTemporaryLength -ne 253 -or $oldTemporaryLength -ne 261) { throw 'Fixture did not exercise the intended length asymmetry.' }
Restore-DqixRepairBackup -Backup $backup -Target $target
if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -cne (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash) { throw 'Boundary rollback did not restore byte-exact original metadata.' }
if (@(Get-ChildItem -LiteralPath $directory -Force -File).Count -ne 1) { throw 'Boundary rollback left temporary output behind.' }
if (![IO.File]::Exists($backup)) { throw 'Boundary rollback lost the retained original.' }
Write-Output "PASS: restore boundary 216/253/261; byte-exact original, retained backup, no temporary residue. Evidence: $run"
