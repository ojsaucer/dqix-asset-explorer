<# Synthetic regressions for independently reproduced Q1-1 and Q1-2. No ROM. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\Repair-DqixPreparedWorkspace.ps1"
$script:checks = 0
function Check([bool]$Ok, [string]$Message) { if (!$Ok) { throw "FAIL: $Message" }; $script:checks++; Write-Output "PASS: $Message" }
function Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Json([string]$Path, $Value) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllText($Path, ($Value | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
}
function Snapshot([string]$Root) {
    (@(Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName.Substring($Root.Length) + ':' + (Hash $_.FullName) }) -join '|')
}
function Fixture([string]$Root, [string]$Rom) {
    $scope = Join-Path $Root $Rom.Substring(0,16)
    $data = Join-Path $scope 'b-review'
    $checkpoint = Join-Path $data 'cohort\checkpoint\custom.json'
    foreach ($dir in @('sources','TEXTURE_MAPS','TEXTURE_LIBRARY')) { [void][IO.Directory]::CreateDirectory((Join-Path $data $dir)) }
    $bytes = New-Object byte[] 74
    $bytes[0] = 1; $bytes[1] = 1; $bytes[4] = 1
    $rows = @()
    for ($i = 0; $i -lt 268; $i++) {
        $source = Join-Path $data ('sources\map' + $i + '.obg')
        [IO.File]::WriteAllBytes($source, $bytes)
        $rows += [pscustomobject]@{ Source = "map$i"; OriginalId = "id$i"; SourcePath = $source; SourceSHA256 = Hash $source; Width = 8; Height = 8; TileCount = 1 }
    }
    $maps = Join-Path $data 'TEXTURE_MAPS\obg-sources.csv'
    $library = Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv'
    $rows | Export-Csv -LiteralPath $maps -Encoding UTF8 -NoTypeInformation
    Copy-Item -LiteralPath $maps -Destination $library
    Json $checkpoint @{ SchemaVersion = 1; Status = 'validated'; ArtifactValidated = $true; PublicationPerformed = $false
        DataWorkspace = $data; ManifestDirectory = (Join-Path $data 'TEXTURE_LIBRARY'); RomSHA256 = $Rom
        Inputs = @{ 'obg-sources.csv' = Hash $maps }; Manifests = @(@{ Name = 'obg-sources.csv'; SHA256 = Hash $maps }) }
    Json (Join-Path $data 'stage-maps.json') @{ Files = @(@{ Path = 'TEXTURE_MAPS\obg-sources.csv'; SHA256 = Hash $maps; Bytes = (Get-Item $maps).Length }) }
    Json (Join-Path $data 'stage-library.json') @{ Files = @(@{ Path = 'TEXTURE_LIBRARY\obg-sources.csv'; SHA256 = Hash $library; Bytes = (Get-Item $library).Length }) }
    Json (Join-Path $data 'stage-checkpoint.json') @{ Files = @(@{ Path = 'cohort\checkpoint\custom.json'; SHA256 = Hash $checkpoint; Bytes = (Get-Item $checkpoint).Length }) }
    Json (Join-Path $scope 'rom-identity.json') @{ SchemaVersion = 1; Kind = 'dqix-rom-scope'; RomSHA256 = $Rom }
    Json (Join-Path $scope 'prepared-workspace.json') @{ SchemaVersion = 1; Kind = 'dqix-prepared-workspace'; RomSHA256 = $Rom
        DataWorkspace = $data; Checkpoint = $checkpoint; CheckpointSHA256 = Hash $checkpoint }
    return [pscustomobject]@{ Root = $Root; Scope = $scope; Data = $data; Checkpoint = $checkpoint }
}
$run = Join-Path $env:TEMP ('opencode\repair-review-' + [guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($run)
$rom = 'c' * 64
$fixture = Fixture (Join-Path $run 'old') $rom
$moved = Join-Path $run 'moved'
Move-Item -LiteralPath $fixture.Root -Destination $moved
$scope = Join-Path $moved $rom.Substring(0,16)
$data = Join-Path $scope 'b-review'
$checkpoint = Join-Path $data 'cohort\checkpoint\custom.json'
$before = Snapshot $moved
$plan = Repair-DqixPreparedWorkspace -Workspace $moved -RomSHA256 $rom
Check ($plan.MapRewrite.Status -eq 'Rewrite' -and !$plan.Error) 'Custom-path checkpoint with maps has a valid rewrite plan'
Check ($checkpoint -in $plan.MapRewrite.ChangedFiles -and (Join-Path $scope 'prepared-workspace.json') -in $plan.MapRewrite.ChangedFiles) 'Custom checkpoint and actual pointer are in the dependency inventory'
Check ((Snapshot $moved) -ceq $before) 'Custom-path planning is read-only'
foreach ($path in @('TEXTURE_MAPS\obg-sources.csv','TEXTURE_LIBRARY\obg-sources.csv')) { Move-Item -LiteralPath (Join-Path $data $path) -Destination ((Join-Path $data $path) + '.held') }
$missingBefore = Snapshot $moved
$missing = Repair-DqixPreparedWorkspace -Workspace $moved -RomSHA256 $rom -Apply
Check (!$missing.Applied -and $missing.MapRewrite.Status -eq 'Invalid' -and $missing.Error -match 'both map index copies are missing') 'Custom checkpoint refuses both missing map indexes'
Check ((Snapshot $moved) -ceq $missingBefore) 'Missing custom-path map evidence cannot publish a pointer or mutate any file'
foreach ($path in @('TEXTURE_MAPS\obg-sources.csv','TEXTURE_LIBRARY\obg-sources.csv')) { Move-Item -LiteralPath ((Join-Path $data $path) + '.held') -Destination (Join-Path $data $path) }
$applied = Repair-DqixPreparedWorkspace -Workspace $moved -RomSHA256 $rom -Apply
Check ($applied.Applied -and $applied.Status -eq 'Current') "Complete custom-path map relocation applies: $($applied.Error)"
$receipt = Get-Content -LiteralPath (Join-Path $data 'stage-checkpoint.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Check ($receipt.Files[0].Path -eq 'cohort\checkpoint\custom.json' -and $receipt.Files[0].SHA256 -ieq (Hash $checkpoint)) 'Custom-path checkpoint receipt binds the relocated bytes'

# A detached checkpoint can still point at a valid older root. The explicitly
# selected workspace must be checked before diagnostics or checkpoint use.
$old = Fixture (Join-Path $run 'still-present-old') $rom
$selected = Join-Path $run 'pending-new'
$pendingScope = Join-Path $selected $rom.Substring(0,16)
Json (Join-Path $pendingScope 'repair.recovery.json') @{ Pending = 'malformed journals must also block' }
$detached = Join-Path $run 'detached.json'
Copy-Item -LiteralPath $old.Checkpoint -Destination $detached
$guardError = ''
try { Assert-DqixWorkspaceNoPendingRepair $selected } catch { $guardError = $_.Exception.Message }
Check ($guardError -match 'RecoveryRequired') 'Selected workspace guard refuses pending child scope regardless of detached data roots'
$selectedBefore = Snapshot $selected
$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = Join-Path $PSHOME 'powershell.exe'
$start.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'Start-DqixTextureViewer.ps1') + '" -Workspace "' + $selected + '" -CheckpointPath "' + $detached + '" -ValidateOnly'
$start.UseShellExecute = $false; $start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
$process = [Diagnostics.Process]::Start($start)
try {
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    if (!$process.WaitForExit(30000)) { $process.Kill(); throw 'Guard probe timed out.' }
    Check ($process.ExitCode -ne 0 -and $stderr.Result -match 'RecoveryRequired') 'Actual launcher refuses detached stale checkpoint with selected workspace pending'
} finally { $process.Dispose() }
Check (!(Test-Path -LiteralPath (Join-Path $selected 'diagnostics')) -and (Snapshot $selected) -ceq $selectedBefore) 'Pending selected workspace fails before diagnostics or other writes'

# Hidden child scopes must not disappear from the fail-closed pending guard.
$hiddenRoot = Join-Path $run 'hidden-pending'
$hiddenScope = Join-Path $hiddenRoot $rom.Substring(0,16)
Json (Join-Path $hiddenScope 'repair.recovery.json') @{ Pending = 'hidden scope' }
$hiddenItem = Get-Item -LiteralPath $hiddenScope
$hiddenItem.Attributes = $hiddenItem.Attributes -bor [IO.FileAttributes]::Hidden
$hiddenError = ''
try { Assert-DqixWorkspaceNoPendingRepair $hiddenRoot } catch { $hiddenError = $_.Exception.Message }
Check ($hiddenError -match 'RecoveryRequired') 'Hidden pending child scope is refused'

# A portable root (and a parent containing one) is a common launcher selection.
$portable = Join-Path $run 'portable-root'
$portableScope = Join-Path (Join-Path (Join-Path $portable 'DQIX_DATA') $rom.Substring(0,16)) 'b-portable'
Json (Join-Path $portableScope 'repair.recovery.json') @{ Pending = 'portable scope' }
$portableError = ''
try { Assert-DqixWorkspaceNoPendingRepair $portable } catch { $portableError = $_.Exception.Message }
Check ($portableError -match 'RecoveryRequired') 'Portable-root DQIX_DATA pending scope is refused'
$parent = Join-Path $run 'portable-parent'
$nestedPortable = Join-Path $parent 'stick'
$nestedScope = Join-Path (Join-Path (Join-Path $nestedPortable 'DQIX_DATA') $rom.Substring(0,16)) 'b-nested'
Json (Join-Path $nestedScope 'repair.recovery.json') @{ Pending = 'nested portable scope' }
$parentError = ''
try { Assert-DqixWorkspaceNoPendingRepair $parent } catch { $parentError = $_.Exception.Message }
Check ($parentError -match 'RecoveryRequired') 'Parent of a portable root refuses its pending scope'

# A v2 workspace with both map copies missing is invalid, not relocatable.
foreach ($path in @('TEXTURE_MAPS\obg-sources.csv','TEXTURE_LIBRARY\obg-sources.csv')) { Move-Item -LiteralPath (Join-Path $data $path) -Destination ((Join-Path $data $path) + '.held2') }
$v2Missing = Get-DqixPreparedWorkspaceStatus -Workspace $moved -RomSHA256 $rom
Check ($v2Missing.Status -eq 'Invalid' -and $v2Missing.Reason -match 'both map index copies are missing') 'v2 workspace with both map copies missing is Invalid'
foreach ($path in @('TEXTURE_MAPS\obg-sources.csv','TEXTURE_LIBRARY\obg-sources.csv')) { Move-Item -LiteralPath ((Join-Path $data $path) + '.held2') -Destination (Join-Path $data $path) }
Write-Output "PASS: $script:checks repair review correction checks. Evidence retained: $run"
