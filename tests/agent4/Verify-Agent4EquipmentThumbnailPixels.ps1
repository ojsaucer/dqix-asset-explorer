# Agent 4 pixel check of the Equipment & Items thumbnails (release fc4357a).
# Runs in Windows PowerShell 5.1 -STA with the release head worktree, the real prepared
# workspace and the real universal inventory (read only). It builds the real viewer headless
# (Initialize-DqixViewerStartup + DqixTextureViewer), opens the Equipment & Items tab, turns
# on thumbnail mode, loads the inventory into the All Files page and compares decoded tile
# pixels with the existing model preview path and the canonical image bytes.
# None of this is a GUI view: the window is off screen and no person looked at it.
[CmdletBinding()]
param(
    [string]$Worktree = '',
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$Inventory = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
if (!$Worktree) { $Worktree = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$Worktree = (Resolve-Path $Worktree).Path
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$script:checks = 0; $script:passes = 0; $script:fails = New-Object 'System.Collections.Generic.List[string]'
function Check([string]$Name, [bool]$Value, [string]$Detail = '') {
    $script:checks++
    if ($Value) { $script:passes++; Write-Output ("PASS " + $Name + $(if ($Detail) { ' | ' + $Detail } else { '' })) }
    else { $script:fails.Add($Name + $(if ($Detail) { ' | ' + $Detail } else { '' })); Write-Output ("FAIL " + $Name + $(if ($Detail) { ' | ' + $Detail } else { '' })) }
}
function Get-Field($Object, [string]$Name) {
    $type = $Object.GetType()
    while ($null -ne $type) {
        $field = $type.GetField($Name, [Reflection.BindingFlags]'Instance,NonPublic,Public')
        if ($null -ne $field) { return $field.GetValue($Object) }
        $type = $type.BaseType
    }
    throw ('No field ' + $Name)
}
function ReadPixels($Bitmap) {
    $rect = New-Object Drawing.Rectangle 0, 0, $Bitmap.Width, $Bitmap.Height
    $data = $Bitmap.LockBits($rect, [Drawing.Imaging.ImageLockMode]::ReadOnly, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $bytes = New-Object 'byte[]' ($data.Stride * $Bitmap.Height)
        [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
        return ,$bytes
    } finally { $Bitmap.UnlockBits($data) }
}
function PixelInfo($Bitmap) {
    $bytes = ReadPixels $Bitmap
    $opaque = 0; $colors = @{}
    for ($i = 0; $i -lt $bytes.Length; $i += 4) {
        $a = $bytes[$i + 3]
        if ($a -gt 0) { $opaque++; $colors["{0},{1},{2},{3}" -f $bytes[$i+2], $bytes[$i+1], $bytes[$i], $a] = 1 }
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
    return [pscustomobject]@{ Width = $Bitmap.Width; Height = $Bitmap.Height; Opaque = $opaque; Colors = $colors.Count; Sha = $hash; Text = ("{0}x{1} opaquePixels={2} distinctColors={3} sha={4}" -f $Bitmap.Width, $Bitmap.Height, $opaque, $colors.Count, $hash) }
}
$cache = Join-Path $Workspace ('VIEWER_USER_DATA' + [char]47 + 'startup-cache')
$state = @{}
$token = [Threading.CancellationToken]::None
$checkpoint = Join-Path $Workspace 'checkpoint\viewer-checkpoint.json'
try {
    $result = & (Join-Path $Worktree 'scripts\Initialize-DqixViewerStartup.ps1') -CheckpointPath $checkpoint -DataWorkspace $Workspace -CacheDirectory $cache -ProgressState $state -CancellationToken $token
    $lib = $result.Library
    $sel = Join-Path $env:TEMP ('a4-px-sel-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    $viewer = New-Object DqixTextureViewer $lib, $sel
    $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
    $viewer.Location = New-Object Drawing.Point(-20000, -20000)
    $viewer.ShowInTaskbar = $false
    $viewer.Show(); [Windows.Forms.Application]::DoEvents()
    $tabs = $viewer.Controls.Find('InspectorTabs', $true)[0]
    $tabs.SelectedTab = $tabs.TabPages['EquipmentItemsTab']
    [Windows.Forms.Application]::DoEvents()
    $eq = $viewer.EquipmentItemsBrowser
    $all = $viewer.AllFilesBrowser
    $all.SetInventoryPath($Inventory)
    $loaded = $all.LoadInventory($Inventory)
    [Windows.Forms.Application]::DoEvents()
    Write-Output ("INVENTORY loaded={0} entries={1}" -f $loaded, $(if ($all.Inventory) { $all.Inventory.Entries.Count } else { 0 }))
    $eq.ViewMode = 'thumbnails'
    $tiles = Get-Field $eq 'thumbnails'; $images = Get-Field $eq 'thumbImages'
    $tileByEntity = @{}
    function Collect-Tile([string]$EntityId, [int]$TimeoutMs) {
        $eq.SearchText = $EntityId
        [Windows.Forms.Application]::DoEvents()
        $drained = $eq.WaitForThumbnails($TimeoutMs)
        foreach ($item in $tiles.Items) {
            $eid = $item.Tag.Entity.EntityId
            if ($item.ImageIndex -ge 0) { $tileByEntity[$eid] = (New-Object Drawing.Bitmap $images.Images[$item.ImageIndex]) }
        }
        return $drained
    }

    # ---- 1. model rows on first open of the tab, then after the Models tab exists ----
    [void](Collect-Tile 'equipment:20024' 60000)
    $causeOnOpen = $eq.ThumbnailCauseOf('equipment:20024')
    Write-Output ("ON_TAB_OPEN modelBrowserNull={0} hasTile={1} images={2} cause=[{3}]" -f ($null -eq $viewer.ModelBrowser), $tileByEntity.ContainsKey('equipment:20024'), $images.Images.Count, $causeOnOpen)
    Check 'On first open of the Equipment & Items tab, the tab creates the model browser and the model row shows its picture' (($null -ne $viewer.ModelBrowser) -and $tileByEntity.ContainsKey('equipment:20024') -and $causeOnOpen -eq '') ("modelBrowserNull={0} hasTile={1} cause=[{2}] images={3}" -f ($null -eq $viewer.ModelBrowser), $tileByEntity.ContainsKey('equipment:20024'), $causeOnOpen, $images.Images.Count)
    $ensure = $viewer.GetType().GetMethod('EnsureModels', [Reflection.BindingFlags]'Instance,NonPublic')
    $ensure.Invoke($viewer, @())
    [Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 1500
    [Windows.Forms.Application]::DoEvents()
    [void]$eq.WaitForThumbnails(5000)
    $eq.SearchText = 'equipment:13170'
    [Windows.Forms.Application]::DoEvents(); [void]$eq.WaitForThumbnails(5000)
    $eq.SearchText = 'equipment:20024'
    [Windows.Forms.Application]::DoEvents(); [void]$eq.WaitForThumbnails(5000)
    $tileByEntity.Clear()
    foreach ($item in $tiles.Items) { if ($item.Tag.Entity.EntityId -eq 'equipment:20024' -and $item.ImageIndex -ge 0) { $tileByEntity['equipment:20024'] = (New-Object Drawing.Bitmap $images.Images[$item.ImageIndex]) } }
    $causeAfter = $eq.ThumbnailCauseOf('equipment:20024')
    Write-Output ("AFTER_MODELS_TAB_NO_REFRESH modelBrowserNull={0} hasTile={1} cause=[{2}] images={3}" -f ($null -eq $viewer.ModelBrowser), $tileByEntity.ContainsKey('equipment:20024'), $causeAfter, $images.Images.Count)
    Check 'After the Models tab is visited, the model row shows its picture without a manual refresh' ($tileByEntity.ContainsKey('equipment:20024') -and $causeAfter -eq '') ("hasTile={0} cause=[{1}]" -f $tileByEntity.ContainsKey('equipment:20024'), $causeAfter)
    $eq.RefreshThumbnails()
    [void]$eq.WaitForThumbnails(60000)
    $tileByEntity.Clear()
    [void](Collect-Tile 'equipment:20024' 60000)
    Check 'Explicit RefreshThumbnails after the Models tab gives the model picture' ($tileByEntity.ContainsKey('equipment:20024') -and $eq.ThumbnailCauseOf('equipment:20024') -eq '')

    # ---- 2. model rows: tile pixels against the existing model preview path ----
    $mb = $viewer.ModelBrowser
    $idx = $eq.Index
    $modelSamples = @('equipment:20024', 'equipment:13162', 'equipment:16256', 'equipment:21009', 'equipment:12193', 'equipment:20025')
    $modelMatched = 0; $modelCompared = 0
    foreach ($eid in $modelSamples) {
        [void](Collect-Tile $eid 60000)
        $ent = $idx.Get($eid)
        $res = $null
        foreach ($r in $ent.Resources) { if ($r.Role -eq 'model' -and $r.Confidence -eq 'verified') { $res = $r; break } }
        if ($null -eq $res) { foreach ($r in $ent.Resources) { if ($r.Role -eq 'model') { $res = $r; break } } }
        if ($null -eq $res) { Check ("Model sample {0} has a model resource" -f $eid) $false; continue }
        $text = ($res.RelativePath).Replace('/', '\').Trim()
        if ($text.StartsWith('UNPACKED\', [StringComparison]::OrdinalIgnoreCase)) { $text = $text.Substring(9) }
        if ($text.StartsWith('data\data\', [StringComparison]::OrdinalIgnoreCase)) { $text = $text.Substring(5) }
        $bang = $text.IndexOf('!')
        if ($bang -ge 0) { $text = $text.Substring(0, $bang) + ' > ' + $text.Substring($bang + 1) }
        $cause = ''
        $ref = $mb.TryRenderResourceThumbnail($text, $res.ResourceId, 48, 48, [Threading.CancellationToken]::None, [ref]$cause)
        if ($null -eq $ref) { Check ("Model sample {0} renders through TryRenderResourceThumbnail" -f $eid) $false $cause; continue }
        $refInfo = PixelInfo $ref; $ref.Dispose()
        $tile = $null; if ($tileByEntity.ContainsKey($eid)) { $tile = $tileByEntity[$eid] }
        if ($null -eq $tile) { Check ("Model sample {0} tile exists" -f $eid) $false; continue }
        $tileInfo = PixelInfo $tile; $tile.Dispose()
        $modelCompared++
        if ($tileInfo.Sha -ceq $refInfo.Sha -and $tileInfo.Opaque -gt 0) { $modelMatched++ }
        Write-Output ("MODEL {0} resource={1} confidence={2} source=[{3}] tile=[{4}] reference=[{5}]" -f $eid, $res.ResourceId, $res.Confidence, $text, $tileInfo.Text, $refInfo.Text)
    }
    Check ("Model tile pixels equal the existing model preview path output for {0} of {1} sampled rows" -f $modelMatched, $modelSamples.Count) ($modelCompared -eq $modelSamples.Count -and $modelMatched -eq $modelSamples.Count) ("matched={0} compared={1}" -f $modelMatched, $modelCompared)

    # ---- 3. icon rows: which branch and does the tile show a picture? ----
    $findAsset = [DqixTextureViewer].GetMethod('FindTextureAsset', [Reflection.BindingFlags]'Static,NonPublic')
    foreach ($eid in @('equipment:13170', 'equipment:18000')) {
        $tileByEntity.Clear()
        [void](Collect-Tile $eid 60000)
        $ent = $idx.Get($eid); $icon = $null
        foreach ($r in $ent.Resources) { if ($r.Role -eq 'icon') { $icon = $r; break } }
        if ($null -eq $icon) { Check ("Icon sample {0} has an icon resource" -f $eid) $false; continue }
        $row = $all.Inventory.Find($icon.ResourceId)
        $asset = $findAsset.Invoke($null, @($lib, $row))
        $nativeOpaque = -1; $nativeText = ''
        if ($null -ne $asset) {
            try { $native = $lib.ReadNative($asset); $ni = PixelInfo $native; $native.Dispose(); $nativeOpaque = $ni.Opaque; $nativeText = $ni.Text } catch { $nativeText = 'read failed: ' + $_.Exception.Message }
        }
        $tile = $null; if ($tileByEntity.ContainsKey($eid)) { $tile = $tileByEntity[$eid] }
        $tileText = 'no tile'; $tileOpaque = -1
        if ($null -ne $tile) { $ti = PixelInfo $tile; $tileOpaque = $ti.Opaque; $tileText = $ti.Text; $tile.Dispose() }
        $cause = $eq.ThumbnailCauseOf($eid)
        Write-Output ("ICON {0} iconResource={1} path=[{2}] branch={3} asset=[{4}] native=[{5}] tile=[{6}] cause=[{7}]" -f $eid, $icon.ResourceId, $(if ($row) { $row.OriginalPath } else { '' }), $(if ($null -ne $asset) { 'canonicalTexture' } else { 'spritePath' }), $(if ($asset) { $asset.Id } else { '' }), $nativeText, $tileText, $cause)
        Check ("Icon sample {0}: a tile with no cause line has visible pixels" -f $eid) ($tileOpaque -gt 0 -or $cause.Length -gt 0) ("tileOpaquePixels={0} cause=[{1}]" -f $tileOpaque, $cause)
    }
    $viewer.Close(); $viewer.Dispose()
    try { [void][IO.Directory]::Delete($sel, $true) } catch { }
    Write-Output ("RESULT total={0} pass={1} fail={2}" -f $script:checks, $script:passes, $script:fails.Count)
    foreach ($f in $script:fails) { Write-Output ("FAILED: " + $f) }
    $code = if ($script:fails.Count -eq 0) { 0 } else { 1 }
    exit $code
} catch {
    Write-Output ("PIXEL_CHECK_FAILED: " + $_.Exception.ToString())
    exit 2
}
