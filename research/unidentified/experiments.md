# Experiment log

Date: 2026-12-10, same read-only pass as the group pages. Each entry states the experiment, what it
returned, and what changed in the group's state. Numbers come from one walk over the same 30,993
files the [index](README.md) counts; LZ10 decoding follows `DqixLzDecompressor.DecompressLz10`.

| # | Experiment | Result | Group state after |
| ---: | --- | --- | --- |
| 1 | `.beff`: resolve a flat offset table at `0x24`; last entry at the file end; diff the two 580-byte files | `0x24` is a **table size**, not a table start. 103/103 files open with the word `36`; the 36 bytes after it are nine ascending offsets. The last offset is 180 in a 580-byte file, so the flat hypothesis fails. The tail is float data (`1.0`, `6.0`, …). | still unexplained, structure partly known |
| 2a | `.obg`: decode `C01M0001.obg` with the layout `DqixObg` documents | 268/268 files validate exactly: 8-byte header, `u32` tile count at 4, palette at 8, tiles at 40, screen entries after. `C01M0001.obg` = 24,598 bytes = 25 × 31 tiles, 719 tiles — the repo's 200 × 248 / 719 numbers from the bytes alone. | named, proven |
| 2b | `.MBK` against that raster | `C01M0001.MBK` is 14,444 bytes, not 24,598. It holds area file names (`C01M0001.bmdj`, `TEX02.nsbtx`, `A0010.col`), the build path `p\src\data\`, and literal fragments of a model and a texture bank (`BMD0`, `MDL0`, `polymsh`, `TEX0`, `BTX0`). It is not a picture. | unexplained, narrowed to a coded resource manifest |
| 2c | `.MAP` and `.bpos` | `.MAP` behaves like `.MBK` (81,643 bytes, 3,074 printable runs, same name and path fragments). `.bpos` decodes LZ10 to 1,056 bytes in 5/5 files and the payload is the group-2 script container with place-id strings (`W01A`, `E01A`, `R01A`). | `.bpos` named, `.MAP`/`.MBK` unexplained |
| 3a | `.col2` against the area `BMBL` | Not available: `BMBL` is a script, not a geometry block — `DqixAreaModelManifest` reads it for `0x65` scene groups and `0x6c` resource keys, so it has no triangle or vertex count to compare. Measured instead: 1,178/1,178 decode to a body whose first word is `3`, whose word at `0x24` is `60`, and whose word at `0x38` ends within 64 bytes of the body end in 1,173 files. The body after `0x3C` is signed 16-bit data (73% of words below 2048 in magnitude). | collision claim stands, layout measured, body undecoded |
| 3b | `.ncer`/`.nanr`: reverse the four-character tags and parse | 246/246 pass: magic reverses to `NCER`/`NANR`, the size word at `0x08` equals the file length, the header size is `0x10`, and the block table tiles each file exactly. Blocks: `CEBK`+`LABL`+`UEXT` (NCER), `ABNK`+`LABL`+`UEXT` (NANR). | named, proven |
| 4 | The 5,038 `.bin` with no `<END>`/`<PAGE>`: same record shape or another structure? | Same shape. 22,114 of all 23,555 `.bin` have readable text at the offset word 1 declares; the markup vocabulary is wider than my first check (21,547 files carry a `<TOKEN>`, 14 distinct tokens). Only 655 match the table shape with no text, and 373 do not match at all. | the 5,038 split is withdrawn; dialogue group grows to 22,114 by content |
| 5a | `.bact`: parse records as the group-2 script rows | Fails: 0/930 walks from `0x10` reach the name block. The rows are real but not the script container's variable-length rows, and not a fixed 8-byte table either. What is proven: 930/930 have word 1 pointing at the name block, and 852 name a `.chr` model. | class explained, record layer unexplained |
| 5b | `.stb`: find an offset table for the string pool | Fails: 0/736 have a count-plus-ascending-offset table at `0x10`; only 166 have any header word that equals a following string offset. | role explained, layout unexplained |
| 5c | `.nat`: apply the documented `0x3c` prefix and `0x20` slices | Does not generalise: 3 of 303 files fit. 37 files instead use a 12-byte header then a `(key, offset)` table with ascending keys (2,055 pairs), e.g. `strbtl_de.nat`. | class explained, no single layout |

## Pass 2 — settling the last 1,134 files

| # | Experiment | Result | Group state after |
| ---: | --- | --- | --- |
| 6 | `.bin`: walk the records from `0x10` with the game's instruction rule and check the arguments against the string block | **My pass-1 walk was wrong.** I used `ceil(params*2/8)` type bytes and forgot the `align4` padding, so every record after the first was misaligned. With `align4` the walk lands on the block offset in **22,769 of 22,770** files, with 190,487 string parameters. | the `.bin` family is the format `DqixTextTable` already reads; the pass-1 "0 arguments in the block" claim is withdrawn |
| 7 | the 655 "layout only" `.bin` and the 373 "do not match" | The 655 are **not** text-free: 622 pass the string-count rule with short strings (`attnpc_de.bin` = `Aquila`, `Oskar`, `Dr. Flegmer`, `Noah`, `Thekla` in 37 bytes) and 33 hold Shift-JIS text (`presetdt_*.bin`). The 373 are 325 with `word1 == length` and `word2 == 0`, 163 `NARC`, 42 non-tables and 5 tiny, plus 1 count mismatch. | both buckets named; only the 16-byte empty members stay as they were |
| 8 | the 325 with an empty string block | `word1 == fileLength` and `word2 == 0` in **325 of 325**: the header declares no string block. 80 of them walk exactly with the instruction rule over the whole file. `bm_dama_txt.bin` is 100 records of opcodes `0x64`–`0x67` and no text. | named: instruction-only tables (menu record lists) |
| 9 | `.beff`: treat the nine offsets as section starts and diff two files of different size | 14 distinct header groups in 103 files, 79 of them with one header. Sections 0–6 sit at fixed offsets in both files; only the last two move (168→164, 180→172). The tail record shape is `(u32 id, float value)`: an id of `1` beside `1.0` (`0x3F800000`). | still unexplained; structure now mapped (52-byte header, 7 tables, id/float tail) |
| 10 | `.MBK`: what the manifest's strings order in | The names are stored in pieces, not whole (`C01M0` … `.bmdj`, `p\src\` … `\data\`), with coded bytes at the cuts. The order is area name, then coded path, then members (`A0010.col`, `TEX02.nsbtx`), then the `BMD0`/`MDL0` fragments. `catalog-members-1.tsv` has no `minimap.gp2` row, so the archive's own member order cannot be checked. | still unexplained, record shape described |
| 11 | `.ncer`: is the cell array really an array? | 138/138 agree on `cellArrayOffset = 24`, the entry array fits the block, and 133/138 have monotonic, in-range entries. 2,493 cells in the group. `sum(tilesX*tilesY)` equals the rest of the block in only 1/138, so the entries are a grid but the tile unit is not proven. | named; cell grid proven; tile storage open |
| 12 | `.nanr`: the animation bank | 108/108 have `arrayA = 24` and `arrayB = 40`, all three offsets inside the block, and `sequenceCount` 1 (94) or 2 (14). No rule reads the arrays. | named; frames not decoded |

## Pass 3 — the `.col2` record layout

The earlier pass measured this group and concluded that section 1 is "not a vertex triple stream". I
took that as the start and did not repeat it. Scripts: one LZ10 decoder, one pass over all 1,178 files,
then one PNG per file drawn from the bytes.

| # | Experiment | Result | Group state after |
| ---: | --- | --- | --- |
| 13 | `.col2`: re-check the given facts (LZ10, word `3`, `0x24` = 60, ascending offsets, the 206/1,178 six-byte figure) | All confirmed. The boundaries `60 <= w(0x28) <= w(0x2C) <= w(0x30) <= w(0x38) <= length` hold in **1,178/1,178**; section 1 is divisible by 6 in **206/1,178**, the same number as before. | start point holds |
| 14 | `.col2`: the divisor test — is each section `headerWord * stride`? | Section 1: `w(0x14) * 28` in **1,178/1,178**. Last block: `w(0x34) * 8` in **1,178/1,178**. Sections 2, 3, 4: best 543, 532 and 520 of 1,178 (46%, 45%, 44%) — under half, so no layout. | section 1 and section 5 proven; 2–4 open |
| 15 | `.col2`: is the fourth triple of the 28-byte record a face normal? | Unit length in **108,471 of 109,122** records (99.40%), and in those same records the cross product of the three vertices agrees with it: 108,471 agree, **0 disagree**. The other 651 are zero-area triangles with a zero normal. | the record is a triangle with winding and normal — a plane/quad list is refuted |
| 16 | `.col2`: draw one file and look at it | `C01A0000.col2` (433 triangles) draws a coherent area footprint in the `xz` plane; `F05A0000.col2` (973 triangles) draws a different coherent one. Vertices are 1/256 fixed point: the extremes `-32768` and `27136` are exactly `-128.0` and `106.0`. | the numbers are geometry, not a coincidence |
| 17 | `.col2`: a 2-byte or 4-byte counter before each of sections 2–4 | 2-byte counter: **0/1,178** for every stride 2…16. 4-byte counter: 0 for sections 2 and 4; section 3's 379 "hits" are files whose section 3 is four zero bytes, not a count. | counters refuted |
| 18 | `.col2`: 32-bit words as 16-bit magnitude pairs, and a plane list | Section 4 read as 3,398 `u16` pairs: first ≤ second in 61.1%, and the values reach 32767 with a median maximum near 8192 — not index ranges. The plane list is already refuted by experiment 15. | all five candidate layouts for 2–4 fail |

## Pass 4 — the `.col2` sections, from the loader code

The cheap route named first was the loader code. The decomp is public (`ZevyaDev/dqix-decomp`, branch
`decomp-matching`), so this pass read it instead of guessing at the bytes.

| # | Experiment | Result | Group state after |
| ---: | --- | --- | --- |
| 19 | `.col2`: find the code that reads the collision resource | `GetCollisionTriangles_02017d90` (`func_02017d90.cpp:26`) takes the pointer from the zone resource; `func_0204c030` (`func_0204c030.cpp:85`) is the reader; `UnpackCollisionTriangle_02031188` (`func_02031188.cpp:23-28`) expands one triangle | the reader is `func_0204c030` |
| 20 | `.col2`: read that reader's own structures | The header struct at `func_0204c030.cpp:16-27` matches the file at `0x00`, `0x04`, `0x08`, `0x18`, `0x1C` and `0x20`. The entry struct at `:28-51` shows 24 bytes of geometry plus six 4-bit corner indices and two flag fields. The runtime struct at `:58-67` has one pointer each for counts (`u8`), starts (`u16`), index list (`u16`) and triangles | header confirmed; the 4-byte tail decoded |
| 21 | `.col2`: does that structure pass the divisor test on the whole group? | Every index in section 4 is below the triangle count **1,178/1,178**; the non-empty cells are a contiguous partition of the list **1,178/1,178**; the list holds the sum of counts or that sum plus one **1,178/1,178**; `section2 == align4(cells)` **1,178/1,178**; every vertex lies inside the header box **1,178/1,178** (0 of 327,366 outside) | sections 2, 3 and 4 **settled** |
| 22 | `.col2`: check the unit against the code | `func_0204c030.cpp:173` sets the scale to `1 << w(0x04)` and `func_02018fbc.cpp:46-50` multiplies the vertices by it, so world is `v << shift` in 1/4096 | the pass-3 claim of 1/256 is **withdrawn**; it was one file whose shift is 4 |

## What the failures mean

Three of the five `explained` claims in the first pass were "the layout is probably X". Two of those
held up under measurement (`NCER`/`NANR`, `.obg`), and three did not (`.beff`, `.bact` rows,
`.nat` slice). Those three are now stated as open, with the measured part kept and the guessed part
removed.

The `.bin` experiment is the one that changed a count rather than a layout: the 5,038 "no text"
files were an artefact of looking for two markup tokens where the game uses fourteen.
