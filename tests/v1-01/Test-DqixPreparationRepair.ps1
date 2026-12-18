# V1.0 task 01 proof: checkpoint discovery refuses an unfinished or corrupted build, and a moved
# build repairs only with its own prepared data. Real runs of the product's -Repair path.
param(
    [string]$App = $env:DQIX_V1_APP,
    [string]$SourceRoot = $env:DQIX_V1_SOURCE,
    [string]$PreparedBuild = $env:DQIX_PREPARED_BUILD
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $App) { $App = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll' }
if (-not $SourceRoot) { $SourceRoot = $repo }
if (-not (Test-Path -LiteralPath $App -PathType Leaf)) { throw "The application is not built: $App. Build it, or set DQIX_V1_APP." }
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET } elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' } else { 'dotnet' }
$app = $App
$source = $SourceRoot
$prepared = $PreparedBuild
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Write-Utf8([string]$Path, [string]$Text) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Repair([string]$Root) {
    $out = & $dotnet $app -Repair -Workspace $Root 2>&1
    return [pscustomobject]@{ Exit = $LASTEXITCODE; Text = ($out -join "`n") }
}
function New-Fixture([string]$Root, [string]$Rom) {
    $scope = Join-Path $Root $Rom.Substring(0, 16)
    $build = Join-Path $scope 'b-testbuild'
    $manifests = Join-Path $build 'TEXTURE_LIBRARY'
    Write-Utf8 (Join-Path $scope 'rom-identity.json') ([ordered]@{ SchemaVersion = 1; Kind = 'dqix-rom-scope'; RomSHA256 = $Rom } | ConvertTo-Json)
    Write-Utf8 (Join-Path $manifests 'assets.csv') "AssetId,Path`r`nsynthetic,synthetic.png`r`n"
    Write-Utf8 (Join-Path $manifests 'occurrences.csv') "AssetId,CanonicalPath`r`n"
    $assets = (Get-FileHash -LiteralPath (Join-Path $manifests 'assets.csv') -Algorithm SHA256).Hash
    $occ = (Get-FileHash -LiteralPath (Join-Path $manifests 'occurrences.csv') -Algorithm SHA256).Hash
    $checkpoint = Join-Path $build 'checkpoint\viewer-checkpoint.json'
    Write-Utf8 $checkpoint ([ordered]@{
        SchemaVersion = 1; Status = 'validated'; DataWorkspace = $build; ManifestDirectory = $manifests
        RomSHA256 = $Rom; CanonicalAssets = 1; Occurrences = 0
        Manifests = @([ordered]@{ Name = 'assets.csv'; SHA256 = $assets }, [ordered]@{ Name = 'occurrences.csv'; SHA256 = $occ })
    } | ConvertTo-Json -Depth 8)
    $key = 'c' * 64
    Write-Utf8 (Join-Path $build 'preparation-identity.json') ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-preparation-identity'; RomSHA256 = $Rom; Build = 'b-testbuild'
        Stages = @([ordered]@{ Stage = 'checkpoint'; Directory = 'checkpoint'; StageKey = $key })
    } | ConvertTo-Json -Depth 8)
    Write-Utf8 (Join-Path $build 'stage-checkpoint.json') ([ordered]@{
        SchemaVersion = 1; Stage = 'checkpoint'; Directory = 'checkpoint'; RomSHA256 = $Rom; StageKey = $key
        Files = @([ordered]@{ Path = '\checkpoint\viewer-checkpoint.json'; SHA256 = $assets; Bytes = 0 })
    } | ConvertTo-Json -Depth 8)
    return [pscustomobject]@{ Root = $Root; Scope = $scope; Build = $build; Manifests = $manifests; Checkpoint = $checkpoint }
}

$run = Join-Path $env:TEMP ('v1-01\rp-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)
$rom = 'a' * 64
$fixture = New-Fixture $run $rom

Write-Host '--- step 1: a finished build is reported as current and left alone'
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'a finished build repairs as current' ($result.Text -match 'Repair state: current')
Assert 'a finished build needs no action' ($result.Text -match 'Repair action: none')
$before = (Get-FileHash -LiteralPath $fixture.Checkpoint -Algorithm SHA256).Hash
Assert 'nothing was written' ((Get-FileHash -LiteralPath $fixture.Checkpoint -Algorithm SHA256).Hash -eq $before)

Write-Host '--- step 2: a build that did not finish is refused, not opened'
Write-Utf8 (Join-Path $fixture.Build 'INCOMPLETE.txt') 'Preparation is incomplete.'
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'an unfinished build is not accepted' ($result.Text -notmatch 'Repair state: current')
Assert 'the refusal names the incomplete marker' ($result.Text -match 'INCOMPLETE\.txt')
Remove-Item -LiteralPath (Join-Path $fixture.Build 'INCOMPLETE.txt')

Write-Host '--- step 3: a stage record for different code is refused'
$receipt = Get-Content -LiteralPath (Join-Path $fixture.Build 'stage-checkpoint.json') -Raw | ConvertFrom-Json
$receipt.StageKey = ('d' * 64)
Write-Utf8 (Join-Path $fixture.Build 'stage-checkpoint.json') ($receipt | ConvertTo-Json -Depth 8)
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'a stage record for other code is not accepted' ($result.Text -notmatch 'Repair state: current')
Assert 'the refusal names the stage key' ($result.Text -match 'stage key')
Assert 'a stale stage record is refused as stale' ($result.Text -match 'Repair state: stale' -and $result.Text -match 'Repair action: refused')
$receipt.StageKey = ('c' * 64)
Write-Utf8 (Join-Path $fixture.Build 'stage-checkpoint.json') ($receipt | ConvertTo-Json -Depth 8)

Write-Host '--- step 3b: a missing stage record makes the build unfinished and is refused'
$receiptPath = Join-Path $fixture.Build 'stage-checkpoint.json'
$receiptSaved = Join-Path $run 'stage-checkpoint.saved'
Move-Item -LiteralPath $receiptPath -Destination $receiptSaved
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'a missing stage record is not accepted' ($result.Text -notmatch 'Repair state: current' -and $result.Text -match 'Repair action: refused')
Assert 'the refusal names the stage with no record' ($result.Text -match 'Stage checkpoint has no record|missing stage record')
Move-Item -LiteralPath $receiptSaved -Destination $receiptPath

Write-Host '--- step 4a: a build whose own manifests are gone must not read another build"s'
$other = Join-Path $fixture.Scope 'b-otherbuild'
Write-Utf8 (Join-Path $other 'TEXTURE_LIBRARY\assets.csv') "AssetId,Path`r`nother,other.png`r`n"
Write-Utf8 (Join-Path $other 'TEXTURE_LIBRARY\occurrences.csv') "AssetId,CanonicalPath`r`n"
$otherAssets = (Get-FileHash -LiteralPath (Join-Path $other 'TEXTURE_LIBRARY\assets.csv') -Algorithm SHA256).Hash
$checkpoint = Get-Content -LiteralPath $fixture.Checkpoint -Raw | ConvertFrom-Json
$checkpoint.ManifestDirectory = (Join-Path $other 'TEXTURE_LIBRARY')
Write-Utf8 $fixture.Checkpoint ($checkpoint | ConvertTo-Json -Depth 8)
Rename-Item -LiteralPath $fixture.Manifests -NewName 'TEXTURE_LIBRARY.moved-away'
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'a build whose own manifests are gone is not accepted' ($result.Text -notmatch 'Repair state: current')
Assert 'the refusal says the recorded folder is not here and not beside the build' ($result.Text -match 'is not there, and it is not beside the build either|not part of this build')
Assert 'the other build"s manifests were not used' ((Get-FileHash -LiteralPath (Join-Path $other 'TEXTURE_LIBRARY\assets.csv') -Algorithm SHA256).Hash -eq $otherAssets)
Rename-Item -LiteralPath (Join-Path $fixture.Build 'TEXTURE_LIBRARY.moved-away') -NewName 'TEXTURE_LIBRARY'

Write-Host '--- step 4b: a recorded path outside the build resolves to the build"s own folder'
$ownAssets = (Get-FileHash -LiteralPath (Join-Path $fixture.Manifests 'assets.csv') -Algorithm SHA256).Hash
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'the build is repaired onto its own manifests' ($result.Text -match 'Repair action: rewritten')
$repaired = Get-Content -LiteralPath $fixture.Checkpoint -Raw | ConvertFrom-Json
Assert 'the repaired checkpoint names the build"s own folder' ($repaired.ManifestDirectory -eq $fixture.Manifests)
Assert 'the build"s own manifests were not changed' ((Get-FileHash -LiteralPath (Join-Path $fixture.Manifests 'assets.csv') -Algorithm SHA256).Hash -eq $ownAssets)
Assert 'the other build"s manifests were not changed either' ((Get-FileHash -LiteralPath (Join-Path $other 'TEXTURE_LIBRARY\assets.csv') -Algorithm SHA256).Hash -eq $otherAssets)

Write-Host '--- step 5: a missing manifest is refused'
$saved = Join-Path $run 'occurrences.saved'
Move-Item -LiteralPath (Join-Path $fixture.Manifests 'occurrences.csv') -Destination $saved
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'a missing manifest is refused' ($result.Text -match 'Repair action: refused')
Assert 'the refusal names the missing manifest' ($result.Text -match 'missing manifest')
Move-Item -LiteralPath $saved -Destination (Join-Path $fixture.Manifests 'occurrences.csv')

Write-Host '--- step 6: a corrupted checkpoint is refused'
Copy-Item -LiteralPath $fixture.Checkpoint -Destination (Join-Path $run 'checkpoint.saved')
Write-Utf8 $fixture.Checkpoint '{ this is not json'
$result = Repair $fixture.Root
Write-Host $result.Text
Assert 'a corrupted checkpoint is refused' ($result.Text -match 'Repair action: refused')
Copy-Item -LiteralPath (Join-Path $run 'checkpoint.saved') -Destination $fixture.Checkpoint

Write-Host '--- step 7: a moved build repairs with its own data'
$movedRoot = Join-Path $run 'moved root with spaces'
[void][IO.Directory]::CreateDirectory($movedRoot)
Move-Item -LiteralPath $fixture.Scope -Destination $movedRoot
$scope = Join-Path $movedRoot $rom.Substring(0, 16)
$build = Join-Path $scope 'b-testbuild'
$checkpoint = Join-Path $build 'checkpoint\viewer-checkpoint.json'
$result = Repair $movedRoot
Write-Host $result.Text
Assert 'a moved build is repaired' ($result.Text -match 'Repair action: rewritten')
Assert 'the repair receipt is written' ($result.Text -match 'repair\.receipt\.json')
Assert 'the checkpoint now names this build' ((Get-Content -LiteralPath $checkpoint -Raw | ConvertFrom-Json).DataWorkspace -eq $build)
$result = Repair $movedRoot
Assert 'a second repair reports the build as current' ($result.Text -match 'Repair state: current')
Assert 'the repaired build is still the one under this root' ((Get-Content -LiteralPath $checkpoint -Raw | ConvertFrom-Json).ManifestDirectory -eq (Join-Path $build 'TEXTURE_LIBRARY'))

Write-Host '--- step 8: a pointer that reaches its checkpoint through a junction is not followed'
$outside = Join-Path $run 'outside'
[void][IO.Directory]::CreateDirectory($outside)
Copy-Item -LiteralPath $checkpoint -Destination (Join-Path $outside 'viewer-checkpoint.json')
$link = Join-Path $movedRoot 'link'
$null = New-Item -ItemType Junction -Path $link -Target $outside
$pointerPath = Join-Path $movedRoot 'prepared-workspace.json'
$hash = (Get-FileHash -LiteralPath (Join-Path $outside 'viewer-checkpoint.json') -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Utf8 $pointerPath ('{"SchemaVersion":1,"Kind":"dqix-prepared-workspace","Checkpoint":"link\\viewer-checkpoint.json","CheckpointSHA256":"' + $hash + '"}')
$hidden = Join-Path $build 'checkpoint.hidden'
Move-Item -LiteralPath (Join-Path $build 'checkpoint') -Destination $hidden
$result = Repair $movedRoot
Write-Host $result.Text
Assert 'a pointer through a junction is refused' ($result.Text -match 'outside its own ROM scope')
Move-Item -LiteralPath $hidden -Destination (Join-Path $build 'checkpoint')
Remove-Item -LiteralPath $pointerPath
[IO.Directory]::Delete($link)

Write-Host '--- step 9: a checkpoint reached through a junction is not read'
$checkpointFolder = Join-Path $build 'checkpoint'
$realFolder = Join-Path $build 'checkpoint.real'
Move-Item -LiteralPath $checkpointFolder -Destination $realFolder
$null = New-Item -ItemType Junction -Path $checkpointFolder -Target $realFolder
$result = Repair $movedRoot
Write-Host $result.Text
Assert 'a junctioned checkpoint is refused' ($result.Text -match 'is refused: Reparse-point path rejected')
[IO.Directory]::Delete($checkpointFolder)
Move-Item -LiteralPath $realFolder -Destination $checkpointFolder
$result = Repair $movedRoot
Assert 'the build is valid again after the link is removed' ($result.Text -match 'Repair state: current')

Write-Host "PASS: $($script:checks) relocation and repair checks. Evidence: $run"
