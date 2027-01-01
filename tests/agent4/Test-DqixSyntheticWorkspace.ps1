# Gate suite: synthetic ROM-free workspace generator and headless app probe.
#
# Proves that:
#   1. scripts\New-DqixSyntheticWorkspace.ps1 builds a small workspace in under a minute;
#   2. two runs produce the same relative paths, sizes and SHA-256 hashes byte for byte;
#   3. the workspace labels itself synthetic and its catalog/index hashes agree;
#   4. the real Avalonia app opens the workspace offscreen without a ROM, lists two
#      synthetic monsters, selects monster:9001, renders a non-blank interface frame and saves it.
#
# The suite uses only the shared test output root; no ROM or prepared game workspace is read.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$checks = 0
function Assert([bool]$Condition, [string]$Name) {
    $script:checks++
    if (!$Condition) { throw "FAIL $Name" }
    Write-Output "PASS $Name"
}
function Get-FileMap([string]$Root) {
    $map = @{}
    foreach ($file in @(Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName)) {
        $relative = $file.FullName.Substring($Root.Length + 1).Replace('\', '/')
        $map[$relative] = [pscustomobject]@{ bytes = [long]$file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    }
    return $map
}
function Read-Byte([byte[]]$Bytes, [int]$At) { return [int]$Bytes[$At] }

$generator = Join-Path $repo 'scripts\New-DqixSyntheticWorkspace.ps1'
Assert (Test-Path -LiteralPath $generator -PathType Leaf) 'generator script exists'
$probeProject = Join-Path $repo 'tests\agent4\DqixSyntheticWorkspaceProbe\DqixSyntheticWorkspaceProbe.csproj'
Assert (Test-Path -LiteralPath $probeProject -PathType Leaf) 'offscreen probe project exists'
$readme = Join-Path $repo 'docs\workbench\synthetic-workspace.md'
Assert (Test-Path -LiteralPath $readme -PathType Leaf) 'synthetic workspace README exists'

. (Join-Path $repo 'scripts\DqixTestOutput.ps1')
$run = New-DqixTestRun 'synws'
try {
    $workspaceOne = Join-Path $run 'ws1'
    $workspaceTwo = Join-Path $run 'ws2'
    $env:DQIX_WORKSPACE = $null

    function Invoke-SyntheticGenerator([string]$Target) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $output = @(& $generator -OutputPath $Target 2>&1 | ForEach-Object { [string]$_ })
        $clock.Stop()
        $line = @($output | Where-Object { $_ -match '^SYNTHETIC_WORKSPACE\|' }) | Select-Object -Last 1
        if (!$line) { throw ('Generator produced no SYNTHETIC_WORKSPACE line: ' + ($output -join ' | ')) }
        if ($line -notmatch '^SYNTHETIC_WORKSPACE\|path=(.+)\|files=(\d+)\|bytes=(\d+)\|elapsedMs=(\d+)\|manifestSha256=([0-9a-f]{64})$') { throw ('Unexpected generator line: ' + $line) }
        return [pscustomobject]@{ Path = $Matches[1]; Files = [int]$Matches[2]; Bytes = [long]$Matches[3]; ElapsedMs = [int]$Matches[4]; ManifestSha256 = $Matches[5]; WallMs = [math]::Round($clock.Elapsed.TotalMilliseconds, 1) }
    }

    $first = Invoke-SyntheticGenerator $workspaceOne
    $second = Invoke-SyntheticGenerator $workspaceTwo
    Assert ($first.ElapsedMs -lt 60000 -and $first.WallMs -lt 60000) ('first generation finished under one minute (' + $first.WallMs + ' ms wall)')
    Assert ($second.ElapsedMs -lt 60000 -and $second.WallMs -lt 60000) ('second generation finished under one minute (' + $second.WallMs + ' ms wall)')

    $mapOne = Get-FileMap $workspaceOne
    $mapTwo = Get-FileMap $workspaceTwo
    Assert ($mapOne.Count -eq $mapTwo.Count -and $mapOne.Count -ge 15) ('both runs wrote the same file count (' + $mapOne.Count + ')')
    $same = $true
    foreach ($key in $mapOne.Keys) {
        if (!$mapTwo.ContainsKey($key)) { $same = $false; break }
        if ($mapOne[$key].bytes -ne $mapTwo[$key].bytes -or $mapOne[$key].sha256 -cne $mapTwo[$key].sha256) { $same = $false; break }
    }
    Assert $same 'two generator runs produced identical paths, sizes and SHA-256 hashes'
    Assert ($first.ManifestSha256 -eq $second.ManifestSha256 -and $first.ManifestSha256 -eq $mapOne['synthetic-workspace-manifest.json'].sha256) 'both runs produced the same manifest hash'

    # A second run into a populated folder without -Force is refused.
    $refused = $false
    try { & $generator -OutputPath $workspaceOne *> $null } catch { $refused = $true }
    Assert $refused 'generator refuses a populated target folder without -Force'

    $manifestPath = Join-Path $workspaceOne 'synthetic-workspace-manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$manifest.kind -ceq 'dqix-synthetic-workspace' -and [int]$manifest.schemaVersion -eq 1) 'manifest declares the synthetic workspace contract'
    Assert ($manifest.synthetic -eq $true -and $manifest.containsGameData -eq $false -and $manifest.noRom -eq $true) 'manifest states synthetic, no game data and no ROM'
    Assert ([string]$manifest.generatedBy -ceq 'scripts/New-DqixSyntheticWorkspace.ps1') 'manifest names the generator'
    Assert (@($manifest.files).Count -eq $mapOne.Count - 1) 'manifest lists every generated file except itself'
    $manifestAgrees = $true
    foreach ($entry in @($manifest.files)) {
        $key = [string]$entry.path
        if (!$mapOne.ContainsKey($key)) { $manifestAgrees = $false; break }
        if ($mapOne[$key].sha256 -cne ([string]$entry.sha256).ToLowerInvariant() -or $mapOne[$key].bytes -ne [long]$entry.bytes) { $manifestAgrees = $false; break }
    }
    Assert $manifestAgrees 'manifest path, size and SHA-256 entries match the files on disk'
    Assert (([string]$manifest.note) -match 'synthetic' -and @($manifest.sourceFixtures).Count -ge 3) 'manifest labels the content synthetic and records the QA-05 fixtures'

    $required = @(
        'TEXTURE_LIBRARY/assets.csv',
        'TEXTURE_LIBRARY/thumbnails/synthA_00.png',
        'TEXTURE_LIBRARY/textures/synthA_00.png',
        'TEXTURE_EXPORT/files.csv',
        'SEMANTIC_INDEX/semantic-index.json',
        'SEMANTIC_INDEX/semantic-index.manifest.json',
        'checkpoint/viewer-checkpoint.json',
        'FONT_MASK_LIBRARY/manifest.json',
        'SYNTHETIC_WORKSPACE.txt',
        'UNPACKED/synthetic/synthA.nsbmd',
        'UNPACKED/synthetic/synthA.nsbtx',
        'UNPACKED/synthetic/synthA.nsbca'
    )
    foreach ($relative in $required) { Assert ($mapOne.ContainsKey($relative)) ('workspace contains ' + $relative) }

    $assetsCsv = @(Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_LIBRARY\assets.csv') -Encoding UTF8)
    $header = @($assetsCsv[0] -split ',')
    Assert ($header -contains 'AssetId' -and $header -contains 'Source' -and $header -contains 'ThumbnailPath' -and $header -contains 'Palette' -and $header -contains 'Width' -and $header -contains 'Height') 'texture catalog header uses the columns the app reads'
    Assert ($assetsCsv.Count -eq 4) 'texture catalog holds three synthetic texture rows'
    $inventoryCsv = @(Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_EXPORT\files.csv') -Encoding UTF8)
    Assert ($inventoryCsv.Count -eq 7) 'inventory catalog holds six synthetic file rows'
    Assert ((Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_EXPORT\files.csv') -Raw) -match 'synthA\.nsbmd' -and (Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_EXPORT\files.csv') -Raw) -match 'synthB\.nsbmd') 'inventory lists both synthetic model files'

    $indexPath = Join-Path $workspaceOne 'SEMANTIC_INDEX\semantic-index.json'
    $index = Get-Content -LiteralPath $indexPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $indexBytes = [IO.File]::ReadAllBytes($indexPath)
    $indexHash = ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($indexBytes)) -replace '-', '').ToLowerInvariant()
    $semanticManifest = Get-Content -LiteralPath (Join-Path $workspaceOne 'SEMANTIC_INDEX\semantic-index.manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $checkpoint = Get-Content -LiteralPath (Join-Path $workspaceOne 'checkpoint\viewer-checkpoint.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $fontManifest = Get-Content -LiteralPath (Join-Path $workspaceOne 'FONT_MASK_LIBRARY\manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$index.Kind -ceq 'dqix-semantic-index' -and [int]$index.SchemaVersion -eq 1 -and [string]$semanticManifest.Kind -ceq 'dqix-semantic-index-manifest' -and [string]$semanticManifest.Status -ceq 'complete') 'semantic index and manifest use the app contract'
    Assert ($semanticManifest.Output.SHA256 -ceq $indexHash -and [long]$semanticManifest.Output.Bytes -eq [long]$indexBytes.Length) 'semantic manifest hash and size match the index'
    Assert ([string]$checkpoint.RomSHA256 -ceq [string]$index.RomSHA256 -and [string]$index.RomSHA256 -ceq [string]$semanticManifest.RomSHA256) 'checkpoint, manifest and index share the synthetic ROM placeholder hash'
    Assert ([string]$index.RomSHA256 -match '^[0-9a-f]{64}$' -and [string]$index.Note -match 'Synthetic') 'semantic index labels the placeholder hash and content synthetic'
    $entities = @($index.Entities)
    Assert ($entities.Count -eq 2 -and @($entities | Where-Object { $_.EntityId -eq 'monster:9001' -and $_.Names[0].Name -eq 'Synthetic Quad' }).Count -eq 1) 'semantic index holds Synthetic Quad as monster:9001'
    Assert (@($entities | Where-Object { [string]$_.EntityType -eq 'monster' }).Count -eq 2) 'semantic index holds two monster-like entries'
    Assert (@($fontManifest.Entries).Count -eq 0 -and $fontManifest.synthetic -eq $true) 'font manifest is an empty synthetic list'
    $png = [IO.File]::ReadAllBytes((Join-Path $workspaceOne 'TEXTURE_LIBRARY\thumbnails\synthA_00.png'))
    Assert ($png.Length -gt 50 -and (Read-Byte $png 0) -eq 0x89 -and (Read-Byte $png 1) -eq 0x50 -and (Read-Byte $png 2) -eq 0x4E -and (Read-Byte $png 3) -eq 0x47) 'thumbnail PNG has the PNG signature'
    $pngWidth = ((Read-Byte $png 16) -shl 24) -bor ((Read-Byte $png 17) -shl 16) -bor ((Read-Byte $png 18) -shl 8) -bor (Read-Byte $png 19)
    $pngHeight = ((Read-Byte $png 20) -shl 24) -bor ((Read-Byte $png 21) -shl 16) -bor ((Read-Byte $png 22) -shl 8) -bor (Read-Byte $png 23)
    Assert ($pngWidth -eq 32 -and $pngHeight -eq 32) 'thumbnail PNG header declares 32x32 pixels'

    # Real Avalonia app, headless offscreen probe: open, list, select, render, pixel check.
    $dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
        elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
        else { (Get-Command dotnet -ErrorAction Stop).Source }
    $probeFolder = Join-Path $run 'probe'
    $probeReportPath = Join-Path $probeFolder 'report.json'
    $probeLog = Join-Path $run 'probe.log'
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $dotnet run --project $probeProject -c Release --no-launch-profile -- $workspaceOne $probeFolder $probeReportPath *> $probeLog
    $probeCode = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    if ($probeCode -ne 0) {
        Get-Content -LiteralPath $probeLog -Tail 60
        throw "Synthetic workspace offscreen probe failed (dotnet exit $probeCode)."
    }
    Assert (Test-Path -LiteralPath $probeReportPath -PathType Leaf) 'probe wrote its report'
    $report = Get-Content -LiteralPath $probeReportPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ($report.hasWorkspace -eq $true -and [string]::IsNullOrEmpty([string]$report.loadError)) 'app opened the synthetic workspace without a load error'
    Assert ([int]$report.browserItems -eq 2) 'app listed two synthetic monsters'
    Assert ([string]$report.selectedId -ceq 'monster:9001' -and [string]$report.selectedName -ceq 'Synthetic Quad') 'app selected Synthetic Quad'
    Assert ([string]$report.activeTab -ceq 'Statistics' -and [int]$report.tabCount -eq 5) 'app opened the requested Statistics tab with five tabs'
    Assert ([string]$report.selectedPreviewState -ceq 'Ready') 'selected monster preview loaded from the synthetic texture'
    Assert ($report.romEnvironmentUnset -eq $true) 'probe ran with DQIX_WORKSPACE unset'
    Assert ([int]$report.catalogTextureCount -eq 3 -and [int]$report.catalogSemanticEntityCount -eq 2 -and [int]$report.catalogInventoryCount -eq 6) 'catalog counts match the synthetic workspace'
    Assert ($report.pixelCheck.notBlank -eq $true -and [int]$report.pixelCheck.width -eq 1350 -and [int]$report.pixelCheck.height -eq 850) 'captured interface frame is not blank at 1350x850'
    Assert ([int]$report.pixelCheck.distinctColors -ge 64 -and [double]$report.pixelCheck.nonBackgroundPercent -gt 2 -and [int]$report.pixelCheck.colorfulPixels -gt 100) 'pixel check finds many colours, non-background pixels and synthetic texture colours'
    Assert ([double]$report.timings.openToListMs -gt 0 -and [double]$report.timings.openToListMs -lt 60000) 'open-to-list time is measured and under one minute'
    Assert ([double]$report.timings.firstRenderedFrameMs -ge [double]$report.timings.openToListMs -and [double]$report.timings.firstRenderedFrameMs -lt 60000) 'time to first rendered frame is measured and under one minute'
    $capturePath = [string]$report.capturePath
    Assert ((Test-Path -LiteralPath $capturePath -PathType Leaf) -and (Get-FileHash -LiteralPath $capturePath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq [string]$report.pixelCheck.captureSha256) 'capture file exists and matches its recorded SHA-256'
    Assert ($report.modelPreview.attempted -eq $true -and ([int]$report.modelPreview.renderedParts -gt 0 -or [string]$report.modelPreview.message -match 'Model preview unavailable')) 'preview attempt reports either rendered parts or an explicit unavailable reason'

    Write-Output ('SYNTHETIC_WORKSPACE_SUITE|checks=' + $checks + '|files=' + $mapOne.Count + '|bytes=' + $first.Bytes + '|genMs=' + $first.ElapsedMs + ',' + $second.ElapsedMs + '|openToListMs=' + $report.timings.openToListMs + '|firstFrameMs=' + $report.timings.firstRenderedFrameMs + '|capture=' + $capturePath)
}
finally {
    Clear-DqixTestRun -Path $run -Quiet
}
