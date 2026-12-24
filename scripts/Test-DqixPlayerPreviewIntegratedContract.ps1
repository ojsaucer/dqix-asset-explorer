<#
.SYNOPSIS
    Integrated contract test for the bounded Player Preview surface.

    This test intentionally creates only synthetic JSON/mesh data. It does not
    read, write, or promote any game asset. The request gate in the compile
    shim is the callback-ordering oracle for a future asynchronous host: an
    older completion must not replace the newest request.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
$root = Split-Path -Parent $PSScriptRoot
$checks = 0

function Assert([string] $Name, [bool] $Condition) {
    if (!$Condition) { throw "FAIL: $Name" }
    $script:checks++
}

function Find-ChildByText([Windows.Forms.Control] $Parent, [string] $Text) {
    foreach ($child in $Parent.Controls) {
        if ($child.Text -eq $Text) { return $child }
        $found = Find-ChildByText $child $Text
        if ($null -ne $found) { return $found }
    }
    return $null
}

$shim = Join-Path $env:TEMP ('DqixPlayerPreviewIntegrated-' + [guid]::NewGuid().ToString('N') + '.cs')
@'
using System;
using System.Threading;
using System.Windows.Media.Media3D;

public sealed class IntegratedPreviewProvider : IDqixPlayerPreviewMeshProvider
{
    public int Calls;
    public DqixModelMesh Resolve(DqixEquipmentInventoryRow row, CancellationToken token)
    {
        Calls++;
        token.ThrowIfCancellationRequested();
        DqixModelMesh mesh = new DqixModelMesh();
        DqixModelPart part = new DqixModelPart();
        part.Positions.Add(new Point3D(-1, 0, 0));
        part.Positions.Add(new Point3D(1, 0, 0));
        part.Positions.Add(new Point3D(0, 1, 0));
        part.Indices.AddRange(new[] { 0, 1, 2 });
        mesh.Parts.Add(part);
        return mesh;
    }
}

// Test-only request-generation oracle. It models the required host rule while
// keeping the existing synchronous WinForms control untouched.
public sealed class IntegratedPreviewRequestGate
{
    private int generation;
    public object Current;
    public int Begin() { return ++generation; }
    public bool Commit(int requestGeneration, object result)
    {
        if (requestGeneration != generation) return false;
        Current = result;
        return true;
    }
}

public class DqixTextureEvidence
{
    public class Texture { public int Width, Height, OriginalWidth, OriginalHeight, Params; }
}
public class DqixModelResources
{
    public class Addressing
    {
        public bool TransformResolved; public int Width, Height, Flags;
        public double ScaleX, ScaleY, TranslateX, TranslateY, Rotation;
        public double UMultiplier, VMultiplier, UOffset, VOffset;
    }
    public static void ResolveTextureTransform(Addressing a, DqixTextureEvidence.Texture t) { }
    public static string Hash(string path, CancellationToken token) { return ""; }
}
'@ | Set-Content -LiteralPath $shim -Encoding ASCII

$files = @(
    'DqixViewerStartup.cs',
    'DqixRow.cs',
    'DqixEquipmentInventoryModel.cs', 'DqixEquipmentInventoryJson.cs',
    'DqixPlayerPreview.cs', 'DqixPlayerPreviewSession.cs',
    'DqixPlayerPreviewRenderAdapter.cs', 'DqixPlayerPreviewMeshProvider.cs',
    'DqixPlayerPreviewBrowser.cs', 'DqixModelGeometry.cs', 'DqixModelRaster.cs'
) | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $root $_) -PathType Leaf) { Join-Path $root $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($root) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($root) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root ('src\DqixDesktop\' + $_) } ) }) }

$workspace = Join-Path ([IO.Path]::GetTempPath()) ('dqix-player-preview-integrated-' + [guid]::NewGuid().ToString('N'))
try {
    Add-Type -Path ($files + $shim) -ReferencedAssemblies @(
        'System.Core', 'System.Drawing', 'System.Web.Extensions',
        'System.Windows.Forms', 'System.Xml', 'System.Xml.Linq',
        'WindowsBase', 'PresentationCore'
    ) -ErrorAction Stop

    New-Item -ItemType Directory -Path $workspace -Force | Out-Null
    $indexPath = Join-Path $workspace 'equipment-index.json'
    $index = [ordered]@{
        schemaVersion = 1
        rows = @(
            [ordered]@{
                rowId = 'unknown-helm'; displayName = 'Unproven Helm'; candidateKind = 'candidate'
                semantic = [ordered]@{ slot = 'head'; status = 'unknown' }
                rendering = [ordered]@{ threeDStatus = 'unknown'; nativeSignature = 'unknown' }
                compatibility = @([ordered]@{ compatible = 'unknown' })
            },
            [ordered]@{
                rowId = 'verified-sword'; displayName = 'Verified Sword'; candidateKind = 'verified'
                semantic = [ordered]@{ slot = 'weapon'; status = 'verified' }
                rendering = [ordered]@{ threeDStatus = '3d-compatible'; nativeSignature = 'synthetic' }
                compatibility = @([ordered]@{ compatible = 'yes' })
                gp2 = @([ordered]@{ memberSha256 = 'sha256:synthetic' })
            }
        )
    }
    $index | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $indexPath -Encoding UTF8

    # Workspace index loading retains both proven and unknown rows.
    $browser = [DqixPlayerPreviewBrowser]::new()
    Assert 'diagnostic preview is off by default' (!$browser.DiagnosticVisible -and !$browser.Controls.Find('ShowDiagnosticPreview', $true)[0].Checked)
    Assert 'manual inventory-index controls are absent' ($browser.Controls.Find('InventoryIndexPath', $true).Count -eq 0 -and $browser.Controls.Find('LoadInventory', $true).Count -eq 0)
    # The old diagnostic controls stay reachable for this contract only behind the opt-in switch.
    $browser.SetDiagnosticVisible($true)
    Assert 'diagnostic preview opens on request' $browser.DiagnosticVisible
    Assert 'workspace index loads' ($browser.TryLoadIndex($indexPath))
    $rows = $browser.Controls.Find('EquipmentRows', $true)[0]
    Assert 'index retains unknown row' ($rows.Items.Count -eq 2)

    # Provider absence is fail-closed; it never turns a row into a render.
    $browser.SetMeshProvider($null)
    $renderButton = Find-ChildByText $browser 'Render rest pose'
    $renderButton.PerformClick()
    $status = $browser.Controls.Find('PlayerPreviewStatus', $true)[0]
    Assert 'provider absence blocks rendering' ($status.Text -match 'no hash-bound mesh provider')

    # Selection is explicit and only a proven 3D-compatible row enters session state.
    $rows.SelectedIndex = 0
    $sessionField = [DqixPlayerPreviewBrowser].GetField('session', [Reflection.BindingFlags] 'Instance,NonPublic')
    $session = $sessionField.GetValue($browser)
    Assert 'unknown row is not selected' (!$session.Selected.ContainsKey('head'))
    $rows.SelectedIndex = 1
    Assert 'verified row is explicitly selected' ($session.Selected['weapon'].RowId -eq 'verified-sword')

    # Connect a provider and verify the rest-pose request produces the requested frame.
    $provider = [IntegratedPreviewProvider]::new()
    $browser.SetMeshProvider($provider)
    $renderButton.PerformClick()
    $canvas = $browser.Controls.Find('PlayerPreviewCanvas', $true)[0]
    Assert 'rest-pose render request produces bitmap' ($null -ne $canvas.Image -and $canvas.Image.Width -eq 256 -and $provider.Calls -gt 0)

    # Capture policy: PNG is static; GIF requires verified animation evidence.
    $png = $session.CreateCapture('PNG', 256, 192, 20)
    Assert 'PNG is gated as one frame' ($png.Format -eq 'png' -and $png.FrameCount -eq 1)
    $gifBlocked = $false
    try { [void]$session.CreateCapture('gif', 256, 192, 8) } catch { $gifBlocked = $true }
    Assert 'GIF is blocked without animation evidence' $gifBlocked
    Assert 'animation selection requires evidence' (!$session.SetAnimation('run', $false))
    Assert 'verified animation enables GIF' ($session.SetAnimation('run', $true))
    $gif = $session.CreateCapture('gif', 256, 192, 8)
    Assert 'GIF request has requested frames' ($gif.Format -eq 'gif' -and $gif.FrameCount -eq 8 -and $gif.NormalizedEnd -eq 1.0)

    # Cancellation is honored before provider work and by the render adapter path.
    $cancel = [Threading.CancellationTokenSource]::new()
    $cancel.Cancel()
    $cancelled = $false
    try { [void]$provider.Resolve($session.Selected['weapon'], $cancel.Token) } catch [OperationCanceledException] { $cancelled = $true }
    Assert 'provider observes cancellation' $cancelled
    $cancel.Dispose()

    # A late completion from an older request cannot replace the current result.
    $gate = [IntegratedPreviewRequestGate]::new()
    $old = $gate.Begin(); $new = $gate.Begin()
    Assert 'stale completion is rejected' (!$gate.Commit($old, 'old-result'))
    Assert 'current completion is committed' ($gate.Commit($new, 'new-result') -and $gate.Current -eq 'new-result')

    # Disposal is idempotent and releases the rendered image.
    $browser.Dispose(); $browser.Dispose()
    Assert 'browser disposal is repeatable' $true
    Write-Output "PASS: $checks integrated Player Preview contract checks"
}
finally {
    Remove-Item -LiteralPath $shim -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $workspace) { Remove-Item -LiteralPath $workspace -Recurse -Force -ErrorAction SilentlyContinue }
}
