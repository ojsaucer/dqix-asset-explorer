# NSBMD (BMD0) model

Format spec for the model container, the MDL0 dictionary and the material-to-texture binding. Status:
implemented and verified on the retail models of the supported ROM (2026-12-11). The texels are
described in `nsbtx.md`; this file stops where the texture block starts.

Little-endian. Offsets are bytes from the start of the file. The layout follows GBATEK's 3D-file pages,
scurest/apicula's readers and the DSHack wiki; the notes with references are in
`docs/workbench/nitro-model-format-notes.md`.

## 1. Container header

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | `BMD0`. |
| 0x04 | 2 | Byte-order marker `0xFEFF`. |
| 0x06 | 2 | Version. `2` in the measured file. |
| 0x08 | 4 | File size. Equals the real length; a mismatch is refused. |
| 0x0C | 2 | Header size. `0x10`. |
| 0x0E | 2 | Section count. |
| 0x10 | 4 × n | Section offsets. Each is bounds-checked and its four bytes are compared with `MDL0`, `TEX0`, `SHP0`, `SRT0`, `PAT0`, `JNT0`. |

At least one `MDL0` section is required. A `TEX0` section, when present, is the model's own texels
(`nsbtx.md` §2 applies unchanged, offsets from the `TEX0` word).

## 2. MDL0 section, in the order the reader uses

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 4 | `MDL0`. |
| +0x04 | 4 | Section size. |
| +0x08 | 4 | Model dictionary offset. |
| +0x0C | 4 | Node/object dictionary offset. |
| +0x14 | 4 | Material dictionary offset. |
| +0x18 | 4 | Shape dictionary offset. |

### Nitro dictionary

Every dictionary has the same shape. Offsets inside it are relative to the dictionary's own base.

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 1 | Revision. |
| +0x01 | 1 | Entry count, 1 to 256. |
| +0x0C | 4 × count | Patricia tree nodes. |
| +0x0C + 4 × count | 2 | Entry size, 2 to 64 bytes. |
| +0x0C + 4 × count + 4 | entrySize × count | Entries. |
| after the entries | 16 × count | Names, 16 bytes each, NUL-padded. |

An offset-style dictionary stores a u32 pointer per entry; a texture or palette dictionary stores its
fixed-size record inline instead.

## 3. Materials and the texture binding

A material entry names three things: the material, the texture and the palette:

- material name (16 bytes in the material dictionary),
- `textureName` and `paletteName` (16 bytes each, from the material's own name lists).

The texture name selects a TEX0 entry, and the palette name selects a palette entry. It is a name
binding, not an index: one texel block with several palettes is how the game ships colour variants. So
the same geometry can be drawn with a different palette without touching the texels.

When the model carries no texels of its own, the tool binds a sibling `NSBTX` by stem and only when the
name is unambiguous; a name that two banks carry stays unbound and is reported.

## 4. Measured case

Member `p_b178.nsbmd` of `data\pack_lv5\chara_pc.gp2` (archive SHA-256
`7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`), decoded with
`DqixGpcVerifier.Read`:

| Measure | Value |
| --- | --- |
| decoded size | 8,008 bytes |
| SHA-256 of the decoded file | `9ca8d96ab4675a4f6ae2156339ebc3830508d0112bd0d8a4b7d69924facb869c` |
| header bytes 0x00-0x1F | `42 4d 44 30 ff fe 02 00 48 1f 00 00 10 00 02 00 18 00 00 00 b0 15 00 00 4d 44 4c 30 98 15 00 00` |
| magic / order / version | `BMD0` / `0xFEFF` / 2 |
| declared size | 8,008 = real length |
| header size / section count | 16 / 2 |
| section offsets | 24 (`MDL0`) and 5,552 |
| `MDL0` size | 5,528 |
| model name | `p_b178` |
| nodes / shapes | 14 / 3 |
| materials / textures / palettes | 3 / 3 / 3 |
| triangles | 125 |

Material bindings as the reader reports them:

| Material | Texture | Palette |
| --- | --- | --- |
| `a_b178_00` | `a_b178_00` | `a_b178_00_pl` |
| `a_b178_01` | `a_b178_01` | `a_b178_01_pl` |
| `p_a178_00` | `p_a000_00` | `p_a000_00_pl` |

The third row is the cross-name case: the material's name and the texture it draws are different, so a
rule that pairs by name would bind the wrong texels.

## 5. Reproduce

```powershell
. .\scripts\CompileAll2.ps1
$a = [DqixGpcVerifier]::Read([IO.File]::ReadAllBytes('<workspace>\...\pack_lv5\chara_pc.gp2'))
$b = ($a.Members | Where-Object { $_.Name -eq 'p_b178.nsbmd' }).Data
$m = [DqixNsbmd]::Read($b, 'p_b178.nsbmd')
$m.ModelName; $m.Nodes.Count; $m.Shapes.Count; $m.Materials.Count; $m.Textures.Count
```

Expected: `p_b178`, `14`, `3`, `3`, `3`.

## 6. Limits

- The reader decodes vertices, normals, texcoords and triangles into plain data. It does not emulate the
  GPU: polygon modes, fog, toon tables and hardware culling are recorded as material fields, never
  applied.
- Animation (`NSBCA`) and visibility clips are separate formats and are not in this spec.
- The exporter writes OBJ, MTL and PNG. It makes no claim about a renderer that draws the result.

## For the port

A native implementation must build node transforms from the model's own matrices, bind textures and
palettes by name, and keep the material's GPU fields as data. The app decodes geometry and names,
records the GPU fields, draws nothing itself and exports OBJ, MTL and PNG.
