# Agent 1: native behavior research for five coverage-gap areas, 2026-12-27

Status: **research only**. No product code change, no exe build, no UI run. Branch
`work/agent1-equipment-item-naming-2026-12-26` was rebased onto
`release/v1.0-integration` `dd89b9c4fd9ef05f950dad773cffbe4dc0e73303`; this report is
the only committed change. The coverage ledger and other agents' files were not
touched. No ROM-derived asset is committed.

Inputs:

- Read-only USA ROM data through the prepared workspace copy
  `J:/q4-coverage/ws-copy/b-0cf8eb52468f/UNPACKED/data/data` (item tables, `ani/`
  packages, `l5compress`/`dqixgpc`/`dqixnarc` readers from
  `DQ9-Modern-3DS-main/tools`).
- DQIX decomp source under
  `DQ9-Modern-3DS-main/.tools/dq9/dqix-decomp-decomp-matching/src` and decoded USA
  binaries under `dqix-decomp/build/usa/build/`.
- Accepted proof pack and evidence on the Agent 4 worktree:
  `docs/workbench/proof-pack-coverage-gaps-2026-12-26.md` (`52e74d3`),
  `docs/workbench/fresh-render-audit-and-unresolved-cases-2026-12-27.md`,
  `docs/workbench/pink-texture-evidence-2026-12-22.md`,
  `docs/workbench/model-viewer-pink-textures-2026-12-18.md`, and the manifests under
  `docs/workbench/manifests/`.
- This branch's `docs/workbench/agent1-equipment-item-relationship-manifest-2026-12-26.json`
  for the 193 missing icon IDs and 233 no-model equipment IDs.

Priority order for follow-up work: **(1) native item icon/model field mapping**,
**(2) fresh converted-export run to clear the stale BCFG 126**, **(3) material rules
R1, then R2, then R3**, **(4) Jay's policy decisions on the 17 proven-but-refused
preview rows and multi-context packages**, **(5) remaining caller/runtime research**.

## 1. Texture-member preview refusals (409)

Counts are the accepted proof-pack/fresh-render counts: 402 original refusals plus 7
revoked blank renders (409). I did not rerun the whole-set ledger join or a fresh
preview harness. I inspected the named packages and decoded their BNCG/BNCL/BNSC
headers and pixel data from the ROM copy.

| Cause | Rows | Named real-ROM example checked | Native evidence and rule implied | Status under current strict rules | Fix size |
| --- | ---: | --- | --- | --- | ---: |
| BNSC palette choice | 91 / 25 containers | `cm_eyecol.bnsc` (`fat:42!0!1`) in `bg_cm_ec.pac` | Native `BGLayer` has one `PaletteData` per layer; the caller supplies the palette; screen entries carry only the palette-bank nibble. Package has five BNSCs and two fitting 256-color palettes (`cm_eyecol_npc_pltt.bncl`, `cm_eyecol_pltt.bncl`). No native member-index or context selection was found. | Stays refused; choosing by basename or bank fit would be a guess. | No safe code change now; 25 caller selections need tracing. |
| BNCG unresolved palette pairing | 56 / 26 containers | `cm_eyecol_chara.bncg` (`fat:42!0!0`) and `windata3.bncg` (`fat:1468`) | 55 packed rows are the same multi-palette-context issue as above; both fitting palettes are native candidates, not a unique pair. `windata3.bncg` is a standalone 92-tile BNCG (2960 bytes = 16-byte header + 2944 tile bytes) with ARM9 literal `/data/ani/windata3.bncg` at `0x020f000b`; no sibling BNCL/BNSC exists. The existing symbol audit binds 13 tile groups (tiles 40..91) to `obj_tm_en.pac > obj_topmenu.NCLR` bank 7 in the English top-menu context; it is a static candidate context (`GameColorsProven=false`), not a whole-sheet palette. | All 56 stay refused as full previews. The 13-group symbol context is evidence for a bounded context only, not a whole-sheet palette. | 1 row needs a bounded symbol context if Jay accepts it; 55 rows need caller selection. |
| BNCG per-tile palette bank | 80 / 62 containers | `bg_bt.bncg` (`fat:41!0`) in `bg_btl3.pac` | BNCG itself stores tile pixels only; the bank comes from the bound BNSC entry (`entry >> 12` for 4bpp). In `bg_btl3.pac`, `bg_bt.bncg` has 320 tiles; all ten screens reference 230 distinct tiles (main `bg_bt.bnsc` uses bank 15, large/small/line use bank 2, fight bank 14); 90 tiles are not referenced, and only 3 of those are nonzero (tiles 110, 111, 251). `bg_bt_win.bncg` (3 tiles) has no screen in the package. | Refused because unreferenced tiles have no native bank. A screen-bounded presentation is native for referenced tiles; the unreferenced tiles have no proved bank. | Medium if screen-bounded sheet accepted; otherwise keep refusal. |
| BNSC multiple fitting tilesets | 50 / 22 containers | `cm_face_woman_icon.bnsc` (`fat:43!0!7`) in `bg_cm_fac_f.pac` | Screen 24x9, max tile 86, banks 0/1. Two BNCGs fit all tile indices: `cm_face_woman_chara.bncg` (512 tiles, 32x16) and `cm_face_woman_icon_chara.bncg` (96 tiles, 24x4). Native loader loads one CharacterData per layer; member order/name suggests the icon tileset, but no caller or index table proves it. | Stays refused; selecting by basename similarity is not proved. | 0 now; 22 containers need caller/member-index proof. |
| BNSC missing tileset companions | 15 / 15 containers | `non.bnsc` (`fat:99!0!0`) in each language PAC of `bglii20.gp2` | Each packaged screen is 32x24, uses 209 unique tiles, max tile 387..407, and 11 banks; the package contains no BNCG or BNCL. Nearby `bg_ii0.pac` (768 tiles), `bg_ii1/2.pac` (864), `bg_iidc.pac`/`bg_iilist.pac` (768) each have BNCG+BNCL+BNSC, but no native loader link to `bglii20` was found. | Stays refused; sibling presence is only a candidate. | 15 rows if loader/layer link is proved; no safe change now. |
| NCGR without palette or cell data in `tf.gp2` | 85 / 1 container | `tf_1_es.NCGR` (`fat:1444!0`) | All 85 members are NCGR only (about 560 bytes each, RGCN/CHAR payload); no NCLR, no NCER, no cell/layout or palette in the package. Pixel nibbles use the full 0..15 range, so this is not a 1-bit mask. No decoded arm9/overlay literal path was found; consumer/palette/layout is unproved. | Stays refused; guessing a grid or palette would be fabricated. | 85 rows need runtime consumer/palette/layout evidence. |
| NCGR mode-2 incomplete tile coverage | 10 / 10 containers | `obj_bt.NCGR` (`fat:1395!0!1`) | Native OBJSpriteSet draws cells from NCER OAM; tiles outside referenced cells are not drawn. Existing `DqixRomSymbolExtractor.ReadCells` renders `obj_bt.NCGR`/`obj_bt.NCER` cells without a full-tile-coverage guard. The 149 unreferenced tiles across the 10 rows are inside partially used 4-tile blocks; all referenced tiles are in bounds. | Refused only by the product's strict full-tile-coverage guard, which is stricter than native rendering. | Small/medium: reuse cell renderer for 10 rows after Jay's rule decision. |
| NCGR with affine cell | 14 rows | `obj_mm.NCGR` (`fat:1406!1`) | `obj_mm.pac` has NCER (579 bytes), NCGR (12592 bytes), NCLR (362 bytes); NCER cells are affine objects. Native `OBJSpriteSet::Compute2x2Matrices` obtains the matrix from runtime `Metatile.normalizedAngle`/`scale`; the file stores the affine flag, not the matrix. | Stays refused; no static matrix exists to apply. | 14 rows need runtime matrix capture. |
| NCGR with no cell companion | 1 row | `obj_loading.NCGR` (`fat:1400!0`) | `obj_loading.pac` has only NCGR (432 bytes) and NCLR (90 bytes), no NCER/cell layout. Native OBJSpriteSet can hold NCGR/NCLR, but drawing needs cell/OAM data. | Stays refused; layout unproved. | 1 row needs caller/runtime layout. |
| Added blank-render refusals | 6 flat + 1 transparent | `luida_m_selback.bnsc` (`fat:67!0!5`..`fat:67!4!5`, `fat:68!5`) and `obj_rri.NCGR` (`fat:1418!1`) | Flat: `luida_m_selback.bnsc` is 28x2 (224x16), all 56 entries are tile 274 bank 2; tile 274 (in `luida_m_chara.bncg`) is 64 pixels of index 1; palette bank 2 index 1 is RGB (156,115,57). This is real native flat-fill content. Transparent: `obj_rri.NCER` cell 0 is 64x32 using tile 0/bank 0; NCGR tiles 0 and 1 are all index 0 (transparent); other cells use bank 4 and tiles 0x20+ with nonzero pixels. Cell 0 is an intentional transparent frame. | Both were revoked as blank, but the content is native. Product needs a policy for native flat-colour/transparent layers rather than treating them as decoder failure. | Small/medium: 7 rows if Jay accepts explicit native blank/flat-fill results. |

Coverage summary for this area:

- **409 / 409 categorized** by the accepted proof pack/fresh audit.
- **17 rows have proved native content that current blank/coverage guards refuse**:
  10 mode-2 cell rows, 6 flat-fill rows, 1 transparent cell row.
- **392 rows lack the native palette, tileset, cell or matrix evidence needed for a
  full preview.** Within the 56 BNCG-palette rows, `windata3.bncg` has only a bounded
  13-tile-group symbol context; its other 79 tiles and full-sheet palette are not
  proved.
- **0 rows should be newly accepted by a guessed rule.** No speculative palette,
  tileset, affine matrix or grid was applied.

## 2. Converted-export failures (789)

The accepted proof-pack join gives 789 ledger texture-member rows with common-format
export=no. I did not rerun that join or a fresh converted export. The old
`manifests/agent2-converted-export-manifest.csv` rows have `code_commit` `0e15cf5`
and run date 2026-12-18; they are stale for at least the BCFG group.

| Manifest cause | Export refusals | Preview yes / no | Native evidence found | Covered by native rule | Missing evidence / fix size |
| --- | ---: | ---: | --- | ---: | --- |
| BNCG palette | 148 | 12 / 136 | Same as texture area: BNCG has tiles, palette/bank selection comes from context/caller; no unique native palette proof for these rows. | 0 of 148 newly proved here | Need native palette/context selection; reuse texture-area proof. No blind palette choice. |
| BNSC pairing | 291 | 129 / 162 | Same as BNSC palette/tileset groups: package has multiple fitting tilesets/palettes; native caller selection is missing. | 0 of 291 newly proved here | Need loader/member-index proof or runtime trace; reuse texture-area proof. |
| NCGR no grid | 224 | 113 / 111 | Historical manifest rows mix old NCGR no-grid refusals with later preview conversions. Native grid/cell layout and palette are not proved for the remaining rows. | 0 of 224 newly proved here | Fresh export run needed before changing results; then native NCGR geometry/palette proof. |
| BCFG header variants | 126 | 126 / 0 | All 126 are unique map AMDJ `*G*.bcfg` files, raw LZ10 (`10 A0 00 00`, little-endian 24-bit size 160). Each decodes as native `Script`: header `(numInstructions=7, dataOffset=128, dataLength=24 or 28, numStrings=4)`. All have opcode `0x64` with arg 4 and four `0x66` clip records (sample `C01M03G1.bcfg`: `open`, `closed`, `opend`, `close`, raw spelling/order kept); remaining opcodes are `0x65` and `0x70`. 0 decode errors. Native definitions: `include/Resource/Script.h`, `src/Resource/Script.cpp`, `include/Resource/BCFG.h`, `src/Resource/BCFG.cpp`. Product `DqixCovGapExports.ExportBcfg` already calls `DecodeIfLz10`, then `DqixLzDecompressor.DecompressLz10` and `DqixBcfgPreview.Read`; static trace says the 126 old header-variant refusals should pass now. | **126 of 126** at native decode level; product pass needs a fresh export run to confirm | No code change expected; **fresh converted export run is the missing check**. If any row still refuses, fix the remaining header/clip edge. |
| **Total** | **789** | **380 / 409** | | **126 potentially cleared; 663 remain pending** | |

BCFG detail: header tuples `(7,128,24,4)` occur 107 times and `(7,128,28,4)` 19
times. The old product path used header word +12 as clip count, which is not the native
clip count: native `Script::FileHeader` has `numInstructions`, `dataOffset`,
`dataLength` and a string count, while the four clip records come from opcode
`0x64` plus four `0x66` instructions. The old manifest refusal is therefore a stale
historical result, not a native format failure. Do not claim the 126 export rows are fixed until a fresh export on
the current release is run.

## 3. Material binding exceptions (183 parts / 117 models)

The accepted material evidence (`pink-texture-evidence-2026-12-22.md`) matched all 183
parts to native BMD0 material records. The fresh full-render audit
(`fresh-render-audit-and-unresolved-cases-2026-12-27.md`) rendered all 117 models:
108 models/174 parts show visible pink; 8 models have other visible geometry and zero
pink pixels; 1 model (`M12M0303`, idx 5054) is blank with one unbound part. All 183
parts still lack a binding.

| Bucket | Models / parts | Native rule implied | Real-ROM example checked | Covered by rule | Fix size |
| --- | ---: | --- | --- | ---: | ---: |
| Non-printable texture name | 6 / 7 | R1: search the proved chain bank's TEX0 texture and palette dictionaries with the material's **exact raw 16-byte names**, same comparison as the own-TEX0 path. Remove the early `raw16:` refusal only after both exact raw texture and raw palette match one chain-bank record. | `C01M1000` idx 2846 part 2 asks raw `C01M10T1`, present at texture index 6/palette 0; `C01M2300` idx 2896 part 2 asks `C01M23T1` at 11/0; `F45M0700` idx 4241, `F45M0800` idx 4242, `F45M1700` idx 4243, `F45M1800` idx 4244 ask `F45M00T1` at 30/29. Product stops at `DqixModelResources.cs` ~1459 before bank search. | **6 / 7** | Small: ~15 lines in the raw16 branch plus evidence tests. |
| Rotation transform | 1 / 1 | R2: when material `flags & 1` and `flags & 4 == 0`, read `ExtensionData_Bit2` after present scale data as little-endian signed 16-bit fix16 sine then cosine; apply texture-centre rotation in preview. Binding itself stays exact. | `S14M04E1` idx 5644 material `Mat_s14m01wll01_` flags `0x1FCB`, params `0x40030000`, 64x64; extension bytes `47 00 FF 0F` = sine 71 (`0x0047`), cosine 4095 (`0x0FFF`); texture/palette `S14M04T1` at 12/12. Decomp: `NSBXX.h` ~400-470, `RenderCommands.cpp` ~302-335, `RenderCommandProcs.cpp` ~199-260, `MAT.cpp` ~253-260. Current guard `DqixModelResources.cs` ~1265. | **1 / 1** | Medium: ~50-100 lines in material decode and preview transform, plus tests. |
| Chain lacks name, source archive has pair | 2 / 4 | R3: if the declaration/manifest chain lacks the requested exact texture+palette, but the `.amdj` archive that actually contained the model has an AMBL bank with both exact records, use **that source archive's own bank chain only**. Never use another area or name prefix. | `F07M0200` idx 3774 parts 2/7 from `data/map/F07M02.amdj`: selected F07 chain lacks `b01m22sdw01`/`b01m22bgi01`; source bank `F07M02T1` (member index 2) has both exact pairs. `F01M0100` idx 4473 parts 0/2 from `data/map/M01M12.amdj`: source banks `M01M12T2` (member 3, `m01m00wtr02` at 4/4) and `M01M12T1` (member 2, `f01grs01` at 17/17). | **2 / 4** | Medium-large: ~100-150 lines to carry source-archive provenance and search its own AMBL chain, plus tests. |
| Chain absent everywhere | 25 / 58 | No data source carries the requested names; no rule exists. | 52 names absent from proved chain and all 2,226 loose `.nsbtx` rows. | 0 | Blocked; missing data. |
| Chain names in other areas | 29 / 52 | Names occur in 2..10 other area banks with differing contents; no cross-area link is proved. | 46 names; palette/texture combinations differ. | 0 | Blocked; need native cross-area link/table. |
| Identical copies refused | 53 / 60 | All 10 workspace bank copies carry the requested name, but their palette payloads are 10 distinct palettes (texture pixels also have 2..4 variants); identical-copy rule does not hold. | `p_h000a_00_pl` has 10 distinct palette hashes. The only executed player-part trace covers `p_h030b -> p_h030a.nsbtx`, whose 10 copies are byte-identical; it does not prove a general `*a/*b` bank rule. | 0 | Blocked; need runtime/context trace, not prefix heuristic. |
| Missing palette, idx 5054 | 1 / 1 | Requested palette name does not exist in the bank or anywhere in the workspace; no alias is proved. | `M12M0303` idx 5054 from `M12M03.amdj`; material `m01m01fire03_scr` requests texture `m12m01fir10` and palette `m01m01fir10_pl`. Bank `M12M03T1` has texture at index 4 but no matching palette; the name occurs 0 times across 667 area archives and 2,226 `.nsbtx` rows. | 0 | Blocked; do not alias to `m12m01fir*_pl`. |
| **Total** | **117 / 183** | Existing strict rules R1+R2+R3 cover **9 models / 12 parts** | | **9 / 12** | **108 models / 171 parts stay pink** |

The R1/R2/R3 rules change current strict product refusals. They are proposed here as
questions for Jay, not applied.

## 4. Missing icon relationships (384 links / 193 IDs)

Native item record layout, verified against the USA category tables
`prm/itemdt_{a,b,d,h,l,s,u,w,t}.gp2` (English `.nat` member): 12-byte table header,
32-byte records at `0x0C + 32*i`, item id `s16` at record `+0x18`, and a graphic
selection word `u32` at `+0x10`:

- bits 0..9: male graphic number (`unknown_10_0_` in decomp),
- bits 10..19: female graphic number (`femaleGraphicNumber_11_2_`),
- bits 20..27: record letter (`unknown_12_4_`, ASCII in these tables),
- bits 28..31: high nibble (not used by the icon/model rules below).

Native selection is in `src/Combat/Main/func_020de234.cpp`
(`GetItemGraphicNumber_020de234`): if item id <= 0 return 999; for gender 0 return
male if male != 999 else female; for gender 1 return female if female != 999 else
male. Decomp callers use the same letter/male/female triple for appearance variant
comparison (`func_020de38c.cpp`, `func_020de3ac.cpp`, `func_020de3cc.cpp`).

Icon naming is proved in `src/Combat/Main/func_02015ef4.cpp` (~131): it calls
`GetItemGraphicNumber_020de234(var11, 0)` and formats
`/data/ani/d_%c%03d.spr` (native string at ARM9 `0x020ef20b`) with
`(signed char)var11->unknown_12_4_` and that graphic number. `Zone3D.cpp` also
declares the same literal.

Results recomputed over all 1,178 item records (944 equipment + 234 tools):

- **1,176 / 1,178** item records map to an existing `ani/d_<letter><nnn>.spr`; **995
  distinct sprite files** are used; 126 sprite files are shared by 2 or 3 item
  definitions. The only absent files are `d_i125.spr` and `d_i126.spr` for tool items
  `22125` and `22126`.
- Of the **191** equipment IDs with missing icons, **191 / 191** map to an existing
  sprite. Of the **193** item IDs with missing icons, **191 / 193** map; these are
  the same 191 equipment IDs plus the two tool-only gaps.
- Therefore **382 / 384 missing icon links (191 / 193 unique IDs) are covered** by
  the native rule; **2 links (2 IDs)** remain.
- Named examples checked: `12170 -> d_m188.spr`, `13010 -> d_b006.spr`,
  `15014 -> d_g013.spr`, `17107 -> d_r104.spr`; `22125 -> d_i125.spr` and
  `22126 -> d_i126.spr` are absent.

Fix size: small in the semantic generator/equipment-item mapping (`DqixSemanticEquipmentItems.cs`
or its partial generator): read the existing graphic word from the already-parsed
item records, apply `GetItemGraphicNumber` gender fallback, check exact sprite
membership, and emit icon links with the new shared-sprite evidence. No guess is
needed for palette/context because sprite files carry their own palette in the
existing reader. Missing evidence: none for 191 IDs; Jay must decide whether the
native-field rule may replace the current "inferred unless runtime-traced" confidence
policy for these links.

## 5. Equipment without a dedicated model (233 / 944)

Native field-model naming is proved in `src/Combat/Main/func_02072e94.cpp` (~89):
`sprintf(arg0, data_020f0d0a, (char)arg3->unknown_12_4_, var4, var8, var9,
var7.unknown_0_)` using format `p_%c%03d%s%s.%s` at ARM9 `0x020f0d0a`. ARM9
`0x020e8834` contains `nsbmd` (default extension); `0x020f0d04` contains `nsbtx`
(used for texture contexts); `data_020e883c` contains the suffix mapping `bbdcc`;
the `arg2` branches add suffix/hat-hair offsets for appearance contexts and the
`itemId == 1000` branch applies `var1[0x56a]`. The native graphic number comes from
the same `GetItemGraphicNumber_020de234` function and the same record letter. The
menu (`d_`) and field (`p_`) archives hold the same letter/number naming family.

Results recomputed over all 944 equipment definitions:

- **892 / 944** equipment definitions map to **both** an existing
  `p_<letter><nnn>` member in `pack_lv5/chara_pc.gp2` and an existing
  `d_<letter><nnn>` member in `pack_lv5/chara_pd.gp2` (checking both `.nsbmd` and `.nsbtx`
  presence for each, because native code can request either extension).
- Those 892 definitions map to **711 distinct native model pairs**. **126 model
  pairs are shared by 2 or 3 equipment definitions** (maximum 3 definitions per
  pair). This is how the prior 233 "no dedicated model" equipment resolve: the
  graphic number points at a model already used by another equipment definition, so
  no separate own-number file is needed.
- **181 / 233** of the previous no-dedicated-model equipment resolve by the native
  field rule; **52 / 233** remain, all category **accessory**, whose record letter is
  `c` and which have no `p_c*`/`d_c*` member in either model archive.
- Named examples checked: `12170 -> p_m188/d_m188`, shared with `12188` and `12189`;
  `13021`, `13022`, `13023 -> p_b021/d_b021`; `13160`, `13178`, `13179 ->
  p_b178/d_b178`. Accessory IDs (for example `18000`, `18001`, etc. in the proof-pack
  accessory ranges) all use letter `c` with no `p_c`/`d_c` family.
- **All 234 tools** use record letter `i`; 232 have an icon (`d_i...spr`) and 0 have
  a `p_i`/`d_i` model family. Tools have no native described model family under the
  current rule; their metadata and icons remain available.

Fix size: small-to-medium in the semantic generator/equipment-item mapping: derive
the native model pair from the shared graphic word, preserve the existing
own-number/verified Rusty Sword and Rusty Shield links, add shared-model-group
evidence (`SharedModelGroup`/`SharedModelItemIds` are already in the metadata
contract), and leave accessories and tools without a model link. No model file
rename or fabricated asset is needed. Missing evidence: none for the 181 resolved
IDs; 52 accessories have no native model resource family; Jay must confirm that
shared native graphics is accepted as a model link for the previously "no dedicated
model" 181 and that 52 accessories + 234 tools keep no 3D preview.

## Questions for Jay

These change existing standing product rules or confidence/presentation policy, so
they are questions, not applied changes:

1. **Icon/model confidence rule:** may the 191 missing icon IDs (382 links) and 181
   previously no-dedicated-model equipment be linked from the native `+0x10` graphic
   word rule and exact archive-member presence? Today such links would be `inferred`
   rather than runtime-verified; the native function and naming strings are proved,
   but no runtime trace exists for each row.
2. **Tools and accessories:** confirm that the 52 accessories and 234 tools should
   stay with no 3D model preview (tools have icons; accessories have no `p_c`/`d_c`
   family). If a tool presentation is wanted, choose the presentation policy
   explicitly; no native tool model exists in the archives.
3. **Material R1:** may the `raw16:` early refusal be removed when the proved chain
   bank carries the **exact raw 16-byte** texture and palette pair (6 models / 7
   parts)? No ASCII conversion or alias would be added.
4. **Material R2:** may the static texture rotation extension be read and applied
   under the bounded flags/extension rule (1 model / 1 part, `S14M04E1`)?
5. **Material R3:** may the source archive's own AMBL bank chain be used when the
   manifest/declaration chain lacks the exact pair (2 models / 4 parts)? This
   broadens the strict chain selection only to the archive that actually contained
   the model.
6. **Preview NCGR mode-2 guard:** may preview/export render only NCER-referenced
   cells and stop requiring every 4-tile block to be fully covered (10 rows)? This
   relaxes the current strict full-tile-coverage guard.
7. **Native blank/flat layers:** may preview/export accept a native flat-fill layer
   (6 `luida_m_selback.bnsc` rows) and a native transparent NCER cell (1
   `obj_rri` row) as valid results, labelled as native blank/flat-fill rather than
   decoder failure?
8. **Multi-context packages:** for BNSC palette choice (91 rows), packed BNCG
   palette pairing (55 rows), and BNSC multiple fitting tilesets (50 rows), do you
   want (a) keep refusal until a caller/member index is proved, or (b) show all
   fitting native candidate contexts explicitly with labels and no default choice?
   For `windata3.bncg`, do you want the proved 13-tile-group bank-7 symbol context as
   a bounded preview, while keeping the full sheet refused?
9. **BNCG unreferenced tiles:** for 80 rows whose bound screens exist, may preview
   show a screen-bounded sheet with only bound-screen banks and leave unreferenced
   tiles marked/omitted, or should these stay refused?

## Completed

- Verified working tree and branch state, then rebased
  `work/agent1-equipment-item-naming-2026-12-26` onto `release/v1.0-integration`
  `dd89b9c4fd9ef05f950dad773cffbe4dc0e73303` (fast-forward, no force).
- Read the accepted proof pack and evidence documents on the Agent 4 worktree,
  including the 2026-12-27 fresh render audit.
- Parsed all nine USA item category tables from the ROM copy and checked the
  native `GetItemGraphicNumber_020de234` selection, icon format
  `/data/ani/d_%c%03d.spr`, field model format `p_%c%03d%s%s.%s`, ARM9 extension
  strings, and model/icon member presence across all 1,178 items.
- Read native decomp files for item fields, BGLayer/BNSC/BNCG/BNCL loading,
  OBJSpriteSet affine matrices, Script/BCFG headers and opcodes, and material
  references cited by the material evidence.
- Decoded all 126 BCFG files as native Script programs with zero errors and checked
  their headers/opcodes/clip records.
- Checked named package examples for all texture-refusal groups, including pixel and
  palette checks for the blank rows (`luida_m_selback.bnsc` tile 274 bank 2 and
  `obj_rri.NCER` cell 0 tiles).
- Wrote this report only; no product code, coverage ledger, exe or ROM-derived asset
  changed.

## Verified

- **Icons:** 1,176/1,178 item records map to existing `d_<letter><nnn>.spr` (995
  distinct files, 126 shared files); 382/384 missing links and 191/193 unique IDs
  resolve; only `d_i125.spr` and `d_i126.spr` are absent. Verified by actual sprite
  archive membership and native decomp rule; no UI was run.
- **Models:** 892/944 equipment map to existing `p_`+`d_` archive members and 711
  distinct model pairs; 181/233 previously no-model equipment resolve; 52 accessory
  letter-`c` records and 234 tool letter-`i` records have no model family. Verified
  by archive membership; no model preview was rendered in this task.
- **BCFG:** all 126 raw LZ10 files decode with native Script header `(7,128,24/28,4)`,
  `0x64` count 4 and four `0x66` clip records; 0 errors. Verified at decode level
  only; **no fresh product converted export was run**, so the 126 export passes are
  a static-trace expectation, not an observed product result.
- **Materials:** 9 models/12 parts covered by R1/R2/R3 per accepted evidence; 108
  models/171 parts remain pink. R1/R2/R3 were not implemented or re-rendered here.
- **Texture previews:** all 409 accepted refusal rows are categorized; 17 rows have
  native content proven by direct package decode but are refused by current
  blank/coverage guards; 392 lack full native selection/layout evidence. No preview
  GUI was opened and no images were generated here.

## Remaining

- 2 missing icon links: `22125 -> d_i125.spr`, `22126 -> d_i126.spr` (tool-only).
- 52 accessory equipment definitions have no `p_c`/`d_c` model family; 234 tools
  have no model family under the native naming rule.
- 108 models / 171 material parts remain pink: 25/58 chain absent, 29/52 names in
  other-area banks with different content, 53/60 distinct palette copies, 1/1
  missing palette `M12M0303`.
- 663 converted-export manifest rows (148 BNCG palette + 291 BNSC pairing + 224
  NCGR no grid) need a fresh export run and/or native pairing/geometry evidence.
- Texture preview: 392 rows still need native palette/tileset/cell/matrix proof;
  `windata3.bncg` has only bounded 13-group context; 17 rows need Jay's policy
  decision before acceptance; 80 BNCG unreferenced-tile rows and 1 flat/transparent
  decision groups are listed in the questions above.
- No product change from this report has been integrated or measured.

## Measurements

| Measure | Value | Source/check |
| --- | ---: | --- |
| Item records parsed | 1,178 (944 equipment + 234 tools) | USA `itemdt_{a,b,d,h,l,s,u,w,t}` on ROM copy |
| Item icon links resolved by native rule | 1,176 / 1,178 | exact `d_<letter><nnn>.spr` archive membership |
| Distinct item icon sprite files | 995; 126 shared by 2-3 items | archive membership |
| Missing icon links resolved | 382 / 384 (191 / 193 unique IDs) | 191 equipment IDs map to existing sprites |
| Missing icon links remaining | 2 links / 2 IDs (`22125`, `22126`) | `d_i125.spr`, `d_i126.spr` absent |
| Equipment model links resolved by native rule | 892 / 944 | `p_` in `chara_pc` + `d_` in `chara_pd` |
| Distinct equipment native model pairs | 711; 126 pairs shared by 2-3 definitions | native graphic word + archive membership |
| Previous no-dedicated-model equipment resolved | 181 / 233 | prior manifest set |
| Equipment still without model family | 52 (all accessories, letter `c`) | archive membership |
| Tools with no model family | 234 / 234 (letter `i`; 232 icons) | archive membership |
| Material exception parts/models | 183 / 117 | accepted proof pack/evidence |
| Material covered by R1+R2+R3 | 12 parts / 9 models | accepted material evidence |
| Material remaining pink | 171 parts / 108 models | accepted material evidence |
| Converted export refusals | 789 | accepted proof-pack join (not rerun here) |
| BCFG native decode pass | 126 / 126 | direct decode; product export not rerun |
| BCFG header tuples | 107 × `(7,128,24,4)`, 19 × `(7,128,28,4)` | direct decode |
| Preview refusal register | 409 = 402 original + 7 revoked blank | accepted proof pack/fresh audit |
| Preview rows with native content proved but policy-refused | 17 (10 mode-2 + 6 flat + 1 transparent) | direct package/pixel decode |
| Preview rows still missing full native selection/layout proof | 392 | register breakdown |

## Defects

- No new product code defect was introduced; this is a report-only change.
- The old converted-export manifest is stale for the 126 BCFG rows: the files decode
  correctly as native `Script`, while the Dec-18 manifest marked them as header
  variant refusals. A fresh export run is required to confirm the current product
  behavior.
- Product strict guards refuse 17 preview rows whose native content is real (mode-2
  cell rendering, native flat-fill `luida_m_selback.bnsc`, native transparent
  `obj_rri` cell 0). This is a standing-rule/policy gap, not a decoder error, and is
  left for Jay's decision.
- No test or build was run for this report-only branch.

## Integration

- Base: `release/v1.0-integration` `dd89b9c4fd9ef05f950dad773cffbe4dc0e73303`.
- Branch: `work/agent1-equipment-item-naming-2026-12-26`.
- This file is the only committed change in this report commit. No product source,
  test, coverage ledger, ROM binary, or other agent file was touched.
- No ROM-derived bytes or assets are included; all evidence is counts, names,
  offsets and hashes/summaries from read-only checks.

## Next action

1. Agent 1/product: if Jay accepts the native field rule, wire the item graphic
   word (`male/female/letter`) into the semantic generator for the 191 icon IDs and
   181 shared-model equipment definitions; keep the two absent tool sprites, 52
   accessories and 234 tools unresolved and retain the verified Rusty Sword/Rusty
   Shield links.
2. Run a fresh converted export on the current release to clear the 126 BCFG stale
   rows and re-measure the other 663 rows. Reuse the texture-area proof for any rows
   that remain.
3. After Jay's answers, implement material R1 first (small exact raw-name fix), then
   R2 (rotation extension), then R3 (source-archive chain). Keep the 108 models/171
   parts pink until new native evidence appears.
4. After policy decisions, implement the 17-row native presentation fixes and, if
   approved, labelled multi-context presentation / screen-bounded tiles. Otherwise
   keep those rows refused and continue caller/runtime research.
5. Research missing native selection evidence: BNSC palette and tileset caller
   choice (91 + 50 rows), packed BNCG palette selection (55 rows), `windata3`
   full-sheet palette, `tf.gp2` consumer/palette/layout, `obj_mm` runtime affine
   matrices, and `obj_loading` layout.

## Blockers

- **Jay decisions:** icon/model confidence rule; material R1/R2/R3 rule changes;
  mode-2 full-tile-coverage relaxation; native flat/transparent blank acceptance;
  multi-context presentation policy; BNCG unreferenced-tile policy; tools/accessories
  3D expectation.
- **Missing native evidence:** loader/member-index selection for BNSC palettes,
  multiple fitting tilesets and missing tileset companions; full-sheet palette for
  `windata3`; `tf.gp2` consumer/palette/layout; `obj_mm` runtime affine matrix;
  `obj_loading` cell layout; cross-area/identical-copy material resolution; missing
  palette `m01m01fir10_pl`.
- **Missing measurement:** fresh converted export run on the current release; fresh
  UI/asset preview after any accepted rule implementation. No runtime trace was
  collected for the 183 material parts, the 52 accessories, the 234 tools, or the
  `tf.gp2` NCGRs.
