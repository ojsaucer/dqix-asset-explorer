[CmdletBinding()]
param([string]$TestRoot, [string]$RomRoot, [string]$ReferencePackage)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (!$TestRoot) { $TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\fm-'+[guid]::NewGuid().ToString('N').Substring(0,8)) }
if (Test-Path -LiteralPath $TestRoot) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($TestRoot)
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixFontMaskExtractor.cs"
$script:checks=0
function Check([bool]$ok,[string]$why) { if(!$ok){throw "FAIL: $why"}; $script:checks++; Write-Host "PASS: $why" }
function Reject([scriptblock]$action,[string]$why) { $rejected=$false;try{& $action}catch{$rejected=$true};Check $rejected $why }
function Put16([byte[]]$b,[int]$p,[int]$v){$b[$p]=[byte]($v-band 255);$b[$p+1]=[byte](($v-shr 8)-band 255)}
function Put32([byte[]]$b,[int]$p,[int]$v){[BitConverter]::GetBytes($v).CopyTo($b,$p)}
# Two glyphs share a bit sheet. First is a three-pixel crop crossing a byte;
# second is metadata-only. One signed spacing delta and duplicate raw keys.
$fi=New-Object byte[] 48
[Text.Encoding]::ASCII.GetBytes("1.1`0").CopyTo($fi,0)
Put32 $fi 4 2;Put32 $fi 8 1;Put32 $fi 12 24;Put32 $fi 16 28;Put32 $fi 20 44
$fi[24]=0;$fi[25]=1;$fi[26]=255
Put32 $fi 28 44;$fi[32]=3;$fi[33]=1;Put16 $fi 34 7
Put32 $fi 36 46;$fi[40]=0;$fi[41]=1;Put16 $fi 42 10
$fi[44]=65;$fi[46]=65
$fd=New-Object byte[] 40
[Text.Encoding]::ASCII.GetBytes("1.0`0").CopyTo($fd,0)
Put16 $fd 4 16;Put16 $fd 6 12;Put32 $fd 8 24;Put32 $fd 12 16
$fd[16]=1;$fd[17]=128
$lib=[DqixFontMaskExtractor+FontMaskLibrary]::new()
[DqixFontMaskExtractor]::ParseProportional($lib,'s7',$fi,$fd)
Check ($lib.Glyphs.Count-eq 2) 'Parse actual fi records'
Check (($lib.Glyphs[0].Occupancy[0..2]-join ',')-eq '1,1,0') 'MSB-first cross-byte sheet crop'
Check ($lib.Glyphs[1].Entry.MetadataOnly -and $lib.Glyphs[1].Occupancy.Length-eq 0) 'Zero width stays metadata only'
Check ($lib.Glyphs[0].Entry.RawKeyHex-eq '41' -and $lib.Glyphs[1].Entry.RawKeyHex-eq '41') 'Duplicate keys preserve separate identities'
Check ($lib.Spacing[0]['Delta']-eq '-1') 'Signed pair adjustment'
$bad=$fi.Clone();Put32 $bad 28 999
Reject { [DqixFontMaskExtractor]::ParseProportional([DqixFontMaskExtractor+FontMaskLibrary]::new(),'s7',$bad,$fd) } 'Out-of-range key rejected'
$bad=$fi.Clone();Put16 $bad 34 65535
Reject { [DqixFontMaskExtractor]::ParseProportional([DqixFontMaskExtractor+FontMaskLibrary]::new(),'s7',$bad,$fd) } 'Negative bit start rejected'
Reject { [DqixFontMaskExtractor]::ParseEight($lib,[byte[]]@(0,1)) } 'Truncated f8 rejected'
$f8=New-Object byte[] 26;Put16 $f8 0 8;$f8[2]=8;$f8[3]=8;Put16 $f8 6 1;Put32 $f8 8 16;Put32 $f8 12 18;$f8[16]=129;$f8[17]=64;$f8[18]=1
[DqixFontMaskExtractor]::ParseEight($lib,$f8)
Check ($lib.Glyphs[2].Entry.RawKeyHex-eq '8140' -and $lib.Glyphs[2].Occupancy[0]-eq 1 -and $lib.Glyphs[2].Occupancy[1]-eq 0) 'f8 key pair and row bits'
# Full synthetic package: source hashes, external manifest pin and tamper refusal.
$pack=Join-Path $TestRoot 'UNPACKED\data\data\pack_lv5';[void][IO.Directory]::CreateDirectory($pack)
foreach($name in [DqixFontMaskExtractor]::FontBankFiles){
    $p=Join-Path $pack $name;[IO.File]::WriteAllBytes($p,[byte[]]@(1,2,3))
    $source=[DqixFontFile]::new();$source.Path='UNPACKED\data\data\pack_lv5\'+$name;$source.SHA256=[DqixFontMaskExtractor]::Hash([IO.File]::ReadAllBytes($p));$lib.Sources.Add($source)
}
$out=Join-Path $TestRoot 'FONT_MASK_LIBRARY';[DqixFontMaskExtractor]::WritePackage($lib,$out)
$pin=[DqixFontLibrary]::Hash((Join-Path $out 'manifest.json'))
$reader=[DqixFontLibrary]::new($TestRoot,$null,$pin)
$image=$reader.ReadNative($lib.Glyphs[0].Entry.Id)
try { Check ($image.GetPixel(0,0).ToArgb()-eq -1 -and $image.GetPixel(2,0).ToArgb()-eq 0) 'Saved PNG is opaque white / transparent black' } finally { $image.Dispose() }
Reject { [DqixFontLibrary]::new($TestRoot,$null) } 'Local package cannot use historical default trust pin'
$originalManifest=[IO.File]::ReadAllText((Join-Path $out 'manifest.json'))
$badManifest=$originalManifest|ConvertFrom-Json;$badManifest.EntryCount++
[IO.File]::WriteAllText((Join-Path $out 'manifest.json'),($badManifest|ConvertTo-Json -Depth 12))
Reject { [DqixFontLibrary]::new($TestRoot,$null,[DqixFontLibrary]::Hash((Join-Path $out 'manifest.json'))) } 'Inconsistent counts rejected even with an explicit pin'
[IO.File]::WriteAllText((Join-Path $out 'manifest.json'),$originalManifest,[Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $out 'INCOMPLETE.txt'),'interrupted')
Reject { [DqixFontLibrary]::new($TestRoot,$null,$pin) } 'Incomplete package refused'
Remove-Item -LiteralPath (Join-Path $out 'INCOMPLETE.txt')
[IO.File]::AppendAllText((Join-Path $pack 'fi_s7.bin'),'x')
Reject { $reader.ReadNative($lib.Glyphs[0].Entry.Id) } 'Changed native source refused'
[IO.File]::WriteAllBytes((Join-Path $pack 'fi_s7.bin'),[byte[]]@(1,2,3))
[IO.File]::AppendAllText((Join-Path $out 'manifest.json'),' ')
Reject { $reader.ReadNative($lib.Glyphs[0].Entry.Id) } 'Changed manifest rejected on read'
Reject { [DqixFontMaskExtractor]::WritePackage($lib,$out) } 'Existing output refused'
if($RomRoot){
    $real=Join-Path $TestRoot 'real';$realPack=Join-Path $real 'UNPACKED\data\data\pack_lv5';[void][IO.Directory]::CreateDirectory($realPack)
    foreach($name in [DqixFontMaskExtractor]::FontBankFiles){Copy-Item -LiteralPath (Join-Path $RomRoot "data\data\pack_lv5\$name") -Destination (Join-Path $realPack $name)}
    $realLib=[DqixFontMaskExtractor]::Extract((Join-Path $real 'UNPACKED'),(Join-Path $real 'FONT_MASK_LIBRARY'))
    [DqixFontMaskExtractor]::WritePackage($realLib,(Join-Path $real 'FONT_MASK_LIBRARY'))
    $realReader=[DqixFontLibrary]::new($real,$null,[DqixFontLibrary]::Hash((Join-Path $real 'FONT_MASK_LIBRARY\manifest.json')))
    Check ($realReader.Manifest.EntryCount-eq 539 -and $realReader.Manifest.PngCount-eq 537 -and $realReader.Manifest.SpacingCount-eq 127) 'Real ROM produces 539 entries / 537 masks / 127 pairs'
    $pixels=0
    foreach($entry in $realReader.Manifest.Entries){
        $a=$realReader.ReadNative($entry.Id);if($null-eq $a){continue}
        try {
            if($ReferencePackage){
                $b=[Drawing.Bitmap]::new((Join-Path $ReferencePackage $entry.Png))
                try {
                    if($a.Width-ne $b.Width -or $a.Height-ne $b.Height){throw 'Reference dimensions differ.'}
                    for($y=0;$y-lt $a.Height;$y++){for($x=0;$x-lt $a.Width;$x++){if($a.GetPixel($x,$y).ToArgb()-ne $b.GetPixel($x,$y).ToArgb()){throw "Reference pixel differs: $($entry.Id) ($x,$y)"};$pixels++}}
                } finally {$b.Dispose()}
            }
        } finally {$a.Dispose()}
    }
    Check $true "Real package all images verified; independent reference pixels compared: $pixels"
    $realPin=$realReader.PackageManifestSHA256
    [IO.Directory]::Move($real,($real+'-moved'))
    $moved=[DqixFontLibrary]::new(($real+'-moved'),$null,$realPin)
    $sample=$moved.ReadNative($moved.Manifest.Entries[0].Id);$sample.Dispose()
    Check $true 'Local font package relocates with its relative native sources and unchanged pin'
} elseif($ReferencePackage) {throw 'Reference comparison requires -RomRoot.'}
Write-Host "PASS: $script:checks font decoder/package checks. Evidence: $TestRoot"
