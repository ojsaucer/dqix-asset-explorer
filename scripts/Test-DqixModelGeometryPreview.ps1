[CmdletBinding()]
param([string]$RetainedQueue,[string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if('DqixModelGeometry' -as [type]){throw 'Run in a fresh Windows PowerShell process.'}
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'mgp'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
[void][IO.Directory]::CreateDirectory($run)
$startup=$null
if($CheckpointPath){
    $startup=& (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
}else{& (Join-Path $PSScriptRoot 'Initialize-DqixSymbolsHelpers.ps1')}
$checks=[Collections.Generic.List[object]]::new()
$token=[Threading.CancellationToken]::None
$identity='1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1'
function Assert($name,[bool]$ok){
    $checks.Add([pscustomobject]@{Name=$name;Passed=$ok})
    if(!$ok){throw "FAIL: $name"}
}
function Save($name,[string]$text){
    $path=Join-Path $run ($name+'.dae')
    [IO.File]::WriteAllText($path,$text)
    return $path
}
function Read($name,[string]$text){[DqixModelGeometry]::Read((Save $name $text),$token)}
function Reject($name,[string]$text,[string]$pattern){
    $message=''
    try{Read $name $text|Out-Null}catch{
        $exception=$_.Exception
        while($exception.InnerException){$exception=$exception.InnerException}
        $message=$exception.Message
    }
    Assert $name ($message -match $pattern)
}
function Fixture([string]$positions,[string]$joint='', [string]$inverse='', [string]$parent=$identity){
    $controller='';$joints='';$instance='<instance_geometry url="#geometry">';$close='</instance_geometry>'
    if($joint){
        $instance='<instance_controller url="#controller">';$close='</instance_controller>'
        $joints="<node id=`"parent`"><matrix>$parent</matrix><node id=`"joint`"><matrix>$joint</matrix></node></node>"
        $controller=@"
<library_controllers><controller id="controller"><skin source="#geometry">
<source id="joints"><Name_array id="ja" count="1">joint</Name_array></source>
<source id="inverse"><float_array id="ia" count="16">$inverse</float_array><technique_common><accessor source="#ia" count="1" stride="16"/></technique_common></source>
<source id="weights"><float_array id="wa" count="1">1</float_array><technique_common><accessor source="#wa" count="1" stride="1"/></technique_common></source>
<joints><input semantic="JOINT" source="#joints"/><input semantic="INV_BIND_MATRIX" source="#inverse"/></joints>
<vertex_weights count="4"><input semantic="JOINT" source="#joints" offset="0"/><input semantic="WEIGHT" source="#weights" offset="1"/><vcount>1 1 1 1</vcount><v>0 0 0 0 0 0 0 0</v></vertex_weights>
</skin></controller></library_controllers>
"@
    }
    return @"
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
<library_materials><material id="material0" name="native-material"/></library_materials>
<library_geometries><geometry id="geometry"><mesh>
<source id="positions"><float_array id="pa" count="12">$positions</float_array><technique_common><accessor source="#pa" count="4" stride="3"/></technique_common></source>
<source id="uv"><float_array id="ua" count="8">0 0 1 0 1 1 0 1</float_array><technique_common><accessor source="#ua" count="4" stride="2"/></technique_common></source>
<vertices id="vertices"><input semantic="POSITION" source="#positions"/><input semantic="TEXCOORD" source="#uv"/></vertices>
<polylist material="symbol" count="1"><input semantic="VERTEX" source="#vertices" offset="0"/><vcount>4</vcount><p>0 1 2 3</p></polylist>
</mesh></geometry></library_geometries>$controller
<library_visual_scenes><visual_scene id="scene" name="fixture">$joints<node id="model"><matrix>$identity</matrix>
$instance<bind_material><technique_common><instance_material symbol="symbol" target="#material0"/></technique_common></bind_material>$close
</node></visual_scene></library_visual_scenes><scene><instance_visual_scene url="#scene"/></scene></COLLADA>
"@
}
function Render($mesh,$name){
    $bounds=$mesh.Bounds
    $camera=[DqixModelCamera]::new()
    $camera.Center=[System.Numerics.Vector3]::new([single]($bounds.X+$bounds.SizeX/2),[single]($bounds.Y+$bounds.SizeY/2),[single]($bounds.Z+$bounds.SizeZ/2))
    $camera.Radius=[Math]::Sqrt($bounds.SizeX*$bounds.SizeX+$bounds.SizeY*$bounds.SizeY+$bounds.SizeZ*$bounds.SizeZ)/2
    $camera.Reset(256.0/192)
    $options=[DqixModelRasterOptions]::new()
    $frame=[DqixModelFrame]::new(256,192,$options.BackgroundR,$options.BackgroundG,$options.BackgroundB)
    $textures=[Collections.Generic.Dictionary[string,DqixModelTexture]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($part in $mesh.Parts){
        if($part.TexturePath -and !$textures.ContainsKey($part.TexturePath)){$textures.Add($part.TexturePath,[DqixModelWindowsGeometry]::LoadTexture($part.TexturePath))}
    }
    $lookup=[Func[DqixModelPart,DqixModelTexture]]{param($part) if($part.TexturePath -and $textures.ContainsKey($part.TexturePath)){return $textures[$part.TexturePath]};return $null}
    $triangles=[DqixModelRasterizer]::Render($frame,$camera,$mesh.Parts,$lookup,$options,$token)
    $foreground=0
    for($i=0;$i -lt $frame.Pixels.Length;$i+=4){
        if($frame.Pixels[$i] -ne $options.BackgroundB -or $frame.Pixels[$i+1] -ne $options.BackgroundG -or $frame.Pixels[$i+2] -ne $options.BackgroundR){$foreground++}
    }
    Assert ($name+' renders visible pixels') ($triangles -gt 0 -and $foreground -gt 100)
    $session=[Dqix.ModelSession.DqixModelPreviewSession]::new()
    $session.Fit([Dqix.ModelSession.DqixModelSessionVector3]::new($camera.Center.X,$camera.Center.Y,$camera.Center.Z),$camera.Radius,256.0/192)
    $sharedCamera=[DqixModelCamera]::new()
    $sharedCamera.Center=[System.Numerics.Vector3]::new([single]$session.Camera.Center.X,[single]$session.Camera.Center.Y,[single]$session.Camera.Center.Z)
    $sharedCamera.Radius=$session.Camera.Radius;$sharedCamera.Distance=$session.Camera.Distance
    $sharedCamera.Yaw=$session.Camera.Yaw;$sharedCamera.Pitch=$session.Camera.Pitch
    $sharedCamera.FieldOfView=$session.Camera.FieldOfView;$sharedCamera.NearFactor=$session.Camera.NearFactor;$sharedCamera.FarFactor=$session.Camera.FarFactor
    $sharedFrame=[DqixModelFrame]::new(256,192,$options.BackgroundR,$options.BackgroundG,$options.BackgroundB)
    [DqixModelRasterizer]::Render($sharedFrame,$sharedCamera,$mesh.Parts,$lookup,$options,$token)|Out-Null
    $pixelDifferences=0
    for($pixelOffset=0;$pixelOffset -lt $frame.Pixels.Length;$pixelOffset++){if($frame.Pixels[$pixelOffset] -ne $sharedFrame.Pixels[$pixelOffset]){$pixelDifferences++}}
    Assert ($name+' shared session fixed-scene pixels are identical') ($pixelDifferences -eq 0)
    Write-Host ("PIXEL PARITY {0}: differingBytes={1}; pixels={2}" -f $name,$pixelDifferences,($frame.Width*$frame.Height))
    $bitmap=[Drawing.Bitmap]::new($frame.Width,$frame.Height,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $bitmapRect=[Drawing.Rectangle]::new(0,0,$frame.Width,$frame.Height)
    $bitmapData=$bitmap.LockBits($bitmapRect,[Drawing.Imaging.ImageLockMode]::WriteOnly,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try{[Runtime.InteropServices.Marshal]::Copy($frame.Pixels,0,$bitmapData.Scan0,$frame.Pixels.Length)}finally{$bitmap.UnlockBits($bitmapData)}
    try{$bitmap.Save((Join-Path $run ($name+'.png')),[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
}
$square='0 0 0 2 0 0 2 2 0 0 2 0'
$warped='0 0 0 2 0 0 0.5 0.5 0.25 0 2 0'
$m=Read 'warped-concave' (Fixture $warped)
Assert 'Warped concave retains source-order fan' (($m.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3')
Assert 'Warped concave records approximation once' ($m.NonplanarQuads -eq 1 -and $m.ConcaveQuads -eq 1)
Assert 'Warped quad keeps original positions UV and material' ($m.Parts[0].Positions[2].Z -eq .25 -and $m.Parts[0].UV[2].X -eq 1 -and $m.Parts[0].UV[2].Y -eq 0 -and $m.Parts[0].MaterialName -ceq 'native-material')
Render $m 'warped-concave'
$base=@(@(0,0),@(2,0),@(.5,.5),@(0,2))
foreach($axis in 0..2){foreach($reverse in @($false,$true)){foreach($rotation in 0..3){
    $xy=@(for($i=0;$i -lt 4;$i++){,$base[($rotation+$(if($reverse){4-$i}else{$i}))%4]})
    $coordinates=@(foreach($p in $xy){if($axis -eq 0){0;$p[0];$p[1]}elseif($axis -eq 1){$p[0];0;$p[1]}else{$p[0];$p[1];0}}) -join ' '
    $m=Read "planar-$axis-$reverse-$rotation" (Fixture $coordinates)
    $part=$m.Parts[0];$area=0.0
    for($i=0;$i -lt 6;$i+=3){
        $a=$part.Positions[$part.Indices[$i]];$b=$part.Positions[$part.Indices[$i+1]];$c=$part.Positions[$part.Indices[$i+2]]
        $area+=[System.Numerics.Vector3]::Cross(($b-$a),($c-$a)).Length()/2
    }
    Assert "Planar interior diagonal preserved $axis/$reverse/$rotation" ($m.ConcaveQuads -eq 1 -and $m.NonplanarQuads -eq 0 -and [Math]::Abs($area-1) -lt 1e-12)
}}}
$m=Read 'convex' (Fixture $square)
Assert 'Convex original diagonal unchanged' (($m.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3' -and $m.NonplanarQuads -eq 0)
$hiddenDae=@"
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
<library_materials><material id="material0" name="native-material"/></library_materials>
<library_geometries><geometry id="geometry"><mesh>
<source id="positions"><float_array id="pa" count="12">0 0 0 2 0 0 2 2 0 0 2 0</float_array><technique_common><accessor source="#pa" count="4" stride="3"/></technique_common></source>
<source id="uv"><float_array id="ua" count="8">0 0 1 0 1 1 0 1</float_array><technique_common><accessor source="#ua" count="4" stride="2"/></technique_common></source>
<vertices id="vertices"><input semantic="POSITION" source="#positions"/><input semantic="TEXCOORD" source="#uv"/></vertices>
<triangles count="1" material="symbol"><input semantic="VERTEX" source="#vertices" offset="0"/><p>0 1 2</p></triangles>
<triangles count="1" material="symbol"><input semantic="VERTEX" source="#vertices" offset="0"/><p>1 2 3</p></triangles>
</mesh></geometry></library_geometries>
<library_visual_scenes><visual_scene id="scene" name="fixture"><node id="model"><matrix>$identity</matrix><instance_geometry url="#geometry"><bind_material><technique_common><instance_material symbol="symbol" target="#material0"/></technique_common></bind_material></instance_geometry></node></visual_scene></library_visual_scenes><scene><instance_visual_scene url="#scene"/></scene></COLLADA>
"@
$hiddenPath=Save 'hidden-shape-visibility' $hiddenDae
$hm=[DqixModelGeometry]::Read($hiddenPath,$token,[bool[]]@($false,$true),[int[]]@(0,0))
Assert 'SBC visibility map marks only the hidden primitive' ($hm.Parts.Count -eq 2 -and (-not $hm.Parts[0].HiddenByNodeVisibility) -and $hm.Parts[1].HiddenByNodeVisibility -and $hm.Parts[0].Indices.Count -eq 3 -and $hm.Parts[1].Indices.Count -eq 3)
$hmMismatch=[DqixModelGeometry]::Read($hiddenPath,$token,[bool[]]@($false,$true),[int[]]@(0,1))
Assert 'SBC visibility map is ignored when the material order differs' ($hmMismatch.Parts.Count -eq 1 -and (-not $hmMismatch.Parts[0].HiddenByNodeVisibility) -and $hmMismatch.Parts[0].Indices.Count -eq 6)
$bowtie=Read 'planar-bowtie-native-fan' (Fixture '0 0 0 2 2 0 0 2 0 2 0 0')
Assert 'Planar bowtie uses the native source-order 0-2 fan and records it' ($bowtie.SelfIntersectingQuads -eq 1 -and ($bowtie.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3')
$touching=Read 'touching-native-fan' (Fixture '0 0 0 2 0 0 0 2 0 1 0 0')
Assert 'Touching nonadjacent edge uses the native source-order 0-2 fan' ($touching.SelfIntersectingQuads -eq 1 -and ($touching.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3')
Reject 'Nonfinite positions stay rejected' (Fixture 'NaN 0 0 2 0 0 2 2 0 0 2 0') 'Invalid finite'
Reject 'Out of range indices stay rejected' ((Fixture $square).Replace('<p>0 1 2 3</p>','<p>0 1 2 4</p>')) 'Geometry index out of bounds'
Reject 'Negative geometry index rejects' ((Fixture $square).Replace('<p>0 1 2 3</p>','<p>0 1 -1 3</p>')) 'Invalid bounded COLLADA index/count|Geometry index out of bounds'
Reject 'Empty export explains absent surface' '<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1"><library_geometries/></COLLADA>' 'Empty geometry:.*no standalone 3D surface'
Reject 'Multiple geometry has distinct layout diagnostic' ((Fixture $square).Replace('</library_geometries>','<geometry id="other"/></library_geometries>')) 'multiple geometries in one file'
$tiny='0.0000001 0 0 0 0 0.0000001 0 0 0 0 0.0000001 0 0 0 0 1'
$inverse='10000000 0 0 0 0 10000000 0 0 0 0 10000000 0 0 0 0 1'
$m=Read 'tiny-neutral-bind' (Fixture $square $tiny $inverse)
Assert 'Tiny neutral bind needs no numerical inverse' ($m.BindResidual -lt 1e-12 -and $m.JointStaticAbove[0].IsIdentity)
[DqixModelSkin]::Pose($m,-1,0)
Assert 'Tiny neutral rest pose remains unchanged' ([Math]::Abs($m.Parts[0].Positions[1].X-2) -lt 1e-12)
# Apicula clamps a zero-scale node to 1e-6: its neutral inverse bind can exceed 1e8
# (ev055000900, et1031, ev180001700). Only INV_BIND_MATRIX accepts the larger finite bound;
# the neutral residual check still validates every joint.
$parentOffset='1 0 0 200 0 1 0 0 0 0 1 0 0 0 0 1'
$hugeNeutral='10000000 0 0 -2000000000 0 10000000 0 0 0 0 10000000 0 0 0 0 1'
$bigBind=Read 'huge-neutral-bind' (Fixture $square $tiny $hugeNeutral $parentOffset)
Assert 'Huge finite neutral inverse bind is accepted and stays neutral' ($bigBind.BindResidual -lt 1e-12 -and $bigBind.Parts[0].Positions[1].X -eq 2)
Reject 'Huge finite inverse bind still requires a neutral residual' (Fixture $square $tiny '11000000 0 0 -2200000000 0 11000000 0 0 0 0 11000000 0 0 0 0 1' $parentOffset) 'non-neutral static skin'
Reject 'Larger number bound is not applied to geometry positions' (Fixture '0 0 0 1000000000 0 0 2 2 0 0 2 0') 'Invalid finite COLLADA number'
$parent='1 0 0 3 0 1 0 4 0 0 1 5 0 0 0 1'
$inverseParent='1 0 0 -3 0 1 0 -4 0 0 1 -5 0 0 0 1'
$m=Read 'static-parent' (Fixture $square $identity $inverseParent $parent)
Assert 'Parent transforms are read directly from ancestry' ($m.JointStaticAbove[0].M41 -eq 3 -and $m.JointStaticAbove[0].M42 -eq 4 -and $m.JointStaticAbove[0].M43 -eq 5)
# Single-frame clips are accepted: one sample at time zero parses, poses, and carries no rate.
$singleLibrary=@"
<library_animations><animation id="anim0">
<source id="time"><float_array id="ta" count="1">0</float_array><technique_common><accessor source="#ta" count="1" stride="1"/></technique_common></source>
<source id="out"><float_array id="oa" count="16">1 0 0 0.25 0 1 0 0 0 0 1 0 0 0 0 1</float_array><technique_common><accessor source="#oa" count="1" stride="16"/></technique_common></source>
<source id="interp"><Name_array id="ia2" count="1">LINEAR</Name_array></source>
<sampler id="samp"><input semantic="INPUT" source="#time"/><input semantic="OUTPUT" source="#out"/><input semantic="INTERPOLATION" source="#interp"/></sampler>
<channel source="#samp" target="joint/transform"/>
</animation></library_animations>
<library_animation_clips><animation_clip name="stand" start="0" end="0"><instance_animation url="#anim0"/></animation_clip></library_animation_clips>
"@
$singleDae=(Fixture $square $identity $identity).Replace('<library_visual_scenes>',$singleLibrary+'<library_visual_scenes>')
$singleMesh=Read 'single-frame-clip' $singleDae
Assert 'Single-frame COLLADA clip parses as one frame at zero rate' ($singleMesh.Clips.Count -eq 1 -and $singleMesh.Clips[0].Name -ceq 'stand' -and [DqixModelSkin]::Frames($singleMesh.Clips[0]) -eq 1 -and [DqixModelSkin]::SampleRate($singleMesh.Clips[0]) -eq 0)
[DqixModelSkin]::Pose($singleMesh,0,0)
Assert 'Single-frame clip poses the skeleton without a sample rate' ($singleMesh.Parts[0].Positions[0].X -gt 0.2)
$attachMethod=@([DqixModelResources].GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic')|Where-Object{$_.Name -eq 'CheckAnimationAttachment'})[0]
$attachMissing=$attachMethod.Invoke($null,[object[]]@(0,1))
$attachPartial=$attachMethod.Invoke($null,[object[]]@(3,4))
$attachRefused=$false
try{[void]$attachMethod.Invoke($null,[object[]]@(5,4))}catch{$attachRefused=$_.Exception.ToString().Contains('more animations')}
Assert 'Fewer emitted clips than staged are accepted and counted unavailable' ($attachMissing -eq 1 -and $attachPartial -eq 1 -and $attachRefused)
[DqixModelSkin]::Pose($m,-1,0)
Assert 'Static parent neutral bind poses correctly' ($m.Parts[0].Positions[1].X -eq 2 -and $m.Parts[0].Positions[1].Z -eq 0)
$singular='0 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1'
Reject 'Truly singular skin reports validation not raw inversion failure' (Fixture $square $singular $identity) 'non-neutral static skin transform'
$staticSingular='1 0 0 0 0 1 0 0 0 0 0 0 0 0 0 1'
$m=Read 'singular-static-surface' ((Fixture $square).Replace("<matrix>$identity</matrix>","<matrix>$staticSingular</matrix>"))
Assert 'Singular static transform can retain a valid surface' ($m.Triangles -eq 2 -and $m.Bounds.SizeX -eq 2 -and $m.Bounds.SizeY -eq 2)
Render $m 'singular-static-surface'
$normalFixture=(Fixture $square).Replace('<vertices id="vertices"><input semantic="POSITION" source="#positions"/><input semantic="TEXCOORD" source="#uv"/></vertices>','<source id="normals"><float_array id="na" count="12">0 1 0 NaN NaN NaN 0 1 0 0 1 0</float_array><technique_common><accessor source="#na" count="4" stride="3"/></technique_common></source><vertices id="vertices"><input semantic="POSITION" source="#positions"/><input semantic="TEXCOORD" source="#uv"/><input semantic="NORMAL" source="#normals"/></vertices>')
$m=Read 'nan-normals-dropped' $normalFixture
Assert 'Non-finite optional normals are dropped without rejecting geometry' ($m.Triangles -eq 2 -and $m.SourceNormals.Count -eq 0 -and @($m.Parts|Where-Object {$_.Normals.Count -ne 0}).Count -eq 0)
$homogeneous='0.00001 0 0 0 0 0.00001 0 0 0 0 0.00001 0 0 0 0 2'
$reciprocal='100000 0 0 0 0 100000 0 0 0 0 100000 0 0 0 0 0.5'
$m=Read 'homogeneous-neutral-bind' (Fixture $square $homogeneous $reciprocal)
Assert 'Reciprocal homogeneous bind factors remain validated' ($m.BindResidual -lt 1e-12 -and $m.Parts[0].Positions[1].X -eq 2)
$cancel=[Threading.CancellationTokenSource]::new()
try{
    $cancel.Cancel();$cancelled=$false
    try{[DqixModelGeometry]::Read((Join-Path $run 'convex.dae'),$cancel.Token)|Out-Null}catch{$cancelled=$_.Exception.ToString().Contains('OperationCanceledException')}
    Assert 'Cancellation still enforced' $cancelled
}finally{$cancel.Dispose()}
$matDir=Join-Path $run 'material-base'
[void][IO.Directory]::CreateDirectory($matDir)
$matBase=Join-Path $matDir 'base.bin';$matPattern=Join-Path $matDir 'pattern.bin'
[IO.File]::WriteAllBytes($matBase,[byte[]]@(1,2,3))
[IO.File]::WriteAllBytes($matPattern,[byte[]]@(4,5,6))
$matMesh=[DqixModelMesh]::new();$matPart=[DqixModelPart]::new()
$matPart.MaterialName='m0';$matPart.TexturePath=$matBase;$matPart.BaseTexturePath=$matBase
$matPart.TextureSHA256=[DqixModelResources]::Hash($matBase,$token);$matPart.BaseTextureSHA256=$matPart.TextureSHA256
$matMesh.Parts.Add($matPart)
$matClip=[DqixModelPatternClip]::new();$matClip.Name='p';$matClip.Frames=2
$matTrack=[DqixModelPatternTrack]::new();$matTrack.Material='m0'
$matKey=[DqixModelPatternKey]::new();$matKey.Frame=0;$matKey.Texture='tex1';$matKey.Path=$matPattern
$matTrack.Keys.Add($matKey);$matClip.Tracks.Add($matTrack);$matMesh.PatternClips.Add($matClip)
[DqixModelSkin]::ApplyMaterialAnimation($matMesh,0,$null)
Assert 'Pattern frame swaps the part to the pattern texture' ($matPart.TexturePath -ceq $matPattern)
[IO.File]::Delete($matBase)
[DqixModelSkin]::RestoreMaterialBase($matMesh)
Assert 'Restoring rest with a missing base texture never adopts the pattern path as base' ($matPart.BaseTexturePath -ne $matPattern)
# Non-extension material (flag bit 0 clear) still applies BTA0 scale/translation: native sbc.c/nsbta.c
# writes the animated texture matrix and sets TEXMTX_SET for every material named by the BTA0.
$btaPart=[DqixModelPart]::new();$btaPart.MaterialIndex=0;$btaPart.MaterialName='nonext';$btaPart.HasFlatColor=$true;$btaPart.FlatR=10;$btaPart.FlatG=20;$btaPart.FlatB=30
foreach($uv in @(@(0.25,0.5),@(0.75,0.5),@(0.5,0.75))){$btaPart.UV.Add([System.Numerics.Vector2]::new([single]$uv[0],[single]$uv[1]))}
$btaAddr=[DqixModelResources+Addressing]::new();$btaAddr.Width=32;$btaAddr.Height=16;$btaAddr.Flags=0;$btaAddr.TransformResolved=$true;$btaPart.Address=$btaAddr
$btaMesh=[DqixModelMesh]::new();$btaMesh.Parts.Add($btaPart)
$btaTrack=[DqixModelMaterialTrack]::new();$btaTrack.Material='nonext';$btaTrack.Frames=2;$btaTrack.UV=$true
$btaChannels=New-Object 'int[][]' 5
$btaChannels[0]=[int[]]@(4096,8192);$btaChannels[1]=[int[]]@(4096,4096);$btaChannels[2]=[int[]]@(0x10000000,0x10000000);$btaChannels[3]=[int[]]@(0,4096);$btaChannels[4]=[int[]]@(0,0)
$btaTrack.Channels=$btaChannels;$btaMesh.MaterialTracks.Add($btaTrack)
[DqixModelSkin]::ApplyMaterialAnimation($btaMesh,1)
Assert 'Non-extension BTA0 animated scale and U translation apply to UVs' ($btaAddr.Flags -eq 0 -and $btaAddr.ScaleX -eq 8192 -and $btaAddr.TranslateX -eq 4096 -and [Math]::Abs($btaPart.UV[0].X-(-1.5)) -lt 1e-9 -and [Math]::Abs($btaPart.UV[0].Y-0.5) -lt 1e-9 -and [Math]::Abs($btaPart.UV[1].X-(-0.5)) -lt 1e-9)
[DqixModelSkin]::RestoreMaterialBase($btaMesh)
Assert 'Restoring rest UV after non-extension BTA0 returns the source coordinates' ([Math]::Abs($btaPart.UV[0].X-0.25) -lt 1e-12 -and [Math]::Abs($btaPart.UV[0].Y-0.5) -lt 1e-12)
$retained=[Collections.Generic.List[object]]::new()
if($RetainedQueue){
    foreach($row in (Import-Csv -LiteralPath $RetainedQueue)){
        $mesh=$null;$message=''
        try{$mesh=[DqixModelGeometry]::Read($row.DAE,$token)}catch{
            $exception=$_.Exception;while($exception.InnerException){$exception=$exception.InnerException};$message=$exception.Message
        }
        if(!$row.CurrentError -or $row.CurrentError -match 'Nonplanar concave'){
            Assert ('Retained geometry loads: '+$row.ContextId) ($null -ne $mesh -and $mesh.Triangles -gt 0)
        }
        if($row.CurrentError -match 'empty/multiple'){
            Assert ('Retained empty export identified: '+$row.ContextId) ($message -match '^Empty geometry:')
        }
        $retained.Add([pscustomobject]@{ContextId=$row.ContextId;Source=$row.Source;Before=$row.CurrentError;After=$message;Triangles=$(if($mesh){$mesh.Triangles}else{0})})
    }
    $retained|Export-Csv (Join-Path $run 'retained.csv') -NoTypeInformation
}
if($startup){
    try{
        $options=$startup.Library.ModelOptions;$options.CacheDirectory=Join-Path $run 'model-cache'
        $resources=[DqixModelResources]::new($startup.Library,$options)
        $index=$resources.BuildIndex($token,$null)
        $native=[Collections.Generic.List[object]]::new()
        foreach($pattern in @('s008\.chr > s008\.nsbmd$','s012\.chr > s012\.nsbmd$')){
            $matches=@($index.Contexts|Where-Object {$_.Source -match $pattern})
            Assert ('Current native index contains unique source: '+$pattern) ($matches.Count -eq 1)
            $context=$matches[0];$timeout=[Threading.CancellationTokenSource]::new(60000)
            try{
                $result=$resources.Load($context,$false,$timeout.Token,$null)
                Assert ('Production source-bound loader succeeds: '+$context.Source) ($result.Mesh.Triangles -gt 0 -and $result.Mesh.NonplanarQuads -gt 0)
                Render $result.Mesh ('native-'+$context.Id)
                $native.Add([pscustomobject]@{ContextId=$context.Id;Source=$context.Source;Triangles=$result.Mesh.Triangles;TexturedMaterials=$result.TexturedMaterials;Materials=$result.Mesh.Parts.Count;CacheDirectory=$result.CacheDirectory})
            }finally{$timeout.Dispose()}
        }
        $native|Export-Csv (Join-Path $run 'native.csv') -NoTypeInformation
    }finally{$startup.Library.Catalog.Dispose()}
}
$checks|Export-Csv (Join-Path $run 'checks.csv') -NoTypeInformation
[pscustomobject]@{Checks=$checks.Count;Retained=$retained.Count;ParserVersion=[DqixModelGeometry]::Version;OutputDirectory=$run}|ConvertTo-Json|Set-Content (Join-Path $run 'receipt.json')
Write-Output "PASS: $($checks.Count) checks. Output: $run"
Clear-DqixTestRun -Path $run -Quiet
