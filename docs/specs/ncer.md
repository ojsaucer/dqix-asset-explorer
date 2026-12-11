# NCER (RECN) cell bank

Format spec for sprite cell banks: how many cells a bank holds and which OAM objects each cell uses.
Status: implemented (palette binding path) and verified on two retail members (2026-12-11).

## 1. Header

Little-endian. Version is `0x0100`, not 1.

| Offset | Size | Meaning |
| --- | --- | --- |
| 0x00 | 4 | Bytes `RECN`, which is `NCER` in reverse order. |
| 0x04 | 2 | `0xFEFF`. |
| 0x06 | 2 | Version, `0x0100`. |
| 0x08 | 4 | File size. Equals the real length. |
| 0x0C | 2 | Header size, `0x10`. |
| 0x0E | 2 | Section count. |

Sections follow the 16-byte header, each with a 4-byte stamp and a u32 size. Measured files carry
`CEBK` (cell data), `LBAL` (labels) and `TXEU` (names).

## 2. CEBK

| Offset | Size | Meaning |
| --- | --- | --- |
| +0x00 | 4 | Bytes `KBEC`, the `CEBK` stamp in reverse order. |
| +0x04 | 4 | Section size. |
| +0x08 | 2 | Cell count. |
| +0x0A | 2 | Type. `0` is the normal type. |
| +0x0C | 4 | Cell table offset, from `CEBK + 8` (not from the CEBK stamp). |
| +0x10 | 4 | Mapping. `0` to `3`. |

A cell record is 8 bytes: object count (u16), 2 bytes unused, OAM offset (u32, from the start of the OAM
area). The OAM area starts after the cell table, at `table + count * 8`.

An OAM object is 6 bytes: attr0, attr1, attr2, each u16. The palette bank is `attr2 >> 12` (bits 12 to
15). Bits 14 and 15 of attr0 hold a two-bit shape or affine selector; the app accepts selectors 0, 1
and 2 and refuses 3.

## 3. Measured cases

| File | Size | SHA-256 | Cells | Type | Mapping | First cell |
| --- | --- | --- | --- | --- | --- | --- |
| `data\ani\tmap_field_obj.NCER` | 191 | `0b181a1805e4ed877edcc10aaee09eebaab54326679d44dd71a603cbcb453838` | 7 | 0 | 0 | 1 object, attr2 `0x4000`, palette 4 |
| `data\ani\tmap_ufix_obj.NCER` | 183 | `25ad6a5d14b01f6681093b671d2b17bc5ed1a8c92828cccc9ecb7d86c972dcde` | 2 | 0 | 0 | 12 objects, first OAM attr0 `0x4000`, attr1 `0x8000`, attr2 `0x4000`, palette 4 |

Header of the first, 0x00-0x1F:
`52 45 43 4e ff fe 00 01 bf 00 00 00 10 00 03 00 4b 42 45 43 90 00 00 00 07 00 00 00 18 00 00 00`.

## 4. Reproduce

```powershell
$b = [IO.File]::ReadAllBytes('<workspace>\...\ani\tmap_field_obj.NCER')
[Text.Encoding]::ASCII.GetString($b, 0, 4)   # RECN
[BitConverter]::ToUInt16($b, 0x18)           # 7 cells
[BitConverter]::ToUInt16($b, 0x1A)           # type 0
```

## 5. Unproved

- Only type `0` and mapping `0` are exercised. Other values are refused, not decoded.
- Attr0 and attr1 fields beyond the enable and affine bits are not described here.
- `LBAL` and `TXEU` are present in both files and are not parsed.
- Sprite composition (placing this cell on screen with an NSCR layer) is not done by the app.

## For the port

A cell is a list of OAM objects. A native implementation must keep the palette bank from attr2 and the
object order from the cell record; it must not sort or merge objects. The app reads cells only to bind a
palette to a consumer, and composes no sprite.
