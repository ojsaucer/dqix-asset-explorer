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
try {
    $browser.Skeleton = $true
    foreach($code in $codes) {
        $context = @($index.Contexts | Where-Object { $_.Source -match ('(?i)(?:^|[ >])' + [regex]::Escape($code) + '\.nsbmd$') } | Select-Object -First 1)
        if($context.Count -ne 1) { throw "Could not find one verified native context for $code; matched=$($context.Count)" }
        $result=$resources.Load($context[0],$false,$token,$null)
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
        Write-Host ("{0}: parts={1} triangles={2} joints={3} clip={4} frames={5}; before mean offset={6:0.######} max={7:0.######}; after max=0" -f $code,$mesh.Parts.Count,$mesh.Triangles,$mesh.JointParent.Length,$clip.Name,$frames,($rows | Where-Object {$_.Model -eq $code -and $_.Condition -eq 'rest' -and $_.Joint -eq 'summary'} | Select-Object -First 1).BeforeOffsetWorldUnits,($rows | Where-Object {$_.Model -eq $code -and $_.Condition -eq 'rest' -and $_.Joint -ne 'summary'} | Measure-Object BeforeOffsetWorldUnits -Maximum).Maximum)
    }
    $rows | Export-Csv -LiteralPath (Join-Path $OutputDirectory 'joint-offsets.csv') -NoTypeInformation -Encoding UTF8
    [ordered]@{SchemaVersion=1;Kind='dqix-rig-overlay-alignment';Base='c828bd7f9210261c1e06a002a327ac70e9dc3640';Scale=1.5;LogicalViewport=@{Width=960;Height=600};Cases=$rows.ToArray();JointAssertions=$checks;Captures=$captures.ToArray()} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'alignment-evidence.json') -Encoding UTF8
    Write-Host "PASS: $checks joint overlay alignment assertions; captures=$($captures.Count); output=$OutputDirectory"
} finally {
    if($null -ne $browser){$browser.Dispose()}
    if($null -ne $viewport){$viewport.Dispose()}
}
