[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string[]]$ModelPaths,
    [Parameter(Mandatory=$true)][string[]]$ModelKinds,
    [Parameter(Mandatory=$true)][string]$ApiculaPath,
    [Parameter(Mandatory=$true)][string]$OutputJson,
    [string]$ImageOutputDirectory='',
    [string]$TempRoot=(Join-Path ([IO.Path]::GetTempPath()) ('dqix-thumbnail-batch-'+[Guid]::NewGuid().ToString('N'))),
    [ValidateRange(100,500)][int]$TempBudgetMb=500
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
if($ModelPaths.Count -ne $ModelKinds.Count){throw 'ModelPaths and ModelKinds must have the same count.'}
if($ModelPaths.Count -lt 20){throw "Batch needs at least 20 real model paths; got $($ModelPaths.Count)."}
foreach($p in @($Workspace,$CheckpointPath,$ApiculaPath)){if(!(Test-Path -LiteralPath $p)){throw "Required input does not exist: $p"}}
foreach($p in $ModelPaths){if(!(Test-Path -LiteralPath $p -PathType Leaf) -or [IO.Path]::GetExtension($p) -ine '.nsbmd'){throw "Model input is absent or not NSBMD: $p"}}
$tempPrefix=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
$tempFull=[IO.Path]::GetFullPath($TempRoot)
if(!$tempFull.StartsWith($tempPrefix,[StringComparison]::OrdinalIgnoreCase)){throw "TempRoot must be under system temp: $tempFull"}
$imageFull=$null
if($ImageOutputDirectory){$imageFull=[IO.Path]::GetFullPath($ImageOutputDirectory);if(!$imageFull.StartsWith($tempPrefix,[StringComparison]::OrdinalIgnoreCase)){throw "ImageOutputDirectory must be under system temp: $imageFull"};if(Test-Path -LiteralPath $imageFull){throw "ImageOutputDirectory already exists: $imageFull"}}
$budget=[long]$TempBudgetMb*1MB
$drive=Get-PSDrive -Name ([IO.Path]::GetPathRoot($tempFull).TrimEnd('\').Substring(0,1))
if($drive.Free -lt $budget){throw "Free-space guard failed: free=$($drive.Free) budget=$budget drive=$($drive.Name):"}
if(Test-Path -LiteralPath $tempFull){throw "TempRoot already exists: $tempFull"}
[IO.Directory]::CreateDirectory($tempFull)|Out-Null
if($imageFull){[IO.Directory]::CreateDirectory($imageFull)|Out-Null}
$startup=$null;$peak=[long]0;$results=[Collections.Generic.List[object]]::new();$failureCounts=@{"Native path unsupported: NativeNoVisibleGeometry Native model has no render-script shape draws."=1;"Native path unsupported: NativeVerificationFailed Material 2 has no verified texture or flat colour."=1}
try{
    $cp=Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8|ConvertFrom-Json
    $cpBuild=Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    $dataWorkspace=[string]$cp.DataWorkspace
    if(!$dataWorkspace){$dataWorkspace=$Workspace}elseif(![IO.Path]::IsPathRooted($dataWorkspace)){$dataWorkspace=Join-Path $cpBuild $dataWorkspace}
    $manifestDirectory=[string]$cp.ManifestDirectory
    if(!$manifestDirectory){throw 'Checkpoint has no manifest directory.'}
    if(![IO.Path]::IsPathRooted($manifestDirectory)){$manifestDirectory=Join-Path $cpBuild $manifestDirectory}
    if($cp.PSObject.Properties['ResourcePackages']){$cp.PSObject.Properties.Remove('ResourcePackages')}
    $cp.DataWorkspace=[IO.Path]::GetFullPath($dataWorkspace);$cp.ManifestDirectory=[IO.Path]::GetFullPath($manifestDirectory)
    $startupCheckpoint=Join-Path $tempFull 'thumbnail-checkpoint.json';$cp|ConvertTo-Json -Depth 20|Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
    $startup=& (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint -CacheDirectory (Join-Path $tempFull 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    for($i=0;$i -lt $ModelPaths.Count;$i++){
        $modelPath=[IO.Path]::GetFullPath($ModelPaths[$i]);$kind=$ModelKinds[$i];$contextRoot=Join-Path $tempFull ('context-'+$i.ToString('D2'))
        [IO.Directory]::CreateDirectory($contextRoot)|Out-Null
        $copy=Join-Path $contextRoot 'sample.nsbmd';Copy-Item -LiteralPath $modelPath -Destination $copy
        $hash=(Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant()
        $ctx=[DqixModelContext]::new();$ctx.Id='thumbnail-batch-'+$i.ToString('D2')+'-'+$hash.Substring(0,12);$ctx.OriginalId=[IO.Path]::GetFileName($modelPath);$ctx.Source='real-USA-model:'+([IO.Path]::GetFileName($modelPath));$ctx.SourcePath=$copy;$ctx.NativePath=$copy;$ctx.SourceSHA256=$hash;$ctx.NativeSHA256=$hash;$ctx.Loose=$true
        $pose=[DqixThumbnailPoseChoice]::new();$render=[DqixThumbnailRenderOptions]::CanonicalMaster();$request=[DqixThumbnailRequest]::new();$request.Context=$ctx;$request.Identity=[DqixThumbnailIdentity]::Master($ctx,$pose,$render)
        $options=$startup.Library.ModelOptions;$options.Workspace=$contextRoot;$options.CacheDirectory=Join-Path $contextRoot 'model-cache';$options.ConverterPath=[IO.Path]::GetFullPath($ApiculaPath);$options.CodeDirectory=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
        $resources=$null;$generator=$null;$native=$null;$converted=$null;$failure=''
        try{
            $resources=[DqixModelResources]::new($startup.Library,$options);$generator=[DqixThumbnailGenerator]::new($resources)
            $native=$generator.GenerateMaster($request,[Threading.CancellationToken]::None)
            $generator.DisableNative=$true;$converted=$generator.GenerateMaster($request,[Threading.CancellationToken]::None)
            $pixels=$null;$difference=$null
            if($native.Success -and $native.Generator -eq [DqixThumbnailGeneratorKind]::Native -and $converted.Success -and $converted.Generator -eq [DqixThumbnailGeneratorKind]::Converter -and $native.Image -and $converted.Image -and $native.Image.Width -eq 256 -and $native.Image.Height -eq 256 -and $converted.Image.Width -eq 256 -and $converted.Image.Height -eq 256){
                $difference=0;for($y=0;$y -lt 256;$y++){for($x=0;$x -lt 256;$x++){if($native.Image.GetPixel($x,$y).ToArgb() -ne $converted.Image.GetPixel($x,$y).ToArgb()){$difference++}}};$pixels=($difference -eq 0)
                if($difference -gt 0 -and $imageFull){$native.Image.Save((Join-Path $imageFull ($i.ToString('D2')+'-native.png')),[System.Drawing.Imaging.ImageFormat]::Png);$converted.Image.Save((Join-Path $imageFull ($i.ToString('D2')+'-apicula.png')),[System.Drawing.Imaging.ImageFormat]::Png)}
            }
            if(!$converted.Success){$failure='Converter fallback failed: '+$converted.FailureReason+' '+$converted.FailureDetail}
            elseif(!$native.Success -or $native.Generator -ne [DqixThumbnailGeneratorKind]::Native){$failure='Native path unsupported: '+$native.FallbackReason+' '+$native.FallbackDetail}
            $results.Add([pscustomobject]@{index=$i;model=[IO.Path]::GetFileName($modelPath);kind=$kind;bytes=(Get-Item -LiteralPath $modelPath).Length;sourceSHA256=$hash;nativeGenerator=$native.Generator.ToString();nativeMilliseconds=[Math]::Round($native.ElapsedMs,3);apiculaMilliseconds=if($converted.Success){[Math]::Round($converted.ElapsedMs,3)}else{$null};pixelDifferentCount=$difference;exactPixelParity=$pixels;failure=$failure})
        }catch{$failure=$_.Exception.Message;$results.Add([pscustomobject]@{index=$i;model=[IO.Path]::GetFileName($modelPath);kind=$kind;bytes=(Get-Item -LiteralPath $modelPath).Length;sourceSHA256=$hash;nativeGenerator=if($native){$native.Generator.ToString()}else{'None'};nativeMilliseconds=if($native){[Math]::Round($native.ElapsedMs,3)}else{$null};apiculaMilliseconds=if($converted -and $converted.Success){[Math]::Round($converted.ElapsedMs,3)}else{$null};pixelDifferentCount=$null;exactPixelParity=$null;failure=$failure})
        }finally{if($native -and $native.Image){$native.Image.Dispose()};if($converted -and $converted.Image){$converted.Image.Dispose()};if($generator){$generator.Dispose()};}
        $failureText=[string]$results[$results.Count-1].failure;if($failureText){$failureCount=0;if($failureCounts.ContainsKey($failureText)){$failureCount=$failureCounts[$failureText]};$failureCount++;$failureCounts[$failureText]=$failureCount;if($failureCount -ge 2){throw "Repeated thumbnail failure reason; stopping: $failureText"}}
        $used=[long]0;foreach($f in (Get-ChildItem -LiteralPath $tempFull -File -Recurse -ErrorAction SilentlyContinue)){$used += [long]$f.Length};if($imageFull){foreach($f in (Get-ChildItem -LiteralPath $imageFull -File -Recurse -ErrorAction SilentlyContinue)){$used += [long]$f.Length}};if($used -gt $peak){$peak=$used};if($used -gt $budget){throw "Temporary output exceeded budget: used=$used budget=$budget"}
        Remove-Item -LiteralPath $contextRoot -Recurse -Force
        Write-Output ("{0}/{1} {2} {3}: native={4} fallback={5} pixels={6}" -f ($i+1),$ModelPaths.Count,$kind,[IO.Path]::GetFileName($modelPath),$results[$results.Count-1].nativeMilliseconds,$results[$results.Count-1].apiculaMilliseconds,$results[$results.Count-1].pixelDifferentCount)
    }
    $valid=@($results|Where-Object {$_.exactPixelParity -ne $null});$equal=@($valid|Where-Object {$_.exactPixelParity});$avgNative=if($valid.Count){[Math]::Round((($valid|Measure-Object -Property nativeMilliseconds -Average).Average),3)}else{$null};$avgApicula=if($valid.Count){[Math]::Round((($valid|Measure-Object -Property apiculaMilliseconds -Average).Average),3)}else{$null}
    $result=[ordered]@{schemaVersion=1;date=(Get-Date).ToUniversalTime().ToString('o');scope='GenerateMaster only; native versus forced Apicula converter fallback. Startup and index construction excluded.';workspaceWritten=$false;romWritten=$false;tempBudgetBytes=$budget;peakTempBytes=$peak;imageOutputDirectory=$ImageOutputDirectory;modelCount=$results.Count;comparableCount=$valid.Count;exactPixelCount=$equal.Count;differentPixelCount=$valid.Count-$equal.Count;averageNativeMilliseconds=$avgNative;averageApiculaMilliseconds=$avgApicula;models=$results}
    $result|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $OutputJson -Encoding UTF8
    Write-Output ("Batch thumbnails complete: models={0}, comparable={1}, equal={2}, different={3}, average native={4} ms, fallback={5} ms, peak temp={6} bytes" -f $result.modelCount,$result.comparableCount,$result.exactPixelCount,$result.differentPixelCount,$avgNative,$avgApicula,$peak)
}finally{;if(Test-Path -LiteralPath $tempFull){Remove-Item -LiteralPath $tempFull -Recurse -Force}}
