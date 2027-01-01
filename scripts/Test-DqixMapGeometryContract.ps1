<#
.SYNOPSIS
Checks map geometry guards and, when supplied, exports real prepared map geometry and scenes.
.DESCRIPTION
The synthetic contract checks refuse a missing options object, a missing or invalid map id, a folder
that already holds files, and an unbound area helper. When a prepared workspace, the pinned Apicula
converter and the Release Desktop command host are available, the suite also runs the real B01M05
geometry export and verified multi-area glTF scene checks in fresh child processes. Missing real inputs
are reported as named skips, never counted as passes.
#>
[CmdletBinding()]
param([string]$TestRoot,[string]$Workspace='',[string]$Exe='')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if([string]::IsNullOrWhiteSpace($Workspace)){$Workspace=[string]$env:DQIX_PREPARED_WORKSPACE}
if([string]::IsNullOrWhiteSpace($Exe)){$Exe=[string]$env:DQIX_APP_EXE}
if([string]::IsNullOrWhiteSpace($Exe)){$Exe=Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe'}
if([string]::IsNullOrWhiteSpace([string]$env:DQIX_APICULA)){
    $defaultApicula=Join-Path $PSScriptRoot '..\apicula-latest-windows\apicula.exe'
    if(Test-Path -LiteralPath $defaultApicula -PathType Leaf){$env:DQIX_APICULA=$defaultApicula}
}
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\map-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixMapGeometryExport' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
$skips = [Collections.Generic.List[string]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Skip([string]$Name, [string]$Why) { $skips.Add($Name + ': ' + $Why) }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert ($Name + ' is refused') ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}

$token = [Threading.CancellationToken]::None
$options = [DqixModelOptions]::new()
$options.Workspace = $run
$options.CacheDirectory = Join-Path $run 'cache'

# 1. The guards, each with its own message.
Refused 'a map export with no options' { [DqixMapGeometryExport]::Export($null, 'B01M05', (Join-Path $run 'a'), $token) } 'options'
Refused 'a map export with no map id' { [DqixMapGeometryExport]::Export($options, '', (Join-Path $run 'b'), $token) } 'map id'
Refused 'a map export with a bad map id' { [DqixMapGeometryExport]::Export($options, 'B01 M05/..', (Join-Path $run 'c'), $token) } 'map id'
$held = Join-Path $run 'held'; [void][IO.Directory]::CreateDirectory($held); [IO.File]::WriteAllText((Join-Path $held 'keep.txt'), 'x')
Refused 'a map export into a folder that holds files' { [DqixMapGeometryExport]::Export($options, 'B01M05', $held, $token) } 'already holds files'
# The area helpers must be startup-bound; an options object built by hand is refused, which is the
# guard the headless path has to satisfy before it may write anything.
Refused 'a map export whose area helpers are not startup-bound' { [DqixMapGeometryExport]::Export($options, 'B01M05', (Join-Path $run 'd'), $token) } 'startup-bound'
# The assembled glTF scene export passes through the same guards, with its own file names.
Refused 'a map scene export with no options' { [DqixMapGeometryExport]::ExportScene($null, 'B01M05', (Join-Path $run 'sa'), $token) } 'options'
Refused 'a map scene export with no map id' { [DqixMapGeometryExport]::ExportScene($options, '', (Join-Path $run 'sb'), $token) } 'map id'
Refused 'a map scene export with a bad map id' { [DqixMapGeometryExport]::ExportScene($options, 'B01 M05/..', (Join-Path $run 'sc'), $token) } 'map id'
Refused 'a map scene export into a folder that holds files' { [DqixMapGeometryExport]::ExportScene($options, 'B01M05', $held, $token) } 'already holds files'
Refused 'a map scene export whose area helpers are not startup-bound' { [DqixMapGeometryExport]::ExportScene($options, 'B01M05', (Join-Path $run 'sd'), $token) } 'startup-bound'

# 2. Use real map data when a prepared workspace and release command host are supplied.
# The nested checks validate the actual OBJ geometry and multi-area glTF scene outputs.
$converter = [string]$env:DQIX_APICULA
$realMapInputs = (-not [string]::IsNullOrWhiteSpace($Workspace)) -and
    (Test-Path -LiteralPath $Workspace -PathType Container) -and
    (Test-Path -LiteralPath $Exe -PathType Leaf) -and
    (Test-Path -LiteralPath $converter -PathType Leaf)
if($realMapInputs){
    & (Join-Path $PSScriptRoot 'Test-DqixMapGeometryExport.ps1') -Workspace $Workspace -Exe $Exe -MapId 'B01M05'
    $sceneTest=Join-Path $PSScriptRoot '..\tests\v1-01\Test-DqixMapSceneExport.ps1'
    $sceneStdout=Join-Path $run 'map-scene.stdout.txt';$sceneStderr=Join-Path $run 'map-scene.stderr.txt'
    $sceneProcess=Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -Wait -PassThru -NoNewWindow `
        -ArgumentList @('-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',('"'+$sceneTest+'"'),'-Workspace',('"'+$Workspace+'"')) `
        -RedirectStandardOutput $sceneStdout -RedirectStandardError $sceneStderr
    $sceneOutput=(Get-Content -LiteralPath $sceneStdout -Raw -ErrorAction SilentlyContinue) + "`n" +
        (Get-Content -LiteralPath $sceneStderr -Raw -ErrorAction SilentlyContinue)
    if($sceneProcess.ExitCode -ne 0){throw "Real map scene export suite failed (exit $($sceneProcess.ExitCode)): $sceneOutput"}
    Write-Output $sceneOutput
}else{
    if([string]::IsNullOrWhiteSpace($Workspace) -or !(Test-Path -LiteralPath $Workspace -PathType Container)){
        Skip 'map geometry and scene export' 'a prepared map workspace is unavailable; set DQIX_PREPARED_WORKSPACE or pass -Workspace'
    }elseif(!(Test-Path -LiteralPath $Exe -PathType Leaf)){
        Skip 'map geometry and scene export' "the release command host is unavailable: $Exe"
    }else{
        Skip 'map geometry and scene export' "the pinned Apicula converter is unavailable: $converter"
    }
}

# 3. Synthetic export contract checks (no ROM): OBJ vertex/UV counters, opacity material keys,
# the shared repeat/mirror wrap mapping and the explicit day-phase selector.
function Invoke-Static([type]$Type, [string]$Name, [object[]]$Arguments) {
    $method = $Type.GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic') | Where-Object { $_.Name -eq $Name -and $_.GetParameters().Count -eq $Arguments.Count } | Select-Object -First 1
    if ($null -eq $method) { throw "No static method $Name with $($Arguments.Count) argument(s) on $($Type.Name)." }
    $raw = New-Object 'object[]' $Arguments.Count
    for ($ai = 0; $ai -lt $Arguments.Count; $ai++) { $value = $Arguments[$ai]; if ($null -ne $value) { $raw[$ai] = $value.PSObject.BaseObject } }
    $result = $method.Invoke($null, $raw)
    $parameters = $method.GetParameters()
    for ($ai = 0; $ai -lt $Arguments.Count; $ai++) { if ($parameters[$ai].ParameterType.IsByRef) { $Arguments[$ai] = $raw[$ai] } }
    return $result
}
function New-Part([string]$ModelName, [string]$MaterialName, [double]$offset, [bool]$withUv, [string]$texturePath = '') {
    $part = [DqixModelPart]::new()
    $part.ModelName = $ModelName; $part.MaterialName = $MaterialName; $part.NativeAlpha = 31; $part.DoubleSided = $true
    $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($offset, 0, 0))
    $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($offset + 1, 0, 0))
    $part.Positions.Add([Windows.Media.Media3D.Point3D]::new($offset, 1, 0))
    $part.Indices.Add(0); $part.Indices.Add(1); $part.Indices.Add(2)
    if ($withUv) {
        $part.UV.Add([Windows.Point]::new($offset / 10.0, 0.1)); $part.UV.Add([Windows.Point]::new(($offset + 1) / 10.0, 0.2)); $part.UV.Add([Windows.Point]::new($offset / 10.0, 0.3))
    }
    if ($texturePath) { $part.TexturePath = $texturePath }
    return $part
}
$objParts = [Collections.Generic.List[DqixModelPart]]::new()
$objParts.Add((New-Part 'mixed' 'mat' 0 $false))
$objParts.Add((New-Part 'mixed' 'mat' 2 $true))
$objParts.Add((New-Part 'mixed' 'mat' 4 $false))
$objParts.Add((New-Part 'mixed' 'mat' 6 $true))
$objPath = Join-Path $run 'mixed.obj'
[void](Invoke-Static ([DqixMapGeometryExport]) 'WriteObj' ([object[]]@($objPath, $objParts, $token, $false, $null, $null, 0, 0, 0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0)))
$vLines = @(Get-Content -LiteralPath $objPath | Where-Object { $_ -like 'v *' })
$vtLines = @(Get-Content -LiteralPath $objPath | Where-Object { $_ -like 'vt *' })
$fLines = @(Get-Content -LiteralPath $objPath | Where-Object { $_ -like 'f *' })
$faceOk = ($vLines.Count -eq 12 -and $vtLines.Count -eq 6 -and $fLines.Count -eq 4)
$expectedFaces = @('f 1 2 3', 'f 4/1 5/2 6/3', 'f 7 8 9', 'f 10/4 11/5 12/6')
for ($fi = 0; $fi -lt $fLines.Count -and $faceOk; $fi++) {
    if ($fLines[$fi] -cne $expectedFaces[$fi]) { $faceOk = $false; break }
    foreach ($tokenPart in $fLines[$fi].Substring(2).Split(' ')) {
        $bits = $tokenPart.Split('/'); $vi = [int]$bits[0]; $ti = if ($bits.Length -gt 1) { [int]$bits[1] } else { 0 }
        if ($vi -lt 1 -or $vi -gt $vLines.Count -or ($bits.Length -gt 1 -and ($ti -lt 1 -or $ti -gt $vtLines.Count))) { $faceOk = $false; break }
    }
}
Assert 'Mixed UV/no-UV OBJ parts keep separate vertex and vt counters in both orders' $faceOk

$pngPath = Join-Path $run 'same.png'
$bmp = [Drawing.Bitmap]::new(2, 2)
try { $bmp.SetPixel(0, 0, [Drawing.Color]::Red); $bmp.SetPixel(1, 0, [Drawing.Color]::Green); $bmp.SetPixel(0, 1, [Drawing.Color]::Blue); $bmp.SetPixel(1, 1, [Drawing.Color]::White); $bmp.Save($pngPath, [Drawing.Imaging.ImageFormat]::Png) } finally { $bmp.Dispose() }
$opacityParts = [Collections.Generic.List[DqixModelPart]]::new()
$opaque = New-Part 'same' 'material' 0 $true $pngPath
$translucent = New-Part 'same' 'material' 2 $true $pngPath; $translucent.HasAlpha = $true; $translucent.NativeAlpha = 16
$opacityParts.Add($opaque); $opacityParts.Add($translucent)
$opacityScene = [DqixAreaScenes+Scene]::new()
foreach ($p in $opacityParts) { $s = [DqixAreaScenes+PartState]::new(); $s.Part = $p; $s.Rest = [DqixAreaScenes+MaterialFrame]::new(); $s.Rest.Path = $pngPath; $opacityScene.States.Add($s) }
$opacityDest = Join-Path $run 'opacity'; [void][IO.Directory]::CreateDirectory($opacityDest)
$opacityArgs = [object[]]@($opacityDest, 'T', $opacityScene, $opacityParts, $token, '', 0)
$opacityNames = Invoke-Static ([DqixMapGeometryExport]) 'WriteObjMaterials' $opacityArgs
$mtlOut = Get-Content -LiteralPath ([string]$opacityArgs[5]) -Raw
$mtlNames = @([regex]::Matches($mtlOut, '(?m)^newmtl (\S+)') | ForEach-Object { $_.Groups[1].Value })
Assert 'Identical name/texture parts with different opacity get different MTL keys' ($opacityNames.Count -eq 2 -and $opacityNames[$opaque] -cne $opacityNames[$translucent] -and $mtlNames.Count -eq 2 -and $mtlOut -match '(?m)^d 0\.516129\r?$')

$wrapCases = @(@($false, $false, 33071), @($false, $true, 33071), @($true, $false, 10497), @($true, $true, 33648))
$wrapOk = $true
foreach ($case in $wrapCases) { if ([DqixModelRasterizer]::WrapMode([bool]$case[0], [bool]$case[1]) -ne [int]$case[2]) { $wrapOk = $false } }
Assert 'Shared wrap mapping has clamp > mirror > repeat priority' $wrapOk
$texture = [DqixModelTexture]::FromFile($pngPath)
try {
    $texture.RepeatS = $true; $texture.MirrorS = $false; $texture.RepeatT = $true; $texture.MirrorT = $true
    $sample = [DqixModelRasterizer].GetMethod('Sample', [Reflection.BindingFlags]'Static,NonPublic')
    $sampleArgs = [object[]]@($texture, 1.25, 1.25, $false, 0, 0, 0, 0); $sample.Invoke($null, $sampleArgs) | Out-Null
    $axisOk = ($sampleArgs[4] -eq 0 -and $sampleArgs[5] -eq 0 -and $sampleArgs[6] -eq 255) # r,g,b: x=0,y=1 => Blue (u repeats, v mirrors)
    $texture.MirrorT = $false
    $sampleArgs = [object[]]@($texture, 1.25, 1.25, $false, 0, 0, 0, 0); $sample.Invoke($null, $sampleArgs) | Out-Null
    $axisOk = $axisOk -and ($sampleArgs[4] -eq 255 -and $sampleArgs[5] -eq 0 -and $sampleArgs[6] -eq 0) # r,g,b: x=0,y=0 => Red
    Assert 'Preview sampler addresses S and T independently outside the unit square' $axisOk
} finally { }
$samplerScene = [DqixAreaScenes+Scene]::new()
$samplerPart = New-Part 'sampler' 'wrap' 0 $true $pngPath
$samplerState = [DqixAreaScenes+PartState]::new(); $samplerState.Part = $samplerPart; $samplerState.Rest = [DqixAreaScenes+MaterialFrame]::new(); $samplerState.Rest.Path = $pngPath
$samplerState.Address = [DqixModelResources+Addressing]::new(); $samplerState.Address.Parameters = ([uint32]1 -shl 16) -bor ([uint32]1 -shl 17) -bor ([uint32]1 -shl 19)
$samplerScene.States.Add($samplerState)
$writerType = [DqixMapGeometryExport].GetNestedType('SceneWriter', [Reflection.BindingFlags]'NonPublic')
$samplerDest = Join-Path $run 'sampler'; [void][IO.Directory]::CreateDirectory($samplerDest)
$ctor = $writerType.GetConstructors([Reflection.BindingFlags]'Instance,Public,NonPublic') | Where-Object { $_.GetParameters().Count -eq 7 } | Select-Object -First 1
$ctorArgs = [object[]]@($samplerScene, 'S', $samplerDest, $true, $token, [DqixMapGeometryExport+Result]::new(), [Collections.Generic.List[DqixModelPart]]::new())
for ($ci = 0; $ci -lt $ctorArgs.Count; $ci++) { if ($null -ne $ctorArgs[$ci]) { $ctorArgs[$ci] = $ctorArgs[$ci].PSObject.BaseObject } }
$writer = $ctor.Invoke($ctorArgs).PSObject.BaseObject
[void]$writerType.GetMethod('BuildMaterial', [Reflection.BindingFlags]'Instance,NonPublic').Invoke($writer, [object[]]@($samplerState.PSObject.BaseObject))
$samplerJson = [string]$writerType.GetField('samplers', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($writer)[0]
Assert 'Map glTF sampler uses the same repeat/mirror mapping per axis as the preview' ($samplerJson -match '"wrapS":10497' -and $samplerJson -match '"wrapT":33648' -and [DqixModelRasterizer]::WrapMode($samplerState.Address.RepeatS, $samplerState.Address.MirrorS) -eq 10497 -and [DqixModelRasterizer]::WrapMode($samplerState.Address.RepeatT, $samplerState.Address.MirrorT) -eq 33648 -and $samplerState.Address.S -ceq 'repeat' -and $samplerState.Address.T -ceq 'mirror')

$phaseScene = [DqixAreaScenes+Scene]::new()
$dayPart = New-Part 'day' 'mat' 0 $false; $nightPart = New-Part 'night' 'mat' 2 $false
$dayState = [DqixAreaScenes+PartState]::new(); $dayState.Part = $dayPart; $dayState.Flags = 1
$nightState = [DqixAreaScenes+PartState]::new(); $nightState.Part = $nightPart; $nightState.Flags = 8
$phaseScene.States.Add($dayState); $phaseScene.States.Add($nightState)
$phaseArgs = [object[]]@($phaseScene, $null, 0)
$defaultPlaced = Invoke-Static ([DqixMapGeometryExport]) 'SelectPlaced' $phaseArgs
$dayPlaced = @($defaultPlaced)
$dayOnly = ($phaseArgs[2] -eq 0 -and $dayPlaced.Count -eq 1 -and $dayPlaced[0] -ceq $dayPart)
$phaseArgs = [object[]]@($phaseScene, [Nullable[int]]3, 0)
$nightPlaced = @(Invoke-Static ([DqixMapGeometryExport]) 'SelectPlaced' $phaseArgs)
$nightOnly = ($phaseArgs[2] -eq 3 -and $nightPlaced.Count -eq 1 -and $nightPlaced[0] -ceq $nightPart)
$missingPhase = $false; try { [void](Invoke-Static ([DqixMapGeometryExport]) 'SelectPlaced' ([object[]]@($phaseScene, [Nullable[int]]1, 0))) } catch { $missingPhase = ($_.Exception.InnerException -ne $null -and $_.Exception.InnerException.Message -match 'day phase 1') -or ($_.Exception.Message -match 'day phase 1') }
Assert 'Day phase selector honours day-only and night-only placements and refuses an empty explicit phase' ($dayOnly -and $nightOnly -and $missingPhase)

Write-Host ("PASS: {0} map geometry and map scene guard checks." -f $checks.Count)
foreach ($skip in $skips) { Write-Host ("SKIP: " + $skip) }
