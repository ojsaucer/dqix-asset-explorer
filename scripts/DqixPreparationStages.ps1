# Preparation cache identity model.
#
# One registry declares, for every preparation stage, the output directory, the
# upstream stages whose receipts it consumes, and the exact source files whose
# contents can change that stage's output. Stage keys and the build directory
# name are derived only from these declarations. Application-only files (the
# interactive viewer, research window, launchers, repair tooling, documentation)
# are named explicitly and cannot invalidate prepared data.
#
# Rules enforced by Test-DqixPreparationIncremental.ps1:
#   * every release-allowlisted file is classified exactly once;
#   * every declared dependency exists, is release-allowlisted, and is not
#     application-only;
#   * every stage key changes when the ROM SHA256 changes;
#   * a stage key change always changes the data fingerprint (the build name),
#     because the data fingerprint is the union of all declared dependencies.
#
# Invoke-DqixRomPreparation.ps1 is deliberately NOT a stage dependency: it is
# generic staging, verification and activation code. The invocation that
# produces each stage's bytes is declared here, so a change to how a stage is
# produced always changes that stage's key.

# PowerShell sources the release no longer ships or reads. Their names stay in the identity with
# one fixed value, so a build keeps the fingerprints and stage keys it had when they shipped.
# Their bytes are never hashed, so editing or deleting a script cannot change a build.
$script:DqixLegacySourceValue = 'legacy-script-not-shipped'
$script:DqixLegacySources = [ordered]@{
    stages      = [ordered]@{
        extraction = @('DqixPreparationStages.ps1', 'Extract-DqixRom.ps1')
        fonts      = @('DqixPreparationStages.ps1', 'Export-DqixFontMasks.ps1', 'DqixFileSafety.ps1',
            'Initialize-DqixSymbolsHelpers.ps1')
        symbols    = @('DqixPreparationStages.ps1', 'Export-DqixRomSymbols.ps1', 'Initialize-DqixSymbolsHelpers.ps1')
        textures   = @('DqixPreparationStages.ps1', 'Export-DqixTextures.ps1', 'Verify-DqixDependencies.ps1',
            'Extract-DqixRom.ps1')
        '2d'       = @('DqixPreparationStages.ps1', 'Export-Dqix2D.ps1')
        maps       = @('DqixPreparationStages.ps1', 'Export-DqixMapSources.ps1', 'DqixWorkspace.ps1',
            'DqixFileSafety.ps1')
        candidates = @('DqixPreparationStages.ps1', 'Get-DqixTextureCandidates.ps1', 'DqixGraphicsAdmission.ps1')
        context    = @('DqixPreparationStages.ps1', 'Set-DqixCandidateContext.ps1', 'DqixWorkspaceSourcePaths.ps1')
        metadata   = @('DqixPreparationStages.ps1', 'Add-DqixReplacementMetadata.ps1',
            'Add-DqixVerifiedRawMetadata.ps1', 'DqixWorkspaceSourcePaths.ps1')
        library    = @('DqixPreparationStages.ps1', 'Build-DqixTextureLibrary.ps1',
            'DqixCatalogIntegrity.ps1', 'DqixGraphicsAdmission.ps1')
        checkpoint = @('DqixPreparationStages.ps1', 'New-DqixRomCheckpoint.ps1',
            'DqixCatalogIntegrity.ps1', 'DqixFileSafety.ps1', 'DqixResourcePackages.ps1')
    }
    application = @('Build-DqixRelease.ps1', 'Start-DqixTextureViewer.ps1',
        'Initialize-DqixViewerStartup.ps1', 'Prepare-DqixWorkspace.ps1', 'Invoke-DqixRomPreparation.ps1',
        'DqixDiagnostics.ps1', 'DqixPortableProject.ps1', 'DqixDecompReference.ps1',
        'DqixResearchStore.ps1', 'DqixMonsterRelationshipProvider.ps1', 'DqixBrowserShellModel.ps1',
        'DqixPreparationCache.ps1', 'DqixResearchWorkflow.ps1', 'Open-DqixResearchWindow.ps1',
        'Repair-DqixPreparedWorkspace.ps1', 'Clear-DqixPreparationBuilds.ps1',
        'Open-DqixSourceRepair.ps1', 'Get-DqixMonsterNamingPilot.ps1', 'DqixCitationCheck.ps1')
}

function Get-DqixLegacyStageSources {
    param([Parameter(Mandatory = $true)][string]$Stage)
    # Stage scripts are live inputs declared by dqix-preparation-stages.json and hashed there. Only a
    # script that is no longer present keeps the fixed retired value.
    if (!$script:DqixLegacySources.stages.Contains($Stage)) { return @() }
    $missing = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @($script:DqixLegacySources.stages[$Stage])) {
        if (!(Test-Path -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })) -PathType Leaf)) { $missing.Add($name) }
    }
    return $missing.ToArray()
}

function Get-DqixLegacySourceNames {
    $names = New-Object 'System.Collections.Generic.List[string]'
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($stage in $script:DqixLegacySources.stages.Keys) {
        foreach ($name in @($script:DqixLegacySources.stages[$stage])) {
            if ($seen.Add($name)) { $names.Add($name) }
        }
    }
    foreach ($name in @($script:DqixLegacySources.application)) {
        if ($seen.Add($name)) { $names.Add($name) }
    }
    return $names.ToArray()
}

function Get-DqixPreparationRegistry {
    # One authoritative table shared with the C# pipeline: dqix-preparation-stages.json. Same
    # names, order, folders, files, bodies, scripts and tools in both implementations.
    $tablePath = Join-Path $PSScriptRoot '..\data\dqix-preparation-stages.json'
    if (!(Test-Path -LiteralPath $tablePath -PathType Leaf)) { throw "Shared preparation stage table is missing: $tablePath" }
    $table = Get-Content -LiteralPath $tablePath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($table.SchemaVersion -ne 1) { throw 'Unsupported shared preparation stage table schema.' }
    $stages = [ordered]@{}
    foreach ($row in @($table.Stages)) {
        $name = [string]$row.Name
        if ([string]::IsNullOrWhiteSpace($name) -or [string]::IsNullOrWhiteSpace([string]$row.Directory)) {
            throw 'Shared preparation stage table has an unnamed stage.'
        }
        if ($stages.Contains($name)) { throw "Shared preparation stage table repeats stage: $name" }
        $stages[$name] = [pscustomobject]@{
            Directory = [string]$row.Directory
            Upstream  = @($row.Upstream | ForEach-Object { [string]$_ })
            Files     = @($row.Files | ForEach-Object { [string]$_ })
            Bodies    = @($row.Bodies | ForEach-Object { [string]$_ })
            Scripts   = @($row.Scripts | ForEach-Object { [string]$_ })
            Tools     = @($row.Tools | ForEach-Object { [string]$_ })
        }
    }
    foreach ($stage in $stages.Keys) {
        foreach ($upstream in @($stages[$stage].Upstream)) {
            if (!$stages.Contains($upstream)) { throw "Shared preparation stage $stage names a missing upstream stage: $upstream" }
        }
    }
    return $stages
}

# Release-allowlisted files that cannot change prepared data. Compiling these
# into a stage's helper assembly does not change the bytes that stage writes.
function Get-DqixPreparationApplicationFiles {
    return @(
        'LICENSE', 'THIRD-PARTY-NOTICES.txt', 'README.md', 'DEPENDENCIES.md',
        'dqix-release-files.json', 'dqix-empty-geometry-label-evidence.tsv',
        'Open-DqixTextureViewer.cmd', 'Open-DqixTextureViewer.vbs',
        'DqixSpritePreview.cs', 'DqixTextureExport.cs', 'DqixTextureViewer.cs', 'DqixBrowserAdapter.cs',
        'DqixPreviewTiming.cs', 'DqixSavedSelections.cs', 'DqixViewerStartup.cs',
        'DqixRuntimeResourceRoles.cs', 'DqixModelGeometry.cs', 'DqixModelResources.cs', 'DqixNestedMemberData.cs', 'DqixTextureInspectorModels.cs', 'DqixTextureInspector.cs', 'DqixThumbnailMasterStore.cs', 'DqixThumbnailCache.cs', 'DqixAreaModelManifest.cs',
        'DqixModelPreview.cs', 'DqixEmptyGeometryLabelCatalog.cs', 'DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailScheduler.cs', 'DqixModelRaster.cs', 'DqixPlayerAnimationSampler.cs',
        'DqixPreviewExport.cs', 'DqixMonsterExportPackage.cs', 'DqixAnimatedExport.cs', 'DqixPaletteContexts.cs', 'DqixAssetLinks.cs',
        'DqixAreaScenes.cs','DqixMapGeometryExport.cs', 'DqixDiagnostics.cs', 'DqixAssetCapability.cs',
        'DqixAssetCapabilityAdapter.cs', 'DqixAudioInventory.cs', 'DqixMovieTools.cs', 'DqixMovieResource.cs', 'DqixMobiclip.cs', 'DqixNitroCell.cs', 'DqixNitroCellView.cs', 'DqixCollision.cs', 'DqixCollisionView.cs', 'DqixPlayerAssemblyEvidence.cs',
        'DqixPlayerPreview.cs', 'DqixAssetCoverage.cs', 'DqixEquipmentInventoryModel.cs',
        'DqixScriptStrings.cs',
        'DqixEquipmentInventoryJson.cs', 'DqixPlayerPreviewSession.cs', 'DqixPlayerCompatibilityReport.cs',
        'DqixPlayerAnimationCapture.cs', 'DqixPlayerPreviewRenderAdapter.cs', 'DqixPlayerPreviewMeshProvider.cs',
        'DqixIndexedPlayerMeshProvider.cs', 'DqixPlayerModelContextResolver.cs', 'DqixExplicitMeshProvider.cs',
        'DqixExplicitMeshManifest.cs', 'DqixPlayerStage0.cs', 'DqixPlayerStage0Panel.cs', 'DqixPlayerStage1.cs', 'DqixPlayerPreviewBrowser.cs', 'DqixAudioBrowser.cs', 'DqixAllFilesBrowser.cs', 'DqixResourceAccess.cs', 'DqixGameplayData.cs', 'DqixCovGapExports.cs', 'DqixWork.cs', 'DqixSemanticIndexService.cs', 'DqixMonsterPage.cs', 'DqixEquipmentItemPage.cs',
        'DqixDurableJson.cs', 'DqixPortableProject.cs', 'DqixDecompReference.cs', 'DqixResearchStore.cs',
        'DqixMonsterRelationshipProvider.cs', 'DqixBrowserShellModel.cs', 'DqixPreparationCache.cs', 'DqixDatabaseSchema.cs',
        'DqixResearchWorkflow.cs', 'DqixResearchSession.cs', 'DqixResearchPanel.cs', 'DqixResearchWindow.cs',
        'DqixOverlayEvidence.cs', 'DqixMonsterNamingPilot.cs', 'DqixCitationCheck.cs',
        'dqix-monster-naming-pilot-sources.json', 'dqix-runtime-resource-evidence.json', 'dqix-decomp-leads.json'
    )
}

function ConvertTo-DqixDeclaredName {
    param([string]$Name)
    $n = ($Name -replace '\\','/')
    if ($n -match '^src/DqixDesktop/(.+/)?([^/]+[.]cs)$') { return $Matches[2] }
    if ($n -match '^src/DqixDesktop/Launchers/([^/]+)$') { return $Matches[1] }
    if ($n -match '^data/([^/]+)$') { return $Matches[1] }
    return $Name
}

function Resolve-DqixSourcePath {
    param([string]$Root, [string]$Name)
    $rootPath = [IO.Path]::GetFullPath($Root)
    $direct = Join-Path $rootPath ($Name -replace '/', '\\')
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    if ($Name -match '^src/DqixDesktop/(.+)$') {
        $coreRelative = 'src/DqixCore/' + $Matches[1]
        $coreMapped = Join-Path $rootPath ($coreRelative -replace '/', '\\')
        if (Test-Path -LiteralPath $coreMapped -PathType Leaf) { return $coreMapped }
    }
    if ($Name -notmatch '[\\/]') {
        $desktop = Join-Path $rootPath 'src\DqixDesktop'
        if (Test-Path -LiteralPath $desktop -PathType Container) {
            $found = @(Get-ChildItem -LiteralPath $desktop -Recurse -File -Filter $Name | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1)
            if ($found.Count -gt 0) { return $found[0].FullName }
        }
        $core = Join-Path $rootPath 'src\DqixCore'
        if (Test-Path -LiteralPath $core -PathType Container) {
            $foundCore = @(Get-ChildItem -LiteralPath $core -Recurse -File -Filter $Name | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1)
            if ($foundCore.Count -gt 0) { return $foundCore[0].FullName }
        }
        $candidate = Join-Path (Join-Path $rootPath 'data') $Name
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    return $null
}

function Get-DqixPreparationSpec {
    param([Parameter(Mandatory = $true)][string]$Root)
    $path = Join-Path (Join-Path $Root 'data') 'dqix-release-files.json'
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { $path = Join-Path $Root 'data\dqix-release-files.json' }
    $spec = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    $files = New-Object 'System.Collections.Generic.List[string]'
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($entry in @($spec.Files)) {
        if ([string]::IsNullOrWhiteSpace($entry)) { throw 'Release allowlist contains an empty file name.' }
        if ($null -eq (Resolve-DqixSourcePath -Root $Root -Name ([string]$entry))) { throw "Release allowlisted file is missing: $entry" }
        $declared = ConvertTo-DqixDeclaredName ([string]$entry)
        if ($seen.Add($declared)) { $files.Add($declared) }
    }
    [pscustomobject]@{ Files = $files.ToArray(); ToolPath = [string]$spec.Tool.Path; Root = [IO.Path]::GetFullPath($Root) }
}

function Get-DqixPreparationHashes {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [switch]$Fresh
    )
    $rootPath = [IO.Path]::GetFullPath($Root)
    $cached = Get-Variable -Name DqixPreparationHashMap -Scope Script -ErrorAction SilentlyContinue
    if (!$Fresh -and $null -ne $cached -and $null -ne $cached.Value -and $cached.Value.ContainsKey($rootPath)) {
        return $cached.Value[$rootPath]
    }
    $spec = Get-DqixPreparationSpec -Root $rootPath
    $registry = Get-DqixPreparationRegistry
    # Hash only the inputs a stage actually depends on: declared files, C# bodies, stage scripts and
    # pinned tools. Application-only release files no longer make the build path rehash everything.
    $needed = New-Object 'System.Collections.Generic.List[string]'
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($stage in $registry.Keys) {
        foreach ($name in @(@($registry[$stage].Files) + @($registry[$stage].Bodies) + @($registry[$stage].Scripts) + @($registry[$stage].Tools))) {
            if (![string]::IsNullOrWhiteSpace([string]$name) -and $seen.Add([string]$name)) { $needed.Add([string]$name) }
        }
    }
    if (![string]::IsNullOrWhiteSpace($spec.ToolPath) -and $seen.Add($spec.ToolPath)) { $needed.Add($spec.ToolPath) }
    $hashes = [ordered]@{}
    foreach ($relative in $needed.ToArray()) {
        $path = Resolve-DqixSourcePath -Root $rootPath -Name $relative
        if ($null -eq $path -or !(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Preparation stage input is missing: $relative" }
        $hashes[$relative] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    if ($null -eq $cached) { $script:DqixPreparationHashMap = @{} } elseif ($null -eq $cached.Value) { $script:DqixPreparationHashMap = @{} }
    $script:DqixPreparationHashMap[$rootPath] = $hashes
    return $hashes
}

function ConvertTo-DqixPreparationCanonicalHash {
    param([Parameter(Mandatory = $true)][string]$Text)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-', '').ToLowerInvariant()
    } finally { $sha.Dispose() }
}

# The build folder is named after the ROM only, exactly as PreparationIdentity.BuildFor in C#:
# SHA256("dqix-build-1\n" + ROM SHA256), first 12 hex. A stage dependency change reuses the same
# folder and redoes only the stages whose own key moved; it no longer strands every other stage.
# -Force keeps an explicit fresh-build escape hatch with a random suffix.
function Get-DqixPreparationBuildName {
    param(
        [Parameter(Mandatory = $true)][string]$RomSHA256,
        [switch]$Force
    )
    if ($RomSHA256 -notmatch '^[a-f0-9]{64}$') { throw 'A full ROM SHA256 is required for the preparation build name.' }
    $name = 'b-' + (ConvertTo-DqixPreparationCanonicalHash ("dqix-build-1`n" + $RomSHA256)).Substring(0, 12)
    if ($Force) { $name += '-' + [guid]::NewGuid().ToString('N').Substring(0, 8) }
    return $name
}

# Shared path rule for stage outputs: new files record paths relative to the build folder, and
# readers accept relative paths, active-build absolute paths and paths from an older build.
$script:DqixStagePathAnchors = @('UNPACKED', 'FONT_MASK_LIBRARY', 'SYMBOL_LIBRARY_ROM', 'TEXTURE_EXPORT',
    'TEXTURE_2D', 'TEXTURE_MAPS', 'TEXTURE_WRAPPED', 'TEXTURE_CANDIDATES', 'TEXTURE_CONTEXT',
    'TEXTURE_METADATA', 'TEXTURE_LIBRARY', 'TEXTURE_EFFECTS', 'checkpoint', 'UNIVERSAL_INVENTORY', 'evidence')
function ConvertTo-DqixBuildRelativePath {
    param([string]$Root, [string]$Path)
    if ([string]::IsNullOrEmpty($Path)) { return '' }
    if (![IO.Path]::IsPathRooted($Path)) { return $Path }
    $full = [IO.Path]::GetFullPath($Path)
    $tree = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($full -ieq $tree) { return '.' }
    if ($full.StartsWith($tree + '\', [StringComparison]::OrdinalIgnoreCase)) { return $full.Substring($tree.Length + 1) }
    $parts = $full.Replace('\', '/').Split([char[]]@('/'), [StringSplitOptions]::RemoveEmptyEntries)
    for ($start = 0; $start -lt $parts.Length; $start++) {
        if ($script:DqixStagePathAnchors -contains $parts[$start]) {
            return ($parts[$start..($parts.Length - 1)] -join '\')
        }
    }
    return $Path
}
function Resolve-DqixBuildPath {
    param([string]$Root, [string]$Path)
    if ([string]::IsNullOrEmpty($Path)) { return '' }
    $tree = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if (![IO.Path]::IsPathRooted($Path)) { return [IO.Path]::GetFullPath((Join-Path $tree ($Path -replace '/', '\'))) }
    $full = [IO.Path]::GetFullPath($Path)
    if ($full -ieq $tree -or $full.StartsWith($tree + '\', [StringComparison]::OrdinalIgnoreCase)) { return $full }
    $relative = ConvertTo-DqixBuildRelativePath $tree $full
    if ($relative -match '^[A-Za-z]:' -or [IO.Path]::IsPathRooted($relative)) { return $full }
    return [IO.Path]::GetFullPath((Join-Path $tree ($relative -replace '/', '\')))
}

function Get-DqixPreparationIdentity {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$RomSHA256,
        [hashtable]$Hashes,
        [switch]$Fresh
    )
    if ($RomSHA256 -notmatch '^[a-f0-9]{64}$') { throw 'A full ROM SHA256 is required for the preparation identity.' }
    $rootPath = [IO.Path]::GetFullPath($Root)
    $spec = Get-DqixPreparationSpec -Root $rootPath
    if ($null -eq $Hashes) { $Hashes = Get-DqixPreparationHashes -Root $rootPath -Fresh:$Fresh }
    $registry = Get-DqixPreparationRegistry
    $application = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($name in @(Get-DqixPreparationApplicationFiles)) {
        if (-not $application.Add($name)) { throw "Application-only classification repeats: $name" }
        $applicationPath = Resolve-DqixSourcePath -Root $rootPath -Name $name
        if ($null -eq $applicationPath) { throw "Application-only entry is not a shippable file: $name" }
    }
    $allowlisted = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($name in $spec.Files) { [void]$allowlisted.Add($name) }
    foreach ($name in $application) {
        if (!$allowlisted.Contains($name)) { throw "Application-only entry is not release-allowlisted: $name" }
    }
    foreach ($name in $spec.Files) {
        if ($application.Contains($name)) { continue }
        $owner = $false
        foreach ($stage in $registry.Keys) { if (@($registry[$stage].Files) -ccontains $name) { $owner = $true; break } }
        if (!$owner) { throw "Release-allowlisted file is not classified for preparation invalidation: $name" }
    }
    $dataFiles = New-Object 'System.Collections.Generic.List[string]'
    $dataSeen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    $stageDependencies = [ordered]@{}
    foreach ($stage in $registry.Keys) {
        $dependencies = New-Object 'System.Collections.Generic.List[object]'
        foreach ($name in @($registry[$stage].Files)) {
            if (!$allowlisted.Contains($name)) { throw "Stage $stage depends on a file that is not release-allowlisted: $name" }
            if ($application.Contains($name)) { throw "Stage $stage depends on an application-only file: $name" }
            if (!$Hashes.Contains($name)) {
                $matchingBody = @($registry[$stage].Bodies | Where-Object { (ConvertTo-DqixDeclaredName ([string]$_)) -ceq $name } | Select-Object -First 1)
                if ($matchingBody.Count -gt 0 -and $Hashes.Contains([string]$matchingBody[0])) { $Hashes[$name] = [string]$Hashes[[string]$matchingBody[0]] }
            }
            if (!$Hashes.Contains($name) -or [string]::IsNullOrWhiteSpace([string]$Hashes[$name])) { throw "Stage $stage dependency has no verified hash: $name" }
            $dependencies.Add([pscustomobject]@{ Path = $name; SHA256 = [string]$Hashes[$name] })
            if ($dataSeen.Add($name)) { $dataFiles.Add($name) }
        }
        foreach ($name in @($registry[$stage].Bodies)) {
            if (!$Hashes.Contains($name) -or [string]::IsNullOrWhiteSpace([string]$Hashes[$name])) { throw "Stage $stage body has no verified hash: $name" }
            $dependencies.Add([pscustomobject]@{ Path = $name; SHA256 = [string]$Hashes[$name] })
            if ($dataSeen.Add($name)) { $dataFiles.Add($name) }
        }
        foreach ($name in @($registry[$stage].Scripts)) {
            if (!$Hashes.Contains($name) -or [string]::IsNullOrWhiteSpace([string]$Hashes[$name])) { throw "Stage $stage script has no verified hash: $name" }
            $dependencies.Add([pscustomobject]@{ Path = $name; SHA256 = [string]$Hashes[$name] })
            if ($dataSeen.Add($name)) { $dataFiles.Add($name) }
        }
        foreach ($name in @($registry[$stage].Tools)) {
            if (!$Hashes.Contains($name) -or [string]::IsNullOrWhiteSpace([string]$Hashes[$name])) { throw "Stage $stage tool has no verified hash: $name" }
            $dependencies.Add([pscustomobject]@{ Path = $name; SHA256 = [string]$Hashes[$name] })
            if ($dataSeen.Add($name)) { $dataFiles.Add($name) }
        }
        foreach ($name in @(Get-DqixLegacyStageSources $stage)) {
            $dependencies.Add([pscustomobject]@{ Path = $name; SHA256 = [string]$script:DqixLegacySourceValue })
            if ($dataSeen.Add($name)) { $dataFiles.Add($name) }
        }
        $stageDependencies[$stage] = $dependencies.ToArray()
    }
    $legacyNames = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($name in @(Get-DqixLegacySourceNames)) { [void]$legacyNames.Add($name) }
    $dataLines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @($dataFiles.ToArray() | Sort-Object)) {
        $value = if ($Hashes.Contains($name)) { [string]$Hashes[$name] } elseif ($legacyNames.Contains($name)) { [string]$script:DqixLegacySourceValue } else { throw "Stage input has no verified hash: $name" }
        $dataLines.Add($name + ':' + $value)
    }
    # The ROM identity is part of the data identity so that a stage key can never
    # change without the build directory name changing with it.
    $dataFingerprint = ConvertTo-DqixPreparationCanonicalHash ("dqix-data-fingerprint-2`n" + $RomSHA256 + "`n" + ($dataLines.ToArray() -join "`n"))
    $applicationLines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @(@($spec.Files) + @($script:DqixLegacySources.application) | Sort-Object)) {
        $value = if ($legacyNames.Contains($name)) { [string]$script:DqixLegacySourceValue } elseif ($Hashes.Contains($name)) { [string]$Hashes[$name] } else { 'application-only-untracked' }
        $applicationLines.Add($name + ':' + $value)
    }
    $applicationLines.Add('tool:' + [string]$Hashes[$spec.ToolPath])
    $applicationFingerprint = ConvertTo-DqixPreparationCanonicalHash ($applicationLines.ToArray() -join "`n")
    $stageKeys = [ordered]@{}
    $pending = New-Object 'System.Collections.Generic.List[string]'
    foreach ($stage in $registry.Keys) { $pending.Add($stage) }
    $guard = 0
    while ($pending.Count -gt 0) {
        if ($guard++ -gt 64) { throw 'Preparation stage dependency graph does not converge.' }
        foreach ($stage in @($pending)) {
            $ready = $true
            foreach ($upstream in @($registry[$stage].Upstream)) {
                if (!$stageKeys.Contains($upstream)) { $ready = $false }
            }
            if (!$ready) { continue }
            $lines = New-Object 'System.Collections.Generic.List[string]'
            $lines.Add('dqix-stage-key-1')
            $lines.Add($stage)
            $lines.Add($RomSHA256)
            foreach ($dependency in @($stageDependencies[$stage] | Sort-Object -Property Path)) {
                $lines.Add($dependency.Path + ':' + $dependency.SHA256)
            }
            foreach ($upstream in @($registry[$stage].Upstream | Sort-Object)) {
                $lines.Add('upstream:' + $upstream + ':' + $stageKeys[$upstream])
            }
            $stageKeys[$stage] = ConvertTo-DqixPreparationCanonicalHash ($lines.ToArray() -join "`n")
            [void]$pending.Remove($stage)
        }
    }
    [pscustomobject]@{
        SchemaVersion          = 1
        Registry               = $registry
        RomSHA256              = $RomSHA256
        DataFiles              = $dataFiles.ToArray()
        ApplicationFiles       = @($application | Sort-Object)
        StageDependencies      = $stageDependencies
        StageKeys              = $stageKeys
        DataFingerprint        = $dataFingerprint
        ApplicationFingerprint = $applicationFingerprint
        ToolSHA256             = [string]$Hashes[$spec.ToolPath]
    }
}
