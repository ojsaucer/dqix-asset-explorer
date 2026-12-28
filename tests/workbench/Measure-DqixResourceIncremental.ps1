[CmdletBinding()]
param(
    [int]$ResourceCount = 600,
    [int]$ExtraMembers = 10,
    [string]$OutputPath = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (!('DqixStageResourceSession' -as [type])) {
    Add-Type -Path @((Join-Path $repo 'src\DqixDesktop\Preparation\DqixPreparationCache.cs'), (Join-Path $repo 'src\DqixDesktop\Preparation\PreparationPaths.cs'), (Join-Path $repo 'src\DqixDesktop\Preparation\StageResources.cs')) -ReferencedAssemblies @('System.Core', 'System')
}
. (Join-Path $repo 'scripts\DqixPreparationCache.ps1')

function HashText([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-ContentValue([hashtable]$Overrides, [string]$Key, [string]$Default) {
    if ($Overrides.ContainsKey($Key)) { return [string]$Overrides[$Key] }
    return $Default
}

$textureCount = [Math]::Max(10, [int]($ResourceCount * 0.6))
$modelCount = [Math]::Max(5, [int]($ResourceCount * 0.2))
$previewCount = $modelCount
$archiveCount = [Math]::Max(2, [int]($ResourceCount * 0.02))
if ($archiveCount -gt $textureCount) { $archiveCount = $textureCount }

function Get-Descriptors([hashtable]$Overrides, [int]$AdditionalMembers) {
    $list = New-Object 'System.Collections.Generic.List[DqixResourceDescriptor]'
    for ($a = 0; $a -lt $archiveCount; $a++) {
        $name = 'archive-' + $a
        $content = Get-ContentValue $Overrides $name ($name + '-v1')
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'archive' -SourcePath ('data/archives/' + $name + '.narc') -ContentSHA256 (HashText $content) -Bytes $content.Length))
    }
    for ($i = 0; $i -lt $textureCount; $i++) {
        $name = 'tex-' + $i
        $default = if (($i % 50) -eq 1) { 'tex-' + ($i - 1) + '-v1' } else { $name + '-v1' }
        $content = Get-ContentValue $Overrides $name $default
        $archive = 'archive-' + ($i % $archiveCount)
        $chain = if (($i % 10) -eq 5) { 'member[' + $i + ']/member[0001]' } else { 'member[' + $i + ']' }
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath ('data/archives/' + $archive + '.narc') -ContainerChain $chain -ContentSHA256 (HashText $content) -Bytes $content.Length))
    }
    $tex0 = [DqixIncrementalResourceIdentity]::Build('texture', 'data/archives/archive-0.narc', 'member[0]')
    $sheetContent = Get-ContentValue $Overrides 'sheet-0' 'sheet-0-v1'
    [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/archives/archive-0.narc' -ContainerChain 'member[0]/sheet' -ContentSHA256 (HashText $sheetContent) -Bytes $sheetContent.Length -DependsOn @($tex0)))
    for ($m = 0; $m -lt $modelCount; $m++) {
        $modelName = 'model-' + $m
        $modelContent = Get-ContentValue $Overrides $modelName ($modelName + '-v1')
        $modelId = [DqixIncrementalResourceIdentity]::Build('model', ('data/models/' + $modelName + '.nsbm'), '')
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'model' -SourcePath ('data/models/' + $modelName + '.nsbm') -ContentSHA256 (HashText $modelContent) -Bytes $modelContent.Length))
        $previewName = 'preview-' + $m
        $previewContent = Get-ContentValue $Overrides $previewName ($previewName + '-v1')
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath ('data/models/' + $modelName + '.nsbm') -ContainerChain 'preview' -ContentSHA256 (HashText $previewContent) -Bytes $previewContent.Length -DependsOn @($modelId)))
    }
    if ($AdditionalMembers -gt 0) {
        $extraContent = Get-ContentValue $Overrides 'extra-archive' 'extra-archive-v1'
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'archive' -SourcePath 'data/archives/extra.narc' -ContentSHA256 (HashText $extraContent) -Bytes $extraContent.Length))
        for ($j = 0; $j -lt $AdditionalMembers; $j++) {
            $memberName = 'extra-' + $j
            $memberContent = Get-ContentValue $Overrides $memberName ($memberName + '-v1')
            [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/archives/extra.narc' -ContainerChain ('member[' + $j + ']') -ContentSHA256 (HashText $memberContent) -Bytes $memberContent.Length))
        }
    }
    return $list.ToArray()
}

$processor = {
    param($input)
    $d = $input.Resource
    $out = New-Object DqixResourceOutput
    $artifact = New-Object DqixResourceArtifact
    $artifact.Path = 'artifact.bin'
    $bytes = New-Object byte[] 1024
    $seed = [Text.Encoding]::UTF8.GetBytes($d.Kind + '|' + $d.ContentSHA256)
    for ($i = 0; $i -lt 1024; $i++) { $bytes[$i] = $seed[$i % $seed.Length] }
    [IO.File]::WriteAllBytes((Join-Path $input.OutputDirectory 'artifact.bin'), $bytes)
    $out.Artifacts.Add($artifact)
    $out.Fields['Kind'] = $d.Kind
    return $out
}

function Invoke-Timed($Store, [DqixResourceDescriptor[]]$Descriptors, [hashtable]$Decoders, [hashtable]$Processors) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $result = Invoke-DqixIncrementalResourcePreparation -Store $Store -Resources $Descriptors -DecoderVersions $Decoders -ProcessorVersions $Processors -Processor $processor
    $clock.Stop()
    return [pscustomobject]@{
        Result = $result
        WallMilliseconds = [math]::Round($clock.Elapsed.TotalMilliseconds, 1)
        ApplyMilliseconds = [math]::Round($result.ElapsedMilliseconds, 1)
    }
}

$workRoot = Join-Path $env:TEMP ('dqix-resource-benchmark-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($workRoot)
try {
    $storeRoot = Join-Path $workRoot 'store'
    $store = New-DqixResourceStore -Root $storeRoot
    $decoders = @{ archive = 'd-archive-1'; texture = 'd-texture-1'; model = 'd-model-1'; preview = 'd-preview-1'; font = 'd-font-1'; symbol = 'd-symbol-1' }
    $processors = @{ archive = 'p-archive-1'; texture = 'p-texture-1'; model = 'p-model-1'; preview = 'p-preview-1'; font = 'p-font-1'; symbol = 'p-symbol-1' }
    $overrides = @{}
    $addedMembers = 0
    $rows = New-Object 'System.Collections.Generic.List[object]'

    function Measure-Scenario([string]$Name, [string]$Change, [hashtable]$Overrides, [int]$AdditionalMembers, [hashtable]$Decoders, [hashtable]$Processors) {
        $descriptors = Get-Descriptors $Overrides $AdditionalMembers
        $after = Invoke-Timed $store $descriptors $Decoders $Processors
        $baselineRoot = Join-Path $workRoot ('baseline-' + $Name)
        $baselineStore = New-DqixResourceStore -Root $baselineRoot
        $before = Invoke-Timed $baselineStore $descriptors $Decoders $Processors
        $incrementalManifest = [IO.File]::ReadAllBytes((Join-Path $storeRoot 'resource-manifest.json'))
        $freshManifest = [IO.File]::ReadAllBytes((Join-Path $baselineRoot 'resource-manifest.json'))
        $incrementalIndex = [IO.File]::ReadAllBytes((Join-Path $storeRoot 'resource-index.json'))
        $freshIndex = [IO.File]::ReadAllBytes((Join-Path $baselineRoot 'resource-index.json'))
        $reasonCounts = [ordered]@{}
        foreach ($entry in @($after.Result.Plan.Process)) {
            if (!$reasonCounts.Contains($entry.Reason)) { $reasonCounts[$entry.Reason] = 0 }
            $reasonCounts[$entry.Reason] = $reasonCounts[$entry.Reason] + 1
        }
        $row = [pscustomobject]@{
            Scenario = $Name
            Change = $Change
            TotalResources = $descriptors.Count
            BeforeProcessed = $before.Result.Processed.Count
            BeforeMilliseconds = $before.WallMilliseconds
            BeforeApplyMilliseconds = $before.ApplyMilliseconds
            AfterProcessed = $after.Result.Processed.Count
            AfterReused = $after.Result.Reused.Count
            AfterRemoved = $after.Result.Removed.Count
            AfterMilliseconds = $after.WallMilliseconds
            AfterApplyMilliseconds = $after.ApplyMilliseconds
            Reasons = $reasonCounts
            ManifestMatchesCleanFull = ([Convert]::ToBase64String($incrementalManifest) -ceq [Convert]::ToBase64String($freshManifest))
            IndexMatchesCleanFull = ([Convert]::ToBase64String($incrementalIndex) -ceq [Convert]::ToBase64String($freshIndex))
        }
        $script:rows.Add($row)
        Write-Host ("{0,-18} before {1,4} processed {2,8:N1} ms | after {3,4} processed {4,8:N1} ms | manifest-equal {5}" -f $Name, $row.BeforeProcessed, $row.BeforeMilliseconds, $row.AfterProcessed, $row.AfterMilliseconds, $row.ManifestMatchesCleanFull)
    }

    Measure-Scenario 'initial-full' 'no existing store; clean full preparation' $overrides $addedMembers $decoders $processors
    Measure-Scenario 'no-change' 'no resource, decoder or processor change' $overrides $addedMembers $decoders $processors
    $overrides['tex-0'] = 'tex-0-v2'
    Measure-Scenario 'one-texture' 'one texture content changed' $overrides $addedMembers $decoders $processors
    $decoders['texture'] = 'd-texture-2'
    Measure-Scenario 'texture-decoder' 'texture decoder version changed' $overrides $addedMembers $decoders $processors
    $overrides['model-0'] = 'model-0-v2'
    Measure-Scenario 'one-model' 'one model content changed' $overrides $addedMembers $decoders $processors
    $addedMembers = $ExtraMembers
    Measure-Scenario 'new-archive' 'new archive and ten descendants added' $overrides $addedMembers $decoders $processors

    # Unrelated viewer edit: the version helpers must return the same maps.
    $srcRoot = Join-Path $workRoot 'src'
    [void][IO.Directory]::CreateDirectory($srcRoot)
    $rootFiles = @('DqixNarc.cs', 'DqixAssetContainers.cs', 'DqixLzDecompressor.cs', 'DqixGpcVerifier.cs', 'DqixGp2Extractor.cs',
        'DqixArchiveExtraction.cs', 'DqixGraphics.cs', 'DqixTextureEvidence.cs', 'DqixModelGeometry.cs', 'DqixModelResources.cs',
        'DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs', 'DqixModelRaster.cs', 'DqixFonts.cs', 'DqixFontMaskExtractor.cs', 'DqixSymbols.cs',
        'DqixRomSymbolExtractor.cs', 'DqixTextureViewer.cs')
    foreach ($file in $rootFiles) { Copy-Item -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $repo $file) -PathType Leaf) { Join-Path $repo $file } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'src\DqixDesktop') -Recurse -File -Filter $file -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'data') -File -Filter $file -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $repo ('src\DqixDesktop\' + $file) } ) })) -Destination (Join-Path $srcRoot $file) }
    $prepDir = Join-Path $srcRoot 'src\DqixDesktop\Preparation'
    [void][IO.Directory]::CreateDirectory($prepDir)
    foreach ($file in @('TextureStage.cs', 'TwoDStage.cs', 'CandidateStage.cs', 'CandidateNitro.cs', 'FontsStage.cs', 'SymbolsStage.cs')) {
        Copy-Item -LiteralPath (Join-Path $repo ('src\DqixDesktop\Preparation\' + $file)) -Destination (Join-Path $prepDir $file)
    }
    $dvBefore = Get-DqixResourceDecoderVersions -Root $srcRoot
    $pvBefore = Get-DqixResourceProcessorVersions -Root $srcRoot
    [IO.File]::AppendAllText((Join-Path $srcRoot 'DqixTextureViewer.cs'), "`n// viewer-only edit")
    $dvAfter = Get-DqixResourceDecoderVersions -Root $srcRoot
    $pvAfter = Get-DqixResourceProcessorVersions -Root $srcRoot
    $viewerStable = $true
    foreach ($kind in @('archive', 'texture', 'model', 'preview', 'font', 'symbol')) {
        if ($dvBefore[$kind] -cne $dvAfter[$kind] -or $pvBefore[$kind] -cne $pvAfter[$kind]) { $viewerStable = $false }
    }
    Measure-Scenario 'unrelated-viewer' 'viewer-only edit; no resource version changed' $overrides $addedMembers $decoders $processors
    Measure-Scenario 'no-change-repeat' 'no resource, decoder or processor change after warm-up' $overrides $addedMembers $decoders $processors

    # ---- wired stages: the resource-store session used by each wired stage ----
    $stageTable = Get-Content -LiteralPath (Join-Path $repo 'data\dqix-preparation-stages.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    function Get-StageNames([string]$Stage) {
        $row = @($stageTable.Stages | Where-Object { $_.Name -ceq $Stage })[0]
        if ($null -eq $row) { throw "Stage table row missing: $Stage" }
        $names = @(@($row.Files) + @($row.Bodies) + @($row.Scripts) + @($row.Tools))
        return [pscustomobject]@{ Row = $row; Names = $names }
    }
    function Get-StageHashMap([string]$Stage) {
        $entry = Get-StageNames $Stage
        $map = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
        foreach ($name in $entry.Names) {
            $file = Join-Path $repo ($name -replace '/', '\')
            if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Declared stage file missing: $name" }
            $map[$name] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        }
        return [pscustomobject]@{ Map = $map; Entry = $entry }
    }
    function Clone-StageMap($Source) {
        $copy = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
        foreach ($pair in $Source.GetEnumerator()) { $copy[$pair.Key] = $pair.Value }
        return $copy
    }
    function Get-StageItems([string]$Stage, [hashtable]$Overrides, [bool]$AddOne) {
        $list = New-Object 'System.Collections.Generic.List[object]'
        $prefix = switch ($Stage) { 'textures' { 'UNPACKED/data/' } '2d' { 'TEXTURE_EXPORT/' } 'candidates' { 'TEXTURE_2D/' } 'library' { 'TEXTURE_METADATA/' } default { 'data/' } }
        $kind = switch ($Stage) { 'textures' { 'archive' } '2d' { 'texture' } 'candidates' { 'texture' } 'library' { 'texture' } default { 'texture' } }
        for ($i = 0; $i -lt 4; $i++) {
            $name = 'resource-' + $i
            $value = if ($Overrides.ContainsKey($name)) { [string]$Overrides[$name] } else { $name + '-v1' }
            $list.Add([pscustomobject]@{ Kind = $kind; Path = $prefix + $name; Chain = if ($Stage -eq '2d') { 'member[' + $i + ']' } else { '' }; Value = $value })
        }
        if ($Stage -eq 'textures') {
            for ($j = 0; $j -lt 2; $j++) {
                $name = 'texture-' + $j
                $value = if ($Overrides.ContainsKey($name)) { [string]$Overrides[$name] } else { $name + '-v1' }
                $list.Add([pscustomobject]@{ Kind = 'texture'; Path = $prefix + 'data/' + $name + '.bin'; Chain = ''; Value = $value })
            }
        }
        if ($AddOne) {
            $value = if ($Overrides.ContainsKey('new-resource')) { [string]$Overrides['new-resource'] } else { 'new-resource-v1' }
            $list.Add([pscustomobject]@{ Kind = $kind; Path = $prefix + 'new-resource'; Chain = if ($Stage -eq '2d') { 'member[99]' } else { '' }; Value = $value })
        }
        return $list.ToArray()
    }
    function Invoke-StageSessionRun([string]$Stage, [string]$BuildRoot, $HashMap, [object[]]$Items) {
        [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes($HashMap, $repo)
        $session = [Dqix.Preparation.DqixStageResourceSession]::Open($Stage, $BuildRoot, $false)
        try {
            $list = New-Object 'System.Collections.Generic.List[DqixResourceDescriptor]'
            foreach ($item in $Items) {
                $hash = HashText $item.Value
                [void]$list.Add($session.Describe($item.Kind, $item.Path, $item.Chain, $hash, [Text.Encoding]::UTF8.GetByteCount($item.Value)))
            }
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $plan = $session.Plan($list.ToArray())
            $processed = 0
            foreach ($entry in @($plan.Process)) {
                $bytes = New-Object byte[] 1024
                $seed = [Text.Encoding]::UTF8.GetBytes($entry.Kind + '|' + $entry.Resource.ContentSHA256)
                for ($i = 0; $i -lt 1024; $i++) { $bytes[$i] = $seed[$i % $seed.Length] }
                $out = New-Object DqixResourceOutput
                $artifact = New-Object DqixResourceArtifact
                $artifact.Path = 'artifact.bin'
                $out.Artifacts.Add($artifact)
                $out.Fields['Kind'] = $entry.Kind
                $artifacts = New-Object 'System.Collections.Generic.Dictionary[string,byte[]]' ([StringComparer]::Ordinal)
                $artifacts['artifact.bin'] = $bytes
                $session.RecordOutput($entry.Resource, $out, $artifacts)
                $processed++
            }
            $result = $session.Commit([Threading.CancellationToken]::None)
            $clock.Stop()
            if ($null -eq $result) { throw 'Wired stage session was disabled.' }
            return [pscustomobject]@{
                Result = $result
                ExpectedProcessed = $processed
                WallMilliseconds = [math]::Round($clock.Elapsed.TotalMilliseconds, 1)
            }
        } finally { $session.Dispose() }
    }
    function Assert-StageParity([string]$Stage, [string]$BuildRoot, $HashMap, [object[]]$Items, [string]$Name) {
        $freshBuild = Join-Path $workRoot ('stage-fresh-' + $Stage + '-' + $Name)
        [void](Invoke-StageSessionRun $Stage $freshBuild $HashMap $Items)
        $manifestNow = [IO.File]::ReadAllBytes((Join-Path $BuildRoot ('.prepared-resources\' + $Stage + '\resource-manifest.json')))
        $manifestFresh = [IO.File]::ReadAllBytes((Join-Path $freshBuild ('.prepared-resources\' + $Stage + '\resource-manifest.json')))
        $indexNow = [IO.File]::ReadAllBytes((Join-Path $BuildRoot ('.prepared-resources\' + $Stage + '\resource-index.json')))
        $indexFresh = [IO.File]::ReadAllBytes((Join-Path $freshBuild ('.prepared-resources\' + $Stage + '\resource-index.json')))
        return (([Convert]::ToBase64String($manifestNow) -ceq [Convert]::ToBase64String($manifestFresh)) -and ([Convert]::ToBase64String($indexNow) -ceq [Convert]::ToBase64String($indexFresh)))
    }
    $wiredRows = New-Object 'System.Collections.Generic.List[object]'
    foreach ($stage in @('textures', '2d', 'candidates', 'library')) {
        $hashInfo = Get-StageHashMap $stage
        $stageMap = $hashInfo.Map
        $declaredNames = @($hashInfo.Entry.Names)
        $declaredGui = ($declaredNames -contains 'DqixAllFilesBrowser.cs')
        $declaredViewer = ($declaredNames -contains 'DqixTextureViewer.cs')
        $buildRoot = Join-Path $workRoot ('stage-' + $stage)
        [void][IO.Directory]::CreateDirectory($buildRoot)
        $overrides = @{}
        $addOne = $false
        $currentMap = $stageMap
        $scenarioList = @(
            @{ Name = 'fresh'; Change = 'no existing stage store'; Kind = 'fresh' },
            @{ Name = 'no-change'; Change = 'no input, decoder or processor change'; Kind = 'same' },
            @{ Name = 'gui-only'; Change = 'GUI-only file edit; no declared stage dependency changed'; Kind = 'same' },
            @{ Name = 'viewer-only'; Change = 'viewer-only file edit; no declared stage dependency changed'; Kind = 'same' },
            @{ Name = 'decoder-change'; Change = 'stage decoder dependency hash changed'; Kind = 'decoder' },
            @{ Name = 'one-resource'; Change = 'one resource content changed'; Kind = 'one' },
            @{ Name = 'new-archive'; Change = 'one new resource added'; Kind = 'new' }
        )
        foreach ($scenario in $scenarioList) {
            switch ($scenario.Kind) {
                'decoder' { $changed = Clone-StageMap $currentMap; $target = @($declaredNames | Where-Object { $_ -notmatch '^src/' -and $_ -notmatch '\.ps1$' })[0]; $changed[$target] = HashText ('changed-decoder:' + $target); $currentMap = $changed }
                'one' { $overrides['resource-0'] = 'resource-0-v2' }
                'new' { $addOne = $true }
            }
            $items = Get-StageItems $stage $overrides $addOne
            $before = @((Join-Path $buildRoot ('.prepared-resources\' + $stage + '\resource-manifest.json')) | Where-Object { Test-Path -LiteralPath $_ })
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $run = Invoke-StageSessionRun $stage $buildRoot $currentMap $items
            $clock.Stop()
            $parity = Assert-StageParity $stage $buildRoot $currentMap $items $scenario.Name
            $wiredRows.Add([pscustomobject]@{
                Stage = $stage
                Scenario = $scenario.Name
                Change = $scenario.Change
                Processed = $run.Result.Processed.Count
                Reused = $run.Result.Reused.Count
                TotalResources = $items.Count
                WallMilliseconds = [math]::Round($clock.Elapsed.TotalMilliseconds, 1)
                GuiFileDeclared = $declaredGui
                ViewerFileDeclared = $declaredViewer
                ManifestAndIndexMatchCleanFull = $parity
            })
            Write-Host ("wired {0,-10} {1,-15} processed {2,2} reused {3,2} wall {4,7:N1} ms" -f $stage, $scenario.Name, $run.Result.Processed.Count, $run.Result.Reused.Count, $clock.Elapsed.TotalMilliseconds)
            if ($scenario.Kind -eq 'decoder') { $target = $null }
        }
    }
    [Dqix.Preparation.DqixStageResourceSession]::ClearDependencyHashes()

    $objectCount = @(Get-ChildItem -LiteralPath (Join-Path $storeRoot 'objects') -File).Count
    $summary = [ordered]@{
        SchemaVersion = 2
        Kind = 'dqix-resource-incremental-benchmark'
        Date = '2026-12-18'
        Source = 'synthetic resource store and wired stage resource sessions; deterministic 1024-byte artifact per resource'
        ResourceCountRequested = $ResourceCount
        Textures = $textureCount
        Models = $modelCount
        Previews = $previewCount
        Archives = $archiveCount
        ExtraArchiveMembers = $ExtraMembers
        ObjectCount = $objectCount
        ViewerEditChangedVersions = (-not $viewerStable)
        Scenarios = $rows.ToArray()
        WiredStages = $wiredRows.ToArray()
    }
    $json = $summary | ConvertTo-Json -Depth 8
    if ($OutputPath) {
        $dir = Split-Path -Parent $OutputPath
        if ($dir) { [void][IO.Directory]::CreateDirectory($dir) }
        [IO.File]::WriteAllText($OutputPath, $json + "`n", (New-Object Text.UTF8Encoding($false)))
        Write-Host ("Benchmark JSON written: " + $OutputPath)
    } else {
        Write-Host $json
    }
} finally {
    if (Test-Path -LiteralPath $workRoot) { Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue }
}
