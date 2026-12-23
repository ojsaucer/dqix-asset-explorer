param(
    [string]$Workspace='',
    [string]$EvidenceRelative='TEXTURE_LIBRARY_V2.work\UI-symbolpalette-20261014\private-proof',
    [string]$OutputRelative='TEXTURE_LIBRARY_V2.work\UI-symbolpalette-20261014\reusable-resolver-proof'
)
$ErrorActionPreference='Stop'
if(!$Workspace){$Workspace=Split-Path -Parent $PSScriptRoot}
$Workspace=[IO.Path]::GetFullPath($Workspace)
$evidenceRoot=Join-Path $Workspace $EvidenceRelative
$output=Join-Path $Workspace $OutputRelative
if(![IO.Path]::GetFullPath($output).StartsWith($Workspace.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){
    throw 'Test evidence output must remain in the workspace.'
}
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
Add-Type -Path @((Join-Path $Workspace 'src\DqixDesktop\Graphics\DqixGraphics.cs'),(Join-Path $Workspace 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),(Join-Path $Workspace 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $Workspace 'src\DqixDesktop\Data\DqixRuntimeResourceRoles.cs'),(Join-Path $Workspace 'src\DqixDesktop\Graphics\DqixPaletteContexts.cs')) -ReferencedAssemblies System.Drawing
[void][IO.Directory]::CreateDirectory($output)
$script:assertions=0;$script:negativeTests=0;$script:actualPixelChecks=0
$protected=@{}
function Protect([string]$Path){
    $Path=[IO.Path]::GetFullPath($Path)
    if(!$protected.ContainsKey($Path)){$protected[$Path]=(Get-FileHash $Path -Algorithm SHA256).Hash}
}
foreach($file in (Get-ChildItem $evidenceRoot -File -Recurse)){Protect $file.FullName}
foreach($file in @('DqixGraphics.cs','DqixNarc.cs','DqixGpcVerifier.cs','DqixPaletteContexts.cs','Test-DqixPaletteContexts.ps1')){
    Protect (Join-Path $Workspace $file)
}
function Assert($Value,[string]$Reason){$script:assertions++;if(!$Value){throw $Reason}}
function Hash([byte[]]$Bytes){[DqixGpcVerifier]::Hash($Bytes)}
$serializer=New-Object Web.Script.Serialization.JavaScriptSerializer
$serializer.MaxJsonLength=16777216
function Typed($Object){$serializer.Deserialize(($Object|ConvertTo-Json -Depth 16),[DqixPaletteContexts+Binding])}
function Clone($Binding){$serializer.Deserialize($serializer.Serialize($Binding),[DqixPaletteContexts+Binding])}
function Resolve($Binding,$Resources){[DqixPaletteContexts]::Resolve($Binding.Id,[DqixPaletteContexts+Binding[]]@($Binding),[DqixPaletteContexts]::ComputeBinding($Binding),$Resources)}
function Negative([string]$Name,[scriptblock]$Action){
    $failed=$false
    try{& $Action|Out-Null}catch{$failed=$true}
    Assert $failed "Expected fail-closed rejection: $Name"
    $script:negativeTests++
}
$native=Get-Content (Join-Path $evidenceRoot 'palette-binding.private.json') -Raw|ConvertFrom-Json
$manifest=Get-Content (Join-Path $evidenceRoot 'symbols.private.json') -Raw|ConvertFrom-Json
$rootPath=Join-Path $Workspace ('UNPACKED\data\'+$native.RootPath)
$windataPath=Join-Path $Workspace 'UNPACKED\data\data\ani\windata3.bncg'
Protect $rootPath;Protect $windataPath
$root=[IO.File]::ReadAllBytes($rootPath)
$contextProof=[IO.File]::ReadAllBytes((Join-Path $evidenceRoot 'palette-binding.private.json'))
$nativeCalls=[IO.File]::ReadAllBytes((Join-Path $evidenceRoot 'native-consumer-instructions.private.csv'))
$resources=New-Object 'Collections.Generic.Dictionary[string,byte[]]'
$resources.Add('topmenu-root',$root);$resources.Add('context-proof',$contextProof);$resources.Add('native-consumer',$nativeCalls)
$gpc=[ordered]@{Kind='gpc';Name=$native.GpcMember;Index=$native.GpcMemberIndex;Offset=$native.GpcStoredOffset;
    StoredLength=$native.GpcStoredLength;DecodedLength=$native.DecodedPacLength;SHA256=$native.DecodedPacSHA256}
$actualPac=@([DqixGpcVerifier]::Read($root).Members|Where-Object Name -eq $native.GpcMember)[0]
$actualMembers=[DqixGraphics]::ReadPac($actualPac.Data)
$ncer=@($actualMembers|Where-Object Name -eq $native.ConsumerNcerMember)[0]
$paletteMember=[ordered]@{Kind='pac';Name=$native.PaletteMember;Index=$native.PaletteMemberIndex;
    Offset=$native.PalettePacDataOffset;StoredLength=$native.PaletteMemberLength;DecodedLength=$native.PaletteMemberLength;SHA256=$native.PaletteMemberSHA256}
$consumerMember=[ordered]@{Kind='pac';Name=$native.ConsumerNcerMember;Index=$ncer.Index;
    Offset=$ncer.DataOffset;StoredLength=$ncer.Data.Length;DecodedLength=$ncer.Data.Length;SHA256=$native.ConsumerNcerMemberSHA256}
$binding=Typed ([ordered]@{
    Id=$native.Id;Engine=$native.Engine;Memory='standard-obj';IndexZero='transparent';Encoding='rgb555-le16';
    ContextBoundary=$native.ContextBoundary;ConsumerEvidenceId='native-caller';EngineEvidenceId='approved-context';PatchEvidenceId='approved-context';
    Palette=@{Id='topmenu-root';SHA256=$native.RootSHA256;Members=@($gpc,$paletteMember)};
    Consumer=@{Kind='ncer-oam';Source=@{Id='topmenu-root';SHA256=$native.RootSHA256;Members=@($gpc,$consumerMember)};
        Cell=$native.ConsumerCell;Part=0;Offset=$native.ConsumerAttr2Offset;Mapping=0};
    Evidence=@(@{Id='native-caller';SourceId='native-consumer';SHA256=(Hash $nativeCalls)},
        @{Id='approved-context';SourceId='context-proof';SHA256=(Hash $contextProof)});
    StoredBankIndex=$native.StoredBankIndex;LogicalBank=$native.LogicalBank;HardwareBank=$native.LogicalBank;
    UploadBase=0;DestinationOffset=$native.DestinationByteOffset;PaletteOffset=$native.PaletteMemberByteOffset;PaletteLength=$native.PaletteByteLength;
    PaletteRangeSHA256=$native.PaletteRangeSHA256;EffectivePaletteSHA256=$native.PaletteRangeSHA256;
    PatchContract='none';RequiredPatchIds=@();Patches=@()
})
$approved=[DqixPaletteContexts]::ComputeBinding($binding)
$verified=[DqixPaletteContexts]::Resolve($binding.Id,[DqixPaletteContexts+Binding[]]@($binding),$approved,$resources)
Assert ($verified.Engine -eq 'main' -and $verified.Bank -eq 7 -and $verified.DestinationOffset -eq 224) 'Actual approved engine/bank differs.'
Assert ($verified.DecodeIndex(0) -eq 0) 'Standard OBJ zero index must remain transparent black.'
$words=$verified.Colors
$words[1]=$words[1] -bxor 31
Assert ($verified.Colors[1] -ne $words[1]) 'Returned palette words must be defensive copies.'
$windata=[IO.File]::ReadAllBytes($windataPath)
Assert ((Hash $windata) -eq $manifest.Entries[0].GraphicsSHA256) 'Actual indexed graphics source changed.'
$tiles=[DqixGraphics]::ReadTiles($windata)
foreach($entry in @($manifest.Entries|Where-Object Family -eq windata3)){
    $pixels=New-Object byte[] 128
    [Array]::Copy($tiles.Pixels,$entry.FirstTile*32,$pixels,0,128)
    $group=New-Object DqixGraphics+Tiles
    $group.Bits=4;$group.Count=4;$group.Width=2;$group.Height=2;$group.Pixels=$pixels
    $image=$verified.RenderTiles($group)
    $png=New-Object Drawing.Bitmap (Join-Path $evidenceRoot $entry.Contexts[0].Png)
    try{
        Assert ($image.Width -eq 16 -and $image.Height -eq 16) 'Actual resolver output geometry differs.'
        for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
            $actual=$image.GetPixel($x,$y);$expected=$png.GetPixel($x,$y)
            Assert ($actual.ToArgb() -eq $expected.ToArgb()) 'Reusable context changed independently verified actual RGBA.'
            $script:actualPixelChecks++
        }}
    }finally{$image.Dispose();$png.Dispose()}
}
Negative 'wrong original root bytes' {
    $wrong=New-Object 'Collections.Generic.Dictionary[string,byte[]]' $resources
    $mutated=[byte[]]$root.Clone();$mutated[$mutated.Length-1]=$mutated[$mutated.Length-1] -bxor 1
    $wrong['topmenu-root']=$mutated
    Resolve $binding $wrong
}
Negative 'wrong logical PCMP bank' {$bad=Clone $binding;$bad.LogicalBank=8;$bad.HardwareBank=8;$bad.DestinationOffset=256;Resolve $bad $resources}
Negative 'wrong stored bank' {$bad=Clone $binding;$bad.StoredBankIndex=8;Resolve $bad $resources}
Negative 'wrong named member with same index' {$bad=Clone $binding;$bad.Palette.Members[1].Name='absent.NCLR';Resolve $bad $resources}
Negative 'wrong member index' {$bad=Clone $binding;$bad.Palette.Members[1].Index=0;Resolve $bad $resources}
Negative 'wrong native consumer field' {$bad=Clone $binding;$bad.Consumer.Offset+=2;Resolve $bad $resources}
Negative 'source range bounds' {$bad=Clone $binding;$bad.PaletteOffset=[int]::MaxValue;Resolve $bad $resources}
Negative 'engine outside approved pin' {$bad=Clone $binding;$bad.Engine='sub';[DqixPaletteContexts]::Resolve($bad.Id,[DqixPaletteContexts+Binding[]]@($bad),$approved,$resources)}
Negative 'unsupported engine' {$bad=Clone $binding;$bad.Engine='texture';Resolve $bad $resources}
Negative 'opaque zero-index claim' {$bad=Clone $binding;$bad.IndexZero='opaque';Resolve $bad $resources}
Negative 'missing patch-state contract' {$bad=Clone $binding;$bad.PatchContract=$null;Resolve $bad $resources}
Negative 'missing patch array' {$bad=Clone $binding;$bad.Patches=$null;Resolve $bad $resources}
Negative 'missing patch evidence' {$bad=Clone $binding;$bad.PatchEvidenceId='absent';Resolve $bad $resources}
Negative 'missing consumer evidence' {$bad=Clone $binding;$bad.ConsumerEvidenceId='absent';Resolve $bad $resources}
Negative 'missing engine evidence' {$bad=Clone $binding;$bad.EngineEvidenceId='absent';Resolve $bad $resources}
Negative 'duplicate evidence identity' {$bad=Clone $binding;$bad.Evidence[1].Id=$bad.Evidence[0].Id;Resolve $bad $resources}
Negative 'wrong palette range fingerprint' {$bad=Clone $binding;$bad.PaletteRangeSHA256=('0'*64);Resolve $bad $resources}
Negative 'wrong effective color fingerprint' {$bad=Clone $binding;$bad.EffectivePaletteSHA256=('0'*64);Resolve $bad $resources}
Negative 'unaligned upload base' {$bad=Clone $binding;$bad.UploadBase=1;Resolve $bad $resources}
Negative 'changed evidence bytes' {
    $wrong=New-Object 'Collections.Generic.Dictionary[string,byte[]]' $resources
    $wrong['native-consumer']=[Text.Encoding]::ASCII.GetBytes('synthetic wrong evidence')
    Resolve $binding $wrong
}
Negative 'ambiguous context identity' {[DqixPaletteContexts]::Resolve($binding.Id,[DqixPaletteContexts+Binding[]]@($binding,$binding),$approved,$resources)}
Negative 'no implicit context selection' {[DqixPaletteContexts]::Resolve($null,[DqixPaletteContexts+Binding[]]@($binding),$approved,$resources)}
Negative 'absent context identity' {[DqixPaletteContexts]::Resolve('absent',[DqixPaletteContexts+Binding[]]@($binding),$approved,$resources)}
function SyntheticPalette([int[]]$Banks) {
    $stream=New-Object IO.MemoryStream
    $writer=New-Object IO.BinaryWriter $stream
    $writer.Write([Text.Encoding]::ASCII.GetBytes('RLCN'));$writer.Write([uint16]0xfeff);$writer.Write([uint16]0x100)
    $writer.Write([uint32]124);$writer.Write([uint16]16);$writer.Write([uint16]2)
    $writer.Write([Text.Encoding]::ASCII.GetBytes('TTLP'));$writer.Write([uint32]88)
    $writer.Write([uint32]3);$writer.Write([uint32]0);$writer.Write([uint32]64);$writer.Write([uint32]16)
    for($i=0;$i -lt 32;$i++){$writer.Write([uint16](($i -band 31) -bor (($i -band 31) -shl 5)))}
    $writer.Write([Text.Encoding]::ASCII.GetBytes('PMCP'));$writer.Write([uint32]20)
    $writer.Write([uint16]2);$writer.Write([uint16]0);$writer.Write([uint32]8)
    foreach($bank in $Banks){$writer.Write([uint16]$bank)}
    $writer.Flush();$bytes=$stream.ToArray();$writer.Dispose();$stream.Dispose()
    return ,$bytes
}
$syntheticPalette=SyntheticPalette @(0,5)
$selector=[byte[]]@(5,0)
$patchWord=[byte[]]@(255,127)
$syntheticEvidence=[Text.Encoding]::ASCII.GetBytes('SYNTHETIC ONLY: explicit sub engine bank-table consumer with one ordered source patch')
$syntheticResources=New-Object 'Collections.Generic.Dictionary[string,byte[]]'
$syntheticResources.Add('palette',$syntheticPalette);$syntheticResources.Add('selector',$selector)
$syntheticResources.Add('patch',$patchWord);$syntheticResources.Add('synthetic-proof',$syntheticEvidence)
$range=New-Object byte[] 32;[Array]::Copy($syntheticPalette,72,$range,0,32)
$effective=[byte[]]$range.Clone();[Array]::Copy($patchWord,0,$effective,6,2)
$synthetic=Typed ([ordered]@{
    Id='synthetic-second-consumer-sub-bank-table';Engine='sub';Memory='standard-obj';IndexZero='transparent';Encoding='rgb555-le16';
    ContextBoundary='Synthetic fixture only; not evidence of another real DQIX consumer';
    ConsumerEvidenceId='fixture';EngineEvidenceId='fixture';PatchEvidenceId='fixture';
    Palette=@{Id='palette';SHA256=(Hash $syntheticPalette);Members=@()};
    Consumer=@{Kind='u16-bank-table';Source=@{Id='selector';SHA256=(Hash $selector);Members=@()};Cell=0;Part=0;Offset=0;Mapping=0};
    Evidence=@(@{Id='fixture';SourceId='synthetic-proof';SHA256=(Hash $syntheticEvidence)});
    StoredBankIndex=1;LogicalBank=5;HardwareBank=5;UploadBase=0;DestinationOffset=160;PaletteOffset=72;PaletteLength=32;
    PaletteRangeSHA256=(Hash $range);EffectivePaletteSHA256=(Hash $effective);
    PatchContract='ordered-source-patches';RequiredPatchIds=@('patch-one');
    Patches=@(@{Id='patch-one';EvidenceId='fixture';RangeSHA256=(Hash $patchWord);
        Source=@{Id='patch';SHA256=(Hash $patchWord);Members=@()};Offset=0;Length=2;FirstColor=3})
})
$second=Resolve $synthetic $syntheticResources
Assert ($second.Engine -eq 'sub' -and $second.Bank -eq 5 -and $second.Colors[3] -eq 32767) 'Synthetic second-consumer ordered patch differs.'
Assert ($second.DecodeIndex(3) -eq [Drawing.Color]::White.ToArgb()) 'Synthetic patched RGB555 conversion differs.'
$explicit=[DqixPaletteContexts]::Resolve($binding.Id,[DqixPaletteContexts+Binding[]]@($synthetic,$binding),$approved,$resources)
Assert ($explicit.Id -eq $binding.Id) 'Explicit context selection must not depend on array ordinal or unresolved other contexts.'
$syntheticPixels=New-Object byte[] 32
for($p=0;$p -lt 32;$p++){$syntheticPixels[$p]=[byte](($p%16) -bor ((($p+1)%16) -shl 4))}
$syntheticTiles=New-Object DqixGraphics+Tiles
$syntheticTiles.Bits=4;$syntheticTiles.Count=1;$syntheticTiles.Width=1;$syntheticTiles.Height=1;$syntheticTiles.Pixels=$syntheticPixels
$syntheticImage=$second.RenderTiles($syntheticTiles)
try{
    for($p=0;$p -lt 64;$p++){
        $index=($syntheticPixels[[int][Math]::Floor($p/2)] -shr (($p%2)*4)) -band 15
        $value=0
        if($index -ne 0){
            $word=[BitConverter]::ToUInt16($effective,$index*2)
            $r=$word -band 31;$g=($word -shr 5) -band 31;$b=($word -shr 10) -band 31
            $value=[Drawing.Color]::FromArgb(255,($r*8+[int][Math]::Floor($r/4)),($g*8+[int][Math]::Floor($g/4)),($b*8+[int][Math]::Floor($b/4))).ToArgb()
        }
        Assert ($syntheticImage.GetPixel(($p%8),[int][Math]::Floor($p/8)).ToArgb() -eq $value) 'Independent synthetic RGBA differs.'
    }
}finally{$syntheticImage.Dispose()}
Negative 'duplicate PCMP map' {
    $bad=Clone $synthetic
    $wrong=New-Object 'Collections.Generic.Dictionary[string,byte[]]' $syntheticResources
    $wrong['palette']=SyntheticPalette @(5,5)
    $bad.Palette.SHA256=Hash $wrong['palette']
    Resolve $bad $wrong
}
Negative 'missing required patch' {$bad=Clone $synthetic;$bad.Patches=[DqixPaletteContexts+Patch[]]@();Resolve $bad $syntheticResources}
Negative 'wrong patch source fingerprint' {$bad=Clone $synthetic;$bad.Patches[0].RangeSHA256=('0'*64);Resolve $bad $syntheticResources}
Negative 'patch source range bounds' {$bad=Clone $synthetic;$bad.Patches[0].Offset=2;Resolve $bad $syntheticResources}
Negative 'patch color range bounds' {$bad=Clone $synthetic;$bad.Patches[0].FirstColor=16;Resolve $bad $syntheticResources}
Negative 'unexpected patch under none contract' {$bad=Clone $synthetic;$bad.PatchContract='none';Resolve $bad $syntheticResources}
Negative 'overlapping patch ranges' {
    $bad=Clone $synthetic;$copy=$serializer.Deserialize($serializer.Serialize($bad.Patches[0]),[DqixPaletteContexts+Patch])
    $copy.Id='patch-two';$bad.Patches=[DqixPaletteContexts+Patch[]]@($bad.Patches[0],$copy)
    $bad.RequiredPatchIds=[string[]]@('patch-one','patch-two');Resolve $bad $syntheticResources
}
Negative 'bank-table consumer mismatch' {
    $bad=Clone $synthetic;$wrong=New-Object 'Collections.Generic.Dictionary[string,byte[]]' $syntheticResources
    $wrong['selector']=[byte[]]@(6,0);$bad.Consumer.Source.SHA256=Hash $wrong['selector'];Resolve $bad $wrong
}
Negative 'bank-table field bounds' {$bad=Clone $synthetic;$bad.Consumer.Offset=2;Resolve $bad $syntheticResources}
Negative 'render geometry mismatch' {$bad=New-Object DqixGraphics+Tiles;$bad.Bits=4;$bad.Count=1;$bad.Width=2;$bad.Height=1;$bad.Pixels=New-Object byte[] 32;$second.RenderTiles($bad)}
$binding.Engine='sub';$binding.Id='mutated-after-resolve'
Assert ($verified.Engine -eq 'main' -and $verified.Id -eq $native.Id) 'Verified context retained mutable caller binding state.'
$hashes=@()
foreach($path in ($protected.Keys|Sort-Object)){
    $after=(Get-FileHash $path -Algorithm SHA256).Hash
    Assert ($after -eq $protected[$path]) 'Resolver test changed a protected original/approved artifact.'
    $hashes += [pscustomobject]@{Path=$path;Before=$protected[$path];After=$after;Unchanged=$true}
}
$hashes|Export-Csv (Join-Path $output 'protected-hashes.private.csv') -NoTypeInformation
# Serialize the unmodified approved binding again for the producer hook.
$binding.Engine=$native.Engine;$binding.Id=$native.Id
$serializer.Serialize($binding)|Set-Content (Join-Path $output 'main-context-binding.private.json')
$approved|Set-Content (Join-Path $output 'main-context-binding.sha256.private.txt')
@(
    @{Id='topmenu-root';Path=('UNPACKED\data\'+$native.RootPath);SHA256=$native.RootSHA256},
    @{Id='context-proof';Path=($EvidenceRelative+'\palette-binding.private.json');SHA256=(Hash $contextProof)},
    @{Id='native-consumer';Path=($EvidenceRelative+'\native-consumer-instructions.private.csv');SHA256=(Hash $nativeCalls)}
)|ConvertTo-Json|Set-Content (Join-Path $output 'main-context-inputs.private.json')
[ordered]@{Status='passed';Assertions=$script:assertions;NegativeTests=$script:negativeTests;ActualRgbaPixels=$script:actualPixelChecks;
    ActualConsumerContexts=1;ActualPngsUnchanged=13;SyntheticSecondConsumer=$true;SyntheticIndependentPixels=64;
    ProtectedFiles=$hashes.Count;ApprovedMainBindingSHA256=$approved;
    ProducerApi='DqixPaletteContexts.Resolve(explicitId, bindings, independentlyApprovedBindingSHA256, byteResources)';
    RenderApi='verifiedContext.RenderTiles(nativeTiles)';StaticOnly=$true;OriginalProofsChanged=$false;SharedGraphicsChanged=$false}|
    ConvertTo-Json|Set-Content (Join-Path $output 'tests.private.json')
Get-Content (Join-Path $output 'tests.private.json') -Raw
