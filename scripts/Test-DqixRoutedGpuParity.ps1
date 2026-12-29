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
                $routeRecords.Add([pscustomobject]@{Case='large complex static model preview';Backend=if($autoGpu){'GPU'}else{'software'};Reason=$autoReason;Verified=($autoGpu -and $autoReason -like 'GPU selected: large complex static preview*')})
                $routeRecords.Add([pscustomobject]@{Case='active animation';Backend=if($animationGpu){'GPU'}else{'software'};Reason=$animationReason;Verified=(!$animationGpu -and $animationReason -eq 'software selected: animation playback is active')})
            } finally { $browser.Dispose(); [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process') }
        }
        $modelCount++
    }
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
    if ($modelCount -lt 5) { throw "Only $modelCount large complex static models matched the automatic GPU routing threshold; five are required." }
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
