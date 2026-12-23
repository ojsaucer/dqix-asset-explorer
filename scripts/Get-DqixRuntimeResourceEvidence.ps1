<#
.SYNOPSIS
Resolves specific newly decompiled resource symbols using unchanged USA overlay bytes.
.DESCRIPTION
Addresses and bounded envelopes are pinned to decomp-matching commit
cfa6f3853d38bec8283798dde99c1dc13ead5c13. Runtime overlay-table origins, compression
flags, initialized lengths and BLZ footers are checked before reading names.
Only a small JSON evidence report is written; original binaries are not modified.
Resolved filenames establish runtime source context, not sprite pixel order,
palette-bank associations, or permission to admit unresolved PNGs.
#>
[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [string]$UnpackedDirectory,
    [string]$OutputPath
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if($UnpackedDirectory -and !$RomRoot){$RomRoot=$UnpackedDirectory}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED')}
if(!$OutputPath){$OutputPath=(Join-Path $Workspace 'data\dqix-runtime-resource-evidence.json')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$unpacked = (Resolve-Path -LiteralPath $RomRoot).Path.TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) { throw 'Runtime evidence output must be a fresh file.' }
if ($output.StartsWith($unpacked+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Runtime evidence output cannot be inside the unpacked original inputs.'
}
if (!('DqixOverlayEvidence' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Data\DqixOverlayEvidence.cs" }
$tablePath = "$unpacked\y9.bin"
$tableHash = (Get-FileHash -LiteralPath $tablePath -Algorithm SHA256).Hash
$table = [IO.File]::ReadAllBytes($tablePath)
if ($table.Length % 32 -ne 0) { throw 'Runtime overlay table has an incomplete record.' }
$images = @{}
$overlays = [Collections.Generic.List[object]]::new()
foreach ($spec in @(@{Id=3;Origin=0x021536E0;Size=0x2D5C0},@{Id=17;Origin=0x0218B5A0;Size=0x4CD40})) {
    $records = @()
    for ($p=0; $p -le $table.Length-32; $p+=32) {
        if ([BitConverter]::ToUInt32($table,$p) -eq $spec.Id) { $records += $p }
    }
    if ($records.Count -ne 1) { throw "Runtime overlay $($spec.Id) is missing or duplicated." }
    $record = $records[0]
    $origin = [BitConverter]::ToUInt32($table,$record+4)
    $size = [BitConverter]::ToUInt32($table,$record+8)
    $packed = [BitConverter]::ToUInt32($table,$record+28)
    $path = Join-Path "$unpacked\overlay" ('overlay_{0:D4}.bin' -f $spec.Id)
    $sourceHash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($origin -ne $spec.Origin -or $size -ne $spec.Size -or
        ($packed -shr 24) -ne 1 -or ($packed -band 0xFFFFFF) -ne $bytes.Length) {
        throw "Overlay $($spec.Id) does not match the pinned USA runtime image mapping."
    }
    $image = [DqixOverlayEvidence]::DecodeBlz($bytes,$size)
    $images[$spec.Id] = $image
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $decodedHash = [BitConverter]::ToString($sha.ComputeHash($image)).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
    $overlays.Add([pscustomobject]@{
        Id=$spec.Id; Path=$path; SourceSHA256=$sourceHash; DecodedSHA256=$decodedHash
        Origin=('0x{0:X8}' -f $origin); InitializedBytes=$size; StoredBytes=$bytes.Length
        RuntimeFileId=[BitConverter]::ToUInt32($table,$record+24)
    })
}
$strings = [Collections.Generic.List[object]]::new()
$specs = @(
    @(3,0x2CBAB,16,'Outer archive path'), @(3,0x2CBBB,12,'Localized archive member pattern'),
    @(17,0x4BF64,12,'Archive path format'), @(17,0x4BF70,11,'Archive filename'),
    @(17,0x4BF7B,4,'NARC handle name'), @(17,0x4BF7F,7,'Sprite member format'),
    @(17,0x4BF86,10,'Default sprite slot 0'), @(17,0x4BF90,10,'Alternative sprite slot 0 case 3'),
    @(17,0x4BF9A,10,'Alternative sprite slot 0 case 5'), @(17,0x4BFA4,17,'Direct sprite slot 18'),
    @(17,0x4BFB5,18,'Direct sprite slot 19'), @(17,0x4BFC7,16,'Character/object member'),
    @(17,0x4C408,24,'Asynchronously loaded sprite filename format')
)
foreach ($spec in $specs) {
    $overlay = $overlays | Where-Object Id -eq $spec[0]
    $origin = [Convert]::ToUInt32($overlay.Origin.Substring(2),16)
    $strings.Add([pscustomobject]@{
        Overlay=$spec[0]; Address=('0x{0:X8}' -f ($origin+$spec[1]))
        ImageOffset=$spec[1]; MaximumEnvelopeBytes=$spec[2]; Role=$spec[3]
        Value=[DqixOverlayEvidence]::ReadAsciiString($images[$spec[0]],$spec[1],$spec[2])
    })
}
$slots = [Collections.Generic.List[object]]::new()
$terminated = $false
for ($i=0; $i -lt 16; $i++) {
    $offset = 0x4AFCC + $i*8
    $index = [BitConverter]::ToInt32($images[17],$offset)
    $pointer = [BitConverter]::ToUInt32($images[17],$offset+4)
    if ($index -lt 0) { $terminated=$true; break }
    if ($pointer -lt 0x021D7438 -or $pointer -ge 0x021D7504) {
        throw 'Sprite table name pointer lies outside the pinned overlay-17 name pool.'
    }
    $name = [DqixOverlayEvidence]::ReadAsciiString(
        $images[17],[int]($pointer-0x0218B5A0),[int](0x021D7504-$pointer))
    $slots.Add([pscustomobject]@{
        TableEntry=$i; SpriteSlot=$index; Name=$name; NamePointer=('0x{0:X8}' -f $pointer)
        SourceContext=('data/bin/icon.nsarc > '+$name)
    })
}
if (!$terminated) { throw 'Sprite table did not terminate within its public symbol envelope.' }
foreach ($overlay in $overlays) {
    if ((Get-FileHash -LiteralPath $overlay.Path -Algorithm SHA256).Hash -cne $overlay.SourceSHA256) {
        throw 'Original overlay changed during evidence extraction.'
    }
}
if ((Get-FileHash -LiteralPath $tablePath -Algorithm SHA256).Hash -cne $tableHash) {
    throw 'Original runtime overlay table changed during evidence extraction.'
}
$report = [ordered]@{
    SchemaVersion=1; DecompBranch='decomp-matching'
    DecompCommit='cfa6f3853d38bec8283798dde99c1dc13ead5c13'
    RuntimeTableSHA256=$tableHash; Overlays=@($overlays.ToArray())
    ResolvedStrings=@($strings.ToArray()); SpriteSlots=@($slots.ToArray())
    PublicPublicationAuthorized=$false; PublicationPerformed=$false
    WideSpriteOrderVerified=$false; WithheldPACPaletteAssociationsVerified=$false
    SourceReferences=@(
        'src/Combat/Overlay_3/func_ov003_0216e714.cpp:108-146',
        'src/Combat/Overlay_17/func_ov017_0219b624.cpp:64-120',
        'src/Combat/Overlay_17/func_ov017_021ae85c.cpp:109-136',
        'config/usa/arm9/overlays/ov003/symbols.txt:669-671',
        'config/usa/arm9/overlays/ov017/symbols.txt:1218-1220',
        'config/usa/arm9/overlays/ov017/relocs.txt:12462-12477'
    )
    Limitations=@(
        'Symbol envelopes bound reads; they are not universal string lengths.',
        'Runtime sprite slots and filenames identify context, not individual semantic identities or pixel ordering.',
        'The newly resolved BG archive is data/ani/gl.gp2, not either withheld CP932 PAC.'
    )
}
[IO.Directory]::CreateDirectory((Split-Path -Parent $output)) | Out-Null
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $output -Encoding UTF8
Write-Host "Resolved $($strings.Count) runtime strings and $($slots.Count) sprite slots without modifying original binaries."
