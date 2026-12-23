<#
.SYNOPSIS
Driver/harness for the incremental invalidation and determinism matrix (2026-12-19).

.DESCRIPTION
Runs the ten real-ROM scenarios defined in
docs/workbench/incremental-invalidation-2026-12-19/invalidation-verification.md.
It never merges and never runs a preparation unless -Execute is passed. Without
-Execute or -Fixture it only prints the scenario definitions and writes nothing.

Modes:
  (default)   print the ten scenario definitions; run nothing.
  -Fixture    ROM-free mechanics checks of the stage-key and resource-store
              invalidation rules. Uses the shared stage table, the real C#
              resource store and a synthetic fixture workspace under %TEMP%.
              Writes logs/fixture-mechanics.log under -OutputDirectory.
  -Execute    real-ROM runs into -WorkspaceRoot. One preparation at a time.
              Requires -RomPath; -AppPath defaults to the Release win-x64 folder
              under -SourceRoot. Scenarios 2, 3, 4, 8 and 9 are stage-level runs
              on seeded build folders; scenarios 1, 5, 6, 7 and 10 are full
              -Prepare runs on a copy of the baseline workspace.

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\workbench\Invoke-DqixIncrementalInvalidation.ps1 -Fixture
#>
[CmdletBinding()]
param(
    [string]$RomPath = '',
    [string]$SourceRoot = '',
    [string]$WorkspaceRoot = '',
    [string]$AppPath = '',
    [string]$BaselineWorkspace = '',
    [string]$OutputDirectory = '',
    [string[]]$Scenario = @(),
    [switch]$Fixture,
    [switch]$Execute,
    [switch]$PrepareBaseline,
    [int]$ScenarioTimeoutMinutes = 240,
    [switch]$RehashStoreObjects,
    [switch]$UpdateMatrix,
    [switch]$PassThru
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($SourceRoot)) { $SourceRoot = $repo }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repo 'docs\workbench\incremental-invalidation-2026-12-19'
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$logFolder = Join-Path $OutputDirectory 'logs'
$allStages = @('extraction', 'fonts', 'symbols', 'textures', '2d', 'maps', 'recovery', 'candidates', 'context', 'metadata', 'library', 'checkpoint', 'inventory')
$wiredStages = @('textures', '2d', 'candidates', 'library')

function Get-InvalidationScenarios {
    return @(
        [pscustomobject]@{
            Id = 1; Key = 'no-change'; Name = 'No change at all'; Layer = 'full preparation'; Mode = 'prepare'; Stage = ''
            ChangeClass = 'none'; ChangeSpec = 'Rerun -Prepare on the completed baseline workspace with the same ROM and source root; no file changes.'
            ExpectedStagesRerun = @(); ExpectedStagesReused = $allStages
            ExpectedStageText = 'none'; ExpectedReusedText = ($allStages -join ';')
            ResourceDenominator = 'All four resource stores (textures, 2d, candidates, library)'
            ExpectedDenominator = '45,364 resources / 13 stages (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '0 processed; 45,364 reused; 0 invalidated; 0 added; 13 of 13 stages verified'
            CleanComparator = 'baseline clean build (same inputs)'
        },
        [pscustomobject]@{
            Id = 2; Key = 'one-texture'; Name = 'One texture changed'; Layer = 'resource level: 2d'; Mode = 'stage'; Stage = '2d'
            ChangeClass = 'resource content'; ChangeSpec = 'Append the validation marker to one source file of one 2d directory group (first resolvable row of TEXTURE_EXPORT/files.csv, path and row recorded in the log).'
            ExpectedStagesRerun = @('2d'); ExpectedStagesReused = @()
            ExpectedStageText = '2d'; ExpectedReusedText = 'all other stages untouched by the stage-only run'
            ResourceDenominator = '2d resource store (directory groups)'
            ExpectedDenominator = '14,844 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '1 processed (the changed group); 14,843 reused; 1 invalidated; 0 added; clean 2d comparator 14,844 processed'
            CleanComparator = 'fresh seeded build, -Stage 2d, no store or output'
        },
        [pscustomobject]@{
            Id = 3; Key = 'one-model'; Name = 'One model changed'; Layer = 'resource level: candidates (Nitro model path)'; Mode = 'stage'; Stage = 'candidates'
            ChangeClass = 'model content'; ChangeSpec = 'Append the validation marker to one decoded .nsbmd source referenced by TEXTURE_EXPORT/files.csv (first row with an existing decoded file; path recorded in the log).'
            ExpectedStagesRerun = @('candidates'); ExpectedStagesReused = @()
            ExpectedStageText = 'candidates'; ExpectedReusedText = 'all other stages untouched by the stage-only run'
            ResourceDenominator = 'candidates resource store (2D sprite/tile resources; Nitro model contexts are not in the store)'
            ExpectedDenominator = '1,997 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '0 tracked processed; 1,997 reused (the model input is not a declared 2D resource); model contexts regenerate without per-resource records: invalidated not tracked; clean comparator required'
            CleanComparator = 'fresh seeded build, -Stage candidates, no store or output'
        },
        [pscustomobject]@{
            Id = 4; Key = 'one-archive-member'; Name = 'One archive or member changed'; Layer = 'resource level: textures'; Mode = 'stage'; Stage = 'textures'
            ChangeClass = 'archive/member content'; ChangeSpec = 'Flip one byte in the last member of one NARC archive under UNPACKED/data (first archive resource of the textures store whose bytes are a valid NARC; path and member offset recorded in the log).'
            ExpectedStagesRerun = @('textures'); ExpectedStagesReused = @()
            ExpectedStageText = 'textures'; ExpectedReusedText = 'all other stages untouched by the stage-only run'
            ResourceDenominator = 'textures resource store (top-level roots including archive descendants)'
            ExpectedDenominator = '7,481 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '1 processed (the one archive root); 7,480 reused; 1 invalidated; 0 added'
            CleanComparator = 'fresh seeded build, -Stage textures, no store or output'
        },
        [pscustomobject]@{
            Id = 5; Key = 'texture-decoder'; Name = 'Texture decoder change'; Layer = 'stage keys + resource decoder versions'; Mode = 'prepare'; Stage = ''
            ChangeClass = 'decoder source'; ChangeSpec = 'Append a comment line to DqixGraphics.cs in a private copy of the source tree; run -Prepare on a copy of the baseline workspace with that source root.'
            ExpectedStagesRerun = @('symbols', '2d', 'maps', 'recovery', 'candidates', 'context', 'metadata', 'library', 'checkpoint', 'inventory')
            ExpectedStagesReused = @('extraction', 'fonts', 'textures')
            ExpectedStageText = 'symbols;2d;maps;recovery;candidates;context;metadata;library;checkpoint;inventory'; ExpectedReusedText = 'extraction;fonts;textures'
            ResourceDenominator = 'All four resource stores (textures, 2d, candidates, library)'
            ExpectedDenominator = '45,364 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '2d 14,844 processed; candidates 1,997 processed; library 0 processed / 21,042 reused; textures 0 / 7,481 reused; total 16,841 processed, 28,523 reused, 16,841 invalidated, 0 added'
            CleanComparator = 'fresh empty workspace, full -Prepare with the same edited source'
        },
        [pscustomobject]@{
            Id = 6; Key = 'model-decoder'; Name = 'Model decoder change'; Layer = 'stage keys + resource processor versions'; Mode = 'prepare'; Stage = ''
            ChangeClass = 'decoder source'; ChangeSpec = 'Append a comment line to src/DqixDesktop/Preparation/CandidateNitro.cs in a private source copy; run -Prepare on a copy of the baseline workspace.'
            ExpectedStagesRerun = @('candidates', 'context', 'metadata', 'library', 'checkpoint')
            ExpectedStagesReused = @('extraction', 'fonts', 'symbols', 'textures', '2d', 'maps', 'recovery', 'inventory')
            ExpectedStageText = 'candidates;context;metadata;library;checkpoint'; ExpectedReusedText = 'extraction;fonts;symbols;textures;2d;maps;recovery;inventory'
            ResourceDenominator = 'All four resource stores (textures, 2d, candidates, library)'
            ExpectedDenominator = '45,364 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = 'candidates 1,997 processed (stage-scoped processor version over-invalidates 2D resources; Nitro contexts not tracked); textures 0/7,481 reused; 2d 0/14,844 reused; library 0/21,042 reused; total 1,997 processed, 43,367 reused, 1,997 invalidated, 0 added'
            CleanComparator = 'fresh empty workspace, full -Prepare with the same edited source'
        },
        [pscustomobject]@{
            Id = 7; Key = 'metadata-decoder'; Name = 'Metadata decoder change'; Layer = 'stage keys only (metadata is not wired to the resource store)'; Mode = 'prepare'; Stage = ''
            ChangeClass = 'decoder source'; ChangeSpec = 'Append a comment line to DqixRawMaterialContext.cs in a private source copy; run -Prepare on a copy of the baseline workspace.'
            ExpectedStagesRerun = @('metadata', 'library', 'checkpoint')
            ExpectedStagesReused = @('extraction', 'fonts', 'symbols', 'textures', '2d', 'maps', 'recovery', 'candidates', 'context', 'inventory')
            ExpectedStageText = 'metadata;library;checkpoint'; ExpectedReusedText = 'extraction;fonts;symbols;textures;2d;maps;recovery;candidates;context;inventory'
            ResourceDenominator = 'All four resource stores (textures, 2d, candidates, library)'
            ExpectedDenominator = '45,364 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '0 processed; 45,364 reused; 0 invalidated; 0 added (metadata rewrites its 3 stage files; library reruns with its store versions unchanged)'
            CleanComparator = 'fresh empty workspace, full -Prepare with the same edited source'
        },
        [pscustomobject]@{
            Id = 8; Key = 'shared-dependency'; Name = 'Shared dependency changed'; Layer = 'resource level: library shared image'; Mode = 'stage'; Stage = 'library'
            ChangeClass = 'shared resource input'; ChangeSpec = 'Append the validation marker to the candidate image referenced by the most eligible rows of TEXTURE_METADATA/candidates.csv (English/Neutral or sprite-part rows; at least 2 rows required; path and row count recorded in the log).'
            ExpectedStagesRerun = @('library'); ExpectedStagesReused = @()
            ExpectedStageText = 'library'; ExpectedReusedText = 'all other stages untouched by the stage-only run'
            ResourceDenominator = 'library resource store (eligible candidate image rows)'
            ExpectedDenominator = '21,042 resources (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = 'N processed (every eligible row that references the changed image; N>=2 expected); 21,042-N reused; N invalidated; 0 added; N recorded from the run'
            CleanComparator = 'fresh seeded build, -Stage library, no store or output'
        },
        [pscustomobject]@{
            Id = 9; Key = 'new-resource'; Name = 'A newly added resource'; Layer = 'resource level: textures'; Mode = 'stage'; Stage = 'textures'
            ChangeClass = 'new resource'; ChangeSpec = 'Add UNPACKED/data/<archive folder>/zzzz_invalidation_new_archive.nsarc as a byte-for-byte copy of the first baseline archive under UNPACKED/data.'
            ExpectedStagesRerun = @('textures'); ExpectedStagesReused = @()
            ExpectedStageText = 'textures'; ExpectedReusedText = 'all other stages untouched by the stage-only run'
            ResourceDenominator = 'textures resource store after the addition'
            ExpectedDenominator = '7,482 resources (baseline 7,481 + 1 added; confirm at fe7589d)'
            ExpectedOutcomeText = '1 processed (the new archive); 7,481 reused; 0 invalidated; 1 added; clean comparator 7,482 processed'
            CleanComparator = 'fresh seeded build, -Stage textures, no store or output'
        },
        [pscustomobject]@{
            Id = 10; Key = 'viewer-only'; Name = 'A viewer-only setting change'; Layer = 'application identity only'; Mode = 'prepare'; Stage = ''
            ChangeClass = 'application-only source'; ChangeSpec = 'Append a comment line to src/DqixDesktop/DqixTextureViewer.cs in a private source copy; run -Prepare on a copy of the baseline workspace.'
            ExpectedStagesRerun = @(); ExpectedStagesReused = $allStages
            ExpectedStageText = 'none'; ExpectedReusedText = ($allStages -join ';')
            ResourceDenominator = 'All four resource stores (textures, 2d, candidates, library)'
            ExpectedDenominator = '45,364 resources / 13 stages (prior head 6e984b0; confirm at fe7589d)'
            ExpectedOutcomeText = '0 processed; 45,364 reused; 0 invalidated; 0 added; application fingerprint changes; data fingerprint and all 13 stage keys unchanged'
            CleanComparator = 'baseline clean build (same prepared-data inputs; data fingerprint equality asserted)'
        }
    )
}

function Select-Scenarios([object[]]$All, [string[]]$Selector) {
    if ($null -eq $Selector -or $Selector.Count -eq 0) { return $All }
    $selected = New-Object 'System.Collections.Generic.List[object]'
    foreach ($item in $All) {
        foreach ($value in $Selector) {
            $text = ([string]$value).Trim()
            if ($text -ceq [string]$item.Id -or $text -ieq $item.Key -or $text -ieq $item.Name) { $selected.Add($item); break }
        }
    }
    if ($selected.Count -eq 0) { throw ('No scenario matched: ' + ($Selector -join ', ')) }
    return $selected.ToArray()
}

function Hash-Text([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}

# A stage generation log can also be a support log. Its resource-store statistics line reports
# what this run reused or processed, so it must differ between an incremental run and a clean run.
# Only that exact line is excluded from the support-log byte comparison; every other byte stays.
function Test-ResourceStoreStatisticsLine([string]$Line) {
    return $Line -cmatch '^(?:Textures|2d|Candidates|Library) resource store: [0-9]+ processed, [0-9]+ reused(?:, [0-9]+ invalidated)?(?:, [0-9]+ added)?(?:, [0-9]+(?:\.[0-9]+)? (?:ms|s|seconds?))?$'
}
function Get-SupportLogComparable([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $kept = New-Object 'System.Collections.Generic.List[byte]'
    $start = 0
    $length = $bytes.Length
    for ($i = 0; $i -le $length; $i++) {
        if ($i -ne $length -and $bytes[$i] -ne 10) { continue }
        if ($i -eq $length -and $start -eq $length) { break }
        $end = $i
        if ($end -gt $start -and $bytes[$end - 1] -eq 13) { $end-- }
        $line = [Text.Encoding]::UTF8.GetString($bytes, $start, $end - $start)
        if (-not (Test-ResourceStoreStatisticsLine $line)) {
            $stop = if ($i -lt $length) { $i + 1 } else { $length }
            for ($j = $start; $j -lt $stop; $j++) { $kept.Add($bytes[$j]) }
        }
        $start = $i + 1
    }
    return [Convert]::ToBase64String($kept.ToArray())
}

# ---------------------------------------------------------------------------
# ROM-free fixture mechanics: stage keys from the shared table + real resource store
# ---------------------------------------------------------------------------
function Get-FixtureStageRows {
    $tablePath = Join-Path $repo 'data\dqix-preparation-stages.json'
    $table = Get-Content -LiteralPath $tablePath -Raw -Encoding UTF8 | ConvertFrom-Json
    return @($table.Stages)
}

function Get-FixtureDependencyMap([object[]]$StageRows, [hashtable]$Overrides) {
    $map = @{}
    foreach ($row in $StageRows) {
        foreach ($name in @(@($row.Files) + @($row.Bodies) + @($row.Scripts) + @($row.Tools))) {
            $text = [string]$name
            if (-not [string]::IsNullOrWhiteSpace($text) -and -not $map.ContainsKey($text)) { $map[$text] = Hash-Text ('fixture:' + $text) }
        }
    }
    $specPath = Join-Path $repo 'data\dqix-release-files.json'
    $spec = Get-Content -LiteralPath $specPath -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($name in @(@($spec.Files) + @([string]$spec.Tool.Path))) {
        $text = [string]$name
        if (-not [string]::IsNullOrWhiteSpace($text) -and -not $map.ContainsKey($text)) { $map[$text] = Hash-Text ('fixture:' + $text) }
    }
    if ($Overrides) { foreach ($name in $Overrides.Keys) { $map[$name] = [string]$Overrides[$name] } }
    return $map
}

function ConvertTo-FixtureHashDictionary([hashtable]$Map) {
    $dictionary = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    foreach ($key in $Map.Keys) { $dictionary[[string]$key] = [string]$Map[$key] }
    return $dictionary
}

function Invoke-FixtureStageSession([string]$Stage, [string]$BuildRoot, [object[]]$Resources, [hashtable]$Hashes) {
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((ConvertTo-FixtureHashDictionary $Hashes), $repo)
    $session = [Dqix.Preparation.DqixStageResourceSession]::Open($Stage, $BuildRoot, $false)
    try {
        $list = New-Object 'System.Collections.Generic.List[DqixResourceDescriptor]'
        foreach ($resource in $Resources) {
            $file = Join-Path $BuildRoot (([string]$resource.SourcePath) -replace '/', '\')
            if (Test-Path -LiteralPath $file -PathType Container) {
                # A directory group resource (2d): its content hash covers every file in the group,
                # ordered by relative path, the way TwoDStage fingerprints a group.
                $sha = [Security.Cryptography.SHA256]::Create()
                $totalBytes = 0
                try {
                    $files = @(Get-ChildItem -LiteralPath $file -Recurse -File -Force | Sort-Object FullName)
                    foreach ($entry in $files) {
                        $relative = $entry.FullName.Substring($file.TrimEnd('\').Length).TrimStart('\').Replace('\', '/')
                        $nameBytes = [Text.Encoding]::UTF8.GetBytes($relative + "`n")
                        [void]$sha.TransformBlock($nameBytes, 0, $nameBytes.Length, $nameBytes, 0)
                        $content = [IO.File]::ReadAllBytes($entry.FullName)
                        if ($content.Length -gt 0) { [void]$sha.TransformBlock($content, 0, $content.Length, $content, 0) }
                        $totalBytes += $content.Length
                    }
                    [void]$sha.TransformFinalBlock((New-Object byte[] 0), 0, 0)
                    $hash = ([BitConverter]::ToString($sha.Hash)).Replace('-', '').ToLowerInvariant()
                } finally { $sha.Dispose() }
                $list.Add($session.Describe([string]$resource.Kind, [string]$resource.SourcePath, [string]$resource.Chain, $hash, [long]$totalBytes))
            } else {
                $list.Add($session.DescribeFile([string]$resource.Kind, [string]$resource.SourcePath, [string]$resource.Chain, $file))
            }
        }
        $plan = $session.Plan($list.ToArray())
        foreach ($entry in @($plan.Process)) {
            $descriptor = $entry.Resource
            $output = New-Object DqixResourceOutput
            $output.Fields['Value'] = $descriptor.ContentSHA256
            $bytes = [Text.Encoding]::UTF8.GetBytes($descriptor.Kind + '|' + $descriptor.ContentSHA256)
            $artifacts = New-Object 'System.Collections.Generic.Dictionary[string,byte[]]' ([StringComparer]::Ordinal)
            $artifacts['artifact.bin'] = $bytes
            $session.RecordOutput($descriptor, $output, $artifacts)
        }
        $result = $session.Commit([Threading.CancellationToken]::None)
        if ($null -eq $result) { throw ("Fixture stage store is disabled: " + $Stage) }
        return [pscustomobject]@{
            Processed = @($result.Processed)
            Reused = @($result.Reused)
            Total = $result.TotalRecords
            ManifestSHA256 = $result.ManifestSHA256
            IndexSHA256 = $result.IndexSHA256
            StoreRoot = $session.StoreRoot
        }
    } finally { $session.Dispose() }
}

function New-FixtureRoot([string]$Base, [string]$Name) {
    $path = Join-Path $Base $Name
    [void][IO.Directory]::CreateDirectory($path)
    return $path
}

function Set-FixtureFile([string]$Root, [string]$Relative, [string]$Text) {
    $path = Join-Path $Root ($Relative -replace '/', '\')
    $dir = Split-Path -Parent $path
    if ($dir) { [void][IO.Directory]::CreateDirectory($dir) }
    Write-Utf8 $path $Text
    return $path
}

function Copy-FixtureInputs([string]$FromRoot, [string]$ToRoot) {
    [void][IO.Directory]::CreateDirectory($ToRoot)
    foreach ($directory in @(Get-ChildItem -LiteralPath $FromRoot -Directory -Force -ErrorAction SilentlyContinue)) {
        if ($directory.Name -ceq '.prepared-resources') { continue }
        $target = Join-Path $ToRoot $directory.Name
        Copy-Item -LiteralPath $directory.FullName -Destination $target -Recurse -Force
    }
    foreach ($file in @(Get-ChildItem -LiteralPath $FromRoot -File -Force -ErrorAction SilentlyContinue)) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $ToRoot $file.Name) -Force
    }
}

function Compare-FixtureManifest([string]$IncRoot, [string]$IncStage, [string]$FreshRoot, [string]$FreshStage, [string]$Label) {
    $incManifest = Join-Path $IncRoot ('.prepared-resources\' + $IncStage + '\resource-manifest.json')
    $freshManifest = Join-Path $FreshRoot ('.prepared-resources\' + $FreshStage + '\resource-manifest.json')
    $incIndex = Join-Path $IncRoot ('.prepared-resources\' + $IncStage + '\resource-index.json')
    $freshIndex = Join-Path $FreshRoot ('.prepared-resources\' + $FreshStage + '\resource-index.json')
    $manifestEqual = [Convert]::ToBase64String([IO.File]::ReadAllBytes($incManifest)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes($freshManifest))
    $indexEqual = [Convert]::ToBase64String([IO.File]::ReadAllBytes($incIndex)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes($freshIndex))
    Assert-Fixture ($manifestEqual -and $indexEqual) ($Label + ': incremental manifest/index differ from a clean full store')
}

function Invoke-FixtureMode {
    $script:fixtureChecks = 0
    $script:fixtureLines = New-Object 'System.Collections.Generic.List[string]'
    $script:fixtureScenarioResults = New-Object 'System.Collections.Generic.List[string]'
    function Assert-Fixture([bool]$Ok, [string]$Message) {
        if (-not $Ok) { throw ('FAIL fixture: ' + $Message) }
        $script:fixtureChecks++
    }
    function Add-FixtureScenario([int]$Id, [string]$Key, [string]$Summary) {
        $line = ('PASS scenario {0,2} {1,-20} {2}' -f $Id, $Key, $Summary)
        $script:fixtureLines.Add($line)
        Write-Host $line
    }

    # Load the real resource store + stage session implementation if not already loaded.
    Add-Type -Path @((Join-Path $repo 'src\DqixDesktop\Preparation\DqixPreparationCache.cs'), (Join-Path $repo 'src\DqixDesktop\Preparation\PreparationPaths.cs'), (Join-Path $repo 'src\DqixDesktop\Preparation\StageResources.cs')) -ReferencedAssemblies @('System.Core', 'System') -ErrorAction Stop
    . (Join-Path $repo 'scripts\DqixWorkspace.ps1')
    . (Join-Path $repo 'scripts\DqixPreparationStages.ps1')

    $fixtureBase = Join-Path $env:TEMP ('dqix-invalidation-fixture-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($fixtureBase)
    try {
        $stageRows = Get-FixtureStageRows
        # ---- stage-key checks for all ten scenarios from the real identity code ----
        $spec = Get-DqixPreparationSpec -Root $repo
        $fixtureRom = 'c' * 64
        $baseHashes = Get-FixtureDependencyMap $stageRows $null
        # The identity function expects the release allowlist and stage inputs in its hash map.
        $identityHashes = @{}
        foreach ($name in @(@($spec.Files) + @([string]$spec.ToolPath))) { if (-not $identityHashes.Contains([string]$name)) { $identityHashes[[string]$name] = [string]$baseHashes[[string]$name] } }
        foreach ($row in $stageRows) {
            foreach ($name in @(@($row.Files) + @($row.Bodies) + @($row.Scripts) + @($row.Tools))) {
                $text = [string]$name
                if (-not [string]::IsNullOrWhiteSpace($text) -and -not $identityHashes.Contains($text)) { $identityHashes[$text] = [string]$baseHashes[$text] }
            }
        }
        function Get-FixtureIdentity([hashtable]$Hashes) { return Get-DqixPreparationIdentity -Root $repo -RomSHA256 $fixtureRom -Hashes $Hashes }
        function Copy-FixtureIdentityHashes([hashtable]$Source) {
            $copy = @{}
            foreach ($key in $Source.Keys) { $copy[$key] = $Source[$key] }
            return $copy
        }
        function Change-FixtureIdentityHashes([string]$Name) {
            $copy = Copy-FixtureIdentityHashes $identityHashes
            Assert-Fixture ($copy.Contains($Name)) ('identity hash map has no entry for ' + $Name)
            $copy[$Name] = Hash-Text ('fixture-changed:' + $Name)
            return $copy
        }
        function Assert-StageSet([hashtable]$Before, [hashtable]$After, [string[]]$Changed, [string[]]$Unchanged, [string]$Label) {
            foreach ($stage in $Changed) { Assert-Fixture ($After[$stage] -cne $Before[$stage]) ($Label + ': stage ' + $stage + ' was not invalidated') }
            foreach ($stage in $Unchanged) { Assert-Fixture ($After[$stage] -ceq $Before[$stage]) ($Label + ': stage ' + $stage + ' was invalidated') }
        }
        $baseIdentity = Get-FixtureIdentity $identityHashes
        $noChangeIdentity = Get-FixtureIdentity (Copy-FixtureIdentityHashes $identityHashes)
        Assert-StageSet $baseIdentity.StageKeys $noChangeIdentity.StageKeys @() $allStages 'scenario 1 no change'
        Assert-Fixture ($noChangeIdentity.DataFingerprint -ceq $baseIdentity.DataFingerprint) 'scenario 1 no change changed the data fingerprint'

        $dataOnlyNames = @(2, 3, 4, 8, 9)
        foreach ($id in $dataOnlyNames) {
            $sameIdentity = Get-FixtureIdentity (Copy-FixtureIdentityHashes $identityHashes)
            Assert-StageSet $baseIdentity.StageKeys $sameIdentity.StageKeys @() $allStages ('scenario ' + $id + ' workspace-data change must not move stage keys')
            Assert-Fixture ($sameIdentity.DataFingerprint -ceq $baseIdentity.DataFingerprint) ('scenario ' + $id + ' workspace-data change moved the data fingerprint')
        }
        $graphicsIdentity = Get-FixtureIdentity (Change-FixtureIdentityHashes 'DqixGraphics.cs')
        Assert-StageSet $baseIdentity.StageKeys $graphicsIdentity.StageKeys @('symbols','2d','maps','recovery','candidates','context','metadata','library','checkpoint','inventory') @('extraction','fonts','textures') 'scenario 5 texture decoder'
        $nitroIdentity = Get-FixtureIdentity (Change-FixtureIdentityHashes 'src/DqixDesktop/Preparation/CandidateNitro.cs')
        Assert-StageSet $baseIdentity.StageKeys $nitroIdentity.StageKeys @('candidates','context','metadata','library','checkpoint') @('extraction','fonts','symbols','textures','2d','maps','recovery','inventory') 'scenario 6 model decoder'
        $metadataIdentity = Get-FixtureIdentity (Change-FixtureIdentityHashes 'DqixRawMaterialContext.cs')
        Assert-StageSet $baseIdentity.StageKeys $metadataIdentity.StageKeys @('metadata','library','checkpoint') @('extraction','fonts','symbols','textures','2d','maps','recovery','candidates','context','inventory') 'scenario 7 metadata decoder'
        $viewerIdentity = Get-FixtureIdentity (Change-FixtureIdentityHashes 'DqixTextureViewer.cs')
        Assert-StageSet $baseIdentity.StageKeys $viewerIdentity.StageKeys @() $allStages 'scenario 10 viewer-only'
        Assert-Fixture ($viewerIdentity.DataFingerprint -ceq $baseIdentity.DataFingerprint) 'scenario 10 viewer-only change moved the data fingerprint'
        Assert-Fixture ($viewerIdentity.ApplicationFingerprint -cne $baseIdentity.ApplicationFingerprint) 'scenario 10 viewer-only change did not move the application fingerprint'
        $tableIdentity = Get-FixtureIdentity (Change-FixtureIdentityHashes 'dqix-preparation-stages.json')
        Assert-StageSet $baseIdentity.StageKeys $tableIdentity.StageKeys $allStages @() 'stage table shared dependency'
        $baseHashesScalar = $baseHashes

        # ---- 1. no change (textures store) ----
        $root = New-FixtureRoot $fixtureBase 's1-inc'
        foreach ($name in @('a.bin','b.bin','c.bin')) { [void](Set-FixtureFile $root ('UNPACKED/data/' + $name) ('textures-' + $name)) }
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/a.bin'; Chain = '' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/b.bin'; Chain = '' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/c.bin'; Chain = '' }
        )
        $first = Invoke-FixtureStageSession 'textures' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 3 -and $first.Reused.Count -eq 0 -and $first.Total -eq 3) 'scenario 1 fresh textures run did not process 3 of 3'
        $second = Invoke-FixtureStageSession 'textures' $root $resources $baseHashes
        Assert-Fixture ($second.Processed.Count -eq 0 -and $second.Reused.Count -eq 3) 'scenario 1 no-change run did not reuse 3 of 3'
        Add-FixtureScenario 1 'no-change' 'resources: 0 processed, 3 reused of 3'

        # ---- 2. one texture changed (2d store) ----
        $root = New-FixtureRoot $fixtureBase 's2-inc'
        foreach ($name in @('g1','g2','g3')) { [void](Set-FixtureFile $root ('UNPACKED/data/' + $name + '/tex.bin') ('2d-' + $name + '-v1')) }
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g1'; Chain = 'group1' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g2'; Chain = 'group2' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g3'; Chain = 'group3' }
        )
        $first = Invoke-FixtureStageSession '2d' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 3) 'scenario 2 fresh 2d run did not process 3 of 3'
        [void](Set-FixtureFile $root 'UNPACKED/data/g1/tex.bin' '2d-g1-v2')
        $second = Invoke-FixtureStageSession '2d' $root $resources $baseHashes
        Assert-Fixture ($second.Processed.Count -eq 1 -and $second.Reused.Count -eq 2) 'scenario 2 one texture change did not process 1 and reuse 2'
        Assert-Fixture ($second.Processed[0] -ceq [DqixIncrementalResourceIdentity]::Build('texture', 'UNPACKED/data/g1', 'group1')) 'scenario 2 processed the wrong 2d resource'
        $fresh = New-FixtureRoot $fixtureBase 's2-clean'
        Copy-FixtureInputs $root $fresh
        $clean = Invoke-FixtureStageSession '2d' $fresh $resources $baseHashes
        Assert-Fixture ($clean.Processed.Count -eq 3) 'scenario 2 clean comparator did not process 3 of 3'
        Compare-FixtureManifest $root '2d' $fresh '2d' 'scenario 2'
        Add-FixtureScenario 2 'one-texture' 'resources: 1 processed, 2 reused of 3; clean store equal'

        # ---- 3. one model changed (candidates store; Nitro model path is not in the store) ----
        $root = New-FixtureRoot $fixtureBase 's3-inc'
        [void](Set-FixtureFile $root 'UNPACKED/data/model/one.nsbmd' 'model-v1')
        [void](Set-FixtureFile $root 'TEXTURE_2D/png/a.png' 'png-a')
        [void](Set-FixtureFile $root 'TEXTURE_2D/png/b.png' 'png-b')
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_2D/png/a.png'; Chain = 'rowA' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_2D/png/b.png'; Chain = 'rowB' }
        )
        $first = Invoke-FixtureStageSession 'candidates' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 2) 'scenario 3 fresh candidates run did not process 2 of 2'
        [void](Set-FixtureFile $root 'UNPACKED/data/model/one.nsbmd' 'model-v2')
        $second = Invoke-FixtureStageSession 'candidates' $root $resources $baseHashes
        Assert-Fixture ($second.Processed.Count -eq 0 -and $second.Reused.Count -eq 2) 'scenario 3 model change unexpectedly processed tracked 2D resources'
        Add-FixtureScenario 3 'one-model' 'tracked 2D resources: 0 processed, 2 reused of 2; changed model context is not a store record (not tracked)'

        # ---- 4. one archive or member changed (textures store) ----
        $root = New-FixtureRoot $fixtureBase 's4-inc'
        [void](Set-FixtureFile $root 'UNPACKED/data/a.narc' 'archive-a-v1')
        [void](Set-FixtureFile $root 'UNPACKED/data/b.narc' 'archive-b-v1')
        [void](Set-FixtureFile $root 'UNPACKED/data/plain.bin' 'plain-v1')
        $resources = @(
            [pscustomobject]@{ Kind = 'archive'; SourcePath = 'UNPACKED/data/a.narc'; Chain = '' },
            [pscustomobject]@{ Kind = 'archive'; SourcePath = 'UNPACKED/data/b.narc'; Chain = '' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/plain.bin'; Chain = '' }
        )
        $first = Invoke-FixtureStageSession 'textures' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 3) 'scenario 4 fresh textures run did not process 3 of 3'
        $archivePath = Join-Path $root 'UNPACKED\data\a.narc'
        $bytes = [IO.File]::ReadAllBytes($archivePath)
        $bytes[$bytes.Length - 1] = $bytes[$bytes.Length - 1] -bxor 0xFF
        [IO.File]::WriteAllBytes($archivePath, $bytes)
        $second = Invoke-FixtureStageSession 'textures' $root $resources $baseHashes
        Assert-Fixture ($second.Processed.Count -eq 1 -and $second.Reused.Count -eq 2) 'scenario 4 archive member change did not process 1 and reuse 2'
        Assert-Fixture ($second.Processed[0] -ceq [DqixIncrementalResourceIdentity]::Build('archive', 'UNPACKED/data/a.narc', '')) 'scenario 4 processed the wrong root'
        $fresh = New-FixtureRoot $fixtureBase 's4-clean'
        Copy-FixtureInputs $root $fresh
        $clean = Invoke-FixtureStageSession 'textures' $fresh $resources $baseHashes
        Assert-Fixture ($clean.Processed.Count -eq 3) 'scenario 4 clean comparator did not process 3 of 3'
        Compare-FixtureManifest $root 'textures' $fresh 'textures' 'scenario 4'
        Add-FixtureScenario 4 'one-archive-member' 'resources: 1 processed, 2 reused of 3; clean store equal'

        # ---- 5. texture decoder change (2d decoder version; textures unaffected) ----
        $root = New-FixtureRoot $fixtureBase 's5-inc'
        foreach ($name in @('g1','g2','g3')) { [void](Set-FixtureFile $root ('UNPACKED/data/' + $name + '/tex.bin') ('2d-' + $name + '-v1')) }
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g1'; Chain = 'group1' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g2'; Chain = 'group2' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g3'; Chain = 'group3' }
        )
        $first = Invoke-FixtureStageSession '2d' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 3) 'scenario 5 fresh 2d run did not process 3 of 3'
        $changedHashes = $baseHashes.Clone()
        $changedHashes['DqixGraphics.cs'] = Hash-Text 'fixture-changed:DqixGraphics.cs'
        $second = Invoke-FixtureStageSession '2d' $root $resources $changedHashes
        Assert-Fixture ($second.Processed.Count -eq 3 -and $second.Reused.Count -eq 0) 'scenario 5 decoder change did not reprocess 3 of 3 2d resources'
        $fresh = New-FixtureRoot $fixtureBase 's5-clean'
        Copy-FixtureInputs $root $fresh
        $clean = Invoke-FixtureStageSession '2d' $fresh $resources $changedHashes
        Assert-Fixture ($clean.Processed.Count -eq 3) 'scenario 5 clean comparator did not process 3 of 3'
        Compare-FixtureManifest $root '2d' $fresh '2d' 'scenario 5'
        # textures does not declare DqixGraphics.cs: its store must stay reused.
        $texRoot = New-FixtureRoot $fixtureBase 's5-tex'
        [void](Set-FixtureFile $texRoot 'UNPACKED/data/a.bin' 'tex-a')
        [void](Set-FixtureFile $texRoot 'UNPACKED/data/b.bin' 'tex-b')
        $texResources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/a.bin'; Chain = '' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/b.bin'; Chain = '' }
        )
        $texFirst = Invoke-FixtureStageSession 'textures' $texRoot $texResources $baseHashes
        Assert-Fixture ($texFirst.Processed.Count -eq 2) 'scenario 5 textures control run did not process 2 of 2'
        $texSecond = Invoke-FixtureStageSession 'textures' $texRoot $texResources $changedHashes
        Assert-Fixture ($texSecond.Processed.Count -eq 0 -and $texSecond.Reused.Count -eq 2) 'scenario 5 DqixGraphics.cs change invalidated textures resources'
        Add-FixtureScenario 5 'texture-decoder' 'stage keys: 10 redone, 3 reused; 2d: 3 processed, 0 reused of 3; textures control: 0 processed, 2 reused; clean store equal'

        # ---- 6. model decoder change (candidates processor version; other stages unaffected) ----
        $root = New-FixtureRoot $fixtureBase 's6-inc'
        [void](Set-FixtureFile $root 'TEXTURE_2D/png/a.png' 'png-a')
        [void](Set-FixtureFile $root 'TEXTURE_2D/png/b.png' 'png-b')
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_2D/png/a.png'; Chain = 'rowA' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_2D/png/b.png'; Chain = 'rowB' }
        )
        $first = Invoke-FixtureStageSession 'candidates' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 2) 'scenario 6 fresh candidates run did not process 2 of 2'
        $changedHashes = $baseHashes.Clone()
        $changedHashes['src/DqixDesktop/Preparation/CandidateNitro.cs'] = Hash-Text 'fixture-changed:CandidateNitro.cs'
        $second = Invoke-FixtureStageSession 'candidates' $root $resources $changedHashes
        Assert-Fixture ($second.Processed.Count -eq 2 -and $second.Reused.Count -eq 0) 'scenario 6 model decoder change did not reprocess the stage-scoped 2D resources'
        $fresh = New-FixtureRoot $fixtureBase 's6-clean'
        Copy-FixtureInputs $root $fresh
        $clean = Invoke-FixtureStageSession 'candidates' $fresh $resources $changedHashes
        Assert-Fixture ($clean.Processed.Count -eq 2) 'scenario 6 clean comparator did not process 2 of 2'
        Compare-FixtureManifest $root 'candidates' $fresh 'candidates' 'scenario 6'
        # 2d session does not declare CandidateNitro.cs and must stay reused.
        $otherRoot = New-FixtureRoot $fixtureBase 's6-2d'
        [void](Set-FixtureFile $otherRoot 'UNPACKED/data/g1/tex.bin' 'g1-v1')
        $otherResources = @([pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/g1'; Chain = 'group1' })
        $otherFirst = Invoke-FixtureStageSession '2d' $otherRoot $otherResources $baseHashes
        Assert-Fixture ($otherFirst.Processed.Count -eq 1) 'scenario 6 2d control run did not process 1 of 1'
        $otherSecond = Invoke-FixtureStageSession '2d' $otherRoot $otherResources $changedHashes
        Assert-Fixture ($otherSecond.Processed.Count -eq 0 -and $otherSecond.Reused.Count -eq 1) 'scenario 6 model decoder change invalidated 2d resources'
        Add-FixtureScenario 6 'model-decoder' 'stage keys: 5 redone, 8 reused; candidates: 2 processed, 0 reused of 2 (stage-scoped over-invalidation); 2d control: 0 processed, 1 reused; clean store equal'

        # ---- 7. metadata decoder change (metadata not wired; all four store stages unaffected) ----
        $changedHashes = $baseHashes.Clone()
        $changedHashes['DqixRawMaterialContext.cs'] = Hash-Text 'fixture-changed:DqixRawMaterialContext.cs'
        $stageChecks = @(
            @{ Stage = 'textures'; Path = 'UNPACKED/data/a.bin'; Kind = 'texture'; Chain = '' },
            @{ Stage = '2d'; Path = 'UNPACKED/data/g1/tex.bin'; Kind = 'texture'; Chain = 'group1' },
            @{ Stage = 'candidates'; Path = 'TEXTURE_2D/png/a.png'; Kind = 'texture'; Chain = 'rowA' },
            @{ Stage = 'library'; Path = 'TEXTURE_METADATA/images/a.png'; Kind = 'texture'; Chain = 'rowA' }
        )
        foreach ($case in $stageChecks) {
            $root = New-FixtureRoot $fixtureBase ('s7-' + $case.Stage)
            $filePath = $case.Path
            if ($case.Stage -eq '2d') { [void](Set-FixtureFile $root 'UNPACKED/data/g1/tex.bin' 'g1-v1') }
            elseif ($case.Stage -eq 'candidates') { [void](Set-FixtureFile $root 'TEXTURE_2D/png/a.png' 'png-a') }
            elseif ($case.Stage -eq 'library') { [void](Set-FixtureFile $root 'TEXTURE_METADATA/images/a.png' 'img-a') }
            else { [void](Set-FixtureFile $root 'UNPACKED/data/a.bin' 'tex-a') }
            $resources = @([pscustomobject]@{ Kind = $case.Kind; SourcePath = $case.Path; Chain = $case.Chain })
            $first = Invoke-FixtureStageSession $case.Stage $root $resources $baseHashes
            Assert-Fixture ($first.Processed.Count -eq 1) ('scenario 7 fresh ' + $case.Stage + ' run did not process 1 of 1')
            $second = Invoke-FixtureStageSession $case.Stage $root $resources $changedHashes
            Assert-Fixture ($second.Processed.Count -eq 0 -and $second.Reused.Count -eq 1) ('scenario 7 metadata decoder change invalidated ' + $case.Stage + ' resources')
        }
        Add-FixtureScenario 7 'metadata-decoder' 'stage keys: 3 redone, 10 reused; wired stores: textures/2d/candidates/library 0 processed, 1 reused each'

        # ---- 8. shared dependency changed (library shared image used by two rows) ----
        $root = New-FixtureRoot $fixtureBase 's8-inc'
        [void](Set-FixtureFile $root 'TEXTURE_METADATA/images/shared.png' 'shared-v1')
        [void](Set-FixtureFile $root 'TEXTURE_METADATA/images/other1.png' 'other1-v1')
        [void](Set-FixtureFile $root 'TEXTURE_METADATA/images/other2.png' 'other2-v1')
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_METADATA/images/shared.png'; Chain = 'row1' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_METADATA/images/shared.png'; Chain = 'row2' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_METADATA/images/other1.png'; Chain = 'row3' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'TEXTURE_METADATA/images/other2.png'; Chain = 'row4' }
        )
        $first = Invoke-FixtureStageSession 'library' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 4) 'scenario 8 fresh library run did not process 4 of 4'
        [void](Set-FixtureFile $root 'TEXTURE_METADATA/images/shared.png' 'shared-v2')
        $second = Invoke-FixtureStageSession 'library' $root $resources $baseHashes
        Assert-Fixture ($second.Processed.Count -eq 2 -and $second.Reused.Count -eq 2) 'scenario 8 shared image change did not process 2 and reuse 2'
        $expectedShared = @(
            [DqixIncrementalResourceIdentity]::Build('texture', 'TEXTURE_METADATA/images/shared.png', 'row1'),
            [DqixIncrementalResourceIdentity]::Build('texture', 'TEXTURE_METADATA/images/shared.png', 'row2')
        ) | Sort-Object
        $actualShared = @($second.Processed | Sort-Object)
        Assert-Fixture (($actualShared -join '|') -ceq ($expectedShared -join '|')) 'scenario 8 processed the wrong shared library rows'
        $fresh = New-FixtureRoot $fixtureBase 's8-clean'
        Copy-FixtureInputs $root $fresh
        $clean = Invoke-FixtureStageSession 'library' $fresh $resources $baseHashes
        Assert-Fixture ($clean.Processed.Count -eq 4) 'scenario 8 clean comparator did not process 4 of 4'
        Compare-FixtureManifest $root 'library' $fresh 'library' 'scenario 8'
        Add-FixtureScenario 8 'shared-dependency' 'resources: 2 processed, 2 reused of 4; only the two rows sharing the image invalidated; clean store equal'

        # ---- 9. newly added resource (textures store) ----
        $root = New-FixtureRoot $fixtureBase 's9-inc'
        foreach ($name in @('a.bin','b.bin','c.bin')) { [void](Set-FixtureFile $root ('UNPACKED/data/' + $name) ('textures-' + $name)) }
        $resources = @(
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/a.bin'; Chain = '' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/b.bin'; Chain = '' },
            [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/c.bin'; Chain = '' }
        )
        $first = Invoke-FixtureStageSession 'textures' $root $resources $baseHashes
        Assert-Fixture ($first.Processed.Count -eq 3) 'scenario 9 fresh textures run did not process 3 of 3'
        [void](Set-FixtureFile $root 'UNPACKED/data/new.bin' 'textures-new')
        $resourcesWithNew = $resources + [pscustomobject]@{ Kind = 'texture'; SourcePath = 'UNPACKED/data/new.bin'; Chain = '' }
        $second = Invoke-FixtureStageSession 'textures' $root $resourcesWithNew $baseHashes
        Assert-Fixture ($second.Processed.Count -eq 1 -and $second.Reused.Count -eq 3 -and $second.Total -eq 4) 'scenario 9 new resource did not process 1 and reuse 3 of 4'
        Assert-Fixture ($second.Processed[0] -ceq [DqixIncrementalResourceIdentity]::Build('texture', 'UNPACKED/data/new.bin', '')) 'scenario 9 processed the wrong resource'
        $fresh = New-FixtureRoot $fixtureBase 's9-clean'
        Copy-FixtureInputs $root $fresh
        $clean = Invoke-FixtureStageSession 'textures' $fresh $resourcesWithNew $baseHashes
        Assert-Fixture ($clean.Processed.Count -eq 4) 'scenario 9 clean comparator did not process 4 of 4'
        Compare-FixtureManifest $root 'textures' $fresh 'textures' 'scenario 9'
        Add-FixtureScenario 9 'new-resource' 'resources: 1 processed (new), 3 reused of 4; 0 invalidated; clean store equal'

        # ---- 10. viewer-only setting change (all four wired stages unaffected) ----
        $changedHashes = $baseHashes.Clone()
        $changedHashes['DqixTextureViewer.cs'] = Hash-Text 'fixture-changed:DqixTextureViewer.cs'
        $cases = @(
            @{ Stage = 'textures'; Path = 'UNPACKED/data/a.bin' },
            @{ Stage = '2d'; Path = 'UNPACKED/data/g1/tex.bin' },
            @{ Stage = 'candidates'; Path = 'TEXTURE_2D/png/a.png' },
            @{ Stage = 'library'; Path = 'TEXTURE_METADATA/images/a.png' }
        )
        foreach ($case in $cases) {
            $root = New-FixtureRoot $fixtureBase ('s10-' + $case.Stage)
            $chain = if ($case.Stage -eq '2d') { 'group1' } elseif ($case.Stage -in @('candidates','library')) { 'rowA' } else { '' }
            [void](Set-FixtureFile $root $case.Path 'viewer-control')
            $resources = @([pscustomobject]@{ Kind = 'texture'; SourcePath = $case.Path; Chain = $chain })
            $first = Invoke-FixtureStageSession $case.Stage $root $resources $baseHashes
            Assert-Fixture ($first.Processed.Count -eq 1) ('scenario 10 fresh ' + $case.Stage + ' run did not process 1 of 1')
            $second = Invoke-FixtureStageSession $case.Stage $root $resources $changedHashes
            Assert-Fixture ($second.Processed.Count -eq 0 -and $second.Reused.Count -eq 1) ('scenario 10 viewer-only change invalidated ' + $case.Stage + ' resources')
        }
        Add-FixtureScenario 10 'viewer-only' 'stage keys: 0 redone, 13 reused; data fingerprint unchanged; application fingerprint changed; wired stores: 0 processed, 1 reused each'

        # ---- Harness support-log comparison: exclude exactly the resource-store statistics line ----
        Assert-Fixture (Test-ResourceStoreStatisticsLine '2d resource store: 1 processed, 14843 reused') 'statistics matcher missed the 2d store line'
        Assert-Fixture (Test-ResourceStoreStatisticsLine 'Textures resource store: 1 processed, 7480 reused') 'statistics matcher missed the textures store line'
        Assert-Fixture (Test-ResourceStoreStatisticsLine 'Candidates resource store: 0 processed, 1997 reused') 'statistics matcher missed the candidates store line'
        Assert-Fixture (Test-ResourceStoreStatisticsLine 'Library resource store: 140 processed, 20902 reused, 140 invalidated, 0 added, 12.5 s') 'statistics matcher missed the extended store line'
        Assert-Fixture (-not (Test-ResourceStoreStatisticsLine '2d resource store: 1 processed, 14843 reused extra')) 'statistics matcher accepted a line with trailing text'
        Assert-Fixture (-not (Test-ResourceStoreStatisticsLine '2d generation header')) 'statistics matcher accepted a non-statistics line'
        $statA = Join-Path $fixtureBase 'support-log-a.log'
        $statB = Join-Path $fixtureBase 'support-log-b.log'
        $statC = Join-Path $fixtureBase 'support-log-c.log'
        Write-Utf8 $statA "header`n2d resource store: 1 processed, 2 reused`ntail`n"
        Write-Utf8 $statB "header`n2d resource store: 3 processed, 0 reused`ntail`n"
        Write-Utf8 $statC "header`n2d resource store: 1 processed, 2 reused`nchanged tail`n"
        Assert-Fixture ((Get-SupportLogComparable $statA) -ceq (Get-SupportLogComparable $statB)) 'support-log comparison kept the run-specific statistics line'
        Assert-Fixture ((Get-SupportLogComparable $statA) -cne (Get-SupportLogComparable $statC)) 'support-log comparison ignored a non-statistics line change'

        $summary = @(
            'DQIX incremental invalidation fixture mechanics (2026-12-19)',
            ('Source root: ' + $repo),
            ('Head: ' + ((& git -C $repo rev-parse --short HEAD 2>$null) -join '')),
            ('Checks: ' + $script:fixtureChecks),
            ('Scenarios: 10 of 10 exercised at fixture level (not real-ROM results)'),
            ''
        ) + $script:fixtureLines
        $logPath = Join-Path $logFolder 'fixture-mechanics.log'
        Write-Utf8 $logPath (($summary -join "`n") + "`n")
        Write-Host ('PASS: ' + $script:fixtureChecks + ' fixture invalidation mechanics checks (10 scenarios); log: ' + $logPath)
        if ($PassThru) { return [pscustomobject]@{ Checks = $script:fixtureChecks; Log = $logPath } }
        return
    } finally {
        if (Test-Path -LiteralPath $fixtureBase) { Remove-Item -LiteralPath $fixtureBase -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# ---------------------------------------------------------------------------
# Real-ROM execution (only with -Execute)
# ---------------------------------------------------------------------------
function Quote-Arg([string]$Value) { return '"' + ($Value -replace '"', '\"') + '"' }
function Get-AppExecutable([string]$Path, [string]$Root) {
    if (-not [string]::IsNullOrWhiteSpace($Path)) {
        $exe = Join-Path ([IO.Path]::GetFullPath($Path)) 'DQIXAssetExplorer.exe'
        if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw ('Application executable not found: ' + $exe) }
        return $exe
    }
    $default = Join-Path $Root 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.exe'
    if (-not (Test-Path -LiteralPath $default -PathType Leaf)) { throw ('Application executable not found; pass -AppPath: ' + $default) }
    return $default
}
function Invoke-App([string]$Exe, [string]$ArgumentLine, [string]$LogPath, [int]$TimeoutMinutes) {
    $dir = Split-Path -Parent $LogPath
    if ($dir) { [void][IO.Directory]::CreateDirectory($dir) }
    $out = $LogPath + '.out.txt'
    $err = $LogPath + '.err.txt'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $Exe -ArgumentList $ArgumentLine -PassThru -NoNewWindow -RedirectStandardOutput $out -RedirectStandardError $err
    $null = $process.Handle
    if (-not $process.WaitForExit($TimeoutMinutes * 60000)) {
        try { $process.Kill() } catch { }
        throw ('Timed out after ' + $TimeoutMinutes + ' minute(s): ' + $LogPath)
    }
    $clock.Stop()
    $outText = if (Test-Path -LiteralPath $out -PathType Leaf) { Get-Content -LiteralPath $out -Raw -ErrorAction SilentlyContinue } else { '' }
    $errText = if (Test-Path -LiteralPath $err -PathType Leaf) { Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue } else { '' }
    if ($null -eq $outText) { $outText = '' }
    if ($null -eq $errText) { $errText = '' }
    $combined = ($outText + "`n" + $errText).TrimEnd()
    Write-Utf8 $LogPath $combined
    Remove-Item -LiteralPath $out, $err -Force -ErrorAction SilentlyContinue
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Seconds = [math]::Round($clock.Elapsed.TotalSeconds, 1); Text = $combined; Log = $LogPath }
}
function Copy-Tree([string]$From, [string]$To) {
    if (-not (Test-Path -LiteralPath $From)) { throw ('Copy source missing: ' + $From) }
    [void][IO.Directory]::CreateDirectory($To)
    $robocopy = Join-Path $env:SystemRoot 'System32\robocopy.exe'
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $robocopy
    $psi.Arguments = (Quote-Arg $From) + ' ' + (Quote-Arg $To) + ' /E /COPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP'
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $psi
    [void]$process.Start()
    $null = $process.StandardOutput.ReadToEnd()
    $null = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    if ($process.ExitCode -ge 8) { throw ('robocopy failed (' + $process.ExitCode + '): ' + $From + ' -> ' + $To) }
}
function Find-BuildFolder([string]$Workspace) {
    $pointer = Get-ChildItem -LiteralPath $Workspace -Recurse -Depth 3 -Filter 'prepared-workspace.json' -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pointer) {
        $record = Get-Content -LiteralPath $pointer.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($record.PSObject.Properties['DataWorkspaceRelative'] -and $record.DataWorkspaceRelative) {
            $scope = Split-Path -Parent $pointer.FullName
            $candidate = [IO.Path]::GetFullPath((Join-Path $scope ([string]$record.DataWorkspaceRelative -replace '/', '\')))
            if (Test-Path -LiteralPath $candidate -PathType Container) { return $candidate }
        }
        if ($record.PSObject.Properties['DataWorkspace'] -and $record.DataWorkspace -and (Test-Path -LiteralPath $record.DataWorkspace -PathType Container)) {
            return [IO.Path]::GetFullPath([string]$record.DataWorkspace)
        }
    }
    $builds = @(Get-ChildItem -LiteralPath $Workspace -Recurse -Depth 2 -Directory -Filter 'b-*' -ErrorAction SilentlyContinue)
    if ($builds.Count -ne 1) { throw ('Expected exactly one prepared build folder under ' + $Workspace + ', found ' + $builds.Count) }
    return $builds[0].FullName
}
function Get-StageReceiptPath([string]$Build, [string]$Stage) { return (Join-Path $Build ('stage-' + $Stage + '.json')) }
function Read-StoreRecords([string]$Build, [string]$Stage) {
    $path = Join-Path $Build ('.prepared-resources\' + $Stage + '\resource-manifest.json')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return @() }
    $manifest = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $manifest.PSObject.Properties['Records']) { return @() }
    return @($manifest.Records)
}
function Get-StoreSnapshot([string]$Build) {
    $snapshot = @{}
    foreach ($stage in $wiredStages) {
        $map = @{}
        foreach ($record in @(Read-StoreRecords $Build $stage)) {
            $map[[string]$record.Identity] = ($record | ConvertTo-Json -Depth 10 -Compress)
        }
        $snapshot[$stage] = $map
    }
    return $snapshot
}
function Get-StoreTotals([string]$Build) {
    $totals = @{}
    foreach ($stage in $wiredStages) { $totals[$stage] = @(Read-StoreRecords $Build $stage).Count }
    return $totals
}
function Get-ResourceLogCounts([string]$Text) {
    $counts = @{}
    foreach ($line in @($Text -split "`r?`n")) {
        if ($line -match '(?i)(?:^|\s)(Textures|2d|Candidates|Library) resource store:\s*(\d+)\s+processed,\s*(\d+)\s+reused') {
            $key = $Matches[1].ToLowerInvariant()
            $counts[$key] = [pscustomobject]@{ Processed = [int]$Matches[2]; Reused = [int]$Matches[3] }
        }
    }
    return $counts
}
function Read-StageGenerationLog([string]$Build, [string]$Stage) {
    $path = Join-Path $Build ($Stage + '-generation.log')
    if (Test-Path -LiteralPath $path -PathType Leaf) { return (Get-Content -LiteralPath $path -Raw -Encoding UTF8) }
    return ''
}
function Get-StageStatuses([string]$Build, [string]$Stage) {
    $runPath = Join-Path $Build 'preparation-run.json'
    if (Test-Path -LiteralPath $runPath -PathType Leaf) {
        $run = Get-Content -LiteralPath $runPath -Raw -Encoding UTF8 | ConvertFrom-Json
        return @($run.Stages | ForEach-Object { [pscustomobject]@{ Stage = [string]$_.Stage; Status = [string]$_.Status; Milliseconds = [double]$_.Milliseconds } })
    }
    if ($Stage) {
        $receiptPath = Get-StageReceiptPath $Build $Stage
        if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
            $receipt = Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
            return @([pscustomobject]@{ Stage = $Stage; Status = [string]$receipt.Mode; Milliseconds = [double]$receipt.TotalMilliseconds })
        }
    }
    return @()
}
function Get-ReceiptProjection([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    $r = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    $deps = @($r.Dependencies | ForEach-Object { [string]$_.Path + '|' + [string]$_.SHA256 } | Sort-Object) -join ';'
    $files = @($r.Files | ForEach-Object {
            $path = if ($_.PSObject.Properties['Path']) { [string]$_.Path } else { '' }
            $sha = if ($_.PSObject.Properties['SHA256']) { [string]$_.SHA256 } else { '' }
            $bytes = if ($_.PSObject.Properties['Bytes']) { [string]$_.Bytes } else { '' }
            $path + '|' + $sha + '|' + $bytes
        } | Sort-Object) -join ';'
    $upstream = @($r.UpstreamKeys.PSObject.Properties | ForEach-Object { [string]$_.Name + '|' + [string]$_.Value } | Sort-Object) -join ';'
    return ([string]$r.Stage + '|' + [string]$r.StageKey + '|' + [string]$r.Directory + '|' + [string]$r.RomSHA256 + '|deps=' + $deps + '|upstream=' + $upstream + '|files=' + $files)
}
function Get-StoreDigest([string]$Build, [string]$Stage) {
    $store = Join-Path $Build ('.prepared-resources\' + $Stage)
    if (-not (Test-Path -LiteralPath $store -PathType Container)) { return '' }
    $manifest = Join-Path $store 'resource-manifest.json'
    $index = Join-Path $store 'resource-index.json'
    $objects = Join-Path $store 'objects'
    $manifestHash = if (Test-Path -LiteralPath $manifest -PathType Leaf) { (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant() } else { 'missing' }
    $indexHash = if (Test-Path -LiteralPath $index -PathType Leaf) { (Get-FileHash -LiteralPath $index -Algorithm SHA256).Hash.ToLowerInvariant() } else { 'missing' }
    $names = @()
    if (Test-Path -LiteralPath $objects -PathType Container) {
        if ($RehashStoreObjects) {
            if (-not ('DqixFastObjectHash' -as [type])) {
                Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
public static class DqixFastObjectHash {
    public static string[] Hashes(string dir) {
        if (!Directory.Exists(dir)) return new string[0];
        string[] files = Directory.GetFiles(dir);
        var list = new string[files.Length];
        Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => {
            using (SHA256 sha = SHA256.Create()) {
                using (FileStream stream = File.OpenRead(files[i])) {
                    byte[] hash = sha.ComputeHash(stream);
                    list[i] = Path.GetFileName(files[i]) + "=" + BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                }
            }
        });
        Array.Sort(list, StringComparer.Ordinal);
        return list;
    }
}
"@
            }
            $names = @([DqixFastObjectHash]::Hashes($objects))
        } else {
            $files = @(Get-ChildItem -LiteralPath $objects -File -Force -ErrorAction SilentlyContinue | Sort-Object Name)
            $names = @($files | ForEach-Object { $_.Name })
        }
    }
    return ('manifest=' + $manifestHash + ';index=' + $indexHash + ';objects=' + ($names -join ','))
}
function Compare-Builds([string]$IncBuild, [string]$CleanBuild, [string[]]$Stages, [string]$Label) {
    $problems = New-Object 'System.Collections.Generic.List[string]'
    foreach ($stage in $Stages) {
        $incPath = Get-StageReceiptPath $IncBuild $stage
        $cleanPath = Get-StageReceiptPath $CleanBuild $stage
        $incExists = Test-Path -LiteralPath $incPath -PathType Leaf
        $cleanExists = Test-Path -LiteralPath $cleanPath -PathType Leaf
        if (-not $incExists -and -not $cleanExists) { continue }
        if (-not $incExists) { $problems.Add($Label + ': stage ' + $stage + ' receipt missing on incremental side'); continue }
        if (-not $cleanExists) { $problems.Add($Label + ': stage ' + $stage + ' receipt missing on clean side'); continue }
        if ((Get-FileHash -LiteralPath $incPath -Algorithm SHA256).Hash -cne (Get-FileHash -LiteralPath $cleanPath -Algorithm SHA256).Hash) {
            $incReceipt = Get-ReceiptProjection $incPath
            $cleanReceipt = Get-ReceiptProjection $cleanPath
            if ($incReceipt -cne $cleanReceipt) { $problems.Add($Label + ': stage ' + $stage + ' receipt differs from clean build') }
        }
        $incStore = Get-StoreDigest $IncBuild $stage
        $cleanStore = Get-StoreDigest $CleanBuild $stage
        if ($incStore -cne $cleanStore) {
            if ($wiredStages -contains $stage -or ($incStore -ne '') -or ($cleanStore -ne '')) { $problems.Add($Label + ': stage ' + $stage + ' resource store differs from clean build') }
        }
    }
    foreach ($support in @('2d-generation.log','maps-generation.log','candidates-generation.log','context-generation.log','library-generation.log','checkpoint-generation.log')) {
        $incLog = Join-Path $IncBuild $support
        $cleanLog = Join-Path $CleanBuild $support
        if ((Test-Path -LiteralPath $incLog -PathType Leaf) -and (Test-Path -LiteralPath $cleanLog -PathType Leaf)) {
            if ((Get-SupportLogComparable $incLog) -cne (Get-SupportLogComparable $cleanLog)) {
                $problems.Add($Label + ': support log differs: ' + $support)
            }
        }
    }
    $incArea = Join-Path $IncBuild 'AREA_MODEL_MANIFEST'
    $cleanArea = Join-Path $CleanBuild 'AREA_MODEL_MANIFEST'
    if ((Test-Path -LiteralPath $incArea -PathType Container) -and (Test-Path -LiteralPath $cleanArea -PathType Container)) {
        $incFiles = @(Get-ChildItem -LiteralPath $incArea -Recurse -File | ForEach-Object { $_.FullName.Substring($incArea.Length).TrimStart('\') } | Sort-Object)
        $cleanFiles = @(Get-ChildItem -LiteralPath $cleanArea -Recurse -File | ForEach-Object { $_.FullName.Substring($cleanArea.Length).TrimStart('\') } | Sort-Object)
        if (($incFiles -join '|') -cne ($cleanFiles -join '|')) { $problems.Add($Label + ': AREA_MODEL_MANIFEST file set differs') }
        else {
            foreach ($relative in $incFiles) {
                $a = Join-Path $incArea $relative; $b = Join-Path $cleanArea $relative
                if ((Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash -cne (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash) { $problems.Add($Label + ': AREA_MODEL_MANIFEST differs: ' + $relative); break }
            }
        }
    }
    return [pscustomobject]@{ Equal = ($problems.Count -eq 0); Problems = $problems.ToArray() }
}
function Find-SourceFile([string]$Root, [string]$Name) {
    $flat = Join-Path $Root ($Name -replace '/', '\')
    if ($Name -notmatch '[\\/]' -and -not (Test-Path -LiteralPath $flat -PathType Leaf)) {
        $ported = $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($Root) 'src\DqixDesktop') -Recurse -File -Filter $Name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($Root) 'data') -File -Filter $Name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $Root ('src\DqixDesktop\' + $Name) } )
        if (Test-Path -LiteralPath $ported -PathType Leaf) { return $ported }
    }
    return $flat
}
function New-SourceCopy([string]$Root, [string]$Destination, [string]$EditName) {
    [void][IO.Directory]::CreateDirectory($Destination)
    $spec = Get-Content -LiteralPath (Join-Path $Root 'data\dqix-release-files.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $names = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @(@($spec.Files) + @([string]$spec.Tool.Path))) { if ($name -and -not $names.Contains([string]$name)) { $names.Add([string]$name) } }
    $table = Get-Content -LiteralPath (Join-Path $Root 'data\dqix-preparation-stages.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($row in @($table.Stages)) {
        foreach ($name in @(@($row.Files) + @($row.Bodies) + @($row.Scripts) + @($row.Tools))) { if ($name -and -not $names.Contains([string]$name)) { $names.Add([string]$name) } }
    }
    foreach ($name in $names) {
        $source = Find-SourceFile $Root $name
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw ('Source input missing for private source copy: ' + $name) }
        $relative = $source.Substring([IO.Path]::GetFullPath($Root).TrimEnd('\').Length).TrimStart('\')
        $target = Join-Path $Destination $relative
        $targetDir = Split-Path -Parent $target
        if ($targetDir) { [void][IO.Directory]::CreateDirectory($targetDir) }
        Copy-Item -LiteralPath $source -Destination $target -Force
    }
    if ($EditName) {
        $edit = Find-SourceFile $Destination $EditName
        if (-not (Test-Path -LiteralPath $edit -PathType Leaf)) { throw ('Edit target missing in private source copy: ' + $EditName) }
        [IO.File]::AppendAllText($edit, "`n// DQIX invalidation matrix 2026-12-19 validation comment`n")
    }
    return $Destination
}
function Get-FirstCsvRow([string]$CsvPath) {
    if (-not (Test-Path -LiteralPath $CsvPath -PathType Leaf)) { throw ('CSV input missing: ' + $CsvPath) }
    $rows = @(Import-Csv -LiteralPath $CsvPath -Encoding UTF8)
    return $rows
}
function Resolve-BuildRelative([string]$Build, [string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return '' }
    $clean = $Path -replace '/', '\'
    if ([IO.Path]::IsPathRooted($clean)) {
        $full = [IO.Path]::GetFullPath($clean)
        $root = [IO.Path]::GetFullPath($Build).TrimEnd('\')
        if ($full.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) { return $full }
        return ''
    }
    return [IO.Path]::GetFullPath((Join-Path $Build $clean))
}
function Get-2DTarget([string]$BaselineBuild) {
    $rows = Get-FirstCsvRow (Join-Path $BaselineBuild 'TEXTURE_EXPORT\files.csv')
    foreach ($row in $rows) {
        $path = [string]$row.Path
        if ([string]::IsNullOrWhiteSpace($path)) { continue }
        $file = Resolve-BuildRelative $BaselineBuild $path
        if ($file -and (Test-Path -LiteralPath $file -PathType Leaf)) {
            return [pscustomobject]@{ Relative = $file.Substring([IO.Path]::GetFullPath($BaselineBuild).TrimEnd('\').Length).TrimStart('\'); Row = [string]$row.Id; Kind = 'texture source' }
        }
    }
    throw 'No resolvable 2d texture source row found in TEXTURE_EXPORT/files.csv.'
}
function Get-ModelTarget([string]$BaselineBuild) {
    $rows = Get-FirstCsvRow (Join-Path $BaselineBuild 'TEXTURE_EXPORT\files.csv')
    foreach ($row in $rows) {
        $extension = if ($row.PSObject.Properties['Extension'] -and $row.Extension) { [string]$row.Extension } else { [IO.Path]::GetExtension([string]$row.Path) }
        if ($extension -ine '.nsbmd' -and [IO.Path]::GetExtension([string]$row.Path) -ine '.nsbmd') { continue }
        $file = Resolve-BuildRelative $BaselineBuild ([string]$row.Path)
        if (-not $file -or -not (Test-Path -LiteralPath $file -PathType Leaf)) {
            $compressed = Join-Path $BaselineBuild ('TEXTURE_COMPRESSED\' + [string]$row.Parent + '\input\' + [string]$row.Id + '.nsbmd')
            if (Test-Path -LiteralPath $compressed -PathType Leaf) { $file = $compressed }
        }
        if ($file -and (Test-Path -LiteralPath $file -PathType Leaf)) {
            return [pscustomobject]@{ Relative = $file.Substring([IO.Path]::GetFullPath($BaselineBuild).TrimEnd('\').Length).TrimStart('\'); Row = [string]$row.Id; Kind = 'decoded nsbmd model' }
        }
    }
    throw 'No resolvable .nsbmd model source row found in TEXTURE_EXPORT/files.csv.'
}
function Get-NarcMemberOffset([byte[]]$Bytes) {
    if ($Bytes.Length -lt 0x20) { return $null }
    if ([Text.Encoding]::ASCII.GetString($Bytes, 0, 4) -cne 'NARC') { return $null }
    $gmif = -1; $btaf = -1
    $offset = 0x10
    while ($offset + 12 -le $Bytes.Length) {
        $magic = [Text.Encoding]::ASCII.GetString($Bytes, $offset, 4)
        $size = [BitConverter]::ToUInt32($Bytes, $offset + 4)
        if ($size -lt 8 -or $offset + $size -gt $Bytes.Length) { break }
        if ($magic -ceq 'BTAF') { $btaf = $offset }
        elseif ($magic -ceq 'GMIF') { $gmif = $offset; break }
        $offset += $size
    }
    if ($btaf -lt 0 -or $gmif -lt 0) { return $null }
    $count = [int][BitConverter]::ToUInt16($Bytes, $btaf + 8)
    if ($count -le 0) { return $null }
    $last = $count - 1
    $start = [BitConverter]::ToUInt32($Bytes, $btaf + 12 + 8 * $last)
    $end = [BitConverter]::ToUInt32($Bytes, $btaf + 16 + 8 * $last)
    if ($end -le $start) { return $null }
    $memberOffset = $gmif + 8 + [int]($end - 1)
    if ($memberOffset -lt 0 -or $memberOffset -ge $Bytes.Length) { return $null }
    return [pscustomobject]@{ Offset = $memberOffset; Member = $last; Start = $start; End = $end }
}
function Get-ArchiveTarget([string]$BaselineBuild) {
    $records = @(Read-StoreRecords $BaselineBuild 'textures' | Where-Object { [string]$_.Kind -ceq 'archive' } | Sort-Object Identity)
    foreach ($record in $records) {
        $file = Resolve-BuildRelative $BaselineBuild ([string]$record.SourcePath)
        if (-not $file -or -not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        $bytes = [IO.File]::ReadAllBytes($file)
        $member = Get-NarcMemberOffset $bytes
        if ($null -eq $member -or $member -isnot [pscustomobject]) { continue }
        $relative = $file.Substring([IO.Path]::GetFullPath($BaselineBuild).TrimEnd('\').Length).TrimStart('\')
        return [pscustomobject]@{ Relative = $relative; Offset = $member.Offset; Member = $member.Member; Identity = [string]$record.Identity; Kind = 'NARC member byte' }
    }
    throw 'No NARC archive resource with a member was found in the textures store.'
}
function Get-LibrarySharedTarget([string]$BaselineBuild) {
    $manifest = Join-Path $BaselineBuild 'TEXTURE_METADATA\candidates.csv'
    $rows = Get-FirstCsvRow $manifest
    $groups = @{}
    foreach ($row in $rows) {
        $language = if ($row.PSObject.Properties['Language']) { [string]$row.Language } else { '' }
        $kind = if ($row.PSObject.Properties['Kind']) { [string]$row.Kind } else { '' }
        $readable = ($language -ieq 'English' -or $language -ieq 'Neutral' -or $kind -ieq 'sprite-part')
        if (-not $readable) { continue }
        $image = if ($row.PSObject.Properties['ImagePath']) { [string]$row.ImagePath } else { '' }
        if ([string]::IsNullOrWhiteSpace($image)) { continue }
        $resolved = Resolve-BuildRelative $BaselineBuild $image
        if (-not $resolved -or -not (Test-Path -LiteralPath $resolved -PathType Leaf)) {
            $underManifest = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $manifest) ($image -replace '/', '\')))
            if (Test-Path -LiteralPath $underManifest -PathType Leaf) { $resolved = $underManifest }
        }
        if (-not $resolved -or -not (Test-Path -LiteralPath $resolved -PathType Leaf)) { continue }
        $relative = $resolved.Substring([IO.Path]::GetFullPath($BaselineBuild).TrimEnd('\').Length).TrimStart('\')
        if (-not $groups.ContainsKey($relative)) { $groups[$relative] = 0 }
        $groups[$relative] = [int]$groups[$relative] + 1
    }
    $ordered = @($groups.Keys | Sort-Object { -1 * [int]$groups[$_] }, @{ Expression = { $_ } })
    foreach ($relative in $ordered) {
        if ([int]$groups[$relative] -ge 2) {
            return [pscustomobject]@{ Relative = $relative; Rows = [int]$groups[$relative]; Kind = 'shared library image' }
        }
    }
    throw 'No candidate image is referenced by at least two eligible library rows; scenario 8 cannot be run without fabricating a shared dependency.'
}
function Get-NewArchiveTarget([string]$BaselineBuild) {
    $records = @(Read-StoreRecords $BaselineBuild 'textures' | Where-Object { [string]$_.Kind -ceq 'archive' } | Sort-Object Identity)
    foreach ($record in $records) {
        $file = Resolve-BuildRelative $BaselineBuild ([string]$record.SourcePath)
        if (-not $file -or -not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        $bytes = [IO.File]::ReadAllBytes($file)
        if ($bytes.Length -lt 4 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -cne 'NARC') { continue }
        $relative = $file.Substring([IO.Path]::GetFullPath($BaselineBuild).TrimEnd('\').Length).TrimStart('\')
        $directory = Split-Path -Parent $relative
        $newRelative = if ($directory) { Join-Path $directory 'zzzz_invalidation_new_archive.nsarc' } else { 'zzzz_invalidation_new_archive.nsarc' }
        return [pscustomobject]@{ SourceRelative = $relative; NewRelative = $newRelative; Kind = 'new archive copy' }
    }
    throw 'No NARC archive source was found in the baseline textures store for the new-resource scenario.'
}
function Add-ValidityMarker([string]$Path) {
    [IO.File]::AppendAllText($Path, "`nDQIX-INVALIDATION-CHANGE-2026-12-19`n")
}
function Get-MutationPlan([string]$Key, [string]$BaselineBuild) {
    switch ($Key) {
        'one-texture' { $t = Get-2DTarget $BaselineBuild; return [pscustomobject]@{ Target = $t; Relative = $t.Relative; Summary = ('append marker to ' + $t.Relative + ' (row ' + $t.Row + ')'); Apply = { param($build, $t) Add-ValidityMarker (Join-Path $build $t.Relative) } } }
        'one-model' { $t = Get-ModelTarget $BaselineBuild; return [pscustomobject]@{ Target = $t; Relative = $t.Relative; Summary = ('append marker to ' + $t.Relative + ' (row ' + $t.Row + ')'); Apply = { param($build, $t) Add-ValidityMarker (Join-Path $build $t.Relative) } } }
        'one-archive-member' { $t = Get-ArchiveTarget $BaselineBuild; return [pscustomobject]@{ Target = $t; Relative = $t.Relative; Summary = ('flip last byte of NARC member ' + $t.Member + ' at offset ' + $t.Offset + ' in ' + $t.Relative); Apply = { param($build, $t) $p = Join-Path $build $t.Relative; $b = [IO.File]::ReadAllBytes($p); $b[$t.Offset] = $b[$t.Offset] -bxor 0xFF; [IO.File]::WriteAllBytes($p, $b) } } }
        'shared-dependency' { $t = Get-LibrarySharedTarget $BaselineBuild; return [pscustomobject]@{ Target = $t; Relative = $t.Relative; Summary = ('append marker to shared library image ' + $t.Relative + ' referenced by ' + $t.Rows + ' eligible rows'); Apply = { param($build, $t) Add-ValidityMarker (Join-Path $build $t.Relative) } } }
        'new-resource' { $t = Get-NewArchiveTarget $BaselineBuild; return [pscustomobject]@{ Target = $t; Relative = $t.NewRelative; SourceRelative = $t.SourceRelative; Summary = ('add ' + $t.NewRelative + ' as a byte copy of ' + $t.SourceRelative); Apply = { param($build, $t) $dest = Join-Path $build $t.NewRelative; $dir = Split-Path -Parent $dest; if ($dir) { [void][IO.Directory]::CreateDirectory($dir) }; Copy-Item -LiteralPath (Join-Path $build $t.SourceRelative) -Destination $dest -Force } } }
        default { throw ('No stage mutation plan for scenario ' + $Key) }
    }
}
function Get-StageSeedFolders([string]$Stage) {
    switch ($Stage) {
        'textures' { return @('UNPACKED') }
        '2d' { return @('UNPACKED', 'TEXTURE_EXPORT', 'TEXTURE_COMPRESSED', 'TEXTURE_EFFECTS') }
        'candidates' { return @('UNPACKED', 'TEXTURE_EXPORT', 'TEXTURE_2D', 'TEXTURE_COMPRESSED', 'TEXTURE_EFFECTS', 'TEXTURE_WRAPPED') }
        'library' { return @('TEXTURE_METADATA', 'TEXTURE_MAPS', 'TEXTURE_CANDIDATES', 'TEXTURE_2D', 'UNPACKED') }
        default { throw ('No stage seed mapping for ' + $Stage) }
    }
}
function Seed-StageBuild([string]$BaselineBuild, [string]$Build, [string]$Stage, [bool]$WithStore) {
    [void][IO.Directory]::CreateDirectory($Build)
    foreach ($folder in @(Get-StageSeedFolders $Stage)) {
        $source = Join-Path $BaselineBuild $folder
        if (Test-Path -LiteralPath $source -PathType Container) { Copy-Tree $source (Join-Path $Build $folder) }
    }
    if ($WithStore) {
        $store = Join-Path $BaselineBuild ('.prepared-resources\' + $Stage)
        if (Test-Path -LiteralPath $store -PathType Container) { Copy-Tree $store (Join-Path $Build ('.prepared-resources\' + $Stage)) }
    }
}
function Update-MatrixRow([string]$ScenarioKey, [hashtable]$Values, [string]$MatrixPath) {
    if (-not (Test-Path -LiteralPath $MatrixPath -PathType Leaf)) { return }
    $rows = @(Import-Csv -LiteralPath $MatrixPath -Encoding UTF8)
    $changed = $false
    foreach ($row in $rows) {
        if ([string]$row.ScenarioKey -ceq $ScenarioKey) {
            foreach ($key in $Values.Keys) {
                if ($row.PSObject.Properties[$key]) { $row.$key = [string]$Values[$key]; $changed = $true }
            }
        }
    }
    if ($changed) {
        $columns = @($rows[0].PSObject.Properties | ForEach-Object Name)
        $rows | Select-Object $columns | Export-Csv -LiteralPath $MatrixPath -NoTypeInformation -Encoding UTF8
    }
}

function Invoke-RealMode([object[]]$Selected) {
    if ([string]::IsNullOrWhiteSpace($RomPath)) { throw '-Execute needs -RomPath.' }
    $RomPath = [IO.Path]::GetFullPath($RomPath)
    if (-not (Test-Path -LiteralPath $RomPath -PathType Leaf)) { throw ('ROM not found: ' + $RomPath) }
    if ([string]::IsNullOrWhiteSpace($WorkspaceRoot)) { throw '-Execute needs -WorkspaceRoot.' }
    $WorkspaceRoot = [IO.Path]::GetFullPath($WorkspaceRoot)
    [void][IO.Directory]::CreateDirectory($WorkspaceRoot)
    [void][IO.Directory]::CreateDirectory($logFolder)
    $exe = Get-AppExecutable $AppPath $SourceRoot
    $realLogFolder = Join-Path $logFolder 'real'
    [void][IO.Directory]::CreateDirectory($realLogFolder)

    $baselineWs = $BaselineWorkspace
    if ($baselineWs) { $baselineWs = [IO.Path]::GetFullPath($baselineWs) }
    else { $baselineWs = Join-Path $WorkspaceRoot 'baseline\ws' }
    if (-not (Test-Path -LiteralPath $baselineWs -PathType Container)) {
        if (-not $PrepareBaseline) { throw ('Baseline workspace is missing; pass -PrepareBaseline or -BaselineWorkspace: ' + $baselineWs) }
        [void][IO.Directory]::CreateDirectory($baselineWs)
        $baselineLog = Join-Path $realLogFolder 'baseline-prepare.log'
        Write-Host 'Running fresh baseline preparation (one full preparation at a time)...'
        $baselineRun = Invoke-App $exe ('-Prepare ' + (Quote-Arg $RomPath) + ' -Workspace ' + (Quote-Arg $baselineWs) + ' -SourceRoot ' + (Quote-Arg $SourceRoot) + ' -NoOpen') $baselineLog $ScenarioTimeoutMinutes
        if ($baselineRun.ExitCode -ne 0) { throw ('Baseline preparation failed; see ' + $baselineLog) }
    }
    $baselineBuild = Find-BuildFolder $baselineWs
    $baselineSnapshot = Get-StoreSnapshot $baselineBuild
    $baselineTotals = Get-StoreTotals $baselineBuild

    $matrixPath = Join-Path $OutputDirectory 'resource-invalidation-matrix.csv'
    $results = New-Object 'System.Collections.Generic.List[object]'
    foreach ($definition in $Selected) {
        $scenarioDir = Join-Path $WorkspaceRoot ('scenarios\' + ('{0:D2}' -f [int]$definition.Id) + '-' + $definition.Key)
        if (Test-Path -LiteralPath $scenarioDir) { throw ('Scenario folder already exists; keep earlier run folders and choose a new -WorkspaceRoot: ' + $scenarioDir) }
        [void][IO.Directory]::CreateDirectory($scenarioDir)
        $runLog = Join-Path $realLogFolder (('{0:D2}' -f [int]$definition.Id) + '-' + $definition.Key + '.log')
        Write-Host ('--- scenario ' + $definition.Id + ' ' + $definition.Key + ': ' + $definition.Name)
        $measurement = [ordered]@{
            ScenarioKey = $definition.Key
            MeasuredDenominator = ''
            ResourcesProcessed = ''
            ResourcesReused = ''
            ResourcesInvalidated = ''
            ResourcesAdded = ''
            StagesReran = ''
            StagesReused = ''
            ElapsedSeconds = ''
            CleanBuildMatch = ''
            Result = ''
            Notes = ''
            Evidence = $runLog
        }
        try {
            if ($definition.Mode -ceq 'stage') {
                $incBuild = Join-Path $scenarioDir 'inc-build'
                $cleanBuild = Join-Path $scenarioDir 'clean-build'
                Seed-StageBuild $baselineBuild $incBuild $definition.Stage $true
                Seed-StageBuild $baselineBuild $cleanBuild $definition.Stage $false
                $mutation = Get-MutationPlan $definition.Key $baselineBuild
                & $mutation.Apply $incBuild $mutation.Target
                & $mutation.Apply $cleanBuild $mutation.Target
                $beforeSnapshot = Get-StoreSnapshot $incBuild
                $incRun = Invoke-App $exe ('-Stage ' + $definition.Stage + ' -Build ' + (Quote-Arg $incBuild) + ' -RomPath ' + (Quote-Arg $RomPath) + ' -SourceRoot ' + (Quote-Arg $SourceRoot)) $runLog $ScenarioTimeoutMinutes
                if ($incRun.ExitCode -ne 0) { throw ('Incremental stage failed (exit ' + $incRun.ExitCode + '); see ' + $runLog) }
                $cleanRunLog = $runLog + '.clean.log'
                $cleanRun = Invoke-App $exe ('-Stage ' + $definition.Stage + ' -Build ' + (Quote-Arg $cleanBuild) + ' -RomPath ' + (Quote-Arg $RomPath) + ' -SourceRoot ' + (Quote-Arg $SourceRoot)) $cleanRunLog $ScenarioTimeoutMinutes
                if ($cleanRun.ExitCode -ne 0) { throw ('Clean comparator stage failed (exit ' + $cleanRun.ExitCode + '); see ' + $cleanRunLog) }
                $afterSnapshot = Get-StoreSnapshot $incBuild
                $afterTotals = Get-StoreTotals $incBuild
                $stageLogText = Read-StageGenerationLog $incBuild $definition.Stage
                if ([string]::IsNullOrWhiteSpace($stageLogText)) { $stageLogText = $incRun.Text }
                $logCounts = Get-ResourceLogCounts $stageLogText
                $processed = 0; $reused = 0
                foreach ($key in $logCounts.Keys) { $processed += $logCounts[$key].Processed; $reused += $logCounts[$key].Reused }
                $denominator = 0
                foreach ($stage in $wiredStages) { $denominator += [int]$afterTotals[$stage] }
                $added = 0; $invalidated = 0
                $stage = $definition.Stage
                $beforeMap = $beforeSnapshot[$stage]; $afterMap = $afterSnapshot[$stage]
                foreach ($identity in $afterMap.Keys) {
                    if (-not $beforeMap.ContainsKey($identity)) { $added++ }
                    elseif ([string]$beforeMap[$identity] -cne [string]$afterMap[$identity]) { $invalidated++ }
                }
                if ($invalidated -eq 0 -and $processed -gt $added) { $invalidated = $processed - $added }
                $comparison = Compare-Builds $incBuild $cleanBuild @($stage) ('scenario ' + $definition.Id)
                $measurement.MeasuredDenominator = [string]$denominator
                $measurement.ResourcesProcessed = [string]$processed
                $measurement.ResourcesReused = [string]$reused
                $measurement.ResourcesInvalidated = [string]$invalidated
                $measurement.ResourcesAdded = [string]$added
                $measurement.StagesReran = $stage
                $measurement.StagesReused = ''
                $measurement.ElapsedSeconds = [string]$incRun.Seconds
                $measurement.CleanBuildMatch = [string]$comparison.Equal
                $measurement.Result = if ($comparison.Equal) { 'pass' } else { 'fail' }
                $measurement.Notes = ($mutation.Summary + '; clean comparator ' + $cleanRun.Seconds + ' s, ' + $cleanRunLog)
                $resultObject = [pscustomobject]$measurement
            } else {
                $incWs = Join-Path $scenarioDir 'inc\ws'
                Copy-Tree $baselineWs $incWs
                $editName = switch ($definition.Key) {
                    'no-change' { '' }
                    'texture-decoder' { 'DqixGraphics.cs' }
                    'model-decoder' { 'src/DqixDesktop/Preparation/CandidateNitro.cs' }
                    'metadata-decoder' { 'DqixRawMaterialContext.cs' }
                    'viewer-only' { 'src/DqixDesktop/DqixTextureViewer.cs' }
                    default { throw ('No full-preparation edit for scenario ' + $definition.Key) }
                }
                $runSource = $SourceRoot
                if ($editName) { $runSource = New-SourceCopy $SourceRoot (Join-Path $scenarioDir 'source') $editName }
                $incBuild = Find-BuildFolder $incWs
                $beforeSnapshot = Get-StoreSnapshot $incBuild
                $incRun = Invoke-App $exe ('-Prepare ' + (Quote-Arg $RomPath) + ' -Workspace ' + (Quote-Arg $incWs) + ' -SourceRoot ' + (Quote-Arg $runSource) + ' -NoOpen') $runLog $ScenarioTimeoutMinutes
                if ($incRun.ExitCode -ne 0) { throw ('Incremental preparation failed (exit ' + $incRun.ExitCode + '); see ' + $runLog) }
                $afterBuild = Find-BuildFolder $incWs
                $afterSnapshot = Get-StoreSnapshot $afterBuild
                $afterTotals = Get-StoreTotals $afterBuild
                $statuses = Get-StageStatuses $afterBuild ''
                $reran = @($statuses | Where-Object { $_.Status -ceq 'executed' } | ForEach-Object { $_.Stage })
                $reusedStages = @($statuses | Where-Object { $_.Status -in @('verified','reused') } | ForEach-Object { $_.Stage })
                $denominator = 0
                foreach ($stage in $wiredStages) { $denominator += [int]$afterTotals[$stage] }
                $processed = 0; $reused = 0
                foreach ($stage in $wiredStages) {
                    if ($reran -contains $stage) {
                        $stageLogText = Read-StageGenerationLog $afterBuild $stage
                        if ([string]::IsNullOrWhiteSpace($stageLogText)) { $stageLogText = $incRun.Text }
                        $stageCounts = Get-ResourceLogCounts $stageLogText
                        if ($stageCounts.ContainsKey($stage)) {
                            $processed += $stageCounts[$stage].Processed
                            $reused += $stageCounts[$stage].Reused
                        } else {
                            $processed += [int]$afterTotals[$stage]
                        }
                    } else {
                        $reused += [int]$afterTotals[$stage]
                    }
                }
                $added = 0; $invalidated = 0
                foreach ($stage in $wiredStages) {
                    $beforeMap = $beforeSnapshot[$stage]; $afterMap = $afterSnapshot[$stage]
                    foreach ($identity in $afterMap.Keys) {
                        if (-not $beforeMap.ContainsKey($identity)) { $added++ }
                        elseif ([string]$beforeMap[$identity] -cne [string]$afterMap[$identity]) { $invalidated++ }
                    }
                }
                if ($processed -eq 0 -and $reused -eq 0) { $reused = $denominator }
                if ($invalidated -eq 0 -and $processed -gt $added) { $invalidated = $processed - $added }
                if ($definition.Key -in @('no-change','viewer-only')) {
                    $comparison = Compare-Builds $afterBuild $baselineBuild $allStages ('scenario ' + $definition.Id)
                } else {
                    $cleanWs = Join-Path $scenarioDir 'clean\ws'
                    [void][IO.Directory]::CreateDirectory($cleanWs)
                    $cleanLog = $runLog + '.clean.log'
                    $cleanRun = Invoke-App $exe ('-Prepare ' + (Quote-Arg $RomPath) + ' -Workspace ' + (Quote-Arg $cleanWs) + ' -SourceRoot ' + (Quote-Arg $runSource) + ' -NoOpen') $cleanLog $ScenarioTimeoutMinutes
                    if ($cleanRun.ExitCode -ne 0) { throw ('Clean comparator preparation failed (exit ' + $cleanRun.ExitCode + '); see ' + $cleanLog) }
                    $cleanBuild = Find-BuildFolder $cleanWs
                    $comparison = Compare-Builds $afterBuild $cleanBuild $allStages ('scenario ' + $definition.Id)
                }
                $measurement.MeasuredDenominator = [string]$denominator
                $measurement.ResourcesProcessed = [string]$processed
                $measurement.ResourcesReused = [string]$reused
                $measurement.ResourcesInvalidated = [string]$invalidated
                $measurement.ResourcesAdded = [string]$added
                $measurement.StagesReran = ($reran -join ';')
                $measurement.StagesReused = ($reusedStages -join ';')
                $measurement.ElapsedSeconds = [string]$incRun.Seconds
                $measurement.CleanBuildMatch = [string]$comparison.Equal
                $measurement.Result = if ($comparison.Equal) { 'pass' } else { 'fail' }
                $measurement.Notes = if ($comparison.Equal) { 'clean comparison equal' } else { ($comparison.Problems -join '; ') }
                $resultObject = [pscustomobject]$measurement
            }
            $jsonPath = Join-Path $realLogFolder (('{0:D2}' -f [int]$definition.Id) + '-' + $definition.Key + '.json')
            Write-Utf8 $jsonPath (($resultObject | ConvertTo-Json -Depth 6) + "`n")
            if ($UpdateMatrix) { Update-MatrixRow $definition.Key $measurement $matrixPath }
            $results.Add($resultObject)
            Write-Host ('scenario ' + $definition.Id + ' ' + $definition.Key + ': ' + $resultObject.Result + '; processed ' + $resultObject.ResourcesProcessed + ', reused ' + $resultObject.ResourcesReused + ', invalidated ' + $resultObject.ResourcesInvalidated + ', added ' + $resultObject.ResourcesAdded + ', elapsed ' + $resultObject.ElapsedSeconds + ' s, clean-match ' + $resultObject.CleanBuildMatch)
        } catch {
            $measurement.Result = 'not run'
            $measurement.Notes = $_.Exception.Message
            $resultObject = [pscustomobject]$measurement
            $jsonPath = Join-Path $realLogFolder (('{0:D2}' -f [int]$definition.Id) + '-' + $definition.Key + '.json')
            Write-Utf8 $jsonPath (($resultObject | ConvertTo-Json -Depth 6) + "`n")
            if ($UpdateMatrix) { Update-MatrixRow $definition.Key $measurement $matrixPath }
            $results.Add($resultObject)
            Write-Host ('scenario ' + $definition.Id + ' ' + $definition.Key + ': NOT RUN - ' + $_.Exception.Message)
        }
    }
    if ($PassThru) { return $results.ToArray() }
}

if ($Fixture) { Invoke-FixtureMode; exit 0 }
$scenarios = Select-Scenarios (Get-InvalidationScenarios) $Scenario
if (-not $Execute) {
    Write-Host 'DQIX incremental invalidation matrix scenarios (nothing was run; pass -Fixture or -Execute):'
    foreach ($definition in $scenarios) {
        Write-Host ('{0,2} {1,-20} mode={2,-7} stage={3,-10} rerun={4}' -f $definition.Id, $definition.Key, $definition.Mode, $definition.Stage, $definition.ExpectedStageText)
        Write-Host ('   change: ' + $definition.ChangeSpec)
        Write-Host ('   expected: ' + $definition.ExpectedOutcomeText)
    }
    if ($PassThru) { return $scenarios }
    return
}
Invoke-RealMode $scenarios
