[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Join-Path 'J:\' ('dqix-map-conversion-cache-test-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
. (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Initialize-DqixSymbolsHelpers.ps1')
$script:checks = 0
function Assert([bool]$condition,[string]$message){if(!$condition){throw "FAIL: $message"};$script:checks++;Write-Host "PASS: $message"}
function New-Key([byte[]]$model,[byte[]]$animation,[string]$converter,[string]$version,[string]$arguments,[int]$schema=1){
    $items=[Collections.Generic.List[Tuple[string,byte[]]]]::new();$items.Add([Tuple[string,byte[]]]::new('source.nsbca',$animation))
    [DqixMapConversionCache]::BuildKey($model,$items,$converter,$version,$arguments,$schema)
}
function Convert-Stub([string]$path,[byte[]]$bytes){[void][IO.Directory]::CreateDirectory($path);[IO.File]::WriteAllBytes((Join-Path $path 'model.dae'),$bytes);[IO.File]::WriteAllBytes((Join-Path $path 'texture.png'),[byte[]]@(1,3,5,7,9))}
function Read-Stub([string]$path){$bytes=[IO.File]::ReadAllBytes($path);if($bytes.Length -lt 4 -or [Text.Encoding]::ASCII.GetString($bytes,0,4) -cne 'DAE!'){throw 'Bad DAE test payload'};$texture=[IO.File]::ReadAllBytes((Join-Path (Split-Path -Parent $path) 'texture.png'));$decoded=[byte[]]::new(4+$bytes.Length+$texture.Length);[BitConverter]::GetBytes([int]$bytes.Length).CopyTo($decoded,0);$bytes.CopyTo($decoded,4);$texture.CopyTo($decoded,4+$bytes.Length);[Convert]::ToBase64String($decoded)}
function Read-MeshFingerprint([string]$path){$mesh=[DqixModelGeometry]::Read($path,[Threading.CancellationToken]::None);$stream=[IO.MemoryStream]::new();$writer=[IO.BinaryWriter]::new($stream,[Text.Encoding]::UTF8,$true);try{$writer.Write([int]$mesh.MaterialNames.Count);foreach($name in $mesh.MaterialNames){$writer.Write([string]$name)};$writer.Write([int]$mesh.Parts.Count);foreach($part in $mesh.Parts){$writer.Write([int]$part.MaterialIndex);$writer.Write([int]$part.Positions.Count);foreach($p in $part.Positions){$writer.Write([double]$p.X);$writer.Write([double]$p.Y);$writer.Write([double]$p.Z)};$writer.Write([int]$part.UV.Count);foreach($uv in $part.UV){$writer.Write([double]$uv.X);$writer.Write([double]$uv.Y)};$writer.Write([int]$part.Indices.Count);foreach($index in $part.Indices){$writer.Write([int]$index)}};$writer.Flush();[Convert]::ToBase64String($stream.ToArray())}finally{$writer.Dispose();$stream.Dispose()}}
try {
    $model=[byte[]][Text.Encoding]::UTF8.GetBytes('model A');$animation=[byte[]][Text.Encoding]::UTF8.GetBytes('animation A');$converter=('a'*64);$version='3d4e91e';$arguments='convert <source.nsbmd> <source.nsbca> --all-animations -o <converted-directory>'
    $key=New-Key $model $animation $converter $version $arguments
    Assert ($key -ne (New-Key ([byte[]][Text.Encoding]::UTF8.GetBytes('model B')) $animation $converter $version $arguments)) 'Model byte change forces a distinct key'
    Assert ($key -ne (New-Key $model ([byte[]][Text.Encoding]::UTF8.GetBytes('animation B')) $converter $version $arguments)) 'Animation byte change forces a distinct key'
    Assert ($key -ne (New-Key $model $animation (('b'*64)) $version $arguments)) 'Converter hash change forces a distinct key'
    Assert ($key -ne (New-Key $model $animation $converter '3d4e920' $arguments)) 'Converter version change forces a distinct key'
    Assert ($key -ne (New-Key $model $animation $converter $version ($arguments+' --different'))) 'Argument change forces a distinct key'
    Assert ($key -ne (New-Key $model $animation $converter $version $arguments 2)) 'Schema change forces a distinct key'

    $payload=[byte[]][Text.Encoding]::UTF8.GetBytes('DAE! identical converted output')
    $calls=0;$out=Join-Path $root 'out-first';$hit=$false;$hash=$null;$parsed=$null
    [void][DqixMapConversionCache]::GetOrConvert($root,$key,$out,{param($p)$script:calls++;Convert-Stub $p $payload},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert (!$hit -and $calls -eq 1) 'Empty cache executes exactly one conversion'
    $fresh=$parsed;$firstHash=$hash
    $out=Join-Path $root 'out-hit'
    [void][DqixMapConversionCache]::GetOrConvert($root,$key,$out,{param($p)$script:calls++;Convert-Stub $p ([byte[]]@())},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert ($hit -and $calls -eq 1 -and $parsed -ceq $fresh -and $hash -ceq $firstHash -and (Test-Path (Join-Path $out 'texture.png'))) 'Cache hit skips conversion and restores byte-identical DAE plus texture outputs'

    $validDae=@'
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
<library_materials><material id="material0" name="native-material"/></library_materials>
<library_geometries><geometry id="geometry"><mesh>
<source id="positions"><float_array id="pa" count="12">0 0 0 2 0 0 2 2 0 0 2 0</float_array><technique_common><accessor source="#pa" count="4" stride="3"/></technique_common></source>
<source id="uv"><float_array id="ua" count="8">0 0 1 0 1 1 0 1</float_array><technique_common><accessor source="#ua" count="4" stride="2"/></technique_common></source>
<vertices id="vertices"><input semantic="POSITION" source="#positions"/><input semantic="TEXCOORD" source="#uv"/></vertices>
<polylist material="symbol" count="1"><input semantic="VERTEX" source="#vertices" offset="0"/><vcount>4</vcount><p>0 1 2 3</p></polylist>
</mesh></geometry></library_geometries>
<library_visual_scenes><visual_scene id="scene" name="fixture"><node id="model"><matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix><instance_geometry url="#geometry"><bind_material><technique_common><instance_material symbol="symbol" target="#material0"/></technique_common></bind_material></instance_geometry></node></visual_scene></library_visual_scenes>
<scene><instance_visual_scene url="#scene"/></scene></COLLADA>
'@
    $meshKey=New-Key $model $animation $converter $version ($arguments+' decoded-mesh-fingerprint');$meshCalls=0;$out=Join-Path $root 'out-mesh-cold'
    [void][DqixMapConversionCache]::GetOrConvert($root,$meshKey,$out,{param($p)$script:meshCalls++;[void][IO.Directory]::CreateDirectory($p);[IO.File]::WriteAllText((Join-Path $p 'mesh.dae'),$validDae,[Text.UTF8Encoding]::new($false))},{param($p)Read-MeshFingerprint $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    $meshCold=$parsed;$out=Join-Path $root 'out-mesh-warm'
    [void][DqixMapConversionCache]::GetOrConvert($root,$meshKey,$out,{param($p)$script:meshCalls++;throw 'Warm geometry cache unexpectedly converted'},{param($p)Read-MeshFingerprint $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert ($hit -and $meshCalls -eq 1 -and $parsed -ceq $meshCold) 'Real DqixModelGeometry decoded mesh fingerprint is byte-identical on a cache hit'

    $cacheRoot=Join-Path $root 'VIEWER_USER_DATA\map-conversion-cache-v2';$entry=Join-Path $cacheRoot $key
    [IO.File]::WriteAllText((Join-Path $entry 'payload\model.dae'),'broken')
    $out=Join-Path $root 'out-corrupt'
    [void][DqixMapConversionCache]::GetOrConvert($root,$key,$out,{param($p)$script:calls++;Convert-Stub $p $payload},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert (!$hit -and $calls -eq 2 -and $parsed -ceq $fresh) 'Corrupt cache entry is rejected and reconverted'
    [IO.File]::WriteAllBytes((Join-Path $entry 'payload\model.dae'),[byte[]]@(0x44,0x41))
    $out=Join-Path $root 'out-truncated'
    [void][DqixMapConversionCache]::GetOrConvert($root,$key,$out,{param($p)$script:calls++;Convert-Stub $p $payload},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert (!$hit -and $calls -eq 3) 'Truncated cache entry falls back to conversion'
    Remove-Item -LiteralPath $entry -Recurse -Force
    $out=Join-Path $root 'out-deleted'
    [void][DqixMapConversionCache]::GetOrConvert($root,$key,$out,{param($p)$script:calls++;Convert-Stub $p $payload},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert (!$hit -and $calls -eq 4) 'Deleted cache entry falls back to conversion'
    $orphan=Join-Path $cacheRoot ($key+'.tmp-99999999-'+[guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($orphan)
    $out=Join-Path $root 'out-orphan-cleanup'
    [void][DqixMapConversionCache]::GetOrConvert($root,$key,$out,{param($p)$script:calls++;Convert-Stub $p $payload},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    Assert ($hit -and !(Test-Path $orphan)) 'Abandoned temporary entry from a dead process is removed and never used'

    $failedKey=New-Key $model $animation $converter $version ($arguments+' failed-write')
    try {[void][DqixMapConversionCache]::GetOrConvert($root,$failedKey,(Join-Path $root 'out-failed'),{param($p)throw 'intentional converter failure'},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)} catch {}
    Assert (!(Test-Path (Join-Path $cacheRoot $failedKey)) -and !(Get-ChildItem -LiteralPath $cacheRoot -Directory -Filter ($failedKey+'.tmp-*') -ErrorAction SilentlyContinue)) 'Failed conversion leaves no published or partial entry'

    $lastKey=$null
    for($i=0;$i -lt 129;$i++){
        $evictKey=New-Key ([byte[]][Text.Encoding]::UTF8.GetBytes("model-$i")) $animation $converter $version $arguments
        $lastKey=$evictKey
        $out=Join-Path $root ("evict-$i")
        [void][DqixMapConversionCache]::GetOrConvert($root,$evictKey,$out,{param($p)Convert-Stub $p $payload},{param($p)Read-Stub $p},[Threading.CancellationToken]::None,[ref]$hit,[ref]$hash,[ref]$parsed)
    }
    $entries=@(Get-ChildItem -LiteralPath $cacheRoot -Directory | Where-Object Name -Match '^[0-9a-f]{64}$')
    Assert ($entries.Count -le [DqixMapConversionCache]::EntryLimit -and !(Test-Path (Join-Path $cacheRoot $key)) -and (Test-Path (Join-Path $cacheRoot $lastKey))) 'LRU eviction keeps the 128-entry bound, removes the oldest entry and keeps the newest'
    Write-Host "Map conversion cache checks: $script:checks"
} finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
