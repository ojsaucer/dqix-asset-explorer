# QA-05: build the small synthetic acceptance dataset.
#
# Every byte below is made here from a layout the readers document. The dataset holds no Dragon
# Quest IX content: the model is a quad, the texture is one colour, the clip holds still frames,
# the package holds those same files, and the text is two invented words. It exists so the model,
# texture, clip, package and text paths can be exercised with no ROM and in seconds.
#
# The files are committed under tests/qa/synthetic. This script rebuilds them byte for byte and
# proves the rebuild still hashes to the committed record:
#
#   powershell -NoProfile -File tests/qa/New-DqixSyntheticDataset.ps1 -Verify
#
# Run without -Verify (or with -Force) to write the files again after a layout change.
param(
    [string]$OutputPath,
    [switch]$Force,
    [switch]$Verify
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([String]::IsNullOrEmpty($OutputPath)) { $OutputPath = Join-Path $PSScriptRoot 'synthetic' }
$OutputPath = [IO.Path]::GetFullPath($OutputPath)

function Set-Byte([byte[]]$Buffer, [int]$At, [int]$Value) { $Buffer[$At] = [byte]$Value }
function Set-U16([byte[]]$Buffer, [int]$At, [int]$Value) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$Value), 0, $Buffer, $At, 2) }
function Set-U32([byte[]]$Buffer, [int]$At, [uint32]$Value) { [Buffer]::BlockCopy([BitConverter]::GetBytes($Value), 0, $Buffer, $At, 4) }
function Set-Ascii([byte[]]$Buffer, [int]$At, [string]$Text) {
    $bytes = [Text.Encoding]::ASCII.GetBytes($Text)
    [Buffer]::BlockCopy($bytes, 0, $Buffer, $At, [Math]::Min($bytes.Length, 16))
}
function Set-Name([byte[]]$Buffer, [int]$At, [string]$Text) {
    $bytes = [Text.Encoding]::ASCII.GetBytes($Text)
    [Buffer]::BlockCopy($bytes, 0, $Buffer, $At, [Math]::Min($bytes.Length, 16))
}

# One BMD0: a node, a quad shape with texcoords, a material that names "unit" through the material
# pairing dictionary, and a render script that binds material 0 and node 0 to shape 0. The layout is
# the one the retail character models use, cut down to one node, one shape and one material.
function New-Model {
    $bmd = New-Object byte[] 0x1E0
    Set-Ascii $bmd 0 'BMD0'
    Set-U16 $bmd 4 0xFEFF
    Set-U16 $bmd 6 2
    Set-U32 $bmd 8 0x1E0
    Set-U16 $bmd 0x0C 0x10
    Set-U16 $bmd 0x0E 1
    Set-U32 $bmd 0x10 0x14
    Set-Ascii $bmd 0x14 'MDL0'
    Set-U32 $bmd 0x18 0x1CC
    $bmd[0x1C] = 0; $bmd[0x1D] = 1
    Set-U16 $bmd 0x1E 0x28
    Set-U16 $bmd 0x20 8
    Set-U16 $bmd 0x22 0x10
    Set-U32 $bmd 0x24 0x17F
    Set-U32 $bmd 0x28 0x00010045
    Set-U16 $bmd 0x2C 4
    Set-U16 $bmd 0x2E 8
    Set-U32 $bmd 0x30 0x30
    Set-Name $bmd 0x34 'unit'
    $model = 0x44
    Set-U32 $bmd ($model + 0x00) 0x19C
    Set-U32 $bmd ($model + 0x04) 0x194
    Set-U32 $bmd ($model + 0x08) 0x110
    Set-U32 $bmd ($model + 0x0C) 0x70
    Set-U32 $bmd ($model + 0x10) 0
    $bmd[$model + 0x17] = 1
    $bmd[$model + 0x18] = 1
    $bmd[$model + 0x19] = 1
    Set-U16 $bmd ($model + 0x24) 4
    Set-U16 $bmd ($model + 0x26) 1
    Set-U16 $bmd ($model + 0x28) 2
    Set-U16 $bmd ($model + 0x2A) 1
    $nodes = $model + 0x40
    $bmd[$nodes] = 0; $bmd[$nodes + 1] = 1
    Set-U16 $bmd ($nodes + 2) 0x28
    Set-U16 $bmd ($nodes + 4) 8
    Set-U16 $bmd ($nodes + 6) 0x10
    Set-U32 $bmd ($nodes + 8) 0x17F
    Set-U32 $bmd ($nodes + 0x0C) 0x00010045
    Set-U16 $bmd ($nodes + 0x10) 4
    Set-U16 $bmd ($nodes + 0x12) 8
    Set-U32 $bmd ($nodes + 0x14) 0x28
    Set-Name $bmd ($nodes + 0x18) 'root'
    Set-U16 $bmd ($nodes + 0x28) 7
    $shapes = $model + 0x70
    $bmd[$shapes] = 0; $bmd[$shapes + 1] = 1
    Set-U16 $bmd ($shapes + 2) 0x28
    Set-U16 $bmd ($shapes + 4) 8
    Set-U16 $bmd ($shapes + 6) 0x10
    Set-U32 $bmd ($shapes + 8) 0x17F
    Set-U32 $bmd ($shapes + 0x0C) 0x00010045
    Set-U16 $bmd ($shapes + 0x10) 4
    Set-U16 $bmd ($shapes + 0x12) 8
    Set-U32 $bmd ($shapes + 0x14) 0x28
    Set-Name $bmd ($shapes + 0x18) 'body'
    $shape = 0xDC
    Set-U16 $bmd ($shape + 0x02) 0x10
    Set-U32 $bmd ($shape + 0x08) 0x10
    Set-U32 $bmd ($shape + 0x0C) 60
    # GXFIFO, four opcodes per word: BEGIN, then a texcoord and a vertex per corner, then END.
    $commands = $shape + 0x10
    Set-Byte $bmd $commands 0x40
    Set-Byte $bmd ($commands + 1) 0x22
    Set-Byte $bmd ($commands + 2) 0x23
    Set-Byte $bmd ($commands + 3) 0x22
    Set-U32 $bmd ($commands + 4) 1
    Set-U32 $bmd ($commands + 8) 0
    Set-U32 $bmd ($commands + 12) 0
    Set-U32 $bmd ($commands + 16) 0
    Set-U32 $bmd ($commands + 20) 0
    $second = $commands + 24
    Set-Byte $bmd $second 0x23
    Set-Byte $bmd ($second + 1) 0x22
    Set-Byte $bmd ($second + 2) 0x23
    Set-Byte $bmd ($second + 3) 0x00
    Set-U32 $bmd ($second + 4) 0x1000
    Set-U32 $bmd ($second + 8) 0
    Set-U32 $bmd ($second + 12) 0
    Set-U32 $bmd ($second + 16) (0x1000 -bor (0x1000 -shl 16))
    Set-U32 $bmd ($second + 20) 0
    $third = $second + 24
    Set-Byte $bmd $third 0x00
    Set-Byte $bmd ($third + 1) 0x00
    Set-Byte $bmd ($third + 2) 0x23
    Set-Byte $bmd ($third + 3) 0x41
    Set-U32 $bmd ($third + 4) 0x1000
    Set-U32 $bmd ($third + 8) 0
    # Material list with a texture pairing dictionary that names the image.
    $list = $model + 0x110
    Set-U16 $bmd $list 0x58
    Set-U16 $bmd ($list + 2) 0
    $materials = $list + 4
    $bmd[$materials] = 0; $bmd[$materials + 1] = 1
    Set-U16 $bmd ($materials + 2) 0x28
    Set-U16 $bmd ($materials + 4) 8
    Set-U16 $bmd ($materials + 6) 0x10
    Set-U32 $bmd ($materials + 8) 0x17F
    Set-U32 $bmd ($materials + 0x0C) 0x00010045
    Set-U16 $bmd ($materials + 0x10) 4
    Set-U16 $bmd ($materials + 0x12) 8
    Set-U32 $bmd ($materials + 0x14) 0x2C
    Set-Name $bmd ($materials + 0x18) 'skin'
    $material = $list + 0x2C
    Set-U16 $bmd ($material + 0x02) 0x2C
    Set-U32 $bmd ($material + 0x04) 0x7FFF7FFF
    Set-U32 $bmd ($material + 0x0C) 0x001F0000
    Set-U32 $bmd ($material + 0x18) 4294967295
    Set-U16 $bmd ($material + 0x1E) 0x1FCE
    Set-U32 $bmd ($material + 0x24) 0x1000
    Set-U32 $bmd ($material + 0x28) 0x1000
    $pairing = $list + 0x58
    $bmd[$pairing] = 0; $bmd[$pairing + 1] = 1
    Set-U16 $bmd ($pairing + 0x0C) 0
    Set-U16 $bmd ($pairing + 0x10) 4
    Set-U16 $bmd ($pairing + 0x14) 0x6F
    Set-Byte $bmd ($pairing + 0x16) 1
    Set-Name $bmd ($pairing + 0x18) 'unit'
    # Render script: bind material 0, load node 0's matrix, draw shape 0, end.
    Set-Byte $bmd 0x1D8 0x04
    Set-Byte $bmd 0x1D9 0
    Set-Byte $bmd 0x1DA 0x03
    Set-Byte $bmd 0x1DB 0
    Set-Byte $bmd 0x1DC 0x05
    Set-Byte $bmd 0x1DD 0
    Set-Byte $bmd 0x1DE 0x01
    return ,$bmd
}

# One BTX0 bank: one 4bpp image called "unit" and a two-entry palette. The reader takes four
# offsets from the TEX0 header (texture dictionary at +0x0E, texel block at +0x14, palette
# dictionary at +0x34, palette block at +0x38), and each dictionary record points at its data.
# The two texel colours are index 1, which the palette makes 0x4210 = (132,132,132), and index 0,
# which stays transparent by the format rule, so a test checks real pixels and not a file header.
function New-Bank {
    $tex = 20
    $texelCount = 32
    $paletteSize = 512
    $texLength = 0xB0 + $paletteSize
    $b = New-Object byte[] ($tex + $texLength)
    Set-Ascii $b 0 'BTX0'
    Set-U16 $b 4 0xFEFF
    Set-U32 $b 8 $b.Length
    Set-U16 $b 12 16
    Set-U16 $b 14 1
    Set-U32 $b 16 $tex
    Set-Ascii $b $tex 'TEX0'
    Set-U32 $b ($tex + 4) $texLength
    Set-U16 $b ($tex + 0x0E) 0x3C     # texture dictionary at TEX0+60
    Set-U32 $b ($tex + 0x14) 0x90     # texels at TEX0+144
    Set-U32 $b ($tex + 0x34) 0x68     # palette dictionary at TEX0+104
    Set-U32 $b ($tex + 0x38) 0xB0     # palette data at TEX0+176
    # Texture dictionary at TEX0+0x3C: one 8-byte record, width 8, height 8, 4bpp, data at +0.
    $textureDictionary = $tex + 0x3C
    $b[$textureDictionary] = 0; $b[$textureDictionary + 1] = 1
    Set-U16 $b ($textureDictionary + 0x10) 8
    Set-U32 $b ($textureDictionary + 0x14) (([uint32]3 -shl 26) -bor ([uint32]1 -shl 29))
    Set-Name $b ($textureDictionary + 0x1C) 'unit'
    # Palette dictionary at TEX0+0x68: one 4-byte record whose u16 is an offset in 8-byte words.
    $paletteDictionary = $tex + 0x68
    $b[$paletteDictionary] = 0; $b[$paletteDictionary + 1] = 1
    Set-U16 $b ($paletteDictionary + 0x10) 4
    Set-U16 $b ($paletteDictionary + 0x14) 22      # 22 words = 176 = the palette block
    Set-Name $b ($paletteDictionary + 0x18) 'colors'
    for ($i = 0; $i -lt $texelCount; $i++) { $b[$tex + 0x90 + $i] = 0x11 }
    $b[$tex + 0x90 + $texelCount - 1] = 0
    Set-U16 $b ($tex + 0xB0) 0x0000                # index 0: transparent
    Set-U16 $b ($tex + 0xB0 + 2) 0x4210            # index 1: 15-bit grey, decodes to 132
    return ,$b
}

# One BCA0 clip: a JNT0 dictionary with one name, one J.AC animation, one track that holds a
# constant translation of 1.0 and a constant scale of 1.0 on bone 0. Flags 0x3938 mean "all six
# values present and constant", the shape Test-DqixNsbcaClipExport proves the reader accepts.
function New-Clip([int]$Frames) {
    $stream = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $section = 0x14
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BCA0'))
        $writer.Write([uint16]0xFEFF)
        $writer.Write([uint16]0)
        $writer.Write([uint32]0)
        $writer.Write([uint32]0)
        $writer.Write([uint32]$section)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('JNT0'))
        $writer.Write([uint32]0)
        $name = [byte[]]::new(16)
        [Array]::Copy([Text.Encoding]::ASCII.GetBytes('idle'), $name, 4)
        $dictionary = 0x10 + 4 + 16
        $writer.Write([byte]0); $writer.Write([byte]1)
        $writer.Write([uint16]$dictionary); $writer.Write([uint16]0)
        $writer.Write([uint16]0x0C)
        $writer.Write([uint32]0)
        $writer.Write([uint16]4); $writer.Write([uint16]8)
        $writer.Write([uint32](8 + $dictionary))
        $writer.Write($name)
        $trackOffset = 0x14 + 2
        $trackSize = 4 + 12 + 4 + 24
        $pivotOffset = $trackOffset + $trackSize
        $basisOffset = $pivotOffset + 6
        $writer.Write([Text.Encoding]::ASCII.GetBytes('J')); $writer.Write([byte]0)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('AC'))
        $writer.Write([uint16]$Frames); $writer.Write([uint16]1)
        $writer.Write([int32]0)
        $writer.Write([uint32]$pivotOffset); $writer.Write([uint32]$basisOffset)
        $writer.Write([uint16]$trackOffset)
        $writer.Write([uint16]0x3938); $writer.Write([byte]0); $writer.Write([byte]0)
        for ($i = 0; $i -lt 3; $i++) { $writer.Write([int32]0x1000) }
        $writer.Write([uint16]0x8000); $writer.Write([uint16]0)
        for ($i = 0; $i -lt 3; $i++) { $writer.Write([int32]0x1000); $writer.Write([int32]0) }
        $writer.Write([uint16]0); $writer.Write([int16]4096); $writer.Write([int16]0)
        $writer.Flush()
        $bytes = $stream.ToArray()
        [Array]::Copy([BitConverter]::GetBytes([uint32]$bytes.Length), 0, $bytes, 8, 4)
        [Array]::Copy([BitConverter]::GetBytes([uint32]($bytes.Length - $section)), 0, $bytes, $section + 4, 4)
        return ,$bytes
    } finally { $writer.Dispose(); $stream.Dispose() }
}

# One NARC: a named root with a BTAF allocation table, a BTNF name table and a GMIF payload.
function New-Narc([string[]]$Names, [byte[][]]$Payloads) {
    $table = [Collections.Generic.List[byte]]::new()
    foreach ($name in $Names) {
        $table.Add([byte]$name.Length)
        foreach ($c in $name.ToCharArray()) { $table.Add([byte][char]$c) }
    }
    $table.Add(0)
    while (($table.Count % 4) -ne 0) { $table.Add(0) }
    $btaf = 12 + 8 * $Names.Count
    $btnf = 16 + $table.Count
    $data = 0
    foreach ($payload in $Payloads) { $data += $payload.Length }
    $total = 16 + $btaf + $btnf + 8 + $data
    $b = New-Object byte[] $total
    Set-Ascii $b 0 'NARC'
    Set-U16 $b 4 0xFFFE
    Set-U16 $b 6 0x100
    Set-U32 $b 8 $total
    Set-U16 $b 0x0C 16
    Set-U16 $b 0x0E 3
    Set-Ascii $b 16 'BTAF'
    Set-U32 $b 20 $btaf
    Set-U16 $b 24 $Names.Count
    $cursor = 0
    for ($i = 0; $i -lt $Names.Count; $i++) {
        Set-U32 $b (28 + $i * 8) $cursor
        $cursor += $Payloads[$i].Length
        Set-U32 $b (28 + $i * 8 + 4) $cursor
    }
    $nameBlock = 16 + $btaf
    Set-Ascii $b $nameBlock 'BTNF'
    Set-U32 $b ($nameBlock + 4) $btnf
    Set-U32 $b ($nameBlock + 8) 8
    Set-U16 $b ($nameBlock + 12) 0
    Set-U16 $b ($nameBlock + 14) 1
    [Array]::Copy($table.ToArray(), 0, $b, $nameBlock + 16, $table.Count)
    $stream = $nameBlock + $btnf
    Set-Ascii $b $stream 'GMIF'
    Set-U32 $b ($stream + 4) (8 + $data)
    $at = $stream + 8
    foreach ($payload in $Payloads) { [Array]::Copy($payload, 0, $b, $at, $payload.Length); $at += $payload.Length }
    return ,$b
}

# One text table: four header words and a NUL-terminated string block that starts where the header
# says. The words are invented, so no game text is copied.
function New-Text {
    $t = New-Object byte[] 0x2C
    Set-U32 $t 0 3
    Set-U32 $t 4 0x20
    Set-U32 $t 8 12
    Set-U32 $t 0xC 2
    $hello = [Text.Encoding]::ASCII.GetBytes('Hello')
    $world = [Text.Encoding]::ASCII.GetBytes('World')
    [Array]::Copy($hello, 0, $t, 0x20, $hello.Length)
    [Array]::Copy($world, 0, $t, 0x26, $world.Length)
    return ,$t
}

$model = New-Model
$bank = New-Bank
$clip = New-Clip 4
$text = New-Text
$pack = New-Narc @('unit.nsbmd', 'unit.nsbtx', 'unit.nsbca', 'strings.bin') @($model, $bank, $clip, $text)

$files = [ordered]@{
    'unit.nsbmd'  = $model
    'unit.nsbtx'  = $bank
    'unit.nsbca'  = $clip
    'strings.bin' = $text
    'pack.narc'   = $pack
}

function Get-Sha([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

if ($Verify) {
    $manifestPath = Join-Path $OutputPath 'MANIFEST.json'
    if (!(Test-Path -LiteralPath $manifestPath)) { throw "No MANIFEST.json at $manifestPath; run the generator first." }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $problems = [Collections.Generic.List[string]]::new()
    $seen = @{}
    foreach ($entry in $manifest.files) {
        $seen[$entry.path] = $true
        $path = Join-Path $OutputPath $entry.path
        if (!(Test-Path -LiteralPath $path)) { $problems.Add("missing $($entry.path)"); continue }
        $bytes = [IO.File]::ReadAllBytes($path)
        $sha = Get-Sha $bytes
        if ($bytes.Length -ne $entry.bytes) { $problems.Add("size $($entry.path): $($bytes.Length) not $($entry.bytes)") }
        if ($sha -ne $entry.sha256) { $problems.Add("hash $($entry.path): $sha not $($entry.sha256)") }
        Write-Output ("FILE $($entry.path) $($bytes.Length) $sha")
    }
    foreach ($name in $files.Keys) { if (!$seen.ContainsKey($name)) { $problems.Add("not in manifest: $name") } }
    foreach ($name in $files.Keys) {
        $onDisk = Join-Path $OutputPath $name
        if (!(Test-Path -LiteralPath $onDisk)) { continue }
        $live = Get-Sha ([IO.File]::ReadAllBytes($onDisk))
        $fresh = Get-Sha $files[$name]
        if ($live -ne $fresh) { $problems.Add("generator drift $name : committed $live , builder $fresh") }
    }
    if ($problems.Count -gt 0) {
        foreach ($problem in $problems) { Write-Output "FAIL $problem" }
        Write-Output "SYNTHETIC DATASET: FAIL ($($problems.Count) problem(s))"
        exit 1
    }
    Write-Output "SYNTHETIC DATASET: PASS ($($manifest.files.Count) files, $((($files.Values | ForEach-Object { $_.Length }) | Measure-Object -Sum).Sum) bytes)"
    exit 0
}

if ((Test-Path -LiteralPath $OutputPath) -and !$Force -and (Get-ChildItem -LiteralPath $OutputPath -File -ErrorAction SilentlyContinue).Count -gt 0) {
    throw "Output holds files: $OutputPath . Pass -Force to replace the dataset."
}
[void][IO.Directory]::CreateDirectory($OutputPath)
foreach ($name in $files.Keys) { [IO.File]::WriteAllBytes((Join-Path $OutputPath $name), $files[$name]) }

$entries = @()
$total = 0
foreach ($name in $files.Keys) {
    $total += $files[$name].Length
    $entries += [ordered]@{ path = $name; bytes = $files[$name].Length; sha256 = (Get-Sha $files[$name]) }
}
$manifest = [ordered]@{
    schemaVersion = 1
    kind = 'dqix-synthetic-acceptance-dataset'
    containsGameData = $false
    generator = 'tests/qa/New-DqixSyntheticDataset.ps1'
    regenerate = 'powershell -NoProfile -File tests/qa/New-DqixSyntheticDataset.ps1 -Force'
    verify = 'powershell -NoProfile -File tests/qa/New-DqixSyntheticDataset.ps1 -Verify'
    files = $entries
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputPath 'MANIFEST.json') -Encoding UTF8
Write-Output "WROTE $OutputPath ($($files.Count) files, $total bytes)"
foreach ($entry in $entries) { Write-Output ("FILE $($entry.path) $($entry.bytes) $($entry.sha256)") }
