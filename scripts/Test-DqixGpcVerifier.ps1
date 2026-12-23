[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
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
# The block below reads the repository's ROM tree. A clean checkout has none, so the synthetic checks
# above still run and the real-file checks are named as skipped.
$realTree = Join-Path $PSScriptRoot 'UNPACKED\data\data\effect\ev99_liner.gp1'
if (!(Test-Path -LiteralPath $realTree)) {
    Write-Output ('SKIP GPC verifier real files: ' + $realTree + ' is not in this checkout. The packed GP1, real GPC2 and corruption cases did not run; the synthetic decoders did.')
}
if (Test-Path -LiteralPath $realTree) {
$packed=@(
    @{Name='ev99_liner';Id='a000001'},
    @{Name='ev99_ship';Id='a000002'}
)
foreach($case in $packed){
    $raw=[IO.File]::ReadAllBytes("$PSScriptRoot\UNPACKED\data\data\effect\$($case.Name).gp1")
    $decoded=[DqixGpcVerifier]::Decode($raw).Data
    $existing=[IO.File]::ReadAllBytes("$PSScriptRoot\TEXTURE_EFFECTS\assets\$($case.Id)\source.gp1.dcmp")
    Assert ([DqixGpcVerifier]::Hash($decoded) -ceq [DqixGpcVerifier]::Hash($existing)) 'Packed GP1 equals preserved decoded bytes'
    $archive=[DqixGpcVerifier]::ReadPackedGpc1($raw)
    Assert ($archive.Members.Count -eq 2) 'Packed GP1 independently enumerates two members'
    Assert (@($archive.Members|Where-Object {$_.Name -notmatch '^ev[0-9]+\.chr$'}).Count -eq 0) 'Packed GP1 names and CRC validated'
}
$sample=[IO.File]::ReadAllBytes("$PSScriptRoot\UNPACKED\data\data\ani\lay_dama.gp2")
$a=[DqixGpcVerifier]::Read($sample)
Assert ($a.Members.Count -eq 5) 'Real GPC2 mixed LZ and Huffman members'
Assert (@($a.Members|Where-Object {$_.CompressionType -eq 3}).Count -gt 0) 'Real eight-bit Huffman member'
$tf=[DqixGpcVerifier]::Read([IO.File]::ReadAllBytes("$PSScriptRoot\UNPACKED\data\data\ani\tf.gp2"))
Assert ($tf.Members.Count -eq 85) 'Real four-bit Huffman metadata'
foreach($offset in @(0,6,10,16,24)){
    $bad=[byte[]]$sample.Clone();$bad[$offset]=$bad[$offset] -bxor 255
    Reject $bad "Corrupt archive field at $offset" $true
}
}
. "$PSScriptRoot\DqixTestOutput.ps1"
$output=New-DqixTestRun 'gpcv'
trap { $failure=$_; Clear-DqixTestRun -Path $output -Quiet; throw $failure }
@{Status='passed';Assertions=$checks;PublicationPerformed=$false}|ConvertTo-Json|Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
Write-Output "$checks GPC verifier assertions passed. Report: $output\summary.json"
Clear-DqixTestRun -Path $output -Quiet
