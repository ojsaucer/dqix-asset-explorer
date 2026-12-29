[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$ModelPath,
    [Parameter(Mandatory=$true)][string]$ApiculaPath,
    [Parameter(Mandatory=$true)][string]$OutputJson,
    [string]$TempRoot = (Join-Path ([IO.Path]::GetTempPath()) ('dqix-model-thumb-parity-' + [Guid]::NewGuid().ToString('N'))),
    [ValidateRange(100,500)][int]$TempBudgetMb = 500
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace does not exist: $Workspace" }
if (!(Test-Path -LiteralPath $CheckpointPath -PathType Leaf)) { throw "Checkpoint does not exist: $CheckpointPath" }
if (!(Test-Path -LiteralPath $ModelPath -PathType Leaf)) { throw "Model does not exist: $ModelPath" }
if (!(Test-Path -LiteralPath $ApiculaPath -PathType Leaf)) { throw "Apicula does not exist: $ApiculaPath" }
if ([IO.Path]::GetExtension($ModelPath) -ine '.nsbmd') { throw "Model input is not NSBMD: $ModelPath" }
$tempPrefix=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
$tempFull=[IO.Path]::GetFullPath($TempRoot)
if (!$tempFull.StartsWith($tempPrefix,[StringComparison]::OrdinalIgnoreCase)) { throw "TempRoot must be under the system temp directory: $tempFull" }
$drive=Get-PSDrive -Name ([IO.Path]::GetPathRoot($tempFull).TrimEnd('\').Substring(0,1))
$budget=[long]$TempBudgetMb*1MB
if ($drive.Free -lt $budget) { throw "Free-space guard failed: free=$($drive.Free) budget=$budget drive=$($drive.Name):" }
if (Test-Path -LiteralPath $tempFull) { throw "TempRoot already exists: $tempFull" }
[IO.Directory]::CreateDirectory($tempFull)|Out-Null
$startup=$null; $resources=$null; $generator=$null; $native=$null; $converter=$null
try {
    $checkpoint=(Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8|ConvertFrom-Json)
    $checkpointBuild=Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    $dataWorkspace=[string]$checkpoint.DataWorkspace
    if(!$dataWorkspace){$dataWorkspace=$Workspace}elseif(![IO.Path]::IsPathRooted($dataWorkspace)){$dataWorkspace=Join-Path $checkpointBuild $dataWorkspace}
    $manifestDirectory=[string]$checkpoint.ManifestDirectory
    if(!$manifestDirectory){throw 'Checkpoint has no manifest directory.'}
    if(![IO.Path]::IsPathRooted($manifestDirectory)){$manifestDirectory=Join-Path $checkpointBuild $manifestDirectory}
    if($checkpoint.PSObject.Properties['ResourcePackages']){$checkpoint.PSObject.Properties.Remove('ResourcePackages')}
    $checkpoint.DataWorkspace=[IO.Path]::GetFullPath($dataWorkspace)
    $checkpoint.ManifestDirectory=[IO.Path]::GetFullPath($manifestDirectory)
    $startupCheckpoint=Join-Path $tempFull 'thumbnail-checkpoint.json'
    $checkpoint|ConvertTo-Json -Depth 20|Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
    $progress=[hashtable]::Synchronized(@{Phase='';Notice=''})
    $token=[Threading.CancellationToken]::None
    $startup=& (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint -CacheDirectory (Join-Path $tempFull 'startup-cache') -ProgressState $progress -CancellationToken $token
    $options=$startup.Library.ModelOptions
    $options.Workspace=$tempFull
    $options.CacheDirectory=Join-Path $tempFull 'model-cache'
    $options.ConverterPath=[IO.Path]::GetFullPath($ApiculaPath)
    $options.CodeDirectory=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
    $resources=[DqixModelResources]::new($startup.Library,$options)
    $copy=Join-Path $tempFull 'sample.nsbmd'
    Copy-Item -LiteralPath $ModelPath -Destination $copy
    $hash=(Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant()
    $context=[DqixModelContext]::new()
    $context.Id='thumbnail-sample-'+$hash.Substring(0,16)
    $context.OriginalId=[IO.Path]::GetFileName($ModelPath)
    $context.Source='real-USA-model:'+([IO.Path]::GetFileName($ModelPath))
    $context.SourcePath=$copy; $context.NativePath=$copy
    $context.SourceSHA256=$hash; $context.NativeSHA256=$hash
    $context.Loose=$true
    $pose=[DqixThumbnailPoseChoice]::new()
    $render=[DqixThumbnailRenderOptions]::CanonicalMaster()
    $request=[DqixThumbnailRequest]::new()
    $request.Context=$context
    $request.Identity=[DqixThumbnailIdentity]::Master($context,$pose,$render)
    $generator=[DqixThumbnailGenerator]::new($resources)
    $native=$generator.GenerateMaster($request,$token)
    if (!$native.Success -or $native.Generator -ne [DqixThumbnailGeneratorKind]::Native -or $null -eq $native.Image) {
        throw "Native thumbnail path failed: kind=$($native.Generator) reason=$($native.FailureReason) detail=$($native.FailureDetail) fallback=$($native.FallbackReason) $($native.FallbackDetail)"
    }
    $generator.DisableNative=$true
    $converter=$generator.GenerateMaster($request,$token)
    if (!$converter.Success -or $converter.Generator -ne [DqixThumbnailGeneratorKind]::Converter -or $null -eq $converter.Image) {
        throw "Apicula thumbnail fallback failed: reason=$($converter.FailureReason) detail=$($converter.FailureDetail) fallback=$($converter.FallbackReason) $($converter.FallbackDetail)"
    }
    if ($native.Image.Width -ne 256 -or $native.Image.Height -ne 256 -or $converter.Image.Width -ne 256 -or $converter.Image.Height -ne 256) { throw 'Thumbnail output dimensions are not 256x256.' }
    $differentPixels=0
    for($y=0;$y -lt 256;$y++) { for($x=0;$x -lt 256;$x++) { if($native.Image.GetPixel($x,$y).ToArgb() -ne $converter.Image.GetPixel($x,$y).ToArgb()) { $differentPixels++ } } }
    $tempBytes=[long]0
    foreach($file in (Get-ChildItem -LiteralPath $tempFull -File -Recurse -ErrorAction SilentlyContinue)) { $tempBytes += [long]$file.Length }
    if($tempBytes -gt $budget) { throw "Temporary output exceeded budget: used=$tempBytes budget=$budget" }
    $result=[ordered]@{
        schemaVersion=1; date=(Get-Date).ToUniversalTime().ToString('o'); sample=[IO.Path]::GetFileName($ModelPath); sourceBytes=(Get-Item -LiteralPath $ModelPath).Length; sourceSha256=$hash
        stage='canonical 256x256 model thumbnail generation'; nativeGenerator=$native.Generator.ToString(); fallbackGenerator=$converter.Generator.ToString(); fallbackSwitch='DqixThumbnailGenerator.DisableNative=true';
        nativeMilliseconds=[Math]::Round($native.ElapsedMs,3); apiculaMilliseconds=[Math]::Round($converter.ElapsedMs,3); differenceMilliseconds=[Math]::Round($native.ElapsedMs-$converter.ElapsedMs,3)
        nativeVisible=$native.Visible; converterVisible=$converter.Visible; dimensions='256x256'; differentPixels=$differentPixels; exactPixelParity=($differentPixels -eq 0)
        nativeFrameEvaluations=$native.FrameEvaluations; converterFrameEvaluations=$converter.FrameEvaluations; converterFallbackReason=$converter.FallbackReason.ToString()
        scope='Includes generator native read/verification/binding/pose/raster or converter fallback/load/pose/raster; excludes startup and index construction. Not the full interactive model viewer.'
        tempBudgetBytes=$budget; tempBytesBeforeCleanup=$tempBytes; inputCopiedToTemp=$true; temporaryCheckpointCopy=$true; optionalResourcePackagesOmitted=$true; preparedWorkspaceWritten=$false; romWritten=$false
    }
    $result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $OutputJson -Encoding UTF8
    Write-Output "Thumbnail sample complete: native=$($result.nativeMilliseconds)ms apicula=$($result.apiculaMilliseconds)ms pixelsDifferent=$differentPixels exact=$($result.exactPixelParity)"
} finally {
    if($native -and $native.Image){$native.Image.Dispose()}
    if($converter -and $converter.Image){$converter.Image.Dispose()}
    if($generator){$generator.Dispose()}
    if(Test-Path -LiteralPath $tempFull -PathType Container) { Remove-Item -LiteralPath $tempFull -Recurse -Force }
}
