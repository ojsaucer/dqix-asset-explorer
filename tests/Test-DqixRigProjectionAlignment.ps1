[CmdletBinding()]
param([string]$EvidenceDirectory = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($EvidenceDirectory)) { $EvidenceDirectory = Join-Path ([IO.Path]::GetTempPath()) 'dqix-rig-projection-alignment' }
$EvidenceDirectory = [IO.Path]::GetFullPath($EvidenceDirectory)
[void][IO.Directory]::CreateDirectory($EvidenceDirectory)
$env:DQIX_COMPILE_CACHE = Join-Path $EvidenceDirectory 'compile-cache'
Push-Location $repo
try { . (Join-Path $repo 'scripts\CompileAll2.ps1') } finally { Pop-Location }

$checks = 0
function Assert([bool]$ok, [string]$message) { if (!$ok) { throw "FAIL: $message" }; $script:checks++ }
function Translation([double]$x,[double]$y,[double]$z) { $m=[Windows.Media.Media3D.Matrix3D]::Identity; $m.Translate([Windows.Media.Media3D.Vector3D]::new($x,$y,$z)); return $m }
function CopyCamera($source) { $copy=[DqixModelCamera]::new();$copy.Center=$source.Center;$copy.Radius=$source.Radius;$copy.Distance=$source.Distance;$copy.Yaw=$source.Yaw;$copy.Pitch=$source.Pitch;$copy.FieldOfView=$source.FieldOfView;$copy.NearFactor=$source.NearFactor;$copy.FarFactor=$source.FarFactor;return $copy }
function MatrixProject($camera,$point,[int]$width,[int]$height) {
    $eye=$camera.Position
    $vEye=[System.Numerics.Vector3]::new([single]$eye.X,[single]$eye.Y,[single]$eye.Z)
    $vTarget=[System.Numerics.Vector3]::new([single]$camera.Center.X,[single]$camera.Center.Y,[single]$camera.Center.Z)
    $view=[System.Numerics.Matrix4x4]::CreateLookAt($vEye,$vTarget,[System.Numerics.Vector3]::UnitY)
    $projection=[System.Numerics.Matrix4x4]::CreatePerspectiveFieldOfView([single]($camera.FieldOfView * [Math]::PI / 180),[single]($width / [double]$height),[single]$camera.Near,[single]$camera.Far)
    $clip=[System.Numerics.Vector4]::Transform([System.Numerics.Vector4]::new([single]$point.X,[single]$point.Y,[single]$point.Z,1),($view * $projection))
    return [pscustomobject]@{X=(($clip.X/$clip.W)+1)*0.5*$width;Y=(1-($clip.Y/$clip.W))*0.5*$height;Depth=$clip.W}
}
function PixelHasMarker($frame,[int]$x,[int]$y) {
    for($dy=-2;$dy -le 2;$dy++){for($dx=-2;$dx -le 2;$dx++){
        $px=$x+$dx;$py=$y+$dy
        if($px -lt 0 -or $py -lt 0 -or $px -ge $frame.Width -or $py -ge $frame.Height){continue}
        $i=($py*$frame.Width+$px)*4
        if($frame.Pixels[$i] -eq 47 -and $frame.Pixels[$i+1] -eq 211 -and $frame.Pixels[$i+2] -eq 249){return $true}
    }}
    return $false
}

$mesh=[DqixModelMesh]::new()
$mesh.JointParent=[int[]]@(-1,0,1)
$mesh.JointNames=[Collections.Generic.List[string]]::new(); foreach($id in 0..2){$mesh.JointNames.Add([string]$id)}
$mesh.BindPositions=[Windows.Media.Media3D.Point3D[]]@([Windows.Media.Media3D.Point3D]::new(0,0,0),[Windows.Media.Media3D.Point3D]::new(0,1,0),[Windows.Media.Media3D.Point3D]::new(0,2,0))
$mesh.InfluenceCount=[int[]]@(1,1,1)
$mesh.InstanceWorld=[Windows.Media.Media3D.Matrix3D]::Identity
$mesh.JointRestLocal=[Windows.Media.Media3D.Matrix3D[]]@((Translation 0 0 0),(Translation 0 1 0),(Translation 0 1 0))
$mesh.JointStaticAbove=[Windows.Media.Media3D.Matrix3D[]]@([Windows.Media.Media3D.Matrix3D]::Identity,[Windows.Media.Media3D.Matrix3D]::Identity,[Windows.Media.Media3D.Matrix3D]::Identity)
$stand=[DqixModelClip]::new();$stand.Name='Stand';$stand.Duration=1.0
$stand.Tracks.Add([DqixModelJointTrack]@{Joint=1;Times=[double[]]@(0,0.5,1);Frames=[Windows.Media.Media3D.Matrix3D[]]@((Translation 0 1 0),(Translation 0 1.15 0),(Translation 0 1 0))})
$attack=[DqixModelClip]::new();$attack.Name='Attack';$attack.Duration=0.8
$attack.Tracks.Add([DqixModelJointTrack]@{Joint=2;Times=[double[]]@(0,0.4,0.8);Frames=[Windows.Media.Media3D.Matrix3D[]]@((Translation 0 1 0),(Translation 0.35 1 0),(Translation 0 1 0))})
$mesh.Clips.Add($stand);$mesh.Clips.Add($attack)
Assert ([DqixModelSkin]::Supported($mesh)) 'synthetic evidence mesh is accepted by native skin contract'

$states=@(
    [pscustomobject]@{Label='rest';Clip=-1;Time=0.0},
    [pscustomobject]@{Label='stand-start';Clip=0;Time=0.0},
    [pscustomobject]@{Label='stand-loop-sample';Clip=0;Time=0.75},
    [pscustomobject]@{Label='one-shot-mid';Clip=1;Time=0.4}
)
$cameras=New-Object 'System.Collections.Generic.List[object]'
$base=[DqixModelCamera]::new();$base.Center=[Windows.Media.Media3D.Point3D]::new(0,1,0);$base.Radius=3;$base.Distance=8;$base.Yaw=0.5;$base.Pitch=0.12
$cameras.Add([pscustomobject]@{Label='initial';Camera=(CopyCamera $base)})
$rot=CopyCamera $base;$rot.Orbit(0.73,-0.22);$cameras.Add([pscustomobject]@{Label='rotated';Camera=$rot})
$zoom=CopyCamera $base;$zoom.Zoom(0.63);$cameras.Add([pscustomobject]@{Label='zoomed';Camera=$zoom})
$pan=CopyCamera $base;$pan.Center=[Windows.Media.Media3D.Point3D]::new(0.4,1.25,-0.2);$cameras.Add([pscustomobject]@{Label='panned';Camera=$pan})
$dimensions=@(@(1350,850),@(1024,768),@(1920,1080))
$rows=New-Object 'System.Collections.Generic.List[object]'
foreach($state in $states){
    $joints=[DqixModelSkin]::JointWorldPositions($mesh,$state.Clip,$state.Time,$true)
    $local=[DqixModelSkin]::JointLocalMatrix($mesh,2,$state.Clip,$state.Time,$true)
    Assert ($joints.Length -eq 3) "$($state.Label): all original joint ordinals are returned"
    foreach($cameraCase in $cameras){foreach($size in $dimensions){
        $camera=$cameraCase.Camera;$w=[int]$size[0];$h=[int]$size[1]
        $frame=[DqixModelFrame]::new($w,$h,8,12,20)
        $options=[DqixModelRasterOptions]::new();$options.OverlayR=249;$options.OverlayG=211;$options.OverlayB=47
        foreach($joint in $joints){
            $options.OverlayLines.Add([Windows.Media.Media3D.Point3D[]]@([Windows.Media.Media3D.Point3D]::new($joint.X-0.12,$joint.Y,$joint.Z),[Windows.Media.Media3D.Point3D]::new($joint.X+0.12,$joint.Y,$joint.Z)))
            $options.OverlayLines.Add([Windows.Media.Media3D.Point3D[]]@([Windows.Media.Media3D.Point3D]::new($joint.X,$joint.Y-0.12,$joint.Z),[Windows.Media.Media3D.Point3D]::new($joint.X,$joint.Y+0.12,$joint.Z)))
        }
        [DqixModelRasterizer]::DrawOverlays($frame,$camera,$options)
        for($j=0;$j -lt $joints.Length;$j++){
            [double]$sx=0;[double]$sy=0;[double]$depth=0
            $visible=$camera.TryProjectPoint($joints[$j],$w,$h,[ref]$sx,[ref]$sy,[ref]$depth)
            Assert ($visible) "$($state.Label)/$($cameraCase.Label)/${w}x${h}: joint $j projects in front of near plane"
            $matrix=MatrixProject $camera $joints[$j] $w $h
            $pixelError=[Math]::Max([Math]::Abs($sx-$matrix.X),[Math]::Abs($sy-$matrix.Y))
            Assert ($pixelError -le 0.003) "$($state.Label)/$($cameraCase.Label)/${w}x${h}: camera helper matches renderer matrix ($pixelError px)"
            Assert (PixelHasMarker $frame ([int][Math]::Round($sx)) ([int][Math]::Round($sy))) "$($state.Label)/$($cameraCase.Label)/${w}x${h}: drawn overlay crosses projected joint $j"
            $rows.Add([pscustomobject]@{Pose=$state.Label;Clip=$state.Clip;TimeSeconds=$state.Time;Camera=$cameraCase.Label;Width=$w;Height=$h;JointOrdinal=$j;ScreenX=$sx;ScreenY=$sy;MatrixX=$matrix.X;MatrixY=$matrix.Y;ErrorPixels=$pixelError;MarkerDrawn=$true})
        }
    }}
}

$preview=[IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelPreview.cs'))
$overlayStart=$preview.IndexOf('void BuildOverlay(DqixModelResult result)',[StringComparison]::Ordinal)
$renderStart=$preview.IndexOf('public bool TryRender(DqixModelMesh mesh, int clipIndex, double clipTime, bool smooth', [StringComparison]::Ordinal)
Assert ($overlayStart -ge 0 -and $renderStart -ge 0) 'production overlay and GPU render entry points remain present'
$overlayBody=$preview.Substring($overlayStart,[Math]::Min(2400,$preview.Length-$overlayStart))
$renderBody=$preview.Substring($renderStart,[Math]::Min(7000,$preview.Length-$renderStart))
Assert ($overlayBody.Contains('clipIndex') -and $overlayBody.Contains('clipTime') -and $overlayBody.Contains('smoothMotion')) 'overlay samples the browser active clip/time/smoothing state'
Assert ($renderBody.Contains('int poseClip = clipIndex') -and $renderBody.Contains('double poseTime = clipTime')) 'GPU renderer samples the same active clip/time state'
Assert ($overlayBody.Contains('restFallbackClipTime') -and $renderBody.Contains('RestFallbackClipTime')) 'rest-fallback pose uses the corresponding browser and GPU fallback time'

$rows | Export-Csv -LiteralPath (Join-Path $EvidenceDirectory 'projection-cases.csv') -NoTypeInformation -Encoding UTF8
[ordered]@{Kind='dqix-rig-projection-alignment';Assertions=$checks;Rows=$rows.Count;CameraCases=@('initial','rotated','zoomed','panned');Dimensions=$dimensions;PoseCases=@('rest','stand-start','stand-loop-sample','one-shot-mid');MaxProjectionErrorPixels=(($rows | Measure-Object ErrorPixels -Maximum).Maximum);Evidence=(Join-Path $EvidenceDirectory 'projection-cases.csv')} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'summary.json') -Encoding UTF8
Write-Host "PASS: $checks numeric rig projection assertions; $($rows.Count) per-joint projections; output=$EvidenceDirectory"
