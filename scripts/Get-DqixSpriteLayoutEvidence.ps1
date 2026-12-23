<#
.SYNOPSIS
Verifies the USA localized dqa sprite route and records narrowly hash-bound layouts.
.DESCRIPTION
The loader formats data/menu/dqa_%02d.gp2 and dqa_%02d_<LG>.spr, passes the
extracted bytes through Forward02047b30 into the SPR parser, and stages each
unchanged payload as 3D texture-image data. Its renderer selects DS format 4
for version 4, not OBJ tile upload. This proves row-major PLTT256 storage for
these specific sources; it does not approve unrelated wide sprites or encoding.
Original ARM9/overlay hashes, SDK footer, runtime table, instruction words,
format strings and all twelve native sources are checked before writing.
#>
[CmdletBinding()]
param([string]$RomRoot,[string]$Workspace,[string]$OutputPath)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$RomRoot){$RomRoot=(Join-Path $PSScriptRoot 'UNPACKED\data')}
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if(!$OutputPath){$OutputPath=(Join-Path $Workspace 'data\dqix-sprite-layout-evidence.json')}
$unpackedRoot=(Split-Path -Parent $RomRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (Test-Path -LiteralPath $OutputPath) { throw 'Sprite-layout evidence output must be fresh.' }
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Data\DqixOverlayEvidence.cs"
Add-Type -AssemblyName System.Drawing
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing
$runtime=[Collections.Generic.List[object]]::new()
function Runtime-Bytes([string]$Relative,[string]$Expected) {
    $path=Join-Path $unpackedRoot $Relative
    $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($Expected -and $hash -ine $Expected) { throw 'Runtime source differs from reviewed USA image.' }
    $runtime.Add(@{RelativePath=$Relative;SHA256=$hash})
    return ,[IO.File]::ReadAllBytes($path)
}
$arm=Runtime-Bytes 'arm9.bin' 'C7E619BD6A3A59CC89D3F3A785FFB05AA78B67119CD8396868584FBCB0E2ACAE'
$table=Runtime-Bytes 'y9.bin' ''
$header=Runtime-Bytes 'header.bin' ''
if ([BitConverter]::ToUInt32($header,0x28) -ne 0x02000000 -or
    [BitConverter]::ToUInt32($header,0x2c) -ne $arm.Length-12 -or
    [BitConverter]::ToUInt32($arm,$arm.Length-12) -ne [Convert]::ToUInt32('DEC00621',16)) {
    throw 'Unexpected ARM9 load mapping or SDK footer.'
}
$packed=New-Object byte[] ($arm.Length-12)
[Array]::Copy($arm,$packed,$packed.Length)
$main=[DqixOverlayEvidence]::DecodeBlz($packed,$packed.Length+[BitConverter]::ToUInt32($packed,$packed.Length-4))
$positions=@()
for($p=0;$p -le $table.Length-32;$p+=32){if([BitConverter]::ToUInt32($table,$p) -eq 4){$positions+=$p}}
if($positions.Count -ne 1){throw 'Overlay 4 runtime record is ambiguous.'}
$p=$positions[0]
if([BitConverter]::ToUInt32($table,$p+4) -ne 0x021536E0 -or
    [BitConverter]::ToUInt32($table,$p+8) -ne 0x1D0E0 -or
    ([BitConverter]::ToUInt32($table,$p+28) -shr 24) -ne 1){throw 'Overlay 4 runtime mapping differs.'}
$stored=Runtime-Bytes 'overlay\overlay_0004.bin' 'E6536A5F30745D7FDE293F7063C51485C8053007446A0C5421BD68C81EBFCB35'
if(([BitConverter]::ToUInt32($table,$p+28) -band 0xFFFFFF) -ne $stored.Length){throw 'Overlay 4 stored length differs from runtime table.'}
$overlay=[DqixOverlayEvidence]::DecodeBlz($stored,0x1D0E0)
if([DqixOverlayEvidence]::ReadAsciiString($overlay,0x02170415-0x021536E0,23) -cne 'data/menu/dqa_%02d.gp2' -or
    [DqixOverlayEvidence]::ReadAsciiString($overlay,0x0217042C-0x021536E0,22) -cne 'dqa_%02d_<LG>.spr'){
    throw 'Localized dqa loader names differ.'
}
$checks=@(
    @(0x02047B30,0xE59FC004),@(0x02047B3C,0x02047B40),
    @(0x02047C80,0xEB000093),@(0x02047F58,0xE3A00001),
    @(0x02047F60,0xEB02505E),@(0x02047740,0xE1A07D07),@(0x02047760,0xE5862064)
)
foreach($check in $checks){
    $expected=[BitConverter]::ToUInt32([BitConverter]::GetBytes([int]$check[1]),0)
    if([BitConverter]::ToUInt32($main,$check[0]-0x02000000) -ne $expected){throw 'Reviewed SPR instruction differs.'}
}
$functions=[Collections.Generic.List[object]]::new()
$sha=[Security.Cryptography.SHA256]::Create()
try {
    foreach($spec in @(@('arm9',0x02047B30,0x10),@('arm9',0x02047B40,0x394),
        @('arm9',0x02047ED4,0x9c),@('arm9',0x02047718,0x170),@('arm9',0x020DC0E0,0x44),
        @('ov004',0x0215C774,0x18c))){
        $bytes=New-Object byte[] $spec[2]
        $image=$main;$origin=0x02000000
        if($spec[0] -eq 'ov004'){$image=$overlay;$origin=0x021536E0}
        [Array]::Copy($image,$spec[1]-$origin,$bytes,0,$bytes.Length)
        $functions.Add(@{Image=$spec[0];Address=('0x{0:X8}' -f $spec[1]);Length=$bytes.Length;SHA256=([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-',''))})
    }
}finally{$sha.Dispose()}
$sources=@(Import-Csv -LiteralPath "$Workspace\TEXTURE_CANDIDATES_WIDE_SPRITES\candidates.csv"|Group-Object Source)
if($sources.Count -ne 12){throw 'Expected twelve specific English dqa sources.'}
$approvals=[Collections.Generic.List[object]]::new()
foreach($group in $sources){
    if($group.Name -notmatch '^data\\menu\\dqa_(0[1-9]|1[0-2])\.gp2 > dqa_\1_en\.spr$'){throw 'Unexpected source in reviewed wide-sprite set.'}
    $source=$group.Group[0]
    $sprite=[DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes($source.SourcePath))
    if($sprite.Version -ne 4 -or $sprite.Bits -ne 8 -or $sprite.Frames.Count -ne 1 -or
        $sprite.Frames[0].Parts.Count -ne 2){throw 'Reviewed dqa native structure differs.'}
    $hash=(Get-FileHash -LiteralPath $source.SourcePath -Algorithm SHA256).Hash
    $approvals.Add(@{Source=$group.Name;SourceSHA256=$hash;PixelOrder='row-major'
        Evidence='Verified USA ov004 localized dqa GP2 caller -> Forward02047b30 -> func_02047b40 -> unchanged StageMemoryToVRAM(TextureImage); func_02047718 selects PLTT256 from SPR version 4. Full-width row-major 3D texture storage, not OBJ tile-major; pinned runtime/source hashes in dqix-sprite-layout-evidence.json.'
        DecompCommit='cfa6f3853d38bec8283798dde99c1dc13ead5c13'})
}
foreach($resource in $runtime){if((Get-FileHash -LiteralPath (Join-Path $unpackedRoot $resource.RelativePath) -Algorithm SHA256).Hash -ine $resource.SHA256){throw 'Original runtime bytes changed during verification.'}}
@{SchemaVersion=1;RuntimeResources=@($runtime.ToArray());Functions=@($functions.ToArray());Approvals=@($approvals.ToArray())
    NativeWideParts=24;EncodingVerified=$false;PublicPublicationAuthorized=$false;PublicationPerformed=$false
    DecompBranch='decomp-matching';DecompCommit='cfa6f3853d38bec8283798dde99c1dc13ead5c13'
    SourceReferences=@('src/Combat/Overlay_4/func_ov004_0215c774.cpp','src/Combat/Main/Forward02047b30.cpp',
        'src/Combat/Main/DuplicateBufferIfFlagged02047ed4.cpp','src/Graphics/VRAMStaging.cpp','include/Graphics/itcm/VRAMStaging.h')
    Limitations=@('Binary parser/renderer proof is specific to this reviewed USA route.','This is not an encoder, archive rebuild or in-game replacement test.')}|
    ConvertTo-Json -Depth 8|Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host 'Verified 12 English dqa sources / 24 native wide parts through the exact 3D texture upload route.'
