[CmdletBinding()]
param([switch]$NativeSmoke,[string]$CheckpointPath,[string]$StartupCacheDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if('DqixModelResources' -as [type]){throw 'Use a fresh Windows PowerShell STA process.'}
$run=Join-Path $PSScriptRoot ('TEXTURE_LIBRARY_V2.work\monster-battle-animations\run_'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$startup=$null;$token=[Threading.CancellationToken]::None
if($NativeSmoke){
    if(!$CheckpointPath){$CheckpointPath=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
    if(!$StartupCacheDirectory){$StartupCacheDirectory=Join-Path $run 'startup-cache'}
    $startup=& (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $CheckpointPath -CacheDirectory $StartupCacheDirectory -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
}else{& (Join-Path $PSScriptRoot 'Initialize-DqixSymbolsHelpers.ps1')}
$checks=[Collections.Generic.List[object]]::new()
function Assert($name,[bool]$ok){$checks.Add([pscustomobject]@{Name=$name;Passed=$ok});if(!$ok){throw "FAIL: $name"}}
function Reject($name,[scriptblock]$action,$pattern){
    $message=''
    try{& $action|Out-Null}catch{$exception=$_.Exception;while($exception.InnerException){$exception=$exception.InnerException};$message=$exception.Message}
    Assert ($name+' ['+$message+']') ($message -match $pattern)
}
function Hash([byte[]]$bytes){[DqixAssetContainers]::Hash($bytes)}
function Narc([byte[][]]$members){
    $stream=[IO.MemoryStream]::new();$writer=[IO.BinaryWriter]::new($stream)
    try{
        $payload=0;foreach($member in $members){$payload+=$member.Length};$fat=12+8*$members.Count
        $writer.Write([Text.Encoding]::ASCII.GetBytes('NARC'));$writer.Write([uint16]0xfffe);$writer.Write([uint16]0x100)
        $writer.Write([uint32](16+$fat+16+$payload));$writer.Write([uint16]16);$writer.Write([uint16]3)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTAF'));$writer.Write([uint32]$fat);$writer.Write([uint16]$members.Count);$writer.Write([uint16]0)
        $cursor=0;foreach($member in $members){$writer.Write([uint32]$cursor);$cursor+=$member.Length;$writer.Write([uint32]$cursor)}
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTNF'));$writer.Write([uint32]8)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('GMIF'));$writer.Write([uint32](8+$payload))
        foreach($member in $members){$writer.Write($member)};$writer.Flush();return ,$stream.ToArray()
    }finally{$writer.Dispose();$stream.Dispose()}
}
function Lz([byte[]]$bytes){
    $result=[Collections.Generic.List[byte]]::new()
    $result.Add(0x10);$result.Add([byte]($bytes.Length -band 255));$result.Add([byte](($bytes.Length -shr 8) -band 255));$result.Add([byte](($bytes.Length -shr 16) -band 255))
    for($i=0;$i -lt $bytes.Length;$i+=8){$result.Add(0);for($j=$i;$j -lt [Math]::Min($i+8,$bytes.Length);$j++){$result.Add($bytes[$j])}}
    return ,$result.ToArray()
}
function Payload($signature,$id){$bytes=[byte[]]::new(20);[Array]::Copy([Text.Encoding]::ASCII.GetBytes($signature),$bytes,4);$bytes[19]=$id;return ,$bytes}
$model=Payload 'BMD0' 1;$idle=Payload 'BCA0' 2;$attack=Payload 'BCA0' 3;$colour=Payload 'BMA0' 4
$bcfg=[byte[]]::new(24);$bcfg[0]=0x10;$bcfg[16]=0x64;$bcfg[18]=1;$bcfg[19]=1
$character=Lz (Narc ([byte[][]]@($bcfg,$model,$idle)))
$motion=Lz (Narc ([byte[][]]@($attack,$colour)))
$bact=[byte[]]@(0x10,0,0,0,1,2,3,4)
$package=Narc ([byte[][]]@($bact,$character,$motion))
$path=Join-Path $run 'fixture.mon';[IO.File]::WriteAllBytes($path,$package)
$hashes=[string[]]@((Hash $character),(Hash $motion))
$set=[DqixMonsterAnimations]::Read($package,$path,'fixture.mon',$hashes,$token)
Assert 'Nested model affinity is exact archive/model bytes' ($set.Models -eq 1 -and $set.ModelSources.Contains((Hash $character)+'|'+(Hash $model)))
Assert 'Idle and battle skeletal clips discovered together' (@($set.Members|Where-Object Kind -EQ 'nsbca').Count -eq 2)
Assert 'Battle colour animation is retained independently' (@($set.Members|Where-Object Kind -EQ 'nsbma').Count -eq 1)
Assert 'BCFG section count and BACT are not mistaken for LZ10' ($set.Members.Count -eq 3)
Assert 'Every animation binds the original package and replay chain' (@($set.Members|Where-Object {$_.SourceSHA256 -ne (Hash $package) -or $_.WrapperChain -notmatch 'NARC.*LZ10.*NARC'}).Count -eq 0)
$library=if($startup){$startup.Library}else{[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$run,[string[]]@())}
$options=if($startup){$startup.Library.ModelOptions}else{[DqixModelOptions]::new()}
$options.Workspace=(Split-Path -Parent $PSScriptRoot);$options.CacheDirectory=Join-Path $run 'model-cache'
if(!$startup){foreach($key in @('a','b','c','d')){$options.HelperHashes.Add($key,'fixture')}}
else{
    # This smoke test calls the loader/rasterizer, not browser UI or preview export/import code.
    # Bind all exercised helpers; unrelated concurrent UI edits must not invalidate this loader-only test.
    foreach($key in @('DqixModelPreview.cs','DqixPreviewExport.cs','DqixExportRules.cs','DqixAnimatedExport.cs','DqixRomImport.cs')){$null=$options.HelperHashes.Remove($key)}
}
$resources=[DqixModelResources]::new($library,$options)
$replay=[DqixModelResources].GetMethod('ReadAnimationMember',[Reflection.BindingFlags]'Instance,NonPublic')
foreach($member in $set.Members){
    $decoded=[byte[]]$replay.Invoke($resources,[object[]]@($member,$token))
    Assert ('Replay returns exact decoded clip '+$member.Name) ($decoded.Length -eq $member.Bytes -and (Hash $decoded) -ceq $member.SHA256)
}
$originalChain=$set.Members[0].WrapperChain
$set.Members[0].WrapperChain=$originalChain.Replace('"Offset":','"Offset":9')
Reject 'Altered wrapper offset is rejected' {$replay.Invoke($resources,[object[]]@($set.Members[0],$token))} 'identity/offset/length|bounds'
$set.Members[0].WrapperChain=$originalChain
$tampered=[byte[]]$package.Clone();$tampered[$tampered.Length-1]=$tampered[$tampered.Length-1] -bxor 1;[IO.File]::WriteAllBytes($path,$tampered)
Reject 'Package tampering is rejected on every replay' {$replay.Invoke($resources,[object[]]@($set.Members[0],$token))} 'package changed'
[IO.File]::WriteAllBytes($path,$package)
Reject 'Foreign motion archive cannot be matched by filename' {[DqixMonsterAnimations]::Read($package,$path,'fixture.mon',[string[]]@((Hash $character),('0'*64)),$token)} 'not an exact member'
$duplicate=Narc ([byte[][]]@($character,$character,$motion))
Reject 'Duplicate exact archives are ambiguous' {[DqixMonsterAnimations]::Read($duplicate,$path,'fixture.mon',$hashes,$token)} 'Ambiguous duplicate'
$twoCharacter=Lz (Narc ([byte[][]]@($model,$model,$idle)))
$twoModels=Narc ([byte[][]]@($twoCharacter,$motion))
$twoSet=[DqixMonsterAnimations]::Read($twoModels,$path,'fixture.mon',[string[]]@((Hash $twoCharacter),(Hash $motion)),$token)
Assert 'Multi-model packages retain their true count for withholding' ($twoSet.Models -eq 2)
$rowType=[DqixModelResources].GetNestedType('MonsterInventoryRow',[Reflection.BindingFlags]::NonPublic)
$rowListType=[Collections.Generic.List``1].MakeGenericType($rowType)
$attach=[DqixModelResources].GetMethod('AttachMonsterAnimations',[Reflection.BindingFlags]'Instance,NonPublic')
function AttachFixture([byte[]]$packageBytes,[byte[]]$characterBytes,[string]$modelHash,[string]$label){
    $packagePath=Join-Path $run ($label+'.mon');[IO.File]::WriteAllBytes($packagePath,$packageBytes)
    $characterPath=Join-Path $run ($label+'.cchr');[IO.File]::WriteAllBytes($characterPath,$characterBytes)
    $source='data\pack_lv5\enemy.gp2 > '+$label+'.mon'
    $rows=[Activator]::CreateInstance($rowListType)
    foreach($spec in @(
        @{Id='package';Parent='gp2';Source=$source;Path=$packagePath;SHA256=(Hash $packageBytes);Extension='.mon'},
        @{Id='character';Parent='package';Source=($source+' > '+$label+'.cchr');Path=$characterPath;SHA256=(Hash $characterBytes);Extension='.cchr'},
        @{Id='motion';Parent='package';Source=($source+' > '+$label+'.cmot');Path=(Join-Path $run ($label+'.cmot'));SHA256=(Hash $motion);Extension='.cmot'})){
        $row=[Activator]::CreateInstance($rowType,$true)
        foreach($key in $spec.Keys){$rowType.GetField($key).SetValue($row,$spec[$key])};$rows.Add($row)
    }
    $context=[DqixModelContext]::new();$context.Source=$source+' > '+$label+'.cchr > LZ10 > member[0001]'
    $context.SourcePath=$characterPath;$context.SourceSHA256=Hash $characterBytes
    $context.NativePath=Join-Path $run ($label+'.nsbmd');$context.NativeSHA256=$modelHash;$context.OriginalId='fixture'
    $null=$attach.Invoke($resources,[object[]]@([DqixModelContext[]]@($context),$rows,('a'*64),$token,$null))
    return $context
}
$attached=AttachFixture $package $character (Hash $model) 'single'
Assert 'Production index attaches only after exact package/model proof' ($attached.Animations.Count -eq 2 -and $attached.AnimationBinding -match 'same-.mon' -and !$attached.AnimationIndexWarning)
Assert 'Action-specific material animation is withheld rather than mixed globally' ($attached.ColourAnimations.Count -eq 0 -and $attached.WithheldColourAnimations -eq 1)
$withheld=AttachFixture $twoModels $twoCharacter (Hash $model) 'multiple'
Assert 'Production index actually withholds multi-model animations' ($withheld.Animations.Count -eq 0 -and $withheld.WithheldAnimations -eq 2 -and $withheld.WithheldModels -eq 2)
$foreign=AttachFixture $package $character ('0'*64) 'foreign'
Assert 'Production index rejects a foreign model despite similar source names' ($foreign.Animations.Count -eq 0 -and $foreign.AnimationIndexWarning -match 'not a verified member')
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject 'Cancellation prevents archive parsing' {[DqixMonsterAnimations]::Read($package,$path,'fixture.mon',$hashes,$cancel.Token)} 'cancel'}finally{$cancel.Dispose()}
function Render($mesh,$name){
    $bounds=$mesh.Bounds;$camera=[DqixModelCamera]::new()
    $camera.Center=[Windows.Media.Media3D.Point3D]::new($bounds.X+$bounds.SizeX/2,$bounds.Y+$bounds.SizeY/2,$bounds.Z+$bounds.SizeZ/2)
    $camera.Radius=[Math]::Sqrt($bounds.SizeX*$bounds.SizeX+$bounds.SizeY*$bounds.SizeY+$bounds.SizeZ*$bounds.SizeZ)/2;$camera.Reset(256.0/192)
    $textures=[Collections.Generic.Dictionary[string,DqixModelTexture]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($part in $mesh.Parts){if($part.TexturePath -and !$textures.ContainsKey($part.TexturePath)){$textures.Add($part.TexturePath,[DqixModelTexture]::FromFile($part.TexturePath))}}
    $lookup=[Func[DqixModelPart,DqixModelTexture]]{param($part) if($part.TexturePath){return $textures[$part.TexturePath]};return $null}
    $frame=[DqixModelFrame]::new(256,192,28,32,42)
    $null=[DqixModelRasterizer]::Render($frame,$camera,$mesh.Parts,$lookup,[DqixModelRasterOptions]::new(),$token)
    $foreground=0
    for($i=0;$i -lt $frame.Pixels.Length;$i+=4){if($frame.Pixels[$i] -ne 42 -or $frame.Pixels[$i+1] -ne 32 -or $frame.Pixels[$i+2] -ne 28){$foreground++}}
    Assert ($name+' has visible rendered foreground') ($foreground -gt 100)
    $image=$frame.ToBitmap();$file=Join-Path $run ($name+'.png')
    try{$image.Save($file,[Drawing.Imaging.ImageFormat]::Png)}finally{$image.Dispose()}
    return (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
}
$indexCount=0;$attachedCount=0
if($NativeSmoke){
    try{
        $index=$resources.BuildIndex($token,[Action[string]]{param($message) Write-Host $message})
        $monsters=@($index.Contexts|Where-Object {$_.Source -like 'data\pack_lv5\enemy.gp2 > *'})
        $coverage=@($monsters|Select-Object Source,@{n='Clips';e={$_.Animations.Count}},WithheldModels,AnimationBinding,AnimationIndexWarning)
        $coverage|Export-Csv (Join-Path $run 'coverage.csv') -NoTypeInformation
        $indexCount=$monsters.Count;$attachedCount=@($monsters|Where-Object {$_.Animations.Count -gt 0}).Count
        Write-Host "Indexed $attachedCount/$indexCount monster contexts with attached animations."
        Assert 'Monster inventory has substantial automatically attached coverage' ($indexCount -gt 0 -and $attachedCount -ge $indexCount*.9)
        Assert 'Ambiguous multi-model packages stay unassigned' (@($monsters|Where-Object {$_.WithheldModels -gt 1 -and $_.Animations.Count -gt 0}).Count -eq 0)
        $proofs=[Collections.Generic.List[object]]::new()
        foreach($stem in @('b003a','z000a','z077a','z053c')){
            Write-Host "Validating $stem battle clips and cache replay..."
            $matches=@($monsters|Where-Object {$_.Source -like ('data\pack_lv5\enemy.gp2 > '+$stem+'.mon > *')})
            Assert ('Unique representative monster '+$stem) ($matches.Count -eq 1)
            $context=$matches[0];$protected=@{}
            foreach($p in @($context.SourcePath,$context.NativePath,$context.Animations[0].Path)|Select-Object -Unique){$protected[$p]=(Get-FileHash -LiteralPath $p).Hash}
            Assert ($stem+' attaches character and battle motion archives') (@($context.Animations|Group-Object {$_.WrapperChain.Split('|')[1]}).Count -eq 2 -and $context.AnimationBinding -match 'same-.mon')
            $result=$resources.Load($context,$false,$token,$null)
            $names=@($result.Mesh.Clips|ForEach-Object {$_.Name})
            Assert ($stem+' exposes idle attack damage and death clips') ('stand' -cin $names -and 'attack1a' -cin $names -and 'damage' -cin $names -and 'death' -cin $names)
            Assert ($stem+' remains poseable') ([DqixModelSkin]::Supported($result.Mesh))
            $restHash=Render $result.Mesh ($stem+'-rest')
            for($c=0;$c -lt $result.Mesh.Clips.Count;$c++){
                [DqixModelSkin]::Pose($result.Mesh,$c,$result.Mesh.Clips[$c].Duration/2)
                Assert ($stem+' samples clip '+$result.Mesh.Clips[$c].Name) ($result.Mesh.Parts[0].Positions.Count -gt 0)
            }
            $attackIndex=[Array]::IndexOf($names,'attack1a');$clip=$result.Mesh.Clips[$attackIndex]
            [DqixModelSkin]::Pose($result.Mesh,$attackIndex,$clip.Duration/2)
            $attackHash=Render $result.Mesh ($stem+'-attack-mid')
            Assert ($stem+' battle attack visibly changes the rendered frame') ($attackHash -cne $restHash)
            $hit=$resources.Load($context,$false,$token,$null)
            Assert ($stem+' cache hit preserves all clips') ($hit.CacheHit -and $hit.Mesh.Clips.Count -eq $result.Mesh.Clips.Count)
            [DqixModelSkin]::Pose($hit.Mesh,$attackIndex,$clip.Duration/2)
            Assert ($stem+' cache-hit pose is deterministic') ((Render $hit.Mesh ($stem+'-cached-attack-mid')) -ceq $attackHash)
            foreach($p in $protected.Keys){Assert ($stem+' protected source unchanged '+$p) ((Get-FileHash -LiteralPath $p).Hash -ceq $protected[$p])}
            $proofs.Add([pscustomobject]@{Source=$context.Source;Clips=$names;AnimationDisposition=$result.AnimationDisposition;RestSHA256=$restHash;AttackSHA256=$attackHash;CacheDirectory=$result.CacheDirectory})
            $proofs|ConvertTo-Json -Depth 6|Set-Content (Join-Path $run 'native.json')
            $checks|Export-Csv (Join-Path $run 'checks.csv') -NoTypeInformation
        }
        $proofs|ConvertTo-Json -Depth 6|Set-Content (Join-Path $run 'native.json')
    }finally{$startup.Library.Catalog.Dispose()}
}
$checks|Export-Csv (Join-Path $run 'checks.csv') -NoTypeInformation
[pscustomobject]@{Checks=$checks.Count;Monsters=$indexCount;AutomaticallyAttached=$attachedCount;Qualification='Loader/rasterizer checks; no visible UI or game-action timing certification.';OutputDirectory=$run}|ConvertTo-Json|Set-Content (Join-Path $run 'receipt.json')
Write-Output "PASS: $($checks.Count) checks; $attachedCount/$indexCount monster contexts have attached animations. Output: $run"
