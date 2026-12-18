# Agent 2 v1.0 completion: real-ROM coverage, refusals and limitations (2026-12-18)

Branch: `work/agent2`, started from `release/v1.0-integration` `6505c04`.

Commits:
- `86c0c71` adds Jay's ruling line to `docs/workbench/model-viewer-pink-textures-2026-12-18.md` (the remaining 183 pink materials / 117 models stay documented exceptions; no binding rule was relaxed).
- `0e15cf5` adds the BCFG package preview/panel, generic-inspector fallback for unmatched texture/sprite rows, the real-ROM probe and the manifest builder.
- This documentation/manifest commit adds the two canonical ledgers, the validation test and this evidence record.

Inventory: `universal-inventory.json`, 104,031 rows, SHA-256 `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee`.
ROM: `dqix.nds` (read-only; no ROM bytes are committed).
No exe was built; tag `v0.8` was not touched.

## Deliverables and hashes

| File | Rows | Bytes | SHA-256 |
|---|---:|---:|---|
| `docs/workbench/manifests/agent2-preview-manifest.csv` | 104,031 | 35,389,248 | `194daa23357e2f47d4c9da446ee10f4d352d229e18667fd657d05f99c80451f6` |
| `docs/workbench/manifests/agent2-converted-export-manifest.csv` | 104,031 | 38,691,588 | `f36fd1152f29209cff4e4646397ae3be6d0234475639d1eccdc70ae1dabafafd` |

Both files have one row per canonical inventory occurrence and use the columns and semantics from `docs/workbench/manifests/README.md` (on `work/agent3` `0972e27`; that README was not edited). `exe_sha256` is empty because no exe was built. `code_commit=0e15cf5`; `run_id=agent2-real-rom-2026-12-18`; existing carried-forward rows use `run_id=existing-2026-12-16`.

Validation: `tests/agent2/Test-DqixAgent2Manifests.ps1` passed both files (104,031 unique inventory IDs, exact path/family/SHA-256 match, pinned inventory SHA, allowed statuses, non-empty named reasons for every refused row, non-empty `output_sha256` and `verification_mode` for every export pass).

## What was measured on the real ROM

The probe (`tests/agent2/DqixAgent2CoverageProbe.cs`, runner `Invoke-DqixAgent2Coverage.ps1`) ran 62,009 canonical inventory rows against the real ROM using existing production decoders:

| Probe group | Rows | Preview pass | Preview refused | Export pass | Export refused |
|---|---:|---:|---:|---:|---:|
| Text (`DqixTextTable.Read` + `DqixTextActions.Export`) | 49,041 | 47,589 | 1,452 | 47,589 | 1,452 |
| Data tables (`DqixNAT` panel) | 303 | 289 | 14 | 289 | 14 |
| Effect tables | 107 | 107 | 0 | 107 | 0 |
| Screen layers | 38 | 38 | 0 | 38 | 0 |
| Sound defines | 4 | 3 | 1 | 3 | 1 |
| Script `.dat` | 13 | 13 | 0 | 13 | 0 |
| Unknown `.bats` | 504 | 504 | 0 | 504 | 0 |
| Loose BIN | 3 | 3 | 0 | 3 | 0 |
| BCFG texture members | 3,778 | 3,652 | 126 | 3,652 | 126 |
| Font preview (`DqixMesFont.Parse`) | 25 | 25 | 0 | 0 | 25 |
| Packages (`DqixPackage.Read` / `DqixContainerReader.Read`) | 8,193 | 8,189 | 4 | 0 | 8,193 |
| **Total probe rows** | **62,009** | **60,412** | **1,597** | **52,198** | **9,811** |

Existing verified real-ROM results were carried forward for rows outside the probe: full-row texture/sprite/collision/minimap/battle/event/script, model glTF, movie MP4, audio WAV, animation/cell/cell-animation gap manifests and full-row manifests. Existing preview passes were copied only where a real preview render exists; model first-frame, movie in-app preview, audio playback, map, package and font export are marked refused "not measured" rather than counted as passes.

## Per-family preview coverage

| Family | Rows | Pass | Refused | Main evidence / refusal |
|---|---:|---:|---:|---|
| animation | 15,065 | 15,046 | 19 | Existing verified sequence preview; 19 named decoder refusals |
| audio | 3 | 0 | 3 | Playback not measured per row; export is one complete sequence per archive |
| battle-action | 1,011 | 1,011 | 0 | Existing verified preview |
| cell | 138 | 128 | 10 | Existing verified preview; 10 named cell refusals |
| cell-animation | 108 | 108 | 0 | Existing verified preview |
| code | 42 | 0 | 42 | No viewer yet; generic inspector |
| collision | 1,178 | 1,178 | 0 | Existing verified preview |
| data-table | 303 | 289 | 14 | NAT panel real-ROM probe; 14 named layout refusals |
| effect-table | 107 | 107 | 0 | Real-ROM probe PNG/table preview |
| event-script | 736 | 736 | 0 | Existing verified preview |
| font | 25 | 25 | 0 | `DqixMesFont.Parse` + first-glyph preview probe |
| map | 667 | 0 | 667 | Not measured per row |
| minimap | 268 | 268 | 0 | Existing verified preview |
| minimap-manifest | 3 | 0 | 3 | No viewer yet |
| model | 8,822 | 0 | 8,822 | First-frame preview not claimed by glTF export |
| movie | 6 | 0 | 6 | In-app preview not measured per row |
| package | 8,193 | 8,189 | 4 | Real-ROM package/container preview; 4 named refusals |
| rom-region | 1 | 0 | 1 | No viewer yet |
| screen-layer | 38 | 38 | 0 | Real-ROM probe preview |
| script | 1,068 | 1,068 | 0 | 1,055 existing preview + 13 `.dat` probe preview |
| sound-defines | 4 | 3 | 1 | Real-ROM probe; 1 refusal |
| sprite | 1,526 | 1,526 | 0 | Existing verified preview |
| text | 49,041 | 47,589 | 1,452 | Real-ROM dialogue reader + UTF-8 JSON/CSV/TXT export |
| texture | 1,495 | 1,495 | 0 | Existing verified PNG preview |
| texture-member | 5,609 | 3,652 | 1,957 | 3,652 BCFG partial clip-list preview; 126 BCFG variant refusals; 1,831 other members refused |
| unknown | 1,111 | 507 | 604 | 504 `.bats` + 3 loose BIN pass; 604 named refusals |
| unreferenced | 7,463 | 0 | 7,463 | Not game assets; generic inspector fallback |
| **Total** | **104,031** | **82,963** | **21,068** | 0 failures (79.75% of all rows, 85.91% of non-unreferenced rows) |

## Per-family converted-export coverage

| Family | Rows | Pass | Refused | Main output / refusal |
|---|---:|---:|---:|---|
| animation | 15,065 | 15,046 | 19 | Existing sequence PNG/export evidence |
| audio | 3 | 3 | 0 | One complete WAV sequence per archive; 1,982 sequences are not all exported |
| battle-action | 1,011 | 1,011 | 0 | Existing verified export |
| cell | 138 | 128 | 10 | Existing verified frame export |
| cell-animation | 108 | 108 | 0 | Existing verified sequence export |
| code | 42 | 0 | 42 | No viewer yet |
| collision | 1,178 | 1,178 | 0 | Existing verified export |
| data-table | 303 | 289 | 14 | Real-ROM NAT table PNG/text export; 14 named refusals |
| effect-table | 107 | 107 | 0 | Real-ROM probe table export |
| event-script | 736 | 736 | 0 | Existing verified export |
| font | 25 | 0 | 25 | Existing glyph manifest (539 glyphs) not mapped to these 25 rows |
| map | 667 | 0 | 667 | Not measured per row |
| minimap | 268 | 268 | 0 | Existing verified export |
| minimap-manifest | 3 | 0 | 3 | No viewer yet |
| model | 8,822 | 8,821 | 1 | Existing glTF export; 1 missing member refusal |
| movie | 6 | 6 | 0 | Existing MP4 export |
| package | 8,193 | 0 | 8,193 | 4 preview refusals + 8,189 named "not measured" (raw member extraction only) |
| rom-region | 1 | 0 | 1 | No viewer yet |
| screen-layer | 38 | 38 | 0 | Real-ROM probe export |
| script | 1,068 | 1,068 | 0 | 1,055 existing + 13 `.dat` probe exports |
| sound-defines | 4 | 3 | 1 | Real-ROM probe; 1 refusal |
| sprite | 1,526 | 1,526 | 0 | Existing verified export |
| text | 49,041 | 47,589 | 1,452 | Real-ROM UTF-8 JSON/CSV/TXT export |
| texture | 1,495 | 1,495 | 0 | Existing verified PNG export |
| texture-member | 5,609 | 3,652 | 1,957 | 3,652 BCFG clip-name JSON/TSV partial exports; 126 variant + 1,831 other member refusals |
| unknown | 1,111 | 507 | 604 | 504 `.bats` + 3 loose BIN pass; 604 named refusals |
| unreferenced | 7,463 | 0 | 7,463 | Not game assets |
| **Total** | **104,031** | **83,579** | **20,452** | 0 failures (80.34% of all rows, 86.55% of non-unreferenced rows) |

Partial BCFG exports are counted as partial clip-list exports, not full animation-package support. Package preview is counted only as preview; no package converted export is claimed.

## Named refusal register

All refused rows in both manifests have a non-empty reason. The large named groups are:

| Refused rows (each manifest) | Family / scope | Named reason |
|---:|---|---|
| 7,463 | unreferenced | `Unknown entry: no viewer can be chosen for it.` |
| 8,822 preview | model | `not measured: model first-frame preview is not claimed by the glTF export; no GUI/exe build was run.` |
| 8,189 export | package | `not measured: package member extraction writes raw member files and no per-package converted export manifest exists in this pass; package preview passed.` |
| 667 preview / 667 export | map | `not measured: map preview/export has no per-row harness manifest in this pass.` |
| 690 / 408 / 370 / 224 / 139 | texture-member BNSC / BNCG / BNCL / NCGR / NCLR | Container member has no standalone canonical image in TEXTURE_LIBRARY; no product per-row preview/export exists; generic inspector opens metadata, bounded hex and raw export. |
| 126 | texture-member BCFG | `BCFG header clip count is outside the supported 1..256 range (unsupported BCFG script layout variant).` |
| 515 | unknown | `Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.` |
| 85 | unknown | Treasure-map `tdata` CountOffset `.bin` member has no yet-confirmed viewer; sections are mixed tables. |
| 4 | unknown (game-font) | `not measured: Game font bank preview/export has no per-row manifest in this pass.` |
| 3 preview | audio | `not measured: audio playback was not measured per row in this pass; one complete sequence per archive is recorded as WAV export.` |
| 6 preview | movie | `not measured: movie in-app preview has no per-row harness output in this pass; MP4 export is recorded separately.` |
| 25 export | font | `not measured: font converted export manifest is glyph-level and is not mapped to this MES occurrence row in this pass.` |
| 1 export | model | Member `s043??01.nsbmd` not found in `data\data\chara_sub\s043f01.chr` (existing glTF refusal). |
| 42 | code | `No viewer for code entries yet.` |
| 3 | minimap-manifest | `No viewer for minimap-manifest entries yet.` |
| 1 | rom-region | `No viewer for rom-region entries yet.` |
| 1 | sound-defines | `refused: no #def header.` |
| 2 package preview / export | GPC1 | `Expected a GPC1/GPC2 container.` (`ev99_liner.gp1`, `ev99_ship.gp1`) |
| 2 package preview / export | GPC2 | `A package with no members is not a package.` (`D06G0.gp2`, `X04P0.gp2`) |

Text refusals (1,452, preview and export identical):
- 794 `not a text table: record count N is outside 1..65536.` (504 DQIX-path text rows + 290 `.nat`-extension text-family rows, e.g. `str_err.gp2!str_err_es.nat`).
- 657 `Text string block offset N is outside the file.`
- 1 `Text table declares 1 string(s) but its block holds 2.`

Data-table refusals (14, preview and export identical):
- 5 `enchab_*.nat`: head count/text-size split does not apply and no stride 2..64 closes.
- 5 combined `itemdt_*.nat`: layout not proved; `DQIX-3DS` `tools/dqixitem.py parse_items` reads records at `0x20`, `Dragon-Quest-IX-Modern` `runtime/mapmarks.c icon_of` reads at `0x0C`; references disagree.
- 1 `itemdt_b_es.nat`: equipment names block holds 180 names for 183 entries; names are not applied.
- 1 `itemdt_def.nat`: raw layout `64N+100` closes but words at `+4` are not item IDs and no field map is proved.
- 1 `mons_info2.nat`: head count/text-size split does not apply; text starts at 32,301 of 32,588 B.
- 1 `verinfo.nat`: head count 27/text size 0 does not close at stride 2..64.

Animation/cell refusals (preview and export identical):
- 14 animation `BTA0: frame count.`; 5 animation `BTP0: no pattern tracks.`
- 5 cell `No cell frame is displayed: Static cell 0 has no objects, so the cell is empty (no NANR sequence in this package; no timing is claimed).`
- 5 cell `ShowCell refused: Object 2/3 is a affine object, which is not drawn.`

The existing gap manifest wraps the animation/cell messages in a PowerShell `Exception calling ...` prefix; the named reader messages are preserved above. This wrapper is an existing-format defect, not a decoder failure.

## Decoder and format limitations

- **BCFG (texture-member):** Reclassified as an animation-package script, not a texture. `DqixBcfgReader` decodes the two header words and clip-name table only. 3,652 rows pass the partial clip-list preview/export; 126 layout variants (header clip count outside 1..256, e.g. `fat:5340!7` starting `10 A0 00 00`) are refused. Timing, looping, frame transforms, opcodes and full animation playback are not decoded. This is a partial-reader limitation, not full BCFG animation support.
- **Other texture members (1,831):** BNSC 690, BNCG 408, BNCL 370, NCGR 224, NCLR 139 have no product per-row preview/converted export. They are members of containers with no standalone canonical image in TEXTURE_LIBRARY; generic inspector fallback opens metadata, bounded hex and raw export. Existing low-level readers/4bpp probes are not wired per row.
- **Text:** 47,589 DQIX text tables pass UTF-8 JSON/CSV/TXT preview/export. 1,162 DQIX-format rows and 290 `.nat`-extension rows in the text family are refused by the existing reader. The 290 `.nat` rows are NAT files outside the dialogue reader; separately, 303 data-table rows are measured by the NAT panel (289 pass, 14 refused; no ID overlap). No new text decoder was written.
- **Data-table:** 289/303 pass the existing NAT panel table preview/PNG export; 14 remain refused for unproved layouts or reference disagreement (see register). Combined `itemdt` record stride remains unresolved between the two reference repositories; partial parsing was not counted as support.
- **Audio:** Only one complete sequence per archive is exported as WAV (3/3 rows, 70,616,318 B total across `bgm.sdat`, `se_norm.sdat`, `se_btl.sdat`). The remaining 1,982 sequences and in-game playback are not covered. No new audio code.
- **Animation and cell animation:** 19 animation rows refuse because of BTA0 frame count / BTP0 pattern tracks. Cell has 10 refusals (5 empty static cell 0, 5 affine object 2/3). Existing rows with multiple sequences export only the first valid sequence (14 animation rows with 122 sequences; 14 cell-animation rows with 28 sequences remain partially represented). This pass did not close sequence-limit gaps.
- **Package:** Preview passes 8,189/8,193 via `DqixPackage.Read`/`DqixContainerReader.Read` (GPC1/GPC2/GPC/CountOffset); 2 GPC1 `.gp1` files are not GPC1/GPC2 members by the current reader and 2 GPC2 files have no members. Converted export is not measured per package because member extraction writes raw members only; no row-mapped converted-export manifest exists.
- **Model/glTF:** 8,821/8,822 glTF exports pass existing validation; 1 member-missing refusal. First-frame in-app preview remains unmeasured. glTF pass is not counted as preview or full material support; Jay's 183 pink materials / 117 models remain documented exceptions.
- **Movie/MP4:** 6/6 MP4 exports pass; in-app movie preview is not measured per row.
- **Map:** 667 rows have no per-row preview/export evidence in this pass; 3/667 existing map export samples are not full-family support.
- **Font:** 25/25 preview pass via `DqixMesFont.Parse` + first glyph render. Converted export remains glyph-level (539 glyphs) and is not mapped to the 25 occurrence rows.
- **Code, minimap-manifest, rom-region, unreferenced:** No specialized viewer; named generic-inspector/not-an-asset refusals. Generic inspector fallback provides metadata, bounded hex and raw export.
- **Incorrect classification found:** 290 `.nat` rows are in the canonical `text` family but are not DQIX text tables; the text probe refuses them with a named reason. BCFG 3,778 rows were legacy-classified as texture-member; they are scripts and are now routed to the BCFG panel. These classifications were not changed in the canonical inventory.

## Six-reference-repository check for BCFG

No new reader or decoder was written in this change; the existing `DqixBcfgReader` and its six-repo research were reused. The recorded commits and what was used/verified/unknown are:

| Repository | Commit | File / function | Use / status |
|---|---|---|---|
| ZevyaDev/dqix-decomp | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | `BCFG.h` (`AnimationRecord`, `SearchAnimationByName`, `GetAnimationRecord`); `Object3D.cpp` (`LoadType0AnimationPackageFromBCFGScript`) | Used to confirm BCFG is an animation-package script and clip-name table; header/clip names verified in reader. Timing/looping/opcode playback unknown. |
| DQIX/dqix-decomp | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | BCFG/object animation references from prior six-repo research | Cross-check only; no new code taken; full field layout not proved. |
| dqix-enhanced | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | BCFG/animation research references from prior docs | Cross-check only; not used for a new decoder; timing/looping unknown. |
| DQIX-3DS | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | `tools/dqixitem.py parse_items` (data-table layout, not BCFG) | Used as the conflicting reference for combined `itemdt` refusal; not a BCFG decoder. |
| DQ9Recompiled | `51dc7350d74e75c1ff252ae351fd226a90908842` | BCFG/animation research references from prior docs | Inspected; no verified BCFG timing/looping reader found; not used. |
| Dragon-Quest-IX-Modern | `052943b8ee519cea23e8d48d0baac214b489c8f3` | `runtime/mapmarks.c icon_of` (data-table layout, not BCFG) | Used as the conflicting reference for combined `itemdt` refusal; not a BCFG decoder. |

Existing research records are in `docs/workbench/ASSET-COVERAGE-PLAYER-ANIMATION-INVENTORY.md` and `docs/workbench/ASSET-COVERAGE-DECOMP-RESEARCH-2026-10-22.md`. No BCFG timing, looping or opcode format was found in the six repositories, so none is claimed.

## PNG / WAV / MP4 / glTF validation

- **PNG:** New probe PNG exports passed the probe's PNG load/reload and pixel-hash check (manifest `verification_mode=png-reload-pixel-hash`); existing texture/collision/battle/event/sprite/minimap/script/animation/cell/cell-animation/full-row exports carry their prior verified PNG evidence and hashes in the manifests.
- **WAV:** Existing 3/3 converted exports carry RIFF/WAVE framing and hash verification; only sequence 1 per archive is covered.
- **MP4:** Existing 6/6 exports carry MP4 container/frame verification and hashes.
- **glTF:** Existing 8,821/8,822 exports carry glTF JSON/accessor validation and hashes; 1 member-missing refusal.
- New probe rows that produce text/JSON/TSV/PNG outputs are hash-recorded in the export manifest; no partial output is promoted to full-family support.

## Reproducible commands

Probe groups (run from the worktree; `-OutDir` and `-TempRoot` are scratch paths, not committed):

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent2/Invoke-DqixAgent2Coverage.ps1 `
  -Inventory 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json' `
  -Rom 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds' `
  -OutDir "$env:TEMP\dqix-agent2-full" -TempRoot "$env:TEMP\dqix-agent2-tmp" `
  -Families 'data-table,effect-table,screen-layer,sound-defines,script-dat,loose-bin' -Tag small

powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent2/Invoke-DqixAgent2Coverage.ps1 `
  -Inventory 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json' `
  -Rom 'C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds' `
  -OutDir "$env:TEMP\dqix-agent2-full" -TempRoot "$env:TEMP\dqix-agent2-tmp" `
  -Families 'unknown-bats' -Tag bats
# Repeat with -Families 'package' -Tag package; -Families 'font' -Tag fontall;
# -Families 'texture-member-bcfg' -Start 0/950/1900/2850 -Limit 950/950/950/928 -Tag bcfg0..3;
# -Families 'text' -Start 0/6131/12262/18393/24524/30655/36786/42917 -Limit 6131/.../6124 -Tag text0..7
```

Text probe wall time was 577,647-811,151 ms per 6,131-row chunk (last chunk 603,135 ms for 6,124); BCFG chunks 71,141-114,486 ms each; packages 23,108 ms; unknown `.bats` 66,565 ms; small groups 69,548 ms.

Build manifests:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent2/Build-DqixAgent2Manifests.ps1 `
  -Inventory 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json' `
  -ProbeDir "$env:TEMP\dqix-agent2-full" -CodeCommit '0e15cf5' -RunId 'agent2-real-rom-2026-12-18'
```

Validate manifests:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests/agent2/Test-DqixAgent2Manifests.ps1
```

## Verification and unresolved integration checks

- Manifest structural validation: passed.
- Probe run: 62,009 real-ROM rows; 0 failures; all refusals named.
- No exe/GUI was built or run, as required. `DqixBcfgPreview`/`DqixBcfgPreviewPanel` and the probe compile through `CompileAll2.ps1`; the desktop wiring in `src/DqixDesktop/DqixTextureViewer.cs` (BCFG tab, `OpenBcfgRow`, generic-inspector fallback) was not compiled or visually tested.
- The Agent 3 canonical ledger generator (`ci/Build-DqixCoverageLedger.ps1` from `0972e27`) was attempted against these manifests. The first attempt stopped on the working Agent 1 raw manifest, which uses a different schema (`occurrence_id`/`export_result`, not `resource_id`/`status`); that input must be reconciled before a full canonical ledger run. A second attempt without the Agent 1 input did not finish within about 15 minutes of PowerShell processing and was stopped. Agent 2 manifest validation is therefore reported from `Test-DqixAgent2Manifests.ps1`, not from a completed canonical ledger run. This is an Agent 1/Agent 3 integration issue, not a row error in the Agent 2 manifests.
- Remaining gaps are the refused/unmeasured groups above; no coverage was inflated by counting partial exports (BCFG clip lists, one audio sequence per archive, first sequences only, package raw member extraction, font glyph-level output) as full support.
