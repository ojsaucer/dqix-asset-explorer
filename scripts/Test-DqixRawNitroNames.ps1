[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [switch]$SevenCurrentSources
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$OutputDirectory){$OutputDirectory=New-DqixTestRun 'rn' -PathOnly;$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $root) { throw 'Test evidence must be fresh.' }
if (!$root.StartsWith((Get-DqixTestOutputRoot) + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Evidence must stay inside the test output root.' }
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $root -Quiet}; throw $failure }
[IO.Directory]::CreateDirectory($root) | Out-Null
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs","$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs",
    "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs",
    "$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixCoverage.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixTextureGapAnalysis.cs") `
    -ReferencedAssemblies @('System.Drawing','System.Core','System.Web.Extensions')
$script:assertions = 0
function Assert([bool]$Ok,[string]$Message) {
    if (!$Ok) { throw "Assertion failed: $Message" }
    $script:assertions++
}
function U16([byte[]]$B,[int]$O,[int]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$V),0,$B,$O,2) }
function U32([byte[]]$B,[int]$O,[uint32]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes($V),0,$B,$O,4) }
function Text([byte[]]$B,[int]$O,[string]$V) {
    $vbytes=[Text.Encoding]::ASCII.GetBytes($V); [Buffer]::BlockCopy($vbytes,0,$B,$O,$vbytes.Length)
}
function Save([string]$Name,[byte[]]$B) {
    $p=Join-Path $root $Name; [IO.File]::WriteAllBytes($p,$B); return $p
}
function Fixture {
    $b=[byte[]]::new(804)
    Text $b 0 'BTX0'; U16 $b 4 0xfeff; U16 $b 6 1; U32 $b 8 $b.Length
    U16 $b 12 16; U16 $b 14 1; U32 $b 16 20
    Text $b 20 'TEX0'; U32 $b 24 784; U16 $b 32 16; U16 $b 34 60; U32 $b 40 144
    U16 $b 68 64; U32 $b 72 104; U32 $b 76 272
    $b[81]=1; U16 $b 82 44; U16 $b 84 8; U16 $b 86 16
    U16 $b 96 8; U16 $b 98 12; U32 $b 100 ([uint32]7 -shl 26); Text $b 108 'same'
    $b[125]=1; U16 $b 126 40; U16 $b 128 8; U16 $b 130 16
    U16 $b 140 4; U16 $b 142 8; Text $b 148 'palette'
    return ,$b
}
function Reject([string]$Name,[byte[]]$B,[bool]$Strict=$false) {
    $p=Save $Name $B; $errorText=''
    try {
        if($Strict){$null=[DqixTextureEvidence]::Read($p)}
        else{$null=[DqixTextureEvidence]::ReadRawNamesForInspection($p)}
    } catch { $errorText=$_.Exception.GetBaseException().Message }
    Assert ($errorText -ne '') "reject $Name"
    return [pscustomobject]@{Case=$Name;Strict=$Strict;Error=$errorText}
}
$negative=[Collections.Generic.List[object]]::new()
$b=Fixture; $p=Save 'ascii.btx' $b
$strict=[DqixTextureEvidence]::Read($p); $raw=[DqixTextureEvidence]::ReadRawNamesForInspection($p)
Assert ($strict.Textures[0].Name -eq 'same' -and $raw.Textures[0].Name -eq 'same') 'old ASCII behavior preserved'
Assert ([DqixTextureGapAnalysis]::Inspect($p,$b,'BTX0',$true).Targets[0].RawInspection -eq $false) 'opt-in never widens already strict-valid sources'
$b=Fixture; $b[108]=0x82; $b[109]=0xa0; $b[148]=0xff; $p=Save 'nonascii.btx' $b
$negative.Add((Reject 'nonascii-strict.btx' $b $true))
$r=[DqixTextureEvidence]::ReadRawNamesForInspection($p)
Assert ($r.Textures[0].Name -eq '' -and $r.Palettes[0].Name -eq '') 'opaque texture and palette have no invented presentation key'
Assert ($r.Textures[0].NameBytes[0] -eq 0x82 -and $r.Textures[0].NameBytes[1] -eq 0xa0 -and $r.Palettes[0].NameBytes[0] -eq 0xff) 'non-ASCII raw slots retained'
$inspection=[DqixTextureGapAnalysis]::Inspect($p,$b,'BTX0',$true)
Assert ($inspection.Targets[0].RawInspection -and $inspection.Targets[0].Need -like '*inspection-only*') 'even direct color raw inspection stays binding-evidence-needed'
$rejected=$false
try{$null=[DqixTextureGapAnalysis]::Inspect($p,$b,'BTX0')}catch{$rejected=$true}
Assert $rejected 'gap default still strict'
$b=Fixture; $b[123]=1; $p=Save 'postnul.btx' $b
$negative.Add((Reject 'postnul-strict.btx' $b $true))
$r=[DqixTextureEvidence]::ReadRawNamesForInspection($p)
Assert ($r.Textures[0].NameBytes[4] -eq 0 -and $r.Textures[0].NameBytes[15] -eq 1 -and $r.Textures[0].Name -eq '') 'nonzero bytes after embedded NUL preserved'
$first=$r.Textures[0].NameBytes
$b[123]=2; $p=Save 'collision.btx' $b
$second=[DqixTextureEvidence]::ReadRawNamesForInspection($p).Textures[0].NameBytes
Assert (![DqixTextureGapAnalysis]::RawNameEquals($first,[Convert]::ToBase64String($second))) 'identical pre-NUL text does not collide'
Assert ([DqixTextureGapAnalysis]::RawNameEquals($first,[Convert]::ToBase64String($first))) 'exact raw match accepted'
Assert ($r.Textures[0].NameOffset -eq 108 -and $r.Palettes[0].NameOffset -eq 148 -and $r.Textures[0].DataOffset -eq 164 -and $r.Textures[0].EntryIndex -eq 0 -and $r.Textures[0].BlockOffset -eq 20) 'exact name/pixel/block/index ranges retained'
foreach($case in @('dictionary-offset','name-offset','dictionary-size','stride','payload-offset','payload-size','palette-offset','block-offset','block-size','byte-order','truncated-slot','overlap-dictionaries','overlap-payload')) {
    $b=Fixture
    switch($case) {
        'dictionary-offset' { U16 $b 34 780 }
        'name-offset' { U16 $b 98 11 }
        'dictionary-size' { U16 $b 82 43 }
        'stride' { U16 $b 96 4 }
        'payload-offset' { U32 $b 40 783 }
        'payload-size' { U16 $b 32 1 }
        'palette-offset' { U16 $b 144 64 }
        'block-offset' { U32 $b 16 12 }
        'block-size' { U32 $b 24 785 }
        'byte-order' { U16 $b 4 0xfffe }
        'truncated-slot' { $b[81]=30 }
        'overlap-dictionaries' { U32 $b 72 60 }
        'overlap-payload' { U32 $b 76 144 }
    }
    $negative.Add((Reject "$case.btx" $b))
}
[IO.Directory]::CreateDirectory("$root\manifests") | Out-Null
[IO.Directory]::CreateDirectory("$root\baseline") | Out-Null
$postPath=Join-Path $root 'postnul.btx'
$hash=[DqixAssetContainers]::Hash([IO.File]::ReadAllBytes($postPath))
@([pscustomobject]@{LedgerKey='postnul.btx';Source='postnul.btx';LedgerSource='postnul.btx';SHA256=$hash;Path=$postPath;Header='BTX0';Format='';SourceAliases='["postnul.btx"]';ArchiveChain='root';MemberIndexChain='root';Ancestor='';Original='True';ProvenanceBindings='[]'}) |
    Export-Csv "$root\baseline\coverage.csv" -NoTypeInformation -Encoding UTF8
$image=Save 'existing.png' ([Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aWQAAAABJRU5ErkJggg=='))
$candidateRows=[Collections.Generic.List[object]]::new()
foreach($key in @('exact','collision','legacy')) {
    $metadata=[ordered]@{DecodedSHA256=$hash;TextureBlockOffset=20;TextureEntryIndex=0;PixelOffset=164;PixelLength=128;Width=8;Height=8}
    if($key -ne 'legacy'){$metadata.TextureNameBytes=[Convert]::ToBase64String($(if($key -eq 'exact'){$first}else{$second}))}
    $candidateRows.Add([pscustomobject]@{Source='postnul.btx';Kind='nitro-texture';SourceTexture='same';ReplacementMetadata=($metadata|ConvertTo-Json -Compress);ImagePath=$image})
}
$candidateRows|Export-Csv "$root\manifests\candidates.csv" -NoTypeInformation -Encoding UTF8
'"Source","Kind","ReplacementMetadata"'|Set-Content "$root\manifests\occurrences.csv" -Encoding UTF8
'"AssetId","Path"'|Set-Content "$root\manifests\assets.csv" -Encoding UTF8
'"Source","Reason"'|Set-Content "$root\manifests\review.csv" -Encoding UTF8
[DqixTextureGapAnalysis]::Run($root,"$root\baseline\coverage.csv","$root\manifests","$root\raw-inventory",$true)
$targets=@(Import-Csv "$root\raw-inventory\targets.csv")
$matches=@(Import-Csv "$root\raw-inventory\matches.csv")
$bindings=@(Import-Csv "$root\raw-inventory\identity-bindings.csv")
Assert ($targets.Count -eq 1 -and $targets[0].Status -eq 'evidence-needed' -and $targets[0].Candidates -eq '1') 'exact raw metadata can be accounted without upgrading evidence-needed status'
Assert ($matches.Count -eq 1) 'only byte-exact candidate matches'
Assert (@($bindings|Where-Object Status -eq 'identity-mismatch').Count -eq 2) 'post-NUL collision and legacy display-only candidate both blocked'
[DqixTextureGapAnalysis]::Run($root,"$root\baseline\coverage.csv","$root\manifests","$root\strict-inventory")
Assert (@(Import-Csv "$root\strict-inventory\targets.csv").Count -eq 0 -and @(Import-Csv "$root\strict-inventory\errors.csv").Count -eq 1) 'default full inventory still rejects raw names'
$real=[Collections.Generic.List[object]]::new()
if($SevenCurrentSources) {
    $casePath="$PSScriptRoot\TEXTURE_LIBRARY_V2.work\coverage-first-final-gaps-20261013\errors.json"
    $coveragePath="$PSScriptRoot\TEXTURE_LIBRARY_V2.work\coverage-first-neutral-audit-20261013\coverage.csv"
    $cases=Get-Content $casePath -Raw | ConvertFrom-Json
    Assert ($cases.Count -eq 7) 'bounded seven-case inventory'
    $sources=@($cases|ForEach-Object Source)
    $rows=@(Import-Csv $coveragePath|Where-Object {$_.Source -in $sources})
    foreach($case in $cases) {
        $path=Join-Path $PSScriptRoot $case.Path; $bytes=[IO.File]::ReadAllBytes($path)
        $hash=[DqixAssetContainers]::Hash($bytes)
        $row=@($rows|Where-Object {$_.Source -eq $case.Source -and $_.SHA256 -eq $hash})
        Assert ($row.Count -eq 1) 'case pinned to unique current coverage identity'
        $strictError=''
        try{$null=[DqixTextureEvidence]::Read($path)}catch{$strictError=$_.Exception.GetBaseException().Message}
        Assert ($strictError -eq 'Non-ASCII Nitro name needs review.') 'original strict symptom reproduced'
        $r=[DqixTextureEvidence]::ReadRawNamesForInspection($path)
        $entries=[Collections.Generic.List[object]]::new()
        foreach($kind in @('texture','palette')) {
            $items=if($kind -eq 'texture'){$r.Textures}else{$r.Palettes}
            foreach($entry in $items) {
                $slot=[byte[]]::new(16); [Buffer]::BlockCopy($bytes,$entry.NameOffset,$slot,0,16)
                Assert ([DqixTextureGapAnalysis]::RawNameEquals($slot,[Convert]::ToBase64String($entry.NameBytes))) 'real raw slot equals exact native bytes'
                if($kind -eq 'texture') {
                    $pixels=[byte[]]::new($entry.Data.Length);[Buffer]::BlockCopy($bytes,$entry.DataOffset,$pixels,0,$pixels.Length)
                    Assert ([DqixAssetContainers]::Hash($pixels) -eq [DqixAssetContainers]::Hash($entry.Data)) 'real texture range equals exact native bytes'
                    if($entry.Extra.Length -gt 0) {
                        $extra=[byte[]]::new($entry.Extra.Length);[Buffer]::BlockCopy($bytes,$entry.ExtraOffset,$extra,0,$extra.Length)
                        Assert ([DqixAssetContainers]::Hash($extra) -eq [DqixAssetContainers]::Hash($entry.Extra)) 'real compressed auxiliary range equals exact native bytes'
                    }
                }
                $entries.Add([pscustomobject][ordered]@{Kind=$kind;BlockOffset=$entry.BlockOffset;EntryIndex=$entry.EntryIndex;NameOffset=$entry.NameOffset;NameLength=16;NameBytes=[Convert]::ToBase64String($entry.NameBytes);NameHex=[BitConverter]::ToString($entry.NameBytes);StrictDisplay=$entry.Name;DataOffset=$entry.DataOffset})
            }
        }
        $inspection=[DqixTextureGapAnalysis]::Inspect($path,$bytes,$row[0].Header,$true)
        Assert ($inspection.Targets.Count -eq $r.Textures.Count -and @($inspection.Targets|Where-Object {!$_.RawInspection -or $_.Need -notlike '*inspection-only*'}).Count -eq 0) 'all real targets remain raw inspection evidence-needed'
        Assert ([DqixAssetContainers]::Hash([IO.File]::ReadAllBytes($path)) -eq $hash) 'original bytes unchanged'
        $real.Add([pscustomobject][ordered]@{Source=$case.Source;Path=$case.Path;LedgerKey=$row[0].LedgerKey;SHA256=$hash;StrictError=$strictError;StructuralResult='bounded-raw-inspection-valid';Textures=$r.Textures.Count;Palettes=$r.Palettes.Count;Targets=$inspection.Targets;Entries=$entries})
    }
    Assert (($real|Measure-Object Textures -Sum).Sum -eq 61 -and ($real|Measure-Object Palettes -Sum).Sum -eq 61) 'seven sources contain exactly 61 textures and 61 palettes'
    [ordered]@{CaseInputSHA256=(Get-FileHash $casePath -Algorithm SHA256).Hash;CoverageInputSHA256=(Get-FileHash $coveragePath -Algorithm SHA256).Hash;Cases=$real;NoImageAdmission=$true;NoPaletteBindingInferred=$true} |
        ConvertTo-Json -Depth 15 | Set-Content "$root\seven-current-source-evidence.json" -Encoding UTF8
}
$negative|ConvertTo-Json -Depth 5|Set-Content "$root\negative-tests.json" -Encoding UTF8
$textureTotal=if($real.Count){[int]($real|Measure-Object Textures -Sum).Sum}else{0}
$paletteTotal=if($real.Count){[int]($real|Measure-Object Palettes -Sum).Sum}else{0}
[ordered]@{Assertions=$script:assertions;NegativeCases=$negative.Count;RealCases=$real.Count;Textures=$textureTotal;Palettes=$paletteTotal;DefaultStrictPreserved=$true;EvidenceDirectory=$root} |
    ConvertTo-Json | Set-Content "$root\summary.json" -Encoding UTF8
Get-Content "$root\summary.json" -Raw
if($ownTestRoot){Clear-DqixTestRun -Path $root -Quiet}
