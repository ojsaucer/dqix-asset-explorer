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

    [DqixGltfExport]::Options = New-Object DqixModelOptions
    [DqixGltfExport]::Options.Workspace = $workspace
    $bound = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'with'))
    Assert 'One bank carries the name, so one image is written' ($bound.Images -eq 1 -and $bound.TexturedMeshes -eq 1)
    Assert 'The image is written beside the glTF' (Test-Path -LiteralPath (Join-Path $run 'with\images\fixture.png'))
    $json = [IO.File]::ReadAllText((Join-Path $run 'with\fixture.gltf'))
    Assert 'The glTF material points at that image' ($json.Contains('images/fixture.png') -and $json.Contains('baseColorTexture'))

    # A bank table is built once per folder, so the doubled name needs its own folder. Two banks that
    # hold the same texels are one image under two paths, so the name binds without picking a picture.
    $doubled = Join-Path $run 'ws-two'
    [IO.Directory]::CreateDirectory((Join-Path $doubled 'banks')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $doubled 'banks\one.nsbtx'), (New-Bank 'fixture'))
    [IO.File]::WriteAllBytes((Join-Path $doubled 'banks\two.nsbtx'), (New-Bank 'fixture'))
    [DqixGltfExport]::Options.Workspace = $doubled
    $copied = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'copied'))
    Assert 'Two banks carry the name with the same texels, so one image is written' ($copied.Images -eq 1 -and $copied.TexturedMeshes -eq 1)

    # The same name in two banks with different texels is still refused: no rule picks a picture. A
    # bank table is cached per folder, so this pair needs its own folder too.
    $different = Join-Path $run 'ws-three'
    [IO.Directory]::CreateDirectory((Join-Path $different 'banks')) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $different 'banks\one.nsbtx'), (New-Bank 'fixture'))
    [IO.File]::WriteAllBytes((Join-Path $different 'banks\two.nsbtx'), (New-Bank 'fixture' 0x12))
    [DqixGltfExport]::Options.Workspace = $different
    $ambiguous = [DqixGltfExport]::Export($modelPath, $null, (Join-Path $run 'ambiguous'))
    Assert 'Two banks carry the name with different texels, so no image is written' ($ambiguous.Images -eq 0 -and $ambiguous.TexturedMeshes -eq 0)

    $missingPath = Join-Path $run 'missing.nsbmd'
    [IO.File]::WriteAllBytes($missingPath, (New-Model 'nowhere'))
    $missing = [DqixGltfExport]::Export($missingPath, $null, (Join-Path $run 'missing'))
    Assert 'A name no bank carries writes no image' ($missing.Images -eq 0 -and $missing.TexturedMeshes -eq 0)

    Write-Host "PASS: glTF external texture resolution; $checks check(s)."
}
finally {
    [DqixGltfExport]::Options = $null
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
