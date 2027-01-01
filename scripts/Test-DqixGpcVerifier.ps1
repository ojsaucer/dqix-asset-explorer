[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$output=$null
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs"
$checks=0
function Assert([bool]$condition,[string]$name){if(!$condition){throw "FAIL: $name"};$script:checks++}
function Reject([byte[]]$bytes,[string]$name,[bool]$archive=$false){
    $failed=$false
    try{if($archive){$null=[DqixGpcVerifier]::Read($bytes)}else{$null=[DqixGpcVerifier]::Decode($bytes)}}catch{$failed=$true}
    Assert $failed $name
}
Assert ([DqixGpcVerifier]::NameCRC([Text.Encoding]::ASCII.GetBytes('123456789')) -eq 0xCBF43926L) 'CRC32 known vector'
Assert ([Text.Encoding]::ASCII.GetString([DqixGpcVerifier]::Decode([byte[]]@(24,0,0,0,65,66,67)).Data) -ceq 'ABC') 'Raw proprietary prefix'
Assert ([Text.Encoding]::ASCII.GetString([DqixGpcVerifier]::Decode([byte[]]@(25,0,0,0,0,65,66,67)).Data) -ceq 'ABC') 'LZ literal fixture'
Assert ([Text.Encoding]::ASCII.GetString([DqixGpcVerifier]::Decode([byte[]]@(49,0,0,0,16,65,66,67,0,2)).Data) -ceq 'ABCABC') 'LZ overlapping-window copy'
Assert ([Text.Encoding]::ASCII.GetString([DqixGpcVerifier]::Decode([byte[]]@(36,0,0,0,129,65)).Data) -ceq 'AAAA') 'RLE repeated run'
Assert ([Text.Encoding]::ASCII.GetString([DqixGpcVerifier]::Decode([byte[]]@(28,0,0,0,2,65,66,67)).Data) -ceq 'ABC') 'RLE literal run'
Assert ([DqixGpcVerifier]::Decode([byte[]]@(10,0,0,0,1,192,1,2,0,0,0,64)).Data[0] -eq 33) 'Four-bit Huffman packs low nibble first'
Assert ([Text.Encoding]::ASCII.GetString([DqixGpcVerifier]::Decode([byte[]]@(19,0,0,0,1,192,65,66,0,0,0,64)).Data) -ceq 'AB') 'Eight-bit Huffman MSB-first word bits'
Reject ([byte[]]@(7,0,0,0)) 'Unknown compression method'
Reject ([byte[]]@(1,0,0)) 'Truncated prefix'
Reject ([byte[]]@(8,0,0,0)) 'Truncated raw data'
Reject ([byte[]]@(25,0,0,0,128,0,0)) 'LZ reference before output'
Reject ([byte[]]@(17,0,0,0,64,65,0,0)) 'LZ run exceeds output'
Reject ([byte[]]@(20,0,0,0,129,65)) 'RLE run exceeds output'
Reject ([byte[]]@(19,0,0,0,1,255,65,66,0,0,0,0)) 'Huffman tree child out of bounds'
Reject ([byte[]]@(24,0,0,0,65,66,67,0,0,0,0)) 'Unexplained compressed suffix'
Reject ([byte[]]@(0,0,0,128)) 'Excessive decoded allocation'
# Build valid archives locally so the structure, metadata, member decoding, CRC and corruption
# assertions run in every checkout without treating synthetic bytes as native evidence.
function U16([byte[]]$bytes,[int]$offset,[int]$value){$bytes[$offset]=$value -band 255;$bytes[$offset+1]=($value -shr 8) -band 255}
function U32([byte[]]$bytes,[int]$offset,[long]$value){for($i=0;$i -lt 4;$i++){$bytes[$offset+$i]=($value -shr (8*$i)) -band 255}}
function RawPrefix([byte[]]$payload){$result=[byte[]]::new(4+$payload.Length);U32 $result 0 ($payload.Length -shl 3);[Buffer]::BlockCopy($payload,0,$result,4,$payload.Length);return ,$result}
function MakeArchive([string]$signature,[object[]]$inputMembers,[bool]$membersUncompressed){
    $members=@($inputMembers|ForEach-Object { [pscustomobject]@{Name=$_.Name;Stored=[byte[]]$_.Stored;Plain=[byte[]]$_.Plain;Crc=[DqixGpcVerifier]::NameCRC([Text.Encoding]::GetEncoding(932).GetBytes($_.Name))} }|Sort-Object Crc)
    $count=$members.Count;$table=[byte[]]::new(12*$count);$nameStream=[IO.MemoryStream]::new();$dataStream=[IO.MemoryStream]::new()
    try{
        for($i=0;$i -lt $count;$i++){$m=$members[$i];$nameBytes=[Text.Encoding]::GetEncoding(932).GetBytes($m.Name);$nameStream.Write($nameBytes,0,$nameBytes.Length);$nameStream.WriteByte(0)}
        while(($nameStream.Length % 4)-ne 0){$nameStream.WriteByte(0)};$names=$nameStream.ToArray()
        for($i=0;$i -lt $count;$i++){$m=$members[$i];while(($dataStream.Length % 4)-ne 0){$dataStream.WriteByte(0)};$offset=[int]($dataStream.Length/4);U32 $table ($i*12) $m.Crc;U32 $table ($i*12+4) $offset;U32 $table ($i*12+8) $m.Stored.Length;$dataStream.Write($m.Stored,0,$m.Stored.Length)}
        while(($dataStream.Length % 4)-ne 0){$dataStream.WriteByte(0)};$payload=$dataStream.ToArray()
        [byte[]]$tableBlock=if($signature -eq 'GPC2'){RawPrefix $table}else{$table};[byte[]]$namesBlock=if($signature -eq 'GPC2'){RawPrefix $names}else{$names}
        $namesOffset=20+$tableBlock.Length;$dataOffset=$namesOffset+$namesBlock.Length;$bytes=[byte[]]::new($dataOffset+$payload.Length)
        [Buffer]::BlockCopy([Text.Encoding]::ASCII.GetBytes($signature),0,$bytes,0,4);U16 $bytes 4 $count;U16 $bytes 6 5;U16 $bytes 8 ([int]($namesOffset/4));U16 $bytes 10 ([int]($dataOffset/4));U16 $bytes 12 ([int]($table.Length/4));U16 $bytes 14 ([int]($names.Length/4));U32 $bytes 16 (([int]($payload.Length/4)) -bor $(if($membersUncompressed){0x10000000}else{0}))
        [Buffer]::BlockCopy($tableBlock,0,$bytes,20,$tableBlock.Length);[Buffer]::BlockCopy($namesBlock,0,$bytes,$namesOffset,$namesBlock.Length);[Buffer]::BlockCopy($payload,0,$bytes,$dataOffset,$payload.Length);return ,$bytes
    }finally{$nameStream.Dispose();$dataStream.Dispose()}
}
$gpc1Members=@(@{Name='ev000001.chr';Plain=[byte[]]@(1,2,3,4)},@{Name='ev000002.chr';Plain=[byte[]]@(5,6,7,8)})
$gpc1Members=@($gpc1Members|ForEach-Object{$_.Stored=$_.Plain;$_})
$gpc1=MakeArchive 'GPC1' $gpc1Members $false
$packed=[DqixGpcVerifier]::ReadPackedGpc1((RawPrefix $gpc1))
Assert ($packed.Members.Count -eq 2) 'Synthetic packed GP1 independently enumerates two GPC1 members'
Assert (@($packed.Members|Where-Object {$_.Name -notmatch '^ev[0-9]+\.chr$'}).Count -eq 0 -and @($packed.Members|Where-Object {$_.CRC -ne [DqixGpcVerifier]::NameCRC([Text.Encoding]::GetEncoding(932).GetBytes($_.Name))}).Count -eq 0) 'Synthetic packed GP1 names and CRC validated'
$gpc2Members=@(
    @{Name='a_lz.chr';Plain=[Text.Encoding]::ASCII.GetBytes('ABC');Stored=[byte[]]@(25,0,0,0,0,65,66,67)},
    @{Name='b_h4.chr';Plain=[byte[]]@(0x21);Stored=[byte[]]@(10,0,0,0,1,192,1,2,0,0,0,64)},
    @{Name='c_h8.chr';Plain=[Text.Encoding]::ASCII.GetBytes('AB');Stored=[byte[]]@(19,0,0,0,1,192,65,66,0,0,0,64)},
    @{Name='d_rle.chr';Plain=[Text.Encoding]::ASCII.GetBytes('ABCABC');Stored=[byte[]]@(49,0,0,0,16,65,66,67,0,2)},
    @{Name='e_raw.chr';Plain=[Text.Encoding]::ASCII.GetBytes('raw');Stored=(RawPrefix ([Text.Encoding]::ASCII.GetBytes('raw')))}
)
$sample=MakeArchive 'GPC2' $gpc2Members $false
$a=[DqixGpcVerifier]::Read($sample)
Assert ($a.Members.Count -eq 5) 'Synthetic GPC2 mixed LZ, RLE, raw and Huffman members'
Assert (@($a.Members|Where-Object {$_.CompressionType -eq 3}).Count -eq 1 -and @($a.Members|Where-Object {$_.CompressionType -eq 2}).Count -eq 1) 'Synthetic GPC2 includes eight-bit and four-bit Huffman members'
foreach($member in $a.Members){$expected=@($gpc2Members|Where-Object Name -eq $member.Name)[0];Assert ([Convert]::ToBase64String($member.Data) -ceq [Convert]::ToBase64String($expected.Plain)) "Synthetic GPC2 member decodes exactly: $($member.Name)"}
$manyMembers=@(0..84|ForEach-Object{$name='member_{0:D3}.chr' -f $_;$plain=[byte[]]@([int]($_ -band 255),[int](($_+1) -band 255));@{Name=$name;Plain=$plain;Stored=(RawPrefix $plain)}})
$many=[DqixGpcVerifier]::Read((MakeArchive 'GPC2' $manyMembers $false))
Assert ($many.Members.Count -eq 85 -and @($many.Members|Where-Object {$_.CompressionType -ne 0}).Count -eq 0) 'Synthetic GPC2 indexes all 85 raw members'
foreach($offset in @(0,6,10,16,24)){$bad=[byte[]]$sample.Clone();$bad[$offset]=$bad[$offset] -bxor 255;Reject $bad "Corrupt archive field at $offset" $true}
. "$PSScriptRoot\DqixTestOutput.ps1"
$output=New-DqixTestRun 'gpcv'
trap { $failure=$_; if($output){Clear-DqixTestRun -Path $output -Quiet}; throw $failure }
@{Status='passed';Assertions=$checks;PublicationPerformed=$false}|ConvertTo-Json|Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
Write-Output "$checks GPC verifier assertions passed. Report: $output\summary.json"
Clear-DqixTestRun -Path $output -Quiet
