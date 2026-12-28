[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$ValidationSnapshot,
    [string]$SnapshotSHA256,
    [string]$CheckpointPath,
    [string]$OutputDirectory,
    [string]$StartupCacheDirectory,
    [ValidateRange(1,2000)][int]$MaxModels=595,
    [ValidateRange(1,180)][int]$MaxMinutes=30,
    [ValidateRange(10,300)][int]$ItemTimeoutSeconds=60,
    [ValidateRange(512,4096)][int]$MaxWorkingSetMB=1536,
    [ValidateRange(1,200)][int]$BatchSize=100,
    [switch]$RetryFailures,
    [switch]$Worker,
    [string]$InvocationId
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
$workspace=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
$codeDirectory=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$clock=[Diagnostics.Stopwatch]::StartNew()
function Local([string]$path){
    if(!$path -or $path.StartsWith('\\') -or $path.Contains([string][char]0)){throw 'Explicit local workspace paths are required.'}
    if(![IO.Path]::IsPathRooted($path)){$path=Join-Path $workspace $path}
    $full=[IO.Path]::GetFullPath($path)
    if(!$full.StartsWith($workspace.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $full.IndexOf(':',2) -ge 0){throw "Path escapes workspace: $path"}
    $walk=$full
    while($walk -and $walk -ne $workspace){
        if((Test-Path -LiteralPath $walk) -and ((Get-Item -LiteralPath $walk -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point prohibited: $walk"}
        $walk=[IO.Path]::GetDirectoryName($walk)
    }
    return $full
}
function Writable([string]$path){
    $full=Local $path
    foreach($name in @('UNPACKED','TEXTURE_EXPORT','TEXTURE_WRAPPED_ALL','TEXTURE_WRAPPED_ENEMY','TEXTURE_LIBRARY_V2','FONT_MASK_LIBRARY','VIEWER_USER_DATA')){
        $root=Join-Path $workspace $name
        if($full -ieq $root -or $full.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Protected input/output directory: $full"}
    }
    if($full.Substring($workspace.Length+1).StartsWith('SYMBOL_LIBRARY',[StringComparison]::OrdinalIgnoreCase)){throw 'Symbol packages are protected inputs.'}
    return $full
}
function Hash([string]$path){return (Get-FileHash -LiteralPath (Local $path) -Algorithm SHA256).Hash.ToLowerInvariant()}
function TextHash([string]$text){
    $sha=[Security.Cryptography.SHA256]::Create()
    try{return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
}
function Json([string]$path,$value){
    $temporary=$path+'.next'
    [IO.File]::WriteAllText($temporary,($value|ConvertTo-Json -Depth 14),[Text.UTF8Encoding]::new($false))
    if(Test-Path -LiteralPath $path){
        $backup=$path+'.bak';[IO.File]::Replace($temporary,$path,$backup)
        if(Test-Path -LiteralPath $backup){Remove-Item -LiteralPath $backup -Force}
    }else{[IO.File]::Move($temporary,$path)}
}
function ReadJson([string]$path){return (Get-Content -LiteralPath $path -Raw|ConvertFrom-Json)}
function Message($exception){while($exception.InnerException){$exception=$exception.InnerException};return $exception.Message}
function Category([string]$message,[string]$stage){
    if($message -match 'Cache is not private|not startup-bound'){return 'infrastructure'}
    if($message -match 'helper changed|policy changed|profile changed'){return 'profile-changed'}
    if($message -match 'cancel|timeout|time bound|budget|memory bound'){return 'budget-exceeded'}
    if($message -match 'hash changed|package changed|inventory changed|source changed|identity changed|source-bound.*changed|not.*exact.*member'){return 'source-integrity'}
    if($message -match 'Empty geometry|no standalone.*surface'){return 'empty-geometry'}
    if($message -match 'Self-intersecting'){return 'self-intersecting-geometry'}
    if($message -match 'non-neutral|singular|invert'){return 'skin-bind'}
    if($message -match 'Nonfinite|Invalid finite|finite coordinate'){return 'nonfinite-data'}
    if($message -match 'DAE exceeds|COLLADA.*limit|animation sample limit|Converter byte limit|Converter file count limit'){return 'conversion-or-parser-limit'}
    return $stage+'-failure'
}
$snapshotState=$null
if($ValidationSnapshot){
    $ValidationSnapshot=Local $ValidationSnapshot
    if($SnapshotSHA256 -notmatch '^[0-9a-fA-F]{64}$' -or (Hash $ValidationSnapshot) -ine $SnapshotSHA256){throw 'An exact validation snapshot manifest SHA256 is required.'}
    $manifest=ReadJson $ValidationSnapshot
    $snapshotRoot=[IO.Path]::GetDirectoryName($ValidationSnapshot)
    $declaredCode=(Local (Join-Path $snapshotRoot $manifest.CodeRelative)).TrimEnd('\')
    if($manifest.Kind -cne 'dqix-validation-code-snapshot' -or $declaredCode -ine $codeDirectory){throw 'Run the copied sweep inside the requested validation snapshot.'}
    $initializer=Local (Join-Path $codeDirectory 'Initialize-DqixValidationSnapshot.ps1')
    $initializerEntry=@($manifest.Files|Where-Object Path -IEQ 'code\Initialize-DqixValidationSnapshot.ps1')
    if($initializerEntry.Count -ne 1 -or (Hash $initializer) -ine $initializerEntry[0].SHA256){throw 'Snapshot initializer is not pinned by its manifest.'}
    $tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($initializer,[ref]$tokens,[ref]$errors)
    if($errors.Count){throw 'Snapshot initializer syntax error.'}
    foreach($name in @('SnapshotLocal','Read-DqixValidationSnapshot')){
        $definition=$ast.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name},$true)
        if(!$definition){throw 'Snapshot verification function missing.'}
        . ([scriptblock]::Create($definition.Extent.Text))
    }
    $snapshotState=Read-DqixValidationSnapshot $ValidationSnapshot $SnapshotSHA256 $workspace ([Threading.CancellationToken]::None)
    if($CheckpointPath -and (Local $CheckpointPath) -ine $snapshotState.Checkpoint){throw 'An isolated sweep must use its copied checkpoint.'}
    $CheckpointPath=$snapshotState.Checkpoint
}
if(!$CheckpointPath){$CheckpointPath='TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
$CheckpointPath=Local $CheckpointPath
if(!$OutputDirectory){$OutputDirectory=Join-Path $workspace ('TEXTURE_LIBRARY_V2.work\monster-animation-sweep\run_'+[guid]::NewGuid().ToString('N'))}
$OutputDirectory=Writable $OutputDirectory
if(!$StartupCacheDirectory){$StartupCacheDirectory=Join-Path $OutputDirectory 'startup-cache'}
$StartupCacheDirectory=Writable $StartupCacheDirectory
if(!$InvocationId){$InvocationId=[guid]::NewGuid().ToString('N')}
if($InvocationId -notmatch '^[0-9a-f]{32}$'){throw 'Invalid sweep invocation identity.'}
$marker=Join-Path $OutputDirectory 'sweep-owner.json'
if(Test-Path -LiteralPath $OutputDirectory){
    if(!(Test-Path -LiteralPath $marker)){throw 'Existing output is not a resumable monster sweep directory.'}
    if((ReadJson $marker).Kind -cne 'dqix-monster-animation-sweep'){throw 'Output directory belongs to another operation.'}
}else{
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    Json $marker ([pscustomobject]@{Kind='dqix-monster-animation-sweep';SchemaVersion=1;NativeWriteback=$false;CreatedUtc=[DateTime]::UtcNow.ToString('o')})
}
foreach($name in @('items','frames','logs')){[void][IO.Directory]::CreateDirectory((Join-Path $OutputDirectory $name))}
$sourceNames=@('DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixViewerStartup.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixAllFilesBrowser.cs','DqixExportRules.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs',
    'DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixModelRaster.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','Initialize-DqixViewerStartup.ps1','DqixGraphicsAdmission.ps1',
    'dqix-language-evidence.json','dqix-sprite-layout-evidence.json','Test-DqixMonsterSweepChecks.cs','apicula-latest-windows\apicula.exe')
$sourceNames += @('DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
if($snapshotState){$sourceNames=@($snapshotState.Files|Where-Object {$_.Path.StartsWith('code\',[StringComparison]::OrdinalIgnoreCase)}|ForEach-Object {$_.Path.Substring(5)})}
$sourceHashes=@{}
foreach($name in $sourceNames){$sourceHashes[$name]=Hash ($(if (Test-Path -LiteralPath (Join-Path $codeDirectory $name) -PathType Leaf) { Join-Path $codeDirectory $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($codeDirectory) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($codeDirectory) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $codeDirectory ('src\DqixDesktop\' + $name) } ) }))}
$sourceHashes['Invoke-DqixMonsterAnimationSweep.ps1']=Hash $PSCommandPath
$checkpointHash=Hash $CheckpointPath
$inventoryHash=Hash (Join-Path $workspace 'TEXTURE_EXPORT\files.csv')
$profileKey=TextHash (($sourceHashes.Keys|Sort-Object|ForEach-Object {$_+':'+$sourceHashes[$_]}) -join "`n")
$profileKey=TextHash ($profileKey+"`n"+$checkpointHash+"`n"+$inventoryHash+"`nsweep-v1;fractions=0,.25,.5,.75,1;mid-render;256x192;nearest;ssaa1;bounds-review>8;fg-review<100")
if($snapshotState){$profileKey=TextHash ($profileKey+"`nsnapshot:"+$SnapshotSHA256.ToLowerInvariant())}
$bindingPath=Join-Path $OutputDirectory 'binding.json'
if(Test-Path -LiteralPath $bindingPath){
    if((ReadJson $bindingPath).ProfileKey -cne $profileKey){throw 'Sweep profile changed. Preserve these receipts and choose a new output directory.'}
}else{
    Json $bindingPath ([pscustomobject]@{SchemaVersion=1;ProfileKey=$profileKey;SourceHashes=$sourceHashes;CodeDirectory=$codeDirectory;DataWorkspace=$workspace;ValidationSnapshot=$ValidationSnapshot;SnapshotSHA256=$SnapshotSHA256;Checkpoint=$CheckpointPath;CheckpointSHA256=$checkpointHash;
        InventorySHA256=$inventoryHash;Fractions=@(0,.25,.5,.75,1);Width=256;Height=192;Sampling='nearest';NativeWriteback=$false;OwnerWindowActions=$false;
        Qualification='Loader/rasterizer sample coverage, not exhaustive keyframe, visual correctness, game-action timing or hardware fidelity.'})
}
function CheckProfile{
    foreach($name in $sourceHashes.Keys){if((Hash ($(if (Test-Path -LiteralPath (Join-Path $codeDirectory $name) -PathType Leaf) { Join-Path $codeDirectory $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($codeDirectory) 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($codeDirectory) 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $codeDirectory ('src\DqixDesktop\' + $name) } ) }))) -cne $sourceHashes[$name]){throw "Sweep profile changed: $name"}}
    if($snapshotState){$null=Read-DqixValidationSnapshot $ValidationSnapshot $SnapshotSHA256 $workspace ([Threading.CancellationToken]::None)}
    if((Hash $CheckpointPath) -cne $checkpointHash -or (Hash (Join-Path $workspace 'TEXTURE_EXPORT\files.csv')) -cne $inventoryHash){throw 'Sweep input profile changed.'}
}
function SaveItem($row){
    $path=Join-Path $OutputDirectory ('items\'+$row.ContextId+'.json')
    Json $path $row
    [IO.File]::WriteAllText($path+'.sha256',(Hash $path))
}
function ValidItem($row,[string]$id){
    if($row.SchemaVersion -ne 1 -or !$row.Complete -or $row.ContextId -cne $id -or $row.ProfileKey -cne $profileKey){return $false}
    foreach($dep in $row.Dependencies){
        $actual=if(Test-Path -LiteralPath (Local $dep.Path) -PathType Leaf){Hash $dep.Path}else{'missing'}
        if($actual -cne $dep.SHA256){return $false}
    }
    foreach($artifact in $row.Artifacts){
        $path=Local (Join-Path $OutputDirectory $artifact.Path)
        if(!(Test-Path -LiteralPath $path -PathType Leaf) -or (Hash $path) -cne $artifact.SHA256){return $false}
    }
    if($RetryFailures -and $row.Status -eq 'failed' -and $row.InvocationId -cne $InvocationId){return $false}
    return $true
}
function PriorItem([string]$id){
    $path=Join-Path $OutputDirectory ('items\'+$id+'.json')
    if(!(Test-Path -LiteralPath $path) -or !(Test-Path -LiteralPath ($path+'.sha256'))){return $null}
    try{
        if((Hash $path) -cne ([IO.File]::ReadAllText($path+'.sha256')).Trim()){return $null}
        $row=ReadJson $path
        if(ValidItem $row $id){return $row}
    }catch{return $null}
    return $null
}
function Total($rows,[string]$field){$sum=0L;foreach($row in $rows){$sum+=[long]$row.$field};return $sum}
function Summarize([string]$state){
    $targetsPath=Join-Path $OutputDirectory 'targets.csv'
    if(!(Test-Path -LiteralPath $targetsPath)){return $null}
    $targets=@(Import-Csv -LiteralPath $targetsPath)
    $models=[Collections.Generic.List[object]]::new();$clips=[Collections.Generic.List[object]]::new();$failures=[Collections.Generic.List[object]]::new()
    foreach($target in $targets){
        $row=PriorItem $target.ContextId
        if(!$row){continue}
        $models.Add([pscustomobject]@{ContextId=$row.ContextId;Source=$row.Source;Status=$row.Status;FailureClass=$row.FailureClass;Error=$row.Error;SourceVerified=$row.SourceVerified;
            AttachedClips=$row.AttachedClips;ParsedClips=$row.ParsedClips;SampledClips=$row.SampledClips;RenderedClips=$row.RenderedClips;FailedClips=$row.FailedClips;ReviewClips=$row.ReviewClips;
            TexturedParts=$row.TexturedParts;Parts=$row.Parts;RestForeground=$row.RestForeground;ElapsedSeconds=$row.ElapsedSeconds})
        if($row.Status -eq 'failed'){$failures.Add([pscustomobject]@{Source=$row.Source;Clip='';Class=$row.FailureClass;Error=$row.Error})}
        foreach($clip in $row.Clips){
            $clips.Add([pscustomobject]@{ContextId=$row.ContextId;Source=$row.Source;Ordinal=$clip.Ordinal;Name=$clip.Name;Status=$clip.Status;Samples=$clip.Samples;
                Frames=$clip.Frames;Duration=$clip.Duration;Foreground=$clip.Foreground;MotionObserved=$clip.MotionObserved;ExtentRatio=$clip.ExtentRatio;DisplacementRatio=$clip.DisplacementRatio;
                FailureClass=$clip.FailureClass;Error=$clip.Error;Review=$clip.Review;FramePath=$clip.FramePath})
            if($clip.Status -eq 'failed'){$failures.Add([pscustomobject]@{Source=$row.Source;Clip=$clip.Name;Class=$clip.FailureClass;Error=$clip.Error})}
        }
    }
    $models|Export-Csv (Join-Path $OutputDirectory 'model-results.csv') -NoTypeInformation
    $clips|Export-Csv (Join-Path $OutputDirectory 'clip-results.csv') -NoTypeInformation
    $failures|Export-Csv (Join-Path $OutputDirectory 'failures.csv') -NoTypeInformation
    @($clips|Where-Object Status -EQ 'review')|Export-Csv (Join-Path $OutputDirectory 'review.csv') -NoTypeInformation
    $summary=[pscustomobject]@{SchemaVersion=1;State=$state;ProfileKey=$profileKey;Targets=$targets.Count;ModelsCompleted=$models.Count;ModelsRemaining=$targets.Count-$models.Count;
        ModelsPassed=@($models|Where-Object Status -EQ 'passed').Count;ModelsReview=@($models|Where-Object Status -EQ 'review').Count;ModelsFailed=@($models|Where-Object Status -EQ 'failed').Count;
        ClipsIndexed=(Total $targets 'AttachedClips');ClipsParsed=(Total $models 'ParsedClips');ClipsSampled=(Total $models 'SampledClips');
        ClipsRendered=(Total $models 'RenderedClips');ClipsFailed=@($clips|Where-Object Status -EQ 'failed').Count;ClipsReview=@($clips|Where-Object Status -EQ 'review').Count;
        PoseSamples=(Total $clips 'Samples');ElapsedSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,2);NativeWriteback=$false;
        Qualification='Five source-time samples per parsed clip and a fixed-camera mid-clip render. Review flags are not automatically animation defects; unparsed clips remain untested.'}
    Json (Join-Path $OutputDirectory 'completion.json') $summary
    return $summary
}

if($Worker){
    if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Sweep workers require STA.'}
    $startup=$null
    try{
        Json (Join-Path $OutputDirectory 'progress.json') ([pscustomobject]@{State='initializing';PID=$PID;InvocationId=$InvocationId;Utc=[DateTime]::UtcNow.ToString('o')})
        if($snapshotState){
            $startup=& (Join-Path $codeDirectory 'Initialize-DqixValidationSnapshot.ps1') -SnapshotManifest $ValidationSnapshot -SnapshotSHA256 $SnapshotSHA256 -Workspace $workspace -CacheDirectory $StartupCacheDirectory
        }else{
            $startup=& (Join-Path $codeDirectory 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $CheckpointPath -CacheDirectory $StartupCacheDirectory -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
        }
        $wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
        Add-Type -Path (Join-Path $codeDirectory 'src\DqixDesktop\Tests\Test-DqixMonsterSweepChecks.cs') -ReferencedAssemblies @('System.Core','System.Runtime.Serialization',(Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'))
        CheckProfile
        $library=$startup.Library;$options=$library.ModelOptions;$options.CacheDirectory=Join-Path $OutputDirectory 'model-cache'
        [DqixViewerStartup]::PrivateDirectory($options.CacheDirectory)
        # The browser and export/import implementations are not exercised by this headless sweep.
        if(!$snapshotState){foreach($key in @('DqixModelPreview.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){$null=$options.HelperHashes.Remove($key)}}
        foreach($key in @('DqixGraphics.cs','DqixNarc.cs','DqixTextureCatalog.cs','DqixViewerStartup.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')){$options.HelperHashes[$key]=$sourceHashes[$key]}
        $resources=[DqixModelResources]::new($library,$options)
        $index=$resources.BuildIndex([Threading.CancellationToken]::None,[Action[string]]{param($message) Write-Host $message})
        $targets=@($index.Contexts|Where-Object {$_.Source -like 'data\pack_lv5\enemy.gp2 > *'}|Sort-Object Source,Id)
        if(!$targets.Count){throw 'No monster contexts in the selected checkpoint.'}
        $targetRows=@($targets|Select-Object @{n='ContextId';e={$_.Id}},Source,@{n='AttachedClips';e={$_.Animations.Count}})
        $targetFile=Join-Path $OutputDirectory 'targets.csv'
        $targetText=($targetRows|ConvertTo-Csv -NoTypeInformation) -join "`n"
        if(Test-Path -LiteralPath $targetFile){
            if((TextHash ((Import-Csv $targetFile|ConvertTo-Csv -NoTypeInformation) -join "`n")) -cne (TextHash $targetText)){throw 'Sweep target profile changed.'}
        }else{$targetRows|Export-Csv $targetFile -NoTypeInformation}
        $attempted=0;$resumed=0
        foreach($context in $targets){
            $prior=PriorItem $context.Id
            if($prior){$resumed++;continue}
            if($attempted -ge $MaxModels -or $attempted -ge $BatchSize -or $clock.Elapsed.TotalMinutes -ge $MaxMinutes -or (Test-Path -LiteralPath (Join-Path $OutputDirectory 'cancel.request'))){break}
            $attempted++
            $dependencyPaths=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            foreach($path in @($context.SourcePath,$context.NativePath)){$null=$dependencyPaths.Add($path)}
            foreach($member in $context.Animations){$null=$dependencyPaths.Add($member.Path)}
            foreach($id in $context.AssetIds){$null=$dependencyPaths.Add($library.ById[$id].Path)}
            $dependencies=@(foreach($path in ($dependencyPaths|Sort-Object)){[pscustomobject]@{Path=(Local $path);SHA256=$(if(Test-Path -LiteralPath $path -PathType Leaf){Hash $path}else{'missing'})}})
            $row=[pscustomobject]@{SchemaVersion=1;ProfileKey=$profileKey;InvocationId=$InvocationId;ContextId=$context.Id;Source=$context.Source;
                StartedUtc=[DateTime]::UtcNow.ToString('o');Complete=$false;Status='working';FailureClass='';Error='';Stage='load';SourceVerified=$false;
                AttachedClips=$context.Animations.Count;ParsedClips=0;SampledClips=0;RenderedClips=0;FailedClips=0;ReviewClips=0;
                Parts=0;TexturedParts=0;RestForeground=0;ElapsedSeconds=0;Dependencies=$dependencies;Artifacts=@();Clips=@();CacheKey=''}
            Json (Join-Path $OutputDirectory 'inflight.json') $row
            Json (Join-Path $OutputDirectory 'progress.json') ([pscustomobject]@{State='working';PID=$PID;InvocationId=$InvocationId;ContextId=$context.Id;Source=$context.Source;StartedUtc=$row.StartedUtc;Attempted=$attempted;Resumed=$resumed;Total=$targets.Count})
            Write-Host ("[$attempted batch; $resumed resumed] "+$context.Source)
            $itemClock=[Diagnostics.Stopwatch]::StartNew();$cancel=[Threading.CancellationTokenSource]::new($ItemTimeoutSeconds*1000)
            $result=$null;$checks=$null;$textures=$null;$frame=$null;$positions=$null;$indices=$null;$mesh=$null
            $clipRows=[Collections.Generic.List[object]]::new();$artifacts=[Collections.Generic.List[object]]::new()
            try{
                $result=$resources.Load($context,$false,$cancel.Token,$null)
                $mesh=$result.Mesh;$row.SourceVerified=$true;$row.CacheKey=$result.CacheKey;$row.ParsedClips=$mesh.Clips.Count
                $row.Parts=$mesh.Parts.Count;$row.TexturedParts=$result.TexturedMaterials
                if(![DqixModelSkin]::Supported($mesh)){throw 'Skeletal pose is unavailable for this scene.'}
                if($mesh.Clips.Count -ne $context.Animations.Count){throw 'Attached and parsed animation clip counts differ.'}
                $positions=[Collections.Generic.List[Collections.Generic.IList[Windows.Media.Media3D.Point3D]]]::new()
                $indices=[Collections.Generic.List[Collections.Generic.IList[int]]]::new()
                foreach($part in $mesh.Parts){$positions.Add($part.Positions);$indices.Add($part.Indices)}
                $checks=[DqixMonsterSweepChecks]::new($positions.ToArray(),$indices.ToArray())
                $bounds=$mesh.Bounds;$camera=[DqixModelCamera]::new()
                $camera.Center=[Windows.Media.Media3D.Point3D]::new($bounds.X+$bounds.SizeX/2,$bounds.Y+$bounds.SizeY/2,$bounds.Z+$bounds.SizeZ/2)
                $camera.Radius=[Math]::Sqrt($bounds.SizeX*$bounds.SizeX+$bounds.SizeY*$bounds.SizeY+$bounds.SizeZ*$bounds.SizeZ)/2;$camera.Reset(256.0/192)
                $textures=[Collections.Generic.Dictionary[string,DqixModelTexture]]::new([StringComparer]::OrdinalIgnoreCase)
                foreach($part in $mesh.Parts){if($part.TexturePath -and !$textures.ContainsKey($part.TexturePath)){$textures.Add($part.TexturePath,[DqixModelTexture]::FromFile($part.TexturePath))}}
                $lookup=[Func[DqixModelPart,DqixModelTexture]]{param($part) if($part.TexturePath){return $textures[$part.TexturePath]};return $null}
                $raster=[DqixModelRasterOptions]::new();$raster.TwoSided=$false;$raster.HonorDoubleSided=$true
                $frameFolder=Join-Path $OutputDirectory ('frames\'+$context.Id);[void][IO.Directory]::CreateDirectory($frameFolder)
                function Frame([string]$name){
                    $target=[DqixModelFrame]::new(256,192,28,32,42)
                    $triangles=[DqixModelRasterizer]::Render($target,$camera,$mesh.Parts,$lookup,$raster,$cancel.Token)
                    $path=Join-Path $frameFolder ($name+'.png');$bitmap=$target.ToBitmap()
                    try{$bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
                    $relative=$path.Substring($OutputDirectory.Length+1)
                    $artifacts.Add([pscustomobject]@{Path=$relative;SHA256=(Hash $path)})
                    return [pscustomobject]@{Foreground=[DqixMonsterSweepChecks]::Foreground($target.Pixels);PixelSHA256=[DqixMonsterSweepChecks]::PixelHash($target.Pixels);Path=$relative;Triangles=$triangles}
                }
                $row.Stage='rest-render';$rest=Frame 'rest';$row.RestForeground=$rest.Foreground
                for($ordinal=0;$ordinal -lt $mesh.Clips.Count;$ordinal++){
                    $cancel.Token.ThrowIfCancellationRequested()
                    if((Get-Process -Id $PID).WorkingSet64 -gt $MaxWorkingSetMB*1MB){throw 'Sweep memory bound exceeded.'}
                    if(Test-Path -LiteralPath (Join-Path $OutputDirectory 'cancel.request')){throw 'Sweep cancellation requested.'}
                    $clip=$mesh.Clips[$ordinal]
                    $clipRow=[pscustomobject]@{Ordinal=$ordinal;Name=$clip.Name;Frames=[DqixModelSkin]::Frames($clip);Duration=$clip.Duration;Status='working';Samples=0;
                        Foreground=0;MotionObserved=$false;ExtentRatio=0.0;DisplacementRatio=0.0;FailureClass='';Error='';Review='';FramePath='';PixelSHA256='';ChangedFromRest=$false}
                    try{
                        $row.Stage='pose'
                        foreach($fraction in @(0,.25,.5,.75,1)){
                            $cancel.Token.ThrowIfCancellationRequested()
                            [DqixModelSkin]::Pose($mesh,$ordinal,$clip.Duration*$fraction,$true)
                            if($fraction -eq 0){$checks.BeginClip()}
                            $measurement=$checks.Measure($cancel.Token);$clipRow.Samples++
                            if($measurement.ClipDisplacement -gt 1e-7){$clipRow.MotionObserved=$true}
                            $clipRow.ExtentRatio=[Math]::Max($clipRow.ExtentRatio,$measurement.ExtentRatio)
                            $clipRow.DisplacementRatio=[Math]::Max($clipRow.DisplacementRatio,$measurement.DisplacementRatio)
                        }
                        $row.SampledClips++
                        [DqixModelSkin]::Pose($mesh,$ordinal,$clip.Duration/2,$true)
                        $row.Stage='render';$render=Frame ('clip-'+$ordinal.ToString('D3')+'-mid')
                        $clipRow.Foreground=$render.Foreground;$clipRow.FramePath=$render.Path;$clipRow.PixelSHA256=$render.PixelSHA256
                        $clipRow.ChangedFromRest=$render.PixelSHA256 -cne $rest.PixelSHA256;$row.RenderedClips++
                        $review=[Collections.Generic.List[string]]::new()
                        if($render.Foreground -lt 100){$review.Add('mid-clip foreground <100; may be a legitimate hidden/off-camera pose')}
                        if($clipRow.ExtentRatio -gt 8 -or $clipRow.DisplacementRatio -gt 8){$review.Add('sampled extent/displacement >8x rest extent; inspect visually')}
                        $clipRow.Review=$review -join '; ';$clipRow.Status=if($review.Count){'review'}else{'passed'}
                        if($review.Count){$row.ReviewClips++}
                    }catch{
                        $clipRow.Status='failed';$clipRow.Error=Message $_.Exception;$clipRow.FailureClass=Category $clipRow.Error $row.Stage;$row.FailedClips++
                        if($clipRow.FailureClass -eq 'profile-changed'){throw}
                    }
                    $clipRows.Add($clipRow)
                    if($cancel.IsCancellationRequested){throw 'Model time budget exceeded before all clips were sampled.'}
                }
                $row.Status=if($row.FailedClips){'failed'}elseif($row.ReviewClips -or $row.RestForeground -lt 100 -or $row.TexturedParts+$result.FlatColorMaterials -lt $row.Parts){'review'}else{'passed'}
                if($row.FailedClips){$row.FailureClass='clip-failures';$row.Error='One or more clips failed; see per-clip records.'}
            }catch{
                $row.Status='failed';$row.Error=Message $_.Exception;$row.FailureClass=Category $row.Error $row.Stage
                if($row.FailureClass -in @('profile-changed','infrastructure')){throw}
            }finally{
                $row.SourceVerified=![String]::IsNullOrEmpty($context.VerifiedSourceRelationship)
                foreach($dep in $dependencies){
                    $actual=if(Test-Path -LiteralPath $dep.Path -PathType Leaf){Hash $dep.Path}else{'missing'}
                    if($actual -cne $dep.SHA256){$row.Status='failed';$row.FailureClass='source-integrity';$row.Error='Source/texture dependency changed during validation: '+$dep.Path}
                }
                $row.Clips=$clipRows.ToArray();$row.Artifacts=$artifacts.ToArray();$row.Complete=$true;$row.ElapsedSeconds=[Math]::Round($itemClock.Elapsed.TotalSeconds,3)
                SaveItem $row
                $cancel.Dispose();$result=$null;$checks=$null;$textures=$null;$frame=$null;$positions=$null;$indices=$null;$mesh=$null;$lookup=$null
                [GC]::Collect()
            }
            Write-Host ("  "+$row.Status+": "+$row.SampledClips+"/"+$row.AttachedClips+" clips sampled; "+$row.Error)
            Json (Join-Path $OutputDirectory 'progress.json') ([pscustomobject]@{State='between-items';PID=$PID;InvocationId=$InvocationId;LastContextId=$row.ContextId;Status=$row.Status;Attempted=$attempted;Resumed=$resumed;Total=$targets.Count})
        }
        CheckProfile
        Json (Join-Path $OutputDirectory 'worker-result.json') ([pscustomobject]@{PID=$PID;InvocationId=$InvocationId;Attempted=$attempted;Resumed=$resumed;Targets=$targets.Count;Complete=$true})
    }catch{
        Json (Join-Path $OutputDirectory 'worker-fatal.json') ([pscustomobject]@{PID=$PID;InvocationId=$InvocationId;Error=(Message $_.Exception);Utc=[DateTime]::UtcNow.ToString('o')})
        throw
    }finally{if($startup){$startup.Library.Catalog.Dispose()}}
    exit 0
}

# Parent watchdog owns only its own worker and converter children. No owner viewer is opened or stopped.
$totalAttempted=0;$batch=0;$state='bounded-incomplete';$fatal=''
while($totalAttempted -lt $MaxModels -and $clock.Elapsed.TotalMinutes -lt $MaxMinutes){
    if(Test-Path -LiteralPath (Join-Path $OutputDirectory 'cancel.request')){$state='cancelled';break}
    CheckProfile;$batch++
    $remaining=$MaxModels-$totalAttempted
    $stdout=Join-Path $OutputDirectory ('logs\batch-'+$InvocationId+'-'+$batch+'.out.log')
    $stderr=Join-Path $OutputDirectory ('logs\batch-'+$InvocationId+'-'+$batch+'.err.log')
    $arguments='-NoProfile -STA -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -Worker -CheckpointPath "'+$CheckpointPath+'" -OutputDirectory "'+$OutputDirectory+'" -StartupCacheDirectory "'+$StartupCacheDirectory+'" -InvocationId '+$InvocationId+
        ' -MaxModels '+$remaining+' -MaxMinutes '+$MaxMinutes+' -BatchSize '+$BatchSize+' -ItemTimeoutSeconds '+$ItemTimeoutSeconds+' -MaxWorkingSetMB '+$MaxWorkingSetMB
    $arguments+=' -Workspace "'+$workspace+'"'
    if($snapshotState){$arguments+=' -ValidationSnapshot "'+$ValidationSnapshot+'" -SnapshotSHA256 '+$SnapshotSHA256}
    if($RetryFailures){$arguments+=' -RetryFailures'}
    Write-Host "Starting bounded worker batch $batch. Reports: $OutputDirectory"
    $process=Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $arguments -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WindowStyle Hidden
    $null=$process.Handle # Keep a process handle so Windows PowerShell retains its actual exit code.
    $reason='';$workerClock=[Diagnostics.Stopwatch]::StartNew();$lastProgress=$null;$watchdogRecorded=$false
    while(!$process.WaitForExit(250)){
        $process.Refresh()
        if($clock.Elapsed.TotalMinutes -ge $MaxMinutes){$reason='Overall sweep time budget exceeded.'}
        elseif($process.WorkingSet64 -gt $MaxWorkingSetMB*1MB){$reason='Worker memory bound exceeded.'}
        elseif(Test-Path -LiteralPath (Join-Path $OutputDirectory 'cancel.request')){$reason='Sweep cancellation requested.'}
        else{
            try{
                $nextProgress=ReadJson (Join-Path $OutputDirectory 'progress.json')
                if($nextProgress.PID -eq $process.Id){$lastProgress=$nextProgress}
            }catch{}
            $progress=$lastProgress
            if($progress -and $progress.PID -eq $process.Id -and $progress.State -eq 'working'){
                if(([DateTime]::UtcNow-[DateTime]::Parse($progress.StartedUtc).ToUniversalTime()).TotalSeconds -gt $ItemTimeoutSeconds+20){$reason='Model hard time budget exceeded.'}
            }elseif($workerClock.Elapsed.TotalSeconds -gt 360 -and (!$progress -or $progress.PID -ne $process.Id -or $progress.State -eq 'initializing')){$reason='Worker initialization/index time budget exceeded.'}
        }
        if($reason){
            # Capture converter PIDs belonging to this still-running worker, never unrelated apicula/viewer processes.
            $children=@(Get-CimInstance Win32_Process -Filter ("ParentProcessId="+$process.Id)|Where-Object Name -EQ 'apicula.exe')
            foreach($child in $children){Stop-Process -Id $child.ProcessId -Force -ErrorAction SilentlyContinue}
            if(!$process.HasExited){$process.Kill();$process.WaitForExit()}
            break
        }
    }
    $process.WaitForExit()
    if($reason){
        try{
            $progress=ReadJson (Join-Path $OutputDirectory 'progress.json')
            if($progress.PID -eq $process.Id -and $progress.State -eq 'working'){
                $row=ReadJson (Join-Path $OutputDirectory 'inflight.json')
                $watchdogRecorded=$true
                if($row.InvocationId -eq $InvocationId -and !(PriorItem $row.ContextId)){
                    $row.Status='failed';$row.FailureClass='budget-exceeded';$row.Error=$reason;$row.Complete=$true
                    $row.ElapsedSeconds=([DateTime]::UtcNow-[DateTime]::Parse($row.StartedUtc).ToUniversalTime()).TotalSeconds
                    SaveItem $row
                }
            }
        }catch{Write-Warning ('Could not preserve watchdog item: '+(Message $_.Exception))}
        if($reason -match 'Overall|cancellation'){$state=if($reason -match 'cancellation'){'cancelled'}else{'bounded-incomplete'}}
    }
    $attempts=@(Get-ChildItem (Join-Path $OutputDirectory 'items') -Filter '*.json'|ForEach-Object {ReadJson $_.FullName}|Where-Object InvocationId -EQ $InvocationId)
    $totalAttempted=$attempts.Count
    $summary=Summarize 'running'
    if($summary){Write-Host ("Completed "+$summary.ModelsCompleted+"/"+$summary.Targets+"; failed "+$summary.ModelsFailed+"; review "+$summary.ModelsReview)}
    if($reason -match 'Overall|cancellation'){break}
    if($reason -and !$watchdogRecorded){$fatal=$reason;$state='worker-failed';break}
    $exitCode=$process.ExitCode
    if($null -eq $exitCode -and !$reason){
        $finished=$null;try{$finished=ReadJson (Join-Path $OutputDirectory 'worker-result.json')}catch{}
        if($finished -and $finished.PID -eq $process.Id -and $finished.InvocationId -eq $InvocationId -and $finished.Complete){$exitCode=0}
    }
    if($exitCode -ne 0 -and !$reason){
        $fatal=if(Test-Path -LiteralPath $stderr){[IO.File]::ReadAllText($stderr)}else{'Worker exited unexpectedly.'}
        if(!$fatal){$fatal='Worker exited without a completed result.'}
        $state='worker-failed';break
    }
    if(!$summary){$fatal=$reason;$state='worker-failed';break}
    if($summary.ModelsRemaining -eq 0){$state='complete';break}
    if(!$reason){
        $workerResult=ReadJson (Join-Path $OutputDirectory 'worker-result.json')
        if($workerResult.PID -eq $process.Id -and $workerResult.Attempted -eq 0){$state='bounded-incomplete';break}
    }
}
$summary=Summarize $state
if($fatal){Json (Join-Path $OutputDirectory 'fatal.json') ([pscustomobject]@{Error=$fatal;InvocationId=$InvocationId});Write-Warning $fatal}
if($summary){$summary|ConvertTo-Json -Depth 5}
Write-Host "Sweep reports: $OutputDirectory"
if($fatal){exit 1}
