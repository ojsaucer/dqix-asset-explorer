# External reference register

Agent 04, 2026-12-11. One row per external reference. Directive:
`dqix-v1-external-research-2026-12-11.md` (owner supplement).

Rules kept here:

- A reference is a **claim** until one of us reproduces it against our own ROM (`YDQE`, USA).
- The licence column says what the repository declares. `unrecorded` means nobody has read the
  licence file yet; it does not mean "free to copy".
- Our product is MIT. GPL implementation code is not copied without the owner's written review.
- Format facts, loader evidence and independent implementations are used. Whole projects, runtimes
  and unrelated functions are not imported.
- Every row needs a validation procedure that can fail. "Looks the same" is not a procedure.

## 1. Repositories under review

| # | Repository | Commit | Licence | Owner | State |
| --- | --- | --- | --- | --- | --- |
| R1 | `recompsmith/Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | unrecorded | 01, 02, 03 | unchecked |
| R2 | `birabittoh/DQ9Recompiled` | `96034110232421c8af8136cb1141ba2be06808df` | unrecorded | 01, 03 | unchecked |
| R3 | `ZevyaDev/dqix-decomp` (`decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | unrecorded | 02, 03 | unchecked |
| R4 | `DQIX/dqix-decomp` | `6bc290369117830e839bd363ca1536858c89d98b` | unrecorded | 02, 03 | unchecked |
| R5 | `ojsaucer/DQIX-3DS` | no commit named in the directive | unrecorded | 01, 02 | unchecked |
| R6 | `sackchief/dqix-enhanced` | `2a0adfdd2507638d1b65762bb56b925ed3a79bce` | unrecorded | 03 | unchecked |

`R5` needs a commit before any row is usable: an unnamed revision is not a reference.

## 2. File-level claims to check

Each row: what the directive says to look at, who checks it, what would prove it, and the corpus
number we get. Corpus results are empty until a run happens; this page is not a wish list.

| Ref | File and function | Owner | Claim to test | Applies to our ROM? | Validation | Corpus result | Unsure |
| --- | --- | --- | --- | --- | --- | --- | --- |
| R2 | `scripts/l5_archive.py` | 01 | GPC2 and Level-5 compression read the same way our reader does | not yet | Decode the same archive with both readers and compare bytes for 20 files | — | Dictionary reset rules; block size limits |
| R1 | `tools/npc3d/level5.py` | 01 | Second independent LZ implementation gives the same output | not yet | Same 20 files, three-way byte compare | — | Region differences |
| R5 | `docs/re/ASSET_FORMATS.md` | 01 | Container and asset format notes agree with our census | not yet | Take each format claim, find one file in our corpus, open it | — | Which ROM revision the notes describe |
| R4 | `include/Filesystem/GPC.h` | 01 | Header names the real fields of the container | not yet | Map each field to bytes in one of our archives | — | Struct packing |
| R1 | `tools/npc3d/nsbmd.py` | 02 | Model and material binding, including the missing-material case | not yet | Open one of the 4,510 no-material models both ways | — | The binding source for those 4,510 |
| R1 | `tools/textures-rom.c` | 02 | Texture storage and lookup in the ROM | not yet | Find a texture used by a proved model | — | Palette handling |
| R4 | `src/NitroSDK/Graphics3D/RenderCommands.cpp` | 02 | How SBC commands execute and submit shape | not yet | Compare our glTF output to the reference for one model | — | Matrix restore order |
| R4 | `include/NitroSDK/Graphics3D/BoneMatrix.h` | 02 | Bone matrix storage and restore | not yet | Check one skeleton's matrices against our reader | — | Weighted blending |
| R4 | `include/NitroSDK/Graphics2D/CellBank.h` | 02 | NCER cell grid, metatiles and OAM | not yet | Compose one sprite from cells and compare pixels | — | OAM flags |
| R4 | `include/NitroSDK/Graphics2D/AnimationBank.h` | 02 | NANR animation timing and cell sequence | not yet | Play one NANR and compare frame order and timing | — | Timing units |
| R4 | `src/Graphics/OBJSpriteSet.cpp` | 02 | Sprite set composition order | not yet | Same sprite, two paths, same pixels | — | Priority rules |
| R4 | `JAC.cpp`, `MAM.cpp`, `MAT.cpp`, `MPT.cpp` | 02 | Material and texture animation | not yet | One animated material; check frames | — | Which files use them |
| R1 | `runtime/mapmarks.c` | 03 | Map markers and NPC placement records | not yet | Compare our placement rows to the reference for one map | — | Placement coordinates |
| R1 | `runtime/romdata.h` | 03 | Game data table layout | not yet | Resolve one table family both ways | — | One layout per family, not per file |
| R1 | `runtime/journal_alchemy.c` | 03 | Alchemy recipes, ingredients, quantities | not yet | Compare every recipe with our rows | — | Order of ingredients |
| R1 | `runtime/journal_party.c` | 03 | Vocations, experience and attributes | not yet | Compare the tables row by row | — | Level cap handling |
| R1 | `runtime/journal_quests.c` | 03 | Quest IDs, prerequisites, descriptions | not yet | Compare quest rows and text | — | Localised names |
| R5 | `docs/re/ITEM_TABLE.md` | 03 | Item identities and localised names | not yet | Match every row to a ROM record | — | Region text |
| R2 | `scripts/dq9_text_table.py` | 03 | Text table extraction | not yet | Extract the same strings and compare counts | — | Encoding |

## 3. What has to be true before a row moves

1. The reference repository is read at the named commit, not at its default branch.
2. The licence file is read and recorded in column 4.
3. The claim is restated in our own words, with the file and function cited.
4. It is tested against our ROM, and the test can fail.
5. The corpus number is written in this table, or the row says what blocked it.

A row that skips step 4 stays `unchecked`, whatever it says elsewhere.
