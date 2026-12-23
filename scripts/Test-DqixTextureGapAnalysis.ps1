<#
.SYNOPSIS
Focused synthetic gap inventory tests; fixtures stay in a fresh owned work folder.
.DESCRIPTION
RealWrappedSources additionally snapshots only the five existing wrapped-source
candidate/occurrence identities and their pinned ledger ancestry into test evidence,
then independently proves each decoded native target remains represented.
.EXAMPLE
.\Test-DqixTextureGapAnalysis.ps1 -RealWrappedSources
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [switch]$RealWrappedSources
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$OutputDirectory){$OutputDirectory=New-DqixTestRun 'tga' -PathOnly;$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (@('DqixAssetContainers','DqixGraphics','DqixTextureEvidence','DqixCoverage','DqixGpcVerifier','DqixTextureGapAnalysis') |
        Where-Object { $_ -as [type] }) {
    $arguments=@('-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',$PSCommandPath,'-OutputDirectory',$OutputDirectory)
    if($RealWrappedSources){$arguments+='-RealWrappedSources'}
    try { & (Join-Path $PSHOME 'powershell.exe') @arguments; $isolatedExit = $LASTEXITCODE }
    finally { if($ownTestRoot){Clear-DqixTestRun -Path $OutputDirectory -Quiet} }
    if ($isolatedExit -ne 0) { throw "Isolated gap tests failed ($isolatedExit)." }
    return
}
$root = [IO.Path]::GetFullPath($OutputDirectory)
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $OutputDirectory -Quiet}; throw $failure }
if (Test-Path -LiteralPath $root) { throw 'Test output must be fresh.' }
[IO.Directory]::CreateDirectory("$root\manifests") | Out-Null
[IO.Directory]::CreateDirectory("$root\baseline") | Out-Null
$script:assertions = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "Assertion failed: $Message" }
    $script:assertions++
}
function U16([byte[]]$B, [int]$O, [int]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$V),0,$B,$O,2) }
function U32([byte[]]$B, [int]$O, [uint32]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes($V),0,$B,$O,4) }
function Text([byte[]]$B, [int]$O, [string]$V) {
    $vbytes = [Text.Encoding]::ASCII.GetBytes($V)
    [Buffer]::BlockCopy($vbytes,0,$B,$O,$vbytes.Length)
}
function Save([string]$Name, [byte[]]$B) { $p=Join-Path $root $Name; [IO.File]::WriteAllBytes($p,$B); return $p }
function Sprite([int]$Version=3, [int]$Shift=0, [int]$Parts=2) {
    $bits=if($Version -eq 3){4}else{8}
    $w=8 -shl $Shift; $size=$w*8*$bits/8
    $b=[byte[]]::new(12+$Parts*(8+$size)+36)
    U16 $b 0 1; U16 $b 2 $Version; U16 $b 4 $w; U16 $b 6 8; U16 $b 8 $Parts
    $offset=12
    for($p=0;$p -lt $Parts;$p++) {
        U16 $b ($offset+4) $Shift
        for($i=0;$i -lt $size;$i++) { $b[$offset+8+$i]=1 }
        $offset+=8+$size
    }
    U32 $b $offset 16; U16 $b ($offset+6) 31
    return ,$b
}
function Nitro([int]$Format) {
    $len=if($Format -eq 7){128}else{32}
    $b=[byte[]]::new(20+144+$len+512)
    Text $b 0 'BTX0'; U16 $b 4 0xfeff; U16 $b 6 1; U32 $b 8 $b.Length
    U16 $b 12 16; U16 $b 14 1; U32 $b 16 20
    Text $b 20 'TEX0'; U32 $b 24 ($b.Length-20); U16 $b 34 60
    U32 $b 40 144; U16 $b 68 64; U32 $b 72 104; U32 $b 76 (144+$len)
    $b[81]=1; U16 $b 96 8; U32 $b 100 ([uint32]$Format -shl 26); Text $b 108 'texture'
    $b[125]=1; U16 $b 140 4; Text $b 148 'colors'
    return ,$b
}
function Ncgr([uint32]$Mapping=0, [uint32]$Flags=0, [int]$Width=1) {
    $b=[byte[]]::new(80)
    Text $b 0 'RGCN'; U16 $b 4 0xfeff; U16 $b 6 0x100
    U32 $b 8 80; U16 $b 12 16; U16 $b 14 1
    Text $b 16 'RAHC'; U32 $b 20 64; U16 $b 24 1; U16 $b 26 $Width
    U32 $b 28 3; U32 $b 32 $Mapping; U32 $b 36 $Flags; U32 $b 40 32; U32 $b 44 24
    return ,$b
}
function Lz([byte[]]$Bytes) {
    $stream=[IO.MemoryStream]::new()
    $stream.WriteByte(16); $stream.WriteByte([byte]($Bytes.Length -band 255))
    $stream.WriteByte([byte](($Bytes.Length -shr 8) -band 255)); $stream.WriteByte([byte](($Bytes.Length -shr 16) -band 255))
    for($i=0;$i -lt $Bytes.Length;$i+=8){$stream.WriteByte(0);$stream.Write($Bytes,$i,[Math]::Min(8,$Bytes.Length-$i))}
    $b=$stream.ToArray();$stream.Dispose();return ,$b
}
function Pac([byte[]]$Bytes) {
    $step=(80+$Bytes.Length+15) -band (-bnot 15);$b=[byte[]]::new(2*$step+80)
    for($i=0;$i -lt 2;$i++){
        Text $b ($i*$step) ("texture$i.btx")
        U32 $b ($i*$step+64) 80;U32 $b ($i*$step+68) $Bytes.Length;U32 $b ($i*$step+72) $step
        [Buffer]::BlockCopy($Bytes,0,$b,($i*$step+80),$Bytes.Length)
    }
    return ,$b
}
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs","$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs",
    "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixCoverage.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixTextureGapAnalysis.cs") `
    -ReferencedAssemblies @('System.Drawing','System.Core','System.Web.Extensions')
$ledger=[Collections.Generic.List[object]]::new()
function Ledger([string]$Source, [string]$Name, [byte[]]$Bytes, [string]$Header, [string]$Format='', [string[]]$Aliases=@()) {
    $path=Save $Name $Bytes
    $ledger.Add([pscustomobject][ordered]@{
        LedgerKey=$Source; Source=$Source; LedgerSource=$Source; SHA256=[DqixAssetContainers]::Hash($Bytes)
        Path=$path; Header=$Header; Format=$Format; SourceAliases=(ConvertTo-Json -InputObject (@($Source)+$Aliases) -Compress)
        ArchiveChain='0/1'; MemberIndexChain='0/1'; Ancestor=''; Original='True'
        ArchiveMemberMetadata='{"Index":1}'; ProvenanceBindings='[]'
    })
    return $path
}
$sprite=Sprite
$path=Ledger 'archive::partial.spr' 'partial.spr' $sprite '....' 'SPR' @('archive > partial.spr')
$null=Ledger 'different-context::same.spr' 'same.spr' $sprite '....' 'SPR'
$null=Ledger 'policy.spr' 'policy.spr' $sprite '....' 'SPR'
$null=Ledger 'wide.spr' 'wide.spr' (Sprite 4 5 1) '....' 'SPR'
$null=Ledger 'direct.btx' 'direct.btx' (Nitro 7) 'BTX0'
$null=Ledger 'indexed.btx' 'indexed.btx' (Nitro 3) 'BTX0'
$nonascii=[byte[]](Nitro 7).Clone();$nonascii[108]=128
$null=Ledger 'nonascii.btx' 'nonascii.btx' $nonascii 'BTX0'
$postNul=[byte[]](Nitro 7).Clone();$postNul[123]=1
$null=Ledger 'post-nul.btx' 'post-nul.btx' $postNul 'BTX0'
$model=[byte[]]::new(28)
Text $model 0 'BMD0'; U16 $model 4 0xfeff; U16 $model 6 2; U32 $model 8 28
U16 $model 12 16; U16 $model 14 1; U32 $model 16 20; Text $model 20 'MDL0'; U32 $model 24 8
$null=Ledger 'no-texture.bmd' 'model.bmd' $model 'BMD0'
$null=Ledger 'ambiguous.ncgr' 'ambiguous.ncgr' (Ncgr 0x10) 'RGCN'
$null=Ledger 'unsupported.ncgr' 'unsupported.ncgr' (Ncgr 123) 'RGCN'
$null=Ledger 'linear-ambiguous.ncgr' 'linear-ambiguous.ncgr' (Ncgr 0 1 65535) 'RGCN'
$char=[byte[]]::new(48); Text $char 0 'CHAR'; U16 $char 4 1; U16 $char 6 1; U16 $char 8 1; U16 $char 10 0x7c00; U32 $char 12 32
$null=Ledger 'unbound.char' 'unbound.char' $char 'CHAR'
$null=Ledger 'bad-hash.spr' 'bad-hash.spr' $sprite '....' 'SPR'
$ledger[$ledger.Count-1].SHA256=('0'*64)
$null=Ledger 'outside.spr' 'outside.spr' $sprite '....' 'SPR'
$ledger[$ledger.Count-1].Path="$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs"
$null=Ledger 'missing.spr' 'missing.spr' $sprite '....' 'SPR'
Remove-Item -LiteralPath $ledger[$ledger.Count-1].Path
$null=Ledger 'invalid.spr' 'invalid.spr' ([byte[]]@(1,0,3,0)) '....' 'SPR'
$null=Ledger 'palette-only' 'palette.bin' ([byte[]]@(80,65,76,84)) 'PALT'
$nativeNitro=Nitro 7
$wrappedPath=Ledger 'wrapper.btx' 'wrapper.lz' (Lz $nativeNitro) '....' 'LZ10'
$wrappedHash=$ledger[$ledger.Count-1].SHA256
$ledger[$ledger.Count-1].MemberIndexChain='root'
$decodedPath=Ledger 'wrapper.btx > @lz10' 'wrapped-decoded.btx' $nativeNitro 'BTX0'
$ledger[$ledger.Count-1].Ancestor='wrapper.btx';$ledger[$ledger.Count-1].Original='False';$ledger[$ledger.Count-1].MemberIndexChain='0'
$duplicateRoot=Ledger 'duplicate.pac' 'duplicate.pac' (Pac $nativeNitro) '....' 'PAC'
$duplicateHash=$ledger[$ledger.Count-1].SHA256
$ledger[$ledger.Count-1].MemberIndexChain='root'
for($i=0;$i -lt 2;$i++){
    $null=Ledger "duplicate.pac > texture$i.btx" "duplicate-leaf$i.btx" $nativeNitro 'BTX0'
    $ledger[$ledger.Count-1].Ancestor='duplicate.pac';$ledger[$ledger.Count-1].Original='False';$ledger[$ledger.Count-1].MemberIndexChain=[string]$i
}
$null=Save 'unindexed-copy.btx' $nativeNitro
$ledger | Export-Csv -LiteralPath "$root\baseline\coverage.csv" -NoTypeInformation -Encoding UTF8
$native=[DqixGraphics]::ReadSprite($sprite).Frames[0].Parts[0]
$metadata=[ordered]@{
    DecodedSHA256=[DqixAssetContainers]::Hash($sprite); FrameIndex=0; PartIndex=0
    PixelOffset=$native.PixelOffset; PixelLength=$native.Pixels.Length; Width=8; Height=8
    PaletteSHA256='embedded'; PaletteOffset=96
} | ConvertTo-Json -Compress
$image=Save 'existing.png' ([byte[]]@(1))
$row=[pscustomobject][ordered]@{
    Source='archive > partial.spr'; Kind='sprite-part'; ReplacementMetadata=$metadata
    SourceTexture='part'; Palette='embedded'; PaletteSource='archive > partial.spr'; Layout='frame=0; part=0'
    Bindings='context-A'; ImagePath=$image; AssetId='asset1'; Language='Neutral'; Evidence='fixture'
    SourcePath=$path;SourceSHA256=[DqixAssetContainers]::Hash($sprite)
}
$wrappedRow=$row.PSObject.Copy();$wrappedRow.Source='wrapper.btx';$wrappedRow.Kind='nitro-texture'
$wrappedRow.SourceTexture='presentation-only';$wrappedRow.SourcePath=$wrappedPath;$wrappedRow.SourceSHA256=$wrappedHash
$nameBytes=[byte[]]::new(16);Text $nameBytes 0 'texture'
$wrappedMetadata=[ordered]@{
    SourceSHA256=$wrappedHash;DecodedSHA256=[DqixAssetContainers]::Hash($nativeNitro)
    DecodedRelativePath='wrapped-decoded.btx';TextureEntryIndex=0;TextureBlockOffset=20
    PixelOffset=164;PixelLength=128;Width=8;Height=8
    TextureNameBytes=[Convert]::ToBase64String($nameBytes)
}
$wrappedRow.ReplacementMetadata=$wrappedMetadata|ConvertTo-Json -Compress
@($row,$wrappedRow) | Export-Csv -LiteralPath "$root\manifests\occurrences.csv" -NoTypeInformation -Encoding UTF8
$candidate=$row.PSObject.Copy(); $candidate.Source='different-context::same.spr'; $candidate.Palette='context-B'; $candidate.AssetId=''
$wrong=$row.PSObject.Copy(); $wrong.ReplacementMetadata=$metadata.Replace('"PixelOffset":20','"PixelOffset":21')
$missingImage=$row.PSObject.Copy()
$missingMetadata=$metadata | ConvertFrom-Json
$missingMetadata.PartIndex=1; $missingMetadata.PixelOffset=60
$missingImage.ReplacementMetadata=$missingMetadata | ConvertTo-Json -Compress
$missingImage.ImagePath="$root\not-an-image.png"
$malformed=$row.PSObject.Copy(); $malformed.ReplacementMetadata='{"broken"'
$wrongWrapper=$wrappedRow.PSObject.Copy();$wrongWrapper.SourceSHA256='0'*64
$wrongDecoded=$wrappedRow.PSObject.Copy()
$wrongDecoded.ReplacementMetadata=$wrongDecoded.ReplacementMetadata.Replace('wrapped-decoded.btx','partial.spr')
$ambiguous=$wrappedRow.PSObject.Copy();$ambiguous.Source='duplicate.pac';$ambiguous.SourcePath=$duplicateRoot;$ambiguous.SourceSHA256=$duplicateHash
$duplicateMetadata=$wrappedRow.ReplacementMetadata|ConvertFrom-Json;$duplicateMetadata.SourceSHA256=$duplicateHash;$duplicateMetadata.DecodedRelativePath='unindexed-copy.btx'
$ambiguous.ReplacementMetadata=$duplicateMetadata|ConvertTo-Json -Compress
$wrongName=$wrappedRow.PSObject.Copy()
$wrongNameMetadata=$wrappedRow.ReplacementMetadata|ConvertFrom-Json
$wrongNameBytes=[byte[]]$nameBytes.Clone();$wrongNameBytes[15]=1
$wrongNameMetadata.TextureNameBytes=[Convert]::ToBase64String($wrongNameBytes)
$wrongName.ReplacementMetadata=$wrongNameMetadata|ConvertTo-Json -Compress
$malformedName=$wrappedRow.PSObject.Copy()
$malformedNameMetadata=$wrappedRow.ReplacementMetadata|ConvertFrom-Json
$malformedNameMetadata.TextureNameBytes='invalid-base64'
$malformedName.ReplacementMetadata=$malformedNameMetadata|ConvertTo-Json -Compress
@($candidate,$wrong,$missingImage,$malformed,$wrongWrapper,$wrongDecoded,$ambiguous,$wrongName,$malformedName) | Export-Csv -LiteralPath "$root\manifests\candidates.csv" -NoTypeInformation -Encoding UTF8
@([pscustomobject]@{AssetId='asset1';Path='..\existing.png'}) | Export-Csv -LiteralPath "$root\manifests\assets.csv" -NoTypeInformation -Encoding UTF8
@([pscustomobject]@{Source='partial.spr';Reason='collector/classification/language-review'},
    [pscustomobject]@{Source='policy.spr';Reason='Non-English or uncertain text language.'}) |
    Export-Csv -LiteralPath "$root\manifests\review.csv" -NoTypeInformation -Encoding UTF8
& "$PSScriptRoot\Analyze-DqixTextureGaps.ps1" -WorkspaceDirectory $root -CoveragePath "$root\baseline\coverage.csv" -ManifestDirectory "$root\manifests" -OutputDirectory "$root\inventory" | Out-Null
$targets=@(Import-Csv "$root\inventory\targets.csv")
$resources=@(Import-Csv "$root\inventory\resources.csv")
$matches=@(Import-Csv "$root\inventory\matches.csv")
$errors=@(Import-Csv "$root\inventory\errors.csv")
$bindings=@(Import-Csv "$root\inventory\identity-bindings.csv")
$summary=Get-Content "$root\inventory\summary.json" -Raw | ConvertFrom-Json
Assert (@($targets | Where-Object {$_.Source -eq 'archive::partial.spr' -and $_.Status -eq 'represented-known-context'}).Count -eq 1) 'verified alias occurrence matches exact part'
Assert (@($targets | Where-Object {$_.Source -eq 'archive::partial.spr' -and $_.Status -eq 'verified-native-target-no-mapped-image'}).Count -eq 1) 'partial export detects remaining part'
Assert (@($targets | Where-Object {$_.Source -eq 'archive::partial.spr' -and $_.Candidates -ne '0'}).Count -eq 0) 'wrong native offset and absent image cannot establish target coverage'
Assert (@($errors | Where-Object Stage -eq 'manifest-metadata').Count -eq 1) 'malformed manifest metadata parse error retained'
Assert ($summary.PartiallyRepresentedResources -eq 1) 'partial source counted'
Assert (@($targets | Where-Object {$_.Source -eq 'different-context::same.spr' -and $_.Occurrences -ne '0'}).Count -eq 0) 'duplicate bytes never inherit another source occurrence'
Assert (@($targets | Where-Object {$_.Source -eq 'different-context::same.spr' -and $_.Status -eq 'candidate-not-in-cohort'}).Count -eq 1) 'candidate-only context is distinct from missing PNG'
Assert (@($matches | Where-Object Palette -eq 'context-B').Count -eq 1) 'different palette context retained'
Assert (@($targets|Where-Object {$_.Source -eq 'wrapper.btx > @lz10' -and $_.Status -eq 'represented-known-context'}).Count -eq 1) 'wrapper source occurrence matches independently verified decoded native leaf'
Assert (@($bindings|Where-Object Status -eq 'verified-ancestor-decoded-target').Count -eq 1) 'ancestor/index/decoded path proof recorded'
Assert (@($bindings|Where-Object Error -like '*declared source SHA256*').Count -eq 1) 'wrapper hash mismatch explicitly rejected'
Assert (@($bindings|Where-Object Error -like '*DecodedRelativePath bytes differ*').Count -eq 1) 'wrong decoded physical bytes explicitly rejected'
Assert (@($bindings|Where-Object Error -like '*duplicate native leaf hashes*').Count -eq 2) 'duplicate same-hash ancestor contexts never joined by hash alone'
Assert (@($bindings|Where-Object Error -like '*all 16 raw bytes*').Count -eq 2) 'wrong post-NUL and malformed raw-name metadata cannot be rescued by display names'
Assert (@($targets|Where-Object {$_.Source -eq 'wrapper.btx > @lz10' -and $_.TextureNameBytes -eq [Convert]::ToBase64String($nameBytes) -and $_.TextureEntryIndex -eq '0' -and $_.TextureBlockOffset -eq '20'}).Count -eq 1) 'native raw name and exact entry/block identity retained'
Assert (@($matches|Where-Object {$_.ObservedSource -eq 'wrapper.btx' -and $_.SourceTexture -eq 'presentation-only'}).Count -eq 1) 'correct raw name binds native entry independently of display text'
Assert (@($errors|Where-Object {$_.Source -eq 'nonascii.btx' -and $_.Error -like '*existing bounded reader*'}).Count -eq 1) 'non-ASCII reader blocker retained without widening parser'
Assert (@($errors|Where-Object {$_.Source -eq 'post-nul.btx' -and $_.Error -like '*fixed-width Nitro name*'}).Count -eq 1) 'nonzero post-NUL raw bytes remain parser blocker'
$opaqueName=[byte[]]::new(16);$opaqueName[0]=128;$opaqueName[7]=129
Assert ([DqixTextureGapAnalysis]::RawNameEquals($opaqueName,[Convert]::ToBase64String($opaqueName))) 'raw equality preserves arbitrary bytes without display decoding'
$differentName=[byte[]]$opaqueName.Clone();$differentName[15]=1
Assert (![DqixTextureGapAnalysis]::RawNameEquals($opaqueName,[Convert]::ToBase64String($differentName))) 'all bytes after embedded NUL participate in equality'
Assert (![DqixTextureGapAnalysis]::RawNameEquals($opaqueName,[Convert]::ToBase64String([byte[]]::new(15)))) 'raw names require exactly 16 bytes'
Assert (![DqixTextureGapAnalysis]::RawNameEquals($opaqueName,'invalid-base64')) 'malformed raw key rejected'
Assert (![DqixTextureGapAnalysis]::RawNameEquals($opaqueName,(' '*129))) 'raw-key decoding is bounded before allocation'
Assert (@($targets|Where-Object {$_.Source -like 'duplicate.pac >*' -and $_.Status -eq 'identity-evidence-needed'}).Count -eq 2) 'ambiguous mappings are identity blockers, not strong missing images'
Assert (@($targets | Where-Object {$_.Source -eq 'policy.spr' -and $_.Status -eq 'policy-review-not-image-gap'}).Count -eq 2) 'explicit language reviews are not missing PNGs'
Assert (@($resources | Where-Object Disposition -eq 'model-no-embedded-textures').Count -eq 1) 'model without TEX0 is not missing texture'
Assert (@($targets | Where-Object Source -eq 'no-texture.bmd').Count -eq 0) 'no invented model targets'
Assert (@($targets | Where-Object {$_.Source -eq 'direct.btx' -and $_.Status -eq 'verified-native-target-no-mapped-image'}).Count -eq 1) 'embedded direct native texture positive'
Assert (@($targets | Where-Object {$_.Source -eq 'indexed.btx' -and $_.Status -eq 'evidence-needed'}).Count -eq 1) 'indexed texture requires palette binding'
Assert (@($targets | Where-Object {$_.Source -eq 'wide.spr' -and $_.Status -eq 'evidence-needed'}).Count -eq 1) 'wide sprite needs layout evidence'
Assert (@($targets | Where-Object {$_.Source -eq 'ambiguous.ncgr' -and $_.Status -eq 'evidence-needed'}).Count -eq 1) 'display geometry is not native layout'
Assert (@($targets | Where-Object {$_.Source -eq 'unbound.char' -and $_.Status -eq 'evidence-needed'}).Count -eq 1) 'native CHAR has palette evidence blocker'
Assert (@($errors | Where-Object Error -like '*hash-mismatch*').Count -eq 1) 'leaf hash mismatch explicit'
Assert (@($errors | Where-Object Error -like '*path-outside-workspace*').Count -eq 1) 'outside leaf path rejected before read'
Assert (@($errors | Where-Object Error -like '*Original root path missing*').Count -eq 1) 'missing original root has explicit resolver blocker'
Assert (@($errors | Where-Object Source -eq 'unsupported.ncgr').Count -eq 1) 'unsupported mapping parse error retained'
Assert (@($errors | Where-Object Source -eq 'linear-ambiguous.ncgr').Count -eq 1) 'ambiguous linear pitch rejected'
Assert (@($errors | Where-Object Source -eq 'invalid.spr').Count -eq 1) 'malformed sprite rejected'
Assert (@($resources | Where-Object Disposition -eq 'dependency-or-usage-only').Count -eq 1) 'palette is dependency only'
Assert $summary.InputsUnchanged 'input manifests unchanged'
foreach($name in @('targets','resources','matches','errors','families','ranked-gaps','identity-bindings','unmatched-occurrences')) {
    $parsed=Get-Content "$root\inventory\$name.json" -Raw | ConvertFrom-Json
    $csv=@(Import-Csv "$root\inventory\$name.csv")
    Assert (@($parsed).Count -eq $csv.Count) "$name JSON/CSV parity"
}
if($RealWrappedSources){
    $real=Join-Path $root 'real-wrapped'
    $input=Join-Path $real 'inputs'
    $manifests=Join-Path $input 'manifests'
    [IO.Directory]::CreateDirectory($manifests)|Out-Null
    $baseline=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\viewer-checkpoint-20261012\cohort\manifests'
    $names=@('d07m00clf06','h05m01gds09','h11m01gds09','m09m12wal01','x01m05flw01')
    $sources=@(
        'data\map\D07M01.ambl > D07M01T1.nsbtx',
        'data\map\H05.ambl > H05M01T1.nsbtx',
        'data\map\H11.ambl > H11M01T1.nsbtx',
        'data\map\M09M12.ambl > M09M12T1.nsbtx',
        'data\map\X01M05.ambl > X01M05T1.nsbtx'
    )
    $expectedIds=@('TEXTURE_EXPORT:a028743','TEXTURE_EXPORT:a030951','TEXTURE_EXPORT:a031016','TEXTURE_EXPORT:a032333','TEXTURE_EXPORT:a034742')
    $expectedImages=@('i0011983.png','i0017042.png','i0017175.png','i0019713.png','i0024378.png')
    $candidates=@(Import-Csv "$baseline\candidates.csv"|Where-Object {$_.Source -in $sources -and $_.SourceTexture -in $names})
    $occurrences=@(Import-Csv "$baseline\occurrences.csv"|Where-Object {$_.Source -in $sources -and $_.SourceTexture -in $names})
    Assert ($candidates.Count -eq 5) 'five existing wrapped-source candidate identities retained'
    Assert ($occurrences.Count -eq 5) 'five existing wrapped-source occurrences retained'
    for($i=0;$i -lt 5;$i++){
        $candidate=@($candidates|Where-Object SourceTexture -eq $names[$i])
        $occurrence=@($occurrences|Where-Object SourceTexture -eq $names[$i])
        Assert ($candidate.Count -eq 1 -and $candidate[0].OriginalId -eq $expectedIds[$i]) 'exact baseline original candidate identity pinned'
        Assert ($occurrence.Count -eq 1 -and $occurrence[0].OriginalId -eq $expectedIds[$i] -and $occurrence[0].Language -eq 'Neutral') 'exact neutral baseline occurrence identity pinned'
        Assert ([IO.Path]::GetFileName($candidate[0].ImagePath) -eq $expectedImages[$i]) 'exact original TEXTURE_CANDIDATES PNG identity pinned'
    }
    $assetIds=@($occurrences.AssetId)
    $assets=@(Import-Csv "$baseline\assets.csv"|Where-Object AssetId -in $assetIds)
    foreach($asset in $assets){
        $asset.Path=[IO.Path]::GetFullPath((Join-Path $baseline $asset.Path))
    }
    $assets|Export-Csv "$manifests\assets.csv" -NoTypeInformation -Encoding UTF8
    $candidates|Export-Csv "$manifests\candidates.csv" -NoTypeInformation -Encoding UTF8
    $occurrences|Export-Csv "$manifests\occurrences.csv" -NoTypeInformation -Encoding UTF8
    Get-Content "$baseline\review.csv" -TotalCount 1|Set-Content "$manifests\review.csv" -Encoding UTF8
    $coverage=Import-Csv "$PSScriptRoot\TEXTURE_LIBRARY_V2.work\coverage-provenance-bound-20261012\coverage.csv"
    $indexed=@{};foreach($entry in $coverage){$indexed[$entry.LedgerSource]=$entry}
    $selected=[Collections.Generic.List[object]]::new()
    $chosen=@{}
    $nativeSources=@{}
    foreach($c in $candidates){
        $m=$c.ReplacementMetadata|ConvertFrom-Json
        $leaf=@($coverage|Where-Object {$_.Ancestor -eq $c.Source -and $_.SHA256 -eq $m.DecodedSHA256 -and $_.Header -eq 'BTX0'})
        Assert ($leaf.Count -eq 1) 'one indexed native decoded leaf per wrapped candidate'
        Assert ($leaf[0].Source -ne $c.Source) 'real native leaf source deliberately differs from wrapper candidate source'
        Assert ($c.SourceSHA256 -ne $m.DecodedSHA256) 'wrapper SourceSHA256 is not incorrectly substituted for decoded leaf SHA256'
        $nativeSources[$c.SourceTexture]=$leaf[0].Source
        $entry=$leaf[0]
        while($null -ne $entry){
            if(!$chosen.ContainsKey($entry.LedgerKey)){$chosen[$entry.LedgerKey]=$true;$selected.Add($entry)}
            if(!$entry.Ancestor){break}
            $entry=$indexed[$entry.Ancestor]
        }
    }
    $selected.ToArray()|Export-Csv "$input\coverage.csv" -NoTypeInformation -Encoding UTF8
    & "$PSScriptRoot\Analyze-DqixTextureGaps.ps1" -WorkspaceDirectory $PSScriptRoot `
        -CoveragePath "$input\coverage.csv" -ManifestDirectory $manifests -OutputDirectory "$real\inventory"|Out-Null
    $realTargets=@(Import-Csv "$real\inventory\targets.csv"|Where-Object Name -in $names)
    $realBindings=@(Import-Csv "$real\inventory\identity-bindings.csv")
    $realSummary=Get-Content "$real\inventory\summary.json" -Raw|ConvertFrom-Json
    Assert ($realSummary.InputOccurrenceRows -eq 5 -and $realSummary.MatchedOccurrenceRows -eq 5 -and $realSummary.UnmatchedOccurrenceRows -eq 0) 'zero orphaned existing occurrences in wrapped-source regression'
    Assert ($realTargets.Count -eq 5) 'all five actual direct-color native targets enumerated'
    $proof=[Collections.Generic.List[object]]::new()
    foreach($c in $candidates){
        $target=@($realTargets|Where-Object {$_.Name -eq $c.SourceTexture -and $_.Source -eq $nativeSources[$c.SourceTexture]})
        Assert ($target.Count -eq 1 -and $target[0].Status -eq 'represented-known-context') 'real wrapped source is represented, never a strong missing target'
        Assert ($target[0].Candidates -eq '1' -and $target[0].Occurrences -eq '1') 'existing wrapped candidate and occurrence both join exact native target'
        $binding=@($realBindings|Where-Object {$_.LeafSource -eq $target[0].Source -and $_.ObservedSource -eq $c.Source -and $_.Manifest -eq 'occurrences'})
        Assert ($binding.Count -eq 1 -and $binding[0].Status -eq 'verified-ancestor-decoded-target') 'real original-root/index/decoded-byte proof present'
        $proof.Add([pscustomobject]@{Source=$c.Source;NativeLeafSource=$target[0].Source;SourceTexture=$c.SourceTexture
            SourcePath=$c.SourcePath;Palette=$c.Palette;Kind=$c.Kind;Layout=$c.Layout;OriginalId=$c.OriginalId
            TargetId=$target[0].TargetId;Status=$target[0].Status;Candidates=$target[0].Candidates;Occurrences=$target[0].Occurrences})
    }
    $proof.ToArray()|Export-Csv "$real\regression-proof.csv" -NoTypeInformation -Encoding UTF8
    $proof.ToArray()|ConvertTo-Json -Depth 6|Set-Content "$real\regression-proof.json" -Encoding UTF8
    Assert (@($realTargets|Where-Object Status -eq 'verified-native-target-no-mapped-image').Count -eq 0) 'zero false strong gaps for the five existing occurrences'
}
@{Assertions=$script:assertions;Status='passed';RealWrappedSources=[bool]$RealWrappedSources}|
    ConvertTo-Json|Set-Content "$root\test-summary.json" -Encoding UTF8
Write-Host "$script:assertions assertions passed. Evidence: $root"
if($ownTestRoot){Clear-DqixTestRun -Path $OutputDirectory -Quiet}
