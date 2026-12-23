[CmdletBinding()]
param([string]$TestRoot,[string]$RomRoot,[string]$ReferencePackage)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$TestRoot){$TestRoot=Join-Path $env:LOCALAPPDATA ('Temp\opencode\rs-'+[guid]::NewGuid().ToString('N').Substring(0,8))}
if(Test-Path -LiteralPath $TestRoot){throw 'Test root must be fresh.'}
[void][IO.Directory]::CreateDirectory($TestRoot)
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths "$PSScriptRoot\..\src\DqixDesktop\Symbols\DqixRomSymbolExtractor.cs"
$script:checks=0
function Check([bool]$ok,[string]$why){if(!$ok){throw "FAIL: $why"};$script:checks++;Write-Host "PASS: $why"}
function Reject([scriptblock]$action,[string]$why){$rejected=$false;try{& $action}catch{$rejected=$true};Check $rejected $why}
Reject {[DqixRomSymbolExtractor]::ReadCells([byte[]]@(1,2,3))} 'Truncated NCER rejected'
Reject {[DqixRomSymbolExtractor]::Build($TestRoot,'..\escape')} 'Escaping package path rejected'
function Put16([byte[]]$b,[int]$p,[int]$v){$b[$p]=[byte]($v-band 255);$b[$p+1]=[byte](($v-shr 8)-band 255)}
function Put32([byte[]]$b,[int]$p,[int]$v){[BitConverter]::GetBytes($v).CopyTo($b,$p)}
$ncer=New-Object byte[] 62
[Text.Encoding]::ASCII.GetBytes('RECN').CopyTo($ncer,0);Put32 $ncer 8 62;Put16 $ncer 12 16;Put16 $ncer 14 1
[Text.Encoding]::ASCII.GetBytes('KBEC').CopyTo($ncer,16);Put32 $ncer 20 46;Put16 $ncer 24 1;Put32 $ncer 28 24;Put32 $ncer 32 2
Put16 $ncer 48 1;Put16 $ncer 56 255;Put16 $ncer 58 16895
$parsed=[DqixRomSymbolExtractor]::ReadCells($ncer)
Check ($parsed.Length-eq 1 -and $parsed[0].X-eq -1 -and $parsed[0].Y-eq -1 -and $parsed[0].Width-eq 16 -and $parsed[0].Height-eq 16) 'NCER signed origin and native OAM geometry'
$bad=$ncer.Clone();Put32 $bad 32 1
Reject {[DqixRomSymbolExtractor]::ReadCells($bad)} 'Unsupported cell mapping rejected'
$bad=$ncer.Clone();Put16 $bad 56 256
Reject {[DqixRomSymbolExtractor]::ReadCells($bad)} 'Affine object rejected, not approximated'
$bad=$ncer.Clone();Put32 $bad 52 10000
Reject {[DqixRomSymbolExtractor]::ReadCells($bad)} 'Escaping OAM offset rejected'
$part=[DqixRomSymbolExtractor+Part]::new();$part.Width=8;$part.Height=8;$part.FlipX=$true;$part.FlipY=$true
$cell=[DqixRomSymbolExtractor+Cell]::new();$cell.Width=8;$cell.Height=8;$cell.Parts=@($part)
$pixels=New-Object byte[] 32;$pixels[0]=1
$colors=New-Object uint16[] 16;$colors[1]=31
$image=[DqixRomSymbolExtractor]::Render($cell,$pixels,$colors)
try {
    Check ($image.GetPixel(7,7).ToArgb()-eq [Drawing.Color]::Red.ToArgb() -and $image.GetPixel(0,0).ToArgb()-eq 0) 'Flips, nibble order, RGB555 and transparent zero'
    [DqixRomSymbolExtractor]::VerifyPixels($image,$cell,$pixels,$colors)
    Check $true 'Independent destination-first pixel verification'
    $image.SetPixel(0,0,[Drawing.Color]::White)
    Reject {[DqixRomSymbolExtractor]::VerifyPixels($image,$cell,$pixels,$colors)} 'Wrong pixel rejected independently'
}finally{$image.Dispose()}
$part.Tile=1000
Reject {[DqixRomSymbolExtractor]::Render($cell,$pixels,$colors)} 'Out-of-range tile selector rejected'
if($RomRoot){
    $ani=Join-Path $TestRoot 'UNPACKED\data\data\ani';[void][IO.Directory]::CreateDirectory($ani)
    foreach($name in @('obj_bt3.gp2','obj_tm.gp2','windata3.bncg')){Copy-Item -LiteralPath (Join-Path $RomRoot "data\data\ani\$name") -Destination (Join-Path $ani $name)}
    $pin=[DqixRomSymbolExtractor]::Build($TestRoot,'SYMBOL_LIBRARY_ROM')
    $reader=[DqixSymbolLibrary]::new($TestRoot,'SYMBOL_LIBRARY_ROM',$pin,$null)
    Check ($reader.Manifest.Entries.Length-eq 53) '53 real source-bound symbol identities'
    $compared=0;$reference=$null
    if($ReferencePackage){$reference=Get-Content -LiteralPath (Join-Path $ReferencePackage 'manifest.json') -Raw|ConvertFrom-Json}
    foreach($entry in $reader.Manifest.Entries){foreach($context in $entry.Contexts){
        Check ($context.Status-eq 'candidate-palette-unverified') "$($entry.Id) never claims proven game colours"
        Reject {$reader.ReadNative($entry.Id,$context.Id,$false)} "$($entry.Id) candidate requires opt-in"
        $a=$reader.ReadNative($entry.Id,$context.Id,$false,$true)
        try {
            if($reference){
                $old=@($reference.Entries|Where-Object Id -eq $entry.Id)[0]
                # Only compare a reference using the same numeric bank. A different
                # runtime palette is not evidence that this candidate is a game colour.
                $matches=@($old.Contexts|Where-Object {$_.Bank-eq $context.Bank -and $_.PaletteEncoding-eq 'RGB555-le16-standard-OBJ4-NCLR-bank'})
                if($matches.Count-gt 0){
                    $b=[Drawing.Bitmap]::new((Join-Path $ReferencePackage $matches[0].Png))
                    try{
                        if($a.Width-ne $b.Width -or $a.Height-ne $b.Height){throw "Reference geometry differs: $($entry.Id)"}
                        for($y=0;$y-lt $a.Height;$y++){for($x=0;$x-lt $a.Width;$x++){if($a.GetPixel($x,$y).ToArgb()-ne $b.GetPixel($x,$y).ToArgb()){throw "Reference pixel differs: $($entry.Id) ($x,$y)"}}}
                        $compared++
                    }finally{$b.Dispose()}
                }
            }
        }finally{$a.Dispose()}
    }}
    Check $true "All real previews read; historical same-bank rasters compared: $compared"
    Reject {[DqixRomSymbolExtractor]::Build($TestRoot,'SYMBOL_LIBRARY_ROM')} 'Existing package never overwritten'
    [IO.File]::AppendAllText((Join-Path $ani 'obj_bt3.gp2'),'x')
    Reject {$reader.VerifyInputs()} 'Changed ROM resource rejected'
}elseif($ReferencePackage){throw 'Reference comparison requires -RomRoot.'}
Write-Host "PASS: $script:checks ROM symbol checks. Evidence: $TestRoot"
