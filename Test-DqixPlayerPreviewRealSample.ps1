[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CompileAll2.ps1')
$root = (Get-Location).Path
$provider = [DqixExplicitMeshProvider]::new()
$manifest = Join-Path $root 'DQIX_DATA\evidence\player-model-samples-full-v2\manifest.json'
$index = Join-Path $root 'DQIX_DATA\evidence\index\equipment-inventory-index.json'
# These two files are built from the ROM into a local evidence bundle and are not committed, so a clean
# checkout has none. Name that by name instead of failing on a file that will not ship.
if (!(Test-Path -LiteralPath $manifest) -or !(Test-Path -LiteralPath $index)) {
    Write-Output ('SKIP: the real player-model sample bundle is not in this checkout (' + $manifest + '). It is built from the ROM and is not committed, so the real Rusty Sword render cases did not run.')
    return
}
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
