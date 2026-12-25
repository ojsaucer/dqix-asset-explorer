[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')
$root = (Get-Location).Path
$workspaceRoot = Join-Path $root 'DQIX_DATA'
$manifest = Join-Path $workspaceRoot 'evidence\player-model-samples-full-v2\manifest.json'
$index = Join-Path $workspaceRoot 'evidence\index\equipment-inventory-index.json'
$hasRealBundle = (Test-Path -LiteralPath $manifest -PathType Leaf) -and (Test-Path -LiteralPath $index -PathType Leaf)

if ($hasRealBundle) {
    $provider = [DqixExplicitMeshProvider]::new()
    [DqixExplicitMeshManifest]::LoadInto($manifest, $provider)
    $model = [DqixEquipmentInventoryJson]::Load($index)
    $row = @($model.Rows | Where-Object { $_.DisplayName -eq 'Rusty Sword' })[0]
    if ($null -eq $row) { throw 'Rusty Sword inventory row missing' }
    $row.Slot = 'weapon'; $row.ThreeDStatus = '3d-compatible'; $row.Compatibility = 'yes'
    $mesh = $provider.Resolve($row, [Threading.CancellationToken]::None)
    if ($mesh.Parts.Count -eq 0 -or [string]::IsNullOrEmpty($mesh.Parts[0].TexturePath) -or !(Test-Path -LiteralPath $mesh.Parts[0].TexturePath -PathType Leaf)) { throw 'real sample texture was not hash-bound and resolved' }
    $session = [DqixPlayerPreviewSession]::new()
    if (!$session.Select($row)) { throw 'Rusty Sword selection rejected' }
    $service = [DqixPlayerPreviewRenderService]::new($provider)
    $bitmap = $service.Render($session, '', 256, 192, [Threading.CancellationToken]::None)
    try {
        if ($null -eq $bitmap -or $bitmap.Width -ne 256 -or $bitmap.Height -ne 192) { throw 'real sample render dimensions invalid' }
        Write-Output 'PASS: real Rusty Sword sample resolved and rendered'
    }
    finally { if ($bitmap) { $bitmap.Dispose() } }
    $before = $service.Render($session, '', 256, 192, [Threading.CancellationToken]::None)
    try {
        $beforeHash = [DqixPlayerAnimationSampler]::Hash($before)
        $session.Camera.Zoom(-0.1)
        $after = $service.Render($session, '', 256, 192, [Threading.CancellationToken]::None)
        try {
            if ([DqixPlayerAnimationSampler]::Hash($after) -eq $beforeHash) { throw 'camera zoom did not change the rendered frame' }
        }
        finally { $after.Dispose() }
    }
    finally { $before.Dispose() }
    Write-Output 'PASS: real sample camera zoom changes rendered frame'
}
else {
    # These two files are built from the ROM into a local evidence bundle and are not committed, so a clean
    # checkout has none. Name that by name instead of failing on a file that will not ship.
    Write-Output ('SKIP the real player-model sample bundle is not in this checkout (' + $manifest + '). It is built from the ROM and is not committed, so the real Rusty Sword render cases did not run.')
}

# ---- Headless Player Preview first-open proof against real prepared workspaces ----

function Assert-True([bool]$Condition, [string]$Label, [string]$Detail = '') {
    if ($Condition) { return }
    if ([string]::IsNullOrEmpty($Detail)) { throw ('FAIL: ' + $Label) }
    throw ('FAIL: ' + $Label + ' (' + $Detail + ')')
}

function Find-Apicula([string]$WorkspacePath) {
    $candidates = @(
        $env:DQIX_APICULA,
        (Join-Path $WorkspacePath 'Runtime\tools\apicula-latest-windows\apicula.exe'),
        (Join-Path $root 'apicula-latest-windows\apicula.exe'),
        (Join-Path $root 'Runtime\tools\apicula-latest-windows\apicula.exe')
    )
    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    return ''
}

function Invoke-FirstOpenProof {
    param([string]$Label, [string]$WorkspacePath, [string]$EvidenceRoot, [string]$ConverterPath, [string]$ExpectedMode, [int]$ExpectedManifests)
    $scratch = Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-firstopen-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $scratch -Force | Out-Null
    try {
        $manifestDir = if ([string]::IsNullOrEmpty($EvidenceRoot)) { Join-Path $scratch 'no-evidence' } else { Join-Path $EvidenceRoot 'evidence' }
        $books = [Dqix.Data.DqixRow[]]@()
        $library = [DqixViewerLibrary]::new($books, $books, $manifestDir, [string[]]@())
        $appDir = Join-Path $scratch 'app'
        New-Item -ItemType Directory -Path $appDir -Force | Out-Null
        $options = [DqixModelOptions]::new()
        $options.Workspace = $WorkspacePath
        # A clean application folder: it holds no sibling DQIX_DATA evidence bundle, as a shipped bundle does not.
        $options.CodeDirectory = $appDir
        if (![string]::IsNullOrEmpty($ConverterPath)) { $options.ConverterPath = $ConverterPath }
        $library.ModelOptions = $options
        $viewerData = Join-Path $scratch 'VIEWER_USER_DATA'
        $viewer = [DqixTextureViewer]::new($library, $viewerData)
        try {
            $viewer.SuppressErrorDialogs = $true
            $viewer.NavigateTo('Player Preview')
            $panel = $viewer.PlayerStage0Panel
            $browser = $viewer.PlayerPreviewBrowser
            $ws = $panel.ResolvedWorkspace
            Write-Output ("RESOLVED[$Label]: configured=$($panel.Configured) mode=$($panel.ResolvedInputMode) failure=$($panel.ConfigureFailure)")
            if ($null -ne $ws) {
                Write-Output ("RESOLVED[$Label]: workspaceRoot=$($ws.WorkspaceRoot)")
                Write-Output ("RESOLVED[$Label]: buildDirectory=$($ws.BuildDirectory)")
                Write-Output ("RESOLVED[$Label]: dataDirectory=$($ws.DataDirectory)")
                Write-Output ("RESOLVED[$Label]: pd=$($ws.PdArchive) pc=$($ws.PcArchive) mp=$($ws.MpArchive)")
                Write-Output ("RESOLVED[$Label]: wpnpos=$($ws.WeaponPositionPath)")
                Write-Output ("RESOLVED[$Label]: converter=$($ws.ConverterPath) cacheRoot=$($ws.CacheRoot)")
                Write-Output ("RESOLVED[$Label]: manifests=$($ws.ManifestPaths.Count) inventoryIndex=$($ws.InventoryIndexPath)")
                Write-Output ("RESOLVED[$Label]: lookedIn=$($ws.LookedInText())")
            }
            Assert-True $panel.Configured "first open configured the assembled player: $Label" $panel.ConfigureFailure
            Assert-True ($panel.ResolvedInputMode -eq $ExpectedMode) "input mode is ${ExpectedMode} ($Label)" $panel.ResolvedInputMode
            Assert-True ($null -ne $ws -and $ws.DataDirectory.Length -gt 0) "resolver named the data directory: $Label" ''
            Assert-True ((Test-Path -LiteralPath $ws.PdArchive) -and (Test-Path -LiteralPath $ws.PcArchive) -and (Test-Path -LiteralPath $ws.WeaponPositionPath)) "resolver named the existing archives: $Label" ''
            Assert-True ($ws.ManifestPaths.Count -eq $ExpectedManifests) "manifest count is ${ExpectedManifests} ($Label)" ([string]$ws.ManifestPaths.Count)
            Assert-True ($ws.CacheRoot -eq $viewerData) "converted cache stays under viewer data: $Label" $ws.CacheRoot

            $rigBox = $panel.Controls.Find('Stage0Rig', $true)[0]
            $weaponBox = $panel.Controls.Find('Stage0WeaponPosition', $true)[0]
            Assert-True ($rigBox.Items.Count -eq 2 -and $rigBox.SelectedIndex -eq 0 -and [string]$rigBox.Items[0] -match 'chara_pd' -and [string]$rigBox.Items[1] -match 'chara_pc') "first open selects chara_pd with a chara_pc switch: $Label" ''
            Assert-True ($weaponBox.Items.Count -eq 2 -and $weaponBox.SelectedIndex -eq 0 -and [string]$weaponBox.Items[0] -eq 'In hand' -and [string]$weaponBox.Items[1] -eq 'On back') "first open selects the sword in hand with an on-back switch: $Label" ''
            Assert-True ($panel.PlaybackPlaying -and $null -ne $panel.SelectedClip -and $panel.SelectedClip.Name -eq 'md0201m' -and $panel.Stage2Clips.Count -gt 0) "first open plays the chara_pd idle clip md0201m: $Label" ''

            Assert-True (!$browser.DiagnosticVisible -and $browser.Stage0Visible) "assembled preview is the landing view: $Label" ''
            $toggle = $browser.Controls.Find('ShowDiagnosticPreview', $true)[0]
            Assert-True (-not $toggle.Checked) "diagnostic toggle is off: $Label" ''
            Assert-True ($browser.Controls.Find('InventoryIndexPath', $true).Count -eq 0 -and $browser.Controls.Find('LoadInventory', $true).Count -eq 0 -and $viewer.Controls.Find('PlayerPreviewMissingNote', $true).Count -eq 0) "no manual inventory-index controls or missing note: $Label" ''
            $heading = $viewer.Controls.Find('SectionHeading', $true)
            $headingText = if ($heading.Count -gt 0) { $heading[0].Text } else { '' }
            Assert-True ($headingText -eq 'Player Preview - assembled chara_pd / chara_pc') "section heading names the assembled player: $Label" $headingText

            $statusText = $panel.Stage0StatusText
            foreach ($member in @('d_b090.nsbmd', 'd_p090.nsbmd', 'd_a090.nsbmd', 'd_f004.nsbmd', 'd_h030c.nsbmd', 'd_w024.nsbmd')) {
                Assert-True ($statusText.Contains($member)) "status names the dressed base/head/sword member ${member} ($Label)" $statusText
            }
            Assert-True ($statusText -match 'Hand -> bone weaponR') "sword starts in the hand on weaponR: $Label" $statusText
            Write-Output ("FIRSTOPEN[$Label]: rig=$([string]$rigBox.Items[$rigBox.SelectedIndex]) sword=$([string]$weaponBox.Items[$weaponBox.SelectedIndex]) clip=$($panel.SelectedClip.Name) clips=$($panel.Stage2Clips.Count) playing=$($panel.PlaybackPlaying)")
            Write-Output ("STATUS[$Label]: " + $statusText)

            $png = Join-Path $scratch 'first-open.png'
            Assert-True ($panel.RenderStage0ToFile($png)) "render to PNG succeeded: $Label" $panel.Stage0StatusText
            $rendered = [System.Drawing.Bitmap]::FromFile($png)
            try {
                $corner = $rendered.GetPixel(0, 0)
                $background = [System.Drawing.Color]::FromArgb(28, 32, 42)
                $nonBackground = 0
                for ($y = 0; $y -lt $rendered.Height; $y += 4) {
                    for ($x = 0; $x -lt $rendered.Width; $x += 4) {
                        if ($rendered.GetPixel($x, $y).ToArgb() -ne $background.ToArgb()) { $nonBackground++ }
                    }
                }
                Assert-True ($rendered.Width -eq 512 -and $rendered.Height -eq 512) "render is 512x512: $Label" ''
                Assert-True ($corner.R -eq 28 -and $corner.G -eq 32 -and $corner.B -eq 42) "background is RGB 28,32,42: $Label" ''
                Assert-True ($nonBackground -gt 40) "render shows the assembled player over the background: $Label" ''
                Write-Output ("RENDER[$Label]: 512x512 background=$($corner.R),$($corner.G),$($corner.B) nonBackground=$nonBackground")
            } finally { $rendered.Dispose() }

            $canvas = $panel.Controls.Find('Stage0Canvas', $true)[0]
            $beforeHash = [DqixPlayerAnimationSampler]::Hash($canvas.Image)
            $advanced = $panel.AdvanceStage0Playback(0.08)
            $afterHash = [DqixPlayerAnimationSampler]::Hash($canvas.Image)
            Assert-True ($advanced -and $beforeHash -ne $afterHash) "idle playback advances and changes the frame: $Label" ''
            Write-Output ("PLAYBACK[$Label]: frame=$($panel.PlaybackFrame) time=$($panel.PlaybackTimeSeconds) imageChanged=$($beforeHash -ne $afterHash)")

            $panel.SetSelection(1, 1)
            Assert-True ($panel.Stage0StatusText -match 'chara_pc' -and $panel.Stage0StatusText -match 'Back -> bone chest') "chara_pc switch places the sword on the back at bone chest: $Label" $panel.Stage0StatusText
            Assert-True ($null -ne $panel.SelectedClip -and $panel.SelectedClip.Name -eq 'stand') "chara_pc opens on its stand idle clip: $Label" ''
            $clipBox = $panel.Controls.Find('Stage0Clip', $true)[0]
            Assert-True ($panel.SelectedClip.RigId -eq 'chara_pc' -and @($panel.Stage2Clips | Where-Object { $_.RigId -ne 'chara_pc' }).Count -eq 0 -and @($panel.Stage2Clips).Count -eq $clipBox.Items.Count) "chara_pc switch leaves only chara_pc clips in the picker: $Label" ''
            # Stepped playback must keep advancing after a rig switch instead of freezing on frame 0.
            $panel.SetSmoothMotion($false)
            $panel.SetSelection(1, 1)
            $switchTime = $panel.PlaybackTimeSeconds
            $tickMethod = [DqixPlayerStage0Panel].GetMethod('OnPlaybackTick', [Reflection.BindingFlags]'Instance,NonPublic')
            $tickMethod.Invoke($panel, @())
            Start-Sleep -Milliseconds 240
            $tickMethod.Invoke($panel, @())
            Assert-True ($panel.PlaybackTimeSeconds -gt $switchTime -and $panel.PlaybackFrame -ne 0 -and $panel.SelectedClip.RigId -eq 'chara_pc') "chara_pc stepped playback advances after the rig switch: $Label" ("time=$($panel.PlaybackTimeSeconds) frame=$($panel.PlaybackFrame)")
            $panel.SetSmoothMotion($true)
            Assert-True ($panel.Stage0StatusText.Contains('p_b090.nsbmd') -and $panel.Stage0StatusText.Contains('p_f004.nsbmd') -and $panel.Stage0StatusText.Contains('p_w024.nsbmd')) "chara_pc status names its base, face and sword members: $Label" $panel.Stage0StatusText
            $pcPng = Join-Path $scratch 'chara-pc-back.png'
            Assert-True ($panel.RenderStage0ToFile($pcPng)) "chara_pc on-back render to PNG succeeded: $Label" $panel.Stage0StatusText
            $pcRendered = [System.Drawing.Bitmap]::FromFile($pcPng)
            try {
                $pcBackground = [System.Drawing.Color]::FromArgb(28, 32, 42)
                $pcNonBackground = 0
                for ($y = 0; $y -lt $pcRendered.Height; $y += 4) {
                    for ($x = 0; $x -lt $pcRendered.Width; $x += 4) {
                        if ($pcRendered.GetPixel($x, $y).ToArgb() -ne $pcBackground.ToArgb()) { $pcNonBackground++ }
                    }
                }
                Assert-True ($pcNonBackground -gt 40) "chara_pc on-back frame shows the assembled player: $Label" ''
                Write-Output ("SWITCH[$Label]: chara_pc clip=$($panel.SelectedClip.Name) onBack=$([bool]($panel.Stage0StatusText -match 'Back -> bone chest')) nonBackground=$pcNonBackground")
            } finally { $pcRendered.Dispose() }

            $panel.SetSelection(0, 1)
            Assert-True ($panel.Stage0StatusText -match 'chara_pd' -and $panel.Stage0StatusText -match 'Back -> bone chest' -and $null -ne $panel.SelectedClip -and $panel.SelectedClip.Name -eq 'md0201m') "chara_pd keeps its idle clip with the sword on the back: $Label" $panel.Stage0StatusText
            Assert-True ($panel.SelectedClip.RigId -eq 'chara_pd' -and @($panel.Stage2Clips | Where-Object { $_.RigId -ne 'chara_pd' }).Count -eq 0 -and @($panel.Stage2Clips).Count -eq $clipBox.Items.Count) "chara_pd switch back leaves only chara_pd clips in the picker: $Label" ''
            $panel.SetSelection(0, 0)
            Assert-True ($panel.Stage0StatusText -match 'chara_pd' -and $panel.Stage0StatusText -match 'Hand -> bone weaponR') "chara_pd returns to the sword in hand: $Label" $panel.Stage0StatusText

            Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkspacePath 'player-preview'))) "converted cache did not write into the workspace: $Label" ''
            if ($ExpectedMode -eq 'runtime-converted') {
                Assert-True (Test-Path -LiteralPath (Join-Path $viewerData 'player-preview\player-preview-manifest.json')) "runtime converter wrote its manifest under viewer data: $Label" ''
                Assert-True (Test-Path -LiteralPath (Join-Path $viewerData 'player-preview\4a12bb78abbc0e26\d_b090\d_b090.dae')) "runtime converter wrote converted geometry under viewer data: $Label" ''
            }
            if ($null -ne $ws -and $ws.InventoryIndexPath.Length -gt 0) {
                $rowsControl = $browser.Controls.Find('EquipmentRows', $true)[0]
                Assert-True ($rowsControl.Items.Count -gt 0) "inventory index auto-loaded behind the hidden diagnostic view: $Label" ''
            }
        } finally { $viewer.Dispose() }
    } finally {
        if (Test-Path -LiteralPath $scratch) { Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

$proofRan = $false
$baseWorkspace = ''
$baseEvidence = ''

# 1) The real prepared workspace in this checkout with converter manifests, read-only.
if ($hasRealBundle) {
    Invoke-FirstOpenProof -Label 'DQIX_DATA-manifests' -WorkspacePath $workspaceRoot -EvidenceRoot $workspaceRoot -ConverterPath '' -ExpectedMode 'manifests' -ExpectedManifests 2
    $proofRan = $true
    $baseWorkspace = $workspaceRoot
    $baseEvidence = $workspaceRoot
}

# 2) Optional extra workspace named by the caller (for example Jay's earlier-build workspace with no evidence).
$extra = $env:DQIX_PLAYER_PREVIEW_WORKSPACE
$extraPath = ''
if (![string]::IsNullOrWhiteSpace($extra)) {
    $extraPath = [IO.Path]::GetFullPath($extra)
    $extraHasManifests = Test-Path -LiteralPath (Join-Path $extraPath 'evidence\player-model-samples-full-v2\manifest.json') -PathType Leaf
    $extraMode = if ($extraHasManifests) { 'manifests' } else { 'runtime-converted' }
    $extraManifests = if ($extraHasManifests) { 2 } else { 0 }
    $extraEvidence = if ($extraHasManifests) { $extraPath } else { '' }
    $extraConverter = Find-Apicula $extraPath
    Invoke-FirstOpenProof -Label 'env-workspace' -WorkspacePath $extraPath -EvidenceRoot $extraEvidence -ConverterPath $extraConverter -ExpectedMode $extraMode -ExpectedManifests $extraManifests
    $proofRan = $true
    if ([string]::IsNullOrEmpty($baseWorkspace)) { $baseWorkspace = $extraPath; $baseEvidence = $extraEvidence }
}

# 3) A workspace made without evidence manifests (the earlier-build layout), built from real archives in a
#    temp folder so the accepted workspace is never written. It must convert at runtime and cache under
#    viewer data.
if (![string]::IsNullOrEmpty($baseWorkspace)) {
    $baseResolved = [DqixPlayerStage0Workspace]::Resolve([string[]]@($baseWorkspace), '', '')
    if ($baseResolved.HasArchives) {
        $copyScratch = Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-noevidence-' + [Guid]::NewGuid().ToString('N'))
        try {
            $copyData = Join-Path $copyScratch 'a5bbe96f69256d97\b-copy\UNPACKED\data\data'
            New-Item -ItemType Directory -Path (Join-Path $copyData 'pack_lv5') -Force | Out-Null
            New-Item -ItemType Directory -Path (Join-Path $copyData 'bin') -Force | Out-Null
            Copy-Item -LiteralPath $baseResolved.PdArchive -Destination (Join-Path $copyData 'pack_lv5\chara_pd.gp2')
            Copy-Item -LiteralPath $baseResolved.PcArchive -Destination (Join-Path $copyData 'pack_lv5\chara_pc.gp2')
            if (-not [string]::IsNullOrEmpty($baseResolved.MpArchive) -and (Test-Path -LiteralPath $baseResolved.MpArchive -PathType Leaf)) {
                Copy-Item -LiteralPath $baseResolved.MpArchive -Destination (Join-Path $copyData 'pack_lv5\chara_mp.gp2')
            }
            Copy-Item -LiteralPath $baseResolved.WeaponPositionPath -Destination (Join-Path $copyData 'bin\wpnpos.bin')
            $converter = Find-Apicula $baseWorkspace
            if ([string]::IsNullOrEmpty($converter)) {
                Write-Output 'NOT RUN: no-evidence workspace first-open proof; the Apicula converter is not present.'
            } else {
                Invoke-FirstOpenProof -Label 'no-evidence-runtime-converted' -WorkspacePath $copyScratch -EvidenceRoot '' -ConverterPath $converter -ExpectedMode 'runtime-converted' -ExpectedManifests 0
                $proofRan = $true
            }
        } finally {
            if (Test-Path -LiteralPath $copyScratch) { Remove-Item -LiteralPath $copyScratch -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
}

if (-not $proofRan) {
    Write-Output 'SKIP no prepared workspace is available for the headless Player Preview first-open proof. Set DQIX_PLAYER_PREVIEW_WORKSPACE to a prepared workspace, or run from a checkout with DQIX_DATA. The first-open proof did not run.'
    Write-Output 'NOT RUN: extra prepared-workspace first-open proof (set DQIX_PLAYER_PREVIEW_WORKSPACE to an extra prepared workspace to run it).'
}
