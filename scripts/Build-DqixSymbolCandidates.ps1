[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$SourcePackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H',
    [string]$SourceManifestSHA256='1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573',
    [string]$PackageRelative='SYMBOL_LIBRARY_CANDIDATE_20261016_I',
    [string]$CandidatePngRelative='TEXTURE_LIBRARY_V2.work\symbol-preview-complete-20261015\previews',
    [string]$NclrRelative='TEXTURE_LIBRARY_V2.work\battle-palettes-20261014\proof-v1\symbols-adapter.private\sources\obj_bt.NCLR',
    [string]$NclrSHA256='E108DB55A9E0E41A737829814FC22A6459A8B32EF7DE1549BB36632326353E46',
    [int[]]$TargetCells=@(0..20)+@(25,30,31)
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
. "$PSScriptRoot\DqixProtectedInputs.ps1"

# ---------------------------------------------------------------------------
# ADDITIVE CANDIDATE CLASS (NOT ADMISSION, NOT ACTIVATION).
# Adds exactly one 'candidate-palette-unverified' context to each identity that
# the source package leaves with no context at all. The candidate palette is the
# bank the cell encodes in the NCER attr2 field -- the bank the proven cells
# resolve to only because their consumer leaves the signed override (-1) alone.
# Every candidate raster is INDEPENDENTLY re-composed here from the bound native
# NCER/NCGR bytes plus the bound obj_bt.NCLR bank, and that composition must
# equal both the reviewed candidate PNG and, for the proven anchor cells, the
# already-admitted proven RGBA. No palette is admitted and nothing is activated.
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
$pngDir=[DqixSymbolLibrary]::RelativeFile($root,$CandidatePngRelative)
if(!(Test-Path -LiteralPath $pngDir -PathType Container)){throw 'Candidate preview directory is missing.'}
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

function Render-Cell([int]$cell){
    $info=Get-CellParts $cell
    $bank=$info.Parts[0].Bank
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
            if($value -ne 0){$bmp.SetPixel($o.X-$info.MinX+$x,$o.Y-$info.MinY+$y,$banks[$bank][$value])}
        }}
    }
    [pscustomobject]@{Bitmap=$bmp;Bank=$bank;Info=$info}
}

# --- anchor: the same independent composition must reproduce the 8 admitted
#             proven rasters, so the renderer used for the candidates is not
#             trusted merely because it agrees with itself.
$anchorCells=@(21,22,23,24,26,27,28,29)
$anchors=@();$anchorMatches=0
foreach($cell in $anchorCells){
    $entry=@($source.Manifest.Entries|Where-Object Index -eq $cell|Where-Object Family -eq 'obj_bt3-en')[0]
    if($null -eq $entry){throw "Proven anchor cell$cell is absent."}
    $context=@($entry.Contexts|Where-Object Status -eq 'proven-game-colors')[0]
    if($null -eq $context){throw "Proven anchor cell$cell has no admitted context."}
    $res=Render-Cell $cell
    try{
        $rgba=[DqixSymbolLibrary]::RgbaHash($res.Bitmap)
        $ok=($rgba -ieq $context.RgbaSHA256)
        if($ok){$anchorMatches++}
        $anchors+=[pscustomobject]@{Cell=$cell;EncodedBank=$res.Bank;AdmittedRgbaSHA256=$context.RgbaSHA256;RecomposedRgbaSHA256=$rgba;Match=$ok}
    }finally{$res.Bitmap.Dispose()}
}
if($anchorMatches -ne $anchorCells.Count){throw "Independent recomposition reproduced only $anchorMatches/$($anchorCells.Count) admitted proven rasters."}
$ncgrLayout=@(@($raw['Entries'])|Where-Object {$_['Id'] -eq 'obj-bt3-en-cell000'})[0]['Layout']
if(([DqixSymbolLibrary]::Hash($ncgr)).ToLowerInvariant() -cne ([string]$ncgrLayout['NcgrSHA256']).ToLowerInvariant()){throw 'Recomposed NCGR differs from the admitted layout leaf.'}
if(([DqixSymbolLibrary]::Hash($ncer)).ToLowerInvariant() -cne ([string]$ncgrLayout['NcerSHA256']).ToLowerInvariant()){throw 'Recomposed NCER differs from the admitted layout leaf.'}

# --- additive candidate contexts --------------------------------------------
[void][IO.Directory]::CreateDirectory("$out\images")
[void][IO.Directory]::CreateDirectory("$out\proofs")
[IO.File]::WriteAllText("$out\INCOMPLETE.txt",'New additive candidate package under verification; not activated.')
$candidates=@()
try{
    foreach($entry in $source.Manifest.Entries){foreach($context in $entry.Contexts){
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName((Join-Path $out $context.Png)))
        [IO.File]::WriteAllBytes((Join-Path $out $context.Png),[IO.File]::ReadAllBytes([DqixSymbolLibrary]::RelativeFile((Join-Path $root $SourcePackageRelative),$context.Png)))
    }}
    # A cell whose consumer writes a NON-NEGATIVE signed override (+0x25) forces an OAM bank swap,
    # so for those the encoded NCER attr2 bank is provably NOT the effective bank: they are still
    # offered as candidates, but named and receipted as such rather than as if the bank applied.
    $dynamicOverride=@(7,8,9,10,11,12,13,14,15,16,36,37,38,39)
    foreach($target in $TargetCells){
        $entry=@(@($raw['Entries'])|Where-Object {$_['Id'] -eq ("obj-bt3-en-cell{0:D3}" -f $target)})[0]
        if($null -eq $entry){throw "Target cell$target is absent from the source manifest."}
        if($entry['Contexts'].Length -ne 0){throw "Candidate admission must not replace or duplicate an existing context (cell$target)."}
        $res=Render-Cell $target
        try{
            $bank=$res.Bank
            $layoutParts=@($entry['Layout']['Objects'])
            if($layoutParts.Count -ne $res.Info.Parts.Count){throw "Cell$target object count differs between manifest layout and native OAM."}
            for($i=0;$i -lt $layoutParts.Count;$i++){
                if(([int]$layoutParts[$i]['Bank']) -ne $res.Info.Parts[$i].Bank -or ([int]$layoutParts[$i]['Selector']) -ne $res.Info.Parts[$i].Tile){
                    throw "Cell$target object$i bank/selector differs between manifest layout and native OAM."
                }
            }
            if($res.Bitmap.Width -ne [int]$entry['Width'] -or $res.Bitmap.Height -ne [int]$entry['Height']){
                throw "Cell$target recomposed raster is not the identity's native geometry."
            }
            $rgba=[DqixSymbolLibrary]::RgbaHash($res.Bitmap)

            $picked=@(Get-ChildItem -LiteralPath $pngDir -File -Filter ("obj-bt3-en-cell{0:D3}.candidate-bank*.png" -f $target))
            if($picked.Count -ne 1){throw "Expected exactly one reviewed candidate PNG for cell$target."}
            $pickedName=$picked[0].Name
            if($pickedName -cne ("obj-bt3-en-cell{0:D3}.candidate-bank{1:D2}.png" -f $target,$bank)){
                throw "Reviewed candidate PNG name for cell$target does not match the encoded bank."
            }
            $pngBytes=[IO.File]::ReadAllBytes($picked[0].FullName)
            $name='images\candidate-cell'+("{0:D3}" -f $target)+'.png'
            $path=Join-Path $out $name
            [IO.File]::WriteAllBytes($path,$pngBytes)
            $packed=New-Object System.Drawing.Bitmap($path)
            try{
                if($packed.Width -ne $res.Bitmap.Width -or $packed.Height -ne $res.Bitmap.Height){throw "Reviewed candidate PNG for cell$target has the wrong geometry."}
                if([DqixSymbolLibrary]::RgbaHash($packed) -ine $rgba){throw "Reviewed candidate PNG for cell$target does not match the independent recomposition."}
            }finally{$packed.Dispose()}

            $offset=$PAL_BASE+$bank*$BANK_BYTES
            $slice=New-Object byte[] $BANK_BYTES
            [Array]::Copy($nclr,$offset,$slice,0,$BANK_BYTES)
            $preserves=($dynamicOverride -notcontains $target)
            $mechanism='encoded-ncer-attr2-palette-bank-candidate'
            $contextId=if($preserves){$mechanism}else{$mechanism+'-consumer-override-not-effective'}
            $consumerProof=$json.Serialize(@{
                Mechanism=$mechanism
                Cell=$target
                Bank=$bank
                BankSource='NCER attr2 PaletteBank'
                ConsumerPreservesEncodedBank=$preserves
                AdmitsGamePalette=$false
                NativeConsumerBinding=$false
                NcerSHA256=([string]$ncgrLayout['NcerSHA256'])
                NcgrSHA256=([string]$ncgrLayout['NcgrSHA256'])
                NclrSHA256=$NclrSHA256
                NclrBankOffset=$offset
                NclrBankByteLength=$BANK_BYTES
                SelectorByteScale=128
                Note=$(if($preserves){
                    'Candidate only. Evidence shows this consumer leaves the signed palette override at -1, so the NCER attr2 bank is the effective bank, but no native consumer binding and no admitted game palette is claimed.'
                }else{
                    'Candidate only, and the encoded bank is provably NOT the in-game bank for this cell: the consumer writes a non-negative signed palette override (+0x25, HP category 0/4/5/6) that swaps the OAM bank. Shown as the encoded bank, not as gameplay colours.'
                })
            })
            $context=@{Id=$contextId;Status=[DqixSymbolLibrary]::CandidateStatus;Png=$name
                SHA256=[DqixSymbolLibrary]::Hash($pngBytes);RgbaSHA256=$rgba
                PaletteFingerprint=[DqixSymbolLibrary]::Hash($slice);PaletteFingerprintMode='selected-rgb555-range-sha256'
                PaletteEncoding='RGB555-le16-standard-OBJ4-NCLR-bank'
                PaletteSourceIds=@('obj-bt3-root','battle-subset-battle-nclr-original-leaf');PaletteSourceId='battle-subset-battle-nclr-original-leaf'
                PaletteOffset=$offset;PaletteLength=$BANK_BYTES;Bank=$bank
                IndexZero='transparent'
                AlphaRule='Standard4bpp OBJ index0 transparent RGBA0; indices1..15 opaque. Candidate encoded NCER attr2 bank; NOT an admitted game palette.'
                ConsumerProof=$consumerProof
                EvidenceIds=@('battle-oam','battle-member-binding')
                ProofPath=$PackageRelative+'\proofs\obj-bt3-en-cell'+("{0:D3}" -f $target)+'.candidate.json'
                ProofSHA256=('0'*64)}
            $entry['Contexts']=@($context)
            $typedManifest=$json.Deserialize($json.Serialize($raw),[DqixSymbolManifest])
            $typedEntry=@($typedManifest.Entries|Where-Object Id -eq $entry['Id'])[0]
            $proof=@{SchemaVersion=1;Kind='independent-symbol-pixel-proof';SyntheticFixture=$false
                EntryId=$entry['Id'];ContextId=$contextId
                BindingSHA256=[DqixSymbolLibrary]::ComputeBinding($typedManifest,$typedEntry,$typedEntry.Contexts[0])
                ProofScope='Encoded NCER attr2 palette bank composition only; no native consumer binding and no admitted game palette.'
                IndependentRaster=@{NcerSHA256=([string]$ncgrLayout['NcerSHA256']);NcgrSHA256=([string]$ncgrLayout['NcgrSHA256']);NclrSHA256=$NclrSHA256
                    NclrBankOffset=$offset;Bank=$bank;Mapping=2;SelectorByteScale=128;Width=$res.Bitmap.Width;Height=$res.Bitmap.Height
                    RgbaSHA256=$rgba;MatchesReviewedPng=$true}}
            $proofPath=Join-Path $root $context['ProofPath']
            [IO.File]::WriteAllText($proofPath,$json.Serialize($proof),[Text.UTF8Encoding]::new($false))
            $context['ProofSHA256']=(Get-FileHash -LiteralPath $proofPath).Hash
            $candidates+=[pscustomobject]@{Id=$entry['Id'];ContextId=$contextId;Bank=$bank;EncodedBankEffective=$preserves
                Png=$name;PngSHA256=$context['SHA256'];RgbaSHA256=$rgba;PaletteOffset=$offset
                ProofPath=$context['ProofPath'];ProofSHA256=$context['ProofSHA256']}
        }finally{$res.Bitmap.Dispose()}
    }
    if($candidates.Count -ne $TargetCells.Count){throw 'Candidate context count differs from the requested targets.'}

    $raw['Coverage']='53 canonical identities;21 unchanged proven contexts;8 user-authorized grayscale native-index diagnostics (cells32..39);'+$candidates.Count+' additive encoded-NCER-attr2-bank candidate contexts (cells0..20,25,30,31) that admit no game palette and bind no native consumer;every candidate raster independently recomposed from the bound NCER/NCGR and obj_bt.NCLR bank and required to equal the reviewed PNG, with that same recomposition reproducing all 8 admitted proven rasters. Cell31 user semantic review does not certify a palette. No guessed semantics.'
    $raw['Producer']=$raw['Producer']+'; additive encoded-bank candidate contexts via Build-DqixSymbolCandidates'
    [IO.File]::WriteAllText("$out\manifest.json",$json.Serialize($raw),[Text.UTF8Encoding]::new($false))
    $pin=(Get-FileHash -LiteralPath "$out\manifest.json").Hash
    [IO.File]::Delete("$out\INCOMPLETE.txt")
    $candidate=[DqixSymbolLibrary]::new($root,$PackageRelative,$pin,$null)
    # The candidate class must load only with an explicit opt-in, and must render the exact packaged
    # pixels when it does; the proven/diagnostic classes must be untouched by its presence.
    foreach($item in $candidates){
        $blocked=$false
        try{$image=$candidate.ReadNative($item.Id,$item.ContextId,$false);$image.Dispose()}catch{$blocked=$true}
        if(!$blocked){throw "Candidate context $($item.Id) loaded without the explicit opt-in."}
        $image=$candidate.ReadNative($item.Id,$item.ContextId,$false,$true)
        try{if([DqixSymbolLibrary]::RgbaHash($image) -ine $item.RgbaSHA256){throw "Candidate render for $($item.Id) differs from its receipt."}}finally{$image.Dispose()}
    }
    foreach($entry in $candidate.Manifest.Entries){foreach($context in $entry.Contexts){
        if($context.Status -eq [DqixSymbolLibrary]::CandidateStatus){continue}
        $image=$candidate.ReadNative($entry.Id,$context.Id,$true);$image.Dispose()
    }}
    $validation=Confirm-DqixSerializedProtectedInputs $root $map $protected
    $receipt=@{Status='verified-additive-source-bound-encoded-bank-candidates-not-activated'
        SourcePackageRelative=$SourcePackageRelative;SourceManifestSHA256=$SourceManifestSHA256
        ManifestSHA256=$pin;PackageRelative=$PackageRelative
        CanonicalIdentities=53;UnchangedProvenContexts=21;UnchangedDiagnosticContexts=8;CandidateContexts=$candidates.Count
        PaletteAdmissionsAdded=0;NativeConsumerBindingsAdded=0;LauncherChanged=$false;Activated=$false
        AnchorRecomposition=@{CheckedCells=$anchorCells.Count;Matches=$anchorMatches;Detail=$anchors}
        EncodedBankEffectiveForInGameConsumer=@($candidates|Where-Object EncodedBankEffective).Count
        EncodedBankOverriddenByConsumer=@($candidates|Where-Object {$_.EncodedBankEffective -eq $false}).Count
        CandidateRenders=$candidates
        ProtectedInputs=$map;ProtectedValidation=$validation}
    [IO.File]::WriteAllText("$out\verification.json",($receipt|ConvertTo-Json -Depth 20),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status=$receipt.Status;PackageRelative=$PackageRelative;ManifestSHA256=$pin;ReceiptSHA256=(Get-FileHash -LiteralPath "$out\verification.json").Hash
        CandidateContexts=$candidates.Count;AnchorMatches="$anchorMatches/$($anchorCells.Count)"}
}catch{
    [IO.File]::WriteAllText("$out\INCOMPLETE.txt",'Candidate validation failed: '+$_.Exception.Message)
    throw
}
