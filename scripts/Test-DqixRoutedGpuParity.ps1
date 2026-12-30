[CmdletBinding()]
param(
    [string]$CheckpointPath = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json',
    [string]$ScratchRoot = 'J:\dqix-agent2-gpu-frame-profile',
    [string]$OutJson = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
. "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$run = Join-Path $ScratchRoot ('routed-parity-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$sourceCheckpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
$sourceWorkspace = [string]$sourceCheckpoint.DataWorkspace
$workspace = Join-Path $ScratchRoot ([IO.Path]::GetFileName($sourceWorkspace))
$checkpointCopy = Join-Path $workspace 'checkpoint\viewer-checkpoint.json'
if (-not (Test-Path -LiteralPath $checkpointCopy -PathType Leaf)) {
    [void][IO.Directory]::CreateDirectory($workspace)
    $skip = @('Staging','Diagnostics','startup-cache','VIEWER_USER_DATA','VIEWER_USER_DATAstartup-cache')
    foreach ($entry in Get-ChildItem -LiteralPath $sourceWorkspace -Force) {
        if ($entry.PSIsContainer -and $skip -contains $entry.Name) { continue }
        if (-not $entry.PSIsContainer -and $entry.Extension -match '^\.(nds|3ds|rom)$') { continue }
        Copy-Item -LiteralPath $entry.FullName -Destination $workspace -Recurse
    }
}
$workspaceCheckpoint = Get-Content -LiteralPath $checkpointCopy -Raw -Encoding UTF8 | ConvertFrom-Json
$workspaceCheckpoint.DataWorkspace = $workspace
$workspaceCheckpoint.ManifestDirectory = Join-Path $workspace ([IO.Path]::GetFileName([string]$sourceCheckpoint.ManifestDirectory))
[IO.File]::WriteAllText($checkpointCopy,($workspaceCheckpoint | ConvertTo-Json -Depth 100),(New-Object System.Text.UTF8Encoding($false)))
$cacheRoot = Join-Path $workspace ('VIEWER_USER_DATA\routed-parity-' + [Guid]::NewGuid().ToString('N'))
$cacheCreated = $false
$viewport = $null
$records = New-Object 'System.Collections.Generic.List[object]'
$routeRecords = New-Object 'System.Collections.Generic.List[object]'
$token = [Threading.CancellationToken]::None
function Compare-Frames([DqixModelFrame]$A,[DqixModelFrame]$B) {
    $pixels = $A.Width * $A.Height; $different = 0; [long]$sum = 0
    for ($i = 0; $i -lt $A.Pixels.Length; $i += 4) {
        $dr=[Math]::Abs([int]$A.Pixels[$i+2]-[int]$B.Pixels[$i+2]); $dg=[Math]::Abs([int]$A.Pixels[$i+1]-[int]$B.Pixels[$i+1]); $db=[Math]::Abs([int]$A.Pixels[$i]-[int]$B.Pixels[$i])
        if (($dr+$dg+$db) -gt 0) { $different++ }; $sum += $dr+$dg+$db
    }
    [pscustomobject]@{ Similarity=[Math]::Round(1.0-($different/[double]$pixels),5); DifferingPixels=$different; MeanAbsChannelDiff=[Math]::Round($sum/(3.0*$pixels),4) }
}
try {
    $startup = & "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpointCopy -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
    $library = $startup.Library
    if (-not [DqixViewerStartup]::PrivateWorkspaceFolder($cacheRoot)) { throw "Cannot establish private workspace cache permissions: $cacheRoot" }
    $cacheCreated = $true
    $library.ModelOptions.CacheDirectory = $cacheRoot
    $resources = [DqixModelResources]::new($library,$library.ModelOptions)
    $index = $resources.BuildIndex($token,$null)
    $viewport = [DqixGpuViewport]::new()
    $textureCache = @{}
    $modelCount = 0
    foreach ($context in $index.Contexts) {
        if ($modelCount -ge 5) { break }
        if ($context.Source -notmatch '\.(chr|gp2)\s*>\s*[^>]+\.nsbmd$') { continue }
        $result = $null
        try { $result = $resources.Load($context,$false,$token,$null) } catch { continue }
        $mesh = $result.Mesh
        if (!$mesh -or $mesh.Parts.Count -lt 5 -or $mesh.Triangles -lt 300) { continue }
        foreach ($part in $mesh.Parts) {
            if (!$part.HasFlatColor -and $part.TexturePath -and !$textureCache.ContainsKey($part.TexturePath) -and (Test-Path -LiteralPath $part.TexturePath -PathType Leaf)) { $textureCache[$part.TexturePath] = [DqixModelTexture]::FromFile($part.TexturePath) }
        }
        $resolver = [Func[DqixModelPart,DqixModelTexture]]{ param($part) if ($part.TexturePath -and $textureCache.ContainsKey($part.TexturePath)) { return $textureCache[$part.TexturePath] }; return $null }
        $centre=[Windows.Media.Media3D.Point3D]::new(0,0,0);$radius=0.0;[DqixModelCameraBounds]::Fit($mesh,[ref]$centre,[ref]$radius);$camera=[DqixModelCamera]::new();$camera.Center=$centre;$camera.Radius=$radius;$camera.Reset(877.0/195.0)
        $opts=[DqixModelRasterOptions]::new();$opts.TwoSided=$false;$opts.HonorDoubleSided=$true;$opts.FallbackTwoSidedWhenBlank=$true;$opts.FallbackIgnoreAlphaWhenBlank=$true;$opts.FallbackTurnedYawWhenBlank=$true
        $sw=[DqixModelFrame]::new(877,195,$opts.BackgroundR,$opts.BackgroundG,$opts.BackgroundB);[void][DqixModelRasterizer]::Render($sw,$camera,$mesh.Parts,$resolver,$opts,$token)
        $gpu=[DqixModelFrame]::new(877,195,$opts.BackgroundR,$opts.BackgroundG,$opts.BackgroundB);$triangles=0;$gpuOk=$viewport.TryRender($mesh,-1,0,$false,$camera,$opts,$resolver,$gpu,[ref]$triangles)
        $cmp=if($gpuOk){Compare-Frames $sw $gpu}else{[pscustomobject]@{Similarity=0.0;DifferingPixels=877*195;MeanAbsChannelDiff=-1.0}}
        $records.Add([pscustomobject]@{Kind='large-static-preview';Name=$context.Source;Backend=if($gpuOk){'GPU'}else{'software fallback'};Similarity=$cmp.Similarity;DifferingPixels=$cmp.DifferingPixels;MeanAbsChannelDiff=$cmp.MeanAbsChannelDiff;GpuFailureReason=$viewport.FailureReason})
        if ($modelCount -eq 0) {
            $oldBackend=[Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND','Process')
            $browser=[DqixModelBrowser]::new($library,$library.ModelOptions)
            try {
                [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND','auto','Process')
                $setter=[DqixModelBrowser].GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').GetSetMethod($true)
                [void]$setter.Invoke($browser,[object[]]@($result))
                $routeMethod=[DqixModelBrowser].GetMethod('GpuRenderingRequested',[Reflection.BindingFlags]'Instance,NonPublic')
                $routeArgs=[object[]]@($null)
                $autoGpu=[bool]$routeMethod.Invoke($browser,$routeArgs)
                $autoReason=[string]$routeArgs[0]
                $animatingField=[DqixModelBrowser].GetField('animating',[Reflection.BindingFlags]'Instance,NonPublic')
                $animatingField.SetValue($browser,$true)
                $routeArgs=[object[]]@($null)
                $animationGpu=[bool]$routeMethod.Invoke($browser,$routeArgs)
                $animationReason=[string]$routeArgs[0]
                $routeRecords.Add([pscustomobject]@{Case='large complex static model preview';Backend=if($autoGpu){'GPU'}else{'software'};Reason=$autoReason;Verified=($autoGpu -and $autoReason -like 'GPU selected: model preview*')})
                $routeRecords.Add([pscustomobject]@{Case='active animation';Backend=if($animationGpu){'GPU'}else{'software'};Reason=$animationReason;Verified=($animationGpu -and $animationReason -like 'GPU selected: animated model preview*')})
            } finally { $browser.Dispose(); [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process') }
        }
        $modelCount++
    }
    $smallPath = Join-Path $workspace 'TEXTURE_EXPORT\assets\a003672\files\z077a_i1.nsbmd'
    if (Test-Path -LiteralPath $smallPath -PathType Leaf) {
        $smallContext = $resources.RegisterLooseModel($smallPath,$token)
        $smallResult = $resources.Load($smallContext,$false,$token,$null)
        $smallBrowser = [DqixModelBrowser]::new($library,$library.ModelOptions)
        $oldBackend = [Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND','Process')
        try {
            [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND','auto','Process')
            $setter=[DqixModelBrowser].GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').GetSetMethod($true)
            [void]$setter.Invoke($smallBrowser,[object[]]@($smallResult))
            $routeMethod=[DqixModelBrowser].GetMethod('GpuRenderingRequested',[Reflection.BindingFlags]'Instance,NonPublic')
            $smallRouteArgs=[object[]]@($null);$smallGpu=[bool]$routeMethod.Invoke($smallBrowser,$smallRouteArgs);$smallReason=[string]$smallRouteArgs[0]
            $routeRecords.Add([pscustomobject]@{Case='small 108-triangle model preview';Backend=if($smallGpu){'GPU'}else{'software'};Reason=$smallReason;Verified=($smallGpu -and $smallResult.Mesh.Triangles -eq 108 -and $smallResult.Mesh.Parts.Count -eq 9)})
        } finally { $smallBrowser.Dispose(); [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process') }
    } else { $routeRecords.Add([pscustomobject]@{Case='small 108-triangle model preview';Backend='unmeasured';Reason='verified z077a native model file missing';Verified=$false}) }

    $abyssModelPath = Join-Path $workspace 'TEXTURE_EXPORT\assets\a071338\files\z084b.nsbmd'
    $abyssMotionRoot = Join-Path $workspace 'TEXTURE_EXPORT\assets\a071338\files'
    if (!(Test-Path -LiteralPath $abyssModelPath -PathType Leaf)) { throw 'USA z084b native model file is missing.' }
    $abyssContext = $resources.RegisterLooseModel($abyssModelPath,$token)
    $abyssAnimations = New-Object 'System.Collections.Generic.List[DqixAnimationMember]'
    foreach ($motionName in @('stand.nsbca','attack0a.nsbca')) {
        $motionPath = Join-Path $abyssMotionRoot $motionName
        if (!(Test-Path -LiteralPath $motionPath -PathType Leaf)) { throw ('USA z084b animation member is missing: ' + $motionName) }
        $motionFile = Get-Item -LiteralPath $motionPath
        $motion = [DqixAnimationMember]::new()
        $motion.Path = $motionPath
        $motion.SHA256 = (Get-FileHash -LiteralPath $motionPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $motion.Name = $motionName
        $motion.Identity = 'data\pack_lv5\enemy.gp2 > z084b.mon > z084b.cchr > decoded.cchr > ' + $motionName
        $motion.Ancestry = 'data\pack_lv5\enemy.gp2 > z084b.mon > z084b.cchr'
        $motion.NativeId = 'nsbca'; $motion.Bytes = $motionFile.Length; $motion.Kind = 'nsbca'; $motion.ZoneMask = 1; $motion.ZoneSlot = 0
        $motion.Source = $motion.Identity
        $abyssAnimations.Add($motion)
    }
    $abyssResult = $resources.Load($abyssContext,$false,$token,$null,$abyssAnimations)
    $abyssMesh = $abyssResult.Mesh
    $standIndex = -1; $attackIndex = -1
    for ($ci=0; $ci -lt $abyssMesh.Clips.Count; $ci++) {
        if ($abyssMesh.Clips[$ci].Name -eq 'stand') { $standIndex = $ci }
        if ($abyssMesh.Clips[$ci].Name -eq 'attack0a') { $attackIndex = $ci }
    }
    if ($standIndex -lt 0 -or $attackIndex -lt 0) { throw ('z084b stand/attack clips absent; clips=' + (($abyssMesh.Clips | ForEach-Object Name) -join ',')) }
    foreach ($part in $abyssMesh.Parts) {
        if (!$part.HasFlatColor -and $part.TexturePath -and !$textureCache.ContainsKey($part.TexturePath) -and (Test-Path -LiteralPath $part.TexturePath -PathType Leaf)) { $textureCache[$part.TexturePath] = [DqixModelTexture]::FromFile($part.TexturePath) }
    }
    $abyssResolver = [Func[DqixModelPart,DqixModelTexture]]{ param($part) if ($part.TexturePath -and $textureCache.ContainsKey($part.TexturePath)) { return $textureCache[$part.TexturePath] }; return $null }
    $abyssCentre=[Windows.Media.Media3D.Point3D]::new(0,0,0);$abyssRadius=0.0;[DqixModelCameraBounds]::Fit($abyssMesh,[ref]$abyssCentre,[ref]$abyssRadius)
    $abyssCamera=[DqixModelCamera]::new();$abyssCamera.Center=$abyssCentre;$abyssCamera.Radius=$abyssRadius;$abyssCamera.Reset(900.0/567.0)
    $abyssOpts=[DqixModelRasterOptions]::new();$abyssOpts.TwoSided=$false;$abyssOpts.HonorDoubleSided=$true;$abyssOpts.FallbackTwoSidedWhenBlank=$true;$abyssOpts.FallbackIgnoreAlphaWhenBlank=$true;$abyssOpts.FallbackTurnedYawWhenBlank=$true
    $abyssBrowser=[DqixModelBrowser]::new($library,$library.ModelOptions);$oldBackend=[Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND','Process')
    try {
        [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND','auto','Process')
        $setter=[DqixModelBrowser].GetProperty('CurrentResult',[Reflection.BindingFlags]'Instance,Public,NonPublic').GetSetMethod($true)
        [void]$setter.Invoke($abyssBrowser,[object[]]@($abyssResult))
        $animatingField=[DqixModelBrowser].GetField('animating',[Reflection.BindingFlags]'Instance,NonPublic');$animatingField.SetValue($abyssBrowser,$true)
        $routeMethod=[DqixModelBrowser].GetMethod('GpuRenderingRequested',[Reflection.BindingFlags]'Instance,NonPublic')
        $routeArgs=[object[]]@($null);$animatedGpu=[bool]$routeMethod.Invoke($abyssBrowser,$routeArgs);$animatedReason=[string]$routeArgs[0]
        $routeRecords.Add([pscustomobject]@{Case='z084b active monster animation';Backend=if($animatedGpu){'GPU'}else{'software'};Reason=$animatedReason;Verified=($animatedGpu -and $animatedReason -like 'GPU selected: animated model preview*')})
    } finally { $abyssBrowser.Dispose(); [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process') }
    $abyssFrames = New-Object 'System.Collections.Generic.List[object]'
    $standCount = [DqixModelSkin]::Frames($abyssMesh.Clips[$standIndex])
    $standRate = [DqixModelSkin]::SampleRate($abyssMesh.Clips[$standIndex])
    $standSamples = @(0,[Math]::Max(0,[int][Math]::Floor(($standCount-1)/2.0)),[Math]::Max(0,$standCount-1)) | Select-Object -Unique
    $attackCount = [DqixModelSkin]::Frames($abyssMesh.Clips[$attackIndex])
    $attackRate = [DqixModelSkin]::SampleRate($abyssMesh.Clips[$attackIndex])
    $attackSamples = @([Math]::Max(0,[int][Math]::Floor(($attackCount-1)/2.0)))
    $abyssSamplePairs = New-Object 'System.Collections.Generic.List[object]'
    foreach ($f in $standSamples) { $abyssSamplePairs.Add([pscustomobject]@{Index=$standIndex;Name='stand';Frame=[int]$f}) }
    foreach ($f in $attackSamples) { $abyssSamplePairs.Add([pscustomobject]@{Index=$attackIndex;Name='attack0a';Frame=[int]$f}) }
    foreach ($sample in $abyssSamplePairs) {
        $rate = if ($sample.Name -eq 'stand') { $standRate } else { $attackRate }
        $time = if ($rate -gt 0) { [double]$sample.Frame / $rate } else { 0.0 }
        [DqixModelSkin]::Pose($abyssMesh,$sample.Index,$time,$true)
        $swFrame=[DqixModelFrame]::new(900,567,$abyssOpts.BackgroundR,$abyssOpts.BackgroundG,$abyssOpts.BackgroundB)
        [void][DqixModelRasterizer]::Render($swFrame,$abyssCamera,$abyssMesh.Parts,$abyssResolver,$abyssOpts,$token)
        $gpuFrame=[DqixModelFrame]::new(900,567,$abyssOpts.BackgroundR,$abyssOpts.BackgroundG,$abyssOpts.BackgroundB);$triangles=0
        $gpuOk=$viewport.TryRender($abyssMesh,$sample.Index,$time,$true,$abyssCamera,$abyssOpts,$abyssResolver,$gpuFrame,[ref]$triangles)
        $cmp=if($gpuOk){Compare-Frames $swFrame $gpuFrame}else{[pscustomobject]@{Similarity=0.0;DifferingPixels=900*567;MeanAbsChannelDiff=-1.0}}
        $abyssFrames.Add([pscustomobject]@{Kind='animated-model';Name=('z084b '+$sample.Name);Frame=$sample.Frame;TimeSeconds=[Math]::Round($time,6);Backend=if($gpuOk){'GPU'}else{'software fallback'};Similarity=$cmp.Similarity;DifferingPixels=$cmp.DifferingPixels;MeanAbsChannelDiff=$cmp.MeanAbsChannelDiff;GpuFailureReason=$viewport.FailureReason})
    }
    foreach ($sample in $abyssFrames) { $records.Add($sample) }
    foreach ($area in @('B01M05','Z01M01','D04M02','S03','Z05M01')) {
        $scene=[DqixAreaScenes]::Load($library.ModelOptions,$area,$token,$null)
        try {
            $parts=$scene.EvaluateAt($scene.FirstVisibleTimeOfDay(),0);$mesh=[DqixModelMesh]::new();$mesh.ModelName='map-scene-preview:'+$area;$mesh.Parts=$parts
            $camera=[DqixAreaCamera]::new();$camera.Fit($scene.Bounds,1034.0/212.0);$view=$camera.Snapshot();$opts=[DqixAreaScenes]::SceneRasterOptions($false);$resolver=[Func[DqixModelPart,DqixModelTexture]]{param($part) return $scene.Texture($part)}
            $sw=[DqixModelFrame]::new(1034,212,$opts.BackgroundR,$opts.BackgroundG,$opts.BackgroundB);[void][DqixModelRasterizer]::Render($sw,$view,$parts,$resolver,$opts,$token)
            $gpu=[DqixModelFrame]::new(1034,212,$opts.BackgroundR,$opts.BackgroundG,$opts.BackgroundB);$triangles=0;$gpuOk=$viewport.TryRenderStaticParts($mesh,$view,$opts,$resolver,$gpu,[ref]$triangles)
            $cmp=if($gpuOk){Compare-Frames $sw $gpu}else{[pscustomobject]@{Similarity=0.0;DifferingPixels=1034*212;MeanAbsChannelDiff=-1.0}}
            $records.Add([pscustomobject]@{Kind='map';Name=$area;Source=$scene.AmblPath;Backend=if($gpuOk){'GPU'}else{'software fallback'};Similarity=$cmp.Similarity;DifferingPixels=$cmp.DifferingPixels;MeanAbsChannelDiff=$cmp.MeanAbsChannelDiff;GpuFailureReason=$viewport.FailureReason})
        } finally { $scene.Dispose() }
    }
    if ($modelCount -lt 5) { throw "Only $modelCount large complex static models were found; five are required." }
    if (@($routeRecords|Where-Object{-not $_.Verified}).Count -gt 0) { throw 'A model backend routing case did not select its expected backend.' }
    $json=[ordered]@{Timestamp=(Get-Date).ToString('o');ParityBar=0.90;Routing=$routeRecords.ToArray();Samples=$records.ToArray()}|ConvertTo-Json -Depth 8
    if ($OutJson) { [IO.File]::WriteAllText($OutJson,$json,(New-Object System.Text.UTF8Encoding($false))) }
    Write-Output $json
    if (@($records|Where-Object{$_.Similarity -lt 0.90}).Count -gt 0) { exit 1 }
} finally {
    if ($viewport) { $viewport.Dispose() }
    if ($cacheCreated -and [IO.Directory]::Exists($cacheRoot)) { try { [IO.Directory]::Delete($cacheRoot,$true) } catch { } }
    if ([IO.Directory]::Exists($run)) { try { [IO.Directory]::Delete($run,$true) } catch { } }
}
