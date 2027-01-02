<#
.SYNOPSIS
Coverage regression checks with a real shared effect model from the prepared workspace.
.DESCRIPTION
Uses the verified ev999993200.nsbmd member as a real shared-leaf fixture, then checks
coverage behavior against synthetic inventories and recovery records in a fresh directory.
#>
[CmdletBinding()]
param(
    [string]$ArtifactDirectory,
    [switch]$AuditWorkspace,
    [string]$LibraryDirectory,
    [string]$CandidatePath,
    [string]$Workspace=''
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$ArtifactDirectory){$ArtifactDirectory=New-DqixTestRun 'tc' -PathOnly;$ownTestRoot=$true}
if(!$LibraryDirectory){$LibraryDirectory=(Join-Path $PSScriptRoot 'TEXTURE_LIBRARY')}
if(!$CandidatePath){$CandidatePath=(Join-Path $PSScriptRoot 'TEXTURE_CONTEXT_FINAL\candidates.csv')}
if([string]::IsNullOrWhiteSpace($Workspace)){$Workspace=[string]$env:DQIX_PREPARED_WORKSPACE}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$artifact = [IO.Path]::GetFullPath($ArtifactDirectory)
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $artifact -Quiet}; throw $failure }
$script:checks = 0
function Assert([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAILED: $message" }
    $script:checks++
}
Assert (-not [string]::IsNullOrWhiteSpace($artifact)) 'artifact path is initialized before workspace preflight and cleanup trap'
$sourceRoot=$PSScriptRoot
if(![string]::IsNullOrWhiteSpace($Workspace)){$sourceRoot=[IO.Path]::GetFullPath($Workspace)}
# This suite's shared-leaf case reads one real effect model. The export folder id differs per build,
# so the file is resolved by name under TEXTURE_EFFECTS, then a prepared TEXTURE_EXPORT or DQIX_DATA
# tree. When no tree holds it the suite skips loudly instead of failing on a missing folder; the
# rest of the gate is unchanged.
$sharedLeafFixture = Join-Path $PSScriptRoot 'TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd'
if (!(Test-Path -LiteralPath $sharedLeafFixture)) {
    $searchRoots=@((Join-Path $PSScriptRoot 'TEXTURE_EFFECTS'),(Join-Path $PSScriptRoot 'TEXTURE_EXPORT'),(Join-Path $PSScriptRoot 'DQIX_DATA'))
    if(![string]::IsNullOrWhiteSpace($Workspace)){$searchRoots+=@((Join-Path $Workspace 'TEXTURE_EFFECTS'),(Join-Path $Workspace 'TEXTURE_EXPORT'))}
    $found = @(Get-ChildItem -Path $searchRoots -Filter 'ev999993200.nsbmd' -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($found.Count) { $sharedLeafFixture = $found[0].FullName }
}
foreach($relative in @('UNPACKED\data\data\ani\lay_dama.gp2','UNPACKED\data\data\effect\ev99_liner.gp1')){
    $sourcePath=Join-Path $sourceRoot $relative
    if(!(Test-Path -LiteralPath $sourcePath -PathType Leaf)){throw "Prepared texture coverage source is missing: $sourcePath"}
}
if (!(Test-Path -LiteralPath $sharedLeafFixture)) {
    $builds = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'DQIX_DATA') -Directory -ErrorAction SilentlyContinue | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Directory -ErrorAction SilentlyContinue } | Select-Object -ExpandProperty Name -Unique)
    Write-Output ("SKIP Texture coverage: fixture missing: " + $sharedLeafFixture + ". Prepared build(s) present: " + ($builds -join ', ') + ". That model is absent from every local build, so this suite cannot run until the fixture is obtained. Rebuild TEXTURE_EFFECTS from another build with Export-DqixTextures.ps1 -InputPath <build>\UNPACKED\data\data\effect -FileFilter 'ev99*' -SkipConversions.")
    Write-Output 'SKIPPED: Test-DqixTextureCoverage.ps1 (missing ev999993200.nsbmd in TEXTURE_EFFECTS).'
    exit 0
}
if (Test-Path -LiteralPath $artifact) { throw "Artifact directory must be fresh: $artifact" }
$fixture = Join-Path $artifact 'fixture'
$data = Join-Path $fixture 'UNPACKED\data'
$library = Join-Path $fixture 'LIBRARY'
$inventory = Join-Path $fixture 'EXPORT'
foreach ($dir in @($data,$library,$inventory)) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
function Bytes([string]$text) { return ,([Text.Encoding]::ASCII.GetBytes($text)) }
function Put([string]$name, [byte[]]$bytes) { [IO.File]::WriteAllBytes((Join-Path $data $name), $bytes) }
function U16([byte[]]$bytes, [int]$offset, [int]$value) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$value),0,$bytes,$offset,2) }
function U32([byte[]]$bytes, [int]$offset, [uint32]$value) { [Buffer]::BlockCopy([BitConverter]::GetBytes($value),0,$bytes,$offset,4) }
function Make-Pac([string[]]$names, [object[]]$payloads) {
    $stream = [IO.MemoryStream]::new()
    for ($i = 0; $i -lt $names.Length; $i++) {
        $payload = $payloads[$i]
        $step = (80 + $payload.Length + 15) -band (-bnot 15)
        $entry = [byte[]]::new($step)
        $name = [Text.Encoding]::GetEncoding(932,[Text.EncoderFallback]::ExceptionFallback,[Text.DecoderFallback]::ExceptionFallback).GetBytes($names[$i])
        [Buffer]::BlockCopy($name,0,$entry,0,$name.Length)
        U32 $entry 64 80; U32 $entry 68 $payload.Length; U32 $entry 72 $step
        [Buffer]::BlockCopy($payload,0,$entry,80,$payload.Length)
        $stream.Write($entry,0,$entry.Length)
    }
    $stream.Write([byte[]]::new(80),0,80)
    $result = $stream.ToArray(); $stream.Dispose(); return ,$result
}
function Make-Lz([byte[]]$bytes) {
    $stream = [IO.MemoryStream]::new()
    $stream.WriteByte(16); $stream.WriteByte([byte]($bytes.Length -band 255))
    $stream.WriteByte([byte](($bytes.Length -shr 8) -band 255)); $stream.WriteByte([byte](($bytes.Length -shr 16) -band 255))
    for ($p = 0; $p -lt $bytes.Length; $p += 8) {
        $stream.WriteByte(0); $stream.Write($bytes,$p,[Math]::Min(8,$bytes.Length-$p))
    }
    $result = $stream.ToArray(); $stream.Dispose(); return ,$result
}
$model = Bytes 'BTX0synthetic texture resource'
Put 'texture.weird' $model
Put 'unknown.bin' (Bytes 'opaque unknown')
Put 'lz.weird' (Make-Lz $model)
Put 'lz-unknown.bin' (Make-Lz (Bytes '????'))
Put 'lz-invalid.bin' ([byte[]]@(16,3,0,0,128,0,0))
Put 'lz-overrun.bin' ([byte[]]@(16,2,0,0,64,65,0,0))
Put 'lz-trailing.bin' ([byte[]]@(16,1,0,0,0,65,255))
Put 'sprite-truncated.bin' ([byte[]]@(16,0,3,0))
$sprite = [byte[]]::new(4 + 16*8 + 4 + 2)
U16 $sprite 0 16; U16 $sprite 2 3
for ($i=0; $i -lt 16; $i++) { U16 $sprite (4+8*$i) 8; U16 $sprite (6+8*$i) 8 }
U32 $sprite 132 1
Put 'sixteen.foo' $sprite
$overlaps = @()
foreach ($version in @(3,4)) {
    $payload = [byte[]]::new($version -shl 8)
    [Buffer]::BlockCopy($model,0,$payload,0,$model.Length)
    $name = "lz-overlap-v$version.foo"
    Put $name (Make-Lz $payload)
    $overlaps += [pscustomobject]@{ Name=$name; Payload=$payload; Id="overlap$version" }
}
$unknownOverlap = [byte[]]::new(3 -shl 8)
[Buffer]::BlockCopy((Bytes '????'),0,$unknownOverlap,0,4)
Put 'lz-overlap-unknown.foo' (Make-Lz $unknownOverlap)
$wide = [byte[]]::new(1050)
U16 $wide 0 1; U16 $wide 2 3; U16 $wide 4 256; U16 $wide 6 8
U16 $wide 8 1; U16 $wide 16 5; U32 $wide 1044 1
Put 'wide.foo' $wide
$animation = [byte[]]::new(28)
[Buffer]::BlockCopy((Bytes 'BTA0'),0,$animation,0,4)
U16 $animation 4 65279; U16 $animation 6 1; U32 $animation 8 28
U16 $animation 12 16; U16 $animation 14 1; U32 $animation 16 20
[Buffer]::BlockCopy((Bytes 'SRT0'),0,$animation,20,4); U32 $animation 24 8
Put 'animation.foo' $animation
foreach ($spec in @(@('BCA0','JNT0'),@('BMA0','MAT0'),@('BVA0','VIS0'),@('BTP0','PAT0'))) {
    $copy = [byte[]]$animation.Clone()
    [Buffer]::BlockCopy((Bytes $spec[0]),0,$copy,0,4)
    [Buffer]::BlockCopy((Bytes $spec[1]),0,$copy,20,4)
    Put ($spec[0]+'.foo') $copy
}
Put 'false-animation.bin' (Bytes 'BTA0junk')
$pac = Make-Pac @('image.foo') (, $model)
Put 'one.bin' $pac; Put 'alias.bin' $pac
Put 'nested.bin' (Make-Pac @('inner.bin') (, $pac))
Put 'duplicate.bin' (Make-Pac @('same.foo','same.foo') @($model,$model))
$cpName = ([string][char]0xFF41) + ([string][char]0xFF42) + '_chara.bncg'
$cpPac = Make-Pac @($cpName) (, $model)
Put 'cp932.pac' $cpPac
$badCpPac = Make-Pac @('bad.foo') (, $model)
$badCpPac[0] = 0x81; $badCpPac[1] = 0
Put 'invalid-cp932.pac' $badCpPac
Put 'spelling.pac' $pac
Put 'spelling-alias.pac' $pac
Put 'spelling-wrong.pac' $pac
Put 'spelling-duplicate.pac' (Make-Pac @('image.foo','image.foo') @($model,$model))
$gpc2 = [byte[]]::new(20)
[Buffer]::BlockCopy((Bytes 'GPC2'),0,$gpc2,0,4); U16 $gpc2 4 1
Put 'opaque.foo' $gpc2
Put 'opaque-alias.foo' $gpc2
Put 'verified.gp2' ([IO.File]::ReadAllBytes((Join-Path $sourceRoot 'UNPACKED\data\data\ani\lay_dama.gp2')))
Put 'verified.gp1' ([IO.File]::ReadAllBytes((Join-Path $sourceRoot 'UNPACKED\data\data\effect\ev99_liner.gp1')))
# Named GPC1 whose table index establishes an independent nested member chain.
$gpc = [byte[]]::new(40 + $pac.Length)
[Buffer]::BlockCopy((Bytes 'GPC1'),0,$gpc,0,4)
U16 $gpc 4 1; U16 $gpc 6 5; U16 $gpc 8 8; U16 $gpc 10 10
U32 $gpc 24 0; U32 $gpc 28 $pac.Length
[Buffer]::BlockCopy((Bytes 'a.pac'),0,$gpc,32,5)
[Buffer]::BlockCopy($pac,0,$gpc,40,$pac.Length)
Put 'raw.foo' $gpc
# Numbered NARC with one member.
$narc = [byte[]]::new(16+20+16+8+$model.Length)
[Buffer]::BlockCopy((Bytes 'NARC'),0,$narc,0,4)
U16 $narc 4 65534; U16 $narc 6 256; U32 $narc 8 $narc.Length
U16 $narc 12 16; U16 $narc 14 3
[Buffer]::BlockCopy((Bytes 'BTAF'),0,$narc,16,4); U32 $narc 20 20; U16 $narc 24 1
U32 $narc 28 0; U32 $narc 32 $model.Length
[Buffer]::BlockCopy((Bytes 'BTNF'),0,$narc,36,4); U32 $narc 40 16; U32 $narc 44 4
[Buffer]::BlockCopy((Bytes 'GMIF'),0,$narc,52,4); U32 $narc 56 (8+$model.Length)
[Buffer]::BlockCopy($model,0,$narc,60,$model.Length)
Put 'numbered.foo' $narc
Put 'wrapped.foo' (Make-Lz $narc)
$rows = @(
    [pscustomobject]@{Id='a1';Parent='';Source='texture.weird';Path=(Join-Path $data 'texture.weird');SHA256='';Status='exported';CanonicalId=''},
    [pscustomobject]@{Id='a2';Parent='';Source='absent.bin';Path=(Join-Path $data 'absent.bin');SHA256='';Status='exported';CanonicalId=''},
    [pscustomobject]@{Id='a3';Parent='';Source='one.bin';Path=(Join-Path $data 'one.bin');SHA256='';Status='archive-extracted';CanonicalId=''},
    [pscustomobject]@{Id='a4';Parent='';Source='alias.bin';Path=(Join-Path $data 'alias.bin');SHA256='';Status='duplicate-archive';CanonicalId='a3'},
    [pscustomobject]@{Id='a5';Parent='';Source='wrapped.foo';Path=(Join-Path $data 'wrapped.foo');SHA256='';Status='unresolved';CanonicalId=''},
    [pscustomobject]@{Id='a6';Parent='';Source='opaque.foo';Path=(Join-Path $data 'opaque.foo');SHA256='';Status='archive-extracted';CanonicalId=''},
    [pscustomobject]@{Id='a7';Parent='a6';Source='opaque.foo > opaqueimage.foo';Path=(Join-Path $inventory 'opaque-decoded.bin');SHA256='';Status='nitro-input';CanonicalId=''},
    [pscustomobject]@{Id='a8';Parent='';Source='opaque-alias.foo';Path=(Join-Path $data 'opaque-alias.foo');SHA256='';Status='duplicate-archive';CanonicalId='a6'},
    [pscustomobject]@{Id='a9';Parent='';Source='wide.foo';Path=(Join-Path $data 'wide.foo');SHA256='';Status='failed';CanonicalId=''}
)
$rows += [pscustomobject]@{Id='spr16';Parent='';Source='sixteen.foo';Path=(Join-Path $data 'sixteen.foo');SHA256='';Status='unresolved';CanonicalId=''}
foreach($name in @('spelling','spelling-wrong','spelling-duplicate')){
    $childPath=Join-Path $inventory ($name+'-member.bin')
    if($name -eq 'spelling-wrong'){[IO.File]::WriteAllBytes($childPath,(Bytes 'different bytes'))}
    else{[IO.File]::WriteAllBytes($childPath,$model)}
    $rows += [pscustomobject]@{Id=$name;Parent='';Source=($name+'.pac');Path=(Join-Path $data ($name+'.pac'));SHA256='';Status='archive-extracted';CanonicalId=''}
    $rows += [pscustomobject]@{Id=($name+'-child');Parent=$name;Source=($name+'.pac::image.foo');Path=$childPath;SHA256='';Status='unresolved';CanonicalId=''}
}
$rows += [pscustomobject]@{Id='spelling-alias';Parent='';Source='spelling-alias.pac';Path=(Join-Path $data 'spelling-alias.pac');SHA256='';Status='duplicate-archive';CanonicalId='spelling'}
$sharedLeafPath=Join-Path $inventory 'shared-root-leaf.bin'
[IO.File]::WriteAllBytes($sharedLeafPath,[IO.File]::ReadAllBytes($sharedLeafFixture))
$rows += [pscustomobject]@{Id='shared-root';Parent='';Source='alternate.gp1';Path=(Join-Path $data 'verified.gp1');SHA256='';Status='compressed-expanded';CanonicalId=''}
$rows += [pscustomobject]@{Id='shared-leaf';Parent='';Source='alternate.gp1 > decompressed.gpc1 > ev999993200.chr\ev999993200.nsbmd';Path=$sharedLeafPath;SHA256='';Status='nitro-input';CanonicalId=''}
foreach ($overlap in $overlaps) {
    $rows += [pscustomobject]@{Id=$overlap.Id;Parent='';Source=$overlap.Name;Path=(Join-Path $data $overlap.Name);SHA256='';Status='unresolved';CanonicalId=''}
}
[IO.File]::WriteAllBytes((Join-Path $inventory 'opaque-decoded.bin'),$model)
$rows | Export-Csv (Join-Path $inventory 'files.csv') -NoTypeInformation -Encoding UTF8
$recovery = Join-Path $fixture 'RECOVERY'
[IO.Directory]::CreateDirectory($recovery) | Out-Null
$decodedPath = Join-Path $recovery 'resource.bin'
[IO.File]::WriteAllBytes($decodedPath,$model)
$resource = [pscustomobject]@{
    Key='WRAPPED:synthetic';Source='wrapped.foo > LZ10 > member[0000]';Path=(Join-Path $data 'wrapped.foo')
    Decoded=$decodedPath;RootOriginalId='EXPORT:a5'
    WrapperChain=('|{"Type":"LZ10"}|{"Type":"NARC","Index":0,"Offset":60,"Length":'+$model.Length+'}')
    DecodedSHA256=(Get-FileHash $decodedPath).Hash.ToLowerInvariant()
}
$resources = @($resource)
foreach ($overlap in $overlaps) {
    $decodedOverlap = Join-Path $recovery ($overlap.Name+'.decoded')
    [IO.File]::WriteAllBytes($decodedOverlap,$overlap.Payload)
    $resources += [pscustomobject]@{
        Key=$overlap.Id;Source=($overlap.Name+' > LZ10');Path=(Join-Path $data $overlap.Name)
        Decoded=$decodedOverlap;RootOriginalId=('EXPORT:'+$overlap.Id)
        WrapperChain='|{"Type":"LZ10"}';DecodedSHA256=(Get-FileHash $decodedOverlap).Hash.ToLowerInvariant()
    }
}
$resources += [pscustomobject]@{
    Key='false-spr-wrapper';Source='sixteen.foo > LZ10';Path=(Join-Path $data 'sixteen.foo')
    Decoded=$decodedPath;RootOriginalId='EXPORT:spr16'
    WrapperChain='|{"Type":"LZ10"}';DecodedSHA256=(Get-FileHash $decodedPath).Hash.ToLowerInvariant()
}
$resources | Export-Csv (Join-Path $recovery 'resources.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{Source='wrapped.foo > LZ10 > member[0001]';SourcePath=(Join-Path $data 'wrapped.foo');OriginalId='EXPORT:a5';Reason='Opaque .bact member remains unresolved'} |
    Export-Csv (Join-Path $recovery 'review.csv') -NoTypeInformation -Encoding UTF8
[IO.File]::WriteAllBytes((Join-Path $library 'image.png'),(Bytes 'synthetic PNG bytes; audit checks byte hashes, not PNG pixels'))
[pscustomobject]@{AssetId='asset';Path='image.png'} | Export-Csv (Join-Path $library 'assets.csv') -NoTypeInformation -Encoding UTF8
$candidate = [pscustomobject]@{
    ImagePath=(Join-Path $library 'image.png');Source='texture.weird';SourcePath=(Join-Path $data 'texture.weird')
    SourceTexture='texture';Palette='palette';Kind='texture';OriginalId='EXPORT:a1'
    SourceSHA256=''
}
$occurrence = $candidate | Select-Object *,@{Name='AssetId';Expression={'asset'}}
$recoveredCandidate = [pscustomobject]@{
    ImagePath=(Join-Path $library 'image.png');Source=$resource.Source;SourcePath=$decodedPath
    SourceTexture='recovered';Palette='palette';Kind='texture';OriginalId='WRAPPED:synthetic'
}
$recoveredOccurrence = $recoveredCandidate | Select-Object *,@{Name='AssetId';Expression={'asset'}}
$opaqueCandidate = [pscustomobject]@{
    ImagePath=(Join-Path $library 'image.png');Source='opaque.foo > opaqueimage.foo'
    SourcePath=(Join-Path $inventory 'opaque-decoded.bin');SourceTexture='opaque-image';Palette='palette';Kind='texture';OriginalId='EXPORT:a7'
}
$opaqueOccurrence = $opaqueCandidate | Select-Object *,@{Name='AssetId';Expression={'asset'}}
$wideCandidate = [pscustomobject]@{
    ImagePath=(Join-Path $library 'image.png');Source='wide.foo';SourcePath=(Join-Path $data 'wide.foo')
    SourceTexture='wide-part';Palette='embedded';Kind='sprite-part';OriginalId='EXPORT:a9'
}
$wideOccurrence = $wideCandidate | Select-Object *,@{Name='AssetId';Expression={'asset'}}
$spellingCandidate=[pscustomobject]@{
    ImagePath=(Join-Path $library 'image.png');Source='spelling.pac::image.foo'
    SourcePath=(Join-Path $inventory 'spelling-member.bin');SourceTexture='spelling-image'
    Palette='palette';Kind='texture';OriginalId='EXPORT:spelling-child'
}
$spellingOccurrence=$spellingCandidate|Select-Object *,@{Name='AssetId';Expression={'asset'}}
$spellingOccurrence.Source='spelling.pac > image.foo'
$ancestorCandidate=$candidate|Select-Object *
$ancestorCandidate.Source='nested.bin > inner.bin > image.foo'
$ancestorCandidate.SourcePath=Join-Path $data 'nested.bin'
$ancestorCandidate.SourceSHA256=(Get-FileHash -LiteralPath $ancestorCandidate.SourcePath -Algorithm SHA256).Hash.ToLowerInvariant()
$ancestorCandidate.OriginalId='TEST:verified-ancestor'
$ancestorOccurrence=$ancestorCandidate|Select-Object *,@{Name='AssetId';Expression={'asset'}}
$singleAncestor=$ancestorCandidate|Select-Object *
$singleAncestor.Source='one.bin > image.foo';$singleAncestor.SourcePath=Join-Path $data 'one.bin'
$singleAncestor.SourceSHA256=(Get-FileHash -LiteralPath $singleAncestor.SourcePath -Algorithm SHA256).Hash.ToLowerInvariant()
$singleAncestor.OriginalId='TEST:single-ancestor'
$siblingReference=$singleAncestor|Select-Object *
$siblingReference.Source='alias.bin > image.foo';$siblingReference.OriginalId='TEST:sibling-not-ancestor'
$unverifiedAncestor=$singleAncestor|Select-Object *
$unverifiedAncestor.Source='opaque.foo > opaqueimage.foo';$unverifiedAncestor.SourcePath=Join-Path $data 'opaque.foo'
$unverifiedAncestor.SourceSHA256=(Get-FileHash -LiteralPath $unverifiedAncestor.SourcePath -Algorithm SHA256).Hash.ToLowerInvariant()
$unverifiedAncestor.OriginalId='TEST:unverified-edge'
$wrongDeclaredHash=$ancestorCandidate|Select-Object *
$wrongDeclaredHash.SourceSHA256=('0'*64);$wrongDeclaredHash.OriginalId='TEST:wrong-declaration'
$sharedRootCandidate=$ancestorCandidate|Select-Object *
$sharedRootCandidate.Source='verified.gp1 > decompressed.gpc1 > ev999993200.chr\ev999993200.nsbmd'
$sharedRootCandidate.SourcePath=$sharedLeafPath
$sharedRootCandidate.SourceSHA256=(Get-FileHash -LiteralPath $sharedLeafPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sharedRootCandidate.OriginalId='TEST:physical-root'
@($occurrence,$recoveredOccurrence,$opaqueOccurrence,$wideOccurrence,$spellingOccurrence,$ancestorOccurrence) | Export-Csv (Join-Path $library 'occurrences.csv') -NoTypeInformation -Encoding UTF8
$unmatchedIdentity = $candidate | Select-Object *
$unmatchedIdentity.OriginalId = 'EXPORT:different-identity'
@($candidate,$recoveredCandidate,$opaqueCandidate,$wideCandidate,$spellingCandidate,$ancestorCandidate,$singleAncestor,$siblingReference,$unverifiedAncestor,$wrongDeclaredHash,$sharedRootCandidate,$unmatchedIdentity,([pscustomobject]@{ImagePath='missing.png';Source='sixteen.foo';SourcePath=(Join-Path $data 'sixteen.foo');SourceTexture='frame';Palette='embedded';Kind='sprite';OriginalId=''})) |
    Export-Csv (Join-Path $fixture 'candidates.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{Source='texture.weird';SourcePath=(Join-Path $data 'texture.weird');Reason='palette unresolved';Detail="quoted, `"detail`"`nmultiline"} |
    Export-Csv (Join-Path $library 'review.csv') -NoTypeInformation -Encoding UTF8
$snapshot = @{}
Get-ChildItem $fixture -Recurse -File | ForEach-Object { $snapshot[$_.FullName] = (Get-FileHash $_.FullName -Algorithm SHA256).Hash }
$out = Join-Path $artifact 'synthetic'
& (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $fixture -LibraryDirectory $library -CandidatePath (Join-Path $fixture 'candidates.csv') -RecoveryManifestPaths @(Join-Path $recovery 'resources.csv') -OutputDirectory $out | Out-Null
$coverage = @(Import-Csv (Join-Path $out 'coverage.csv'))
$lookup = @{}; foreach ($row in $coverage) { $lookup[$row.LedgerSource] = $row }
Assert ($lookup['sixteen.foo'].Format -eq 'SPR') 'SPR16 is not mistaken for LZ10'
Assert ($lookup['wide.foo'].Format -eq 'SPR') 'native wide SPR selector 5 is structurally recognized'
Assert ($lookup['wide.foo'].HistoricalInventoryFailureResolved -eq 'True' -and $lookup['wide.foo'].InventoryStatuses -match 'EXPORT:failed') 'old decoder failures are preserved as historical after current verified export'
Assert ($lookup['wide.foo'].CoverageStatus -eq 'partial-exported' -and $lookup['wide.foo'].ReviewRows -eq '0') 'resolved historical failures do not become current review blockers'
Assert ($lookup['lz.weird'].Format -eq 'LZ10' -and $lookup['lz.weird'].InnerHeader -eq 'BTX0') 'strict decode and inner header inspection'
Assert ($lookup['lz-unknown.bin > @lz10'].Format -eq 'Unknown') 'decoded unknown remains a blocker'
Assert ($lookup['lz-invalid.bin'].Blockers -match 'invalid-or-unsupported-format') 'invalid backreference rejected'
Assert ($lookup['lz-overrun.bin'].Blockers -match 'invalid-or-unsupported-format') 'LZ output overrun rejected'
Assert ($lookup['lz-trailing.bin'].Blockers -match 'invalid-or-unsupported-format') 'unexplained LZ padding rejected'
Assert ($lookup['sprite-truncated.bin'].Format -ne 'LZ10' -and $lookup['sprite-truncated.bin'].Blockers -match 'invalid-sprite-structure') 'truncated SPR16 never assumed compressed'
foreach ($overlap in $overlaps) {
    Assert ($lookup[$overlap.Name].Format -eq 'LZ10' -and $lookup[$overlap.Name].InnerHeader -eq 'BTX0') 'SPR-like compression header strictly decodes before classification'
    Assert ($lookup[$overlap.Name+' > @lz10'].RecoveryRows -eq '1' -and $lookup[$overlap.Name+' > @lz10'].Blockers -notmatch 'recovery-verification-failed') 'overlapping header recovery maps to independently inspected descendant'
    Assert ($lookup[$overlap.Name+' > @lz10'].Source -ceq ($overlap.Name+' > LZ10')) 'overlapping recovery preserves exact original source identity'
}
Assert ($lookup['lz-overlap-unknown.foo'].Format -ne 'LZ10' -and $lookup['lz-overlap-unknown.foo'].Blockers -match 'invalid-sprite-structure') 'overlapping headers cannot certify unexplained decoded payloads'
Assert ($lookup['sixteen.foo > LZ10'].Blockers -match 'recovery-verification-failed' -and $lookup['sixteen.foo > LZ10'].Detail -match 'structurally valid SPR') 'recovery manifest cannot reinterpret a valid sprite as compression'
Assert ($lookup['texture.weird'].SourceExported -eq 'True' -and $lookup['texture.weird'].UsageComplete -eq 'False') 'source exported is separate from usage completeness'
Assert ($lookup['texture.weird'].ReviewRows -eq '1') 'quoted multiline review imported'
Assert ($lookup['texture.weird'].Format -eq 'GraphicsOrUsageResource') 'extension-independent texture header'
Assert ($lookup['animation.foo'].Format -eq 'VerifiedAnimationNonTexture') 'structural animation format confirmed'
foreach ($magic in @('BCA0','BMA0','BVA0','BTP0')) {
    Assert ($lookup[$magic+'.foo'].Format -eq 'VerifiedAnimationNonTexture') "$magic confirmed as format-only nontexture"
}
Assert ($lookup['false-animation.bin'].Format -eq 'Unknown') 'animation signature alone not enough'
Assert ($lookup['unknown.bin'].Blockers -match 'unknown-header') 'unknown never classified nongraphics'
Assert ($lookup['unknown.bin'].Blockers -match 'original-missing-from-inventories') 'uninventoried original represented'
Assert ($lookup['absent.bin'].SourceExists -eq 'False') 'missing inventory source retained'
Assert ($lookup.ContainsKey('one.bin > image.foo') -and $lookup.ContainsKey('alias.bin > image.foo')) 'duplicate archive descendants represented independently'
Assert ($lookup['alias.bin'].Blockers -match 'archive-alias-usage-not-certified' -or $lookup['one.bin'].Blockers -match 'archive-alias-usage-not-certified') 'aliases cannot inherit usage completeness'
Assert ($lookup['nested.bin > inner.bin > image.foo'].MemberIndexChain -eq '0/0') 'nested member indexes persisted'
$ancestorBindings=@($lookup['nested.bin > inner.bin > image.foo'].ProvenanceBindings|ConvertFrom-Json)
Assert ($ancestorBindings.Count -eq 1 -and $ancestorBindings[0].Kind -eq 'VerifiedAncestorReference') 'ancestor reference recorded separately from leaf identity'
Assert ($ancestorBindings[0].Steps.Count -eq 2 -and $ancestorBindings[0].Steps[0].MemberMetadata.Format -eq 'PAC') 'every nested ancestor-to-leaf edge independently indexed'
Assert ($ancestorBindings[0].ReferencedSHA256 -cne $ancestorBindings[0].TargetSHA256) 'ancestor and leaf hashes never equated'
Assert ($lookup['nested.bin > inner.bin > image.foo'].Blockers -notmatch 'provenance-byte-conflict|provenance-source-path-mismatch') 'valid ancestor reference does not create false leaf-byte conflict'
Assert ($lookup['nested.bin > inner.bin > image.foo'].Blockers -match 'provenance-declared-hash-mismatch') 'incorrect declared ancestor hash remains an explicit blocker'
Assert ($lookup['nested.bin > inner.bin > image.foo'].Path -eq '') 'ancestor path never assigned as a leaf payload path'
Assert ($lookup['one.bin > image.foo'].ProvenanceBindings -match 'VerifiedAncestorReference') 'single-edge ancestor reference accepted after independent enumeration'
Assert ($lookup['alias.bin > image.foo'].ProvenanceBindings -eq '[]' -and $lookup['alias.bin > image.foo'].Blockers -match 'provenance-source-path-mismatch') 'equal-byte sibling archives cannot substitute for the actual ancestor'
Assert ($lookup['alias.bin > image.foo'].Path -eq '') 'rejected sibling path never becomes the leaf path'
Assert ($lookup['opaque.foo > opaqueimage.foo'].ProvenanceBindings -eq '[]') 'opaque unverified edges cannot authorize ancestor references'
$shared=@($lookup['verified.gp1 > decompressed.gpc1 > ev999993200.chr\ev999993200.nsbmd'].ProvenanceBindings|ConvertFrom-Json)
Assert ($shared.Count -eq 1 -and $shared[0].Kind -eq 'VerifiedSharedPhysicalRoot') 'different root spellings require the exact same physical root file'
Assert ($shared[0].RootProof.TargetSteps.Count -eq 3 -and $shared[0].RootProof.ReferencedSteps.Count -eq 3) 'both shared-root chains independently enumerated'
Assert ($lookup['verified.gp1 > decompressed.gpc1 > ev999993200.chr\ev999993200.nsbmd'].Blockers -notmatch 'provenance-source-path-mismatch|provenance-byte-conflict') 'same physical-root/index/payload proof resolves namespace-only reference mismatch'
Assert ($lookup['raw.foo > a.pac > image.foo'].MemberIndexChain -eq '0/0') 'GPC1 enumeration'
Assert ($lookup.ContainsKey('numbered.foo\member0')) 'NARC independent FAT enumeration'
Assert ($lookup['duplicate.bin'].Blockers -match 'duplicate-member-name') 'duplicate member names retained and blocked'
Assert ($lookup['cp932.pac'].Format -eq 'PAC' -and $lookup.ContainsKey('cp932.pac > '+$cpName)) 'CP932 fullwidth PAC names decoded without ASCII replacement'
Assert (!$lookup.ContainsKey('spelling.pac::image.foo')) 'verified PAC spelling uses one ledger identity'
Assert ($lookup['spelling.pac > image.foo'].InventoryRows -eq '1' -and $lookup['spelling.pac > image.foo'].MemberIndex -eq '0') 'verified PAC inventory binds to the independently enumerated index'
Assert ($lookup['spelling.pac > image.foo'].Source -ceq 'spelling.pac::image.foo') 'exact original candidate spelling preserved'
Assert ($lookup['spelling.pac > image.foo'].SourceAliases -match 'spelling.pac::image.foo' -and $lookup['spelling.pac > image.foo'].SourceAliases -match 'spelling.pac > image.foo') 'both verified source spellings retained'
Assert ($lookup['spelling.pac > image.foo'].Occurrences -eq '1' -and $lookup['spelling.pac > image.foo'].CandidatesWithoutOccurrence -eq '0') 'candidate and occurrence spellings match only after verified binding'
Assert ($lookup['spelling.pac > image.foo'].Blockers -notmatch 'ancestor-conflict|provenance-source-path-mismatch|member-index-or-payload-link-unverified') 'verified spelling does not create false provenance or ancestry blockers'
Assert ($lookup['spelling-alias.pac > image.foo'].AliasDescendantInferred -eq 'False' -and $lookup['spelling-alias.pac > image.foo'].Occurrences -eq '0') 'archive alias member independently inspected without inherited occurrences'
Assert (@($coverage|Where-Object {$_.Source -like 'spelling-alias.pac > @inventory-child-*'}).Count -eq 0) 'alternate inventory spelling does not generate phantom alias descendants'
Assert ($lookup.ContainsKey('spelling-wrong.pac::image.foo') -and $lookup['spelling-wrong.pac::image.foo'].Blockers -match 'inventory-member-binding-conflict') 'wrong payload cannot authorize spelling normalization'
Assert ($lookup.ContainsKey('spelling-duplicate.pac::image.foo') -and $lookup['spelling-duplicate.pac::image.foo'].MemberIndex -eq '') 'duplicate member names do not authorize ambiguous inventory binding'
Assert (($lookup['cp932.pac'].Blockers -notmatch 'invalid-or-unsupported-format') -and ([BitConverter]::ToUInt32($cpPac,0) -shr 3) -gt 128MB) 'filename prefix is not mistaken for proprietary compression'
$cpMetadata = $lookup['cp932.pac > '+$cpName].ArchiveMemberMetadata | ConvertFrom-Json
$rawName = [Convert]::FromBase64String($cpMetadata.RawNameBytesBase64)
Assert ($cpMetadata.NameEncoding -eq 'CP932' -and $rawName.Length -eq 64) 'all 64 raw PAC name bytes retained'
Assert ([BitConverter]::ToString($rawName) -ceq [BitConverter]::ToString($cpPac,0,64)) 'PAC raw filename metadata equals input bytes exactly'
Assert ($cpMetadata.Index -eq 0 -and $cpMetadata.RecordOffset -eq 0 -and $cpMetadata.DataOffset -eq 80 -and $cpMetadata.Stride -eq 112) 'PAC entry index offsets and aligned stride retained'
Assert ($lookup['invalid-cp932.pac'].Blockers -match 'invalid-or-unsupported-format') 'truncated CP932 lead byte rejected strictly'
Assert ($lookup['opaque.foo'].Blockers -match 'opaque-compressed-container') 'opaque container cannot certify completeness'
Assert ($lookup['verified.gp2'].Format -eq 'GPC2') 'real GPC2 independently enumerated instead of opaque'
Assert ($lookup['verified.gp2 > lay_dama_de.lia'].SourceExists -eq 'True') 'GPC2 decoded member existence independently established'
Assert ($lookup['verified.gp2 > lay_dama_de.lia'].ArchiveMemberMetadata -match 'DecodedSHA256') 'GPC2 offset/compression/hash binding retained'
Assert ($lookup['verified.gp2 > lay_dama_de.lia'].MemberIndex -eq '0') 'GPC2 CRC-table index retained'
Assert ($lookup['verified.gp2'].UsageComplete -eq 'False') 'unreferenced payloads and unknown member usages remain blockers'
Assert ($lookup['verified.gp1'].Format -eq 'PackedGP1') 'packed GP1 independently decoded instead of opaque'
Assert ($lookup['verified.gp1 > decompressed.gpc1'].Format -eq 'GPC1') 'packed GP1 decoded child structurally inspected'
Assert ($lookup['verified.gp1 > decompressed.gpc1 > ev999993200.chr'].Format -eq 'NARC') 'packed GP1 member ancestry recursively verified'
Assert ($lookup.ContainsKey('opaque-alias.foo > opaqueimage.foo')) 'opaque archive alias includes canonical descendants'
Assert ($lookup['opaque-alias.foo > opaqueimage.foo'].AliasDescendantInferred -eq 'True' -and $lookup['opaque-alias.foo > opaqueimage.foo'].Format -eq 'Unknown') 'inferred alias descendants remain unknown'
Assert ($lookup['opaque-alias.foo > opaqueimage.foo'].SourceExists -eq 'False' -and $lookup['opaque-alias.foo > opaqueimage.foo'].SHA256 -eq '') 'alias descendants do not inherit verified payload existence or actual hash'
Assert ($lookup['opaque-alias.foo > opaqueimage.foo'].AliasExpectedSHA256 -match '^[0-9a-f]{64}$') 'canonical expected hash is explicitly separate'
Assert ($lookup['opaque-alias.foo > opaqueimage.foo'].Occurrences -eq '0' -and $lookup['opaque.foo > opaqueimage.foo'].Occurrences -eq '1') 'alias descendants never inherit canonical usage occurrences'
Assert ($lookup['texture.weird'].CoverageStatus -eq 'partial-exported-reviewed') 'exported sources with review blockers have explicit partial reviewed status'
Assert ($lookup['opaque.foo > opaqueimage.foo'].CoverageStatus -eq 'partial-exported') 'exported source does not imply usage completeness'
Assert ($lookup['sixteen.foo'].CandidatesWithoutOccurrence -eq '1') 'candidate without occurrence reported'
Assert ($lookup['texture.weird'].CandidatesWithoutOccurrence -eq '1') 'different original candidate identities do not collapse'
Assert ($lookup['wrapped.foo > @lz10\member0'].SourceExported -eq 'True') 'recovered occurrence maps onto independently indexed member'
Assert ($lookup['wrapped.foo > @lz10\member0'].RootOriginalIds -eq 'EXPORT:a5') 'recovery links original namespaced inventory ID'
Assert ($lookup['wrapped.foo > @lz10\member0'].RecoveryRows -eq '1') 'verified recovery row counted once'
Assert ($lookup['wrapped.foo > @lz10\member0'].StableSourceKey -match '^[0-9a-f]{64}$') 'portable stable source identity'
Assert ($lookup['wrapped.foo > @lz10\member0'].Source -ceq $resource.Source) 'exact original recovery source retained separately from indexed ledger identity'
foreach ($row in $coverage) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $expected = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($row.Source))).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
    Assert ($row.StableSourceKey -ceq $expected) 'stable source key matches exact Source UTF8 hash without index suffix'
}
$sourceAliases = $lookup['wrapped.foo > @lz10\member0'].SourceAliases | ConvertFrom-Json
Assert ($sourceAliases -ccontains $resource.Source -and $sourceAliases -ccontains 'wrapped.foo > @lz10/member0') 'normalized recovery and exact original source aliases both reported'
$replacement = $lookup['wrapped.foo > @lz10\member0'].ReplacementMetadata | ConvertFrom-Json
Assert ($replacement.ReadOnly -and -not $replacement.WriteBackSupported) 'replacement capabilities are explicitly read-only'
Assert ($lookup['wrapped.foo > @lz10 > member[0001]'].Blockers -match 'Opaque .bact') 'opaque recovery review preserved without treating wrapper bytes as member bytes'
Assert (@($coverage | Where-Object {$_.Path -match '^[A-Za-z]:'}).Count -eq 0) 'portable relative paths'
$summary = Get-Content (Join-Path $out 'summary.json') -Raw | ConvertFrom-Json
Assert (-not $summary.Complete) 'no complete claim'
Assert ($summary.CoverageAudited -and -not $summary.FullyExported) 'whole inventory and alias ledger audit differs from full export'
Assert ($summary.Counts.MissingSourceDispositions -eq 0 -and $summary.Counts.UnknownSources -gt 0) 'unknown blocked dispositions do not falsely fail inventory accounting'
Assert ((Get-Command (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1')).Parameters.ContainsKey('RecoveryManifestPaths')) 'orchestrator CLI probe finds canonical plural recovery parameter'
Assert ($summary.Counts.VerifiedRecoveryRows -eq 3 -and $summary.Counts.RecoveryReviewRows -eq 1 -and $summary.Counts.RecoveryVerificationFailures -eq 1) 'recovery manifest and review count consistency'
$decoded = [DqixCoverage]::DecodeLz10([byte[]]@(16,6,0,0,16,65,66,67,0,2))
Assert ([Text.Encoding]::ASCII.GetString($decoded) -eq 'ABCABC') 'valid overlapping-distance LZ backreference'
foreach ($path in $snapshot.Keys) { Assert ((Get-FileHash $path -Algorithm SHA256).Hash -eq $snapshot[$path]) 'source artifacts unchanged' }
$repeat = Join-Path $artifact 'synthetic-repeat'
& (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $fixture -LibraryDirectory $library -CandidatePath (Join-Path $fixture 'candidates.csv') -RecoveryManifestPath (Join-Path $recovery 'resources.csv') -OutputDirectory $repeat | Out-Null
foreach ($name in @('coverage.csv','blockers.csv','summary.json')) {
    Assert ((Get-FileHash (Join-Path $out $name)).Hash -eq (Get-FileHash (Join-Path $repeat $name)).Hash) "deterministic $name"
}
$refused = $false
try { & (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $fixture -LibraryDirectory $library -CandidatePath (Join-Path $fixture 'candidates.csv') -OutputDirectory $out | Out-Null }
catch { $refused = $true }
Assert $refused 'existing output never overwritten'
$refused = $false
try { & (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $fixture -LibraryDirectory $library -CandidatePath (Join-Path $fixture 'candidates.csv') -OutputDirectory (Join-Path $data 'audit-output') | Out-Null }
catch { $refused = $true }
Assert $refused 'output cannot modify source tree'
$tamperedDirectory = Join-Path $artifact 'tampered-recovery'
[IO.Directory]::CreateDirectory($tamperedDirectory) | Out-Null
$tampered = $resource | Select-Object *
$tampered.DecodedSHA256 = '0' * 64
$tampered | Export-Csv (Join-Path $tamperedDirectory 'resources.csv') -NoTypeInformation -Encoding UTF8
$tamperedOut = Join-Path $artifact 'tampered-audit'
& (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $fixture -LibraryDirectory $library -CandidatePath (Join-Path $fixture 'candidates.csv') -RecoveryManifestPath (Join-Path $tamperedDirectory 'resources.csv') -OutputDirectory $tamperedOut | Out-Null
$tamperedSummary = Get-Content (Join-Path $tamperedOut 'summary.json') -Raw | ConvertFrom-Json
Assert ($tamperedSummary.Counts.VerifiedRecoveryRows -eq 0) 'recovery metadata is not trusted without matching decoded bytes'
Assert (@(Import-Csv (Join-Path $tamperedOut 'blockers.csv') | Where-Object {$_.Reason -eq 'recovery-verification-failed'}).Count -eq 1) 'tampered recovery produces an explicit blocker'
$missingInputOut = Join-Path $artifact 'missing-input-audit'
& (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $fixture -LibraryDirectory $library -CandidatePath (Join-Path $artifact 'missing-candidates.csv') -RecoveryManifestPaths (Join-Path $recovery 'resources.csv') -OutputDirectory $missingInputOut | Out-Null
$missingSummary = Get-Content (Join-Path $missingInputOut 'summary.json') -Raw | ConvertFrom-Json
Assert (-not $missingSummary.CoverageAudited -and $missingSummary.Counts.GlobalInputErrors -gt 0 -and $missingSummary.Counts.MissingInputFiles -eq 1) 'global missing-input error makes CoverageAudited boolean false'
if ($AuditWorkspace) {
    & (Join-Path $PSScriptRoot 'Audit-DqixTextureCoverage.ps1') -WorkspaceDirectory $PSScriptRoot -LibraryDirectory $LibraryDirectory -CandidatePath $CandidatePath -OutputDirectory (Join-Path $artifact 'actual') | Out-Null
}
[pscustomobject]@{Checks=$script:checks;Passed=$true;Artifacts=$artifact;ActualAudit=[bool]$AuditWorkspace} |
    ConvertTo-Json | Set-Content (Join-Path $artifact 'test-results.json') -Encoding UTF8
Write-Output "PASS: $script:checks checks; artifacts: $artifact"
if($ownTestRoot){Clear-DqixTestRun -Path $artifact -Quiet}
