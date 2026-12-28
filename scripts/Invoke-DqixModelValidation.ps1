[CmdletBinding()]
param(
    [string]$Workspace,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$ContextCsv,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [ValidateRange(1,20000)][int]$MaxItems=64,
    [ValidateRange(1,360)][int]$MaxMinutes=20,
    [ValidateRange(10,600)][int]$ItemTimeoutSeconds=120,
    [ValidateRange(256,4096)][int]$MaxWorkingSetMB=1536
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh powershell.exe -STA process.'}
# A `$Workspace=$PSScriptRoot` param default binds empty under -File with
# [CmdletBinding()], so resolve the default here where $PSScriptRoot is populated.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
$Workspace=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
function LocalPath([string]$Path){
    if(!$Path -or $Path.StartsWith('\\') -or $Path.IndexOf([char]0) -ge 0){throw 'Explicit local paths are required.'}
    if(![IO.Path]::IsPathRooted($Path)){$Path=Join-Path $Workspace $Path}
    $full=[IO.Path]::GetFullPath($Path)
    if(!$full.StartsWith($Workspace+'\',[StringComparison]::OrdinalIgnoreCase) -or $full.IndexOf(':',2) -ge 0){throw "Path escapes workspace: $Path"}
    $current=$full
    while($current){
        if((Test-Path -LiteralPath $current) -and ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point is prohibited: $current"}
        if($current -eq $Workspace){break}
        $current=[IO.Path]::GetDirectoryName($current)
    }
    return $full
}
$checkpoint=LocalPath $CheckpointPath
$contextsFile=LocalPath $ContextCsv
$output=LocalPath $OutputDirectory
foreach($protected in @('UNPACKED','TEXTURE_EXPORT','TEXTURE_LIBRARY_V2','FONT_MASK_LIBRARY','VIEWER_USER_DATA')){
    $root=Join-Path $Workspace $protected
    if($output -eq $root -or $output.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Validation output must not be in a protected input directory.'}
}
$clock=[Diagnostics.Stopwatch]::StartNew()
$token=[Threading.CancellationToken]::None
$startup=$null;$browser=$null
$helperNames=@('DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs','DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixAllFilesBrowser.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixNarc.cs','DqixLzDecompressor.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs')
$helperNames += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
function Hash([string]$Path){return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
function TextHash([string]$Text){
    $sha=[Security.Cryptography.SHA256]::Create()
    try{return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
}
function AtomicJson([string]$Path,$Value){
    $temporary=$Path+'.next';$backup=$Path+'.bak'
    [IO.File]::WriteAllText($temporary,($Value|ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
    if(Test-Path -LiteralPath $Path){[IO.File]::Replace($temporary,$Path,$backup)}else{[IO.File]::Move($temporary,$Path)}
    if(Test-Path -LiteralPath $backup){Remove-Item -LiteralPath $backup -Force}
}
function ErrorText($Record){
    $error=$Record.Exception
    while($error.InnerException){$error=$error.InnerException}
    return $error.Message
}
function CanResume($Prior,[string]$Key,[string]$ExpectedFrame){
    if(!$Prior.PSObject.Properties['SchemaVersion'] -or $Prior.SchemaVersion -ne 2){return $false}
    if($Prior.InputKey -cne $Key -or !$Prior.Complete){return $false}
    if(!$Prior.PSObject.Properties['Dependencies']){return $false}
    foreach($dependency in $Prior.Dependencies){
        $dependencyPath=LocalPath $dependency.Path
        [DqixViewerStartup]::NoLinks($dependencyPath)
        $actual=if(Test-Path -LiteralPath $dependencyPath -PathType Leaf){Hash $dependencyPath}else{'missing'}
        if($actual -cne $dependency.SHA256){return $false}
    }
    if($Prior.FramePath){
        if($Prior.FramePath -ine $ExpectedFrame -or !(Test-Path -LiteralPath $ExpectedFrame -PathType Leaf)){return $false}
        [DqixViewerStartup]::NoLinks($ExpectedFrame)
        if((Hash $ExpectedFrame) -cne $Prior.FrameSHA256){return $false}
    }elseif($Prior.ActualOffscreenRendered){return $false}
    return $true
}
function WaitWorkers([int]$Seconds){
    $wait=[Diagnostics.Stopwatch]::StartNew()
    while($browser.ActiveWorkers -gt 0){
        [Windows.Forms.Application]::DoEvents()
        if($wait.Elapsed.TotalSeconds -ge $Seconds){throw 'Cancelled model worker did not drain within the validation budget.'}
        Start-Sleep -Milliseconds 10
    }
    [Windows.Forms.Application]::DoEvents()
}
$records=[Collections.Generic.List[object]]::new()
$targets=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($row in (Import-Csv -LiteralPath $contextsFile)){
    if(!$row.PSObject.Properties['ContextId'] -or $row.ContextId -notmatch '^[0-9a-f]{64}$'){throw 'ContextCsv requires exact ContextId hashes.'}
    [void]$targets.Add($row.ContextId)
}
if($targets.Count -eq 0){throw 'At least one explicit source context is required.'}
$hashes=@{}
foreach($name in $helperNames+@('Initialize-DqixViewerStartup.ps1','Start-DqixTextureViewer.ps1','DqixGraphicsAdmission.ps1','dqix-language-evidence.json','dqix-sprite-layout-evidence.json','apicula-latest-windows\apicula.exe')){
    $relative=if($name.EndsWith('.ps1')){'scripts\'+$name}else{$name}
    $hashes[$name]=Hash (LocalPath $relative)
}
$checkpointHash=Hash $checkpoint
$contextHash=Hash $contextsFile
$scriptHash=Hash $PSCommandPath
$binding=TextHash (($hashes.Keys|Sort-Object|ForEach-Object {$_+':'+$hashes[$_]}) -join "`n")
$invocationKey=TextHash ($binding+"`n"+$checkpointHash+"`n"+$contextHash+"`n"+$scriptHash+"`n256x192-96dpi-foreground>100")
$attempted=0;$resumed=0;$bounded=$false
try{
    $startup=& (Join-Path $Workspace 'scripts\Initialize-DqixViewerStartup.ps1') -CheckpointPath $checkpoint -CacheDirectory (Join-Path $output 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
    Add-Type -TypeDefinition @'
public static class DqixModelFrameChecks
{
    public static int Foreground(byte[] pixels, int width, int height, int skipRows)
    {
        if (width <= 0 || height <= 0 || skipRows < 0 || skipRows >= height ||
            pixels == null || pixels.Length != checked(width * height * 4))
            throw new System.ArgumentException("Invalid Pbgra32 frame dimensions.");
        int count = 0;
        for (int i = skipRows * width * 4; i < pixels.Length; i += 4)
            if (pixels[i] != 42 || pixels[i + 1] != 32 || pixels[i + 2] != 28) count++;
        return count;
    }
}
'@
    [DqixViewerStartup]::PrivateDirectory($output)
    foreach($child in @('items','frames','model-cache')){[DqixViewerStartup]::PrivateDirectory((Join-Path $output $child))}
    $library=$startup.Library
    $options=$library.ModelOptions;$options.CacheDirectory=Join-Path $output 'model-cache'
    $resources=[DqixModelResources]::new($library,$options)
    $index=$resources.BuildIndex($token,$null)
    $selected=[DqixModelIndex]::new()
    $found=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($context in $index.Contexts){
        if($targets.Contains($context.Id)){$selected.Contexts.Add($context);[void]$found.Add($context.Id)}
    }
    foreach($id in $targets){if(!$found.Contains($id)){throw "Requested context absent from current source index: $id"}}
    $browser=[DqixModelBrowser]::new($library,$options)
    $null=$browser.Handle
    $browser.UseSelectedTextureOnly($false)
    $flags=[Reflection.BindingFlags]'Instance,NonPublic'
    $type=$browser.GetType()
    $type.GetField('index',$flags).SetValue($browser,$selected)
    $browser.Activate($null)
    $verifyNative=$resources.GetType().GetMethod('VerifyNative',$flags)
    AtomicJson (Join-Path $output 'binding.json') ([pscustomobject]@{InvocationKey=$invocationKey;HelperHashes=$hashes;CheckpointSHA256=$checkpointHash;ContextCsvSHA256=$contextHash;ScriptSHA256=$scriptHash;ContextCount=$targets.Count;Renderer=('Software rasterizer ('+$browser.RendererName+'); offscreen');NativeWriteback=$false;OwnerWindowActions=$false})
    foreach($context in $selected.Contexts){
        $path=Join-Path $output ('items\'+$context.Id+'.json')
        $actualSource=if($context.SourcePath -and (Test-Path -LiteralPath $context.SourcePath -PathType Leaf)){Hash $context.SourcePath}else{'missing'}
        $actualNative=if($context.NativePath -and (Test-Path -LiteralPath $context.NativePath -PathType Leaf)){Hash $context.NativePath}else{'missing'}
        $itemKey=TextHash ($invocationKey+"`n"+$context.Id+"`n"+$actualSource+"`n"+$actualNative)
        if(Test-Path -LiteralPath $path){
            $prior=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
            $valid=CanResume $prior $itemKey (Join-Path $output ('frames\'+$context.Id+'.png'))
            if($valid){$records.Add($prior);$resumed++;continue}
            Write-Warning "Stale/incomplete validation receipt will be rechecked: $($context.Id)"
        }
        if($attempted -ge $MaxItems -or $clock.Elapsed.TotalMinutes -ge $MaxMinutes -or [Diagnostics.Process]::GetCurrentProcess().WorkingSet64 -gt ($MaxWorkingSetMB*1MB)){
            $bounded=$true;break
        }
        if(Test-Path -LiteralPath (Join-Path $output 'cancel.request')){$bounded=$true;break}
        $attempted++
        $dependencies=@()
        foreach($assetId in $context.AssetIds){
            $asset=$library.ById[$assetId]
            [DqixViewerStartup]::NoLinks($asset.Path)
            $dependencies+=[pscustomobject]@{Path=$asset.Path;SHA256=if(Test-Path -LiteralPath $asset.Path -PathType Leaf){Hash $asset.Path}else{'missing'}}
        }
        $row=[ordered]@{SchemaVersion=2;ContextId=$context.Id;OriginalId=$context.OriginalId;Source=$context.Source;SourceSHA256=$actualSource;NativeSHA256=$actualNative;InputKey=$itemKey;Dependencies=$dependencies;SourceVerified=$false;GeometryReady=$false;GeometryStatus='not-verified';SceneConstructed=$false;ActualOffscreenRendered=$false;TextureCoverage='not-attempted';Materials=0;TexturedMaterials=0;Vertices=0;Triangles=0;ForegroundPixels=0;FramePath='';FrameSHA256='';Animations=$context.Animations.Count;WithheldAnimations=$context.WithheldAnimations;WithheldModels=$context.WithheldModels;Clips=0;AnimationCoverage=$(if($context.Animations.Count -gt 0){'same-container'}elseif($context.WithheldAnimations -gt 0){'withheld'}else{'none'});AnimationDisposition='';AnimatedFramePath='';AnimatedFrameSHA256='';AnimatedFrameDisposition='none';Disposition='not-attempted';Error='';Complete=$false}
        $itemClock=[Diagnostics.Stopwatch]::StartNew()
        try{
            $null=$verifyNative.Invoke($resources,[object[]]@($context,$token))
            $row.SourceVerified=$true
            $browser.SelectContext($context.Id)
            while($browser.IsBusy){
                [Windows.Forms.Application]::DoEvents()
                if($itemClock.Elapsed.TotalSeconds -ge $ItemTimeoutSeconds -or (Test-Path -LiteralPath (Join-Path $output 'cancel.request'))){
                    $browser.CancelPending()
                    WaitWorkers 30
                    throw 'Model attempt cancelled at the explicit item timeout/cancellation bound.'
                }
                Start-Sleep -Milliseconds 10
            }
            WaitWorkers 30
            if($browser.LastError){throw $browser.LastError}
            $result=$browser.CurrentResult
            if(!$result -or $result.ContextId -cne $context.Id -or $browser.CurrentContext.Id -cne $context.Id){throw 'No current source-bound result for selected context.'}
            $row.GeometryReady=$true;$row.GeometryStatus='verified';$row.Vertices=$result.Mesh.Vertices;$row.Triangles=$result.Mesh.Triangles
            $row.Materials=$result.Mesh.Parts.Count;$row.TexturedMaterials=$result.TexturedMaterials
            $row.TextureCoverage=if($row.TexturedMaterials -eq $row.Materials){'fully-source-bound'}elseif($row.TexturedMaterials -gt 0){'partly-source-bound'}else{'explicitly-untextured'}
            $materials=$browser.SceneMaterialCount;$triangles=$browser.SceneTriangleCount
            if($materials -ne $row.Materials -or $triangles -ne $row.Triangles -or $triangles -le 0){throw 'Renderer scene geometry does not match parsed model.'}
            $row.SceneConstructed=$true
            $browser.ResetCamera()
            $capture=$browser.CaptureFrame(($context.Id+'.png'),[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight)
            $frame=Join-Path $output ('frames\'+$context.Id+'.png')
            Copy-Item -LiteralPath $capture -Destination $frame -Force
            $image=[Drawing.Bitmap]::new($frame);$foreground=0
            try{for($y=80;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
                $p=$image.GetPixel($x,$y);if($p.R -ne 28 -or $p.G -ne 32 -or $p.B -ne 42){$foreground++}
            }}}finally{$image.Dispose()}
            $row.ForegroundPixels=$foreground
            if($foreground -le 100){throw 'Offscreen frame has no meaningful model foreground below the text overlay.'}
            $row.FramePath=$frame;$row.FrameSHA256=Hash $frame
            $row.ActualOffscreenRendered=$true;$row.Disposition='rendered-static-approximation'
            if($result.Mesh.Clips.Count -gt 0){
                $row.Clips=$result.Mesh.Clips.Count
                $row.AnimationDisposition=$result.AnimationDisposition
                $clip=$result.Mesh.Clips[0]
                $null=$browser.SelectClip($clip.Name)
                $animatedStart=$browser.CaptureFrameAt(($context.Id+'-animated-0.png'),[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight,0.0)
                $animatedStartFrame=Join-Path $output ('frames\'+$context.Id+'-animated-0.png')
                Copy-Item -LiteralPath $animatedStart -Destination $animatedStartFrame -Force
                $animatedMid=$browser.CaptureFrameAt(($context.Id+'-animated-1.png'),[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight,($clip.Duration/2.0))
                $animatedMidFrame=Join-Path $output ('frames\'+$context.Id+'-animated-1.png')
                Copy-Item -LiteralPath $animatedMid -Destination $animatedMidFrame -Force
                $row.AnimatedFramePath=$animatedMidFrame;$row.AnimatedFrameSHA256=Hash $animatedMidFrame
                $row.AnimatedFrameDisposition=if($clip.Duration -le 0 -or [DqixModelSkin]::Frames($clip) -le 1){'still-clip'}elseif($row.AnimatedFrameSHA256 -cne (Hash $animatedStartFrame)){'moved'}else{'rendered-no-visible-movement'}
                $browser.ClearClip()
            }else{
                $row.AnimationDisposition=$result.AnimationDisposition
            }
        }catch{
            $row.Error=ErrorText $_;$row.Disposition='unavailable'
            $browser.CancelPending();WaitWorkers 30
        }finally{
            $browser.CancelPending()
        }
        $row.Complete=$true
        $record=[pscustomobject]$row
        AtomicJson $path $record
        $records.Add($record)
        AtomicJson (Join-Path $output 'progress.json') ([pscustomobject]@{State='running';Completed=$records.Count;Total=$targets.Count;Attempted=$attempted;Resumed=$resumed;LastContext=$context.Id;LastDisposition=$row.Disposition;LastError=$row.Error;ElapsedSeconds=$clock.Elapsed.TotalSeconds;OwnerPID=$PID})
        [GC]::Collect()
    }
    foreach($name in $hashes.Keys){if((Hash (LocalPath $name)) -ne $hashes[$name]){throw "Helper/tool/policy changed during validation: $name"}}
    if((Hash $checkpoint) -ne $checkpointHash -or (Hash $contextsFile) -ne $contextHash){throw 'Selected checkpoint or validation targets changed during the run.'}
    $records|Select-Object ContextId,OriginalId,Source,SourceVerified,GeometryReady,GeometryStatus,SceneConstructed,ActualOffscreenRendered,TextureCoverage,Materials,TexturedMaterials,Triangles,ForegroundPixels,Disposition,Error,Animations,Clips,AnimationCoverage,AnimationDisposition,AnimatedFrameDisposition|
        Export-Csv -LiteralPath (Join-Path $output 'model-results.csv') -NoTypeInformation -Encoding UTF8
    $summary=[pscustomobject]@{
        Status=if($records.Count -eq $targets.Count){'complete'}else{'bounded-incomplete'}
        InvocationKey=$invocationKey;Requested=$targets.Count;Completed=$records.Count;Attempted=$attempted;Resumed=$resumed;Remaining=$targets.Count-$records.Count;Bounded=$bounded
        SourceVerified=@($records|Where-Object SourceVerified).Count;GeometryReady=@($records|Where-Object GeometryReady).Count;SceneConstructed=@($records|Where-Object SceneConstructed).Count
        GeometryNotVerified=@($records|Where-Object {$_.GeometryStatus -eq 'not-verified'}).Count
        ActualOffscreenRendered=@($records|Where-Object ActualOffscreenRendered).Count
        RenderedFullyTextured=@($records|Where-Object {$_.ActualOffscreenRendered -and $_.TextureCoverage -eq 'fully-source-bound'}).Count
        RenderedPartlyTextured=@($records|Where-Object {$_.ActualOffscreenRendered -and $_.TextureCoverage -eq 'partly-source-bound'}).Count
        RenderedUntextured=@($records|Where-Object {$_.ActualOffscreenRendered -and $_.TextureCoverage -eq 'explicitly-untextured'}).Count
        Unavailable=@($records|Where-Object Disposition -eq 'unavailable').Count
        Animations=@($records|Where-Object {$_.Animations -gt 0}).Count
        Clips=@($records|Where-Object {$_.Clips -gt 0}).Count
        AnimationCoverage=@($records|Where-Object {$_.AnimationCoverage -eq 'same-container'}).Count
        AnimationDisposition=@($records|Where-Object {$_.AnimationDisposition -like '*same-container-source-bound*'}).Count
        AnimatedFrameDisposition=@($records|Where-Object {$_.AnimatedFrameDisposition -eq 'moved'}).Count
        ElapsedSeconds=$clock.Elapsed.TotalSeconds;OwnerWindowActions=$false;DefaultActivation=$false;PointFilteringAcceptanceMet=($browser.RendererName -eq 'software')
        Qualification='Selected source contexts only; actual offscreen renderer frames, not hardware/screen or native-command fidelity. Unaffected models untested by this run. Animation evidence is same-container only: clips are captured at a single mid-clip time with smooth SRT interpolation by default (stepped mode optional) and approximate timing, not certified game-time assignment.'
    }
    AtomicJson (Join-Path $output 'completion.json') $summary
    $summary|ConvertTo-Json -Depth 5
}finally{
    if($browser){$browser.Dispose();WaitWorkers 30}
    if($startup){$startup.Library.Catalog.Dispose()}
}
