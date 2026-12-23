[CmdletBinding()]
param([string]$OutputDirectory, [string]$Workspace, [switch]$SkipRealAreas, [switch]$SkipUI)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$token=[Threading.CancellationToken]::None
$checks=0
function Assert([string]$Name,[bool]$Passed){if(!$Passed){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Reject([string]$Name,[scriptblock]$Action){$failed=$false;try{& $Action|Out-Null}catch{$failed=$true};Assert $Name $failed}
Assert 'Area helpers compile and expose format version' ([DqixAreaScenes]::Version -eq 'dqix-area-scene-1')
Reject 'Truncated scene header rejects' {[DqixAreaScenes]::ReadScript([byte[]]@(1,2,3))}
$bad=[byte[]]::new(16);$bad[4]=16;$bad[0]=255
Reject 'Unbounded scene instruction count rejects' {[DqixAreaScenes]::ReadScript($bad)}
Reject 'Truncated pattern header rejects' {[DqixAreaScenes]::ReadPatterns([byte[]]@(1,2,3))}
Assert 'Repeat handles negative terrain texels' ([DqixModelRasterizer]::Address(-1,8,$true,$false) -eq 7 -and [DqixModelRasterizer]::Address(19,8,$true,$false) -eq 3)
Assert 'Mirror handles negative and positive periods' ([DqixModelRasterizer]::Address(-1,8,$true,$true) -eq 0 -and [DqixModelRasterizer]::Address(8,8,$true,$true) -eq 7 -and [DqixModelRasterizer]::Address(16,8,$true,$true) -eq 0)
Assert 'Clamp preserves existing model-atlas addressing' ([DqixModelRasterizer]::Address(-1,8,$false,$false) -eq 0 -and [DqixModelRasterizer]::Address(20,8,$false,$false) -eq 7)
$scriptBytes=[byte[]]::new(28)
[BitConverter]::GetBytes([int]1).CopyTo($scriptBytes,0);[BitConverter]::GetBytes([int]24).CopyTo($scriptBytes,4);[BitConverter]::GetBytes([int]4).CopyTo($scriptBytes,8)
$scriptBytes[16]=0x70;$scriptBytes[18]=1;$scriptBytes[24]=65
$parsed=[DqixAreaScenes]::ReadScript($scriptBytes)
Assert 'Script parameter disassembly uses aligned relative strings' ($parsed.Count -eq 1 -and $parsed[0].Text(0) -ceq 'A')
$bad=[byte[]]$scriptBytes.Clone();$bad[19]=3
Reject 'Reserved script parameter tag rejects' {[DqixAreaScenes]::ReadScript($bad)}
$bad=[byte[]]$scriptBytes.Clone();$bad[20]=255
Reject 'Out-of-range scene string rejects' {[DqixAreaScenes]::ReadScript($bad)}
$bad=[byte[]]$scriptBytes.Clone();$bad[24]=65;$bad[25]=65;$bad[26]=65;$bad[27]=65
Reject 'Unterminated scene string rejects' {[DqixAreaScenes]::ReadScript($bad)}
Assert 'Direct-colour scene rule accepts a palette-less format 7 texture' ([DqixAreaScenes]::DirectColourSceneTexture('',7))
Assert 'Direct-colour scene rule refuses a palette-less non-format-7 texture' (-not [DqixAreaScenes]::DirectColourSceneTexture('',3) -and -not [DqixAreaScenes]::DirectColourSceneTexture($null,4))
Assert 'Direct-colour scene rule refuses a format 7 texture that names a palette' (-not [DqixAreaScenes]::DirectColourSceneTexture('pal',7))
# Cross-area identical-copy rule: bind only when >=2 independent area banks carry the exact name
# and every carrier has identical stored texture content and identical decoded image bytes for the
# material palette. No name search, no single-copy fallback, no differing-copy guess.
$caA=[DqixAreaScenes+CrossAreaCandidate]::new();$caA.Source='Z/Z.nsbtx';$caA.TextureIdentity='T1';$caA.ImageIdentity='I1'
$caB=[DqixAreaScenes+CrossAreaCandidate]::new();$caB.Source='A/A.nsbtx';$caB.TextureIdentity='T1';$caB.ImageIdentity='I1'
$caNone=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@())
Assert 'Cross-area rule refuses a name in no bank' (-not $caNone.Bound -and $caNone.Reason -like 'no area archive bank carries tex*')
$caOne=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@($caA))
Assert 'Cross-area rule refuses a single-bank copy' (-not $caOne.Bound -and $caOne.Reason -like '*only one area bank carries tex (Z/Z.nsbtx)*')
$caTwo=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@($caA,$caB))
Assert 'Cross-area rule binds identical copies in two banks and sorts the source' ($caTwo.Bound -and $caTwo.Label -ceq 'cross-area identical-copy fallback (2 identical banks): A/A.nsbtx' -and $caTwo.Source -ceq 'A/A.nsbtx')
$caDiffT=[DqixAreaScenes+CrossAreaCandidate]::new();$caDiffT.Source='C/C.nsbtx';$caDiffT.TextureIdentity='T2';$caDiffT.ImageIdentity='I1'
$caDiff=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@($caA,$caDiffT))
Assert 'Cross-area rule refuses banks with different texture bytes' (-not $caDiff.Bound -and $caDiff.Reason -like '*different texture bytes for tex*')
$caDiffI=[DqixAreaScenes+CrossAreaCandidate]::new();$caDiffI.Source='C/C.nsbtx';$caDiffI.TextureIdentity='T1';$caDiffI.ImageIdentity='I2'
$caImage=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@($caA,$caDiffI))
Assert 'Cross-area rule refuses banks with different palette or image bytes' (-not $caImage.Bound -and $caImage.Reason -like '*different palette or image bytes for tex/pal*')
$caMissing=[DqixAreaScenes+CrossAreaCandidate]::new();$caMissing.Source='C/C.nsbtx';$caMissing.TextureIdentity='T1';$caMissing.ImageIdentity=''
$caUnproved=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@($caA,$caMissing))
Assert 'Cross-area rule refuses a carrier without a proved texture and palette' (-not $caUnproved.Bound -and $caUnproved.Reason -like '*cannot supply the same texture and palette for tex/pal*')
$caThree=[DqixAreaScenes+CrossAreaCandidate]::new();$caThree.Source='M/M.nsbtx';$caThree.TextureIdentity='T1';$caThree.ImageIdentity='I1'
$caCount=[DqixAreaScenes]::CrossAreaBinding('tex','pal',[DqixAreaScenes+CrossAreaCandidate[]]@($caA,$caB,$caThree))
Assert 'Cross-area rule reports the identical-bank count' ($caCount.Bound -and $caCount.Label -ceq 'cross-area identical-copy fallback (3 identical banks): A/A.nsbtx')
$panel=[DqixMapViewPanel]::new($null,$null)
try{
    $tree=$panel.Controls.Find('MapObjects',$true);$phaseControl=$panel.Controls.Find('MapTimeOfDay',$true);$fit=$panel.Controls.Find('FitMapView',$true);$focus=$panel.Controls.Find('FocusMapObject',$true)
    Assert 'Map panel exposes an object tree, day phase selector, fit and focus controls' ($tree.Length -eq 1 -and $phaseControl.Length -eq 1 -and $fit.Length -eq 1 -and $focus.Length -eq 1 -and !$phaseControl[0].Enabled -and !$fit[0].Enabled -and !$focus[0].Enabled)
    $yaw=$panel.ViewYaw;$pitch=$panel.ViewPitch;$panel.OrbitView(0.4,0.2)
    Assert 'Map camera orbit changes yaw and pitch' ([Math]::Abs($panel.ViewYaw-$yaw) -gt 0.3 -and [Math]::Abs($panel.ViewPitch-$pitch) -gt 0.1)
    $distance=$panel.ViewDistance;$panel.ZoomView(0.5)
    Assert 'Map camera zoom stays inside the radius bounds' ($panel.ViewDistance -lt $distance -and $panel.ViewDistance -ge 1.1)
    $centre=$panel.ViewCenter;$panel.PanView(40,20)
    Assert 'Map camera pan moves the focus point' (([Math]::Abs($panel.ViewCenter.X-$centre.X)+[Math]::Abs($panel.ViewCenter.Y-$centre.Y)+[Math]::Abs($panel.ViewCenter.Z-$centre.Z)) -gt 0.01)
    $panel.FitView()
    Assert 'Map panel commands are safe with no map loaded' (-not $panel.SelectPlacement(0,0) -and -not $panel.FocusSelected() -and -not $panel.SetTimeOfDay(1) -and -not $panel.Ready)
    $panel.ClearSelection('No matching 3D map area for this 2D map.')
    Assert 'Clearing an empty map panel keeps its plain message' ($panel.StatusLine -ceq 'No matching 3D map area for this 2D map.' -and $panel.ObjectTree.Nodes.Count -eq 0)
} finally { $panel.Dispose() }
$sceneRaster=[DqixAreaScenes]::SceneRasterOptions($false)
Assert 'Map scene raster options use the main preview face rule' ((-not $sceneRaster.TwoSided) -and $sceneRaster.HonorDoubleSided -and $sceneRaster.Supersample -eq 1)
$cullCamera=[DqixModelCamera]::new();$cullCamera.Center=[Windows.Media.Media3D.Point3D]::new(0,0,0);$cullCamera.Radius=1;$cullCamera.Distance=5;$cullCamera.Yaw=0;$cullCamera.Pitch=0
$cullPart=[DqixModelPart]::new();$cullPart.MaterialIndex=0;$cullPart.MaterialName='backface';$cullPart.HasFlatColor=$true;$cullPart.FlatR=10;$cullPart.FlatG=200;$cullPart.FlatB=20
foreach($p in @([Windows.Media.Media3D.Point3D]::new(-1,-1,0),[Windows.Media.Media3D.Point3D]::new(1,-1,0),[Windows.Media.Media3D.Point3D]::new(0,1,0))){$cullPart.Positions.Add($p)}
foreach($i in @(0,2,1)){$cullPart.Indices.Add($i)}
$cullMesh=[DqixModelMesh]::new();$cullMesh.Parts.Add($cullPart)
$cullTexture=[Func[DqixModelPart,DqixModelTexture]]{param($x) return $null}
$cullFrame=[DqixModelFrame]::new(64,64,28,32,42)
[void][DqixModelRasterizer]::Render($cullFrame,$cullCamera,$cullMesh.Parts,$cullTexture,$sceneRaster,[Threading.CancellationToken]::None)
$cullPixels=0
for($i=0;$i -lt $cullFrame.Pixels.Length;$i+=4){if($cullFrame.Pixels[$i] -ne 42 -or $cullFrame.Pixels[$i+1] -ne 32 -or $cullFrame.Pixels[$i+2] -ne 28){$cullPixels++}}
Assert 'Map scene raster options cull single-sided back faces' ($cullPixels -eq 0)
$cullPart.DoubleSided=$true
$doubleFrame=[DqixModelFrame]::new(64,64,28,32,42)
[void][DqixModelRasterizer]::Render($doubleFrame,$cullCamera,$cullMesh.Parts,$cullTexture,$sceneRaster,[Threading.CancellationToken]::None)
$doublePixels=0
for($i=0;$i -lt $doubleFrame.Pixels.Length;$i+=4){if($doubleFrame.Pixels[$i] -ne 42 -or $doubleFrame.Pixels[$i+1] -ne 32 -or $doubleFrame.Pixels[$i+2] -ne 28){$doublePixels++}}
Assert 'Map scene raster options keep both faces of a double-sided part' ($doublePixels -gt 100)
if(!$SkipRealAreas){
    # Map data comes from a prepared workspace, which already holds the unpacked tree the application
    # reads. The repository root stays a fallback for a tree someone unpacked there by hand. Nothing
    # here unpacks a ROM, copies ROM data into the repository, or writes any ROM-derived file.
    $mapCandidates=@()
    foreach($candidate in @($Workspace,$env:DQIX_WORKSPACE,$env:DQIX_VIEWER_WORKSPACE)){if($candidate){$mapCandidates+=$candidate}}
    $mapCandidates+=(Split-Path -Parent $PSScriptRoot)
    $MapTree=$null;$mapWorkspace=$null;$mapTried=@()
    foreach($candidate in $mapCandidates){
        $full=$candidate
        try{$full=[IO.Path]::GetFullPath($candidate)}catch{continue}
        if(!(Test-Path -LiteralPath $full)){$mapTried+="$full (not there)";continue}
        try{$MapTree=[DqixAreaScenes]::MapFolder($full);$mapWorkspace=$full;break}
        catch{$mapTried+="$full ("+$_.Exception.Message.Trim()+")"}
    }
    if(!$MapTree){
        Write-Host 'NOT RUN: no unpacked map tree was found, so the real-area checks cannot run.'
        Write-Host ('Looked in: ' + ($mapTried -join '; '))
        Write-Host 'Pass a prepared workspace with -Workspace, or set DQIX_WORKSPACE to one.'
        exit 2
    }
    if($mapWorkspace -eq [IO.Path]::GetFullPath($PSScriptRoot)){$mapSource='the repository root, a tree unpacked by hand'}
    else{$mapSource='prepared workspace '+$mapWorkspace}
    Write-Host ("Map tree: $MapTree (from $mapSource)")
    if(!$OutputDirectory){$OutputDirectory=Join-Path $PSScriptRoot ('TEST_AREA_SCENES\run-'+[guid]::NewGuid().ToString('N'))}
    $output=[DqixModelResources]::LocalPath($PSScriptRoot,$OutputDirectory)
    if(Test-Path -LiteralPath $output){throw 'Use a fresh test output directory.'}
    [void][IO.Directory]::CreateDirectory($output)
    # Scene scratch has to sit inside the workspace the options name, so it goes to that workspace's
    # own Staging folder, where the application keeps transient work, and is removed at the end.
    $scratchRoot=Join-Path $mapWorkspace ('Staging\area-scenes-'+[guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($scratchRoot)
    Write-Host "Scene scratch: $scratchRoot"
    $options=[DqixModelOptions]::new();$options.Workspace=$mapWorkspace;$options.CodeDirectory=(Split-Path -Parent $PSScriptRoot);$options.CacheDirectory=Join-Path $scratchRoot 'cache'
    foreach($name in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){
        $options.HelperHashes.Add($name,(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) }))).Hash)
    }
    $areas=[DqixAreaScenes]::Discover($mapWorkspace)
    Assert 'F02 and S03 are independently discoverable' ($areas.Contains('F02') -and $areas.Contains('S03'))
    $tiny=Join-Path $output 'sampler.png';$pixels=[Drawing.Bitmap]::new(2,1)
    try{$pixels.SetPixel(0,0,[Drawing.Color]::Red);$pixels.SetPixel(1,0,[Drawing.Color]::Blue);$pixels.Save($tiny)}finally{$pixels.Dispose()}
    $texture=[DqixModelTexture]::FromFile($tiny)
    $sampleMethod=[DqixModelRasterizer].GetMethod('Sample',[Reflection.BindingFlags]'Static,NonPublic')
    $args=[object[]]@($texture,1.25,0.0,$false,0,0,0,0);$sampleMethod.Invoke($null,$args)|Out-Null
    Assert 'Default raster sampling still clamps out-of-range UVs' ($args[4] -eq 0 -and $args[6] -eq 255)
    $texture.RepeatS=$true
    $args=[object[]]@($texture,1.25,0.0,$false,0,0,0,0);$sampleMethod.Invoke($null,$args)|Out-Null
    Assert 'Native terrain raster sampling repeats without an expanded atlas' ($args[4] -eq 255 -and $args[6] -eq 0)
    $args=[object[]]@($texture,1.0,0.0,$true,0,0,0,0);$sampleMethod.Invoke($null,$args)|Out-Null
    Assert 'Bilinear native addressing filters across the repeat seam' ($args[4] -eq 128 -and $args[6] -eq 128)
    $texture.MirrorS=$true
    $args=[object[]]@($texture,1.25,0.0,$false,0,0,0,0);$sampleMethod.Invoke($null,$args)|Out-Null
    Assert 'Native raster sampling mirrors the odd repeat period' ($args[4] -eq 0 -and $args[6] -eq 255)
    $archive=[DqixAreaScenes]::ReadArchive((Join-Path $MapTree 'F02.amdj'),$token)
    $patterns=[DqixAreaScenes]::ReadPatterns($archive.Members['F02M9998.nsbtp'].Data)
    Assert 'F02 native pattern length and target material' ($patterns.Count -eq 1 -and $patterns[0].Frames -eq 360 -and $patterns[0].Tracks[0].Material -ceq 'f02fir_scr')
    $track=$patterns[0].Tracks[0]
    Assert 'F02 pattern preserves irregular source key boundaries' ($track.Sample(4).Texture -ceq 'f02fir01' -and $track.Sample(5).Texture -ceq 'f02fir02' -and $track.Sample(10).Texture -ceq 'f02fir02' -and $track.Sample(11).Texture -ceq 'f02fir03')
    Assert 'Pattern changes palettes with textures' ($track.Sample(29).Palette -ceq 'f02fir06_pl')
    $protected=@{};foreach($a in @('F02','S03','B01M05','H05','X01M05')){foreach($ext in @('amdj','ambl')){$p=Join-Path $MapTree "$a.$ext";$protected[$p]=(Get-FileHash -LiteralPath $p).Hash}}
    $cancelled=[Threading.CancellationTokenSource]::new();$cancelled.Cancel()
    try{Reject 'Cancelled area load stops' {[DqixAreaScenes]::Load($options,'F02',$cancelled.Token,$null)}}finally{$cancelled.Dispose()}
    foreach($area in @('F02','S03','B01M05')){
        $scene=$null
        try{
            $scene=[DqixAreaScenes]::Load($options,$area,$token,$null)
            Assert "$area assembles nonempty model geometry" ($scene.States.Count -gt 0 -and $scene.Instances -gt 0)
            Assert "$area records original archive and member identities" ($scene.Evidence.Contains('stored=') -and $scene.Evidence.Contains('decoded='))
            $parts=$scene.Evaluate(0,0)
            $textured=@($parts|Where-Object {$_.TexturePath})
            Assert "$area resolves native shared textures" ($textured.Count -gt 0)
            Assert "$area has no silently unbound textured parts" (@($parts|Where-Object {!$_.TexturePath -and !$_.HasFlatColor}).Count -eq 0)
            $camera=[DqixModelCamera]::new();$b=$scene.Bounds
            $camera.Center=[Windows.Media.Media3D.Point3D]::new($b.X+$b.SizeX/2,$b.Y+$b.SizeY/2,$b.Z+$b.SizeZ/2)
            $camera.Radius=[Windows.Media.Media3D.Vector3D]::new($b.SizeX,$b.SizeY,$b.SizeZ).Length/2;$camera.Pitch=.65;$camera.Fit(4.0/3)
            $frame=[DqixModelFrame]::new(256,192,28,32,42)
            $sample=[Func[DqixModelPart,DqixModelTexture]]{param($part) $scene.Texture($part)}
            $count=[DqixModelRasterizer]::Render($frame,$camera,$parts,$sample,[DqixModelRasterOptions]::new(),$token)
            Assert "$area submits scene triangles" ($count -gt 0)
            $pixels=0;for($i=0;$i -lt $frame.Pixels.Length;$i+=4){if($frame.Pixels[$i] -ne 42 -or $frame.Pixels[$i+1] -ne 32 -or $frame.Pixels[$i+2] -ne 28){$pixels++}}
            Assert "$area produces visible pixels" ($pixels -gt 20)
            $bitmap=$frame.ToBitmap();try{$bitmap.Save((Join-Path $output "$area.png"))}finally{$bitmap.Dispose()}
            [IO.File]::WriteAllText((Join-Path $output "$area-evidence.txt"),$scene.Evidence)
            if($area -eq 'F02'){
                $state=@($scene.States|Where-Object {$_.Track -and $_.Track.Material -ceq 'f02fir_scr'})[0]
                Assert 'F02 six native pattern images loaded' ($state.Frames.Count -eq 6)
                [void]$scene.Evaluate(0,0);$first=$state.Part.TexturePath
                [void]$scene.Evaluate(0,5);$second=$state.Part.TexturePath
                Assert 'F02 pattern evaluation switches raster texture at frame 5' ($first -and $second -and $first -cne $second)
                [void]$scene.Evaluate(0,360);Assert 'Inspection pattern loop returns to frame zero' ($state.Part.TexturePath -ceq $first)
                $a=$scene.Evaluate(0,0).Count;$b=$scene.Evaluate(1,0).Count
                Assert 'Time states retain explicit visibility flags' (@($scene.States|Where-Object {$_.Flags -ne 15}).Count -gt 0)
                [void]$scene.Evaluate(0,0);Assert 'F02 animated fire is visible in time state zero' ($scene.Evaluate(0,0).Contains($state.Part))
                Assert 'F02 time state one excludes state-zero fire' (!$scene.Evaluate(1,0).Contains($state.Part))
                Assert 'Non-finite optional normals no longer drop F02M0300 geometry' ($scene.MissingResources -eq 0 -and @($scene.States|Where-Object {$_.Part.ModelName -ceq 'F02M0300'}).Count -gt 0 -and !$scene.Evidence.Contains('F02M0300: geometry unavailable:'))
            }
            if($area -eq 'S03'){
                $state=@($scene.States|Where-Object {$_.Track})[0]
                Assert 'S03 pattern first-key boundary holds first image' ($state.Track.Sample(0).Texture -ceq 's03m00fir01' -and $state.Track.Sample(7).Texture -ceq 's03m00fir02')
                # The material (nsbma) and UV (nsbta) tracks belong to their own materials, not to the
                # pattern material, so each track names the material that carries it. S03 data: one
                # nsbma on Mat_s03m00lgt01_ (73 frames), five nsbta states, first on Mat_s03m00wtr01_.
                # A track's 16-byte name has no terminator when it fills 16 bytes, so its display name
                # ends in '-' while the part keeps the exact native name.
                $colorState=@($scene.States|Where-Object {$_.ColorTrack})[0]
                $uvState=@($scene.States|Where-Object {$_.UVTrack})[0]
                Assert 'S03 combined native material and UV tracks are attached' ($scene.ColorTracks -eq 1 -and $scene.UVTracks -eq 5 -and $colorState.Part.MaterialName -ceq 'Mat_s03m00lgt01_' -and $colorState.ColorTrack.Material -ceq 'Mat_s03m00lgt01-' -and $colorState.ColorTrack.Frames -eq 73 -and $uvState.Part.MaterialName -ceq 'Mat_s03m00wtr01_')
            }
            $scratch=$scene.Directory
        }finally{if($scene){$scene.Dispose()}}
        Assert "$area scratch is cleaned after disposal" (!(Test-Path -LiteralPath $scratch))
    }
    $direct=$null
    try{
        $direct=[DqixAreaScenes]::Load($options,'H05',$token,$null)
        $states=@($direct.States|Where-Object {$_.MissingTexture -ceq 'h05m01gds09'})
        Assert 'H05 palette-less direct-colour scene texture binds' ($states.Count -gt 0 -and @($states|Where-Object {$_.Rest -ne $null -and $_.Rest.TextureName -ceq 'h05m01gds09' -and $_.Rest.PaletteSource -ceq 'direct colour (format 7)'}).Count -eq $states.Count -and !$direct.Evidence.Contains('H05M0100/Mat_h05m01gds09_ untextured:'))
        Assert 'H05 reports no missing texture for the direct-colour material' (@($direct.Missing|Where-Object {$_.Kind -eq 'missing-texture'}).Count -eq 0)
        $meshPlacement=@($direct.Placements|Where-Object {$_.HasMesh})[0]
        $placementBounds=$direct.BoundsOfPlacement($meshPlacement)
        Assert 'Placement bounds cover the placed object' (!$placementBounds.IsEmpty -and ($placementBounds.SizeX+$placementBounds.SizeY+$placementBounds.SizeZ) -gt 0)
        Assert 'First visible day phase resolves for the area' ($direct.FirstVisibleTimeOfDay() -ge 0 -and $direct.FirstVisibleTimeOfDay() -le 3)
    } finally { if($direct){$direct.Dispose()} }
    $crossCovered=$null
    try{
        $crossCovered=[DqixAreaScenes]::Load($options,'Z05M01',$token,$null)
        $crossState=@($crossCovered.States|Where-Object {$_.MissingTexture -ceq 'z01ds02' -and $_.Part.ModelName -ceq 'Z05MO01A'})[0]
        Assert 'Z05M01 binds z01ds02 by the proved cross-area identical-copy rule' ($crossState -ne $null -and $crossState.Rest -ne $null -and $crossState.Rest.TextureName -ceq 'z01ds02' -and $crossState.Rest.TextureSource -ceq 'cross-area identical-copy fallback (2 identical banks): Z01M01/Z01M01T1.nsbtx' -and $crossState.Rest.PaletteSource -ceq 'cross-area identical-copy fallback (2 identical banks): Z01M01/Z01M01T1.nsbtx' -and (Test-Path -LiteralPath $crossState.Rest.Path -PathType Leaf))
        Assert 'Z05M01 records the cross-area proof and removes the missing texture entry' ($crossCovered.Evidence.Contains('Cross-area identical-copy fallback: z01ds02/z01ds02_pl -> cross-area identical-copy fallback (2 identical banks): Z01M01/Z01M01T1.nsbtx') -and @($crossCovered.Missing|Where-Object {$_.Kind -eq 'missing-texture' -and $_.Texture -ceq 'z01ds02'}).Count -eq 0)
    } finally { if($crossCovered){$crossCovered.Dispose()} }
    foreach($refusalCase in @(
        @('B07M07','x04m23wal06','only one area bank carries x04m23wal06 (X04M23/X04M23T1.nsbtx); a single copy elsewhere is refused'),
        @('M09M12','m09m01wal01','area banks carry different texture bytes for m09m01wal01'),
        @('C01','c01m00grd02','no area archive bank carries c01m00grd02 (681 .ambl archives, 737 banks searched)'),
        @('S14M04','s14m01wll01','Native texture rotation is not enabled in the bounded SRT proof.'))){
        $refusedScene=$null
        try{
            $refusedScene=[DqixAreaScenes]::Load($options,$refusalCase[0],$token,$null)
            $refusedState=@($refusedScene.States|Where-Object {$_.MissingTexture -ceq $refusalCase[1]})[0]
            $refusedEntry=@($refusedScene.Missing|Where-Object {$_.Kind -eq 'missing-texture' -and $_.Texture -ceq $refusalCase[1]})[0]
            Assert ($refusalCase[0]+' keeps '+$refusalCase[1]+' refused with its proof reason') ($refusedState -ne $null -and $refusedState.Rest -eq $null -and $refusedEntry -ne $null -and $refusedEntry.Detail -like ('*'+$refusalCase[2]+'*'))
        } finally { if($refusedScene){$refusedScene.Dispose()} }
    }
    foreach($p in $protected.Keys){Assert 'Original area archive remains unchanged' ((Get-FileHash -LiteralPath $p).Hash -ceq $protected[$p])}
    if(!$SkipUI){
        function Pump([scriptblock]$Ready){$clock=[Diagnostics.Stopwatch]::StartNew();while(!(& $Ready)){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15;if($clock.Elapsed.TotalSeconds -gt 90){throw 'Area UI timeout'}}}
        $browser=[DqixAreaBrowser]::new($options)
        try{
            $browser.Show();[Windows.Forms.Application]::DoEvents();$browser.LoadArea('F02')
            Pump {!$browser.IsBusy}
            Assert 'Area UI loads scene asynchronously' ($null -ne $browser.CurrentScene)
            $capture=$browser.CaptureFrame(0,5);try{$capture.Save((Join-Path $output 'area-ui-frame5.png'))}finally{$capture.Dispose()}
            $scratch=$browser.CurrentScene.Directory
        }finally{$browser.Close();$browser.Dispose()}
        Pump {!(Test-Path -LiteralPath $scratch)}
        Assert 'Closing area UI releases scene scratch' (!(Test-Path -LiteralPath $scratch))
        $browser=[DqixAreaBrowser]::new($options)
        try{$browser.Show();[Windows.Forms.Application]::DoEvents();$browser.LoadArea('S03');$browser.Close()}finally{$browser.Dispose()}
        Pump {@(Get-ChildItem -LiteralPath $options.CacheDirectory -Directory -Filter 'area-*').Count -eq 0}
        Assert 'Closing during asynchronous area load leaves no scene scratch' (@(Get-ChildItem -LiteralPath $options.CacheDirectory -Directory -Filter 'area-*').Count -eq 0)
        $mapHost=[Windows.Forms.Form]::new();$mapHost.Width=1000;$mapHost.Height=700
        $mapPanel=[DqixMapViewPanel]::new($options,[DqixAreaScenes]::MapFolder($mapWorkspace))
        $mapHost.Controls.Add($mapPanel);$mapHost.Show();[Windows.Forms.Application]::DoEvents()
        try{
            Assert 'Map panel lists the workspace areas and starts F02' ($mapPanel.HasMap('F02') -and $mapPanel.SelectMap('F02'))
            Pump {$mapPanel.Ready -or $mapPanel.Failed}
            Assert 'Map panel draws F02 with counts in a valid day phase' ($mapPanel.Ready -and !$mapPanel.Failed -and $mapPanel.CurrentMap -ceq 'F02' -and $mapPanel.PartCount -gt 0 -and $mapPanel.TriangleCount -gt 0 -and $mapPanel.SceneLoadCount -eq 1 -and $mapPanel.SelectedTimeOfDay -ge 0 -and $mapPanel.SelectedTimeOfDay -le 3)
            Assert 'Map panel scene tree holds the BMBL group and its placements' ($mapPanel.ObjectTree.Nodes.Count -ge 1 -and @($mapPanel.ObjectTree.Nodes|Where-Object {$_.Text -ceq 'group F02M0000'}).Count -eq 1 -and @($mapPanel.ObjectTree.Nodes[0].Nodes).Count -gt 0)
            function TreeNodes($nodes){foreach($n in $nodes){$n;TreeNodes $n.Nodes}}
            $nodes=@(TreeNodes $mapPanel.ObjectTree.Nodes)
            $node=$nodes|Where-Object {$_.Tag -is [DqixAreaScenes+PlacementInfo] -and $_.Tag.HasMesh}|Select-Object -First 1
            $pick=$node.Tag
            Assert 'Selecting a placement updates the selection and status' ($mapPanel.SelectPlacement($pick.ScriptIndex,$pick.Key) -and $mapPanel.SelectedPlacement.Key -eq $pick.Key -and $mapPanel.StatusLine -match 'Selected: ' -and $mapPanel.StatusLine -match ('key ' + $pick.Key))
            $renders=$mapPanel.RenderCount;$focusOk=$mapPanel.FocusSelected()
            Pump {$mapPanel.RenderCount -gt $renders}
            Assert 'Focusing a selected placement frames its bounds' ($focusOk -and ($mapPanel.ViewCenter.X -ne 0 -or $mapPanel.ViewCenter.Z -ne 0) -and $mapPanel.ViewDistance -gt 0)
            $yaw=$mapPanel.ViewYaw;$renders=$mapPanel.RenderCount;$mapPanel.OrbitView(0.3,-0.1)
            Pump {$mapPanel.RenderCount -gt $renders}
            Assert 'Orbiting the map view changes the camera yaw' ([Math]::Abs($mapPanel.ViewYaw-$yaw) -gt 0.1)
            $distance=$mapPanel.ViewDistance;$renders=$mapPanel.RenderCount;$mapPanel.ZoomView(0.8)
            Pump {$mapPanel.RenderCount -gt $renders}
            Assert 'Zooming the map view changes the camera distance' ($mapPanel.ViewDistance -lt $distance)
            $centre=$mapPanel.ViewCenter;$renders=$mapPanel.RenderCount;$mapPanel.PanView(25,10)
            Pump {$mapPanel.RenderCount -gt $renders}
            Assert 'Panning the map view moves the camera centre' ([Math]::Abs($mapPanel.ViewCenter.X-$centre.X) -gt 0.001)
            $renders=$mapPanel.RenderCount;$mapPanel.FitView();Pump {$mapPanel.RenderCount -gt $renders}
            Assert 'Fit restores the scene frame orientation' ([Math]::Abs($mapPanel.ViewYaw-0.55) -lt 0.001 -and $mapPanel.ViewDistance -gt 0)
            $phase=$mapPanel.SelectedTimeOfDay;$renders=$mapPanel.RenderCount;$nextPhase=($phase+1)%4
            Assert 'Changing the day phase updates the selector' ($mapPanel.SetTimeOfDay($nextPhase) -and $mapPanel.SelectedTimeOfDay -eq $nextPhase)
            Pump {$mapPanel.RenderCount -gt $renders}
            Assert 'Day phase change re-renders the scene' ($mapPanel.RenderCount -gt $renders)
            Assert 'Map panel switches to Z05M01' ($mapPanel.SelectMap('Z05M01'))
            Pump {$mapPanel.CurrentMap -ceq 'Z05M01' -and ($mapPanel.Ready -or $mapPanel.Failed)}
            Assert 'Map panel shows no missing texture for cross-area-bound Z05M01' ($mapPanel.Ready -and !$mapPanel.Failed -and $mapPanel.MissingCount -eq 0)
            Assert 'Map panel switches to B07M07' ($mapPanel.SelectMap('B07M07'))
            Pump {$mapPanel.CurrentMap -ceq 'B07M07' -and ($mapPanel.Ready -or $mapPanel.Failed)}
            Assert 'Map panel selects its single-bank refused missing texture entry' ($mapPanel.Ready -and !$mapPanel.Failed -and $mapPanel.MissingCount -eq 1 -and $mapPanel.SelectMissing('missing-texture','x04m23wal06') -and $mapPanel.StatusLine -match 'Selected: missing-texture x04m23wal06')
            $loads=$mapPanel.SceneLoadCount
            Assert 'Switching back to F02 reuses the resident scene' ($mapPanel.SelectMap('F02') -and $mapPanel.LastLoadSource -ceq 'cache' -and $mapPanel.SceneLoadCount -eq $loads)
            Pump {$mapPanel.Ready}
            Assert 'Cached F02 becomes ready without a new load' ($mapPanel.Ready -and $mapPanel.CurrentMap -ceq 'F02' -and $mapPanel.SceneLoadCount -eq $loads)
        } finally { $mapHost.Close();$mapPanel.Dispose();$mapHost.Dispose() }
        Pump {@(Get-ChildItem -LiteralPath $options.CacheDirectory -Directory -Filter 'area-*').Count -eq 0}
        Assert 'Closing the map panel releases its resident scene scratch' (@(Get-ChildItem -LiteralPath $options.CacheDirectory -Directory -Filter 'area-*').Count -eq 0)
    }
    if(Test-Path -LiteralPath $scratchRoot){Remove-Item -LiteralPath $scratchRoot -Recurse -Force -ErrorAction SilentlyContinue}
    Write-Host "Captures/evidence: $output"
}
Write-Host "PASS: $checks area scene checks"
