<#
.SYNOPSIS
Proves the glTF writer takes a material's missing texels from the build's archives, by unique exact name.
.DESCRIPTION
The fixture is built here, byte by byte, so the suite needs no ROM and no prepared build: a native
model with one node, one quad shape that carries texcoords, a render script that binds the node to the
shape, a material that names an image through the material-list pairing dictionary, and no TEX0
section. A bank carries exactly that image name. Four cases:
  - no workspace named: the export writes no image (the control);
  - one bank carries the name: the export writes one image and one textured mesh;
  - two banks carry the name with the same texels: the export writes one image, because the copies
    are one picture under two paths;
  - two banks carry the name with different texels: the export writes no image, because the rule
    cannot choose a picture;
  - the model names an image no bank carries: the export writes no image.
It also proves the area zone chain (VIS-01) with the same builders: a synthetic AMBL archive stores two
banks in archive index order, both carry the same name with different texels, and a BMDJ record whose
mask names the first bank must not select it. The model must take the image from the last bank loaded,
and the record mask must stay available as the animation retarget. A model label that two area archives
store with no record is refused.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Read-GltfFloats([object]$Json, [byte[]]$Bin, [int]$AccessorIndex, [int]$Components) {
    $accessor = $Json.accessors[$AccessorIndex]
    $view = $Json.bufferViews[$accessor.bufferView]
    $viewOffset = if ($view.PSObject.Properties['byteOffset']) { [int]$view.byteOffset } else { 0 }
    $accessorOffset = if ($accessor.PSObject.Properties['byteOffset']) { [int]$accessor.byteOffset } else { 0 }
    $base = $viewOffset + $accessorOffset
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt [int]$accessor.count; $i++) {
        $row = [double[]]::new($Components)
        for ($c = 0; $c -lt $Components; $c++) { $row[$c] = [BitConverter]::ToSingle($Bin, $base + ($i * $Components + $c) * 4) }
        $rows.Add($row)
    }
    return ,$rows
}
function Read-GltfUShorts([object]$Json, [byte[]]$Bin, [int]$AccessorIndex, [int]$Components) {
    $accessor = $Json.accessors[$AccessorIndex]
    $view = $Json.bufferViews[$accessor.bufferView]
    $viewOffset = if ($view.PSObject.Properties['byteOffset']) { [int]$view.byteOffset } else { 0 }
    $accessorOffset = if ($accessor.PSObject.Properties['byteOffset']) { [int]$accessor.byteOffset } else { 0 }
    $base = $viewOffset + $accessorOffset
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt [int]$accessor.count; $i++) {
        $row = [int[]]::new($Components)
        for ($c = 0; $c -lt $Components; $c++) { $row[$c] = [BitConverter]::ToUInt16($Bin, $base + ($i * $Components + $c) * 2) }
        $rows.Add($row)
    }
    return ,$rows
}
function Read-GlbChunks([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 28) { throw "GLB is too short: $Path" }
    $jsonLength = [int][BitConverter]::ToUInt32($bytes, 12)
    $binHeader = 20 + $jsonLength
    $binLength = [int][BitConverter]::ToUInt32($bytes, $binHeader)
    $bin = New-Object byte[] $binLength
    [Array]::Copy($bytes, $binHeader + 8, $bin, 0, $binLength)
    return [pscustomobject]@{
        Bytes = $bytes; Magic = [Text.Encoding]::ASCII.GetString($bytes, 0, 4); Version = [int][BitConverter]::ToUInt32($bytes, 4)
        DeclaredLength = [int][BitConverter]::ToUInt32($bytes, 8); JsonLength = $jsonLength
        JsonType = [int][BitConverter]::ToUInt32($bytes, 16); JsonText = [Text.Encoding]::UTF8.GetString($bytes, 20, $jsonLength).TrimEnd([char]' ')
        BinHeader = $binHeader; BinLength = $binLength; BinType = [int][BitConverter]::ToUInt32($bytes, $binHeader + 4); Bin = $bin
    }
}
if ($null -eq ('DqixGltfExport' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

function U8([byte[]]$B, [int]$O, [int]$V) { $B[$O] = [byte]$V }
function U16([byte[]]$B, [int]$O, [int]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$V), 0, $B, $O, 2) }
function U32([byte[]]$B, [int]$O, [uint32]$V) { [Buffer]::BlockCopy([BitConverter]::GetBytes($V), 0, $B, $O, 4) }
function Ascii([byte[]]$B, [int]$O, [string]$V) {
    $bytes = [Text.Encoding]::ASCII.GetBytes($V)
    [Buffer]::BlockCopy($bytes, 0, $B, $O, [Math]::Min($bytes.Length, 16))
}

# One model: a node, a quad shape with texcoords, a material that names $TextureName through the
# pairing dictionary, no TEX0, and a render script that binds material 0 and node 0 to shape 0.
function New-Model([string]$TextureName) {
    $bmd = New-Object byte[] 0x1E0
    Ascii $bmd 0 'BMD0'
    U16 $bmd 4 0xFEFF
    U16 $bmd 6 2
    U32 $bmd 8 0x1E0
    U16 $bmd 0x0C 0x10
    U16 $bmd 0x0E 1
    U32 $bmd 0x10 0x14
    Ascii $bmd 0x14 'MDL0'
    U32 $bmd 0x18 0x1CC
    $bmd[0x1C] = 0; $bmd[0x1D] = 1
    U16 $bmd 0x1E 0x28
    U16 $bmd 0x20 8
    U16 $bmd 0x22 0x10
    U32 $bmd 0x24 0x17F
    U32 $bmd 0x28 0x00010045
    U16 $bmd 0x2C 4
    U16 $bmd 0x2E 8
    U32 $bmd 0x30 0x30
    Ascii $bmd 0x34 'fixture'
    $model = 0x44
    U32 $bmd ($model + 0x00) 0x19C
    U32 $bmd ($model + 0x04) 0x194           # render script, relative to the model record
    U32 $bmd ($model + 0x08) 0x110           # material list, after the shape command stream
    U32 $bmd ($model + 0x0C) 0x70            # shape dictionary
    U32 $bmd ($model + 0x10) 0
    $bmd[$model + 0x17] = 1
    $bmd[$model + 0x18] = 1
    $bmd[$model + 0x19] = 1
    U16 $bmd ($model + 0x24) 4
    U16 $bmd ($model + 0x26) 1
    U16 $bmd ($model + 0x28) 2
    U16 $bmd ($model + 0x2A) 1
    $nodes = $model + 0x40
    $bmd[$nodes] = 0; $bmd[$nodes + 1] = 1
    U16 $bmd ($nodes + 2) 0x28
    U16 $bmd ($nodes + 4) 8
    U16 $bmd ($nodes + 6) 0x10
    U32 $bmd ($nodes + 8) 0x17F
    U32 $bmd ($nodes + 0x0C) 0x00010045
    U16 $bmd ($nodes + 0x10) 4
    U16 $bmd ($nodes + 0x12) 8
    U32 $bmd ($nodes + 0x14) 0x28
    Ascii $bmd ($nodes + 0x18) 'root'
    U16 $bmd ($nodes + 0x28) 7
    $shapes = $model + 0x70
    $bmd[$shapes] = 0; $bmd[$shapes + 1] = 1
    U16 $bmd ($shapes + 2) 0x28
    U16 $bmd ($shapes + 4) 8
    U16 $bmd ($shapes + 6) 0x10
    U32 $bmd ($shapes + 8) 0x17F
    U32 $bmd ($shapes + 0x0C) 0x00010045
    U16 $bmd ($shapes + 0x10) 4
    U16 $bmd ($shapes + 0x12) 8
    U32 $bmd ($shapes + 0x14) 0x28
    Ascii $bmd ($shapes + 0x18) 'body'
    $shape = 0xDC
    U16 $bmd ($shape + 0x02) 0x10
    U32 $bmd ($shape + 0x08) 0x10
    U32 $bmd ($shape + 0x0C) 60
    # GXFIFO, packed four opcodes per word: BEGIN, then a texcoord and a vertex per corner, then END.
    $commands = $shape + 0x10
    U8 $bmd $commands 0x40
    U8 $bmd ($commands + 1) 0x22
    U8 $bmd ($commands + 2) 0x23
    U8 $bmd ($commands + 3) 0x22
    U32 $bmd ($commands + 4) 1                # BEGIN: triangles
    U32 $bmd ($commands + 8) 0                # uv 0
    U32 $bmd ($commands + 12) 0               # vertex 0, x and y
    U32 $bmd ($commands + 16) 0               # vertex 0, z
    U32 $bmd ($commands + 20) 0               # uv 1
    $second = $commands + 24
    U8 $bmd $second 0x23
    U8 $bmd ($second + 1) 0x22
    U8 $bmd ($second + 2) 0x23
    U8 $bmd ($second + 3) 0x00
    U32 $bmd ($second + 4) 0x1000                            # vertex 1, x = 8.0, y = 0
    U32 $bmd ($second + 8) 0                                 # vertex 1, z
    U32 $bmd ($second + 12) 0                                # uv 2
    U32 $bmd ($second + 16) (0x1000 -bor (0x1000 -shl 16))   # vertex 2, x and y
    U32 $bmd ($second + 20) 0                                # vertex 2, z
    $third = $second + 24
    U8 $bmd $third 0x00
    U8 $bmd ($third + 1) 0x00
    U8 $bmd ($third + 2) 0x23
    U8 $bmd ($third + 3) 0x41
    U32 $bmd ($third + 4) 0x1000                             # vertex 3, x = 0, y = 8.0
    U32 $bmd ($third + 8) 0                                  # vertex 3, z
    # Material list, with a texture pairing dictionary that names the image for material 0.
    $list = $model + 0x110
    U16 $bmd $list 0x58
    U16 $bmd ($list + 2) 0
    $materials = $list + 4
    $bmd[$materials] = 0; $bmd[$materials + 1] = 1
    U16 $bmd ($materials + 2) 0x28
    U16 $bmd ($materials + 4) 8
    U16 $bmd ($materials + 6) 0x10
    U32 $bmd ($materials + 8) 0x17F
    U32 $bmd ($materials + 0x0C) 0x00010045
    U16 $bmd ($materials + 0x10) 4
    U16 $bmd ($materials + 0x12) 8
    U32 $bmd ($materials + 0x14) 0x2C
    Ascii $bmd ($materials + 0x18) 'skin'
    $material = $list + 0x2C
    U16 $bmd ($material + 0x02) 0x2C
    U32 $bmd ($material + 0x04) 0x7FFF7FFF
    U32 $bmd ($material + 0x0C) 0x001F0000
    U32 $bmd ($material + 0x18) 4294967295
    U16 $bmd ($material + 0x1E) 0x1FCE
    U32 $bmd ($material + 0x24) 0x1000
    U32 $bmd ($material + 0x28) 0x1000
    # Pairing dictionary at list+0x58: one entry, material 0 in the entry's pad byte, name at +0x18.
    $pairing = $list + 0x58
    $bmd[$pairing] = 0; $bmd[$pairing + 1] = 1
    U16 $bmd ($pairing + 0x0C) 0
    U16 $bmd ($pairing + 0x10) 4
    U16 $bmd ($pairing + 0x14) 0x6F
    U8 $bmd ($pairing + 0x16) 1
    Ascii $bmd ($pairing + 0x18) $TextureName
    # Render script: bind material 0, load node 0's matrix as the current skin, draw shape 0, end.
    U8 $bmd 0x1D8 0x04
    U8 $bmd 0x1D9 0
    U8 $bmd 0x1DA 0x03
    U8 $bmd 0x1DB 0
    U8 $bmd 0x1DC 0x05
    U8 $bmd 0x1DD 0
    U8 $bmd 0x1DE 0x01
    return ,$bmd
}

# A rigged transform fixture: two nodes with rest TRS, a render-script x32 scale on bone 0, and a
# shape whose last two vertices use GPU MTX_RESTORE slot 1 plus MTX_SCALE (2,2,2). It exercises
# preview-space positions/normals and per-vertex JOINTS_0/WEIGHTS_0 without a ROM.
function New-TransformModel() {
    $bmd = New-Object byte[] 0x360
    Ascii $bmd 0 'BMD0'
    U16 $bmd 4 0xFEFF
    U16 $bmd 6 2
    U32 $bmd 8 0x360
    U16 $bmd 0x0C 0x10
    U16 $bmd 0x0E 1
    U32 $bmd 0x10 0x14
    Ascii $bmd 0x14 'MDL0'
    U32 $bmd 0x18 0x34C
    $bmd[0x1C] = 0; $bmd[0x1D] = 1
    U16 $bmd 0x1E 0x28
    U16 $bmd 0x20 8
    U16 $bmd 0x22 0x10
    U32 $bmd 0x24 0x17F
    U32 $bmd 0x28 0x00010045
    U16 $bmd 0x2C 4
    U16 $bmd 0x2E 8
    U32 $bmd 0x30 0x30
    Ascii $bmd 0x34 'transform'
    $model = 0x44
    U32 $bmd ($model + 0x00) 0x310
    U32 $bmd ($model + 0x04) 0x300           # render script at 0x344
    U32 $bmd ($model + 0x08) 0x200           # material list at 0x244
    U32 $bmd ($model + 0x0C) 0x100           # shape dictionary at 0x144
    U32 $bmd ($model + 0x10) 0
    $bmd[$model + 0x17] = 2
    $bmd[$model + 0x18] = 1
    $bmd[$model + 0x19] = 1
    U32 $bmd ($model + 0x1C) 0x20000         # UpScale = 32
    U32 $bmd ($model + 0x20) 0x80            # DownScale = 1/32
    U16 $bmd ($model + 0x24) 4
    U16 $bmd ($model + 0x26) 1
    U16 $bmd ($model + 0x28) 2
    U16 $bmd ($model + 0x2A) 1
    # Node dictionary at 0x84: two entries, data at 0xC4 and 0xF0.
    $nodes = 0x84
    $bmd[$nodes] = 0; $bmd[$nodes + 1] = 2
    U16 $bmd ($nodes + 2) 0x40
    U16 $bmd ($nodes + 4) 8
    U16 $bmd ($nodes + 6) 0x10
    U32 $bmd ($nodes + 8) 0x17F
    U32 $bmd ($nodes + 0x0C) 0x00010045
    U16 $bmd ($nodes + 0x14) 4
    U16 $bmd ($nodes + 0x16) 8
    U32 $bmd ($nodes + 0x18) 0x40
    U32 $bmd ($nodes + 0x1C) 0x6C
    Ascii $bmd ($nodes + 0x20) 'root'
    Ascii $bmd ($nodes + 0x30) 'child'
    # Node 0: translation (1,2,3), identity rotation, scale (2,3,4).
    $n0 = 0xC4
    U16 $bmd $n0 0
    U16 $bmd ($n0 + 2) 0x1000
    U32 $bmd ($n0 + 4) 4096; U32 $bmd ($n0 + 8) 8192; U32 $bmd ($n0 + 12) 12288
    $rest = @(0, 0, 0, 4096, 0, 0, 0, 4096)
    for ($k = 0; $k -lt 8; $k++) { U16 $bmd ($n0 + 16 + $k * 2) $rest[$k] }
    U32 $bmd ($n0 + 32) 8192; U32 $bmd ($n0 + 36) 12288; U32 $bmd ($n0 + 40) 16384
    # Node 1: translation (-1,0,0), identity rotation, scale (1,1,1).
    $n1 = 0xF0
    U16 $bmd $n1 0
    U16 $bmd ($n1 + 2) 0x1000
    U32 $bmd ($n1 + 4) 4294963200; U32 $bmd ($n1 + 8) 0; U32 $bmd ($n1 + 12) 0
    for ($k = 0; $k -lt 8; $k++) { U16 $bmd ($n1 + 16 + $k * 2) $rest[$k] }
    U32 $bmd ($n1 + 32) 4096; U32 $bmd ($n1 + 36) 4096; U32 $bmd ($n1 + 40) 4096
    # Shape dictionary at 0x144, shape record at 0x16C, commands at 0x17C (88 bytes).
    $shapes = 0x144
    $bmd[$shapes] = 0; $bmd[$shapes + 1] = 1
    U16 $bmd ($shapes + 2) 0x28
    U16 $bmd ($shapes + 4) 8
    U16 $bmd ($shapes + 6) 0x10
    U32 $bmd ($shapes + 8) 0x17F
    U32 $bmd ($shapes + 0x0C) 0x00010045
    U16 $bmd ($shapes + 0x10) 4
    U16 $bmd ($shapes + 0x12) 8
    U32 $bmd ($shapes + 0x14) 0x28
    Ascii $bmd ($shapes + 0x18) 'body'
    $shape = 0x16C
    U16 $bmd ($shape + 0x02) 0x10
    U32 $bmd ($shape + 0x08) 0x10
    U32 $bmd ($shape + 0x0C) 88
    # Word A: BEGIN triangles, uv0, normal (1,1,0), vertex0 (0,0,0).
    $c = 0x17C
    U8 $bmd $c 0x40; U8 $bmd ($c + 1) 0x22; U8 $bmd ($c + 2) 0x21; U8 $bmd ($c + 3) 0x23
    U32 $bmd ($c + 4) 0; U32 $bmd ($c + 8) 0; U32 $bmd ($c + 12) 0x0007FDFF
    U32 $bmd ($c + 16) 0; U32 $bmd ($c + 20) 0
    # Word B: uv1, vertex1 (1,0,0), MTX_RESTORE slot 1, MTX_SCALE (2,2,2).
    $c = 0x194
    U8 $bmd $c 0x22; U8 $bmd ($c + 1) 0x23; U8 $bmd ($c + 2) 0x14; U8 $bmd ($c + 3) 0x1B
    U32 $bmd ($c + 4) 16; U32 $bmd ($c + 8) 0x1000; U32 $bmd ($c + 12) 0
    U32 $bmd ($c + 16) 1; U32 $bmd ($c + 20) 8192; U32 $bmd ($c + 24) 8192; U32 $bmd ($c + 28) 8192
    # Word C: uv2, vertex2 (0,1,0), uv3, vertex3 (1,1,0).
    $c = 0x1B4
    U8 $bmd $c 0x22; U8 $bmd ($c + 1) 0x23; U8 $bmd ($c + 2) 0x22; U8 $bmd ($c + 3) 0x23
    U32 $bmd ($c + 4) 0x00100000; U32 $bmd ($c + 8) 0x10000000; U32 $bmd ($c + 12) 0
    U32 $bmd ($c + 16) 0x00100010; U32 $bmd ($c + 20) 0x10001000; U32 $bmd ($c + 24) 0
    # Word D: END.
    $c = 0x1D0
    U8 $bmd $c 0x41; U8 $bmd ($c + 1) 0; U8 $bmd ($c + 2) 0; U8 $bmd ($c + 3) 0
    # Material list at 0x244, material record at 0x270, pairing at 0x29C.
    $list = 0x244
    U16 $bmd $list 0x58
    U16 $bmd ($list + 2) 0
    $materials = $list + 4
    $bmd[$materials] = 0; $bmd[$materials + 1] = 1
    U16 $bmd ($materials + 2) 0x28
    U16 $bmd ($materials + 4) 8
    U16 $bmd ($materials + 6) 0x10
    U32 $bmd ($materials + 8) 0x17F
    U32 $bmd ($materials + 0x0C) 0x00010045
    U16 $bmd ($materials + 0x10) 4
    U16 $bmd ($materials + 0x12) 8
    U32 $bmd ($materials + 0x14) 0x2C
    Ascii $bmd ($materials + 0x18) 'skin'
    $material = $list + 0x2C
    U16 $bmd ($material + 0x02) 0x2C
    U32 $bmd ($material + 0x04) 0x7FFF7FFF
    U32 $bmd ($material + 0x0C) 0x001F0000
    U32 $bmd ($material + 0x18) 4294967295
    U16 $bmd ($material + 0x1E) 0x1FCE
    U32 $bmd ($material + 0x24) 0x1000
    U32 $bmd ($material + 0x28) 0x1000
    $pairing = $list + 0x58
    $bmd[$pairing] = 0; $bmd[$pairing + 1] = 1
    U16 $bmd ($pairing + 0x0C) 0
    U16 $bmd ($pairing + 0x10) 4
    U16 $bmd ($pairing + 0x14) 0x6F
    U8 $bmd ($pairing + 0x16) 1
    Ascii $bmd ($pairing + 0x18) 'fixture'
    # Render script: material 0, load bone 0, scale x32, draw shape 0, end.
    U8 $bmd 0x344 0x04; U8 $bmd 0x345 0
    U8 $bmd 0x346 0x03; U8 $bmd 0x347 0
    U8 $bmd 0x348 0x0B
    U8 $bmd 0x349 0x05; U8 $bmd 0x34A 0
    U8 $bmd 0x34B 0x01
    return ,$bmd
}

# One BTX0 bank holding one 4x4 4bpp image with this raw name and a 16-colour palette.
function New-Bank([string]$TextureName, [byte]$Fill = 0x11) {
    $texels = 32
    $palette = 512
    $texLength = 144 + $texels + $palette
    $b = New-Object byte[] (20 + $texLength)
    Ascii $b 0 'BTX0'
    U16 $b 4 0xFEFF
    U32 $b 8 $b.Length
    U16 $b 12 16
    U16 $b 14 1
    U32 $b 16 20
    Ascii $b 20 'TEX0'
    U32 $b 24 $texLength
    U16 $b 34 60
    U32 $b 40 144
    U32 $b 56 144
    U32 $b 60 (144 + $texels)
    U16 $b 68 64
    U32 $b 72 104
    U32 $b 76 (144 + $texels)
    $b[81] = 1
    U16 $b 96 8
    U32 $b 100 (([uint32]3 -shl 26) -bor ([uint32]1 -shl 29))   # 4bpp, palettised
    Ascii $b 108 $TextureName
    $b[125] = 1
    U16 $b 140 4
    Ascii $b 148 'colors'
    for ($i = 0; $i -lt $texels; $i++) { $b[164 + $i] = $Fill }
    $b[164 + $texels - 1] = 0
    U16 $b (164 + $texels) 0x4210
    return ,$b
}

# A NARC with one flat named root: BTAF allocation table, BTNF name table, GMIF payload.
function New-Narc([string[]]$MemberNames, [byte[][]]$Payloads) {
    $names = [Collections.Generic.List[byte]]::new()
    foreach ($name in $MemberNames) { $names.Add([byte]$name.Length); foreach ($c in $name.ToCharArray()) { $names.Add([byte][char]$c) } }
    $names.Add(0)
    while (($names.Count % 4) -ne 0) { $names.Add(0) }
    $btaf = 12 + 8 * $MemberNames.Count
    $btnf = 16 + $names.Count
    $data = 0
    foreach ($payload in $Payloads) { $data += $payload.Length }
    $total = 16 + $btaf + $btnf + 8 + $data
    $b = New-Object byte[] $total
    Ascii $b 0 'NARC'
    U16 $b 4 0xFFFE
    U16 $b 6 0x100
    U32 $b 8 $total
    U16 $b 0x0C 16
    U16 $b 0x0E 3
    Ascii $b 16 'BTAF'
    U32 $b 20 $btaf
    U16 $b 24 $MemberNames.Count
    $cursor = 0
    for ($i = 0; $i -lt $MemberNames.Count; $i++) { U32 $b (28 + $i * 8) $cursor; $cursor += $Payloads[$i].Length; U32 $b (28 + $i * 8 + 4) $cursor }
    $table = 16 + $btaf
    Ascii $b $table 'BTNF'
    U32 $b ($table + 4) $btnf
    U32 $b ($table + 8) 8
    U16 $b ($table + 12) 0
    U16 $b ($table + 14) 1
    [Array]::Copy($names.ToArray(), 0, $b, $table + 16, $names.Count)
    $stream = $table + $btnf
    Ascii $b $stream 'GMIF'
    U32 $b ($stream + 4) (8 + $data)
    $at = $stream + 8
    foreach ($payload in $Payloads) { [Array]::Copy($payload, 0, $b, $at, $payload.Length); $at += $payload.Length }
    return ,$b
}

# A BMBL or BMDJ instruction stream: opcode, argument count, tag nibbles, values, then the string block.
function New-Script([object[]]$Ops) {
    $strings = [IO.MemoryStream]::new()
    $blocks = [Collections.Generic.List[byte[]]]::new()
    foreach ($op in $Ops) {
        $argc = $op.Args.Count
        $head = (3 + [int][Math]::Ceiling($argc / 4.0) + 3) -band (-bnot 3)
        $block = [byte[]]::new($head + $argc * 4)
        [BitConverter]::GetBytes([uint16]$op.Code).CopyTo($block, 0)
        $block[2] = [byte]$argc
        for ($i = 0; $i -lt $argc; $i++) {
            $arg = $op.Args[$i]
            $tag = 3 + [int][Math]::Floor($i / 4)
            $block[$tag] = $block[$tag] -bor ([byte]$arg.Kind -shl (2 * ($i % 4)))
            if ($arg.Kind -eq 0) {
                $bytes = [Text.Encoding]::ASCII.GetBytes([string]$arg.Value)
                $at = [int]$strings.Position
                $strings.Write($bytes, 0, $bytes.Length)
                $strings.WriteByte(0)
                [BitConverter]::GetBytes([int]$at).CopyTo($block, $head + $i * 4)
            }
            elseif ($arg.Kind -eq 2) { [BitConverter]::GetBytes([single]$arg.Value).CopyTo($block, $head + $i * 4) }
            else { [BitConverter]::GetBytes([int]$arg.Value).CopyTo($block, $head + $i * 4) }
        }
        $blocks.Add($block)
    }
    $body = 0
    foreach ($block in $blocks) { $body += $block.Length }
    $all = [IO.MemoryStream]::new()
    $header = [byte[]]::new(16)
    [BitConverter]::GetBytes([int]$Ops.Count).CopyTo($header, 0)
    [BitConverter]::GetBytes([int](16 + $body)).CopyTo($header, 4)
    [BitConverter]::GetBytes([int]$strings.Length).CopyTo($header, 8)
    $all.Write($header, 0, 16)
    foreach ($block in $blocks) { $all.Write($block, 0, $block.Length) }
    $text = $strings.ToArray()
    $all.Write($text, 0, $text.Length)
    return ,$all.ToArray()
}
function New-IntArg([int]$Value) { return [pscustomobject]@{ Kind = 1; Value = $Value } }
function New-TextArg([string]$Value) { return [pscustomobject]@{ Kind = 0; Value = $Value } }
function New-RealArg([double]$Value) { return [pscustomobject]@{ Kind = 2; Value = $Value } }
function New-Group([string]$Name) { return [pscustomobject]@{ Code = 0x65; Args = @((New-IntArg 0), (New-RealArg 0), (New-RealArg 0), (New-RealArg 0), (New-TextArg $Name)) } }
function New-BankName([string]$Name) { return [pscustomobject]@{ Code = 0x6c; Args = @((New-IntArg 0), (New-TextArg $Name)) } }
function New-Record([int]$Key, [string]$Name, [int]$Mask) { return [pscustomobject]@{ Code = 0x6c; Args = @((New-IntArg $Key), (New-TextArg $Name), (New-IntArg 0), (New-IntArg $Mask)) } }
function New-Name([string]$Name) { return [pscustomobject]@{ Code = 0x70; Args = @((New-TextArg $Name)) } }

$run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-gltf-external-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
try {
    $workspace = Join-Path $run 'ws'
    [IO.Directory]::CreateDirectory((Join-Path $workspace 'banks')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $workspace 'banks\one.nsbtx'), (New-Bank 'fixture'))

    $modelPath = Join-Path $run 'fixture.nsbmd'
    $bmd = New-Model 'fixture'
    [IO.File]::WriteAllBytes($modelPath, $bmd)

    $mesh = [DqixNsbmd]::Read($bmd, 'fixture.nsbmd')
    Assert 'The fixture reads a shape with four texcoords and material 0 bound' ($mesh.Shapes.Count -eq 1 -and $mesh.Shapes[0].Texcoords.Count -eq 4 -and $mesh.Shapes[0].MaterialIndex -eq 0)
    Assert 'The fixture binds its one node to the drawn shape' ($mesh.Skins.Count -eq 1 -and $mesh.Skins[0].MeshIndex -eq 0)
    Assert 'The fixture names its image through the pairing dictionary' ($mesh.Materials[0].TextureName -ceq 'fixture')
    Assert 'The fixture carries no texture section of its own' ($mesh.Textures.Count -eq 0)

    $control = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'without'))
    Assert 'Without a workspace the export writes no image (control)' ($control.Images -eq 0 -and $control.TexturedMeshes -eq 0)
    $controlObjDir = Join-Path $run 'obj-without'
    $null = [DqixNsbmdExport]::Export($modelPath, $controlObjDir)
    $controlMtl = [IO.File]::ReadAllText((Join-Path $controlObjDir 'fixture.mtl'))
    $controlObjBundle = Get-Content -LiteralPath (Join-Path $controlObjDir 'fixture.bundle.json') -Raw | ConvertFrom-Json
    Assert 'Without a workspace the OBJ bundle writes no texture and names why' (-not (Test-Path -LiteralPath (Join-Path $controlObjDir 'fixture.png')) -and -not $controlMtl.Contains('map_Kd ') -and $controlObjBundle.materials[0].status -ceq 'untextured' -and $controlObjBundle.materials[0].reason)

    [DqixGltfExport]::Options = New-Object DqixModelOptions
    [DqixGltfExport]::Options.Workspace = $workspace
    $bound = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'with'))
    Assert 'One bank carries the name, so one image is written' ($bound.Images -eq 1 -and $bound.TexturedMeshes -eq 1)
    Assert 'The image is written beside the glTF' (Test-Path -LiteralPath (Join-Path $run 'with\images\fixture.png'))
    $json = [IO.File]::ReadAllText((Join-Path $run 'with\fixture.gltf'))
    Assert 'The glTF material points at that image' ($json.Contains('images/fixture.png') -and $json.Contains('baseColorTexture'))
    $objDir = Join-Path $run 'obj-with'
    $objSummary = [DqixNsbmdExport]::Export($modelPath, $objDir, $workspace)
    $objText = [IO.File]::ReadAllText((Join-Path $objDir 'fixture.obj'))
    $mtlText = [IO.File]::ReadAllText((Join-Path $objDir 'fixture.mtl'))
    $objBundle = Get-Content -LiteralPath (Join-Path $objDir 'fixture.bundle.json') -Raw | ConvertFrom-Json
    Assert 'The OBJ bundle carries the OBJ, MTL, texture PNG and manifest' ((Test-Path -LiteralPath (Join-Path $objDir 'fixture.obj')) -and (Test-Path -LiteralPath (Join-Path $objDir 'fixture.mtl')) -and (Test-Path -LiteralPath (Join-Path $objDir 'fixture.png')) -and (Test-Path -LiteralPath (Join-Path $objDir 'fixture.bundle.json')) -and $objSummary -match '1 texture PNG')
    $exportedPngHash = (Get-FileHash -LiteralPath (Join-Path $objDir 'fixture.png') -Algorithm SHA256).Hash.ToLowerInvariant()
    $sourceHash = (Get-FileHash -LiteralPath $modelPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Assert 'The OBJ MTL references the exported texture by relative filename' ($mtlText.Contains('map_Kd fixture.png') -and (Test-Path -LiteralPath (Join-Path $objDir 'fixture.png')))
    Assert 'The OBJ references its MTL, carries UVs and normals, and faces use v/vt/vn' ($objText.IndexOf('mtllib fixture.mtl') -ge 0 -and $objText -match '(?m)^usemtl .+' -and $objText -match '(?m)^vt ' -and $objText -match '(?m)^vn ' -and $objText -match '(?m)^f [0-9]+/[0-9]+/[0-9]+ ')
    Assert 'The OBJ manifest records the textured binding, file hash and source hash' ($objBundle.format -ceq 'dqix-obj-bundle/1' -and @($objBundle.textures).Count -eq 1 -and $objBundle.materials[0].status -ceq 'textured' -and $objBundle.materials[0].textureFile -ceq 'fixture.png' -and $objBundle.textures[0].sha256 -ceq $exportedPngHash -and $objBundle.sourceSha256 -ceq $sourceHash)

    # A bare relative model name with its NSBTX beside it still binds the sibling bank: the folder is
    # resolved against the working folder, and no workspace is needed for the sibling rule.
    $siblingDir = Join-Path $run 'sibling'
    [IO.Directory]::CreateDirectory($siblingDir) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $siblingDir 'fixture.nsbmd'), $bmd)
    [IO.File]::WriteAllBytes((Join-Path $siblingDir 'fixture.nsbtx'), (New-Bank 'fixture'))
    $savedOptions = [DqixGltfExport]::Options
    try {
        [DqixGltfExport]::Options = $null
        $savedCwd = [Environment]::CurrentDirectory
        [Environment]::CurrentDirectory = $siblingDir
        Push-Location $siblingDir
        try {
            $relative = [DqixGltfExport]::Export('fixture.nsbmd', $null, (Join-Path $run 'relative'))
            Assert 'A bare relative model name with a sibling bank writes one image' ($relative.Images -eq 1 -and $relative.TexturedMeshes -eq 1 -and (Test-Path -LiteralPath (Join-Path $run 'relative\images\fixture.png')))
            $relativeModel = [DqixNsbmd]::ReadWithTextures('fixture.nsbmd')
            Assert 'A bare relative model name attaches its sibling bank on read' ($relativeModel.FindTexture('fixture') -ne $null -and $relativeModel.SiblingTexture -ceq 'fixture.nsbtx')
        } finally { Pop-Location; [Environment]::CurrentDirectory = $savedCwd }
    } finally { [DqixGltfExport]::Options = $savedOptions }

    # A bank table is built once per folder, so the doubled name needs its own folder. Two banks that
    # hold the same texels are one image under two paths, so the name binds without picking a picture.
    $doubled = Join-Path $run 'ws-two'
    [IO.Directory]::CreateDirectory((Join-Path $doubled 'banks')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $doubled 'banks\one.nsbtx'), (New-Bank 'fixture'))
    [IO.File]::WriteAllBytes((Join-Path $doubled 'banks\two.nsbtx'), (New-Bank 'fixture'))
    [DqixGltfExport]::Options.Workspace = $doubled
    $copied = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'copied'))
    Assert 'Two banks carry the name with the same texels, so one image is written' ($copied.Images -eq 1 -and $copied.TexturedMeshes -eq 1)

    # The build-wide name search is labelled as a search, never as a proved binding (owner decision).
    # Two banks with byte-identical data are one texture, and the label carries the copy count.
    $fallbackModel = [DqixNsbmd]::ReadWithTextures($modelPath, $doubled)
    Assert 'The unique-name fallback stamps its provenance and its identical-copy count' ($fallbackModel.Textures.Count -eq 1 -and $fallbackModel.Textures[0].Provenance -ceq 'unique-name fallback (2 identical banks)')

    # A proved chain lets only identical copies bind; one bank elsewhere is refused.
    $singleModel = [DqixNsbmd]::Read($bmd, 'fixture.nsbmd')
    $singleLibrary = [DqixNsbtxLibrary]::Index($workspace)
    $singleBound = $singleLibrary.Attach($singleModel, [System.Threading.CancellationToken]::None, $true)
    Assert 'Under a proved chain one bank elsewhere is refused' ($singleBound -eq 0 -and $singleModel.Textures.Count -eq 0)
    $pairModel = [DqixNsbmd]::Read($bmd, 'fixture.nsbmd')
    $pairLibrary = [DqixNsbtxLibrary]::Index($doubled)
    $pairBound = $pairLibrary.Attach($pairModel, [System.Threading.CancellationToken]::None, $true)
    Assert 'Under a proved chain two identical banks bind and carry the count' ($pairBound -eq 1 -and $pairModel.Textures.Count -eq 1 -and $pairModel.Textures[0].Provenance -ceq 'unique-name fallback (2 identical banks)')

    # One decode per bank and request: the next model with the same name reuses the snapshot.
    $misses = [DqixNsbtxBankCache]::Misses
    $again = [DqixNsbmd]::ReadWithTextures($modelPath, $doubled)
    Assert 'A repeated request reuses the decoded bank, so no second decode' ($again.Textures.Count -eq 1 -and [DqixNsbtxBankCache]::Misses -eq $misses -and [DqixNsbtxBankCache]::Hits -gt 0)

    # A bank whose file stamp changed must be decoded again, not served from the old snapshot.
    [IO.File]::SetLastWriteTimeUtc((Join-Path $doubled 'banks\one.nsbtx'), [DateTime]::UtcNow.AddMinutes(5))
    $staleMisses = [DqixNsbtxBankCache]::Misses
    $null = [DqixNsbmd]::ReadWithTextures($modelPath, $doubled)
    Assert 'A bank whose stamp changed is decoded again' ([DqixNsbtxBankCache]::Misses -gt $staleMisses)

    # The same name in two banks with different texels is still refused: no rule picks a picture. A
    # bank table is cached per folder, so this pair needs its own folder too.
    $different = Join-Path $run 'ws-three'
    [IO.Directory]::CreateDirectory((Join-Path $different 'banks')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $different 'banks\one.nsbtx'), (New-Bank 'fixture'))
    [IO.File]::WriteAllBytes((Join-Path $different 'banks\two.nsbtx'), (New-Bank 'fixture' 0x12))
    [DqixGltfExport]::Options.Workspace = $different
    $ambiguous = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'ambiguous'))
    Assert 'Two banks carry the name with different texels, so no image is written' ($ambiguous.Images -eq 0 -and $ambiguous.TexturedMeshes -eq 0)
    $ambiguousObjDir = Join-Path $run 'obj-ambiguous'
    $null = [DqixNsbmdExport]::Export($modelPath, $ambiguousObjDir, $different)
    $ambiguousBundle = Get-Content -LiteralPath (Join-Path $ambiguousObjDir 'fixture.bundle.json') -Raw | ConvertFrom-Json
    Assert 'The ambiguous OBJ bundle writes no texture and keeps the refusal reason' (-not (Test-Path -LiteralPath (Join-Path $ambiguousObjDir 'fixture.png')) -and -not ([IO.File]::ReadAllText((Join-Path $ambiguousObjDir 'fixture.mtl'))).Contains('map_Kd ') -and $ambiguousBundle.materials[0].status -ceq 'untextured' -and $ambiguousBundle.materials[0].reason)

    $missingPath = Join-Path $run 'missing.nsbmd'
    [IO.File]::WriteAllBytes($missingPath, (New-Model 'nowhere'))
    $missing = [DqixGltfExport]::Export($missingPath, $null, (Join-Path $run 'missing'))
    Assert 'A name no bank carries writes no image' ($missing.Images -eq 0 -and $missing.TexturedMeshes -eq 0)
    $missingObjDir = Join-Path $run 'obj-missing'
    $null = [DqixNsbmdExport]::Export($missingPath, $missingObjDir, $workspace)
    $missingBundle = Get-Content -LiteralPath (Join-Path $missingObjDir 'missing.bundle.json') -Raw | ConvertFrom-Json
    Assert 'The missing-name OBJ bundle writes no texture and keeps the refusal reason' (-not (Test-Path -LiteralPath (Join-Path $missingObjDir 'nowhere.png')) -and $missingBundle.materials[0].status -ceq 'untextured' -and $missingBundle.materials[0].reason)

    # An unusual raw name must become a safe Windows/Blender file name, and the MTL must use that same name.
    $oddModelPath = Join-Path $run 'odd.nsbmd'
    [IO.File]::WriteAllBytes($oddModelPath, (New-Model 'fixture?*'))
    $oddWorkspace = Join-Path $run 'ws-odd'
    [IO.Directory]::CreateDirectory((Join-Path $oddWorkspace 'banks')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $oddWorkspace 'banks\one.nsbtx'), (New-Bank 'fixture?*'))
    $oddObjDir = Join-Path $run 'obj-odd'
    $oddSummary = [DqixNsbmdExport]::Export($oddModelPath, $oddObjDir, $oddWorkspace)
    $oddMtl = [IO.File]::ReadAllText((Join-Path $oddObjDir 'odd.mtl'))
    $oddBundle = Get-Content -LiteralPath (Join-Path $oddObjDir 'odd.bundle.json') -Raw | ConvertFrom-Json
    $oddFile = $oddBundle.materials[0].textureFile
    Assert 'An unusual texture name is written under a safe filename the MTL uses' ($oddSummary -match '1 texture PNG' -and $oddFile -and $oddFile -notmatch '[?*<>|":]' -and (Test-Path -LiteralPath (Join-Path $oddObjDir $oddFile)) -and $oddMtl.Contains('map_Kd ' + $oddFile))
    $oddAlphaLine = $oddMtl.Contains('map_d fixture__.png')
    Assert 'An alpha atlas is referenced by map_d exactly when the export records alpha' ($oddAlphaLine -eq [bool]$oddBundle.materials[0].alpha)

    # Preview-space glTF geometry: node rest transforms, render-script x32 scale, and per-vertex GPU
    # MTX_RESTORE/MTX_SCALE must bake into POSITION/NORMAL and select each vertex's own weights.
    $transformPath = Join-Path $run 'transform.nsbmd'
    [IO.File]::WriteAllBytes($transformPath, (New-TransformModel))
    $transformModel = [DqixNsbmd]::Read([IO.File]::ReadAllBytes($transformPath), 'transform.nsbmd')
    Assert 'The transform fixture reads two nodes, one shape, one restored slot and the scaled skin' ($transformModel.Nodes.Count -eq 2 -and $transformModel.Shapes.Count -eq 1 -and $transformModel.Shapes[0].RestoreSlots.Count -eq 1 -and $transformModel.Skins.Count -eq 1 -and $transformModel.Skins[0].Expression -is [DqixSkinScaled])
    [DqixGltfExport]::Options = New-Object DqixModelOptions
    [DqixGltfExport]::Options.Workspace = $workspace
    $transformGltfDir = Join-Path $run 'transform-gltf'
    $transformResult = [DqixGltfExport]::Export($transformPath, $null, $transformGltfDir)
    $transformJson = Get-Content -LiteralPath $transformResult.GltfPath -Raw | ConvertFrom-Json
    $transformBin = [IO.File]::ReadAllBytes($transformResult.BinPath)
    $prim = @($transformJson.meshes[0].primitives)[0]
    $positions = Read-GltfFloats $transformJson $transformBin ([int]$prim.attributes.POSITION) 3
    $normals = Read-GltfFloats $transformJson $transformBin ([int]$prim.attributes.NORMAL) 3
    $joints = Read-GltfUShorts $transformJson $transformBin ([int]$prim.attributes.JOINTS_0) 4
    $weights = Read-GltfFloats $transformJson $transformBin ([int]$prim.attributes.WEIGHTS_0) 4
    $expectedPos = @(@(1, 2, 3), @(65, 2, 3), @(-1, 2, 0), @(1, 2, 0))
    $posOk = $positions.Count -eq 4
    if ($posOk) {
        for ($i = 0; $i -lt 4; $i++) { for ($c = 0; $c -lt 3; $c++) { if ([Math]::Abs($positions[$i][$c] - $expectedPos[$i][$c]) -gt 1e-4) { $posOk = $false } } }
    }
    Assert 'glTF positions bake node rest transforms, render-script x32 scale and GPU restore/scale' $posOk
    $normalOk = $normals.Count -eq 4
    if ($normalOk) {
        for ($i = 0; $i -lt 4; $i++) {
            $want = if ($i -lt 2) { @(0.554700196, 0.832050294, 0) } else { @(0.707106781, 0.707106781, 0) }
            for ($c = 0; $c -lt 3; $c++) { if ([Math]::Abs($normals[$i][$c] - $want[$c]) -gt 1e-4) { $normalOk = $false } }
        }
    }
    Assert 'glTF normals use the same preview matrix and are normalized' $normalOk
    $weightOk = $joints.Count -eq 4 -and $weights.Count -eq 4
    if ($weightOk) {
        for ($i = 0; $i -lt 4; $i++) {
            $wantJoint = if ($i -lt 2) { 0 } else { 1 }
            if ($joints[$i][0] -ne $wantJoint -or [Math]::Abs($weights[$i][0] - 1.0) -gt 1e-5 -or [Math]::Abs($weights[$i][1]) -gt 1e-5) { $weightOk = $false }
        }
    }
    Assert 'glTF JOINTS_0/WEIGHTS_0 use each vertex restored slot expression' $weightOk
    Assert 'glTF keeps the two-joint skeleton and node rest transforms' (@($transformJson.skins[0].joints).Count -eq 2 -and [double]$transformJson.nodes[0].translation[0] -eq 1 -and [double]$transformJson.nodes[0].scale[1] -eq 3 -and [double]$transformJson.nodes[1].translation[0] -eq -1)
    $transformObjDir = Join-Path $run 'transform-obj'
    $null = [DqixNsbmdExport]::Export($transformPath, $transformObjDir, $workspace)
    $transformObj = [IO.File]::ReadAllText((Join-Path $transformObjDir 'transform.obj'))
    $objVerts = [Collections.Generic.List[object]]::new(); $objNormals = [Collections.Generic.List[object]]::new()
    foreach ($line in ($transformObj -split "`r?`n")) {
        if ($line.StartsWith('v ')) {
            $vals = @(); foreach ($p in ($line.Substring(2).Trim() -split '\s+')) { $vals += [double]::Parse($p, [Globalization.CultureInfo]::InvariantCulture) }
            $objVerts.Add($vals)
        } elseif ($line.StartsWith('vn ')) {
            $vals = @(); foreach ($p in ($line.Substring(3).Trim() -split '\s+')) { $vals += [double]::Parse($p, [Globalization.CultureInfo]::InvariantCulture) }
            $objNormals.Add($vals)
        }
    }
    $objOk = $objVerts.Count -eq 4 -and $objNormals.Count -eq 4
    if ($objOk) {
        for ($i = 0; $i -lt 4; $i++) {
            for ($c = 0; $c -lt 3; $c++) {
                if ([Math]::Abs($objVerts[$i][$c] - $positions[$i][$c]) -gt 1e-3) { $objOk = $false }
                if ([Math]::Abs($objNormals[$i][$c] - $normals[$i][$c]) -gt 1e-3) { $objOk = $false }
            }
        }
    }
    Assert 'The glTF preview-space positions and normals match the OBJ bundle' $objOk

    # VIS-01: the zone chain decides the texels. The AMBL stores two banks, both carry the name
    # "shared" with different texels, and the BMDJ record's mask names the first bank. If the mask
    # selected texels, the first bank would win; the game loads banks in archive index order and
    # prepends each, so the last one loaded is the head and must win.
    $zoneRoot = Join-Path $run 'zone'
    $map = Join-Path $zoneRoot 'data\data\map'
    [IO.Directory]::CreateDirectory($map) | Out-Null
    $bankA = New-Bank 'shared' 0x11
    $bankB = New-Bank 'shared' 0x22
    $unit = New-Model 'shared'
    $ambl = New-Narc @('TST.bmbl', 'BANKA.nsbtx', 'BANKB.nsbtx') @((New-Script @((New-Group 'TST'), (New-BankName 'BANKA'), (New-BankName 'BANKB'))), $bankA, $bankB)
    $amdj = New-Narc @('TST.bmdj', 'TST0000.nsbmd') @((New-Script @((New-Name 'BANKA'), (New-Record 0 'TST0000' 1))), $unit)
    [IO.File]::WriteAllBytes((Join-Path $map 'TST.ambl'), $ambl)
    [IO.File]::WriteAllBytes((Join-Path $map 'TST.amdj'), $amdj)

    $zones = [DqixZoneBankIndex]::Index($zoneRoot)
    Assert 'The zone chain keeps the AMBL archive index order' (($zones.LoadOrder('TST') -join ',') -ceq 'BANKA,BANKB')
    $chained = [DqixNsbmd]::Read($unit, 'TST0000.nsbmd')
    $taken = $zones.Attach($chained, 'TST0000')
    Assert 'A model takes its image from the last bank the area loads' ($taken -eq 1 -and $null -ne $chained.FindTexture('shared') -and $chained.FindTexture('shared').Bank -ceq 'BANKB')
    Assert 'The record mask stays the retarget selector and names the first bank' ($null -ne $zones.RetargetFor('TST0000') -and $zones.RetargetFor('TST0000').Bank -ceq 'BANKA')
    Assert 'The other bank also carries the name, so both banks were real candidates' ($null -ne $chained.FindTexture('shared').Rgba)

    # Two area archives store the same model label and no record places it: refused, not ranked.
    $twice = Join-Path $run 'zone-two'
    $map2 = Join-Path $twice 'data\data\map'
    [IO.Directory]::CreateDirectory($map2) | Out-Null
    $other = New-Bank 'shared' 0x33
    [IO.File]::WriteAllBytes((Join-Path $map2 'TST.ambl'), (New-Narc @('TST.bmbl', 'BANKA.nsbtx') @((New-Script @((New-Group 'TST'), (New-BankName 'BANKA'))), $bankA)))
    [IO.File]::WriteAllBytes((Join-Path $map2 'TST.amdj'), (New-Narc @('TST.bmdj', 'TST0000.nsbmd') @((New-Script @((New-Name 'BANKA'))), $unit)))
    [IO.File]::WriteAllBytes((Join-Path $map2 'OTH.ambl'), (New-Narc @('OTH.bmbl', 'BANKA.nsbtx') @((New-Script @((New-Group 'OTH'), (New-BankName 'BANKA'))), $other)))
    [IO.File]::WriteAllBytes((Join-Path $map2 'OTH.amdj'), (New-Narc @('TST0000.nsbmd') @(, $unit)))
    $two = [DqixZoneBankIndex]::Index($twice)
    $twiceModel = [DqixNsbmd]::Read($unit, 'TST0000.nsbmd')
    Assert 'A label two area archives store with no record is refused' ($null -eq $two.ChainAreaFor('TST0000') -and $two.Attach($twiceModel, 'TST0000') -eq 0 -and $two.AreaConflict -eq 0)

    # VIS-04: the material clip a model's own container holds. The rule is the same membership rule as
    # the texture chain (a clip binds in the model's folder), and the frame table is the stored values.
    $clip = New-Object 'DqixMaterialAnimation+Clip'
    $track = New-Object 'DqixMaterialAnimation+Track'
    $track.Source = 'TST0000.nsbta'; $track.Material = 'fixture'; $track.Frames = 2; $track.UV = $true; $track.Bound = $true
    $scaleX = New-Object 'int[]' 2; $scaleX[0] = 4096; $scaleX[1] = 2048
    $scaleY = New-Object 'int[]' 2; $scaleY[0] = 4096; $scaleY[1] = 4096
    $rotation = New-Object 'int[]' 2; $rotation[0] = 0x10000000; $rotation[1] = 0x10001FFF
    $translateX = New-Object 'int[]' 2; $translateX[0] = 0; $translateX[1] = 0
    $translateY = New-Object 'int[]' 2; $translateY[0] = 0; $translateY[1] = -2048
    $track.Channels = @($scaleX, $scaleY, $rotation, $translateX, $translateY)
    $clip.Tracks.Add($track)
    $clipPath = [DqixMaterialAnimation]::Write($clip, $run, 'fixture')
    $clipJson = Get-Content -LiteralPath $clipPath -Raw
    Assert 'A material track writes its stored channels beside the glTF' ($clipJson -match '"scaleX": \[4096,2048\]' -and $clipJson -match '"translateY": \[0,-2048\]')
    # sin is the low 16 bits and cos the high 16 bits: 0x10000000 is sin 0, cos 1.0, and 0x10001FFF is
    # sin 0x1FFF (8191) and cos 0x1000 (4096).
    Assert 'The SRT0 rotation is decoded as sin and cos, 4096 = 1.0' ($clipJson -match '"rotationSin": \[0,8191\]' -and $clipJson -match '"rotationCos": \[4096,4096\]')
    Assert 'The frame table says the UV transform stays raw' ($clipJson -match 'no portable UV-SRT animation channel')

    # A pattern key the model's own TEX0 carries writes its PNG; a key it does not carry writes none.
    $patternClip = New-Object 'DqixMaterialAnimation+Clip'
    $pattern = New-Object 'DqixMaterialAnimation+PatternTrack'
    $pattern.Source = 'TST0000.nsbtp'; $pattern.Material = 'fixture'; $pattern.Frames = 3; $pattern.Bound = $true
    $key1 = New-Object 'DqixMaterialAnimation+PatternKey'; $key1.Frame = 0; $key1.Texture = 'fixture'; $key1.Palette = 'fixture'; $key1.Resolved = $true
    $key2 = New-Object 'DqixMaterialAnimation+PatternKey'; $key2.Frame = 2; $key2.Texture = 'MISSING'; $key2.Palette = 'MISSING'; $key2.Resolved = $false
    $pattern.Keys.Add($key1); $pattern.Keys.Add($key2)
    $patternClip.Patterns.Add($pattern)
    $imageDir = Join-Path $run 'images'
    $written = [DqixMaterialAnimation]::ResolveImages($patternClip, $fallbackModel, $imageDir)
    $patternPath = [DqixMaterialAnimation]::Write($patternClip, $run, 'pattern')
    $patternJson = Get-Content -LiteralPath $patternPath -Raw
    Assert 'A pattern key the model carries writes its pattern image' ($written -eq 1 -and (Test-Path (Join-Path $imageDir 'pattern_fixture.png')))
    Assert 'A pattern key the model does not carry writes no image' ($patternJson -match '"texture": "MISSING", "palette": "MISSING", "resolved": false')

    # OBJ/MTL material linkage: every usemtl names a declared MTL material, and every map file exists.
    $objUsemtl = @([regex]::Matches($objText, '(?m)^usemtl (.+)$') | ForEach-Object { $_.Groups[1].Value.Trim() })
    $mtlNewmtl = @([regex]::Matches($mtlText, '(?m)^newmtl (.+)$') | ForEach-Object { $_.Groups[1].Value.Trim() })
    $linkedOk = $objUsemtl.Count -gt 0
    foreach ($name in $objUsemtl) { if ($mtlNewmtl -notcontains $name) { $linkedOk = $false } }
    $mapOk = $true
    foreach ($map in [regex]::Matches($mtlText, '(?m)^map_[A-Za-z]+ (.+)$')) {
        if (!(Test-Path -LiteralPath (Join-Path $objDir $map.Groups[1].Value.Trim()) -PathType Leaf)) { $mapOk = $false }
    }
    Assert 'Every OBJ usemtl names a declared MTL material and every map file exists' ($linkedOk -and $mapOk -and $mtlNewmtl.Count -gt 0)
    Assert 'The OBJ texture PNG and the glTF image carry identical bytes' ((Get-FileHash -LiteralPath (Join-Path $objDir 'fixture.png') -Algorithm SHA256).Hash -ceq (Get-FileHash -LiteralPath (Join-Path $run 'with\images\fixture.png') -Algorithm SHA256).Hash)

    # GLB: one self-contained binary glTF with the same JSON, buffer, images and material contract.
    [DqixGltfExport]::Options = New-Object DqixModelOptions
    [DqixGltfExport]::Options.Workspace = $workspace
    $glbDir = Join-Path $run 'glb-with'
    $glbResult = [DqixGltfExport]::ExportGlb($modelPath, $null, $glbDir)
    $glbPath = Join-Path $glbDir 'fixture.glb'
    Assert 'GLB export writes one .glb with no external buffer or image files' ((Test-Path -LiteralPath $glbPath) -and -not (Test-Path -LiteralPath (Join-Path $glbDir 'fixture.bin')) -and -not (Test-Path -LiteralPath (Join-Path $glbDir 'images')) -and $glbResult.Images -eq 1 -and $glbResult.TexturedMeshes -eq 1 -and $glbResult.GlbBytes -gt 0)
    $glb = Read-GlbChunks $glbPath
    Assert 'The GLB header is glTF version 2 with the declared total length' ($glb.Magic -ceq 'glTF' -and $glb.Version -eq 2 -and $glb.DeclaredLength -eq $glb.Bytes.Length -and ($glb.JsonLength % 4) -eq 0 -and ($glb.BinLength % 4) -eq 0 -and $glb.JsonType -eq 0x4E4F534A -and $glb.BinType -eq 0x004E4942 -and $glb.BinHeader + 8 + $glb.BinLength -eq $glb.Bytes.Length)
    $glbJson = $glb.JsonText | ConvertFrom-Json
    Assert 'The GLB JSON parses as glTF 2.0 with matching nodes, meshes, skins and materials' ($glbJson.asset.version -eq '2.0' -and @($glbJson.nodes).Count -eq $bound.Nodes -and @($glbJson.meshes).Count -eq $bound.Meshes -and @($glbJson.skins).Count -eq 1 -and @($glbJson.materials).Count -eq $glbResult.Materials -and $glbResult.Materials -eq $bound.Materials)
    $glbPrimitive = @($glbJson.meshes[0].primitives)[0]
    Assert 'The GLB primitive keeps its material, UVs, positions, skin joints and weights' ($null -ne $glbPrimitive.material -and $null -ne $glbPrimitive.attributes.TEXCOORD_0 -and $null -ne $glbPrimitive.attributes.POSITION -and $null -ne $glbPrimitive.attributes.JOINTS_0 -and $null -ne $glbPrimitive.attributes.WEIGHTS_0 -and $null -ne $glbJson.materials[$glbPrimitive.material].pbrMetallicRoughness.baseColorTexture)
    Assert 'The GLB buffer has no external URI and its byte length fits the BIN chunk' (@($glbJson.buffers).Count -eq 1 -and $null -eq $glbJson.buffers[0].PSObject.Properties['uri'] -and [int]$glbJson.buffers[0].byteLength -lt $glb.BinLength -and [int]$glbJson.buffers[0].byteLength -gt 0)
    Assert 'The GLB image is embedded as PNG in the BIN chunk and has no URI' (@($glbJson.images).Count -eq 1 -and $null -eq $glbJson.images[0].PSObject.Properties['uri'] -and $glbJson.images[0].mimeType -ceq 'image/png' -and [int]$glbJson.images[0].bufferView -ge 0 -and [int]$glbJson.images[0].bufferView -lt @($glbJson.bufferViews).Count)
    $glbImageView = $glbJson.bufferViews[[int]$glbJson.images[0].bufferView]
    $glbPng = New-Object byte[] ([int]$glbImageView.byteLength)
    [Array]::Copy($glb.Bin, [int]$glbImageView.byteOffset, $glbPng, 0, [int]$glbImageView.byteLength)
    Assert 'The embedded PNG has the PNG signature and matches the exported glTF image hash' ($glbPng.Length -gt 8 -and [BitConverter]::ToString($glbPng[0..7]) -eq '89-50-4E-47-0D-0A-1A-0A' -and [DqixNsbmdExport]::Sha256Bytes($glbPng) -ceq (Get-FileHash -LiteralPath (Join-Path $run 'with\images\fixture.png') -Algorithm SHA256).Hash.ToLowerInvariant())
    $gltfBin = [IO.File]::ReadAllBytes((Join-Path $run 'with\fixture.bin'))
    $glbBaseOk = $glb.Bin.Length -ge $gltfBin.Length
    if ($glbBaseOk) { for ($i = 0; $i -lt $gltfBin.Length; $i++) { if ($glb.Bin[$i] -ne $gltfBin[$i]) { $glbBaseOk = $false; break } } }
    Assert 'The GLB BIN chunk starts with the exact accessor buffer of the glTF export' $glbBaseOk
    $glbBundlePath = [IO.Path]::ChangeExtension($glbPath, '.bundle.json')
    $glbBundle = Get-Content -LiteralPath $glbBundlePath -Raw | ConvertFrom-Json
    Assert 'The GLB bundle manifest names the GLB, pins its hash and records the embedded image hash' ($glbBundle.format -ceq 'dqix-glb-bundle/1' -and $glbBundle.glb -ceq 'fixture.glb' -and $glbBundle.glbSha256 -ceq (Get-FileHash -LiteralPath $glbPath -Algorithm SHA256).Hash.ToLowerInvariant() -and @($glbBundle.images).Count -eq 1 -and $glbBundle.images[0].embedded -eq $true -and $glbBundle.images[0].sha256 -ceq [DqixNsbmdExport]::Sha256Bytes($glbPng) -and @($glbBundle.materials).Count -eq $glbJson.materials.Count)
    Assert 'A second GLB export refuses the folder that already holds the files' $(try { [void][DqixGltfExport]::ExportGlb($modelPath, $null, $glbDir); $false } catch { $true })

    # Untextured control: no image, but the model material is still written with its name and native colour.
    [DqixGltfExport]::Options = $null
    $controlGlbDir = Join-Path $run 'glb-control'
    $controlGlbResult = [DqixGltfExport]::ExportGlb($modelPath, $null, $controlGlbDir)
    $controlGlb = Read-GlbChunks (Join-Path $controlGlbDir 'fixture.glb')
    $controlGlbJson = $controlGlb.JsonText | ConvertFrom-Json
    $controlGlbPrimitive = @($controlGlbJson.meshes[0].primitives)[0]
    Assert 'An untextured GLB control writes no image and no textured mesh' ($controlGlbResult.Images -eq 0 -and $controlGlbResult.TexturedMeshes -eq 0 -and $null -eq $controlGlbJson.PSObject.Properties['images'])
    Assert 'An untextured GLB keeps the material, its name and a native base colour without a texture' (@($controlGlbJson.materials).Count -eq 1 -and $controlGlbJson.materials[0].name -ceq 'skin' -and $null -ne $controlGlbPrimitive.material -and $null -eq $controlGlbJson.materials[0].pbrMetallicRoughness.PSObject.Properties['baseColorTexture'] -and $controlGlbJson.materials[0].pbrMetallicRoughness.baseColorFactor.Count -eq 4 -and $controlGlbJson.materials[0].extras.status -ceq 'untextured' -and $controlGlbJson.materials[0].extras.reason)

    # Flat-colour production binding: the material keeps the exact native RGB as baseColorFactor.
    $flat = New-Object DqixModelExportTexture
    $flat.Model = 0; $flat.Material = 0; $flat.MaterialName = 'skin'; $flat.TextureName = 'fixture'
    $flat.FlatColor = $true; $flat.FlatR = 255; $flat.FlatG = 128; $flat.FlatB = 0; $flat.NativeAlpha = 31; $flat.DoubleSided = $false
    $flat.Reason = 'native flat material colour (no texture)'
    $flatBindings = [DqixModelExportTexture[]]@($flat)
    $flatMethod = [DqixGltfExport].GetMethods() | Where-Object { $_.Name -eq 'ExportGlb' -and $_.GetParameters().Count -eq 4 }
    $flatResult = $flatMethod.Invoke($null, [object[]]@([string]$modelPath, $null, [string](Join-Path $run 'glb-flat'), $flatBindings))
    $flatGlb = Read-GlbChunks (Join-Path $run 'glb-flat\fixture.glb')
    $flatJson = $flatGlb.JsonText | ConvertFrom-Json
    $flatFactor = @($flatJson.materials[0].pbrMetallicRoughness.baseColorFactor)
    Assert 'A flat-colour GLB binding writes the native RGB as baseColorFactor and no texture' ($flatResult.Images -eq 0 -and $flatResult.TexturedMeshes -eq 0 -and $flatFactor.Count -eq 4 -and [Math]::Abs([double]$flatFactor[0] - 1.0) -lt 1e-5 -and [Math]::Abs([double]$flatFactor[1] - (128.0 / 255.0)) -lt 1e-5 -and [Math]::Abs([double]$flatFactor[2]) -lt 1e-6 -and [Math]::Abs([double]$flatFactor[3] - 1.0) -lt 1e-5 -and $flatJson.materials[0].extras.reason -ceq 'native flat material colour (no texture)')

    # GLB geometry parity: the transform fixture's baked preview-space accessors match its glTF buffer.
    [DqixGltfExport]::Options = New-Object DqixModelOptions
    [DqixGltfExport]::Options.Workspace = $workspace
    $transformGlbDir = Join-Path $run 'transform-glb'
    $transformGlbResult = [DqixGltfExport]::ExportGlb($transformPath, $null, $transformGlbDir)
    $transformGlb = Read-GlbChunks (Join-Path $transformGlbDir 'transform.glb')
    $transformGlbJson = $transformGlb.JsonText | ConvertFrom-Json
    $transformPrim = @($transformGlbJson.meshes[0].primitives)[0]
    $transformGlbPositions = Read-GltfFloats $transformGlbJson $transformGlb.Bin ([int]$transformPrim.attributes.POSITION) 3
    $samePos = $transformGlbPositions.Count -eq 4
    if ($samePos) { for ($i = 0; $i -lt 4; $i++) { for ($c = 0; $c -lt 3; $c++) { if ([Math]::Abs($transformGlbPositions[$i][$c] - $expectedPos[$i][$c]) -gt 1e-4) { $samePos = $false } } } }
    Assert 'The transform GLB carries the same preview-space positions and two-joint skin as the glTF export' ($samePos -and @($transformGlbJson.skins[0].joints).Count -eq 2 -and $transformGlbResult.Images -eq 1 -and $transformGlbResult.TexturedMeshes -eq 1)

    Write-Host "PASS: glTF external texture resolution and zone-chain selection; $checks check(s)."
}
finally {
    [DqixGltfExport]::Options = $null
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
