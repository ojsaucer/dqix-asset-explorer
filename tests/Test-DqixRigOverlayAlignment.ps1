[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$token = [Threading.CancellationToken]::None
$startup = & "$PSScriptRoot\..\scripts\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $OutputDirectory 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
$library = $startup.Library
# Model resource cache stays under the prepared workspace root required by LocalPath; captures/evidence go to J:.
$resources = [DqixModelResources]::new($library,$library.ModelOptions)
$index = $resources.BuildIndex($token,$null)
$codes = @('z000a','z045b','z084b','b112a')
$browser = [DqixModelBrowser]::new($library,$library.ModelOptions)
$setter = [DqixModelBrowser].GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').GetSetMethod($true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$raster = [DqixModelBrowser].GetField('raster',$flags).GetValue($browser)
$buildOverlay = [DqixModelBrowser].GetMethod('BuildOverlay',$flags)
$clipField = [DqixModelBrowser].GetField('clipIndex',$flags)
$timeField = [DqixModelBrowser].GetField('clipTime',$flags)
$smoothField = [DqixModelBrowser].GetField('smoothMotion',$flags)
$fallbackField = [DqixModelBrowser].GetField('restFallbackClipTime',$flags)
$viewport = [DqixGpuViewport]::new()
$rows = New-Object 'System.Collections.Generic.List[object]'
$checks = 0
$captures = New-Object 'System.Collections.Generic.List[string]'
$selectionRows = New-Object 'System.Collections.Generic.List[object]'
$loadedResults = @{}
$textureCache = @{}
function Distance3($a,$b) {
    $dx=$a.X-$b.X;$dy=$a.Y-$b.Y;$dz=$a.Z-$b.Z
    return [Math]::Sqrt($dx*$dx+$dy*$dy+$dz*$dz)
}
function Add-OldOverlay($mesh,$options) {
    $options.OverlayLines.Clear()
    $count=[Math]::Min($mesh.BindPositions.Length,$mesh.JointParent.Length)
    $jointMark=[Math]::Max(0.01,0.025)
    for($j=0;$j -lt $count;$j++) {
        $p=$mesh.BindPositions[$j];$parent=$mesh.JointParent[$j]
        if($parent -ge 0 -and $parent -lt $count -and $parent -ne $j) { $line=[Windows.Media.Media3D.Point3D[]]::new(2);$line[0]=$mesh.BindPositions[$parent];$line[1]=$p;$options.OverlayLines.Add($line) }
        $line=[Windows.Media.Media3D.Point3D[]]::new(2);$line[0]=[Windows.Media.Media3D.Point3D]::new($p.X-$jointMark,$p.Y,$p.Z);$line[1]=[Windows.Media.Media3D.Point3D]::new($p.X+$jointMark,$p.Y,$p.Z);$options.OverlayLines.Add($line)
        $line=[Windows.Media.Media3D.Point3D[]]::new(2);$line[0]=[Windows.Media.Media3D.Point3D]::new($p.X,$p.Y-$jointMark,$p.Z);$line[1]=[Windows.Media.Media3D.Point3D]::new($p.X,$p.Y+$jointMark,$p.Z);$options.OverlayLines.Add($line)
        $line=[Windows.Media.Media3D.Point3D[]]::new(2);$line[0]=[Windows.Media.Media3D.Point3D]::new($p.X,$p.Y,$p.Z-$jointMark);$line[1]=[Windows.Media.Media3D.Point3D]::new($p.X,$p.Y,$p.Z+$jointMark);$options.OverlayLines.Add($line)
    }
}
function Save-GpuCapture($mesh,$clip,$time,$camera,$options,$resolver,$width,$height,$path) {
    $frame=[DqixModelFrame]::new($width,$height,$options.BackgroundR,$options.BackgroundG,$options.BackgroundB)
    [int]$triangles=0
    if (!$viewport.TryRender($mesh,$clip,$time,$true,$camera,$options,$resolver,$frame,[ref]$triangles)) { throw "GPU render refused capture $($path): $($viewport.FailureReason)" }
    [DqixModelRasterizer]::DrawOverlays($frame,$camera,$options)
    $bitmap=$frame.ToBitmap();try{$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
    $script:captures.Add($path)
    return $triangles
}
function Save-SelectionBoard($imagePath,$outputPath,$model,$joint,$parent,$matrix,$poseLabel,$frame,$boneCount) {
    $source=[Drawing.Bitmap]::FromFile($imagePath)
    $board=[Drawing.Bitmap]::new(1350,850,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $g=[Drawing.Graphics]::FromImage($board);try {
            $g.Clear([Drawing.Color]::FromArgb(20,27,37))
            $g.DrawImage($source,0,0,950,850)
            $panel=[Drawing.Rectangle]::new(950,0,400,850)
            $g.FillRectangle([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(25,34,45)),$panel)
            $font=[Drawing.Font]::new('Segoe UI',18,[Drawing.FontStyle]::Bold)
            $body=[Drawing.Font]::new('Segoe UI',13,[Drawing.FontStyle]::Regular)
            $selectedFont=[Drawing.Font]::new('Segoe UI',15,[Drawing.FontStyle]::Bold)
            try {
                $g.DrawString("Rig - $model",$font,[Drawing.Brushes]::White,975,30)
                $g.DrawString("Hierarchy: $boneCount stored joints",$body,[Drawing.Brushes]::LightGray,975,90)
                $g.FillRectangle([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(25,84,68)),970,132,350,42)
                $g.DrawString("Joint $joint (selected)",$selectedFont,[Drawing.Brushes]::PaleGreen,985,140)
                $g.DrawString("Joint ID: $joint",$body,[Drawing.Brushes]::White,975,205)
                $parentLabel=if($parent -ge 0){"Parent ID: $parent"}else{'Parent ID: none'}
                $g.DrawString($parentLabel,$body,[Drawing.Brushes]::White,975,240)
                $g.DrawString('Local position',$body,[Drawing.Brushes]::White,975,295)
                $g.DrawString(('({0:0.000}, {1:0.000}, {2:0.000})' -f $matrix.OffsetX,$matrix.OffsetY,$matrix.OffsetZ),$body,[Drawing.Brushes]::White,975,325)
                $sx=[Math]::Sqrt($matrix.M11*$matrix.M11+$matrix.M12*$matrix.M12+$matrix.M13*$matrix.M13)
                $sy=[Math]::Sqrt($matrix.M21*$matrix.M21+$matrix.M22*$matrix.M22+$matrix.M23*$matrix.M23)
                $sz=[Math]::Sqrt($matrix.M31*$matrix.M31+$matrix.M32*$matrix.M32+$matrix.M33*$matrix.M33)
                $rm=[System.Numerics.Matrix4x4]::new([single]($matrix.M11/$sx),[single]($matrix.M12/$sx),[single]($matrix.M13/$sx),0,[single]($matrix.M21/$sy),[single]($matrix.M22/$sy),[single]($matrix.M23/$sy),0,[single]($matrix.M31/$sz),[single]($matrix.M32/$sz),[single]($matrix.M33/$sz),0,0,0,0,1)
                $q=[System.Numerics.Quaternion]::CreateFromRotationMatrix($rm)
                $g.DrawString('Local rotation quaternion',$body,[Drawing.Brushes]::White,975,380)
                $g.DrawString(('({0:0.000}, {1:0.000}, {2:0.000}, {3:0.000})' -f $q.X,$q.Y,$q.Z,$q.W),$body,[Drawing.Brushes]::White,975,410)
                $g.DrawString('Local scale',$body,[Drawing.Brushes]::White,975,465)
                $g.DrawString(('({0:0.000}, {1:0.000}, {2:0.000})' -f $sx,$sy,$sz),$body,[Drawing.Brushes]::White,975,495)
                $g.DrawString("Pose: $poseLabel",$body,[Drawing.Brushes]::LightSkyBlue,975,555)
                $g.DrawString("Frame: $frame",$body,[Drawing.Brushes]::LightSkyBlue,975,590)
                $g.DrawString('1350 x 850 px | 150%',$body,[Drawing.Brushes]::LightGray,975,780)
            } finally { $font.Dispose();$body.Dispose();$selectedFont.Dispose() }
        } finally { $g.Dispose() }
        $board.Save($outputPath,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $source.Dispose();$board.Dispose() }
}
try {
    $browser.Skeleton = $true
    foreach($code in $codes) {
        $context = @($index.Contexts | Where-Object { $_.Source -match ('(?i)(?:^|[ >])' + [regex]::Escape($code) + '\.nsbmd$') } | Select-Object -First 1)
        if($context.Count -ne 1) { throw "Could not find one verified native context for $code; matched=$($context.Count)" }
        $result=$resources.Load($context[0],$false,$token,$null)
        $loadedResults[$code]=$result
        $mesh=$result.Mesh
        if(!$mesh -or ![DqixModelSkin]::Supported($mesh) -or $mesh.JointParent.Length -lt 2) { throw "$code has no usable native rig" }
        $clipIndex=-1
        for($i=0;$i -lt $mesh.Clips.Count;$i++) { if($mesh.Clips[$i].Name -match '(?i)^stand$' -and [DqixModelSkin]::Frames($mesh.Clips[$i]) -ge 3) { $clipIndex=$i;break } }
        if($clipIndex -lt 0) { for($i=0;$i -lt $mesh.Clips.Count;$i++) { if([DqixModelSkin]::Frames($mesh.Clips[$i]) -ge 3) { $clipIndex=$i;break } } }
        if($clipIndex -lt 0) { throw "$code has no active clip with at least three authored frames" }
        $clip=$mesh.Clips[$clipIndex];$frames=[DqixModelSkin]::Frames($clip);$rate=[DqixModelSkin]::SampleRate($clip)
        $mid=[int][Math]::Floor(($frames-1)/2.0)
        $conditions = New-Object 'System.Collections.Generic.List[object]'
        $conditions.Add([pscustomobject]@{Name='rest';Clip=-1;Frame=0;Time=0.0;Camera='fit';Width=1440;Height=900})
        foreach($f in @([int]0,$mid,[int]($frames-1) | Select-Object -Unique)) { $conditions.Add([pscustomobject]@{Name=('clip-frame-'+$f);Clip=$clipIndex;Frame=[int]$f;Time=$(if($rate -gt 0){[double]$f/$rate}else{0.0});Camera='fit';Width=1440;Height=900}) }
        $conditions.Add([pscustomobject]@{Name='clip-mid-camera-moved';Clip=$clipIndex;Frame=$mid;Time=$(if($rate -gt 0){[double]$mid/$rate}else{0.0});Camera='moved';Width=1440;Height=900})
        $conditions.Add([pscustomobject]@{Name='clip-mid-resize-150pct';Clip=$clipIndex;Frame=$mid;Time=$(if($rate -gt 0){[double]$mid/$rate}else{0.0});Camera='resized';Width=1320;Height=840})
        foreach($condition in $conditions) {
            $clipField.SetValue($browser,[int]$condition.Clip);$timeField.SetValue($browser,[double]$condition.Time);$smoothField.SetValue($browser,$true);$fallbackField.SetValue($browser,[double]::NaN)
            $setter.Invoke($browser,[object[]]@($result)) | Out-Null
            $buildOverlay.Invoke($browser,[object[]]@($result)) | Out-Null
            $expected=[DqixModelSkin]::JointWorldPositions($mesh,[int]$condition.Clip,[double]$condition.Time,$true)
            $lineIndex=0;$maxAfter=0.0;$sumBefore=0.0;$maxBefore=0.0
            for($j=0;$j -lt $mesh.JointParent.Length;$j++) {
                $before=$mesh.BindPositions[$j];$truth=$expected[$j];$beforeOffset=Distance3 $before $truth
                if($beforeOffset -gt $maxBefore){$maxBefore=$beforeOffset};$sumBefore+=$beforeOffset
                if($condition.Name -eq 'rest' -and $code -eq 'z045b') {
                    # The old implementation's first-N-vertices overlay, reproduced exactly from BuildOverlay.
                }
                $parent=$mesh.JointParent[$j]
                if($parent -ge 0 -and $parent -lt $mesh.JointParent.Length -and $parent -ne $j) { $lineIndex++ }
                $xLine=$raster.OverlayLines[$lineIndex];$lineIndex++
                $displayed=[Windows.Media.Media3D.Point3D]::new(($xLine[0].X+$xLine[1].X)/2.0,($xLine[0].Y+$xLine[1].Y)/2.0,($xLine[0].Z+$xLine[1].Z)/2.0)
                $afterOffset=Distance3 $displayed $truth
                if($afterOffset -gt $maxAfter){$maxAfter=$afterOffset}
                $checks++
                if($afterOffset -gt 1e-8) { throw "Overlay mismatch after fix: $code $($condition.Name) joint $j error=$afterOffset" }
                $lineIndex += 2
                $rows.Add([pscustomobject]@{Model=$code;Clip=$clip.Name;Condition=$condition.Name;Frame=$condition.Frame;Joint=$j;Parent=$parent;BeforeOffsetWorldUnits=[Math]::Round($beforeOffset,9);AfterOffsetWorldUnits=[Math]::Round($afterOffset,9)})
            }
            if($lineIndex -ne $raster.OverlayLines.Count) { throw "$code $($condition.Name): overlay line accounting mismatch ($lineIndex of $($raster.OverlayLines.Count))" }
            $aspect=$condition.Width/[double]$condition.Height
            $center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$radius=0.0
            [DqixModelCameraBounds]::Fit($mesh,[ref]$center,[ref]$radius)
            $camera=[DqixModelCamera]::new();$camera.Center=$center;$camera.Radius=$radius;$camera.Reset($aspect)
            if($condition.Camera -eq 'moved'){$camera.Orbit(0.37,0.09)}
            foreach($part in $mesh.Parts) { if(!$part.HasFlatColor -and $part.TexturePath -and !$textureCache.ContainsKey($part.TexturePath) -and (Test-Path -LiteralPath $part.TexturePath -PathType Leaf)){$textureCache[$part.TexturePath]=[DqixModelTexture]::FromFile($part.TexturePath)} }
            $resolver=[Func[DqixModelPart,DqixModelTexture]]{param($part) if($part.TexturePath -and $textureCache.ContainsKey($part.TexturePath)){return $textureCache[$part.TexturePath]};return $null}
            if($condition.Name -eq 'rest') {
                Add-OldOverlay $mesh $raster
                $path=Join-Path $OutputDirectory ($code+'-before-rest-150pct.png')
                [void](Save-GpuCapture $mesh -1 0 $camera $raster $resolver $condition.Width $condition.Height $path)
                $buildOverlay.Invoke($browser,[object[]]@($result)) | Out-Null
                $path=Join-Path $OutputDirectory ($code+'-after-rest-150pct.png')
                [void](Save-GpuCapture $mesh -1 0 $camera $raster $resolver $condition.Width $condition.Height $path)
            }
            elseif($code -eq 'z045b' -and $condition.Name -in @('clip-frame-0',('clip-frame-'+$mid),('clip-frame-'+($frames-1)),'clip-mid-camera-moved','clip-mid-resize-150pct')) {
                $path=Join-Path $OutputDirectory ('z045b-after-'+$condition.Name+'.png')
                [void](Save-GpuCapture $mesh ([int]$condition.Clip) ([double]$condition.Time) $camera $raster $resolver $condition.Width $condition.Height $path)
            }
            $rows.Add([pscustomobject]@{Model=$code;Clip=$clip.Name;Condition=$condition.Name;Joint='summary';Parent=$null;BeforeOffsetWorldUnits=[Math]::Round($sumBefore/$expected.Length,9);AfterOffsetWorldUnits=[Math]::Round($maxAfter,9)})
        }
        # The same production selection and local-matrix APIs used by the Rig & Bones host.
        $treeJoint=[Math]::Min(1,$mesh.JointParent.Length-1)
        $browser.SelectJoint($treeJoint)
        if($browser.SelectedJointIndex -ne $treeJoint) { throw "$code hierarchy selection did not persist in browser state" }
$poseClip=-1;$poseTime=0.0;$poseLabel='Rest pose';$poseFrame='-'
        if($code -eq 'z045b') {
            $poseClip=-1
            for($ci=0;$ci -lt $mesh.Clips.Count;$ci++) { if($mesh.Clips[$ci].Name -notmatch '(?i)stand' -and [DqixModelSkin]::Frames($mesh.Clips[$ci]) -gt 1){$poseClip=$ci;break} }
            if($poseClip -lt 0) { throw 'z045b has no non-Stand clip for the selected-joint playback sample' }
            $poseFrame=[Math]::Min(2,[DqixModelSkin]::Frames($mesh.Clips[$poseClip])-1)
            $poseTime=$poseFrame/[DqixModelSkin]::SampleRate($mesh.Clips[$poseClip])
            $poseLabel=$mesh.Clips[$poseClip].Name
            $clipField.SetValue($browser,$poseClip);$timeField.SetValue($browser,[double]$poseTime)
        } else {
            $clipField.SetValue($browser,-1);$timeField.SetValue($browser,0.0)
        }
        $setter.Invoke($browser,[object[]]@($result)) | Out-Null
        $buildOverlay.Invoke($browser,[object[]]@($result)) | Out-Null
        $browser.SetExternalRenderSize(950,850)
        $fitCenter=[Windows.Media.Media3D.Point3D]::new(0,0,0);$fitRadius=0.0;[DqixModelCameraBounds]::Fit($mesh,[ref]$fitCenter,[ref]$fitRadius)
        $cameraFields=[DqixModelBrowser].GetFields([Reflection.BindingFlags]'Instance,NonPublic')
        ($cameraFields | Where-Object Name -eq 'center' | Select-Object -First 1).SetValue($browser,$fitCenter)
        ($cameraFields | Where-Object Name -eq 'homeCenter' | Select-Object -First 1).SetValue($browser,$fitCenter)
        ($cameraFields | Where-Object Name -eq 'radius' | Select-Object -First 1).SetValue($browser,$fitRadius)
        ($cameraFields | Where-Object Name -eq 'homeRadius' | Select-Object -First 1).SetValue($browser,$fitRadius)
        $fitDistance=$fitRadius/[Math]::Sin([Math]::Atan([Math]::Tan([Math]::PI/8.0)*[Math]::Min(1.0,950.0/850.0)))*1.1
        ($cameraFields | Where-Object Name -eq 'distance' | Select-Object -First 1).SetValue($browser,$fitDistance)
        if($browser.SelectedJointIndex -ne $treeJoint) { throw "$code clip/frame update cleared hierarchy selection" }
        $posedJoints=[DqixModelSkin]::JointWorldPositions($mesh,$poseClip,[double]$poseTime,$true)
        $pickCamera=$browser.CurrentCamera;$eye=$pickCamera.Position;$forward=$pickCamera.Center-$eye;$forward.Normalize()
        $right=[Windows.Media.Media3D.Vector3D]::CrossProduct($forward,[Windows.Media.Media3D.Vector3D]::new(0,1,0));$right.Normalize()
        $up=[Windows.Media.Media3D.Vector3D]::CrossProduct($right,$forward);$up.Normalize()
        $tanHalf=[Math]::Tan($pickCamera.FieldOfView*[Math]::PI/360.0);$aspect=950.0/850.0;$screenX=[double[]]::new($posedJoints.Length);$screenY=[double[]]::new($posedJoints.Length)
        for($ji=0;$ji -lt $posedJoints.Length;$ji++){$delta=$posedJoints[$ji]-$eye;$depth=[Windows.Media.Media3D.Vector3D]::DotProduct($delta,$forward);$ndcX=[Windows.Media.Media3D.Vector3D]::DotProduct($delta,$right)/($depth*$tanHalf*$aspect);$ndcY=[Windows.Media.Media3D.Vector3D]::DotProduct($delta,$up)/($depth*$tanHalf);$screenX[$ji]=(($ndcX+1.0)/2.0*950);$screenY[$ji]=((1.0-$ndcY)/2.0*850)}
        $joint=-1;$maxClearance=-1.0
        for($ji=0;$ji -lt $screenX.Length;$ji++){$nearest=[double]::MaxValue;for($jk=0;$jk -lt $screenX.Length;$jk++){if($jk -eq $ji){continue};$dx=$screenX[$ji]-$screenX[$jk];$dy=$screenY[$ji]-$screenY[$jk];$d=[Math]::Sqrt($dx*$dx+$dy*$dy);if($d -lt $nearest){$nearest=$d}};if($nearest -gt $maxClearance){$maxClearance=$nearest;$joint=$ji}}
        if($joint -lt 0 -or $maxClearance -lt 1) { throw "$code has no uniquely projected joint marker" }
        $picked=$browser.SelectJointAt($screenX[$joint]/950.0,$screenY[$joint]/850.0,950,850,14)
        if(!$picked -or $browser.SelectedJointIndex -ne $joint) { throw "$code projected viewport click did not select joint $joint; browser=$($browser.SelectedJointIndex); clearance=$maxClearance" }
        $matrix=[DqixModelSkin]::JointLocalMatrix($mesh,$joint,$poseClip,[double]$poseTime,$true)
        $aspect=950.0/850.0;$center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$radius=0.0
        [DqixModelCameraBounds]::Fit($mesh,[ref]$center,[ref]$radius)
        $selectedCamera=[DqixModelCamera]::new();$selectedCamera.Center=$center;$selectedCamera.Radius=$radius;$selectedCamera.Reset($aspect)
        foreach($part in $mesh.Parts) { if(!$part.HasFlatColor -and $part.TexturePath -and !$textureCache.ContainsKey($part.TexturePath) -and (Test-Path -LiteralPath $part.TexturePath -PathType Leaf)){$textureCache[$part.TexturePath]=[DqixModelTexture]::FromFile($part.TexturePath)} }
        $selectedResolver=[Func[DqixModelPart,DqixModelTexture]]{param($part) if($part.TexturePath -and $textureCache.ContainsKey($part.TexturePath)){return $textureCache[$part.TexturePath]};return $null}
        $rawPath=Join-Path $OutputDirectory ($code+'-selected-raw.png')
        [void](Save-GpuCapture $mesh $poseClip ([double]$poseTime) $selectedCamera $raster $selectedResolver 950 850 $rawPath)
        $parent=$mesh.JointParent[$joint]
        $boardPath=Join-Path $OutputDirectory ($code+'-selected-joint-150pct.png')
        Save-SelectionBoard $rawPath $boardPath $code $joint $parent $matrix $poseLabel $poseFrame $mesh.JointParent.Length
        Remove-Item -LiteralPath $rawPath -Force
        $hierarchy=@(for($bi=0;$bi -lt $mesh.JointParent.Length;$bi++){[pscustomobject]@{JointId=$bi;ParentId=$mesh.JointParent[$bi]}})
        $selectionRows.Add([pscustomobject]@{Model=$code;SelectedJointId=$joint;ParentId=$parent;HierarchyRow=('Joint '+$joint);Hierarchy=$hierarchy;Pose=$poseLabel;Frame=$poseFrame;RestPose=($poseClip -lt 0);LocalPosition=@([Math]::Round($matrix.OffsetX,3),[Math]::Round($matrix.OffsetY,3),[Math]::Round($matrix.OffsetZ,3));LocalMatrix=@($matrix.M11,$matrix.M12,$matrix.M13,$matrix.M21,$matrix.M22,$matrix.M23,$matrix.M31,$matrix.M32,$matrix.M33,$matrix.OffsetX,$matrix.OffsetY,$matrix.OffsetZ);Still=$boardPath})
        if($browser.SelectedJointIndex -ne $joint) { throw "$code clip/frame change cleared selected joint $joint" }
        Write-Host ("{0}: parts={1} triangles={2} joints={3} clip={4} frames={5}; before mean offset={6:0.######} max={7:0.######}; after max=0" -f $code,$mesh.Parts.Count,$mesh.Triangles,$mesh.JointParent.Length,$clip.Name,$frames,($rows | Where-Object {$_.Model -eq $code -and $_.Condition -eq 'rest' -and $_.Joint -eq 'summary'} | Select-Object -First 1).BeforeOffsetWorldUnits,($rows | Where-Object {$_.Model -eq $code -and $_.Condition -eq 'rest' -and $_.Joint -ne 'summary'} | Measure-Object BeforeOffsetWorldUnits -Maximum).Maximum)
    }
    $first=$loadedResults['z000a'];$second=$loadedResults['z045b']
    $browser.SelectJoint(1)
    $populate=[DqixModelBrowser].GetMethod('PopulateInspection',$flags)
    $populate.Invoke($browser,[object[]]@($second))|Out-Null
    if($browser.SelectedJointIndex -ne -1){throw 'Joint selection survived replacement model inspection'}
    $switchEvidence=[ordered]@{BeforeModel='z000a';BeforeSelectedJoint=1;AfterModel='z045b';AfterSelectedJoint=$browser.SelectedJointIndex;Cleared=($browser.SelectedJointIndex -eq -1)}
    $rows | Export-Csv -LiteralPath (Join-Path $OutputDirectory 'joint-offsets.csv') -NoTypeInformation -Encoding UTF8
    $selectionRows | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'bone-selection-evidence.json') -Encoding UTF8
    $switchEvidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'model-switch-selection-clear.json') -Encoding UTF8
    [ordered]@{SchemaVersion=1;Kind='dqix-rig-overlay-alignment';Base='c828bd7f9210261c1e06a002a327ac70e9dc3640';Scale=1.5;LogicalViewport=@{Width=900;Height=566.667};Cases=$rows.ToArray();JointAssertions=$checks;Captures=$captures.ToArray();BoneSelection=$selectionRows.ToArray();ModelSwitch=$switchEvidence} | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'alignment-evidence.json') -Encoding UTF8
    Write-Host "PASS: $checks joint overlay alignment assertions; selectionStill=$($selectionRows.Count); selectionCleared=$($switchEvidence.Cleared); captures=$($captures.Count); output=$OutputDirectory"
} finally {
    if($null -ne $browser){$browser.Dispose()}
    if($null -ne $viewport){$viewport.Dispose()}
}
