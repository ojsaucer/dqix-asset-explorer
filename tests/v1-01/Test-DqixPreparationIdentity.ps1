# V1.0 task 01 proof: a GUI-only change moves no stage key, and a missing dependency fails closed.
param(
    [string]$SourceRoot = $env:DQIX_V1_SOURCE,
    [string]$App = $env:DQIX_V1_APP
)
$ErrorActionPreference = 'Stop'
$repo = if ($SourceRoot) { $SourceRoot } else { Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
if (-not $App) { $App = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll' }
if (-not (Test-Path -LiteralPath $App -PathType Leaf)) { throw "The application is not built: $App. Build it, or set DQIX_V1_APP." }
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET } elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' } else { 'dotnet' }
$app = $App
$guiFile = 'src\DqixDesktop\Shell\DqixAllFilesBrowser.cs'
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Keys([string]$Text) {
    $map = @{}
    foreach ($line in $Text -split "`r?`n") {
        if ($line -match '^\s+([A-Za-z0-9]+) = ([a-f0-9]{64})$') { $map[$Matches[1]] = $Matches[2] }
    }
    return $map
}
function Field([string]$Text, [string]$Name) {
    if ($Text -match ('(?m)^' + [regex]::Escape($Name) + ' = ([a-f0-9]{64})$')) { return $Matches[1] }
    return $null
}
function IdentitySource {
    $out = & $dotnet $app -Identity -SourceRoot $repo -RomSHA256 $rom 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("the source-tree identity run failed: " + ($out -join "`n")) }
    return ($out -join "`n")
}
function IdentityManifest {
    $out = & $dotnet $app -Identity -RomSHA256 $rom 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("the shipped-manifest identity run failed: " + ($out -join "`n")) }
    return ($out -join "`n")
}
function Build {
    $out = & $dotnet 'build' '-c' 'Release' '-t:Rebuild' 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("the build failed: " + ($out -join "`n | ")) }
}
function SameKeys($Left, $Right) {
    if ($Left.Count -ne $Right.Count) { return $false }
    foreach ($key in $Left.Keys) { if (-not $Right.ContainsKey($key) -or $Right[$key] -ne $Left[$key]) { return $false } }
    return $true
}

$rom = 'a' * 64
$stages = @('extraction', 'fonts', 'symbols', 'textures', '2d', 'maps', 'recovery', 'candidates', 'context', 'metadata', 'library', 'checkpoint', 'inventory')

Write-Host '--- step 0: the build writes a complete manifest from the sources'
$manifestOut = Join-Path $env:TEMP ('v1-01\man-ok-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($manifestOut)
$writeOut = & $dotnet $app -WritePreparationManifest $manifestOut -SourceRoot $repo 2>&1
$writeExit = $LASTEXITCODE
Assert 'the manifest write exits 0' ($writeExit -eq 0)
$manifestFile = Join-Path $manifestOut 'dqix-preparation-manifest.json'
Assert 'the manifest file is written' (Test-Path -LiteralPath $manifestFile -PathType Leaf)
$manifestText = Get-Content -LiteralPath $manifestFile -Raw
$built = $manifestText | ConvertFrom-Json
Assert 'the manifest names every stage' (@($built.Stages).Count -eq $stages.Count)
$hostPath = [regex]::Match($manifestText, '[A-Za-z]:[\\/]').Success -or ($manifestText.IndexOf($repo, [StringComparison]::OrdinalIgnoreCase) -ge 0)
Assert 'the manifest records no absolute host path' (-not $hostPath)
$manifestProblems = New-Object 'System.Collections.Generic.List[string]'
$seenMoved = $false
foreach ($stage in $built.Stages) {
    Assert ("stage $($stage.Name) lists files and hashes in pairs") (@($stage.Files).Count -eq @($stage.FileHashes).Count -and @($stage.Files).Count -gt 0)
    Assert ("stage $($stage.Name) has a 64-hex implementation hash") ($stage.ImplementationSHA256 -match '^[a-f0-9]{64}$')
    for ($i = 0; $i -lt @($stage.Files).Count; $i++) {
        $name = [string]$stage.Files[$i]
        $hash = [string]$stage.FileHashes[$i]
        if ($name -match '^[A-Za-z]:' -or $name -match '^\\\\' -or $name -match '(^|[\\/])\.\.([\\/]|$)') { $manifestProblems.Add($stage.Name + ': not relative: ' + $name) }
        $flat = Join-Path $repo $name.Replace('/', '\')
        $ported = Join-Path (Join-Path $repo 'src\DqixDesktop') $name.Replace('/', '\')
        $actual = if (Test-Path -LiteralPath $flat -PathType Leaf) { $flat } elseif (Test-Path -LiteralPath $ported -PathType Leaf) { $ported } else { $null }
        if ($null -eq $actual) { $manifestProblems.Add($stage.Name + ': file missing under source root: ' + $name); continue }
        if ((Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash -ne $hash) { $manifestProblems.Add($stage.Name + ': hash differs: ' + $name) }
        if ($name -eq 'src/DqixDesktop/DqixTextureCatalog.cs') { $seenMoved = $true }
    }
}
Assert 'every manifest file resolves under the source root with its recorded hash' ($manifestProblems.Count -eq 0)
Assert 'a helper that moved under src/DqixDesktop is recorded at its true relative path' $seenMoved

Write-Host '--- step 1: the two identity paths agree today'
$sourceBefore = IdentitySource
$manifestBefore = IdentityManifest
$sourceKeys = Keys $sourceBefore
$manifestKeys = Keys $manifestBefore
Assert 'every stage key is reported' ($sourceKeys.Count -eq $stages.Count)
Assert 'the source tree and the shipped manifest give the same stage keys' (SameKeys $sourceKeys $manifestKeys)
Assert 'the source tree and the shipped manifest give the same data fingerprint' ((Field $sourceBefore 'DataFingerprint') -eq (Field $manifestBefore 'DataFingerprint'))

Write-Host ('--- step 2: change a GUI-only file (' + $guiFile + ') and rebuild')
$manifestPath = Join-Path (Split-Path -Parent $app) 'dqix-preparation-manifest.json'
$manifestStagesBefore = (Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json).Stages | ConvertTo-Json -Depth 8
Add-Content -LiteralPath (Join-Path $repo $guiFile) -Value '// v1-01 promotion evidence: a GUI-only line, added and removed by the proof run.'
$build = @($stages | ForEach-Object { $_ })
Push-Location (Join-Path $repo 'src\DqixDesktop')
try { Build } finally { Pop-Location }

$sourceAfter = IdentitySource
$manifestAfter = IdentityManifest
$sourceKeysAfter = Keys $sourceAfter
$manifestKeysAfter = Keys $manifestAfter
Assert 'a GUI-only change moves no stage key' (SameKeys $sourceKeys $sourceKeysAfter)
Assert 'a GUI-only change moves no stage key in the shipped manifest either' (SameKeys $sourceKeys $manifestKeysAfter)
Assert 'a GUI-only change keeps the data fingerprint' ((Field $sourceBefore 'DataFingerprint') -eq (Field $sourceAfter 'DataFingerprint'))
Assert 'a GUI-only change is recorded in the application fingerprint' ((Field $sourceBefore 'ApplicationFingerprint') -ne (Field $sourceAfter 'ApplicationFingerprint'))
Assert 'the rebuild keeps the build folder name' ((Field $sourceBefore 'Build') -eq (Field $sourceAfter 'Build'))
$manifestStagesAfter = (Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json).Stages | ConvertTo-Json -Depth 8
Assert 'the rebuilt manifest keeps every stage file and hash' ($manifestStagesBefore -eq $manifestStagesAfter)

Write-Host '--- step 3: put the GUI file back'
Push-Location $repo
try { & git checkout -- $guiFile } finally { Pop-Location }
Push-Location (Join-Path $repo 'src\DqixDesktop')
try { Build } finally { Pop-Location }
Assert 'the restored source gives the original identity again' ((IdentitySource) -eq $sourceBefore)

Write-Host '--- step 4: a missing stage body fails manifest generation'
$body = Join-Path $repo 'src\DqixDesktop\Preparation\ContextStage.cs'
Rename-Item -LiteralPath $body -NewName 'ContextStage.cs.out-of-the-way'
$outDir = Join-Path $env:TEMP ('v1-01\man-' + [guid]::NewGuid().ToString('N').Substring(0, 6))
[void][IO.Directory]::CreateDirectory($outDir)
$ErrorActionPreference = 'Continue'
$failed = & $dotnet $app -WritePreparationManifest $outDir -SourceRoot $repo 2>&1
$exit = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
Rename-Item -LiteralPath ($body + '.out-of-the-way') -NewName 'ContextStage.cs'
Write-Host ((($failed -join "`n") -split "`n" | Select-Object -First 3) -join "`n")
Assert 'a missing stage body fails manifest generation' ($exit -ne 0)
Assert 'the refusal names the missing dependency' ((($failed -join "`n")) -match 'depends on a file that is missing')
Assert 'no manifest was written' (-not (Test-Path -LiteralPath (Join-Path $outDir 'dqix-preparation-manifest.json')))

Write-Host '--- step 5: a missing release dependency fails the identity'
$data = Join-Path $repo 'data\dqix-context-rules.json'
Rename-Item -LiteralPath $data -NewName 'dqix-context-rules.json.out-of-the-way'
$ErrorActionPreference = 'Continue'
$failed = & $dotnet $app -Identity -SourceRoot $repo -RomSHA256 $rom 2>&1
$exit = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
Rename-Item -LiteralPath ($data + '.out-of-the-way') -NewName 'dqix-context-rules.json'
Write-Host ((($failed -join "`n") -split "`n" | Select-Object -First 3) -join "`n")
Assert 'a missing release dependency fails the identity' ($exit -ne 0)
Assert 'the refusal names the release file' ((($failed -join "`n")) -match 'Release allowlisted file is missing|release-allowlisted')
Assert 'the identity is back after the file returns' ((IdentitySource) -eq $sourceBefore)

Write-Host "PASS: $($script:checks) identity checks."
