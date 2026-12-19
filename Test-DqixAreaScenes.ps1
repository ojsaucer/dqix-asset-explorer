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
if(!$SkipRealAreas){
    # Map data comes from a prepared workspace, which already holds the unpacked tree the application
    # reads. The repository root stays a fallback for a tree someone unpacked there by hand. Nothing
    # here unpacks a ROM, copies ROM data into the repository, or writes any ROM-derived file.
    $mapCandidates=@()
    foreach($candidate in @($Workspace,$env:DQIX_WORKSPACE,$env:DQIX_VIEWER_WORKSPACE)){if($candidate){$mapCandidates+=$candidate}}
    $mapCandidates+=$PSScriptRoot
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
    $options=[DqixModelOptions]::new();$options.Workspace=$mapWorkspace;$options.CodeDirectory=$PSScriptRoot;$options.CacheDirectory=Join-Path $scratchRoot 'cache'
    foreach($name in @('DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelGeometry.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){
        $options.HelperHashes.Add($name,(Get-FileHash -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { Join-Path $PSScriptRoot ('src\DqixDesktop\' + $name) }))).Hash)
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
    $protected=@{};foreach($a in @('F02','S03','B01M05')){foreach($ext in @('amdj','ambl')){$p=Join-Path $MapTree "$a.$ext";$protected[$p]=(Get-FileHash -LiteralPath $p).Hash}}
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
    }
    if(Test-Path -LiteralPath $scratchRoot){Remove-Item -LiteralPath $scratchRoot -Recurse -Force -ErrorAction SilentlyContinue}
    Write-Host "Captures/evidence: $output"
}
Write-Host "PASS: $checks area scene checks"
