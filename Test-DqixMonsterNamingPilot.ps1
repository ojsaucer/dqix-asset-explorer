<# Synthetic tests by default. Optional private tests read existing data, never prepare it. #>
[CmdletBinding()]
param([string]$PrivateHistoricalWorkspace,[string]$PrivateHistoricalOccurrences,
      [string]$PrivatePreparedWorkspace,[string]$PrivatePreparedOccurrences,[string]$PrivateSourceCheckout)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Get-DqixMonsterNamingPilot.ps1"
$token=[Threading.CancellationToken]::None
$script:checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw "FAIL: $Message"};$script:checks++}
function Reject([scriptblock]$Action,[string]$Message){$failed=$false;try{& $Action | Out-Null}catch{$failed=$true};Assert $failed $Message}
function U16([byte[]]$b,[int]$p,[int]$n){[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$n),0,$b,$p,2)}
function U32([byte[]]$b,[int]$p,[uint32]$n){[Buffer]::BlockCopy([BitConverter]::GetBytes($n),0,$b,$p,4)}
function Text([byte[]]$b,[int]$p,[string]$s){$a=[Text.Encoding]::ASCII.GetBytes($s);[Buffer]::BlockCopy($a,0,$b,$p,$a.Length)}
function Table {
    $strings=[Text.Encoding]::ASCII.GetBytes("fixture`0unit_a`0fixtures`0")
    $b=[byte[]]::new(60+$strings.Length);U32 $b 0 ([uint32](2 -bor ($strings.Length -shl 12)))
    foreach($p in @(4,32)){U32 $b $p 0;U32 $b ($p+4) 8;U16 $b ($p+8) ($p/28+1);U32 $b ($p+20) 15}
    [Buffer]::BlockCopy($strings,0,$b,60,$strings.Length);return ,$b
}
function NamedNarc {
    # Two explicitly named one-byte files. Synthetic flat Nitro filename table.
    $b=[byte[]]::new(92);Text $b 0 'NARC';U16 $b 4 0xfffe;U16 $b 6 0x100;U32 $b 8 92;U16 $b 12 16;U16 $b 14 3
    Text $b 16 'BTAF';U32 $b 20 28;U16 $b 24 2;U32 $b 28 0;U32 $b 32 1;U32 $b 36 1;U32 $b 40 2
    Text $b 44 'BTNF';U32 $b 48 38;U32 $b 52 8;U16 $b 56 0;U16 $b 58 1
    $b[60]=9;Text $b 61 'unit.cchr';$b[70]=9;Text $b 71 'unit.cmot'
    Text $b 82 'GMIF';U32 $b 86 10;$b[90]=1;$b[91]=2;return ,$b
}
function Dict([byte[]]$b,[int]$p,[int]$n){$b[$p+1]=$n;U16 $b ($p+2) (16+24*$n);U16 $b ($p+4) 8;U16 $b ($p+6) (12+4*$n);U16 $b ($p+12+4*$n) 4;U16 $b ($p+14+4*$n) (4+4*$n)}
function ModelBindings {
    # Authored material dictionary, based on the project's existing synthetic layout tests.
    $b=[byte[]]::new(320);Text $b 0 'BMD0';U16 $b 4 0xfeff;U32 $b 8 320;U16 $b 12 16;U16 $b 14 1;U32 $b 16 20;Text $b 20 'MDL0';U32 $b 24 300
    Dict $b 28 1;U32 $b 48 52;Text $b 52 'model';U32 $b 72 248;U32 $b 80 64;$b[96]=1
    U16 $b 136 48;U16 $b 138 112;Dict $b 140 1;U32 $b 160 156;Text $b 164 'material'
    Dict $b 184 2;U16 $b 208 152;$b[210]=1;U16 $b 212 153;Text $b 216 'texture';Text $b 232 'other'
    Dict $b 248 1;U16 $b 268 154;$b[270]=1;Text $b 272 'palette';return ,$b
}
$flags=[Reflection.BindingFlags]'NonPublic,Static'
function PrivateStatic([string]$Name,[object[]]$Arguments){return ,([DqixMonsterNamingPilot].GetMethod($Name,$flags).Invoke($null,$Arguments))}
$b=Table;$definitions=[DqixMonsterNamingPilot]::ReadDefinitions($b,'USA',$token)
Assert ($definitions.Count -eq 2 -and $definitions[0].ModelName -ceq 'unit_a' -and $definitions[0].DisplayName -ceq 'fixture') 'Synthetic numeric definition decoding'
Assert ($definitions[0].RecordOffset -eq 4 -and $definitions[1].RecordOffset -eq 32) 'Record ranges distinct from IDs'
Reject { [DqixMonsterNamingPilot]::ReadDefinitions([byte[]]@(0),'USA',$token) } 'Truncated header'
Reject { [DqixMonsterNamingPilot]::ReadDefinitions($b,'JPN',$token) } 'Unsupported record stride/region'
$bad=[byte[]]$b.Clone();$bad[3]=$bad[3]-bor 128
Reject { [DqixMonsterNamingPilot]::ReadDefinitions($bad,'USA',$token) } 'Already relocated table'
$bad=[byte[]]$b.Clone();U32 $bad 8 10000
Reject { [DqixMonsterNamingPilot]::ReadDefinitions($bad,'USA',$token) } 'Out-of-pool model offset'
$bad=[byte[]]$b.Clone();$bad[$bad.Length-1]=65
Reject { [DqixMonsterNamingPilot]::ReadDefinitions($bad,'USA',$token) } 'Unterminated string'
$bad=[byte[]]$b.Clone();U16 $bad 40 1
Reject { [DqixMonsterNamingPilot]::ReadDefinitions($bad,'USA',$token) } 'Duplicate numeric IDs'
Reject { [DqixMonsterNamingPilot]::ReadDefinitions([byte[]]$b[0..($b.Length-2)],'USA',$token) } 'Truncated table/string byte count'
$bad=[byte[]]$b.Clone();U32 $bad 4 ([uint32]::MaxValue)
Assert ($null -eq [DqixMonsterNamingPilot]::ReadDefinitions($bad,'USA',$token)[0].DisplayName) 'Missing string sentinel preserved, not guessed'
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
Reject { [DqixMonsterNamingPilot]::ReadDefinitions($b,'USA',$cancel.Token) } 'Cancellation during record parsing'
$narc=NamedNarc;$members=[DqixMonsterNamingPilot]::ReadNamedNarc($narc,$token)
Assert ($members.Count -eq 2 -and $members[0].Name -ceq 'unit.cchr' -and $members[0].Offset -eq 90) 'Actual NARC names and FAT identity'
$bad=[byte[]]$narc.Clone();Text $bad 71 'unit.cchr'
Reject { [DqixMonsterNamingPilot]::ReadNamedNarc($bad,$token) } 'Duplicate exact NARC names'
$bad=[byte[]]$narc.Clone();$bad[60]=137
Reject { [DqixMonsterNamingPilot]::ReadNamedNarc($bad,$token) } 'Unsupported NARC subdirectory'
$bad=[byte[]]$narc.Clone();U32 $bad 40 100
Reject { [DqixMonsterNamingPilot]::ReadNamedNarc($bad,$token) } 'NARC FAT out of range'
Reject { [DqixAssetContainers]::DecodeLz10([byte[]]@(16,4,0,0,128,0,0)) } 'Invalid LZ10 backreference'
$gpc=[byte[]]::new(44);Text $gpc 0 'GPC1';U16 $gpc 4 1;U16 $gpc 6 5;U16 $gpc 8 8;U16 $gpc 10 10;U32 $gpc 16 1
U32 $gpc 24 0;U32 $gpc 28 4;Text $gpc 32 'a.bin'
Reject { [DqixGpcVerifier]::Read($gpc) } 'GPC filename CRC mismatch'
$bindings=PrivateStatic 'Bindings' ([object[]]@(,(ModelBindings)))
Assert ($bindings.Count -eq 1 -and $bindings[0].Reason -eq '') 'Reuses exact static material parser'
$bad=ModelBindings;$bad[214]=1;$bindings=PrivateStatic 'Bindings' ([object[]]@(,$bad))
Assert ($bindings[0].Reason -ceq 'conflicting-material-index-lists') 'Conflicting material lists stay unresolved'
$bad=ModelBindings;$bad[270]=0;$bindings=PrivateStatic 'Bindings' ([object[]]@(,$bad))
Assert ($bindings[0].Reason -ceq 'material-has-no-palette-list-reference') 'Absent palette not inferred'
$bad=ModelBindings;$bad[231]=130;$bindings=PrivateStatic 'Bindings' ([object[]]@(,$bad))
$raw=[byte[]]$bindings[0].TextureNameBytes.Clone();$raw[15]=0
Assert (![DqixTextureEvidence]::RawNameEquals($raw,$bindings[0].TextureNameBytes)) 'All sixteen bytes authoritative, including post-NUL'
$indexPath=Join-Path $PSScriptRoot 'data\reference-index\monster-naming-pilot.sources.json'
$index=[DqixMonsterNamingPilot]::LoadReviewedSourceIndex($indexPath,$token)
Assert ($index.Commit -ceq [DqixMonsterNamingPilot]::Commit -and $index.References[1].BinaryStart -ceq '0x0206ef48') 'Reviewed immutable pin and binary address'
Assert ($index.References[1].SourceStartLine -eq 6 -and $index.References[1].ImmutableUrl.EndsWith('#L6-L12')) 'Source lines separate from binary ranges'

# Synthetic occurrence adapter tests. Reflection seals a test-owned synthetic result;
# production callers cannot obtain trusted proof by setting SourceVerified or public fields.
$work=Join-Path (Join-Path $env:LOCALAPPDATA 'Temp\opencode') ('monster-pilot-synthetic-'+[Guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($work)
function SyntheticOverlay($Check){
    # Authored zero image + reviewed selector strings, NOT executable game code.
    # Last 100 zeros are BLZ encoded using three literals and six distance-three runs.
    $prefix=[byte[]]::new($Check.InitializedBytes-100)
    foreach($s in $Check.Strings){Text $prefix ([int]($s.Address-$Check.Origin)) $s.Value}
    $encoded=[byte[]]@(31,0,0,0,240,0,240,0,240,0,240,0,240,0,128,64,0)
    [Array]::Reverse($encoded)
    $b=[byte[]]::new($prefix.Length+$encoded.Length+8)
    [Buffer]::BlockCopy($prefix,0,$b,0,$prefix.Length);[Buffer]::BlockCopy($encoded,0,$b,$prefix.Length,$encoded.Length)
    $p=$b.Length-8;$b[$p]=25;$b[$p+3]=8;U32 $b ($p+4) 75;return ,$b
}
$overlayRoot=Join-Path $work 'overlay-inputs';$null=[IO.Directory]::CreateDirectory((Join-Path $overlayRoot 'overlay'))
$header=[byte[]]::new(32);Text $header 12 'YDQE';[IO.File]::WriteAllBytes((Join-Path $overlayRoot 'header.bin'),$header)
$y9=[byte[]]::new(26*32)
for($id=0;$id -lt 26;$id++){U32 $y9 ($id*32) $id}
foreach($check in $index.OverlayChecks){
    $p=$check.Id*32;$image=SyntheticOverlay $check
    U32 $y9 $p $check.Id;U32 $y9 ($p+4) $check.Origin;U32 $y9 ($p+8) $check.InitializedBytes;U32 $y9 ($p+28) ([uint32]($image.Length -bor 0x01000000))
    [IO.File]::WriteAllBytes((Join-Path $overlayRoot ('overlay\overlay_{0:D4}.bin' -f $check.Id)),$image)
}
[IO.File]::WriteAllBytes((Join-Path $overlayRoot 'y9.bin'),$y9)
$oi=[DqixMonsterNamingPilot+Inputs]::new();$oi.UnpackedRoot=$overlayRoot
$or=[DqixMonsterNamingPilot+Result]::new()
$null=PrivateStatic 'CheckOverlays' ([object[]]@($or,$oi,$index,$token))
Assert ($or.Chain.Count -eq 9) 'Synthetic header/BLZ overlay mapping and exact address/selector checks'
Assert (!$or.DataChainComplete) 'Selector-compatible synthetic bytes are NOT binary or complete data proof'
$header[30]=1;[IO.File]::WriteAllBytes((Join-Path $overlayRoot 'header.bin'),$header)
Reject { PrivateStatic 'CheckOverlays' ([object[]]@([DqixMonsterNamingPilot+Result]::new(),$oi,$index,$token)) } 'Unsupported ROM revision rejected'
$header[30]=0;[IO.File]::WriteAllBytes((Join-Path $overlayRoot 'header.bin'),$header)
$image=SyntheticOverlay $index.OverlayChecks[0];$image[[int]($index.OverlayChecks[0].Strings[0].Address-$index.OverlayChecks[0].Origin)]=88
[IO.File]::WriteAllBytes((Join-Path $overlayRoot 'overlay\overlay_0025.bin'),$image)
Reject { PrivateStatic 'CheckOverlays' ([object[]]@([DqixMonsterNamingPilot+Result]::new(),$oi,$index,$token)) } 'Selector at reviewed address differs'
U32 $y9 4 1;[IO.File]::WriteAllBytes((Join-Path $overlayRoot 'y9.bin'),$y9)
Reject { PrivateStatic 'CheckOverlays' ([object[]]@([DqixMonsterNamingPilot+Result]::new(),$oi,$index,$token)) } 'Overlay origin mismatch rejected'
$leaf=[byte[]]@(1,2,3,4);[IO.File]::WriteAllBytes((Join-Path $work 'leaf.bin'),$leaf)
$r=[DqixMonsterNamingPilot+Result]::new();$r.ProofId='synthetic-proof';$r.ContextId='synthetic-context'
$instanceFlags=[Reflection.BindingFlags]'NonPublic,Instance'
function SetInternal($Object,[string]$Name,$Value){$Object.GetType().GetField($Name,$instanceFlags).SetValue($Object,$Value)}
SetInternal $r Workspace $work;SetInternal $r Leaf $leaf;SetInternal $r LeafHash ([DqixGpcVerifier]::Hash($leaf))
$mat=[DqixMonsterNamingPilot+Material]::new();$mat.Id='synthetic-material';$mat.TextureNameBytes=[byte[]]::new(16);Text $mat.TextureNameBytes 0 'tex';$mat.PaletteNameBytes=[byte[]]::new(16);Text $mat.PaletteNameBytes 0 'pal'
$mat.Width=8;$mat.Height=8;$mat.PixelOffset=1;$mat.PixelLength=2;$mat.ExtraOffset=-1;$mat.PaletteOffset=3;$mat.DSFormat=3;$r.Materials.Add($mat)
SetInternal $r Seal (PrivateStatic 'Seal' ([object[]]@($r)))
$md=@{SchemaVersion=1;Kind='nitro-texture';DecodedSHA256=[DqixGpcVerifier]::Hash($leaf);SourceSHA256=[DqixGpcVerifier]::Hash($leaf);DecodedRelativePath='leaf.bin';PaletteDecodedRelativePath='leaf.bin';Bindings='leaf.bin #material:0';TextureEntryIndex=0;PaletteEntryIndex=0;TextureNameBytes=[Convert]::ToBase64String($mat.TextureNameBytes);PaletteNameBytes=[Convert]::ToBase64String($mat.PaletteNameBytes);TextureBlockOffset=0;PixelOffset=1;PixelLength=2;ExtraOffset=-1;ExtraLength=0;PaletteOffset=3;Width=8;Height=8;DSFormat=3;TextureParameters=0}
function Row($Metadata,[string]$Id='synthetic-asset'){$d=[Collections.Generic.Dictionary[string,string]]::new();$d.Add('AssetId',$Id);$d.Add('SourceSHA256',[DqixGpcVerifier]::Hash($leaf));$d.Add('ReplacementMetadata',($Metadata|ConvertTo-Json -Compress));return ,$d}
$get=[Func[Collections.Generic.Dictionary[string,string],string,string]]{param($row,$key) $row[$key]}
$resolve=[DqixMonsterNamingPilot].GetMethod('ResolveAssets').MakeGenericMethod([Collections.Generic.Dictionary[string,string]])
function ResolveRows($Rows){$list=[Collections.Generic.List[Collections.Generic.Dictionary[string,string]]]::new();foreach($row in $Rows){$list.Add($row)};return $resolve.Invoke($null,[object[]]@($r,$list,$get,$token))}
$row=Row $md;$match=ResolveRows @($row)
Assert ($match[0].Status -ceq 'Exact' -and $match[0].AssetId -ceq 'synthetic-asset') 'Exact native occurrence adapter'
$match=ResolveRows @($row,$row)
Assert ($match[0].Status -ceq 'Ambiguous' -and !$match[0].AssetId) 'Duplicate exact occurrence cannot choose a winner'
$different=$md.Clone();$different.DecodedSHA256=('0'*64);$match=ResolveRows @((Row $different 'unit_a_f'))
Assert ($match[0].Status -ceq 'Unresolved') 'Variant display labels do not join different leaves'
$different=$md.Clone();$different.PixelOffset=2;$match=ResolveRows @((Row $different))
Assert ($match[0].Status -ceq 'Unresolved') 'Wrong native coordinate rejected'
$different=$md.Clone();$raw=[byte[]]$mat.TextureNameBytes.Clone();$raw[15]=1;$different.TextureNameBytes=[Convert]::ToBase64String($raw);$match=ResolveRows @((Row $different))
Assert ($match[0].Status -ceq 'Unresolved') 'Display-equal post-NUL native name rejected'
$different=$md.Clone();$different.DecodedRelativePath='..\leaf.bin';$match=ResolveRows @((Row $different))
Assert ($match[0].Status -ceq 'Unresolved') 'Catalog traversal rejected'
[IO.File]::WriteAllBytes((Join-Path $work 'leaf.bin'),[byte[]]@(4,3,2,1))
Reject { ResolveRows @($row) } 'Previously bound native leaf changed; stale proof rejected'
[IO.File]::WriteAllBytes((Join-Path $work 'leaf.bin'),$leaf)
$r.Materials[0].Width=16
Reject { [DqixMonsterNamingPilot]::Revalidate($r,$token) } 'Modified proof seal rejected'
$r.Materials[0].Width=8
Reject { [DqixMonsterNamingPilot]::Revalidate([DqixMonsterNamingPilot+Result]::new(),$token) } 'Caller-created result is not a valid proof'
$alteredIndex=Join-Path $work 'altered-index.json';[IO.File]::WriteAllText($alteredIndex,([IO.File]::ReadAllText($indexPath)+' '))
Reject { [DqixMonsterNamingPilot]::LoadReviewedSourceIndex($alteredIndex,$token) } 'Unreviewed source-index bytes rejected'
$crlfIndex=Join-Path $work 'crlf-index.json';[IO.File]::WriteAllText($crlfIndex,([IO.File]::ReadAllText($indexPath).Replace("`r`n","`n").Replace("`n","`r`n")))
Assert ([DqixMonsterNamingPilot]::LoadReviewedSourceIndex($crlfIndex,$token).Commit -ceq [DqixMonsterNamingPilot]::Commit) 'Reviewed source manifest is portable across Git newline conversion'
if($PrivateSourceCheckout){[DqixMonsterNamingPilot]::ValidateSourceFiles($indexPath,$PrivateSourceCheckout,$token);Assert $true 'Private source/symbol/delink audit'}

$privateResults=[Collections.Generic.List[object]]::new()
foreach($pair in @(@($PrivateHistoricalWorkspace,$PrivateHistoricalOccurrences),@($PrivatePreparedWorkspace,$PrivatePreparedOccurrences))){
    if(!$pair[0] -and !$pair[1]){continue};if(!$pair[0] -or !$pair[1]){throw 'Specify both private workspace and occurrences path.'}
    $input=[DqixMonsterNamingPilot+Inputs]::new();$input.DataWorkspace=$pair[0];$input.SourceIndexPath=$indexPath;$input.MonsterId=2
    $actual=[DqixMonsterNamingPilot]::Investigate($input,$token)
    $null=Resolve-DqixMonsterPilotCsv $actual $pair[1]
    Assert ($actual.Monster.MonsterId -eq 2 -and $actual.Monster.RecordOffset -eq 32 -and $actual.DataChainComplete) 'Private numeric ID2 source-backed table'
    Assert ($actual.Materials.Count -eq 2 -and $actual.ResolvedAssetIds().Length -eq 2) 'Private actual two exact browser IDs'
    Assert (@($actual.AssetMatches|Where-Object Status -NE 'Exact').Count -eq 0) 'Private no ambiguous or unresolved texture joins'
    $privateResults.Add($actual)
    # Real sibling variant occurrences must not match this model's leaf proof.
    $variant=[Collections.Generic.List[Collections.Generic.Dictionary[string,string]]]::new()
    Import-Csv -LiteralPath $pair[1] | ForEach-Object {
        if($_.SourceTexture -ceq ($actual.Monster.ModelName+'_f_00')){
            $v=[Collections.Generic.Dictionary[string,string]]::new();foreach($key in @('AssetId','ReplacementMetadata','SourceSHA256')){$v.Add($key,[string]$_.$key)};$variant.Add($v)
        }
    }
    Assert ($variant.Count -gt 0) 'Private actual sibling variant present for negative test'
    $none=$resolve.Invoke($null,[object[]]@($actual,$variant,$get,$token))
    Assert (@($none|Where-Object Status -EQ 'Exact').Count -eq 0) 'Private sibling variant never fuzzy-joined'
    $duplicates=[Collections.Generic.List[Collections.Generic.Dictionary[string,string]]]::new()
    $leafHash=$actual.Chain[$actual.Chain.Count-1].DecodedSHA256
    Import-Csv -LiteralPath $pair[1] | ForEach-Object {
        if($duplicates.Count -eq 0 -and $_.ReplacementMetadata.IndexOf($leafHash,[StringComparison]::OrdinalIgnoreCase) -ge 0){
            $v=[Collections.Generic.Dictionary[string,string]]::new();foreach($key in @('AssetId','ReplacementMetadata','SourceSHA256')){$v.Add($key,[string]$_.$key)};$duplicates.Add($v);$duplicates.Add($v)
        }
    }
    $ambiguous=$resolve.Invoke($null,[object[]]@($actual,$duplicates,$get,$token))
    Assert (@($ambiguous|Where-Object Status -EQ 'Ambiguous').Count -eq 1) 'Private duplicate exact occurrence is explicitly ambiguous'
    $actual.Monster.ModelName += '_tampered'
    Reject { [DqixMonsterNamingPilot]::Revalidate($actual,$token) } 'Private stale/modified proof rejected'
    $actual.Monster.ModelName=$actual.Monster.ModelName.Substring(0,$actual.Monster.ModelName.Length-9)
    $null=Resolve-DqixMonsterPilotCsv $actual $pair[1]
}
if($privateResults.Count -eq 2){
    Assert ($privateResults[0].ProofId -ceq $privateResults[1].ProofId) 'Private historical/prepared share stable proof identity'
    Assert (($privateResults[0].ResolvedAssetIds() -join '|') -ceq ($privateResults[1].ResolvedAssetIds() -join '|')) 'Private historical/prepared same exact asset IDs'
}
Write-Host "$script:checks monster naming pilot checks passed. Synthetic fixtures retained: $work"
