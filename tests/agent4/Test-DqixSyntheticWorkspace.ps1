# Gate suite: synthetic ROM-free workspace generator and headless app probe.
#
# Proves that:
#   1. scripts\New-DqixSyntheticWorkspace.ps1 builds a small workspace in under a minute;
#   2. two full-mode runs produce the same relative paths, sizes and SHA-256 hashes byte for byte;
#   3. the full workspace carries the synthetic checkpoint, manifest directory, preparation
#      identity, database schema rows, bundled helper sources/tool and synthetic Nitro model,
#      texture bank and clip that the native model host needs;
#   4. the real Avalonia app opens the full workspace offscreen without a ROM, lists two synthetic
#      monsters, selects monster:9001, renders a non-blank interface frame, opens Preview, loads the
#      synthetic model on the native GPU path and renders a non-blank 3D frame with pixel checks;
#   5. the -Minimal mode keeps the old fast UI-only layout and its explicit unavailable message.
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
    $workspaceMinimal = Join-Path $run 'ws-min'
    $env:DQIX_WORKSPACE = $null

    function Invoke-SyntheticGenerator([string]$Target, [string]$Mode = 'full') {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $arguments = @{ OutputPath = $Target }
        if ($Mode -eq 'minimal') { $arguments['Minimal'] = $true }
        $output = @(& $generator @arguments 2>&1 | ForEach-Object { [string]$_ })
        $clock.Stop()
        $line = @($output | Where-Object { $_ -match '^SYNTHETIC_WORKSPACE\|' }) | Select-Object -Last 1
        if (!$line) { throw ('Generator produced no SYNTHETIC_WORKSPACE line: ' + ($output -join ' | ')) }
        if ($line -notmatch '^SYNTHETIC_WORKSPACE\|path=(.+)\|mode=(full|minimal)\|files=(\d+)\|bytes=(\d+)\|elapsedMs=(\d+)\|manifestSha256=([0-9a-f]{64})$') { throw ('Unexpected generator line: ' + $line) }
        return [pscustomobject]@{ Path = $Matches[1]; Mode = $Matches[2]; Files = [int]$Matches[3]; Bytes = [long]$Matches[4]; ElapsedMs = [int]$Matches[5]; ManifestSha256 = $Matches[6]; WallMs = [math]::Round($clock.Elapsed.TotalMilliseconds, 1) }
    }

    $first = Invoke-SyntheticGenerator $workspaceOne 'full'
    $second = Invoke-SyntheticGenerator $workspaceTwo 'full'
    Assert ($first.Mode -eq 'full' -and $second.Mode -eq 'full') 'full mode is the default generator mode'
    Assert ($first.ElapsedMs -lt 60000 -and $first.WallMs -lt 60000) ('first generation finished under one minute (' + $first.WallMs + ' ms wall)')
    Assert ($second.ElapsedMs -lt 60000 -and $second.WallMs -lt 60000) ('second generation finished under one minute (' + $second.WallMs + ' ms wall)')

    $mapOne = Get-FileMap $workspaceOne
    $mapTwo = Get-FileMap $workspaceTwo
    Assert ($mapOne.Count -eq $mapTwo.Count -and $mapOne.Count -ge 40) ('both full runs wrote the same file count (' + $mapOne.Count + ')')
    $same = $true
    foreach ($key in $mapOne.Keys) {
        if (!$mapTwo.ContainsKey($key)) { $same = $false; break }
        if ($mapOne[$key].bytes -ne $mapTwo[$key].bytes -or $mapOne[$key].sha256 -cne $mapTwo[$key].sha256) { $same = $false; break }
    }
    Assert $same 'two full generator runs produced identical paths, sizes and SHA-256 hashes'
    Assert ($first.ManifestSha256 -eq $second.ManifestSha256 -and $first.ManifestSha256 -eq $mapOne['synthetic-workspace-manifest.json'].sha256) 'both full runs produced the same manifest hash'

    # A second run into a populated folder without -Force is refused.
    $refused = $false
    try { & $generator -OutputPath $workspaceOne *> $null } catch { $refused = $true }
    Assert $refused 'generator refuses a populated target folder without -Force'

    $manifestPath = Join-Path $workspaceOne 'synthetic-workspace-manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$manifest.kind -ceq 'dqix-synthetic-workspace' -and [int]$manifest.schemaVersion -eq 1 -and [string]$manifest.mode -ceq 'full') 'manifest declares the synthetic workspace contract and full mode'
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
        'UNPACKED/synthetic/synthA.nsbca',
        'MANIFESTS/assets.csv',
        'MANIFESTS/occurrences.csv',
        'prepared-database.json',
        'preparation-identity.json',
        'stage-synthetic.json',
        'preparation-run.json'
    )
    foreach ($relative in $required) { Assert ($mapOne.ContainsKey($relative)) ('workspace contains ' + $relative) }

    # Checkpoint, manifest directory, preparation identity and database schema rows.
    $checkpoint = Get-Content -LiteralPath (Join-Path $workspaceOne 'checkpoint\viewer-checkpoint.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $database = Get-Content -LiteralPath (Join-Path $workspaceOne 'prepared-database.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $identity = Get-Content -LiteralPath (Join-Path $workspaceOne 'preparation-identity.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $stage = Get-Content -LiteralPath (Join-Path $workspaceOne 'stage-synthetic.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $prepRun = Get-Content -LiteralPath (Join-Path $workspaceOne 'preparation-run.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $index = Get-Content -LiteralPath (Join-Path $workspaceOne 'SEMANTIC_INDEX\semantic-index.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $semanticManifest = Get-Content -LiteralPath (Join-Path $workspaceOne 'SEMANTIC_INDEX\semantic-index.manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $fontManifest = Get-Content -LiteralPath (Join-Path $workspaceOne 'FONT_MASK_LIBRARY\manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $syntheticRomHash = [string]$checkpoint.RomSHA256
    Assert ([string]$checkpoint.Kind -ceq 'dqix-synthetic-checkpoint' -and [string]$checkpoint.Status -ceq 'validated' -and $checkpoint.ArtifactValidated -eq $true -and $checkpoint.PublicationPerformed -eq $false) 'checkpoint declares its synthetic validated contract without publication'
    Assert ([string]$checkpoint.ManifestDirectory -ceq 'MANIFESTS' -and [string]$checkpoint.DataWorkspace -ceq '.' -and [int]$checkpoint.CanonicalAssets -eq 3 -and [int]$checkpoint.Occurrences -eq 1 -and $checkpoint.Synthetic -eq $true) 'checkpoint names the synthetic manifest directory, assets and occurrences'
    $assetsCsv = @(Get-Content -LiteralPath (Join-Path $workspaceOne 'MANIFESTS\assets.csv') -Encoding UTF8)
    $occurrencesCsv = @(Get-Content -LiteralPath (Join-Path $workspaceOne 'MANIFESTS\occurrences.csv') -Encoding UTF8)
    Assert ($assetsCsv.Count -eq 4 -and $occurrencesCsv.Count -eq 2) 'manifest directory holds three synthetic asset rows and one occurrence row'
    $assetHeader = @($assetsCsv[0] -split ',')
    $occurrenceHeader = @($occurrencesCsv[0] -split ',')
    Assert ($assetHeader -contains 'AssetId' -and $assetHeader -contains 'Path' -and $occurrenceHeader -contains 'CanonicalPath') 'synthetic manifest CSVs use the startup service columns'
    $assetsCsvHash = $mapOne['MANIFESTS/assets.csv'].sha256
    $occurrencesCsvHash = $mapOne['MANIFESTS/occurrences.csv'].sha256
    $manifestHashAgrees = @($checkpoint.Manifests).Count -eq 2
    foreach ($entry in @($checkpoint.Manifests)) {
        if ([string]$entry.Name -ceq 'assets.csv' -and [string]$entry.SHA256 -cne $assetsCsvHash) { $manifestHashAgrees = $false }
        if ([string]$entry.Name -ceq 'occurrences.csv' -and [string]$entry.SHA256 -cne $occurrencesCsvHash) { $manifestHashAgrees = $false }
    }
    Assert ($manifestHashAgrees -and [string]$checkpoint.Inputs.'assets.csv' -ceq $assetsCsvHash -and [string]$checkpoint.Inputs.'occurrences.csv' -ceq $occurrencesCsvHash) 'checkpoint input and manifest hashes match the manifest directory files'
    Assert ([string]$database.Kind -ceq 'dqix-prepared-database' -and [int]$database.SchemaVersion -eq 2 -and $database.Synthetic -eq $true -and $database.ContainsGameData -eq $false -and [string]$database.RomSHA256 -ceq $syntheticRomHash) 'prepared database schema row is synthetic and matches the placeholder ROM hash'
    Assert ([string]$identity.Kind -ceq 'dqix-preparation-identity' -and $identity.Synthetic -eq $true -and @($identity.Stages).Count -eq 1 -and [string]$identity.Stages[0].Stage -ceq 'synthetic' -and [string]$identity.Stages[0].Directory -ceq 'checkpoint') 'preparation identity names only one synthetic stage'
    Assert ([string]$identity.RomSHA256 -ceq $syntheticRomHash -and [string]$identity.DataFingerprint -ceq [string]$database.DataFingerprint -and [string]$identity.Stages[0].StageKey -ceq [string]$stage.StageKey -and [string]$stage.Kind -ceq 'dqix-synthetic-stage-receipt' -and $stage.Synthetic -eq $true) 'preparation identity and synthetic stage receipt agree'
    Assert ([string]$prepRun.Kind -ceq 'dqix-preparation-run' -and $prepRun.Complete -eq $true -and $prepRun.Synthetic -eq $true -and [string]$prepRun.PreparationVersion -ceq [string]$identity.PreparationVersion) 'preparation run record is complete and synthetic'

    # Bundled authored helper sources and pinned converter tool.
    $bundledSources = @($manifest.bundledSources)
    $bundledTools = @($manifest.bundledTools)
    $codeEntries = @($bundledSources | Where-Object { [string]$_.kind -eq 'authored-helper-source' })
    $contractEntries = @($bundledSources | Where-Object { [string]$_.kind -eq 'authored-contract-metadata' })
    Assert ($bundledSources.Count -eq 14 -and $codeEntries.Count -eq 11 -and $contractEntries.Count -eq 3 -and $bundledTools.Count -eq 3) 'manifest lists eleven helper sources, three contract files and three bundled tool files'
    $bundledAgrees = $true
    foreach ($entry in @($bundledSources + $bundledTools)) {
        $key = [string]$entry.path
        if (!$mapOne.ContainsKey($key)) { $bundledAgrees = $false; break }
        if ($mapOne[$key].sha256 -cne ([string]$entry.sha256).ToLowerInvariant() -or $mapOne[$key].bytes -ne [long]$entry.bytes) { $bundledAgrees = $false; break }
        if ([string]$entry.path -notmatch '^Runtime/(code|contract|tools)/') { $bundledAgrees = $false; break }
    }
    Assert $bundledAgrees 'bundled source and tool entries match the files on disk'
    Assert ((Test-Path -LiteralPath (Join-Path $workspaceOne 'Runtime\tools\apicula-latest-windows\apicula.exe') -PathType Leaf) -and (@($bundledTools | Where-Object { [string]$_.kind -eq 'bundled-verified-converter' }).Count -eq 1)) 'pinned converter is bundled under Runtime/tools'
    Assert (($mapOne['Runtime/code/DqixModelResources.cs'].sha256 -ceq (Get-FileHash -LiteralPath (Join-Path $repo 'src\DqixDesktop\DqixModelResources.cs') -Algorithm SHA256).Hash.ToLowerInvariant()) -and ($mapOne['Runtime/code/DqixModelGeometry.cs'].sha256 -ceq (Get-FileHash -LiteralPath (Join-Path $repo 'src\DqixDesktop\Models\DqixModelGeometry.cs') -Algorithm SHA256).Hash.ToLowerInvariant())) 'bundled helper sources are unchanged repository authored code'

    # Synthetic model, texture and clip fixtures.
    $modelA = [IO.File]::ReadAllBytes((Join-Path $workspaceOne 'UNPACKED\synthetic\synthA.nsbmd'))
    $modelB = [IO.File]::ReadAllBytes((Join-Path $workspaceOne 'UNPACKED\synthetic\synthB.nsbmd'))
    $modelText = [Text.Encoding]::ASCII.GetString($modelA)
    $clipA = [IO.File]::ReadAllBytes((Join-Path $workspaceOne 'UNPACKED\synthetic\synthA.nsbca'))
    $clipText = [Text.Encoding]::ASCII.GetString($clipA)
    Assert ($modelA.Length -eq 1176 -and $mapOne['UNPACKED/synthetic/synthA.nsbmd'].sha256 -ceq 'd362f8dd99383f835569d5702c9944947df14f7b2a8ba9c553d89c8bde8d2592' -and $modelB.Length -eq 1176 -and $mapOne['UNPACKED/synthetic/synthB.nsbmd'].sha256 -ceq '32dcb543a00f57dbd03ed5f6ef664338199af6e20e15a0ed14020fea9be5b5c5' -and $mapOne['UNPACKED/synthetic/synthB.nsbmd'].sha256 -cne $mapOne['UNPACKED/synthetic/synthA.nsbmd'].sha256) 'synthetic model files have the expected deterministic sizes and distinct hashes'
    Assert ((Read-Byte $modelA 0) -eq 0x42 -and (Read-Byte $modelA 1) -eq 0x4D -and (Read-Byte $modelA 2) -eq 0x44 -and (Read-Byte $modelA 3) -eq 0x30 -and $modelText.Contains('MDL0') -and $modelText.Contains('TEX0') -and $modelText.Contains('skin')) 'synthetic model is a BMD0 container with MDL0 geometry and embedded TEX0 for material skin'
    Assert ($clipA.Length -eq 140 -and $mapOne['UNPACKED/synthetic/synthA.nsbca'].sha256 -ceq 'e54c15fe3cd1af0f60b5c0ef7396e4f6e4a2c5dc0c1a81c387ef13086c889136' -and $mapOne['UNPACKED/synthetic/synthB.nsbca'].sha256 -ceq $mapOne['UNPACKED/synthetic/synthA.nsbca'].sha256) 'synthetic clip files have the expected deterministic size and hash'
    Assert ((Read-Byte $clipA 0) -eq 0x42 -and (Read-Byte $clipA 1) -eq 0x43 -and (Read-Byte $clipA 2) -eq 0x41 -and (Read-Byte $clipA 3) -eq 0x30 -and $clipText.Contains('idle')) 'synthetic clip is a BCA0 container with an idle clip'
    Assert ($mapOne['UNPACKED/synthetic/synthA.nsbtx'].sha256 -ceq (Get-FileHash -LiteralPath (Join-Path $repo 'tests\qa\synthetic\unit.nsbtx') -Algorithm SHA256).Hash.ToLowerInvariant() -and $mapOne['UNPACKED/synthetic/synthB.nsbtx'].sha256 -ceq $mapOne['UNPACKED/synthetic/synthA.nsbtx'].sha256) 'synthetic texture bank reuses the QA-05 fixture bytes unchanged'
    $inventoryCsv = @(Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_EXPORT\files.csv') -Encoding UTF8)
    Assert ($inventoryCsv.Count -eq 7 -and $inventoryCsv[0] -match 'Parent') 'inventory catalog holds six synthetic file rows with container parents'
    $modelRows = @($inventoryCsv | Where-Object { $_ -match '^[^,]*synth[AB]\.nsb(md|tx|ca),' })
    Assert ($modelRows.Count -eq 6 -and @($modelRows | Where-Object { ($_ -split ',')[7] -match '^synthetic:container:synth[AB]$' }).Count -eq 6) 'each model container member row names its synthetic container parent'
    Assert ((Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_EXPORT\files.csv') -Raw) -match 'synthA\.nsbmd' -and (Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_EXPORT\files.csv') -Raw) -match 'synthB\.nsbmd') 'inventory lists both synthetic model files'

    $assetsCsvText = @(Get-Content -LiteralPath (Join-Path $workspaceOne 'TEXTURE_LIBRARY\assets.csv') -Encoding UTF8)
    $header = @($assetsCsvText[0] -split ',')
    Assert ($header -contains 'AssetId' -and $header -contains 'Source' -and $header -contains 'ThumbnailPath' -and $header -contains 'Palette' -and $header -contains 'Width' -and $header -contains 'Height') 'texture catalog header uses the columns the app reads'
    Assert ($assetsCsvText.Count -eq 4) 'texture catalog holds three synthetic texture rows'

    $indexPath = Join-Path $workspaceOne 'SEMANTIC_INDEX\semantic-index.json'
    $indexBytes = [IO.File]::ReadAllBytes($indexPath)
    $indexHash = ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($indexBytes)) -replace '-', '').ToLowerInvariant()
    Assert ([string]$index.Kind -ceq 'dqix-semantic-index' -and [int]$index.SchemaVersion -eq 1 -and [string]$semanticManifest.Kind -ceq 'dqix-semantic-index-manifest' -and [string]$semanticManifest.Status -ceq 'complete') 'semantic index and manifest use the app contract'
    Assert ($semanticManifest.Output.SHA256 -ceq $indexHash -and [long]$semanticManifest.Output.Bytes -eq [long]$indexBytes.Length) 'semantic manifest hash and size match the index'
    Assert ([string]$checkpoint.RomSHA256 -ceq [string]$index.RomSHA256 -and [string]$index.RomSHA256 -ceq [string]$semanticManifest.RomSHA256) 'checkpoint, manifest and index share the synthetic ROM placeholder hash'
    Assert ([string]$index.RomSHA256 -match '^[0-9a-f]{64}$' -and [string]$index.Note -match 'Synthetic') 'semantic index labels the placeholder hash and content synthetic'
    $entities = @($index.Entities)
    $quad = @($entities | Where-Object { $_.EntityId -eq 'monster:9001' })
    Assert ($entities.Count -eq 2 -and $quad.Count -eq 1 -and $quad[0].Names[0].Name -eq 'Synthetic Quad') 'semantic index holds Synthetic Quad as monster:9001'
    Assert (@($entities | Where-Object { [string]$_.EntityType -eq 'monster' }).Count -eq 2) 'semantic index holds two monster-like entries'
    $quadModel = @($quad[0].Resources | Where-Object { [string]$_.Role -eq 'model' })
    Assert ($quadModel.Count -eq 1 -and [string]$quadModel[0].RelativePath -ceq 'UNPACKED/synthetic/synthA.nsbmd' -and [string]$quadModel[0].Confidence -ceq 'verified' -and ([string]$quadModel[0].Evidence.Record) -ceq ('UNPACKED/synthetic/synthA.nsbmd;sha256=' + $mapOne['UNPACKED/synthetic/synthA.nsbmd'].sha256)) 'synthetic monster names a verified synthetic model resource with its fixture hash'
    Assert (@($fontManifest.Entries).Count -eq 0 -and $fontManifest.synthetic -eq $true) 'font manifest is an empty synthetic list'
    $png = [IO.File]::ReadAllBytes((Join-Path $workspaceOne 'TEXTURE_LIBRARY\thumbnails\synthA_00.png'))
    Assert ($png.Length -gt 50 -and (Read-Byte $png 0) -eq 0x89 -and (Read-Byte $png 1) -eq 0x50 -and (Read-Byte $png 2) -eq 0x4E -and (Read-Byte $png 3) -eq 0x47) 'thumbnail PNG has the PNG signature'
    $pngWidth = ((Read-Byte $png 16) -shl 24) -bor ((Read-Byte $png 17) -shl 16) -bor ((Read-Byte $png 18) -shl 8) -bor (Read-Byte $png 19)
    $pngHeight = ((Read-Byte $png 20) -shl 24) -bor ((Read-Byte $png 21) -shl 16) -bor ((Read-Byte $png 22) -shl 8) -bor (Read-Byte $png 23)
    Assert ($pngWidth -eq 32 -and $pngHeight -eq 32) 'thumbnail PNG header declares 32x32 pixels'

    # Real Avalonia app, headless offscreen probe: open, list, select, render, pixel check, Preview 3D frame.
    $dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET }
        elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' }
        else { (Get-Command dotnet -ErrorAction Stop).Source }
    $probeFolder = Join-Path $run 'probe'
    $probeReportPath = Join-Path $probeFolder 'report.json'
    $probeLog = Join-Path $run 'probe.log'
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $dotnet run --project $probeProject -c Release --no-launch-profile -- $workspaceOne $probeFolder $probeReportPath full *> $probeLog
    $probeCode = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    if ($probeCode -ne 0) {
        Get-Content -LiteralPath $probeLog -Tail 60
        throw "Synthetic workspace offscreen probe failed (dotnet exit $probeCode)."
    }
    Assert (Test-Path -LiteralPath $probeReportPath -PathType Leaf) 'probe wrote its report'
    $report = Get-Content -LiteralPath $probeReportPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$report.mode -ceq 'full') 'probe ran in full mode'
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

    # Full-mode model host proof: native GPU path rendered the synthetic model with texture and clip.
    $modelPreview = $report.modelPreview
    Assert ($modelPreview.attempted -eq $true -and $modelPreview.hostPresent -eq $true -and [int]$modelPreview.renderedParts -eq 1) 'model host loaded and rendered the synthetic model part in full mode'
    Assert ([int]$modelPreview.renderedTextures -eq 1 -and [string]$modelPreview.selectedModelCode -ceq 'synthA' -and [int]$modelPreview.meshTriangles -eq 2 -and [int]$modelPreview.meshParts -eq 1) 'rendered model has one textured part with two triangles'
    Assert ([int]$modelPreview.attachedAnimations -eq 1 -and [int]$modelPreview.clipCount -eq 1) 'rendered model has its synthetic idle clip attached'
    Assert ([string]$modelPreview.viewportBackend -ceq 'GPU' -and ([string]$modelPreview.viewportReason) -match 'animated model preview \(2 triangles, 1 parts\)') 'native model host selected the GPU animated preview backend'
    Assert ([string]$modelPreview.browserLastError -ceq '' -and [string]$modelPreview.message -ceq 'MODEL_RENDERED') 'native model host reported no error and MODEL_RENDERED'
    Assert ([double]$report.timings.firstModelFrameMs -ge [double]$report.timings.firstRenderedFrameMs -and [double]$report.timings.firstModelFrameMs -lt 60000 -and [double]$modelPreview.frameMs -gt 0) 'time to first rendered 3D model frame is measured and under one minute'
    Assert ($report.previewPixelCheck.notBlank -eq $true -and [int]$report.previewPixelCheck.width -eq 1350 -and [int]$report.previewPixelCheck.height -eq 850) 'captured Preview tab frame is not blank at 1350x850'
    $previewCapturePath = [string]$report.previewCapturePath
    Assert ((Test-Path -LiteralPath $previewCapturePath -PathType Leaf) -and (Get-FileHash -LiteralPath $previewCapturePath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq [string]$report.previewPixelCheck.captureSha256) 'Preview tab capture exists and matches its recorded SHA-256'
    $viewportPixel = $report.viewportPixelCheck
    Assert ($null -ne $viewportPixel -and $viewportPixel.notBlank -eq $true -and [int]$viewportPixel.width -ge 80 -and [int]$viewportPixel.height -ge 80) 'rendered 3D viewport crop is not blank'
    Assert ([int]$viewportPixel.distinctColors -gt 4 -and [double]$viewportPixel.nonBackgroundPercent -gt 0.5) '3D viewport crop has distinct colours and non-background pixels'
    $viewportPath = [string]$report.previewFramePath
    Assert ((Test-Path -LiteralPath $viewportPath -PathType Leaf) -and (Get-FileHash -LiteralPath $viewportPath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq [string]$viewportPixel.captureSha256) '3D viewport crop file exists and matches its recorded SHA-256'

    # -Minimal keeps the old fast UI-only layout and reports the explicit model unavailability.
    $minimal = Invoke-SyntheticGenerator $workspaceMinimal 'minimal'
    $mapMinimal = Get-FileMap $workspaceMinimal
    $minimalManifest = Get-Content -LiteralPath (Join-Path $workspaceMinimal 'synthetic-workspace-manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ($minimal.Mode -eq 'minimal' -and $mapMinimal.Count -eq 20 -and [string]$minimalManifest.mode -ceq 'minimal' -and $minimalManifest.synthetic -eq $true) '-Minimal keeps the old 20-file synthetic UI-only workspace layout'
    Assert (!$mapMinimal.ContainsKey('MANIFESTS/assets.csv') -and !$mapMinimal.ContainsKey('prepared-database.json') -and !$mapMinimal.ContainsKey('preparation-identity.json') -and !$mapMinimal.ContainsKey('Runtime/tools/apicula-latest-windows/apicula.exe')) 'Minimal omits the full checkpoint parts and bundled runtime files'
    $minimalCheckpoint = Get-Content -LiteralPath (Join-Path $workspaceMinimal 'checkpoint\viewer-checkpoint.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$minimalCheckpoint.Kind -ceq 'dqix-synthetic-checkpoint' -and $null -eq $minimalCheckpoint.PSObject.Properties['ManifestDirectory'] -and $minimalCheckpoint.Synthetic -eq $true) 'Minimal checkpoint stays the old minimal semantic-index checkpoint'
    $minimalProbeFolder = Join-Path $run 'probe-minimal'
    $minimalReportPath = Join-Path $minimalProbeFolder 'report.json'
    $minimalLog = Join-Path $run 'probe-minimal.log'
    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $dotnet run --project $probeProject -c Release --no-launch-profile -- $workspaceMinimal $minimalProbeFolder $minimalReportPath minimal *> $minimalLog
    $minimalCode = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    if ($minimalCode -ne 0) {
        Get-Content -LiteralPath $minimalLog -Tail 60
        throw "Synthetic minimal workspace offscreen probe failed (dotnet exit $minimalCode)."
    }
    $minimalReport = Get-Content -LiteralPath $minimalReportPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ([string]$minimalReport.mode -ceq 'minimal' -and $minimalReport.hasWorkspace -eq $true -and [int]$minimalReport.browserItems -eq 2 -and [string]$minimalReport.selectedId -ceq 'monster:9001') 'Minimal workspace still opens, lists and selects Synthetic Quad'
    Assert ($minimalReport.pixelCheck.notBlank -eq $true -and [int]$minimalReport.pixelCheck.distinctColors -ge 64) 'Minimal workspace still renders a non-blank interface capture'
    Assert ([int]$minimalReport.modelPreview.renderedParts -eq 0 -and ([string]$minimalReport.modelPreview.message) -match 'Model preview unavailable: The prepared checkpoint does not name a readable manifest directory') 'Minimal workspace shows the explicit model-preview checkpoint message'

    Write-Output ('SYNTHETIC_WORKSPACE_SUITE|checks=' + $checks + '|files=' + $mapOne.Count + '|bytes=' + $first.Bytes + '|genMs=' + $first.ElapsedMs + ',' + $second.ElapsedMs + '|openToListMs=' + $report.timings.openToListMs + '|firstFrameMs=' + $report.timings.firstRenderedFrameMs + '|firstModelFrameMs=' + $report.timings.firstModelFrameMs + '|viewportNonBackground=' + $report.viewportPixelCheck.nonBackgroundPercent + '|capture=' + $capturePath)
}
finally {
    Clear-DqixTestRun -Path $run -Quiet
}
