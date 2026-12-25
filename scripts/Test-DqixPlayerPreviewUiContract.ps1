<#
.SYNOPSIS
Bounded contract test for the Player Preview browser, inventory model, and session.

The browser is compiled against a tiny render-service shim so this test covers the
UI contract without decoding assets or starting a renderer.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$checks = 0

function Assert([string]$Name, [bool]$Condition) {
    if (!$Condition) { throw "FAIL: $Name" }
    $script:checks++
}

$contractFiles = @(
    'DqixEquipmentInventoryModel.cs',
    'DqixEquipmentInventoryJson.cs',
    'DqixPlayerPreview.cs',
    'DqixPlayerPreviewSession.cs',
    'DqixPlayerPreviewBrowser.cs'
) | ForEach-Object { $n=$_; $dqixHit=@(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $n -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root $n } }

$shim = Join-Path $env:TEMP ('DqixPlayerPreviewUiContract-' + [Guid]::NewGuid().ToString('N') + '.cs')
@'
using System;
using System.Drawing;
using System.Threading;

public interface IDqixPlayerPreviewMeshProvider { }

public sealed class DqixPlayerPreviewRenderService
{
    public DqixPlayerPreviewRenderService(IDqixPlayerPreviewMeshProvider provider)
    {
        if (provider == null) throw new ArgumentNullException("provider");
    }

    public Bitmap Render(DqixPlayerPreviewSession session, string targetSkeletonId, int width, int height, CancellationToken token)
    {
        if (session == null) throw new ArgumentNullException("session");
        token.ThrowIfCancellationRequested();
        return new Bitmap(width, height);
    }
}
'@ | Set-Content -LiteralPath $shim -Encoding ASCII

try {
    Add-Type -Path ($contractFiles + $shim) -ReferencedAssemblies @(
        'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions'
    ) -ErrorAction Stop
}
finally {
    Remove-Item -LiteralPath $shim -Force -ErrorAction SilentlyContinue
}

# Inventory model contract: unknown rows remain visible data, but are not selectable.
$model = [DqixEquipmentInventoryModel]::new()
$unknown = [DqixEquipmentInventoryRow]@{
    RowId = 'unknown-row'; DisplayName = 'Unproven helm'; Slot = 'head'
    Compatibility = 'unknown'; ThreeDStatus = 'unknown'
}
$proven = [DqixEquipmentInventoryRow]@{
    RowId = 'proven-row'; DisplayName = 'Verified helm'; Slot = 'head'
    Compatibility = 'yes'; ThreeDStatus = '3d-compatible'; SourceHash = 'sha256:verified'
}
$model.Add($unknown)
$model.Add($proven)
Assert 'model retains unknown row' ($model.Rows.Count -eq 2 -and $model.VisibleRows.Count -eq 2)

$session = [DqixPlayerPreviewSession]::new()
Assert 'unknown row rejected' (!$session.Select($unknown))
Assert 'unknown row not selected' (!$session.Selected.ContainsKey('head'))
Assert 'proven row selected' ($session.Select($proven))
Assert 'proven row is selected' ($session.Selected['head'].RowId -eq 'proven-row')

# Camera orbit and zoom are bounded by the session contract.
$session.Camera.Orbit(360, 1000)
$session.Camera.Orbit(-720, -2000)
$session.Camera.Zoom(-1000)
Assert 'camera pitch lower bound' ($session.Camera.Pitch -eq -89.0)
Assert 'camera yaw remains orbitable' ($session.Camera.Yaw -eq -360.0)
Assert 'camera minimum distance' ($session.Camera.Distance -eq 0.1)
$session.Camera.Zoom(1000)
Assert 'camera maximum distance' ($session.Camera.Distance -eq 100.0)

# PNG is a one-frame request and validates dimensions/count; unrelated formats fail.
$png = $session.CreateCapture('PNG', 640, 480, 30)
Assert 'png request normalized' ($png.Format -eq 'png' -and $png.FrameCount -eq 1)
$badPngDimension = $false
try { [void]$session.CreateCapture('png', 0, 480, 1) } catch { $badPngDimension = $true }
Assert 'png dimensions validated' $badPngDimension
$badPngFrames = $false
try { [void]$session.CreateCapture('png', 640, 480, 0) } catch { $badPngFrames = $true }
Assert 'png frame count validated' $badPngFrames

# GIF cannot be accepted merely because a name exists; evidence must be present.
$gifRejected = $false
try { [void]$session.CreateCapture('gif', 320, 240, 12) } catch { $gifRejected = $true }
Assert 'gif rejected without animation evidence' $gifRejected
Assert 'animation cannot be selected without evidence' (!$session.SetAnimation('run', $false))
Assert 'gif remains rejected after unsupported animation' $(!($session.AnimationEvidenceAvailable))
Assert 'animation evidence enables selection' ($session.SetAnimation('run', $true))
$gif = $session.CreateCapture('gif', 320, 240, 12)
Assert 'gif request has requested frame count' ($gif.Format -eq 'gif' -and $gif.FrameCount -eq 12 -and $gif.NormalizedEnd -eq 1.0)

# Compile/use the browser surface and verify repeated disposal is safe.
$browser = [DqixPlayerPreviewBrowser]::new()
try {
    Assert 'browser control name' ($browser.Name -eq 'PlayerPreviewBrowser')
    Assert 'browser exposes camera state' ($null -ne $browser.Controls.Find('CameraState', $true)[0])
    $toggle = $browser.Controls.Find('ShowDiagnosticPreview', $true)[0]
    Assert 'diagnostic preview toggle exists and is off by default' ($null -ne $toggle -and $toggle -is [System.Windows.Forms.CheckBox] -and !$toggle.Checked -and !$browser.DiagnosticVisible)
    Assert 'manual inventory-index textbox is gone' ($browser.Controls.Find('InventoryIndexPath', $true).Count -eq 0)
    Assert 'manual inventory-index Load button is gone' ($browser.Controls.Find('LoadInventory', $true).Count -eq 0)
    $heading = $browser.Controls.Find('PlayerPreviewHeading', $true)[0]
    Assert 'landing heading names the assembled player, not controlled samples' ($null -ne $heading -and $heading.Text -match 'assembled chara_pd / chara_pc' -and $heading.Text -notmatch 'controlled samples')
    $stageHost = [System.Windows.Forms.Panel]::new()
    $stageHost.Name = 'FakeStage0Host'
    $browser.SetStage0Panel($stageHost)
    Assert 'assembled preview is the landing view by default' ($browser.Stage0Visible -and !$browser.DiagnosticVisible)
    $browser.SetDiagnosticVisible($true)
    Assert 'diagnostic preview opens only through the switch' ($browser.DiagnosticVisible -and $toggle.Checked -and !$browser.Stage0Visible)
    $browser.SetDiagnosticVisible($false)
    Assert 'diagnostic preview closes back to the assembled view' (!$browser.DiagnosticVisible -and !$toggle.Checked -and $browser.Stage0Visible)
}
finally {
    $browser.Dispose()
    $browser.Dispose()
}

Write-Host "PASS: $checks Player Preview UI contract checks"
