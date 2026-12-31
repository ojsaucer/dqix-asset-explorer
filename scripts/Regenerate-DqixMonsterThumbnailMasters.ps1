[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$ProfilesPath = '',
    [string]$SheetPath = 'J:\dqix-agent1-thumbnail-stand-2026-12-31\artifacts\monster-thumbnails-stand-alpha.png',
    [string]$CountsPath = 'J:\dqix-agent1-thumbnail-stand-2026-12-31\artifacts\monster-thumbnail-regeneration-counts.json'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if ([string]::IsNullOrWhiteSpace($ProfilesPath)) { $ProfilesPath = Join-Path $PSScriptRoot '..\data\monster-profiles-2026-12-29.json' }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Prepared workspace missing: $Workspace" }
if (!(Test-Path -LiteralPath $ProfilesPath -PathType Leaf)) { throw "Monster profile index missing: $ProfilesPath" }
$checkpoint = Join-Path $Workspace 'checkpoint\viewer-checkpoint.json'
if (!(Test-Path -LiteralPath $checkpoint -PathType Leaf)) { throw "Viewer checkpoint missing: $checkpoint" }
$outDir = Split-Path -Parent $SheetPath
[IO.Directory]::CreateDirectory($outDir) | Out-Null

$profiles = (Get-Content -LiteralPath $ProfilesPath -Raw -Encoding UTF8 | ConvertFrom-Json).Profiles
if (@($profiles).Count -ne 438) { throw "Expected 438 verified monster profiles; got $(@($profiles).Count)." }
$progress = [hashtable]::Synchronized(@{ Phase = ''; Notice = '' })
$token = [Threading.CancellationToken]::None
$startup = & (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $checkpoint -CacheDirectory (Join-Path $Workspace 'VIEWER_USER_DATA\startup-cache') -ProgressState $progress -CancellationToken $token
$options = $startup.Library.ModelOptions
$options.Workspace = [IO.Path]::GetFullPath($Workspace)
$options.CacheDirectory = Join-Path $Workspace 'VIEWER_USER_DATA\model-cache'
$resources = [DqixModelResources]::new($startup.Library, $options)
$note = $null
$index = [DqixModelIndexCache]::Open($resources, $startup.Library, $options, $token, $null, [ref]$note)
if ($null -eq $index -or $index.Contexts.Count -eq 0) { throw 'Prepared model index returned no contexts.' }

$mappings = [Collections.Generic.List[object]]::new()
foreach ($profile in $profiles) {
    $modelRelationships = @($profile.model.relationships | Where-Object { $_.type -ceq 'model' -and $_.state -ceq 'Verified' })
    if ($modelRelationships.Count -ne 1) { throw "Expected one verified model relationship for $($profile.entityId); got $($modelRelationships.Count)." }
    $resourceId = [string]$modelRelationships[0].resourceId
    $contexts = @($index.Contexts | Where-Object { $_.AssetIds.Contains($resourceId) })
    $join = 'resource-id'
    if ($contexts.Count -eq 0) {
        # Some prepared indexes key AssetIds by their containing model context. The verified
        # semantic modelCode and exact model relationship establish the leaf NSBMD name.
        $modelName = [string]$profile.fields.modelCode.Value + '.nsbmd'
        $contexts = @($index.Contexts | Where-Object { $_.OriginalId -ieq $modelName })
        $join = 'verified-model-code-to-exact-member-name'
        if ($contexts.Count -eq 0) {
            $code = [string]$profile.fields.modelCode.Value
            $sourceLeaf = '> ' + $modelName
            $sourcePackage = '> ' + $code + '.mon >'
            $contexts = @($index.Contexts | Where-Object { $_.Source.Contains($sourceLeaf) -and $_.Source.Contains($sourcePackage) })
            $join = 'verified-model-code-to-exact-nested-model-source'
        }
    }
    if ($contexts.Count -ne 1) { throw "Expected one indexed context for $($profile.entityId) -> $resourceId via $join; got $($contexts.Count). Candidates: $(@($contexts | ForEach-Object { $_.Id + '|' + $_.Source + '|' + $_.OriginalId }) -join '; ')." }
    $mappings.Add([pscustomobject]@{ Profile = $profile; Context = $contexts[0]; ResourceId = $resourceId; Join = $join })
}
if ($mappings.Count -ne 438) { throw "Only $($mappings.Count) monster rows mapped to the prepared model index." }

$store = [DqixThumbnailMasterStore]::new($Workspace)
$beforePresent = 0; $beforeStand = 0; $beforeTransparent = 0
$oldPose = [DqixThumbnailPoseChoice]::new(); $oldPose.ClipPolicy = 'stand-else-first'; $oldPose.FramePolicy = '0-50-80-real-alpha'
$oldRender = [DqixThumbnailRenderOptions]::CanonicalMaster(); $oldRender.RecipeVersion = 'dqix-model-raster-11'
foreach ($mapping in $mappings) {
    $oldIdentity = [DqixThumbnailIdentity]::Master($mapping.Context, $oldPose, $oldRender)
    $entry = $null
    if ($store.TryGetEntry($oldIdentity.MasterKey, [ref]$entry) -and $entry.Visible -and (Test-Path -LiteralPath $entry.FilePath -PathType Leaf)) {
        $beforePresent++
        if ($entry.ResolvedPose -and $entry.ResolvedPose.ClipRule -eq 'exact-stand' -and $entry.ResolvedPose.FrameFraction -eq 0) { $beforeStand++ }
        $bmp = [Drawing.Bitmap]::new($entry.FilePath)
        try { if ($bmp.GetPixel(0, 0).A -eq 0) { $beforeTransparent++ } } finally { $bmp.Dispose() }
    }
}

$generator = [DqixThumbnailGenerator]::new($resources)
$generatedKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$failures = [Collections.Generic.List[object]]::new()
$afterStand = 0; $afterTransparent = 0; $afterResolved = 0
$sampleCandidates = [Collections.Generic.List[object]]::new()
try {
    $i = 0
    foreach ($mapping in $mappings) {
        $i++
        $pose = [DqixThumbnailPoseChoice]::new()
        $render = [DqixThumbnailRenderOptions]::CanonicalMaster()
        $identity = [DqixThumbnailIdentity]::Master($mapping.Context, $pose, $render)
        if ($generatedKeys.Add($identity.MasterKey)) {
            $existing = $null
            if (!$store.TryGetEntry($identity.MasterKey, [ref]$existing) -or !$existing.Visible -or !(Test-Path -LiteralPath $existing.FilePath -PathType Leaf)) {
                $request = [DqixThumbnailRequest]::new(); $request.Context = $mapping.Context; $request.Identity = $identity
                $result = $generator.GenerateMaster($request, $token)
                if (!$result.Success -or $null -eq $result.Image) {
                    $failures.Add([pscustomobject]@{ EntityId = $mapping.Profile.entityId; ModelCode = $mapping.Profile.fields.modelCode.Value; Reason = $result.FailureReason; Detail = $result.FailureDetail })
                } else {
                    try { $store.WriteMaster($identity, $result, $token) }
                    finally { $result.Image.Dispose() }
                }
            }
        }
        $entry = $null
        if ($store.TryGetEntry($identity.MasterKey, [ref]$entry) -and $entry.Visible -and (Test-Path -LiteralPath $entry.FilePath -PathType Leaf)) {
            $afterResolved++
            if ($entry.ResolvedPose -and $entry.ResolvedPose.ClipRule -eq 'exact-stand' -and $entry.ResolvedPose.FrameFraction -eq 0) { $afterStand++ }
            $bmp = [Drawing.Bitmap]::new($entry.FilePath)
            try { $transparentCorner = ($bmp.GetPixel(0, 0).A -eq 0); if ($transparentCorner) { $afterTransparent++ } } finally { $bmp.Dispose() }
            $names = @($mapping.Profile.fields.localizedNames.Value)
            $en = ''
            foreach ($name in $names) {
                if ($name -and $name.PSObject.Properties['Language'] -and $name.Language -eq 'en') { $en = [string]$name.Name; break }
                $text = [string]$name
                if ($text -match 'Language=en; Name=([^;]+)') { $en = $Matches[1]; break }
            }
            if (!$en) { $en = [string]$mapping.Profile.fields.modelCode.Value }
            $sampleCandidates.Add([pscustomobject]@{ EntityId = $mapping.Profile.entityId; Name = $en; Code = $mapping.Profile.fields.modelCode.Value; Path = $entry.FilePath; TransparentCorner = $transparentCorner })
        }
        if (($i % 25) -eq 0) { Write-Output "Processed $i/438 monster rows; unique masters=$($generatedKeys.Count), failures=$($failures.Count)." }
    }
} finally { $generator.Dispose(); $store.Dispose() }

# Pick Slime, Dracky, one large Atlas-like monster, and two spread-out rows for the review sheet.
$sampleRows = [Collections.Generic.List[object]]::new()
foreach ($pattern in @('slime', 'dracky', 'atlas')) {
    $hit = @($sampleCandidates | Where-Object { $_.Name -match $pattern } | Select-Object -First 1)
    if ($hit.Count -gt 0 -and !($sampleRows | Where-Object { $_.EntityId -eq $hit[0].EntityId })) { $sampleRows.Add($hit[0]) }
}
foreach ($candidate in @($sampleCandidates | Select-Object -First 20)) {
    if ($sampleRows.Count -ge 5) { break }
    if (!($sampleRows | Where-Object { $_.EntityId -eq $candidate.EntityId })) { $sampleRows.Add($candidate) }
}
if ($sampleRows.Count -ne 5) { throw "Could not select five distinct thumbnail samples; got $($sampleRows.Count)." }
$sheet = [Drawing.Bitmap]::new(960, 700, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [Drawing.Graphics]::FromImage($sheet)
try {
    $graphics.Clear([Drawing.Color]::White)
    $checkerA = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255, 232, 232, 232))
    $checkerB = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255, 190, 190, 190))
    $font = [Drawing.Font]::new('Segoe UI', 11)
    try {
        for ($n = 0; $n -lt 5; $n++) {
            $x = 20 + ($n % 3) * 310; $y = 20 + [Math]::Floor($n / 3) * 330
            for ($cy = 0; $cy -lt 256; $cy += 16) { for ($cx = 0; $cx -lt 256; $cx += 16) { $brush = $checkerA; if (((($cx / 16) + ($cy / 16)) % 2) -ne 0) { $brush = $checkerB }; $graphics.FillRectangle($brush, $x + $cx, $y + $cy, 16, 16) } }
            $image = [Drawing.Bitmap]::new($sampleRows[$n].Path)
            try { $graphics.DrawImage($image, $x, $y, 256, 256) } finally { $image.Dispose() }
            $graphics.DrawString("$($sampleRows[$n].Name) ($($sampleRows[$n].Code))", $font, [Drawing.Brushes]::Black, $x, $y + 262)
        }
    } finally { $checkerA.Dispose(); $checkerB.Dispose(); $font.Dispose() }
    $sheet.Save($SheetPath, [Drawing.Imaging.ImageFormat]::Png)
} finally { $graphics.Dispose(); $sheet.Dispose() }

$summary = [ordered]@{
    SchemaVersion = 1; Workspace = $Workspace; Profiles = 438; MappedRows = $mappings.Count; UniqueMasterKeys = $generatedKeys.Count
    Before = [ordered]@{ Valid3dMasterRows = $beforePresent; StandAtFirstFrame = $beforeStand; TransparentBackground = $beforeTransparent }
    After = [ordered]@{ Valid3dMasterRows = $afterResolved; StandAtFirstFrame = $afterStand; TransparentBackground = $afterTransparent }
    RowsRegenerated = $generatedKeys.Count; Failures = $failures.ToArray(); Samples = $sampleRows.ToArray(); SheetPath = $SheetPath
    CachePath = (Join-Path $Workspace 'VIEWER_USER_DATA\thumbnail-master-v1'); CacheWritten = $true
}
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $CountsPath -Encoding UTF8
Write-Output ($summary | ConvertTo-Json -Depth 4)
