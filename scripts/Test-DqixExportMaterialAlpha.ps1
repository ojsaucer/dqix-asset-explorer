# Failing-first headless test for export material transparency (Jay defect 1, 2026-12-27).
# The shared DqixExportMaterialAlpha rule decides the glTF alphaMode/baseColorFactor and the OBJ
# d/map_d values for both the model and map scene exporters. Every case below matches what the
# preview rasterizer draws: opaque textures stay OPAQUE, binary 0/255 alpha is a MASK cutout,
# partial alpha is BLEND, NativeAlpha 1..30 scales alpha only with real alpha evidence, and
# NativeAlpha 0 hides a part unless the whole model is hidden at rest (preview ignore-alpha fallback).
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($null -eq ('DqixExportMaterialAlpha' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }
$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Classify([bool]$Missing, [bool]$Flat, [int]$NativeAlpha, [bool]$Evidence, [bool]$Any, [bool]$Partial, [bool]$Zero, [bool]$AllHidden) {
    [double]$factor = 0.0
    $mode = [DqixExportMaterialAlpha]::Classify($Missing, $Flat, $NativeAlpha, $Evidence, $Any, $Partial, $Zero, $AllHidden, [ref]$factor)
    return [pscustomobject]@{ Mode = [string]$mode; Factor = $factor }
}

$opaque = Classify $false $false 31 $false $false $false $false $false
Assert 'Opaque texture NativeAlpha 31 exports OPAQUE with factor 1' ($opaque.Mode -eq 'Opaque' -and [Math]::Abs($opaque.Factor - 1.0) -lt 1e-9)

$binary = Classify $false $false 31 $true $true $false $true $false
Assert 'Binary 0/255 texture alpha exports MASK, not BLEND' ($binary.Mode -eq 'Mask' -and [Math]::Abs($binary.Factor - 1.0) -lt 1e-9)

$partial = Classify $false $false 31 $true $true $true $false $false
Assert 'Partial texture alpha exports BLEND with factor 1' ($partial.Mode -eq 'Blend' -and [Math]::Abs($partial.Factor - 1.0) -lt 1e-9)

$partialAndZero = Classify $false $false 31 $true $true $true $true $false
Assert 'Texture with partial and zero texels exports BLEND (not cutout)' ($partialAndZero.Mode -eq 'Blend' -and [Math]::Abs($partialAndZero.Factor - 1.0) -lt 1e-9)

$fade = Classify $false $false 10 $true $true $false $false $false
Assert 'NativeAlpha 10 with alpha evidence exports BLEND factor 10/31' ($fade.Mode -eq 'Blend' -and [Math]::Abs($fade.Factor - (10.0 / 31.0)) -lt 1e-6)

$fadeFullTexture = Classify $false $false 10 $true $false $false $false $false
Assert 'NativeAlpha 10 with full-texture evidence over an opaque atlas still scales by 10/31' ($fadeFullTexture.Mode -eq 'Blend' -and [Math]::Abs($fadeFullTexture.Factor - (10.0 / 31.0)) -lt 1e-6)

$fadeNoEvidence = Classify $false $false 10 $false $false $false $false $false
Assert 'NativeAlpha 10 without alpha evidence stays OPAQUE (preview owes no fade)' ($fadeNoEvidence.Mode -eq 'Opaque' -and [Math]::Abs($fadeNoEvidence.Factor - 1.0) -lt 1e-9)

$hiddenMixed = Classify $false $false 0 $true $true $true $false $false
Assert 'NativeAlpha 0 in a mixed model exports hidden BLEND factor 0' ($hiddenMixed.Mode -eq 'Hidden' -and [Math]::Abs($hiddenMixed.Factor) -lt 1e-9)

$allHidden = Classify $false $false 0 $true $true $true $false $true
Assert 'NativeAlpha 0 in an all-hidden model exports OPAQUE (ignore-alpha fallback)' ($allHidden.Mode -eq 'Opaque' -and [Math]::Abs($allHidden.Factor - 1.0) -lt 1e-9)

$missing = Classify $true $false 10 $true $true $true $false $false
Assert 'Missing texture marker stays OPAQUE for every NativeAlpha (183 pink exceptions)' ($missing.Mode -eq 'Opaque' -and [Math]::Abs($missing.Factor - 1.0) -lt 1e-9)
$missingFade = Classify $true $false 0 $false $false $false $false $false
Assert 'Missing texture marker never becomes hidden' ($missingFade.Mode -eq 'Opaque' -and [Math]::Abs($missingFade.Factor - 1.0) -lt 1e-9)

$flatOpaque = Classify $false $true 31 $false $false $false $false $false
Assert 'Flat colour NativeAlpha 31 exports OPAQUE' ($flatOpaque.Mode -eq 'Opaque' -and [Math]::Abs($flatOpaque.Factor - 1.0) -lt 1e-9)
$flatFade = Classify $false $true 10 $true $false $false $false $false
Assert 'Flat colour with native alpha evidence exports BLEND factor 10/31' ($flatFade.Mode -eq 'Blend' -and [Math]::Abs($flatFade.Factor - (10.0 / 31.0)) -lt 1e-6)
$flatNoEvidence = Classify $false $true 10 $false $false $false $false $false
Assert 'Flat colour without alpha evidence stays OPAQUE' ($flatNoEvidence.Mode -eq 'Opaque' -and [Math]::Abs($flatNoEvidence.Factor - 1.0) -lt 1e-9)
$flatHidden = Classify $false $true 0 $true $false $false $false $false
Assert 'Flat colour NativeAlpha 0 in a mixed model is hidden' ($flatHidden.Mode -eq 'Hidden' -and [Math]::Abs($flatHidden.Factor) -lt 1e-9)
$flatAllHidden = Classify $false $true 0 $false $false $false $false $true
Assert 'Flat colour NativeAlpha 0 in an all-hidden model is OPAQUE' ($flatAllHidden.Mode -eq 'Opaque' -and [Math]::Abs($flatAllHidden.Factor - 1.0) -lt 1e-9)

Assert 'Alpha mode names carry glTF/OBJ wording' ([DqixExportMaterialAlpha]::Name([DqixExportAlphaMode]::Opaque) -eq 'opaque' -and
    [DqixExportMaterialAlpha]::Name([DqixExportAlphaMode]::Mask) -eq 'mask' -and
    [DqixExportMaterialAlpha]::Name([DqixExportAlphaMode]::Blend) -eq 'blend' -and
    [DqixExportMaterialAlpha]::Name([DqixExportAlphaMode]::Hidden) -eq 'hidden')

[bool]$any = $false; [bool]$partial = $false; [bool]$zero = $false
[byte[]]$rgba = [byte[]]@(0,0,0,255, 0,0,0,255, 0,0,0,0, 0,0,0,128)
[DqixExportMaterialAlpha]::TextureStats($rgba, [ref]$any, [ref]$partial, [ref]$zero)
Assert 'TextureStats detects zero and partial alpha in RGBA bytes' ($any -and $partial -and $zero)
[byte[]]$opaqueRgba = [byte[]]@(0,0,0,255, 1,2,3,255)
[DqixExportMaterialAlpha]::TextureStats($opaqueRgba, [ref]$any, [ref]$partial, [ref]$zero)
Assert 'TextureStats reports no alpha for an opaque RGBA texture' (-not $any -and -not $partial -and -not $zero)

Write-Output "PASS: $checks export material alpha checks."
