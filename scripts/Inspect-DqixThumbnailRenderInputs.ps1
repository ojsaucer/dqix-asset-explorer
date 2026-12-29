[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$CheckpointPath,
    [Parameter(Mandatory = $true)][string]$ModelPath,
    [Parameter(Mandatory = $true)][string]$ApiculaPath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateRange(100,500)][int]$TempBudgetMb = 500
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
foreach ($pair in @(@($Workspace,'workspace'),@($CheckpointPath,'checkpoint'),@($ModelPath,'model'),@($ApiculaPath,'Apicula'))) { if (!(Test-Path -LiteralPath $pair[0])) { throw "Missing $($pair[1]): $($pair[0])" } }
$Workspace=[IO.Path]::GetFullPath($Workspace);$CheckpointPath=[IO.Path]::GetFullPath($CheckpointPath);$ModelPath=[IO.Path]::GetFullPath($ModelPath);$ApiculaPath=[IO.Path]::GetFullPath($ApiculaPath);$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if (![IO.Path]::GetPathRoot($OutputDirectory).StartsWith('J:',[StringComparison]::OrdinalIgnoreCase)) { throw "OutputDirectory must be on J:; got $OutputDirectory" }
if (Test-Path -LiteralPath $OutputDirectory) { throw "OutputDirectory already exists: $OutputDirectory" }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$work=Join-Path $OutputDirectory 'work';[void][IO.Directory]::CreateDirectory($work)
$free=(Get-PSDrive J).Free;if($free -lt ([long]$TempBudgetMb*1MB)){throw "J: free-space guard failed: free=$free budget=$([long]$TempBudgetMb*1MB)."}

$checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8|ConvertFrom-Json
$checkpointBuild=Split-Path -Parent (Split-Path -Parent $CheckpointPath)
$dataWorkspace=[string]$checkpoint.DataWorkspace;if(!$dataWorkspace){$dataWorkspace=$Workspace}elseif(![IO.Path]::IsPathRooted($dataWorkspace)){$dataWorkspace=Join-Path $checkpointBuild $dataWorkspace}
$manifestDirectory=[string]$checkpoint.ManifestDirectory;if(!$manifestDirectory){throw 'Checkpoint has no manifest directory.'}elseif(![IO.Path]::IsPathRooted($manifestDirectory)){$manifestDirectory=Join-Path $checkpointBuild $manifestDirectory}
if($checkpoint.PSObject.Properties['ResourcePackages']){$checkpoint.PSObject.Properties.Remove('ResourcePackages')}
$checkpoint.DataWorkspace=[IO.Path]::GetFullPath($dataWorkspace);$checkpoint.ManifestDirectory=[IO.Path]::GetFullPath($manifestDirectory)
$startupCheckpoint=Join-Path $work 'thumbnail-checkpoint.json';$checkpoint|ConvertTo-Json -Depth 20|Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
$startup=& (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint -CacheDirectory (Join-Path $work 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$options=$startup.Library.ModelOptions;$options.Workspace=$work;$options.CacheDirectory=Join-Path $work 'model-cache';$options.ConverterPath=$ApiculaPath;$options.CodeDirectory=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$resources=[DqixModelResources]::new($startup.Library,$options);$generator=[DqixThumbnailGenerator]::new($resources);$token=[Threading.CancellationToken]::None
$nativeResult=$null;$apiculaResult=$null;$nativeInterpretation=$null
try {
    $copy=Join-Path $work 'sample.nsbmd';Copy-Item -LiteralPath $ModelPath -Destination $copy
    $modelHash=(Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant()
    $context=[DqixModelContext]::new();$context.Id='thumbnail-diff-'+$modelHash.Substring(0,16);$context.OriginalId=[IO.Path]::GetFileName($ModelPath);$context.Source='real-USA-model:'+([IO.Path]::GetFileName($ModelPath));$context.SourcePath=$copy;$context.NativePath=$copy;$context.SourceSHA256=$modelHash;$context.NativeSHA256=$modelHash;$context.Loose=$true
    $pose=[DqixThumbnailPoseChoice]::new();$render=[DqixThumbnailRenderOptions]::CanonicalMaster();$request=[DqixThumbnailRequest]::new();$request.Context=$context;$request.Identity=[DqixThumbnailIdentity]::Master($context,$pose,$render)
    $nativeResult=$generator.GenerateMaster($request,$token)
    if(!$nativeResult.Success -or $nativeResult.Generator -ne [DqixThumbnailGeneratorKind]::Native){throw "Native GenerateMaster failed: $($nativeResult.FailureReason) $($nativeResult.FallbackDetail)"}
    $generator.DisableNative=$true;$apiculaResult=$generator.GenerateMaster($request,$token)
    if(!$apiculaResult.Success -or $apiculaResult.Generator -ne [DqixThumbnailGeneratorKind]::Converter){throw "Apicula GenerateMaster failed: $($apiculaResult.FailureReason) $($apiculaResult.FailureDetail)"}
    $nativeResult.Image.Save((Join-Path $OutputDirectory 'native.png'),[Drawing.Imaging.ImageFormat]::Png)
    $apiculaResult.Image.Save((Join-Path $OutputDirectory 'apicula.png'),[Drawing.Imaging.ImageFormat]::Png)
    $pixelDifferent=0;$pixelSamples=New-Object 'System.Collections.Generic.List[string]'
    for($y=0;$y -lt 256;$y++){for($x=0;$x -lt 256;$x++){$a=$nativeResult.Image.GetPixel($x,$y).ToArgb();$b=$apiculaResult.Image.GetPixel($x,$y).ToArgb();if($a -ne $b){$pixelDifferent++;if($pixelSamples.Count -lt 12){$pixelSamples.Add(('{0},{1} native=#{2:X8} apicula=#{3:X8}' -f $x,$y,$a,$b))}}}}
    $nativeBytes=$resources.VerifiedNativeBytes($context,$token);$nativeModel=[DqixNsbmd]::ReadGeometry($nativeBytes,$context.NativePath);$master=$request.Identity.ToMaster()
    $interpretationType=[DqixThumbnailGenerator].GetNestedType('NativeInterpretation',[Reflection.BindingFlags]::NonPublic)
    if(!$interpretationType){throw 'Could not find native thumbnail interpretation type.'}
    $build=$interpretationType.GetMethod('Build',[Reflection.BindingFlags]::Static -bor [Reflection.BindingFlags]::Public)
    $nativeInterpretation=$build.Invoke($null,@($resources,$context,$nativeModel,$master,$token))
    $meshField=$interpretationType.GetField('mesh',[Reflection.BindingFlags]::Instance -bor [Reflection.BindingFlags]::NonPublic)
    $nativeMesh=$meshField.GetValue($nativeInterpretation)
    $converterResult=$resources.LoadThumbnail($context,$token,$null);$apiculaMesh=$converterResult.Mesh
    function Get-Hash([string]$Text){$bytes=[Text.Encoding]::UTF8.GetBytes($Text);$sha=[Security.Cryptography.SHA256]::Create();try{[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}}
    $nativeTextureField=$interpretationType.GetField('textures',[Reflection.BindingFlags]::Instance -bor [Reflection.BindingFlags]::NonPublic)
    $nativeTextureMap=$nativeTextureField.GetValue($nativeInterpretation)
    $fileTextureMethod=[DqixThumbnailGenerator].GetMethod('FileTextures',[Reflection.BindingFlags]::Static -bor [Reflection.BindingFlags]::NonPublic)
    $apiculaTextureMap=$fileTextureMethod.Invoke($null,@($apiculaMesh,$token))
    function Get-TextureView($Map,[int]$MaterialIndex){
        if(!$Map -or !$Map.ContainsKey($MaterialIndex)){return $null}
        $texture=$Map[$MaterialIndex];if(!$texture){return $null}
        $sha=[Security.Cryptography.SHA256]::Create();try{$hash=[BitConverter]::ToString($sha.ComputeHash([byte[]]$texture.Pixels)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
        return [ordered]@{width=$texture.Width;height=$texture.Height;pixelBytes=$texture.Pixels.Length;rgbaSha256=$hash;hasAlpha=$texture.HasAlphaEvidence;repeatS=$texture.RepeatS;repeatT=$texture.RepeatT;mirrorS=$texture.MirrorS;mirrorT=$texture.MirrorT}
    }
    function Get-PartView($Part,[int]$Index,$TextureMap){
        $positions=@($Part.Positions|ForEach-Object {('{0:R},{1:R},{2:R}' -f $_.X,$_.Y,$_.Z)})
        $uvs=@($Part.UV|ForEach-Object {('{0:R},{1:R}' -f $_.X,$_.Y)})
        $indices=@($Part.Indices|ForEach-Object {[string]$_})
        $textureFile=[string]$Part.TexturePath;$textureHash='';if($textureFile -and (Test-Path -LiteralPath $textureFile -PathType Leaf)){$textureHash=(Get-FileHash -LiteralPath $textureFile -Algorithm SHA256).Hash.ToLowerInvariant()}
        return [ordered]@{partIndex=$Index;modelIndex=$Part.ModelIndex;modelName=$Part.ModelName;materialIndex=$Part.MaterialIndex;materialName=$Part.MaterialName;textureName=$Part.MaterialTextureName;texturePath=$textureFile;textureSha256=$textureHash;resolvedTexture=(Get-TextureView $TextureMap $Part.MaterialIndex);textureDisposition=$Part.Disposition;flatColor=if($Part.HasFlatColor){@($Part.FlatR,$Part.FlatG,$Part.FlatB)}else{$null};nativeAlpha=$Part.NativeAlpha;doubleSided=$Part.DoubleSided;hidden=$Part.HiddenByNodeVisibility;repeatS=$Part.TextureRepeatS;repeatT=$Part.TextureRepeatT;mirrorS=$Part.TextureMirrorS;mirrorT=$Part.TextureMirrorT;positionCount=$positions.Count;uvCount=$uvs.Count;indexCount=$indices.Count;triangleCount=[int]($indices.Count/3);positionsSha256=(Get-Hash ($positions -join ';'));uvSha256=(Get-Hash ($uvs -join ';'));indicesSha256=(Get-Hash ($indices -join ','));positionsFirst=@($positions|Select-Object -First 8);uvFirst=@($uvs|Select-Object -First 8);indicesFirst=@($indices|Select-Object -First 24)}
    }
    $nativeParts=@();for($i=0;$i -lt $nativeMesh.Parts.Count;$i++){$nativeParts+=,(Get-PartView $nativeMesh.Parts[$i] $i $nativeTextureMap)}
    $apiculaParts=@();for($i=0;$i -lt $apiculaMesh.Parts.Count;$i++){$apiculaParts+=,(Get-PartView $apiculaMesh.Parts[$i] $i $apiculaTextureMap)}
    function Compare-Components($Left,$Right,[string[]]$Names){
        $common=[Math]::Min($Left.Count,$Right.Count);$unequal=0;$maxDelta=0.0;$overOneE6=0;$oneMinusY=0;$first=$null;$samples=New-Object 'System.Collections.Generic.List[object]'
        for($q=0;$q -lt $common;$q++){foreach($name in $Names){$lv=[double]$Left[$q].$name;$rv=[double]$Right[$q].$name;$delta=[Math]::Abs($lv-$rv);if($delta -gt 0){$unequal++;if($null -eq $first){$first=[ordered]@{item=$q;component=$name;left=$lv;right=$rv;delta=$delta}};if($samples.Count -lt 8){$samples.Add([ordered]@{item=$q;component=$name;left=$lv;right=$rv;delta=$delta})};if($name -eq 'Y' -and [Math]::Abs($rv-(1.0-$lv)) -lt 0.0000001){$oneMinusY++}};if($delta -gt $maxDelta){$maxDelta=$delta};if($delta -gt 0.000001){$overOneE6++}}}
        return [ordered]@{leftCount=$Left.Count;rightCount=$Right.Count;commonCount=$common;componentValuesDifferent=$unequal;componentValuesOver1eMinus6=$overOneE6;maximumAbsoluteComponentDelta=$maxDelta;oneMinusYMatches=$oneMinusY;firstDifference=$first;differenceSamples=$samples.ToArray()}
    }
    $parts=New-Object 'System.Collections.Generic.List[object]';$max=[Math]::Max($nativeParts.Count,$apiculaParts.Count)
    for($i=0;$i -lt $max;$i++){$n=if($i -lt $nativeParts.Count){$nativeParts[$i]}else{$null};$a=if($i -lt $apiculaParts.Count){$apiculaParts[$i]}else{$null};$positionDiff=$null;$uvDiff=$null;if($i -lt $nativeMesh.Parts.Count -and $i -lt $apiculaMesh.Parts.Count){$positionDiff=Compare-Components $nativeMesh.Parts[$i].Positions $apiculaMesh.Parts[$i].Positions @('X','Y','Z');$uvDiff=Compare-Components $nativeMesh.Parts[$i].UV $apiculaMesh.Parts[$i].UV @('X','Y')};$parts.Add([ordered]@{partIndex=$i;native=$n;apicula=$a;positionComponentDiff=$positionDiff;uvComponentDiff=$uvDiff;sameMaterial=($null -ne $n -and $null -ne $a -and $n.materialName -ceq $a.materialName);sameTextureName=($null -ne $n -and $null -ne $a -and $n.textureName -ceq $a.textureName);samePositionHash=($null -ne $n -and $null -ne $a -and $n.positionsSha256 -ceq $a.positionsSha256);sameUvHash=($null -ne $n -and $null -ne $a -and $n.uvSha256 -ceq $a.uvSha256);sameIndexHash=($null -ne $n -and $null -ne $a -and $n.indicesSha256 -ceq $a.indicesSha256);sameTextureBytes=($null -ne $n -and $null -ne $a -and $n.resolvedTexture -and $n.resolvedTexture.rgbaSha256 -ceq $a.resolvedTexture.rgbaSha256)})}
    $sourceColors=@($nativeMesh.SourceColors|ForEach-Object {('{0:R},{1:R},{2:R}' -f $_.X,$_.Y,$_.Z)});$apiculaSourceColors=@($apiculaMesh.SourceColors|ForEach-Object {('{0:R},{1:R},{2:R}' -f $_.X,$_.Y,$_.Z)})
    $ro=$request.Identity.RenderOptions;$cameraN=[DqixModelThumbnailFraming]::Frame($nativeMesh,$ro.Yaw,$ro.Pitch,256,256);$cameraA=[DqixModelThumbnailFraming]::Frame($apiculaMesh,$ro.Yaw,$ro.Pitch,256,256)
    $result=[ordered]@{schemaVersion=1;kind='dqix-thumbnail-render-input-boundary';model=[IO.Path]::GetFileName($ModelPath);sourceSha256=$modelHash;stage='GenerateMaster canonical 256x256';nativeGenerator=$nativeResult.Generator.ToString();apiculaGenerator=$apiculaResult.Generator.ToString();nativeMilliseconds=[Math]::Round($nativeResult.ElapsedMs,3);apiculaMilliseconds=[Math]::Round($apiculaResult.ElapsedMs,3);differentPixels=$pixelDifferent;pixelSamples=$pixelSamples.ToArray();outputImages=@('J capture directory: native.png, apicula.png');nativePartCount=$nativeParts.Count;apiculaPartCount=$apiculaParts.Count;nativeSourceColorCount=$sourceColors.Count;apiculaSourceColorCount=$apiculaSourceColors.Count;nativeSourceColorsSha256=(Get-Hash ($sourceColors -join ';'));apiculaSourceColorsSha256=(Get-Hash ($apiculaSourceColors -join ';'));renderOptions=[ordered]@{yaw=$ro.Yaw;pitch=$ro.Pitch;fieldOfView=$ro.FieldOfView;sampling=$ro.Sampling.ToString();twoSided=$ro.TwoSided;honorDoubleSided=$ro.HonorDoubleSided;drawTextured=$ro.DrawTextured;lighting=$ro.Lighting;supersample=$ro.Supersample;background=@($ro.BackgroundR,$ro.BackgroundG,$ro.BackgroundB)};camera=[ordered]@{nativeCenter=@($cameraN.Center.X,$cameraN.Center.Y,$cameraN.Center.Z);apiculaCenter=@($cameraA.Center.X,$cameraA.Center.Y,$cameraA.Center.Z);nativeRadius=$cameraN.Radius;apiculaRadius=$cameraA.Radius};perPart=$parts.ToArray();vertexColorsPerPart='DqixModelPart has no per-vertex colour array; both mesh SourceColors lists are recorded.';boundary='NativeInterpretation.mesh and in-memory DqixModelTexture values immediately before shared pose adapter/rasterizer versus DqixModelGeometry.Read mesh and FileTextures from Apicula DAE immediately before same converter pose adapter/rasterizer.';tempBudgetBytes=[long]$TempBudgetMb*1MB;outputDirectory=$OutputDirectory;preparedWorkspaceWritten=$false;romWritten=$false;optionalResourcePackagesOmitted=$true}
    $result|ConvertTo-Json -Depth 14|Set-Content -LiteralPath (Join-Path $OutputDirectory 'thumbnail-input-diff.json') -Encoding UTF8
    Write-Output "Thumbnail input capture: $($result.model), nativeParts=$($result.nativePartCount), apiculaParts=$($result.apiculaPartCount), differingPixels=$pixelDifferent, output=$OutputDirectory"
} finally {
    if($nativeInterpretation -and $nativeInterpretation -is [IDisposable]){$nativeInterpretation.Dispose()}
    if($nativeResult -and $nativeResult.Image){$nativeResult.Image.Dispose()};if($apiculaResult -and $apiculaResult.Image){$apiculaResult.Image.Dispose()};$generator.Dispose()
}
