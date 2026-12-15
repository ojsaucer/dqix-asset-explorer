# Capability matrix

> Historical matrix from the 2026-12-12 cycle (build `b-1d73e6bb6acf`). Its Movies row and sign-off sentence were corrected on 2026-12-15 to agree with the accepted canonical exe `aed6aa4`; all other rows keep their dated build and measurements. Current release truth: `docs/release/STATUS.md`.

One row per resource family. One set of denominators: the prepared build named at the top. Every figure
carries a state from `implemented`, `integrated`, `verified`, `certified`. `not measured` is written where
no run in this cycle produced the figure, and it is never replaced by a number from another build.

| Field | Value |
|---|---|
| Prepared build | `ws-prep3\a5bbe96f69256d97\b-1d73e6bb6acf` |
| ROM | `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Build result | `Preparation complete: launcher validated …`, exit 0 |
| Manifest denominators | `assets.csv` 15,961 · `occurrences.csv` 20,954 |
| Executable measured against | `DQIXAssetExplorer.dll` from `bin\Release\net10.0-windows`, built at `fe160fa`+ (self-check only). The portable exe of record predates this cycle. |

| Family | Occurrences | Unique content | Identified | Structurally decoded | Preview | Original bytes export | Standard-format export | State |
|---|---:|---:|---|---|---|---|---|---|
| Textures and sprites | 20,954 | 15,961 | `verified` (catalog rows match the checkpoint) | `integrated` (pixels copied and compared on every row) | `integrated` (window section opens; painting not measured) | `not measured` this cycle | `not measured` this cycle | integrated |
| Models (`.nsbmd`) | 9,221 | 7,877 distinct source paths | `verified` (rows present in the library; was 0 in the accepted build) | `integrated` (one model exported to glTF from the lone exe) | `integrated` (section opens) | `not measured` this cycle | `verified` for one model (textured glTF, 1 mesh, 1 skin, 1 material) | integrated |
| Wrapped Nitro resources | 4,658 wrappers examined | 0 recovered | `verified` (0 left to unwrap; 344 review items) | `verified` (counts recorded in `summary.json`) | n/a | n/a | n/a | verified |
| Maps | 268 map rows (progress counter, not a total) | `not measured` | `not measured` this cycle | `integrated` (map preview code path exists) | `integrated` (section opens) | `not measured` | out of scope by ruling | implemented |
| Fonts | `not measured` this cycle | `not measured` | `not measured` | `integrated` | `integrated` (section opens) | `not measured` | `not measured` | implemented |
| Symbols | `not measured` this cycle | `not measured` | `not measured` | `integrated` | `integrated` (section opens) | `not measured` | `not measured` | implemented |
| Audio (A2's SDAT reader) | 5,131 entries | bgm 82 sequences / 723 samples / 3 streams; se_btl 936 archives / 835 samples; se_norm 462 archives / 543 samples | `verified` by A2, **not re-measured in this cycle** | `integrated` | `integrated` (section opens) | `not measured` this cycle | WAV export `verified` by A2 on se_btl only | implemented |
| Movies | 6 movie rows in clean reference `b-0cf8eb52468f` | 6 (same six source hashes) | `verified` by A4 on all six | `integrated` | owner visual check 2026-12-15 on `aed6aa4` (Movies cycle; not per-movie) | `verified` (original `.mods` in ROM and catalog) | MP4: A4 confirmed TD on pre-BT.601 code; five read from record; current export converts to BT.601 and offers 256x192 / 768x576; owner accepted exported colour and 768x576 | integrated |
| Script strings | 94,797 strings from 13,457 scenario rows (A2's reader) | 78,489 joined lines, where A2 marks them "not proved" | `verified` by A2, **not in this cycle** | `integrated` | **not offered** by the Text page or the export | `not measured` | `not measured` | implemented |
| Archives and packages | `not measured` this cycle | `not measured` | `not measured` | `integrated` | `integrated` (package tab attaches from the build folder as of this cycle) | `not measured` | n/a | implemented |

`certified` is not used for any row. An owner visual check of the Movies cycle exists on `aed6aa4` (2026-12-15, by name and SHA-256); it is one user acceptance, not a per-movie fidelity certification, and the manual `accept` CI stage was not run.

## What this matrix replaces

The scattered counters in older notes counted different units (model files against model occurrences,
progress counters against totals). Those units stay in `STATUS.md` under "Model count units". This table
is the one place a family's figures are read together, and every figure above was produced on the build
named at the top, except the three rows that say "by A2" or "by A4" and name the run.
