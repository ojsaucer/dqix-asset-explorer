# Build a small, deterministic, ROM-free synthetic workspace for the Avalonia app.
#
# The workspace contains no Dragon Quest IX data and no ROM-derived bytes. Its catalog rows,
# names, statistics, palettes and images are synthetic test fixtures. The only copied bytes are
# the three committed QA-05 synthetic fixtures under tests/qa/synthetic (unit.nsbmd, unit.nsbtx,
# unit.nsbtca), renamed with clearly synthetic model codes.
#
# Usage:
#   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\New-DqixSyntheticWorkspace.ps1 -OutputPath J:\dqix-synthetic-workspace-2026-12-31\workspace
#
# The target must be absent or empty. -Force replaces an existing folder only when it carries the
# synthetic-workspace manifest kind.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [switch]$Force,
    [switch]$Minimal
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Write-TextFile([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllText($Path, (($Text -replace "`r`n", "`n") -replace "`r", "`n"), $utf8)
}

function Write-BinaryFile([string]$Path, [byte[]]$Bytes) {
    $dir = Split-Path -Parent $Path
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { [void][IO.Directory]::CreateDirectory($dir) }
    [IO.File]::WriteAllBytes($Path, $Bytes)
}

function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-Sha256Text([string]$Text) {
    return Get-Sha256Bytes ($utf8.GetBytes($Text))
}

function ConvertTo-StableJson($Value) {
    return (($Value | ConvertTo-Json -Depth 20) -replace "`r`n", "`n") + "`n"
}

# ----- deterministic PNG writer (stored deflate blocks; no timestamp, no external library) -----

[uint32]$script:CrcPoly = [uint32]3988292384
[uint32]$script:UIntMax = [uint32]::MaxValue
$script:CrcTable = New-Object 'uint32[]' 256
for ($n = 0; $n -lt 256; $n++) {
    [uint32]$c = [uint32]$n
    for ($k = 0; $k -lt 8; $k++) {
        if (($c -band [uint32]1) -ne [uint32]0) { $c = [uint32]($script:CrcPoly -bxor ($c -shr 1)) }
        else { $c = [uint32]($c -shr 1) }
    }
    $script:CrcTable[$n] = $c
}

function Get-Crc32([byte[]]$Data) {
    [uint32]$crc = $script:UIntMax
    foreach ($b in $Data) {
        $idx = [int](($crc -bxor [uint32]$b) -band [uint32]255)
        $crc = [uint32]($script:CrcTable[$idx] -bxor ($crc -shr 8))
    }
    return [uint32]($crc -bxor $script:UIntMax)
}

function Write-U32BE([IO.Stream]$Stream, [uint32]$Value) {
    $Stream.WriteByte([byte](($Value -shr 24) -band 0xFF))
    $Stream.WriteByte([byte](($Value -shr 16) -band 0xFF))
    $Stream.WriteByte([byte](($Value -shr 8) -band 0xFF))
    $Stream.WriteByte([byte]($Value -band 0xFF))
}

function Write-PngChunk([IO.Stream]$Stream, [string]$Type, [byte[]]$Data) {
    Write-U32BE $Stream ([uint32]$Data.Length)
    $typeBytes = [Text.Encoding]::ASCII.GetBytes($Type)
    $Stream.Write($typeBytes, 0, 4)
    if ($Data.Length -gt 0) { $Stream.Write($Data, 0, $Data.Length) }
    $crcInput = New-Object byte[] (4 + $Data.Length)
    [Buffer]::BlockCopy($typeBytes, 0, $crcInput, 0, 4)
    if ($Data.Length -gt 0) { [Buffer]::BlockCopy($Data, 0, $crcInput, 4, $Data.Length) }
    Write-U32BE $Stream (Get-Crc32 $crcInput)
}

function New-SyntheticPng([int]$Width, [int]$Height, [int]$Variant) {
    $palettes = @(
        @(@(0, 0, 0, 0), @(0, 214, 200, 255), @(236, 84, 208, 255), @(250, 208, 72, 255)),
        @(@(0, 0, 0, 0), @(92, 140, 255, 255), @(255, 110, 90, 255), @(120, 230, 110, 255)),
        @(@(0, 0, 0, 0), @(236, 84, 208, 255), @(250, 208, 72, 255), @(0, 214, 200, 255))
    )
    $palette = $palettes[$Variant % $palettes.Count]
    $rowBytes = 1 + ($Width * 4)
    $raw = New-Object byte[] ($rowBytes * $Height)
    for ($y = 0; $y -lt $Height; $y++) {
        $row = $y * $rowBytes
        $raw[$row] = 0
        for ($x = 0; $x -lt $Width; $x++) {
            $index = 0
            if ($x -lt 2 -or $y -lt 2 -or $x -ge ($Width - 2) -or $y -ge ($Height - 2)) {
                $index = 1
            }
            else {
                $cx = [math]::Floor(($x - 2) / 4)
                $cy = [math]::Floor(($y - 2) / 4)
                if ((($cx + $cy) % 4) -eq 0) { $index = 0 }
                else { $index = 1 + ([int](($cx * 3 + $cy * 2 + $Variant) % 3)) }
            }
            $colour = $palette[$index]
            $at = $row + 1 + ($x * 4)
            $raw[$at] = [byte]$colour[0]
            $raw[$at + 1] = [byte]$colour[1]
            $raw[$at + 2] = [byte]$colour[2]
            $raw[$at + 3] = [byte]$colour[3]
        }
    }

    # zlib stream: 0x78 0x01, one final stored deflate block, Adler-32 of the raw scanlines.
    [uint32]$a = 1
    [uint32]$b = 0
    foreach ($value in $raw) {
        $a = ($a + $value) % 65521
        $b = ($b + $a) % 65521
    }
    [uint32]$adler = [uint32](($b -shl 16) -bor $a)

    $z = New-Object IO.MemoryStream
    $z.WriteByte(0x78)
    $z.WriteByte(0x01)
    $z.WriteByte(0x01)
    $len = $raw.Length
    $z.WriteByte([byte]($len -band 0xFF))
    $z.WriteByte([byte](($len -shr 8) -band 0xFF))
    $nlen = (-bnot $len) -band 0xFFFF
    $z.WriteByte([byte]($nlen -band 0xFF))
    $z.WriteByte([byte](($nlen -shr 8) -band 0xFF))
    $z.Write($raw, 0, $raw.Length)
    Write-U32BE $z $adler
    $zlib = $z.ToArray()
    $z.Dispose()

    $ihdr = New-Object IO.MemoryStream
    Write-U32BE $ihdr ([uint32]$Width)
    Write-U32BE $ihdr ([uint32]$Height)
    $ihdr.WriteByte(8)
    $ihdr.WriteByte(6)
    $ihdr.WriteByte(0)
    $ihdr.WriteByte(0)
    $ihdr.WriteByte(0)
    $ihdrBytes = $ihdr.ToArray()
    $ihdr.Dispose()

    $png = New-Object IO.MemoryStream
    $png.Write([byte[]]@(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A), 0, 8)
    Write-PngChunk $png 'IHDR' $ihdrBytes
    Write-PngChunk $png 'IDAT' $zlib
    Write-PngChunk $png 'IEND' (New-Object byte[] 0)
    $bytes = $png.ToArray()
    $png.Dispose()
    return ,$bytes
}

# ----- target folder safety -----

$target = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $target -PathType Leaf) { throw "Output path is a file: $target" }
if (Test-Path -LiteralPath $target -PathType Container) {
    $existing = @(Get-ChildItem -LiteralPath $target -Force -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        if (!$Force) { throw "Output folder is not empty: $target . Pass -Force to replace an existing synthetic workspace." }
        $manifest = Join-Path $target 'synthetic-workspace-manifest.json'
        $kind = ''
        if (Test-Path -LiteralPath $manifest -PathType Leaf) {
            try { $kind = [string](Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json).kind } catch { $kind = '' }
        }
        if ($kind -cne 'dqix-synthetic-workspace') { throw "Refusing to replace a non-empty folder that is not a synthetic workspace: $target" }
        $extended = '\\?\' + $target
        [IO.Directory]::Delete($extended, $true)
    }
}
[void][IO.Directory]::CreateDirectory($target)

# ----- verified QA-05 synthetic fixtures -----

$repoRoot = Split-Path -Parent $PSScriptRoot
$fixtureRoot = Join-Path $repoRoot 'tests\qa\synthetic'
$fixtureManifestPath = Join-Path $fixtureRoot 'MANIFEST.json'
if (!(Test-Path -LiteralPath $fixtureManifestPath -PathType Leaf)) { throw "QA-05 synthetic fixture manifest is missing: $fixtureManifestPath" }
$fixtureManifest = Get-Content -LiteralPath $fixtureManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$fixtureBytes = @{}
foreach ($fixtureName in @('unit.nsbmd', 'unit.nsbtx', 'unit.nsbca')) {
    $entry = @($fixtureManifest.files | Where-Object { $_.path -eq $fixtureName }) | Select-Object -First 1
    if ($null -eq $entry) { throw "QA-05 fixture manifest has no entry for $fixtureName" }
    $fixturePath = Join-Path $fixtureRoot $fixtureName
    if (!(Test-Path -LiteralPath $fixturePath -PathType Leaf)) { throw "QA-05 fixture is missing: $fixturePath" }
    $bytes = [IO.File]::ReadAllBytes($fixturePath)
    $hash = Get-Sha256Bytes $bytes
    if ($bytes.Length -ne [int]$entry.bytes -or $hash -cne ([string]$entry.sha256).ToLowerInvariant()) {
        throw "QA-05 fixture $fixtureName does not match its manifest hash or size."
    }
    $fixtureBytes[$fixtureName] = $bytes
}

# The committed QA-05 unit.nsbmd puts its dictionary offsets and material data where the native
# Dqix decoders find them, but Apicula (the converter the model host uses) reads the Nitro
# info-block data offsets from the model base. Build a synthetic quad with the standard Nitro
# layout Apicula expects, and patch the BCA0 container header to the standard header_size/num_sections
# fields. The QA-05 files under tests/qa/synthetic stay unchanged; the texture bank is used as-is.
function Set-SynthU16([byte[]]$Buffer, [int]$At, [int]$Value) {
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$Value), 0, $Buffer, $At, 2)
}
function New-SyntheticNitroModel([byte[]]$TextureBank, [string]$ModelName = 'unit') {
    # BMD0 with one MDL0 block and the TEX0 block copied from the synthetic bank. The container
    # carries two section offsets at 0x10 and 0x14, so MDL0 starts at 0x18.
    $tex0 = New-Object byte[] ($TextureBank.Length - 0x14)
    [Buffer]::BlockCopy($TextureBank, 0x14, $tex0, 0, $tex0.Length)
    # The QA-05 bank omits the palette block length field at TEX0+0x30; set it to 512/8 = 0x40 so
    # decoders capture the 512-byte palette block (the QA-05 fixture itself stays unchanged).
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]0x40), 0, $tex0, 0x30, 2)
    # The palette record offset is relative to the palette block (TEX0+0xB0), so its 16-bit word
    # offset at palette dictionary +0x14 is zero. The QA-05 bank stores 22 (bytes relative to TEX0)
    # there, which would index 0xB0 bytes past the palette block.
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]0), 0, $tex0, 0x7C, 2)
    $mdlSize = 0x1D0
    $texOffset = 0x18 + $mdlSize
    $totalSize = $texOffset + $tex0.Length
    $bytes = New-Object byte[] $totalSize
    function SetU32At([int]$At, [uint32]$Value) { [Buffer]::BlockCopy([BitConverter]::GetBytes($Value), 0, $bytes, $At, 4) }
    function SetU16At([int]$At, [int]$Value) { Set-SynthU16 $bytes $At $Value }
    function SetU8At([int]$At, [int]$Value) { $bytes[$At] = [byte]$Value }
    function SetNameAt([int]$At, [string]$Text) {
        $nameBytes = [Text.Encoding]::ASCII.GetBytes($Text)
        [Buffer]::BlockCopy($nameBytes, 0, $bytes, $At, [Math]::Min(16, $nameBytes.Length))
    }
    function SetInfoBlock([int]$At, [string]$Name, [uint32]$DataOffset) {
        SetU8At $At 0; SetU8At ($At + 1) 1; SetU16At ($At + 2) 0x28
        SetU16At ($At + 4) 8; SetU16At ($At + 6) 0x10; SetU32At ($At + 8) 0x17F
        SetU32At ($At + 0x0C) 0x00010045; SetU16At ($At + 0x10) 4; SetU16At ($At + 0x12) 8
        SetU32At ($At + 0x14) $DataOffset; SetNameAt ($At + 0x18) $Name
    }
    SetNameAt 0 'BMD0'; SetU16At 4 0xFEFF; SetU16At 6 2; SetU32At 8 ([uint32]$totalSize)
    SetU16At 0x0C 0x10; SetU16At 0x0E 2; SetU32At 0x10 0x18; SetU32At 0x14 ([uint32]$texOffset)
    SetNameAt 0x18 'MDL0'; SetU32At 0x1C ([uint32]$mdlSize)
    SetInfoBlock 0x20 $ModelName 0x30
    $model = 0x48
    SetU32At ($model + 0x00) 0x1A0
    SetU32At ($model + 0x04) 0x194
    SetU32At ($model + 0x08) 0xE4
    SetU32At ($model + 0x0C) 0x70
    SetU32At ($model + 0x10) 0x1A0
    SetU8At ($model + 0x17) 1; SetU8At ($model + 0x18) 1; SetU8At ($model + 0x19) 1
    SetU32At ($model + 0x1C) 0x1000; SetU32At ($model + 0x20) 0x1000
    SetU16At ($model + 0x24) 4; SetU16At ($model + 0x26) 1; SetU16At ($model + 0x28) 2; SetU16At ($model + 0x2A) 1
    SetU16At ($model + 0x2C) 0xF000; SetU16At ($model + 0x2E) 0xF000; SetU16At ($model + 0x30) 0xF000
    SetU16At ($model + 0x32) 0x1000; SetU16At ($model + 0x34) 0x1000; SetU16At ($model + 0x36) 0x1000
    SetInfoBlock ($model + 0x40) 'root' 0x28
    SetU16At ($model + 0x68) 7
    SetInfoBlock ($model + 0x70) 'body' 0x28
    $shape = $model + 0x98
    SetU16At ($shape + 0x02) 0x10; SetU32At ($shape + 0x08) 0x10; SetU32At ($shape + 0x0C) 60
    $cmds = $shape + 0x10
    SetU8At $cmds 0x40; SetU8At ($cmds + 1) 0x22; SetU8At ($cmds + 2) 0x23; SetU8At ($cmds + 3) 0x22
    SetU32At ($cmds + 4) 1; SetU32At ($cmds + 8) 0; SetU32At ($cmds + 12) 0; SetU32At ($cmds + 16) 0; SetU32At ($cmds + 20) 0
    $second = $cmds + 24
    SetU8At $second 0x23; SetU8At ($second + 1) 0x22; SetU8At ($second + 2) 0x23; SetU8At ($second + 3) 0
    SetU32At ($second + 4) 0x1000; SetU32At ($second + 8) 0; SetU32At ($second + 12) 0
    SetU32At ($second + 16) 0x10001000; SetU32At ($second + 20) 0
    $third = $second + 24
    SetU8At $third 0; SetU8At ($third + 1) 0; SetU8At ($third + 2) 0x23; SetU8At ($third + 3) 0x41
    SetU32At ($third + 4) 0x1000; SetU32At ($third + 8) 0
    $list = $model + 0xE4
    SetU16At $list 0x58; SetU16At ($list + 2) 0x84
    SetInfoBlock ($list + 4) 'skin' 0x2C
    $mat = $list + 0x2C
    SetU16At ($mat + 0x02) 0x2C
    SetU32At ($mat + 0x04) 0x7FFF7FFF
    SetU32At ($mat + 0x0C) 0x001F00C0
    SetU32At ($mat + 0x10) 0
    SetU32At ($mat + 0x14) 0
    SetU32At ($mat + 0x18) ([uint32]::MaxValue)
    SetU16At ($mat + 0x1C) 0; SetU16At ($mat + 0x1E) 0x1FCE
    SetU16At ($mat + 0x20) 32; SetU16At ($mat + 0x22) 32
    SetU32At ($mat + 0x24) 0x1000; SetU32At ($mat + 0x28) 0x1000
    # Pairing data offsets are relative to the material block base; material index bytes sit after
    # both pairing dictionaries (0xAC texture, 0xAD palette).
    foreach ($pairing in @(@{ At = ($list + 0x58); Name = 'unit'; IndexAt = 0xAC }, @{ At = ($list + 0x84); Name = 'colors'; IndexAt = 0xAD })) {
        $p = [int]$pairing.At
        SetU8At $p 0; SetU8At ($p + 1) 1; SetU16At ($p + 2) 0x28; SetU16At ($p + 4) 8; SetU16At ($p + 6) 0x10
        SetU32At ($p + 8) 0x17F; SetU32At ($p + 0x0C) 0x00010045; SetU16At ($p + 0x10) 4; SetU16At ($p + 0x12) 8
        SetU16At ($p + 0x14) ([int]$pairing.IndexAt); SetU8At ($p + 0x16) 1; SetU8At ($p + 0x17) 0
        SetNameAt ($p + 0x18) ([string]$pairing.Name)
        SetU8At ($list + [int]$pairing.IndexAt) 0
    }
    $render = $model + 0x194
    # Render script: multiply by object 0, bind material 0, draw piece 0, end. No matrix-stack
    # load is used, so the converted skeleton has one joint and Apicula's animation clip has one
    # target that the Dqix COLLADA reader can resolve.
    foreach ($value in @(0x06, 0, 0, 0, 0x04, 0, 0x05, 0, 0x01, 0, 0, 0)) {
        SetU8At $render ([int]$value); $render++
    }
    [Buffer]::BlockCopy($tex0, 0, $bytes, $texOffset, $tex0.Length)
    return ,$bytes
}
$fixtureBytes['unit.nsbmd'] = New-SyntheticNitroModel $fixtureBytes['unit.nsbtx']
# Give synthB a distinct MDL0 info-block name so its model bytes and SHA-256 differ from synthA.
# Both models still carry the same one-part, two-triangle quad and embedded synthetic texture.
$fixtureBytes['cube.nsbmd'] = New-SyntheticNitroModel $fixtureBytes['unit.nsbtx'] 'cube'
# Standard BCA0 container and info block with the QA-05 animation body (one idle clip, four still
# frames). Both the native DqixNsbca reader and Apicula accept this layout.
$clipBody = [byte[]]$fixtureBytes['unit.nsbca'][0x40..($fixtureBytes['unit.nsbca'].Length - 1)]
$clip = New-Object byte[] (0x44 + $clipBody.Length)
function SetClipText([int]$At, [string]$Text) { $n = [Text.Encoding]::ASCII.GetBytes($Text); [Buffer]::BlockCopy($n, 0, $clip, $At, [Math]::Min($n.Length, 16)) }
function SetClipU16([int]$At, [int]$Value) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$Value), 0, $clip, $At, 2) }
function SetClipU32([int]$At, [uint32]$Value) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint32]$Value), 0, $clip, $At, 4) }
SetClipText 0 'BCA0'; SetClipU16 4 0xFEFF; SetClipU16 6 0; SetClipU32 8 ([uint32]$clip.Length)
SetClipU16 0x0C 16; SetClipU16 0x0E 1; SetClipU32 0x10 0x14
SetClipText 0x14 'JNT0'; SetClipU32 0x18 ([uint32]($clip.Length - 0x14))
# JNT0 dictionary at 0x1C: count 1, data offset 0x10, entry size 4, info size 8, animation at 0x30, name 'idle'.
SetClipU16 0x1C 0; $clip[0x1D] = 1; SetClipU16 0x1E 0x28; SetClipU16 0x20 8; SetClipU16 0x22 0x10
SetClipU32 0x24 0x17F; SetClipU32 0x28 0; SetClipU16 0x2C 4; SetClipU16 0x2E 8; SetClipU32 0x30 0x30
SetClipText 0x34 'idle'
[Buffer]::BlockCopy($clipBody, 0, $clip, 0x44, $clipBody.Length)
# Zero the three constant translation values so the idle clip holds the rest pose.
SetClipU32 (0x44 + 0x1A) 0; SetClipU32 (0x44 + 0x1E) 0; SetClipU32 (0x44 + 0x22) 0
$fixtureBytes['unit.nsbca'] = $clip

$syntheticRomSha = Get-Sha256Text 'dqix-synthetic-workspace:no-rom'
$written = New-Object System.Collections.ArrayList
function Add-File([string]$Relative, [byte[]]$Bytes) {
    $full = Join-Path $target ($Relative -replace '/', '\')
    Write-BinaryFile $full $Bytes
    [void]$script:written.Add([ordered]@{ path = $Relative; bytes = [long]$Bytes.Length; sha256 = (Get-Sha256Bytes $Bytes) })
}
function Add-Text([string]$Relative, [string]$Text) {
    Add-File $Relative ($utf8.GetBytes((($Text -replace "`r`n", "`n") -replace "`r", "`n")))
}

# ----- synthetic models, textures, palettes and animation fixtures -----

$models = @(
    [ordered]@{ code = 'synthA'; name = 'Synthetic Quad'; bestiary = 1; level = 1; hp = 10; mp = 2; attack = 3; defence = 4; agility = 5; experience = 6; gold = 7; textureCount = 2; pngVariant = 0; pngVariantAlt = 2 },
    [ordered]@{ code = 'synthB'; name = 'Synthetic Cube'; bestiary = 2; level = 2; hp = 20; mp = 4; attack = 6; defence = 8; agility = 10; experience = 12; gold = 14; textureCount = 1; pngVariant = 1; pngVariantAlt = 1 }
)

$textureRows = New-Object System.Collections.ArrayList
$inventoryRows = New-Object System.Collections.ArrayList
$entityList = New-Object System.Collections.ArrayList
$fixtureUse = New-Object System.Collections.ArrayList

foreach ($model in $models) {
    $code = [string]$model.code
    $container = 'synthetic:container:' + $code
    $modelFileBytes = if ($code -eq 'synthB') { $fixtureBytes['cube.nsbmd'] } else { $fixtureBytes['unit.nsbmd'] }
    foreach ($suffix in @('nsbmd', 'nsbtx', 'nsbca')) {
        $fixtureName = 'unit.' + $suffix
        $dest = 'UNPACKED/synthetic/' + $code + '.' + $suffix
        $modelBytes = if ($suffix -eq 'nsbmd') { $modelFileBytes } else { $fixtureBytes[$fixtureName] }
        Add-File $dest $modelBytes
        $sig = switch ($suffix) { 'nsbmd' { 'BMD0' } 'nsbtx' { 'BTX0' } default { 'BCA0' } }
        [void]$inventoryRows.Add([ordered]@{
            Id = 'synthetic:file:' + $code + '.' + $suffix
            Source = 'SYNTHETIC/' + $code + '.' + $suffix
            Path = $dest
            Extension = '.' + $suffix
            Bytes = [long]$modelBytes.Length
            Status = 'synthetic fixture'
            Signature = $sig
            Parent = $container
            SHA256 = Get-Sha256Bytes $modelBytes
        })
        $fixtureSource = if ($suffix -eq 'nsbtx') { 'tests/qa/synthetic/unit.nsbtx' } else { 'scripts/New-DqixSyntheticWorkspace.ps1#synthetic-nitro-' + $suffix }
        [void]$fixtureUse.Add([ordered]@{ workspacePath = $dest; sourceFixture = $fixtureSource; bytes = [long]$modelBytes.Length; sha256 = Get-Sha256Bytes $modelBytes })
    }

    $entityId = 'monster:' + (9000 + [int]$model.bestiary).ToString('0000')
    $resourceList = New-Object System.Collections.ArrayList
    # The app's model host renders only a body resource whose pointer is marked 'verified' (its own
    # internal pointer check). This is a synthetic fixture: the entity, resource id, evidence source
    # and manifest still state that it is synthetic. Verified here means the fixture file matches
    # its recorded hash, not that it is game data.
    [void]$resourceList.Add([ordered]@{ ResourceId = 'synthetic:model:' + $code + '.nsbmd'; RelativePath = 'UNPACKED/synthetic/' + $code + '.nsbmd'; Family = 'model'; Role = 'model'; Confidence = 'verified'; Evidence = [ordered]@{ Source = 'synthetic test fixture'; Record = 'UNPACKED/synthetic/' + $code + '.nsbmd;sha256=' + (Get-Sha256Bytes $modelFileBytes); Note = 'QA-05 synthetic quad; not game data.' } })
    [void]$resourceList.Add([ordered]@{ ResourceId = 'synthetic:texture:' + $code + '.nsbtx'; RelativePath = 'UNPACKED/synthetic/' + $code + '.nsbtx'; Family = 'texture'; Role = 'texture'; Confidence = 'synthetic'; Evidence = [ordered]@{ Source = 'synthetic test fixture'; Record = 'UNPACKED/synthetic/' + $code + '.nsbtx'; Note = 'One 8x8 synthetic image; not game data.' } })
    [void]$resourceList.Add([ordered]@{ ResourceId = 'synthetic:animation:' + $code + '.nsbca'; RelativePath = 'UNPACKED/synthetic/' + $code + '.nsbca'; Family = 'animation'; Role = 'animation'; Confidence = 'synthetic'; Evidence = [ordered]@{ Source = 'synthetic test fixture'; Record = 'UNPACKED/synthetic/' + $code + '.nsbca'; Note = 'Four still frames; not game data.' } })

    [void]$entityList.Add([ordered]@{
        EntityId = $entityId
        EntityType = 'monster'
        Names = @([ordered]@{ Language = 'en'; Name = [string]$model.name; Kind = 'synthetic'; Confidence = 'synthetic' })
        Resources = @($resourceList.ToArray())
        Metadata = [ordered]@{
            SharedModelGroup = $code
            SharedModelGroupConfidence = 'synthetic'
            Level = [int]$model.level
            Family = 0
            Metal = $false
            Hp = [int]$model.hp
            Mp = [int]$model.mp
            Attack = [int]$model.attack
            Defence = [int]$model.defence
            Defense = [int]$model.defence
            Agility = [int]$model.agility
            Experience = [int]$model.experience
            Gold = [int]$model.gold
            TextureCount = [int]$model.textureCount
            AnimationCount = 1
            VariantCount = 1
            RenderingSupport = 'Synthetic fixture only; no game renderer claim.'
            ExportSupport = 'Synthetic fixture only.'
        }
        Synthetic = $true
    })

    $pngCount = if ([int]$model.textureCount -gt 1) { 2 } else { 1 }
    for ($t = 0; $t -lt $pngCount; $t++) {
        $texId = $code + '_0' + $t
        $variant = if ($t -eq 0) { [int]$model.pngVariant } else { [int]$model.pngVariantAlt }
        $pngBytes = New-SyntheticPng 32 32 $variant
        Add-File ('TEXTURE_LIBRARY/thumbnails/' + $texId + '.png') $pngBytes
        Add-File ('TEXTURE_LIBRARY/textures/' + $texId + '.png') $pngBytes
        [void]$textureRows.Add([ordered]@{
            AssetId = $texId
            SourceTexture = ([string]$model.name) + ' texture ' + $t + ' (synthetic)'
            Source = 'SYNTHETIC/enemy.gp2!' + $code + '.mon!' + $code + '.nsbmd'
            Category = 'Synthetic'
            Subcategory = 'Monster fixture'
            ThumbnailPath = 'thumbnails/' + $texId + '.png'
            Path = 'textures/' + $texId + '.png'
            SourcePath = 'UNPACKED/synthetic/' + $code + '.nsbtx'
            OriginalId = 'synthetic:texture:' + $texId
            Kind = 'synthetic-texture'
            Tags = 'synthetic'
            Palette = $texId + '_pl'
            PaletteSource = 'Synthetic 4-entry test palette (not game colors)'
            Layout = 'synthetic 32x32 tile'
            Language = 'en'
            PixelHash = Get-Sha256Bytes $pngBytes
            SourceSHA256 = Get-Sha256Bytes $fixtureBytes['unit.nsbtx']
            ReplacementReadiness = 'Synthetic test fixture only'
            ClassificationConfidence = 'Synthetic'
            Width = 32
            Height = 32
            OccurrenceCount = 1
        })
    }
}

$textureHeader = 'AssetId,SourceTexture,Source,Category,Subcategory,ThumbnailPath,Path,SourcePath,OriginalId,Kind,Tags,Palette,PaletteSource,Layout,Language,PixelHash,SourceSHA256,ReplacementReadiness,ClassificationConfidence,Width,Height,OccurrenceCount'
$textureLines = New-Object System.Collections.ArrayList
[void]$textureLines.Add($textureHeader)
foreach ($row in $textureRows) {
    $values = @($row.AssetId, $row.SourceTexture, $row.Source, $row.Category, $row.Subcategory, $row.ThumbnailPath, $row.Path, $row.SourcePath, $row.OriginalId, $row.Kind, $row.Tags, $row.Palette, $row.PaletteSource, $row.Layout, $row.Language, $row.PixelHash, $row.SourceSHA256, $row.ReplacementReadiness, $row.ClassificationConfidence, [string]$row.Width, [string]$row.Height, [string]$row.OccurrenceCount)
    foreach ($value in $values) { if (([string]$value).Contains(',')) { throw 'Synthetic texture CSV value contains a comma.' } }
    [void]$textureLines.Add(($values -join ','))
}
Add-Text 'TEXTURE_LIBRARY/assets.csv' (($textureLines -join "`n") + "`n")

$inventoryHeader = 'Id,Source,Path,Extension,Bytes,Status,Signature,Parent,SHA256'
$inventoryLines = New-Object System.Collections.ArrayList
[void]$inventoryLines.Add($inventoryHeader)
foreach ($row in $inventoryRows) {
    [void]$inventoryLines.Add((@($row.Id, $row.Source, $row.Path, $row.Extension, [string]$row.Bytes, $row.Status, $row.Signature, $row.Parent, $row.SHA256) -join ','))
}
Add-Text 'TEXTURE_EXPORT/files.csv' (($inventoryLines -join "`n") + "`n")

$semanticIndex = [ordered]@{
    Kind = 'dqix-semantic-index'
    SchemaVersion = 1
    Synthetic = $true
    ContainsGameData = $false
    Note = 'Synthetic test entities only. No Dragon Quest IX ROM or ROM-derived data is used.'
    RomSHA256 = $syntheticRomSha
    Entities = @($entityList.ToArray())
}
$semanticText = ConvertTo-StableJson $semanticIndex
Add-Text 'SEMANTIC_INDEX/semantic-index.json' $semanticText
$semanticBytes = $utf8.GetBytes($semanticText)
$semanticManifest = [ordered]@{
    Kind = 'dqix-semantic-index-manifest'
    SchemaVersion = 1
    Status = 'complete'
    Synthetic = $true
    ContainsGameData = $false
    Generator = 'scripts/New-DqixSyntheticWorkspace.ps1'
    SourceFingerprint = 'synthetic-workspace-v1'
    RomSHA256 = $syntheticRomSha
    Output = [ordered]@{ Path = 'semantic-index.json'; SHA256 = (Get-Sha256Bytes $semanticBytes); Bytes = [long]$semanticBytes.Length }
}
Add-Text 'SEMANTIC_INDEX/semantic-index.manifest.json' (ConvertTo-StableJson $semanticManifest)

$mode = if ($Minimal) { 'minimal' } else { 'full' }
$bundledSources = New-Object System.Collections.ArrayList
$bundledTools = New-Object System.Collections.ArrayList
if ($Minimal) {
    Add-Text 'checkpoint/viewer-checkpoint.json' (ConvertTo-StableJson ([ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-synthetic-checkpoint'
        Synthetic = $true
        ContainsGameData = $false
        RomSHA256 = $syntheticRomSha
        Note = 'Minimal synthetic checkpoint for the semantic index only. It is not an accepted game preparation checkpoint.'
    }))
}
else {
    # ----- full mode: synthetic preparation, manifests, schema and bundled helper sources -----
    # The native model host opens startup through StartupService: it needs a manifest directory,
    # verified catalog inputs, a preparation identity with a matching stage receipt, a schema
    # manifest, and helper sources it can hash. Every record below is synthetic and is listed in
    # the synthetic workspace manifest; no game data is present.

    $startupAssetRows = New-Object System.Collections.ArrayList
    $first = $true
    foreach ($textureRow in $textureRows) {
        $assetId = 'synthetic:asset:' + $textureRow.AssetId
        [void]$startupAssetRows.Add([ordered]@{
            AssetId = $assetId
            SourceTexture = $textureRow.SourceTexture
            PixelHash = $textureRow.PixelHash
            Path = 'TEXTURE_LIBRARY/' + $textureRow.Path
            Category = 'Synthetic'
            Width = 32
            Height = 32
            OccurrenceCount = $(if ($first) { 1 } else { 0 })
            Tags = 'synthetic'
            Source = $textureRow.Source
            Subcategory = $textureRow.Subcategory
            Kind = 'synthetic-texture'
            SourcePath = $textureRow.SourcePath
        })
        $first = $false
    }
    $startupAssetsHeader = 'AssetId,SourceTexture,PixelHash,Path,Category,Width,Height,OccurrenceCount,Tags,Source,Subcategory,Kind,SourcePath'
    $startupAssetLines = New-Object System.Collections.ArrayList
    [void]$startupAssetLines.Add($startupAssetsHeader)
    foreach ($row in $startupAssetRows) {
        $values = @($row.AssetId, $row.SourceTexture, $row.PixelHash, $row.Path, $row.Category, [string]$row.Width, [string]$row.Height, [string]$row.OccurrenceCount, $row.Tags, $row.Source, $row.Subcategory, $row.Kind, $row.SourcePath)
        foreach ($value in $values) { if (([string]$value).Contains(',')) { throw 'Synthetic startup asset value contains a comma.' } }
        [void]$startupAssetLines.Add(($values -join ','))
    }
    $startupAssetsText = ($startupAssetLines -join "`n") + "`n"
    Add-Text 'MANIFESTS/assets.csv' $startupAssetsText
    $startupAssetsSha = Get-Sha256Text $startupAssetsText

    $firstTexture = $textureRows[0]
    $startupOccurrenceHeader = 'AssetId,CanonicalPath,Source,SourceContextCategory,Subcategory,Kind,SourcePath,SourceSHA256'
    $startupOccurrenceValues = @(
        ('synthetic:asset:' + $firstTexture.AssetId),
        ('TEXTURE_LIBRARY/' + $firstTexture.Path),
        'SYNTHETIC/occurrence',
        'Synthetic',
        'Monster fixture',
        'synthetic-fixture',
        'UNPACKED/synthetic/synthA.nsbtx',
        (Get-Sha256Bytes $fixtureBytes['unit.nsbtx'])
    )
    $startupOccurrenceLine = $startupOccurrenceValues -join ','
    $startupOccurrencesText = $startupOccurrenceHeader + "`n" + $startupOccurrenceLine + "`n"
    Add-Text 'MANIFESTS/occurrences.csv' $startupOccurrencesText
    $startupOccurrencesSha = Get-Sha256Text $startupOccurrencesText

    $syntheticDataFingerprint = Get-Sha256Text 'dqix-synthetic-workspace:data:full-v1'
    $syntheticApplicationFingerprint = Get-Sha256Text 'dqix-synthetic-workspace:application:none'
    $syntheticStageKey = Get-Sha256Text 'dqix-synthetic-workspace:stage:synthetic-v1'

    Add-Text 'prepared-database.json' (ConvertTo-StableJson ([ordered]@{
        SchemaVersion = 2
        Kind = 'dqix-prepared-database'
        DatabaseVersion = 2
        MinimumReaderVersion = 1
        ApplicationVersion = 'synthetic-workspace-1'
        RomSHA256 = $syntheticRomSha
        DataFingerprint = $syntheticDataFingerprint
        Build = 'dqix-synthetic-workspace'
        Synthetic = $true
        ContainsGameData = $false
        Note = 'Synthetic schema manifest for a test fixture. It is not the record of a game preparation.'
    }))

    Add-Text 'preparation-identity.json' (ConvertTo-StableJson ([ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-preparation-identity'
        RomSHA256 = $syntheticRomSha
        PreparationVersion = 'synthetic-workspace-1'
        DataFingerprint = $syntheticDataFingerprint
        ApplicationFingerprint = $syntheticApplicationFingerprint
        Build = 'dqix-synthetic-workspace'
        Synthetic = $true
        ContainsGameData = $false
        Note = 'Synthetic preparation identity. It names one synthetic stage and no game stage.'
        Stages = @([ordered]@{
            Stage = 'synthetic'
            Directory = 'checkpoint'
            Upstream = @()
            StageKey = $syntheticStageKey
            Dependencies = @()
        })
    }))
    Add-Text 'stage-synthetic.json' (ConvertTo-StableJson ([ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-synthetic-stage-receipt'
        Stage = 'synthetic'
        Directory = 'checkpoint'
        RomSHA256 = $syntheticRomSha
        StageKey = $syntheticStageKey
        Synthetic = $true
        ContainsGameData = $false
        Note = 'Synthetic stage receipt matching the synthetic preparation identity.'
        Files = @()
    }))
    Add-Text 'preparation-run.json' (ConvertTo-StableJson ([ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-preparation-run'
        RomSHA256 = $syntheticRomSha
        PreparationVersion = 'synthetic-workspace-1'
        Build = 'dqix-synthetic-workspace'
        DataFingerprint = $syntheticDataFingerprint
        Complete = $true
        Synthetic = $true
        ContainsGameData = $false
        Note = 'Synthetic run record; no preparation stage ran.'
        Stages = @([ordered]@{ Stage = 'synthetic'; Status = 'completed'; Milliseconds = 0; Detail = 'synthetic fixture only' })
    }))

    # The helper sources a frozen build binds into the model identity. They are copied unchanged
    # from this repository (authored code and contract metadata, never game data) so a build that
    # carries no loose sources beside the executable can still find them inside the workspace.
    $bundledCode = @(
        @{ Name = 'DqixAreaScenes.cs'; Source = 'src/DqixDesktop/Maps/DqixAreaScenes.cs' },
        @{ Name = 'DqixMapGeometryExport.cs'; Source = 'src/DqixDesktop/Maps/DqixMapGeometryExport.cs' },
        @{ Name = 'DqixExportRules.cs'; Source = 'src/DqixDesktop/Export/DqixExportRules.cs' },
        @{ Name = 'DqixModelGeometry.cs'; Source = 'src/DqixDesktop/Models/DqixModelGeometry.cs' },
        @{ Name = 'DqixModelRaster.cs'; Source = 'src/DqixDesktop/Models/DqixModelRaster.cs' },
        @{ Name = 'DqixThumbnailIdentity.cs'; Source = 'src/DqixDesktop/Models/DqixThumbnailIdentity.cs' },
        @{ Name = 'DqixThumbnailGenerator.cs'; Source = 'src/DqixDesktop/Models/DqixThumbnailGenerator.cs' },
        @{ Name = 'DqixModelResources.cs'; Source = 'src/DqixDesktop/DqixModelResources.cs' },
        @{ Name = 'DqixAssetContainers.cs'; Source = 'src/DqixDesktop/Containers/DqixAssetContainers.cs' },
        @{ Name = 'DqixGpcVerifier.cs'; Source = 'src/DqixDesktop/Containers/DqixGpcVerifier.cs' },
        @{ Name = 'DqixRawMaterialContext.cs'; Source = 'src/DqixDesktop/Graphics/DqixRawMaterialContext.cs' }
    )
    $bundledContract = @(
        @{ Name = 'dqix-context-rules.json'; Source = 'data/dqix-context-rules.json' },
        @{ Name = 'dqix-language-evidence.json'; Source = 'data/dqix-language-evidence.json' },
        @{ Name = 'dqix-sprite-layout-evidence.json'; Source = 'data/dqix-sprite-layout-evidence.json' }
    )
    foreach ($entry in @($bundledCode + $bundledContract)) {
        $sourcePath = Join-Path $repoRoot ($entry.Source -replace '/', '\')
        if (!(Test-Path -LiteralPath $sourcePath -PathType Leaf)) { throw "Bundled source file is missing: $sourcePath" }
        $bytes = [IO.File]::ReadAllBytes($sourcePath)
        $dest = 'Runtime/' + $(if ($entry.Name.EndsWith('.cs')) { 'code' } else { 'contract' }) + '/' + $entry.Name
        Add-File $dest $bytes
        [void]$bundledSources.Add([ordered]@{
            path = $dest
            source = $entry.Source
            bytes = [long]$bytes.Length
            sha256 = Get-Sha256Bytes $bytes
            synthetic = $false
            kind = $(if ($entry.Name.EndsWith('.cs')) { 'authored-helper-source' } else { 'authored-contract-metadata' })
            note = 'Copied unchanged from this repository; composed code or metadata, no game data.'
        })
    }

    # The verified converter is a bundled tool, not a source file. Real workspaces keep it under
    # Runtime/tools and the app checks its pinned SHA256 before use. Copy the repository's pinned
    # converter (no game data) so a build with no tool beside its executable finds it here.
    $toolRoot = Join-Path $repoRoot 'apicula-latest-windows'
    $toolEntries = @(
        @{ Name = 'apicula.exe'; Relative = 'apicula-latest-windows/apicula.exe'; Kind = 'bundled-verified-converter' },
        @{ Name = 'LICENSE.txt'; Relative = 'apicula-latest-windows/LICENSE.txt'; Kind = 'bundled-tool-license' },
        @{ Name = 'SOURCE.txt'; Relative = 'apicula-latest-windows/SOURCE.txt'; Kind = 'bundled-tool-source-note' }
    )
    foreach ($entry in $toolEntries) {
        $sourcePath = Join-Path $toolRoot $entry.Name
        if (!(Test-Path -LiteralPath $sourcePath -PathType Leaf)) { throw "Bundled tool file is missing: $sourcePath" }
        $bytes = [IO.File]::ReadAllBytes($sourcePath)
        $dest = 'Runtime/tools/' + $entry.Relative
        Add-File $dest $bytes
        [void]$bundledTools.Add([ordered]@{
            path = $dest
            source = 'apicula-latest-windows/' + $entry.Name
            bytes = [long]$bytes.Length
            sha256 = Get-Sha256Bytes $bytes
            synthetic = $false
            kind = $entry.Kind
            note = 'Pinned bundled tool copied from this repository; verified by SHA256 before use, no game data.'
        })
    }

    Add-Text 'checkpoint/viewer-checkpoint.json' (ConvertTo-StableJson ([ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-synthetic-checkpoint'
        Status = 'validated'
        ArtifactValidated = $true
        CoverageAudited = $false
        FullyExported = $false
        PublicationPerformed = $false
        ManifestDirectory = 'MANIFESTS'
        DataWorkspace = '.'
        RomSHA256 = $syntheticRomSha
        CanonicalAssets = $startupAssetRows.Count
        Occurrences = 1
        PreservedBaselineAssets = 0
        PreservedBaselineOccurrences = 0
        Inputs = [ordered]@{ 'assets.csv' = $startupAssetsSha; 'occurrences.csv' = $startupOccurrencesSha }
        Manifests = @(
            [ordered]@{ Name = 'assets.csv'; SHA256 = $startupAssetsSha },
            [ordered]@{ Name = 'occurrences.csv'; SHA256 = $startupOccurrencesSha }
        )
        Synthetic = $true
        ContainsGameData = $false
        Note = 'Synthetic validated checkpoint for the model host. All paths are relative to this workspace; the ROM hash is a synthetic placeholder and no game data is present.'
    }))
}

Add-Text 'FONT_MASK_LIBRARY/manifest.json' (ConvertTo-StableJson ([ordered]@{
    Kind = 'dqix-synthetic-font-mask-library'
    SchemaVersion = 1
    Synthetic = $true
    ContainsGameData = $false
    Entries = @()
}))

Add-Text 'SYNTHETIC_WORKSPACE.txt' @"
SYNTHETIC WORKSPACE - NO DRAGON QUEST IX DATA

This folder was made by scripts/New-DqixSyntheticWorkspace.ps1 ($mode mode).
It contains no ROM and no ROM-derived data.
Every name, number, palette and image here is a synthetic test fixture.
The Runtime folder holds authored helper code and contract metadata from the repository.
Use it for automated UI, model-render and Linux testing only.
"@

$fileList = @($written.ToArray())
$totalBytes = [long]0
foreach ($item in $fileList) { $totalBytes += [long]$item.bytes }
$workspaceManifest = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-synthetic-workspace'
    mode = $mode
    synthetic = $true
    containsGameData = $false
    noRom = $true
    generatedBy = 'scripts/New-DqixSyntheticWorkspace.ps1'
    note = 'Synthetic workspace from existing QA-05 fixtures and generated catalog rows. No Dragon Quest IX ROM or ROM-derived data is used. All names, numbers, palettes and images are synthetic; Runtime helper files are authored repository code copied unchanged.'
    romSha256 = $syntheticRomSha
    sourceFixtures = @($fixtureUse.ToArray())
    bundledSources = @($bundledSources.ToArray())
    bundledTools = @($bundledTools.ToArray())
    fileCount = $fileList.Count
    totalBytes = $totalBytes
    files = $fileList
}
$manifestText = ConvertTo-StableJson $workspaceManifest
Add-Text 'synthetic-workspace-manifest.json' $manifestText

$manifestBytes = [IO.File]::ReadAllBytes((Join-Path $target 'synthetic-workspace-manifest.json'))
$allFiles = @(Get-ChildItem -LiteralPath $target -Recurse -File)
$allBytes = [long]0
foreach ($file in $allFiles) { $allBytes += $file.Length }
$clock.Stop()
Write-Output ('SYNTHETIC_WORKSPACE|path=' + $target + '|mode=' + $mode + '|files=' + $allFiles.Count + '|bytes=' + $allBytes + '|elapsedMs=' + [int][Math]::Round($clock.Elapsed.TotalMilliseconds) + '|manifestSha256=' + (Get-Sha256Bytes $manifestBytes))
