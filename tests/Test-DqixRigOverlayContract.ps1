[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$preview = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelPreview.cs'))
$raster = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelRaster.cs'))
$checks = 0
function Assert([bool]$ok,[string]$label) { if (!$ok) { throw "FAIL: $label" }; $script:checks++; Write-Host "PASS: $label" }
function Body([string]$text,[string]$signature) {
    $start=$text.IndexOf($signature,[StringComparison]::Ordinal)
    if($start -lt 0){throw "Method not found: $signature"}
    $open=$text.IndexOf('{',$start);$depth=0
    for($i=$open;$i -lt $text.Length;$i++){if($text[$i] -eq '{'){$depth++}elseif($text[$i] -eq '}'){$depth--;if($depth -eq 0){return $text.Substring($open,$i-$open+1)}}}
    throw "Unclosed method: $signature"
}
$world=Body $raster 'static void ComputeJointWorldMatrices('
$origins=Body $raster 'public static Point3D[] JointWorldPositions('
$overlay=Body $preview 'void BuildOverlay(DqixModelResult result)'
Assert ($world.Contains('mesh.JointRestLocal[j]') -and $world.Contains('world[mesh.JointParent[index]]') -and $world.Contains('mesh.JointStaticAbove[index]')) 'joint world composition uses rest-local and parent/static-above matrices'
Assert ($origins.Contains('ComputeJointWorldMatrices(mesh, clipIndex, seconds, smooth, out world)') -and $origins.Contains('world[joint].Transform(new Point3D(0, 0, 0))')) 'overlay joint origins come from the same posed world matrices'
Assert ($origins.Contains('mesh.InstanceWorld.Transform(point)')) 'joint origins include the model instance transform'
Assert ($overlay.Contains('DqixModelSkin.JointWorldPositions(mesh, poseClip, poseTime, smoothMotion)')) 'overlay samples the active pose clip and time'
Assert (!$overlay.Contains('mesh.BindPositions')) 'overlay no longer reads bind-pose origins for an animated mesh'
Write-Host "RESULT: $checks focused rig-overlay contract checks passed."
