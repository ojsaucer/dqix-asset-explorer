# The `.col2` record layout

Target of this pass: settle sections 2–4 the cheapest way, from the loader code, and test whatever the
code settles over all 1,178 files. The decomp source is public, so the code was read directly.

**Result:** the loader code settles **all four** geometry sections, and it also settles the 4-byte tail
that the last pass left open. Every structure below was then tested on all 1,178 files and passes.

Source: `ZevyaDev/dqix-decomp`, branch `decomp-matching` — the pin the repository's own research notes
record (`DQIX-VIEWER-README.md`, "Updated decomp evidence"). Files and lines are cited per finding.

## 1. The chain, and which file each fact comes from

| # | Function | File and line | What it does |
| ---: | --- | --- | --- |
| 1 | `GetCollisionTriangles_02017d90` | `src/Combat/Main/func_02017d90.cpp:26` | takes a collision pointer from the zone resource (`pResource_24_->pCollision_4_`, lines 78 and 91) and asks the collider for the triangles in a search box |
| 2 | `func_0204c030` | `src/Combat/Main/func_0204c030.cpp:85` | **the reader.** Reads the header, walks the cell grid and returns packed triangles |
| 3 | `UnpackCollisionTriangle_02031188` | `src/Combat/Main/func_02031188.cpp:23-28` | expands one packed triangle into 3 vertices and a normal |
| 4 | `GetGroundHeight_02018fbc` | `src/Combat/Main/func_02018fbc.cpp:41-50` | calls 1 and 3, scales the result and returns the ground height |

`src/Combat/Main/func_0204c030.cpp` is the file that answers sections 2–4. The rest of this page is
that file, read line by line, then tested against the bytes.

## 2. The header, 60 bytes — confirmed field by field

`func_0204c030.cpp:16-27` declares the header the collider reads:

```c
struct Struct_0204c030_4 {
    int unknown_0_;              // +0x00  resource type
    int unknown_4_;              // +0x04  grid shift
    short unknown_8_;            // +0x08  grid origin x
    short unknown_a_;            // +0x0A  grid origin y
    short unknown_c_;            // +0x0C  grid origin z
    char unknown_e_[0x18 - 0x0e];// +0x0E  … +0x18
    short unknown_18_;           // +0x18  cell size
    unsigned int unknown_1c_;    // +0x1C  columns
    unsigned int unknown_20_;    // +0x20  rows
};
```

Every one of those offsets matches the file:

| File offset | Meaning | Test result |
| --- | --- | --- |
| `0x00` | type, always `3` (`func_0204c030.cpp:165` tests it) | 1,178/1,178 |
| `0x04` | **grid shift**, 0…5 (`func_0204c030.cpp:173`: `1 << shift`) | 1,178/1,178; histogram 0:667, 1:173, 2:171, 3:95, 4:57, 5:15 |
| `0x08` `0x0A` `0x0C` | grid origin and the mesh's min corner, `i16 x, y, z` | every vertex lies inside the box `0x08…0x13` in 1,178/1,178 (0 of 327,366 vertices outside) |
| `0x0E` `0x10` `0x12` | max corner, `i16 x, y, z` | the box equals the exact vertex box in 1,038; in the other 140 it is a box rounded outwards, never smaller |
| `0x14` | **triangle count** | `section1 == 28 × this` in 1,178/1,178 |
| `0x18` | cell size, `i16` | read by the collider at `0x1C`/`0x20` neighbours; value not decoded further |
| `0x1A` | 2 bytes the collider never reads | not decoded |
| `0x1C` | **columns of the cell grid** | used in the cell index at `func_0204c030.cpp:109` and `:127` |
| `0x20` | **rows of the cell grid** | `func_0204c030.cpp:103`, and the row bound at `:116` |
| `0x24` | `60` — the first section starts here | 1,178/1,178 |

The grid is staggered: `func_0204c030.cpp:109` computes a cell as
`row * columns + column + row / 2`, and an odd row has one extra column (`:125` allows
`column < columns + 1`). That is why the cell count is bigger than `columns * rows`.

## 3. Section 1: the triangle record, and the 4 bytes that were open

`func_0204c030.cpp:28-51` declares the entry, and `func_02031188.cpp:17` shows the packed size:

```c
struct PackedTriangle_02031188 { short components_0_[12]; };   // 24 bytes

struct Struct_0204c030_5 {
    union { Vector3s unknown_0_[4]; short unknown1_0_[12]; };
    unsigned char unknown_18_0_ : 4;   // +0x18 low nibble
    unsigned char unknown_18_4_ : 4;   // +0x18 high nibble
    unsigned char unknown_19_0_ : 4;   // +0x19 low
    unsigned char unknown_19_4_ : 4;   // +0x19 high
    unsigned char unknown_1a_0_ : 4;   // +0x1A low
    unsigned char unknown_1a_4_ : 4;   // +0x1A high
    unsigned char unknown_1b_0_ : 1;   // +0x1B bit 0
    unsigned char unknown_1b_1_ : 7;   // +0x1B bits 1..7
};
```

`UnpackCollisionTriangle_02031188` (`func_02031188.cpp:23-28`) gives the field order outright:

| Shorts | Field |
| --- | --- |
| `0, 1, 2` | first vertex `x, y, z` |
| `3, 4, 5` | second vertex |
| `6, 7, 8` | third vertex |
| `9, 10, 11` | normal |

So the record's geometry is **24 bytes**, and the file's 28-byte stride leaves 4 bytes after it. Those
4 bytes are the nibbles and bits at `+0x18…+0x1B` above, and `func_0204c030.cpp:42-49` says what they
are: six 4-bit **indices into the 12 shorts**, used to build the triangle's own bounding box.

- min corner = `short[b18_low], short[b18_high], short[b19_low]`
- max corner = `short[b19_high], short[b1A_low], short[b1A_high]`

Worked example, `C01A0000.col2` record 0 (`2877, 452, 2894 | 6092, 452, -7673 | -3028, 452, -2483 |
0, 4096, 0`, tail bytes `16 35 21 00`): the nibbles are 6, 1, 5, 3, 1, 2, so min = `(s6, s1, s5)` =
`(-3028, 452, -7673)` and max = `(s3, s1, s2)` = `(6092, 452, 2894)`. Both are the true corners of that
triangle. The box is checked at `func_0204c030.cpp:158` before a triangle is returned.

`+0x1B` bit 0 is a **visited flag** the collider sets and clears (`func_0204c030.cpp:154-156` and the
clean-up after the loop). Bits 1–7 are copied out per hit at `func_0204c030.cpp:165` — the only place
in this code that uses the resource type `3`. That byte is the only field whose *meaning* is still open:
the code shows it reaches the caller, not what the caller does with it.

## 4. Sections 2, 3 and 4: the cell lookup — settled

`func_0204c030.cpp:58-67` is the structure the loader hands to the collider:

```c
struct Struct_0204c030 {
    Struct_0204c030_4* unknown_0_;   // the header
    Struct_0204c030_5* unknown_4_;   // the triangle array
    unsigned char*    unknown_8_;    // one byte per cell
    unsigned short*   unknown_c_;    // one u16 per cell
    unsigned short*   unknown_10_;   // the index list
    int unknown_14_;
    Struct_0204c030_3 unknown_18_;   // bounds
    Vector3i unknown_30_;            // origin
    Vector3i unknown_3c_;
    unsigned int unknown_48_;
};
```

The lookup in the loop is three lines:

| Line | Code | Meaning |
| --- | --- | --- |
| `func_0204c030.cpp:148` | `int var17 = arg0->unknown_8_[var16];` | **how many** entries cell `var16` has |
| `func_0204c030.cpp:149` | `int var18 = arg0->unknown_c_[var16];` | **where its entries start** |
| `func_0204c030.cpp:151` | `&arg0->unknown_4_[arg0->unknown_10_[var18 + var19]]` | entry `n` of the cell is the triangle at `indexList[start + n]` |

The file stores exactly those four arrays, in that order, at the offsets the header gives:

| File section | Starts at | Element | Reader pointer |
| --- | --- | --- | --- |
| 1 triangles | `0x24` = 60 | 28 bytes | `unknown_4_` |
| 2 cell counts | `w(0x28)` | `u8` per cell, padded to 4 bytes | `unknown_8_` |
| 3 cell starts | `w(0x2C)` | `u16` per cell | `unknown_c_` |
| 4 index list | `w(0x30)` | `u16` per entry | `unknown_10_` |
| 5 last block | `w(0x38)` | 8 bytes, `w(0x34)` of them | not used by this reader |

### The tests, over all 1,178 files

| Test | Result |
| --- | ---: |
| cell count from the file: `cells = (w(0x30) − w(0x2C)) / 2` | 1,178/1,178 even |
| `section2 length == align4(cells)` | **1,178/1,178** |
| every index in section 4 is `< triangle count` | **1,178/1,178** |
| non-empty cells form a **contiguous partition** of the index list | **1,178/1,178** |
| cell starts do not decrease when empty cells are skipped | **1,178/1,178** |
| `indexListEntries − sum(cell counts)` is 0 or 1 | **1,178/1,178** (936 exact, 242 with one entry left over) |
| last block `== 8 × w(0x34)` | **1,178/1,178** |

The 242 files with one spare entry at the end of the list are where the last cell's count stops one
short of the array end; the extra entry is never reached by the loop. That is a measurement, not a
guess: the excess is exactly 1, never 2 or more.

**The cell count formula is not proven.** `columns * rows + rows / 2 + 1` matches 771 of 1,178, and no
better candidate matched more. A reader must take `cells` from section 3's length, not compute it.

## 5. Units — corrected

The last pass said the vertices are 8.8 fixed point at 1/256. **That was wrong**; it was fitted to one
file whose shift happens to be 4.

The code (`func_02018fbc.cpp:46-50`) does this:

```c
scale = packedTriangles.unknown_904_ << 12;
UnpackCollisionTriangle_02031188(triangle, &packedTriangles.unknown_0_[j][0]);
Vector3fixMultiplyScalar(&triangle->unknown_0_, scale, &triangle->unknown_0_);   // and .c_, .18_
```

and `unknown_904_` is set at `func_0204c030.cpp:173` to `1 << w(0x04)`. A `Vector3fix` multiply is
`v * scale >> 12`, so the result is `v << shift` in 1/4096 units. Therefore:

**world = vertex × 2^shift / 4096**, where `shift` is the word at `0x04` of the file.

- `C01A0000.col2`, shift 3 → unit 1/512 → `x −21.93…24.31`, `y −2.67…8.00`, `z −33.49…37.95`.
- `F05A0000.col2`, shift 4 → unit 1/256 → `x −128.00…106.00`, `y −2.00…8.00`, `z −83.02…81.00`.

A reader must apply the shift. Using a fixed 1/256 makes a shift-3 map 2× too large and a shift-0 map
16× too small.

The normal at shorts 9–11 is in the same 20.12 encoding — 4096 is 1.0 — which is why 99.40% of records
measured as unit length in the previous pass.

## 6. What is still open

Nothing in sections 1–4. Open items, stated plainly:

1. **The 7-bit value** at `+0x1B` bits 1–7. The collider copies it out; no code I read uses it.
2. **The last block** (8-byte records, count at `0x34`). Count and stride proven; the collider never
   reads it, so its meaning is not in this chain.
3. **The word at `0x18`** (cell size) and the unused pair at `0x1A`. Both are read or skipped by the
   collider without a testable rule.

## 7. What to implement

A collision OBJ with per-face normals and a per-cell lookup that matches the game:

1. read the header, keep `shift`, the box and the grid;
2. `n1` records of 28 bytes at 60: three vertices and a normal, each component signed 16-bit;
3. world position = `v * 2^shift / 4096`; `y` is up; winding is counter-clockwise as stored;
4. the six nibbles give the triangle's own box — use them to cull, or to verify, never to move a vertex;
5. cells: counts, starts and the index list give the triangles that touch a cell, which is what a
   collision query needs and what a debug view can draw.

Both pictures from the previous pass were drawn from step 2 alone, so the geometry path is already
checked end to end on two files.

## 8. The wording about `BMBL`

Unchanged and still wrong in the code: the map exporter says the collision surface is the `BMBL` block.
The corrected sentence, the ten places and the order to change them are in
[`15-bmbl-wording-fix.md`](15-bmbl-wording-fix.md).
