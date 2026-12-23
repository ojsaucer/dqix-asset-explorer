param(
    [string]$LibraryRoot = '',
    [string]$SessionFilesRoot = '',
    [switch]$SyntheticOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownSessionRoot=$false
if ([string]::IsNullOrWhiteSpace($SessionFilesRoot)) { $SessionFilesRoot = Get-DqixTestRoot 'trt'; $ownSessionRoot = $true }
if ([string]::IsNullOrWhiteSpace($LibraryRoot)) { $LibraryRoot = Join-Path (Split-Path -Parent $PSScriptRoot) 'TEXTURE_LIBRARY' }
if (!('DqixTextureRoundTrip' -as [type]) -and (('DqixGraphics' -as [type]) -or ('DqixTextureEvidence' -as [type]))) {
    # In-memory Add-Type assemblies cannot be compiler references. Use an isolated process.
    $arguments=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$PSCommandPath,'-LibraryRoot',$LibraryRoot,'-SessionFilesRoot',$SessionFilesRoot)
    if($SyntheticOnly){$arguments+='-SyntheticOnly'}
    try { & (Join-Path $PSHOME 'powershell.exe') @arguments; $isolatedExit = $LASTEXITCODE }
    finally { if($ownSessionRoot){Clear-DqixTestRun -Path $SessionFilesRoot -Quiet} }
    if($isolatedExit -ne 0){throw "Isolated round-trip tests failed ($isolatedExit)."}
    return
}
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureRoundTrip' -as [type])) {
    Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs","$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixTextureRoundTrip.cs" -ReferencedAssemblies System.Drawing
}
$root = Join-Path $SessionFilesRoot ('roundtrip-tests\run-' + [guid]::NewGuid().ToString('N'))
trap { $failure=$_; if($ownSessionRoot){Clear-DqixTestRun -Path $SessionFilesRoot -Quiet}; throw $failure }
$null = New-Item -ItemType Directory -Path $root
$proofs = [Collections.Generic.List[object]]::new()
$negatives = [Collections.Generic.List[object]]::new()
$chains = [Collections.Generic.List[object]]::new()
$script:assertions = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "Assertion failed: $Message" }
    $script:assertions++
}
function Reject([string]$Name, [scriptblock]$Action, [string]$Expected) {
    $caught = $false
    try { & $Action } catch {
        $caught = $true
        Assert ($_.Exception.ToString() -match $Expected) "$Name error is explicit: $($_.Exception.Message)"
        $negatives.Add([pscustomobject]@{ Name=$Name; Passed=$true; Error=$_.Exception.Message })
    }
    Assert $caught "$Name must fail"
}
function U16([byte[]]$B, [int]$O, [int]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$V),0,$B,$O,2) }
function U32([byte[]]$B, [int]$O, [uint32]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes($V),0,$B,$O,4) }
function Text([byte[]]$B, [int]$O, [string]$V) {
    $vbytes = [Text.Encoding]::ASCII.GetBytes($V)
    [Buffer]::BlockCopy($vbytes,0,$B,$O,$vbytes.Length)
}
function Save([string]$Name, [byte[]]$B) { $p=Join-Path $root $Name; [IO.File]::WriteAllBytes($p,$B); return $p }
function PaletteBytes([int]$Count) {
    $b = [byte[]]::new($Count*2)
    U16 $b 2 31; U16 $b 4 (31 -shl 5); U16 $b 6 (31 -shl 10)
    return ,$b
}
function NitroFixture([int]$Format) {
    $len = if ($Format -in 2,5) {16} elseif ($Format -eq 3) {32} else {64}
    $extra = if ($Format -eq 5) {8} else {0}
    $texlen = 144+$len+$extra+512
    $b=[byte[]]::new(20+$texlen)
    Text $b 0 'BTX0'; U32 $b 8 $b.Length; U16 $b 12 16; U16 $b 14 1; U32 $b 16 20
    Text $b 20 'TEX0'; U32 $b 24 $texlen
    U16 $b 34 60; U32 $b 40 144; U32 $b 56 144; U32 $b 60 (144+$len)
    U16 $b 68 64; U32 $b 72 104; U32 $b 76 (144+$len+$extra)
    $b[81]=1; U16 $b 96 8
    $params=([uint32]$Format -shl 26)
    if ($Format -in 2,3,4) { $params=$params -bor ([uint32]1 -shl 29) }
    U32 $b 100 $params; Text $b 108 'fixture'
    $b[125]=1; U16 $b 140 4; Text $b 148 'colors'
    for ($i=0;$i -lt $len;$i++) { $b[164+$i]=if($Format -eq 2){0x99}elseif($Format -eq 3){0x21}elseif($Format -eq 6){17}else{1} }
    $b[164+$len-1]=0
    $palette=PaletteBytes 256
    U16 $palette 0 0x4210
    [Buffer]::BlockCopy($palette,0,$b,(164+$len+$extra),512)
    return Save "nitro-$Format.btx" $b
}
function SpriteFixture([int]$Version, [int]$WidthShift=0, [int]$HeightShift=0) {
    $bits=if($Version -eq 3){4}else{8}
    $width=8 -shl $WidthShift; $height=8 -shl $HeightShift
    $len=$width*$height*$bits/8; $b=[byte[]]::new(20+$len+4+512+3)
    U16 $b 0 1; U16 $b 2 $Version; U16 $b 4 $width; U16 $b 6 $height; U16 $b 8 1
    U16 $b 16 $WidthShift; U16 $b 18 $HeightShift
    for($i=0;$i -lt $len;$i++) { $b[20+$i]=if($bits -eq 4){0x21}else{1} }
    $b[20+$len-1]=0
    U32 $b (20+$len) 256; [Buffer]::BlockCopy((PaletteBytes 256),0,$b,(24+$len),512)
    $b[$b.Length-1]=0x77
    return Save "sprite-v$Version-$WidthShift-$HeightShift.spr" $b
}
function TilesFixture([int]$Bits, [bool]$Nitro) {
    $len=4*$Bits*8
    $o=if($Nitro){48}else{16}; $b=[byte[]]::new($o+$len)
    if($Nitro) {
        Text $b 0 'RGCN'; U16 $b 4 0xfeff; U16 $b 6 0x100; U32 $b 8 $b.Length; U16 $b 12 16; U16 $b 14 1
        Text $b 16 'RAHC'; U32 $b 20 (32+$len); U16 $b 24 2; U16 $b 26 2
        U32 $b 28 $(if($Bits -eq 4){3}else{4}); U32 $b 40 $len; U32 $b 44 24
    } else {
        Text $b 0 'CHAR'; U16 $b 4 4; U16 $b 6 2; U16 $b 8 2
        U16 $b 10 $(if($Bits -eq 4){0x7c00}else{0x7c01}); U32 $b 12 $len
    }
    for($i=0;$i -lt $len;$i++) { $b[$o+$i]=if($Bits -eq 4){0x21}else{1} }
    $b[$o+$len-1]=0
    $colors=1 -shl $Bits
    if($Nitro) {
        $p=[byte[]]::new(40+$colors*2)
        Text $p 0 'RLCN'; U16 $p 4 0xfeff; U16 $p 6 0x100; U32 $p 8 $p.Length; U16 $p 12 16; U16 $p 14 1
        Text $p 16 'TTLP'; U32 $p 20 (24+$colors*2); U32 $p 24 $(if($Bits -eq 4){3}else{4})
        U32 $p 32 ($colors*2); U32 $p 36 16; [Buffer]::BlockCopy((PaletteBytes $colors),0,$p,40,$colors*2)
    } else {
        $p=[byte[]]::new(12+$colors*2); Text $p 0 'PALT'; U32 $p 8 ($colors*2)
        [Buffer]::BlockCopy((PaletteBytes $colors),0,$p,12,$colors*2)
    }
    $name="tiles-$Bits-$Nitro"
    return [pscustomobject]@{ Source=(Save "$name.bin" $b); Palette=(Save "$name.pal" $p) }
}
function Prove($Metadata, [string]$Name, [string]$LibraryPng='') {
    $png=Join-Path $root "$Name-input.png"; $edited=Join-Path $root "$Name-edited.png"
    $bm=[DqixTextureRoundTrip]::Decode($Metadata)
    try {
        if ($LibraryPng) {
            $library=[Drawing.Bitmap]::new($LibraryPng)
            try { Assert ([DqixTextureRoundTrip]::PixelsEqual($bm,$library)) "$Name actual library PNG equals existing decoder" }
            finally { $library.Dispose() }
            Copy-Item -LiteralPath $LibraryPng -Destination $png
        } else { $bm.Save($png,[Drawing.Imaging.ImageFormat]::Png) }
        $proof=[DqixTextureRoundTrip]::EncodePng($Metadata,$png,(Join-Path $root "$Name-identity.bin"))
        Assert ($proof.PixelExact -and $proof.PaletteExact -and $proof.SourceUnchanged -and $proof.UnrelatedBytesUnchanged) "$Name identity invariants"
        Assert ($proof.ChangedBytes -eq 0) "$Name identity preserves duplicate-index choices"
        $proofs.Add([pscustomobject]@{ Name=$Name; Mode='identity'; Proof=$proof; Metadata=$Metadata })
        $first=$bm.GetPixel(0,0); $replacement=$null
        for($y=0;$y -lt $bm.Height -and $null -eq $replacement;$y++) {
            for($x=0;$x -lt $bm.Width;$x++) {
                $c=$bm.GetPixel($x,$y)
                if($c.ToArgb() -ne $first.ToArgb()) { $replacement=$c; break }
            }
        }
        if($null -eq $replacement) {
            if($Metadata.Kind -eq 'nitro-texture') {
                $r=[DqixTextureEvidence]::Read($Metadata.SourcePath)
                $t=$r.Textures[$Metadata.TextureIndex]; $original=$t.Data[0]
                $t.Data[0]=if($Metadata.Format -eq 6){249}else{2}
                $probe=[DqixTextureEvidence]::Decode($t,$r.Palettes[$Metadata.PaletteIndex])
                try { $replacement=$probe.GetPixel(0,0) } finally { $probe.Dispose(); $t.Data[0]=$original }
            } else { $replacement=[Drawing.Color]::FromArgb(0) }
        }
        Assert ($replacement.ToArgb() -ne $first.ToArgb()) "$Name has a genuine changed pixel"
        $bm.SetPixel(0,0,$replacement)
        if($Name -like 'synthetic-*') {
            $transparent=$bm.GetPixel($bm.Width-1,$bm.Height-1)
            Assert ($transparent.A -eq 0) "$Name fixture has native index-zero transparency"
            $bm.SetPixel(1,0,$transparent)
        }
        if($Metadata.Kind -eq 'native-tile-sheet') { $bm.SetPixel($bm.Width-1,$bm.Height-1,$replacement) }
        $bm.Save($edited,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $bm.Dispose() }
    $proof=[DqixTextureRoundTrip]::EncodePng($Metadata,$edited,(Join-Path $root "$Name-edited.bin"))
    Assert ($proof.ChangedBytes -gt 0 -and $proof.OutputHash -ne $proof.SourceHashBefore) "$Name changed PNG is really encoded, not copied"
    Assert ($proof.PixelExact -and $proof.PaletteExact -and $proof.SourceUnchanged -and $proof.UnrelatedBytesUnchanged) "$Name edited invariants"
    $proofs.Add([pscustomobject]@{ Name=$Name; Mode='edited'; Proof=$proof; Metadata=$Metadata })
    return $proof
}

$fixtureMetadata=[Collections.Generic.List[object]]::new()
foreach($format in 2,3,4,6) {
    $m=[DqixTextureRoundTrip]::Nitro((NitroFixture $format),0,0)
    $fixtureMetadata.Add($m); $null=Prove $m "synthetic-nitro-$format"
}
foreach($v in 3,4) { $null=Prove ([DqixTextureRoundTrip]::SpritePart((SpriteFixture $v),0,0)) "synthetic-spr-$v" }
foreach($heightShift in 3,4) {
    $wideFixture=[DqixTextureRoundTrip]::SpritePart((SpriteFixture 4 5 $heightShift),0,0)
    Assert ($wideFixture.Width -eq 256 -and $wideFixture.Height -eq (8 -shl $heightShift)) 'Wide synthetic SPR retains verified native dimensions'
    $null=Prove $wideFixture "synthetic-wide-spr-256x$($wideFixture.Height)"
}
foreach($bits in 4,8) {
    foreach($nitro in $false,$true) {
        $f=TilesFixture $bits $nitro
        $null=Prove ([DqixTextureRoundTrip]::TileSheet($f.Source,$f.Palette,0)) "synthetic-tiles-$bits-$nitro"
    }
}
$m=$fixtureMetadata[0]
$small=[Drawing.Bitmap]::new(7,8)
try { $small.Save((Join-Path $root 'bad-dimensions.png'),[Drawing.Imaging.ImageFormat]::Png) } finally { $small.Dispose() }
Reject 'invalid-PNG-dimensions' { [DqixTextureRoundTrip]::EncodePng($m,(Join-Path $root 'bad-dimensions.png'),(Join-Path $root 'must-not-exist.bin')) } 'dimensions'
$bad=[DqixTextureRoundTrip]::Decode($m)
try { $bad.SetPixel(0,0,[Drawing.Color]::FromArgb(255,1,2,3)); $bad.Save((Join-Path $root 'bad-color.png'),[Drawing.Imaging.ImageFormat]::Png) } finally { $bad.Dispose() }
Reject 'nonrepresentable-RGB' { [DqixTextureRoundTrip]::EncodePng($m,(Join-Path $root 'bad-color.png'),(Join-Path $root 'must-not-exist.bin')) } 'Nonrepresentable'
$bad=[DqixTextureRoundTrip]::Decode($m)
try { $bad.SetPixel(0,0,[Drawing.Color]::FromArgb(127,255,0,0)); $bad.Save((Join-Path $root 'bad-alpha.png'),[Drawing.Imaging.ImageFormat]::Png) } finally { $bad.Dispose() }
Reject 'nonrepresentable-alpha' { [DqixTextureRoundTrip]::EncodePng($m,(Join-Path $root 'bad-alpha.png'),(Join-Path $root 'must-not-exist.bin')) } 'Nonrepresentable'
$bad=[DqixTextureRoundTrip]::Decode($m)
try { $bad.SetPixel(0,0,[Drawing.Color]::FromArgb(0,255,0,0)); $bad.Save((Join-Path $root 'bad-transparent-rgb.png'),[Drawing.Imaging.ImageFormat]::Png) } finally { $bad.Dispose() }
Reject 'nonrepresentable-transparent-RGB' { [DqixTextureRoundTrip]::EncodePng($m,(Join-Path $root 'bad-transparent-rgb.png'),(Join-Path $root 'must-not-exist.bin')) } 'Nonrepresentable'
Reject 'missing-metadata' { [DqixTextureRoundTrip]::EncodePng($null,(Join-Path $root 'bad-color.png'),(Join-Path $root 'must-not-exist.bin')) } 'Missing'
Reject 'missing-palette-metadata' { [DqixTextureRoundTrip]::TileSheet($f.Source,$null,0) } 'Missing'
Reject 'unsupported-format5' { [DqixTextureRoundTrip]::Nitro((NitroFixture 5),0,0) } 'Unsupported.*format 5'
Reject 'original-overwrite' { [DqixTextureRoundTrip]::EncodePng($m,(Join-Path $root 'synthetic-nitro-2-input.png'),$m.SourcePath) } 'overwrite'
$oldWidth=$m.Width; $m.Width=9
Reject 'forged-dimension-metadata' { [DqixTextureRoundTrip]::Decode($m) } 'Invalid dimensions'
$m.Width=$oldWidth
Assert (!(Test-Path -LiteralPath (Join-Path $root 'must-not-exist.bin'))) 'Rejected encodes never write output'

function ProveArchive([string]$Source, [string]$Label, $Range, [byte[]]$Original, [byte[]]$Replacement) {
    $all=[IO.File]::ReadAllBytes($Source)
    $member=[byte[]]::new($Range.Length); [Buffer]::BlockCopy($all,$Range.Offset,$member,0,$member.Length)
    Assert ([DqixTextureRoundTrip]::Hash($member) -eq [DqixTextureRoundTrip]::Hash($Original)) "$Label actual member equals decoded source"
    $output=Join-Path $root "$Label-copy.bin"
    $p=[DqixTextureRoundTrip]::PatchArchive($Source,$output,$Replacement,$Range)
    $copy=[IO.File]::ReadAllBytes($output); $patched=[byte[]]::new($Range.Length)
    [Buffer]::BlockCopy($copy,$Range.Offset,$patched,0,$patched.Length)
    Assert ([DqixTextureRoundTrip]::Hash($patched) -eq [DqixTextureRoundTrip]::Hash($Replacement)) "$Label replacement extracted exactly"
    Assert ($p.SourceUnchanged -and $p.UnrelatedBytesUnchanged -and $p.ChangedBytes -gt 0) "$Label archive/source ranges unchanged"
    $chains.Add([pscustomobject]@{ Name=$Label; Status='verified'; Proof=$p; MemberHash=[DqixTextureRoundTrip]::Hash($patched) })
}
$original=[IO.File]::ReadAllBytes($fixtureMetadata[0].SourcePath)
$replacement=[IO.File]::ReadAllBytes((Join-Path $root 'synthetic-nitro-2-edited.bin'))
$step=([int][Math]::Ceiling((80+$original.Length)/16.0))*16
$pac=[byte[]]::new($step+80); Text $pac 0 'texture.btx'; U32 $pac 64 80; U32 $pac 68 $original.Length; U32 $pac 72 $step
[Buffer]::BlockCopy($original,0,$pac,80,$original.Length)
$pacPath=Save 'synthetic.pac' $pac
ProveArchive $pacPath 'synthetic-pac' ([DqixTextureRoundTrip]::LocatePacMember($pac,'texture.btx')) $original $replacement
$narc=[byte[]]::new(16+20+16+8+$original.Length)
Text $narc 0 'NARC'; U16 $narc 4 0xfffe; U16 $narc 6 0x100; U32 $narc 8 $narc.Length; U16 $narc 12 16; U16 $narc 14 3
Text $narc 16 'BTAF'; U32 $narc 20 20; U16 $narc 24 1; U32 $narc 32 $original.Length
Text $narc 36 'BTNF'; U32 $narc 40 16; U32 $narc 44 4; U16 $narc 50 1
Text $narc 52 'GMIF'; U32 $narc 56 (8+$original.Length); [Buffer]::BlockCopy($original,0,$narc,60,$original.Length)
$narcPath=Save 'synthetic.narc' $narc
ProveArchive $narcPath 'synthetic-narc' ([DqixTextureRoundTrip]::LocateNarcMember($narc,0)) $original $replacement
Reject 'archive-size-mismatch' { [DqixTextureRoundTrip]::PatchArchive($narcPath,(Join-Path $root 'bad-archive.bin'),[byte[]]::new(1),[DqixTextureRoundTrip]::LocateNarcMember($narc,0)) } 'size mismatch'
$lz=[DqixTextureRoundTrip]::EncodeLz10Literal($replacement)
$lzPath=Save 'synthetic-edited.lz10' $lz
Assert ([DqixTextureRoundTrip]::Hash([DqixTextureRoundTrip]::DecodeLz10($lz)) -eq [DqixTextureRoundTrip]::Hash($replacement)) 'LZ10 literal encode/decode exact'
$chains.Add([pscustomobject]@{Name='synthetic-LZ10';Status='verified'; Output=$lzPath; EncodedBytes=$lz.Length; DecodedHash=[DqixTextureRoundTrip]::Hash($replacement)})
Assert ([DqixTextureRoundTrip]::Hash([DqixTextureRoundTrip]::DecodeLz10([byte[]]@(0x10,6,0,0,0x40,65,0x20,0))) -eq [DqixTextureRoundTrip]::Hash([byte[]]@(65,65,65,65,65,65))) 'LZ10 overlapping back-reference decode'
Reject 'invalid-LZ10-backreference' { [DqixTextureRoundTrip]::DecodeLz10([byte[]]@(0x10,3,0,0,0x80,0,0)) } 'back-reference'

if (!$SyntheticOnly) {
    $assets=Import-Csv -LiteralPath (Join-Path $LibraryRoot 'assets.csv')
    $sprite=$assets | Where-Object Kind -eq 'sprite-part' | Select-Object -First 1
    Assert ($null -ne $sprite) 'Current library has SPR part'
    Assert ($sprite.Layout -match 'frame=(\d+); part=(\d+)') 'SPR selector metadata'
    $sm=[DqixTextureRoundTrip]::SpritePart($sprite.SourcePath,[int]$Matches[1],[int]$Matches[2])
    $sp=Prove $sm 'real-spr' (Join-Path $LibraryRoot $sprite.Path.Replace('/','\'))
    $widePath=Join-Path $PSScriptRoot 'TEXTURE_EXPORT\assets\a006350\export\dqa_01_en.spr'
    Assert (Test-Path -LiteralPath $widePath) 'Real decomp-verified wide SPR source exists'
    $wideBytes=[IO.File]::ReadAllBytes($widePath)
    $wideSprite=[DqixGraphics]::ReadSprite($wideBytes)
    Assert ($wideSprite.Version -eq 4 -and $wideSprite.Frames.Count -eq 1 -and $wideSprite.Frames[0].Parts.Count -eq 2) 'Wide dqa_01 SPR has the expected native v4 parts'
    Assert ($wideSprite.TrailingBytes -gt 0) 'Wide SPR retains trailing name-table data'
    $tailOffset=$wideSprite.PaletteOffset
    $originalTail=[byte[]]::new($wideBytes.Length-$tailOffset)
    [Buffer]::BlockCopy($wideBytes,$tailOffset,$originalTail,0,$originalTail.Length)
    foreach($part in 0,1) {
        $wm=[DqixTextureRoundTrip]::SpritePart($widePath,0,$part)
        $expectedHeight=if($part -eq 0){128}else{64}
        Assert ($wm.Width -eq 256 -and $wm.Height -eq $expectedHeight -and $wm.Bits -eq 8) "Real wide SPR part $part preserves native 256x$expectedHeight dimensions"
        $wp=Prove $wm "real-wide-spr-256x$expectedHeight"
        $copy=[IO.File]::ReadAllBytes($wp.OutputPath)
        $copiedTail=[byte[]]::new($originalTail.Length)
        [Buffer]::BlockCopy($copy,$tailOffset,$copiedTail,0,$copiedTail.Length)
        $tailHash=[DqixTextureRoundTrip]::Hash($originalTail)
        $copyTailHash=[DqixTextureRoundTrip]::Hash($copiedTail)
        Assert ($tailHash -eq $copyTailHash) "Wide SPR part $part preserves palette and full trailing/name-table bytes exactly"
        $chains.Add([pscustomobject]@{
            Name="real-wide-SPR-part-$part-trailing-preservation";Status='verified'
            SourcePath=$widePath;Output=$wp.OutputPath;Offset=$tailOffset;Length=$originalTail.Length
            TrailingBytes=$wideSprite.TrailingBytes;OriginalHash=$tailHash;CopyHash=$copyTailHash
        })
    }
    $tiles=$assets | Where-Object Kind -eq 'native-tile-sheet' | Select-Object -First 1
    Assert ($null -ne $tiles -and $tiles.Palette -match '^bank:(\d+)$') 'Current library has original tiles and palette'
    $tm=[DqixTextureRoundTrip]::TileSheet($tiles.SourcePath,$tiles.PalettePath,[int]$Matches[1])
    $tp=Prove $tm 'real-tiles' (Join-Path $LibraryRoot $tiles.Path.Replace('/','\'))
    foreach($format in 2,3,4,6) {
        $entry=$assets | Where-Object { $_.Kind -eq 'nitro-texture' -and $_.Layout -match "DS format $format$" -and $_.SourcePath -eq $_.PalettePath } | Select-Object -First 1
        if($null -eq $entry) { $chains.Add([pscustomobject]@{Name="real-nitro-$format";Status='not-found';Limitation='No local original palette binding for this format.'}); continue }
        $r=[DqixTextureEvidence]::Read($entry.SourcePath)
        $ti=-1; $pi=-1
        for($i=0;$i -lt $r.Textures.Count;$i++) { if($r.Textures[$i].Name -ceq $entry.SourceTexture){ Assert ($ti -eq -1) 'Texture name unambiguous'; $ti=$i } }
        for($i=0;$i -lt $r.Palettes.Count;$i++) { if($r.Palettes[$i].Name -ceq $entry.Palette){ Assert ($pi -eq -1) 'Palette name unambiguous'; $pi=$i } }
        Assert ($ti -ge 0 -and $pi -ge 0) 'Actual Nitro texture and palette metadata found'
        $nm=[DqixTextureRoundTrip]::Nitro($entry.SourcePath,$ti,$pi)
        $np=Prove $nm "real-nitro-$format" (Join-Path $LibraryRoot $entry.Path.Replace('/','\'))
        if($format -eq 3) {
            $archiveSource=($entry.Source -split ' > ')[0]
            $archivePath=Join-Path "$PSScriptRoot\UNPACKED\data" $archiveSource
            $archive=[IO.File]::ReadAllBytes($archivePath)
            if([Text.Encoding]::ASCII.GetString($archive,0,4) -eq 'NARC') {
                $range=$null
                $count=[BitConverter]::ToUInt16($archive,24)
                for($i=0;$i -lt $count;$i++) {
                    $candidate=[DqixTextureRoundTrip]::LocateNarcMember($archive,$i)
                    $memberBytes=[byte[]]::new($candidate.Length)
                    [Buffer]::BlockCopy($archive,$candidate.Offset,$memberBytes,0,$memberBytes.Length)
                    if([DqixTextureRoundTrip]::Hash($memberBytes) -eq $nm.SourceHash) {
                        Assert ($null -eq $range) 'Real NARC source member hash unambiguous'
                        $range=$candidate
                    }
                }
                Assert ($null -ne $range) 'Real NARC contains exact source Nitro resource'
                ProveArchive $archivePath 'real-Nitro-NARC-chain' $range ([IO.File]::ReadAllBytes($nm.SourcePath)) ([IO.File]::ReadAllBytes($np.OutputPath))
            }
        }
    }
    # Trace the native tile's actual top-level PAC from its recorded source, not a fabricated wrapper.
    $topSource=($tiles.Source -split '::')[0]
    $topPath=Join-Path "$PSScriptRoot\UNPACKED\data" $topSource
    if(Test-Path -LiteralPath $topPath) {
        $archive=[IO.File]::ReadAllBytes($topPath)
        $member=($tiles.Source -split '::')[1]
        $range=[DqixTextureRoundTrip]::LocatePacMember($archive,$member)
        ProveArchive $topPath 'real-tile-PAC-chain' $range ([IO.File]::ReadAllBytes($tm.SourcePath)) ([IO.File]::ReadAllBytes($tp.OutputPath))
    } else { $chains.Add([pscustomobject]@{Name='real-tile-PAC-chain';Status='not-available';Limitation="Top-level PAC path unavailable: $topPath"}) }
    $records=Import-Csv -LiteralPath "$PSScriptRoot\TEXTURE_EXPORT\files.csv"
    $realLz=$records | Where-Object { $_.Status -eq 'unresolved' -and $_.Extension -in '.nsbtx','.nsbmd' } | Select-Object -First 32
    $tested=$false
    foreach($record in $realLz) {
        if(!(Test-Path -LiteralPath $record.Path)){continue}
        $b=[IO.File]::ReadAllBytes($record.Path)
        if($b.Length -lt 4 -or $b[0] -ne 0x10){continue}
        try { $decoded=[DqixTextureRoundTrip]::DecodeLz10($b) } catch {continue}
        $beforeHash=[DqixTextureRoundTrip]::FileHash($record.Path)
        $decodedPath=Save 'real-LZ10-decoded.bin' $decoded
        $resource=[DqixTextureEvidence]::Read($decodedPath)
        $ti=-1; $pi=-1
        for($i=0;$i -lt $resource.Textures.Count -and $ti -lt 0;$i++) {
            if($resource.Textures[$i].Format -notin 2,3,4,6){continue}
            for($j=0;$j -lt $resource.Palettes.Count;$j++) {
                if($resource.Palettes[$j].Name -ceq $resource.Textures[$i].Name -or
                    $resource.Palettes[$j].Name -ceq ($resource.Textures[$i].Name + '_pl')) { $ti=$i; $pi=$j; break }
            }
        }
        if($ti -lt 0) {
            Remove-Item -LiteralPath $decodedPath
            continue
        }
        $compressedMetadata=[DqixTextureRoundTrip]::Nitro($decodedPath,$ti,$pi)
        $compressedProof=Prove $compressedMetadata 'real-LZ10-native-PNG-edit'
        $editedBytes=[IO.File]::ReadAllBytes($compressedProof.OutputPath)
        $repacked=[DqixTextureRoundTrip]::EncodeLz10Literal($editedBytes)
        $path=Save 'real-lz10-literal-copy.bin' $repacked
        Assert ([DqixTextureRoundTrip]::Hash([DqixTextureRoundTrip]::DecodeLz10($repacked)) -eq [DqixTextureRoundTrip]::Hash($editedBytes)) 'Real edited LZ10 payload exact after repacking'
        Assert ([DqixTextureRoundTrip]::FileHash($record.Path) -eq $beforeHash) 'Original LZ10 source unchanged'
        $chains.Add([pscustomobject]@{Name='real-LZ10';Status='verified-PNG-edit-and-recompression';Source=$record.Source; SourcePath=$record.Path; SourceHashBefore=$beforeHash;SourceHashAfter=[DqixTextureRoundTrip]::FileHash($record.Path);Output=$path;OriginalBytes=$b.Length;EncodedBytes=$repacked.Length;OriginalDecodedHash=[DqixTextureRoundTrip]::Hash($decoded);EditedDecodedHash=[DqixTextureRoundTrip]::Hash($editedBytes);PaletteSelection='Exact texture/palette name or _pl suffix; no game material-binding claim.';Limitation='Literal output can grow; no variable-size parent archive rebuild or ROM reinsertion.'})
        $tested=$true; break
    }
    if(!$tested){$chains.Add([pscustomobject]@{Name='real-LZ10';Status='not-available';Limitation='No recognized bounded LZ10 stream in sampled manifest records; synthetic codec proof only.'})}
}
$report=[ordered]@{
    SchemaVersion=1; CreatedUtc=[DateTime]::UtcNow.ToString('o'); Status='passed'; Assertions=$script:assertions
    ArtifactDirectory=$root; Capabilities=[DqixTextureRoundTrip]::Capabilities()
    Proofs=$proofs.ToArray(); NegativeTests=$negatives.ToArray(); Chains=$chains.ToArray()
    Limitations=@(
        'Proof is copy-only and palette-preserving; no ROM writes or in-game validation.'
        'Capabilities marked implemented are limited to listed layouts, not all DS resources.'
        'External Nitro palette resources, format 1, format 5 and direct-color format 7 have no encoder in this proof.'
        'NCGR linear/VRAM transfer/display-only dimensions and composited SPR frames are rejected.'
        'RGBA must match decoder output exactly; no quantization, resizing, palette regeneration or alpha approximation.'
        'NARC/PAC only accept equal-length member replacement; compressed literal output may not fit its original member.'
    )
}
$reportPath=Join-Path $root 'report.json'
$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $reportPath -Encoding UTF8
[pscustomobject]@{Status='passed';Assertions=$script:assertions;Proofs=$proofs.Count;Negatives=$negatives.Count;Report=$reportPath}
if($ownSessionRoot){Clear-DqixTestRun -Path $SessionFilesRoot -Quiet}
