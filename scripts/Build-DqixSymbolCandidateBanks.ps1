[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$SourcePackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H',
    [string]$SourceManifestSHA256='1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573',
    [string]$PackageRelative='SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J',
    [string]$ReviewedPngRelative='TEXTURE_LIBRARY_V2.work\symbol-preview-complete-20261015\previews',
    [string]$DynamicPngRelative='TEXTURE_LIBRARY_V2.work\encoded-bank-candidates-20261015\review\dynamic',
    [string]$NclrRelative='TEXTURE_LIBRARY_V2.work\battle-palettes-20261014\proof-v1\symbols-adapter.private\sources\obj_bt.NCLR',
    [string]$NclrSHA256='E108DB55A9E0E41A737829814FC22A6459A8B32EF7DE1549BB36632326353E46'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
. "$PSScriptRoot\DqixProtectedInputs.ps1"

# ---------------------------------------------------------------------------
# ADDITIVE CANDIDATE CLASS, SECOND BANK SET (NOT ADMISSION, NOT ACTIVATION).
# Refines the single-bank candidate class of SYMBOL_LIBRARY_CANDIDATE_20261016_I:
#   cells 0..6,17..20,25,30,31  one candidate: the bank the cell encodes in attr2,
#                               which its consumer leaves in force.
#   cells 7..16                 four candidates: the writer *0x0217F618 copies one
#                               byte from the HP-ratio cascade at 0x02170C7C, whose
#                               complete return set is provably {0,4,5,6}.
#   cells 36..39                one candidate: the same cascade reaches those records
#                               too (or -1), but the cell uses only palette indices
#                               1 and 9, which are identical in every reachable bank,
#                               so its composed raster is bank-invariant.
# Every raster is INDEPENDENTLY re-composed here from the bound native NCER/NCGR plus
# the bound obj_bt.NCLR bank, and must equal the reviewed PNG it ships as. The same
# renderer must first reproduce all 8 admitted proven rasters. No palette is admitted
# and nothing is activated.
# ---------------------------------------------------------------------------

$root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
$source=[DqixSymbolLibrary]::new($root,$SourcePackageRelative,$SourceManifestSHA256,$null)
$out=[DqixSymbolLibrary]::RelativeFile($root,$PackageRelative)
if(Test-Path -LiteralPath $out){throw 'Never overwrite an existing package.'}
if($PackageRelative -notmatch '^SYMBOL_LIBRARY_[A-Za-z0-9_-]+$'){throw 'Candidate must be a new top-level SYMBOL_LIBRARY package.'}
$json=[Web.Script.Serialization.JavaScriptSerializer]::new();$json.MaxJsonLength=16777216
$raw=$json.DeserializeObject($source.SourceManifestJson)

$protected=@{}
foreach($file in @($source.Manifest.Sources)+@($source.Manifest.Evidence)){
    $protected[[DqixSymbolLibrary]::RelativeFile($root,$file.Path)]=$file.SHA256
}
foreach($entry in $source.Manifest.Entries){foreach($context in $entry.Contexts){
    $protected[[DqixSymbolLibrary]::RelativeFile($root,$context.ProofPath)]=$context.ProofSHA256
}}
foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $SourcePackageRelative) -File -Recurse){
    $protected[$file.FullName]=(Get-FileHash -LiteralPath $file.FullName).Hash
}
foreach($name in @('Open-DqixTextureViewer.cmd','Start-DqixTextureViewer.ps1')){
    $path=Join-Path $root $name;
    if(!(Test-Path -LiteralPath $path)){ $cand=Join-Path (Join-Path (Join-Path $root 'src\DqixDesktop') 'Launchers') $name; if(Test-Path -LiteralPath $cand){ $path=$cand } }
    if(Test-Path -LiteralPath $path){$protected[$path]=(Get-FileHash -LiteralPath $path).Hash}
}
foreach($receipt in @(
    'TEXTURE_LIBRARY_V2.work\battle-palettes-20261014\proof-v1\subset-proof.private\protected-hashes.private.csv',
    'TEXTURE_LIBRARY_V2.work\UI-symbolpalette-20261014\private-proof\protected-source-hashes.private.csv')){
    if(!(Test-Path -LiteralPath (Join-Path $root $receipt))){continue}
    foreach($row in Import-Csv -LiteralPath (Join-Path $root $receipt)){
        if($row.PSObject.Properties['Path'] -and [IO.Path]::IsPathRooted($row.Path) -and (Test-Path -LiteralPath $row.Path -PathType Leaf)){
            if([IO.Path]::GetDirectoryName($row.Path).TrimEnd('\') -ieq $root -and
                [IO.Path]::GetExtension($row.Path) -in @('.cs','.ps1','.md')){continue}
            $protected[[IO.Path]::GetFullPath($row.Path)]=(Get-FileHash -LiteralPath $row.Path).Hash
        }
    }
}
$map=ConvertTo-DqixProtectedInputMap $root $protected
$null=Confirm-DqixSerializedProtectedInputs $root $map $protected

# --- bound native leaves -----------------------------------------------------
$pngDir=[DqixSymbolLibrary]::RelativeFile($root,$ReviewedPngRelative)
if(!(Test-Path -LiteralPath $pngDir -PathType Container)){throw 'Reviewed preview directory is missing.'}
$dynDir=[DqixSymbolLibrary]::RelativeFile($root,$DynamicPngRelative)
if(!(Test-Path -LiteralPath $dynDir -PathType Container)){throw 'Four-bank render directory is missing.'}
$nclrPath=[DqixSymbolLibrary]::RelativeFile($root,$NclrRelative)
$nclr=[IO.File]::ReadAllBytes($nclrPath)
if((Get-FileHash -LiteralPath $nclrPath).Hash -ine $NclrSHA256){throw 'Bound obj_bt.NCLR leaf hash changed.'}
$rootFile=@($source.Manifest.Sources|Where-Object Id -eq 'obj-bt3-root')[0]
if($null -eq $rootFile){throw 'Source package does not bind obj-bt3-root.'}
$native=[IO.File]::ReadAllBytes([DqixSymbolLibrary]::RelativeFile($root,$rootFile.Path))
$pac=$null
foreach($member in [DqixGpcVerifier]::Read($native).Members){if($member.Name -ceq 'obj_bt3_en.pac'){$pac=$member.Data}}
if($null -eq $pac){throw 'obj_bt3_en.pac is absent from the bound gp2.'}
$ncgr=$null;$ncer=$null
foreach($member in [DqixGraphics]::ReadPac($pac)){
    if($member.Name -ceq 'obj_bt.NCGR'){$ncgr=$member.Data}
    if($member.Name -ceq 'obj_bt.NCER'){$ncer=$member.Data}
}
if($null -eq $ncgr -or $null -eq $ncer){throw 'Bound NCGR/NCER leaves are absent.'}

function U16([byte[]]$b,[int]$p){
    if($p -lt 0 -or $p -gt $b.Length-2){throw "U16 out of range at $p"}
    [int]$b[$p] -bor ([int]$b[$p+1] -shl 8)
}
function U32([byte[]]$b,[int]$p){(U16 $b $p) -bor ((U16 $b ($p+2)) -shl 16)}
function Ascii([byte[]]$b,[int]$p,[int]$n){[Text.Encoding]::ASCII.GetString($b,$p,$n)}
function Require([bool]$ok,[string]$why){if(-not $ok){throw $why}}
# JavaScriptSerializer cannot walk the PSObject members that Where-Object/Sort-Object/Select-Object
# leave on their output; anything of theirs that reaches a serialized object must be cast first.
function SortedInts($values){[int[]]@(@($values)|Sort-Object -Unique)}
function SortedStrings($values){[string[]]@(@($values)|Sort-Object -Unique)}

$PAL_BASE=40;$BANK_BYTES=32
Require (($nclr.Length-$PAL_BASE) -ge (16*$BANK_BYTES)) 'NCLR too small for 16 banks.'
$banks=@()
for($bank=0;$bank -lt 16;$bank++){
    $colors=New-Object 'System.Drawing.Color[]' 16
    for($v=0;$v -lt 16;$v++){
        $w=U16 $nclr ($PAL_BASE+$bank*$BANK_BYTES+$v*2)
        if($v -eq 0){$colors[$v]=[System.Drawing.Color]::FromArgb(0,0,0,0);continue}
        $r5=$w -band 31;$g5=($w -shr 5) -band 31;$b5=($w -shr 10) -band 31
        $colors[$v]=[System.Drawing.Color]::FromArgb(255,(($r5 -shl 3) -bor ($r5 -shr 2)),(($g5 -shl 3) -bor ($g5 -shr 2)),(($b5 -shl 3) -bor ($b5 -shr 2)))
    }
    $banks+=,$colors
}
$NCGR_BASE=48
Require ((Ascii $ncgr 0 4) -ceq 'RGCN') 'Expected NCGR.'
Require ((Ascii $ncgr 0x10 4) -ceq 'RAHC') 'Expected RAHC block.'
Require ((Ascii $ncer 0 4) -ceq 'RECN') 'Expected NCER.'
$block=U16 $ncer 12
Require ((Ascii $ncer $block 4) -ceq 'KBEC') 'Expected CEBK.'
$end=$block+(U32 $ncer ($block+4))
$data=$block+8
$count=U16 $ncer $data
Require ((U16 $ncer ($data+2)) -eq 0) 'Only non-transfer CEBK cells supported.'
Require ((U32 $ncer ($data+8)) -eq 2) 'Expected NCER mapping 2.'
$table=$data+(U32 $ncer ($data+4))
$oamBase=$table+$count*8
Require ($oamBase -le $end) 'Cell table out of bounds.'
$widths=@(@(8,16,32,64),@(16,32,32,64),@(8,8,16,32))
$heights=@(@(8,16,32,64),@(8,8,16,32),@(16,32,32,64))

function Get-CellParts([int]$cell){
    $n=U16 $ncer ($table+$cell*8)
    $start=$oamBase+(U32 $ncer ($table+$cell*8+4))
    Require ($n -gt 0 -and $n -le 128) "Cell $cell part count invalid."
    $parts=@();$minX=512;$minY=256;$maxX=-512;$maxY=-256
    for($part=0;$part -lt $n;$part++){
        $a=U16 $ncer ($start+$part*6)
        $b=U16 $ncer ($start+$part*6+2)
        $c=U16 $ncer ($start+$part*6+4)
        Require ((($a -band 0x2300) -eq 0)) 'Affine/disabled/8bpp OBJ not supported.'
        $shape=$a -shr 14;$size=$b -shr 14
        Require ($shape -lt 3) 'Invalid OAM shape.'
        $x=$b -band 511;if($x -ge 256){$x-=512}
        $y=$a -band 255;if($y -ge 128){$y-=256}
        $w=$widths[$shape][$size];$h=$heights[$shape][$size]
        $parts+=[pscustomobject]@{Part=$part;X=$x;Y=$y;Width=$w;Height=$h;Tile=($c -band 1023);Bank=($c -shr 12)
            FlipX=(($b -band 0x1000) -ne 0);FlipY=(($b -band 0x2000) -ne 0)}
        $minX=[Math]::Min($minX,$x);$minY=[Math]::Min($minY,$y)
        $maxX=[Math]::Max($maxX,$x+$w);$maxY=[Math]::Max($maxY,$y+$h)
    }
    [pscustomobject]@{Cell=$cell;Parts=$parts;MinX=$minX;MinY=$minY;Width=$maxX-$minX;Height=$maxY-$minY}
}

function Render-Parts([object]$info,[int]$bank,$usedIndices){
    $bmp=New-Object System.Drawing.Bitmap($info.Width,$info.Height)
    for($i=$info.Parts.Count-1;$i -ge 0;$i--){
        $o=$info.Parts[$i]
        for($y=0;$y -lt $o.Height;$y++){for($x=0;$x -lt $o.Width;$x++){
            $sx=if($o.FlipX){$o.Width-1-$x}else{$x}
            $sy=if($o.FlipY){$o.Height-1-$y}else{$y}
            $tileIdx=(($sy -shr 3)*($o.Width -shr 3))+($sx -shr 3)
            $pixIdx=(($sy -band 7) -shl 3)+($sx -band 7)
            $nibble=($tileIdx -shl 6)+$pixIdx
            $fileByte=$NCGR_BASE+$o.Tile*128+($nibble -shr 1)
            $value=($ncgr[$fileByte] -shr (($nibble -band 1) -shl 2)) -band 15
            if($null -ne $usedIndices){$usedIndices[$value]=$true}
            if($value -ne 0){$bmp.SetPixel($o.X-$info.MinX+$x,$o.Y-$info.MinY+$y,$banks[$bank][$value])}
        }}
    }
    $bmp
}
function Get-RgbaSHA([System.Drawing.Bitmap]$bmp){[DqixSymbolLibrary]::RgbaHash($bmp)}
function Get-AlphaMask([System.Drawing.Bitmap]$bmp){
    $sb=[Text.StringBuilder]::new($bmp.Width*$bmp.Height)
    for($y=0;$y -lt $bmp.Height;$y++){for($x=0;$x -lt $bmp.Width;$x++){[void]$sb.Append($(if($bmp.GetPixel($x,$y).A -eq 0){'0'}else{'1'}))}}
    $sb.ToString()
}

# --- anchor: reproduce the 8 admitted proven rasters with this exact renderer ---
$anchorCells=@(21,22,23,24,26,27,28,29)
$anchors=@();$anchorMatches=0
foreach($cell in $anchorCells){
    $entry=@($source.Manifest.Entries|Where-Object Index -eq $cell|Where-Object Family -eq 'obj_bt3-en')[0]
    if($null -eq $entry){throw "Proven anchor cell$cell is absent."}
    $context=@($entry.Contexts|Where-Object Status -eq 'proven-game-colors')[0]
    if($null -eq $context){throw "Proven anchor cell$cell has no admitted context."}
    $info=Get-CellParts $cell
    $res=Render-Parts $info $info.Parts[0].Bank $null
    try{
        $rgba=Get-RgbaSHA $res
        $ok=($rgba -ieq $context.RgbaSHA256)
        if($ok){$anchorMatches++}
        $anchors+=[pscustomobject]@{Cell=$cell;EncodedBank=$info.Parts[0].Bank;AdmittedRgbaSHA256=$context.RgbaSHA256;RecomposedRgbaSHA256=$rgba;Match=$ok}
    }finally{$res.Dispose()}
}
if($anchorMatches -ne $anchorCells.Count){throw "Independent recomposition reproduced only $anchorMatches/$($anchorCells.Count) admitted proven rasters."}
$ncgrLayout=@(@($raw['Entries'])|Where-Object {$_['Id'] -eq 'obj-bt3-en-cell000'})[0]['Layout']
if(([DqixSymbolLibrary]::Hash($ncgr)).ToLowerInvariant() -cne ([string]$ncgrLayout['NcgrSHA256']).ToLowerInvariant()){throw 'Recomposed NCGR differs from the admitted layout leaf.'}
if(([DqixSymbolLibrary]::Hash($ncer)).ToLowerInvariant() -cne ([string]$ncgrLayout['NcerSHA256']).ToLowerInvariant()){throw 'Recomposed NCER differs from the admitted layout leaf.'}

# --- the bank sets -----------------------------------------------------------
$encodedBankCells=@(0..6)+@(17..20)+@(25,30,31)
$hpCascadeCells=@(7..16)
$invariantCells=@(36..39)
$hpCascade=@(
    @{Bank=0;Id='hp-category-bank00-candidate-ratio-above-0p25';Condition='ratio above 0.25 (override value 0); also the bank the cell encodes, kept when the writer does not run'}
    @{Bank=4;Id='hp-category-bank04-candidate-ratio-at-most-0p25';Condition='ratio at most 0.25'}
    @{Bank=5;Id='hp-category-bank05-candidate-ratio-at-most-0p08';Condition='ratio at most 0.08'}
    @{Bank=6;Id='hp-category-bank06-candidate-ratio-zero-or-divisor-zero';Condition='ratio at most 0, or the divisor field is zero'}
)
$cascadeEvidence=@{
    WriterAddress='0x0217F618';WriterFunction='func_ov000_0217f5e4';Records='7..16'
    ValueHelperAddress='0x02170C7C';ValueSet=@(0,4,5,6)
    RatioOperands='float(entity[+0xc]) / float(entity[+8])'
    InlineConstantAddress='0x02170CF4';InlineConstant='0x3DA3D70A';InlineConstantFloat=0.08
    Immediate='0x3E800000';ImmediateFloat=0.25;ZeroCompare=0.0
    ExhaustiveReason='The helper has two return points: one returns the literal 6; the other returns r5, which is initialised to 0 and only ever overwritten with 6, 5 or 4. No other value can reach the store, so the consumer can select only banks 0/4/5/6.'
    AdmitsGamePalette=$false;NativeConsumerBinding=$false
}

[void][IO.Directory]::CreateDirectory("$out\images")
[void][IO.Directory]::CreateDirectory("$out\proofs")
[IO.File]::WriteAllText("$out\INCOMPLETE.txt",'New candidate bank package under verification; not activated.')
$candidates=@()
$diagnosticCarry=0
try{
    # carry every context of the source verbatim, byte for byte
    foreach($entry in $source.Manifest.Entries){foreach($context in $entry.Contexts){
        $dest=Join-Path $out $context.Png
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        [IO.File]::WriteAllBytes($dest,[IO.File]::ReadAllBytes([DqixSymbolLibrary]::RelativeFile((Join-Path $root $SourcePackageRelative),$context.Png)))
        $diagnosticCarry++
    }}

    $targets=@($encodedBankCells)+@($hpCascadeCells)+@($invariantCells)
    foreach($target in $targets){
        $id="obj-bt3-en-cell{0:D3}" -f $target
        $entry=@(@($raw['Entries'])|Where-Object {$_['Id'] -eq $id})[0]
        if($null -eq $entry){throw "Target cell$target is absent from the source manifest."}
        $existing=@($entry['Contexts'])
        foreach($old in $existing){
            if($invariantCells -notcontains $target){throw "Candidate admission must not touch an entry that already has a context (cell$target)."}
            if([string]$old['Status'] -ne 'diagnostic-palette-unverified'){throw "Cell$target carries an unexpected pre-existing context status."}
        }
        $info=Get-CellParts $target
        $encodedBank=$info.Parts[0].Bank

        # the bank set this cell is offered under, in the order the viewer should list it
        $plan=@()
        if($encodedBankCells -contains $target){
            $plan+=@{Bank=$encodedBank;Id='encoded-ncer-attr2-palette-bank-candidate';Mechanism='encoded-ncer-attr2-palette-bank-candidate'
                Condition='no override writer covers these records, so the encoded NCER attr2 bank is the effective bank'
                Preserves=$true;Source='reviewed';Invariant=$false}
        }
        elseif($hpCascadeCells -contains $target){
            foreach($c in $hpCascade){
                $plan+=@{Bank=$c.Bank;Id=$c.Id;Mechanism='hp-category-override-bank-candidate'
                    Condition=$c.Condition;Preserves=$false;Source='four-bank';Invariant=$false}
            }
        }
        else{
            $plan+=@{Bank=$encodedBank;Id='consumer-palette-invariant-composition-candidate'
                Mechanism='consumer-palette-invariant-composition-candidate'
                Condition='the consumer may select the encoded attr2 bank (override -1) or banks 0/4/5/6, but all of those are identical at the indices this cell uses, so this raster is the appearance in every reachable case'
                Preserves=$false;Source='invariant';Invariant=$true}
        }

        # independent recomposition of every bank in the plan, plus the invariance check
        $rendered=@{}
        $usedIndices=@{}
        foreach($item in $plan){
            if($rendered.ContainsKey($item.Bank)){continue}
            $bmp=Render-Parts $info $item.Bank $usedIndices
            try{$rendered[$item.Bank]=@{Bytes=$null;Rgba=(Get-RgbaSHA $bmp);Mask=(Get-AlphaMask $bmp);Width=$bmp.Width;Height=$bmp.Height
                    Png=(Join-Path $out ("tmp-bank{0:D2}.png" -f $item.Bank))}
                $bmp.Save($rendered[$item.Bank].Png,[System.Drawing.Imaging.ImageFormat]::Png)}finally{$bmp.Dispose()}
        }
        if($rendered[$plan[0].Bank].Width -ne [int]$entry['Width'] -or $rendered[$plan[0].Bank].Height -ne [int]$entry['Height']){
            throw "Cell$target recomposed raster is not the identity's native geometry."
        }
        $layoutParts=@($entry['Layout']['Objects'])
        if($layoutParts.Count -ne $info.Parts.Count){throw "Cell$target object count differs between manifest layout and native OAM."}
        for($i=0;$i -lt $layoutParts.Count;$i++){
            if(([int]$layoutParts[$i]['Bank']) -ne $info.Parts[$i].Bank -or ([int]$layoutParts[$i]['Selector']) -ne $info.Parts[$i].Tile){
                throw "Cell$target object$i bank/selector differs between manifest layout and native OAM."
            }
        }

        # a bank-invariant cell must be byte-identical under every bank the consumer can reach
        if($plan[0].Invariant){
            $reachable=SortedInts @($encodedBank,0,4,5,6)
            $baseline=$rendered[$plan[0].Bank].Rgba
            foreach($b in $reachable){
                if($rendered.ContainsKey($b)){continue}
                $bmp=Render-Parts $info $b $null
                try{$rendered[$b]=@{Rgba=(Get-RgbaSHA $bmp);Mask=(Get-AlphaMask $bmp);Width=$bmp.Width;Height=$bmp.Height;Png=$null}}finally{$bmp.Dispose()}
            }
            foreach($b in $reachable){
                if($rendered[$b].Rgba -ine $baseline){throw "Cell$target is not bank-invariant: bank$b differs from bank$($plan[0].Bank)."}
            }
            $diagPath=Join-Path (Join-Path $root $SourcePackageRelative) ("images\diagnostic-{0}.png" -f $target)
            if(!(Test-Path -LiteralPath $diagPath)){throw "Cell$target has no shipped diagnostic to check geometry against."}
            $diag=New-Object System.Drawing.Bitmap($diagPath)
            try{
                if($diag.Width -ne $rendered[$plan[0].Bank].Width -or $diag.Height -ne $rendered[$plan[0].Bank].Height){throw "Cell$target geometry differs from the shipped diagnostic."}
                if((Get-AlphaMask $diag) -cne $rendered[$plan[0].Bank].Mask){throw "Cell$target opaque-pixel mask differs from the shipped diagnostic."}
            }finally{$diag.Dispose()}
        }

        foreach($item in $plan){
            $rgba=$rendered[$item.Bank].Rgba
            # the shipped raster: a reviewed PNG where one exists, otherwise our own render
            $matchesReviewed=$true
            $sourceName=''
            if($item.Source -eq 'reviewed'){
                $picked=@(Get-ChildItem -LiteralPath $pngDir -File -Filter ("obj-bt3-en-cell{0:D3}.candidate-bank*.png" -f $target))
                if($picked.Count -ne 1){throw "Expected exactly one reviewed candidate PNG for cell$target."}
                $sourceName=$picked[0].Name
                if($sourceName -cne ("obj-bt3-en-cell{0:D3}.candidate-bank{1:D2}.png" -f $target,$item.Bank)){
                    throw "Reviewed candidate PNG name for cell$target does not match the encoded bank."
                }
                $pngBytes=[IO.File]::ReadAllBytes($picked[0].FullName)
            }
            elseif($item.Source -eq 'four-bank'){
                $src=Join-Path $dynDir ("dyn-cell-{0:D3}-bank{1:D2}.png" -f $target,$item.Bank)
                if(!(Test-Path -LiteralPath $src)){throw "Four-bank render for cell$target bank$($item.Bank) is missing."}
                $sourceName=[IO.Path]::GetFileName($src)
                $pngBytes=[IO.File]::ReadAllBytes($src)
                if($item.Bank -eq $encodedBank){
                    # the encoded-bank case has a second independent reviewed source; they must agree
                    $alt=@(Get-ChildItem -LiteralPath $pngDir -File -Filter ("obj-bt3-en-cell{0:D3}.candidate-bank*.png" -f $target))
                    if($alt.Count -eq 1){
                        $altBmp=New-Object System.Drawing.Bitmap($alt[0].FullName)
                        try{if((Get-RgbaSHA $altBmp) -ine $rgba){throw "Reviewed candidate PNG and four-bank render disagree for cell$target."}}finally{$altBmp.Dispose()}
                    }
                }
            }
            else{
                $sourceName='independent-recomposition'
                $pngBytes=[IO.File]::ReadAllBytes($rendered[$item.Bank].Png)
                $matchesReviewed=$false
            }
            $name='images\candidate-cell'+("{0:D3}" -f $target)+('-bank{0:D2}' -f $item.Bank)+'.png'
            $path=Join-Path $out $name
            [IO.File]::WriteAllBytes($path,$pngBytes)
            $packed=New-Object System.Drawing.Bitmap($path)
            try{
                if($packed.Width -ne $rendered[$item.Bank].Width -or $packed.Height -ne $rendered[$item.Bank].Height){throw "Shipped raster for cell$target bank$($item.Bank) has the wrong geometry."}
                if((Get-RgbaSHA $packed) -ine $rgba){throw "Shipped raster for cell$target bank$($item.Bank) does not match the independent recomposition."}
            }finally{$packed.Dispose()}

            $offset=$PAL_BASE+$item.Bank*$BANK_BYTES
            $slice=New-Object byte[] $BANK_BYTES
            [Array]::Copy($nclr,$offset,$slice,0,$BANK_BYTES)
            if($item.Mechanism -eq 'hp-category-override-bank-candidate'){
                $consumerProof=$json.Serialize(@{
                    Mechanism=$item.Mechanism;Cell=$target;Bank=$item.Bank
                    BankSource='runtime HP-category override written to record+0x25'
                    Condition=$item.Condition
                    ConsumerPreservesEncodedBank=$false;EncodedBank=$encodedBank
                    AdmitsGamePalette=$false;NativeConsumerBinding=$false
                    NcerSHA256=([string]$ncgrLayout['NcerSHA256']);NcgrSHA256=([string]$ncgrLayout['NcgrSHA256']);NclrSHA256=$NclrSHA256
                    NclrBankOffset=$offset;NclrBankByteLength=$BANK_BYTES;SelectorByteScale=128
                    Evidence=$cascadeEvidence
                    Note='Candidate only. This is one of the four banks the HP-category cascade can select for this record; which one appears depends on the unit''s HP ratio at that moment. No native consumer binding and no admitted game palette are claimed.'
                })
            }
            elseif($item.Mechanism -eq 'consumer-palette-invariant-composition-candidate'){
                $reachable=SortedInts @($encodedBank,0,4,5,6)
                $consumerProof=$json.Serialize(@{
                    Mechanism=$item.Mechanism;Cell=$target;Bank=$item.Bank
                    BankSource='encoded NCER attr2 bank; identical to every bank the consumer can select at the indices used'
                    Condition=$item.Condition
                    EncodedBank=$encodedBank
                    ConsumerPreservesEncodedBank=$false
                    BankInvariant=$true;ReachableBanks=$reachable;UsedPaletteIndices=SortedInts @($usedIndices.Keys)
                    InvarianceEvidence=@{
                        WriterAddress='0x02181238';WriterFunction='func_ov000_021811f4';Records='36..39'
                        ValueHelperAddress='0x02174E34'
                        ValueSet=@(-1,0,4,5,6)
                        NullSlotValue=-1
                        Cascade=$cascadeEvidence
                        Reason='func_ov000_021811f4 stores the return of 0x02174E34, which is -1 when the slot lookup fails and otherwise the same HP-category cascade that returns 0/4/5/6. Those banks differ only at palette indices 2, 7 and 15, and this cell uses only the indices listed here, so the composed raster is byte-identical whichever bank is selected.'
                    }
                    AdmitsGamePalette=$false;NativeConsumerBinding=$false
                    NcerSHA256=([string]$ncgrLayout['NcerSHA256']);NcgrSHA256=([string]$ncgrLayout['NcgrSHA256']);NclrSHA256=$NclrSHA256
                    NclrBankOffset=$offset;NclrBankByteLength=$BANK_BYTES;SelectorByteScale=128
                    Note='Candidate only. The consumer''s palette choice cannot change this cell''s pixels, so the raster shown is the composed appearance for every reachable case. No native consumer binding and no admitted game palette are claimed.'
                })
            }
            else{
                $consumerProof=$json.Serialize(@{
                    Mechanism=$item.Mechanism;Cell=$target;Bank=$item.Bank
                    BankSource='NCER attr2 PaletteBank';ConsumerPreservesEncodedBank=$true
                    AdmitsGamePalette=$false;NativeConsumerBinding=$false
                    NcerSHA256=([string]$ncgrLayout['NcerSHA256']);NcgrSHA256=([string]$ncgrLayout['NcgrSHA256']);NclrSHA256=$NclrSHA256
                    NclrBankOffset=$offset;NclrBankByteLength=$BANK_BYTES;SelectorByteScale=128
                    Note='Candidate only. Evidence shows this consumer leaves the signed palette override at -1, so the NCER attr2 bank is the effective bank, but no native consumer binding and no admitted game palette are claimed.'
                })
            }
            $proofName='proofs\obj-bt3-en-cell'+("{0:D3}" -f $target)+('-bank{0:D2}' -f $item.Bank)+'.candidate.json'
            $context=@{Id=$item.Id;Status=[DqixSymbolLibrary]::CandidateStatus;Png=$name
                SHA256=[DqixSymbolLibrary]::Hash($pngBytes);RgbaSHA256=$rgba
                PaletteFingerprint=[DqixSymbolLibrary]::Hash($slice);PaletteFingerprintMode='selected-rgb555-range-sha256'
                PaletteEncoding='RGB555-le16-standard-OBJ4-NCLR-bank'
                PaletteSourceIds=@('obj-bt3-root','battle-subset-battle-nclr-original-leaf');PaletteSourceId='battle-subset-battle-nclr-original-leaf'
                PaletteOffset=$offset;PaletteLength=$BANK_BYTES;Bank=$item.Bank
                IndexZero='transparent'
                AlphaRule='Standard4bpp OBJ index0 transparent RGBA0; indices1..15 opaque. Candidate palette bank; NOT an admitted game palette.'
                ConsumerProof=$consumerProof
                EvidenceIds=@('battle-oam','battle-member-binding')
                ProofPath=$PackageRelative+'\'+$proofName
                ProofSHA256=('0'*64)}
            $entry['Contexts']=@(@($entry['Contexts'])+@($context))
            $typedManifest=$json.Deserialize($json.Serialize($raw),[DqixSymbolManifest])
            $typedEntry=@($typedManifest.Entries|Where-Object Id -eq $entry['Id'])[0]
            $typedContext=@($typedEntry.Contexts|Where-Object Id -eq $item.Id)[0]
            $proof=@{SchemaVersion=1;Kind='independent-symbol-pixel-proof';SyntheticFixture=$false
                EntryId=$entry['Id'];ContextId=$item.Id
                BindingSHA256=[DqixSymbolLibrary]::ComputeBinding($typedManifest,$typedEntry,$typedContext)
                ProofScope=$(if($item.Invariant){'Candidate palette bank composition only, shown to be invariant over every bank the consumer can reach; no native consumer binding and no admitted game palette.'}
                    elseif($item.Preserves){'Encoded NCER attr2 palette bank composition only; no native consumer binding and no admitted game palette.'}
                    else{'Candidate HP-category override bank composition only; no native consumer binding and no admitted game palette.'})
                IndependentRaster=@{NcerSHA256=([string]$ncgrLayout['NcerSHA256']);NcgrSHA256=([string]$ncgrLayout['NcgrSHA256']);NclrSHA256=$NclrSHA256
                    NclrBankOffset=$offset;Bank=$item.Bank;Mapping=2;SelectorByteScale=128
                    Width=$rendered[$item.Bank].Width;Height=$rendered[$item.Bank].Height
                    RgbaSHA256=$rgba;MatchesReviewedPng=$matchesReviewed
                    ShippedFrom=$sourceName}}
            if($item.Invariant){
                $proof['BankInvariance']=@{ReachableBanks=(SortedInts @($encodedBank,0,4,5,6))
                    UsedPaletteIndices=(SortedInts @($usedIndices.Keys))
                    AllReachableBanksIdentical=$true
                    OpaqueMaskMatchesShippedDiagnostic=$true}
            }
            $proofPath=Join-Path $root ($PackageRelative+'\'+$proofName)
            [IO.File]::WriteAllText($proofPath,$json.Serialize($proof),[Text.UTF8Encoding]::new($false))
            $context['ProofSHA256']=(Get-FileHash -LiteralPath $proofPath).Hash
            $candidates+=[pscustomobject]@{Id=$entry['Id'];Cell=$target;ContextId=$item.Id;Bank=$item.Bank
                Mechanism=$item.Mechanism;Condition=$item.Condition;BankInvariant=$item.Invariant
                Png=$name;PngSHA256=$context['SHA256'];RgbaSHA256=$rgba;PaletteOffset=$offset
                MatchesReviewedPng=$matchesReviewed;ShippedFrom=$sourceName
                ProofPath=$context['ProofPath'];ProofSHA256=$context['ProofSHA256']}
        }
        foreach($b in @($rendered.Keys)){if($rendered[$b].Png -and (Test-Path -LiteralPath $rendered[$b].Png)){Remove-Item -LiteralPath $rendered[$b].Png -Force}}
    }

    $expectedCount=($encodedBankCells.Count*1)+($hpCascadeCells.Count*$hpCascade.Count)+($invariantCells.Count*1)
    if($candidates.Count -ne $expectedCount){throw "Candidate context count $($candidates.Count) differs from the expected $expectedCount."}

    $raw['Coverage']='53 canonical identities;21 unchanged proven contexts;8 user-authorized grayscale native-index diagnostics (cells32..39) retained;'+$candidates.Count+' additive candidate contexts. Cells0..6,17..20,25,30,31 carry the encoded NCER attr2 bank. Cells7..16 carry all four banks the HP-category override cascade at 0x02170C7C can select (exhaustive set 0/4/5/6). Cells36..39 carry one composition shown to be bank-invariant over every bank their consumer can reach. Every raster independently recomposed from the bound NCER/NCGR and obj_bt.NCLR bank, with that same recomposition reproducing all 8 admitted proven rasters. No palette admitted, no native consumer binding, nothing activated. No guessed semantics.'
    $raw['Producer']=$raw['Producer']+'; additive candidate bank sets via Build-DqixSymbolCandidateBanks'
    [IO.File]::WriteAllText("$out\manifest.json",$json.Serialize($raw),[Text.UTF8Encoding]::new($false))
    $pin=(Get-FileHash -LiteralPath "$out\manifest.json").Hash
    [IO.File]::Delete("$out\INCOMPLETE.txt")
    $candidate=[DqixSymbolLibrary]::new($root,$PackageRelative,$pin,$null)
    foreach($item in $candidates){
        $blocked=$false
        try{$image=$candidate.ReadNative($item.Id,$item.ContextId,$false);$image.Dispose()}catch{$blocked=$true}
        if(!$blocked){throw "Candidate context $($item.Id)/$($item.ContextId) loaded without the explicit opt-in."}
        $blocked=$false
        try{$image=$candidate.ReadNative($item.Id,$item.ContextId,$true);$image.Dispose()}catch{$blocked=$true}
        if(!$blocked){throw "Candidate context $($item.Id)/$($item.ContextId) loaded with only the diagnostic opt-in."}
        $image=$candidate.ReadNative($item.Id,$item.ContextId,$false,$true)
        try{if((Get-RgbaSHA $image) -ine $item.RgbaSHA256){throw "Candidate render for $($item.Id)/$($item.ContextId) differs from its receipt."}}finally{$image.Dispose()}
    }
    foreach($entry in $candidate.Manifest.Entries){foreach($context in $entry.Contexts){
        if($context.Status -eq [DqixSymbolLibrary]::CandidateStatus){continue}
        $image=$candidate.ReadNative($entry.Id,$context.Id,$true);$image.Dispose()
    }}
    $validation=Confirm-DqixSerializedProtectedInputs $root $map $protected
    $receipt=@{Status='verified-additive-source-bound-candidate-bank-sets-not-activated'
        SourcePackageRelative=$SourcePackageRelative;SourceManifestSHA256=$SourceManifestSHA256
        ManifestSHA256=$pin;PackageRelative=$PackageRelative
        CanonicalIdentities=53;UnchangedProvenContexts=21;UnchangedDiagnosticContexts=8;CandidateContexts=$candidates.Count
        Supersedes='SYMBOL_LIBRARY_CANDIDATE_20261016_I'
        PaletteAdmissionsAdded=0;NativeConsumerBindingsAdded=0;LauncherChanged=$false;Activated=$false
        AnchorRecomposition=@{CheckedCells=$anchorCells.Count;Matches=$anchorMatches;Detail=$anchors}
        EncodedBankCandidates=@($candidates|Where-Object Mechanism -eq 'encoded-ncer-attr2-palette-bank-candidate').Count
        HpCascadeCandidates=@($candidates|Where-Object Mechanism -eq 'hp-category-override-bank-candidate').Count
        BankInvariantCandidates=@($candidates|Where-Object Mechanism -eq 'consumer-palette-invariant-composition-candidate').Count
        RastersNotPreviouslyReviewed=(SortedStrings @($candidates|Where-Object {$_.MatchesReviewedPng -eq $false}|ForEach-Object{$_.Id}))
        CandidateRenders=$candidates
        ProtectedInputs=$map;ProtectedValidation=$validation}
    [IO.File]::WriteAllText("$out\verification.json",($receipt|ConvertTo-Json -Depth 20),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status=$receipt.Status;PackageRelative=$PackageRelative;ManifestSHA256=$pin;ReceiptSHA256=(Get-FileHash -LiteralPath "$out\verification.json").Hash
        CandidateContexts=$candidates.Count;AnchorMatches="$anchorMatches/$($anchorCells.Count)"
        EncodedBank=$receipt.EncodedBankCandidates;HpCascade=$receipt.HpCascadeCandidates;BankInvariant=$receipt.BankInvariantCandidates}
}catch{
    [IO.File]::WriteAllText("$out\INCOMPLETE.txt",'Candidate validation failed: '+$_.Exception.Message)
    throw
}
