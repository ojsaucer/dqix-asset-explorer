# Viewer Coverage Audit - 2026-12-16 (v1/17, audited head 24f2be7)

Audit branch: `v1/17-viewer-export-audit`, based on `gitlab-dqix/release/v1.0-integration` head `24f2be7`.
Audit date: 2026-12-16. All claims below are about that head unless a branch is named.
No product code was changed in this audit; deliverables are documentation only.
No GUI screen was viewed in this audit: preview evidence is headless API/log evidence, not a visual acceptance result.

## 1. Scope, terminology and method

One term is used throughout: **resource family**. The inventory has **27 resource families**
(27 distinct `ResourceCategory` values) and 104,031 rows. Every count and percent below names its
numerator and denominator.

Evidence base:
- Universal inventory: `C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json`,
  SHA-256 `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`, 104,031 rows.
- Real prepared workspace (read-only use): `C:/Users/johnn/Desktop/dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658`.
- Existing real-data logs and docs under `docs/workbench/` plus fresh probes run in this audit.
- Commands and outputs: `export-verification-2026-12-16.md`, `viewer-coverage-matrix-2026-12-16.csv`,
  `per-family-implementation-status-2026-12-16.md`, `missing-functionality-2026-12-16.md`,
  `prioritized-remaining-viewer-work-2026-12-16.md`.

Labels are used exactly as defined in the directive:
**Fully supported** (usable preview AND verified export), **Partially supported** (some function, important limits remain),
**Export only** (reliable extract without integrated preview), **Unsupported** (no functional preview or export),
**Unverified** (not enough test evidence). A parser alone is not full support.

## 2. Resource-family count reconciliation: 27, not 28

Decision: **27 resource families**. Evidence:
- The universal inventory has 27 distinct `ResourceCategory` values; their row counts sum to 104,031.
- `sequence` is not an inventory category: 0 rows have category `sequence`, 0 rows have `DetectedFormat`
  SSEQ/SSAR, and 0 files are named `.sseq`/`.ssar`. Audio sequences belong to the `audio` resource family (3 rows).
- `docs/workbench/viewer-coverage-matrix-2026-12-16.csv` has 27 resource families across 53 format rows, rows sum 104,031.
- `DqixCensusRules.Proofs()` has **28 entries**, including a stale `sequence` proof with `0, 0, 0` rows.
  Several proof strings there are also stale (minimap/event-script/battle-action/sound-defines/script).
  `DqixCensusRules.cs` is outside this audit's owned files and was not edited; correcting it is handed off.

Inventory-row distribution (all 27 resource families, denominator 104,031):
text 49,041; animation 15,065; model 8,822; package 8,193; unreferenced 7,463; texture-member 5,609;
sprite 1,526; texture 1,495; collision 1,178; unknown 1,111; script 1,068; battle-action 1,011;
event-script 736; map 667; data-table 303; minimap 268; cell 138; cell-animation 108; effect-table 107;
code 42; screen-layer 38; font 25; movie 6; sound-defines 4; audio 3; minimap-manifest 3; rom-region 1.

## 3. Classification of all 27 resource families

| Classification | Resource families | Rows | % of 104,031 census rows |
|---|---:|---:|---:|
| Fully supported | 1 | 1,495 | 1.437072% |
| Partially supported | 15 | 87,219 | 83.839432% |
| Export only | 1 | 303 | 0.291259% |
| Unsupported | 9 | 9,405 | 9.040574% |
| Unverified | 1 | 5,609 | 5.391662% |
| **Total** | **27** | **104,031** | **100.000000%** |

- **Fully supported (1,495 rows, 1 resource family):** texture.
- **Partially supported (87,219 rows, 15 resource families):** sprite 1,526; minimap 268; model 8,822;
  text 49,041; animation 15,065; package 8,193; collision 1,178; map 667; font 25; movie 6; audio 3;
  cell 138; cell-animation 108; script 1,068; unknown 1,111.
- **Export only (303 rows, 1 resource family):** data-table.
- **Unsupported (9,405 rows, 9 resource families):** battle-action 1,011; event-script 736; effect-table 107;
  screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463.
- **Unverified (5,609 rows, 1 resource family):** texture-member.

Important limits of this table:
- 104,031 is the census inventory size. It is **not** 104,031 fully supported assets: only 1,495 rows
  (texture) meet the Full supported test; 1 resource family.
- battle-action and event-script are Unsupported **at audited head 24f2be7**. Branches
  `v1/15-battle-action-viewer` (`55b4a59`) and `v1/16-event-script-viewer` (`7f1181c`) are pending merge
  and are not ancestors of `24f2be7`; their headless evidence is recorded but does not change the head classification.
- script and unknown have a built panel in `DqixGameplayData.cs` (`DqixScriptPreviewPanel`), but it is not
  reachable in the main window or All Files route; that is why they are Partially supported, not Fully supported.
- unreferenced (7,463) and non-asset rows (code 42, rom-region 1) are inventory rows, not previewable game assets.

## 4. Five separate coverage measures (never combined)

Each measure stands alone. No single percentage is derived by combining these measures.

### 4.1 Inventory coverage
- **104,031 / 104,031 rows = 100.000000%** of the universal inventory census rows.
- 27 / 27 resource families present in the census.
- Inventory SHA-256: `7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802`.
- This says only that every census row is recorded, not that it is supported.

### 4.2 Extraction coverage
- **104,031 / 104,031 census rows = 100.000000%** have reachable source bytes with SHA-256 verification.
- All 8,193 / 8,193 package containers opened; 89,044 package members accounted for.
- Extraction is a raw byte copy that preserves native asset identities/bytes; it is not converted preview/export.

### 4.3 Preview coverage (real-data evidence, not every row rendered)
- **Full-resource-family preview proof: 3 resource families / 3,289 rows = 3.161558% of 104,031 rows**
  (texture 1,495; sprite 1,526; minimap 268). "Full" here means a recorded family-wide run, not a GUI visual pass.
- **Sample/partial preview proof: 11 resource families / 83,246 rows = 80.020379% of 104,031 rows**
  (model 8,822; text 49,041; animation 15,065; package 8,193; collision 1,178; map 667; font 25;
  movie 6; audio 3; cell 138; cell-animation 108).
- **Reachable real-data preview evidence total: 14 resource families / 86,535 rows = 83.181936% of 104,031 rows.**
  This is family-presence evidence; it does not mean every row in those families was individually previewed.
- **Headless-only, not reachable in the main window: 2 resource families / 2,179 rows = 2.094568% of 104,031 rows**
  (script 1,068; unknown 1,111).
- **No preview evidence: 11 resource families / 15,317 rows = 14.723496% of 104,031 rows**
  (texture-member 5,609; data-table 303; battle-action 1,011; event-script 736; effect-table 107;
  screen-layer 38; sound-defines 4; minimap-manifest 3; code 42; rom-region 1; unreferenced 7,463).
- Check of construction: 3,289 + 83,246 + 2,179 + 15,317 = 104,031 rows (3 + 11 + 2 + 11 = 27 resource families).
- Non-gap view only (denominator 96,568 = 104,031 - 7,463 unreferenced rows): full-resource-family preview proof
  3,289 / 96,568 = 3.405890%; reachable preview evidence 86,535 / 96,568 = 89.610430%.
  These are still preview-only measures and do not claim full-row rendering.

### 4.4 Export coverage (converted/standard output, excluding raw extraction)
- **Full-resource-family verified converted export: 1 resource family / 1,495 rows = 1.437072% of 104,031 rows**
  (texture; catalog run 2,226/2,226 PNG, 46,146 files; full inventory join closed).
- **Sample/partial verified converted export: 11 resource families / 84,829 rows = 81.542040% of 104,031 rows**
  (sprite 1,526; model 8,822; animation 15,065; text 49,041; package 8,193; map 667; font 25;
  movie 6; audio 3; collision 1,178; data-table 303).
- **Any verified converted export evidence: 12 resource families / 86,324 rows = 82.979112% of 104,031 rows.**
- **No converted export evidence: 15 resource families / 17,707 rows = 17.020888% of 104,031 rows**
  (texture-member 5,609; minimap 268; cell 138; cell-animation 108; script 1,068; battle-action 1,011;
  event-script 736; unknown 1,111; effect-table 107; screen-layer 38; sound-defines 4; minimap-manifest 3;
  code 42; rom-region 1; unreferenced 7,463).
- data-table is classified Export only: the CLI text exporter read 177/303 data-table occurrences and refused 126;
  it is not an integrated preview.
- Raw package/member extraction is counted under extraction, not as a converted export.

### 4.5 Verification coverage (independent real-data check evidence)
- **Any real-data verification evidence: 17 resource families / 89,017 rows = 85.567763% of 104,031 rows**
  (texture 1,495; sprite 1,526; minimap 268; model 8,822; text 49,041; animation 15,065; package 8,193;
  collision 1,178; map 667; font 25; movie 6; audio 3; cell 138; cell-animation 108; script 1,068;
  unknown 1,111; data-table 303).
- **No independent verification evidence recorded: 10 resource families / 15,014 rows = 14.432237% of 104,031 rows.**
- Verification means a real-data independent check was recorded: SHA/byte equality, CSV/JSON readback,
  PNG decode, glTF parse, FFmpeg decode exit 0, collision validation, or ROM re-read. It is family-presence
  evidence, not a claim that all 89,017 rows were verified individually. For example, animation verified
  preview/export on a 5-clip sample (+1 fresh sample), not all 15,065 rows.
- Data-table verification belongs to the CLI exporter scope (303 occurrences walked; 177 read, 126 refused;
  6,245 ROM rows re-read matched); it is not GUI verification.

## 5. Per-resource-family summary (detail in per-family-implementation-status-2026-12-16.md)

| Resource family | Rows | Classification | Reachable in main window? | Preview summary | Export summary |
|---|---:|---|---|---|---|
| texture | 1,495 | Fully supported | Yes (Textures, All Files) | Decode BTX0/PNG; family-wide catalog run | PNG per texture; family-wide verified |
| sprite | 1,526 | Partially supported | Yes (Sprites, All Files) | Compose frames/clips; sample + v1/10 family-wide acceptance | PNG/frame export; all-row post-approval rerun missing |
| minimap | 268 | Partially supported | Yes (Maps, All Files) | OBG tile render 268/268 | No OBG export (gap) |
| model | 8,822 | Partially supported | Yes (Models, All Files) | 3D model/pose via own renderer + pinned helper; 6 refused | glTF/OBJ/JSON; 13,108/13,114 |
| text | 49,041 | Partially supported | Yes (Text, Gameplay loose); packaged reader unwired | Text tables + typed rows; 795 refused | CSV/JSON/text; gameplay readback |
| animation | 15,065 | Partially supported | Yes (Animations, Models) | Frame preview sample (5 real clips); 478 refused | Clip JSON (3 real + 1 fresh); no image/video export |
| package | 8,193 | Partially supported | Yes (Packages, All Files) | Member/archive listing; partial decode proof | Raw member/package bytes; fresh SHA match |
| collision | 1,178 | Partially supported | Yes (Maps 3D layer, All Files) | Validation + overlay PNG; 1,178/1,178 | No standalone export; collision only via map export |
| map | 667 | Partially supported | Yes (Maps 3D, All Files) | Area view sample 3 maps | Map OBJ/collision/JSON; 3/667 proved |
| font | 25 | Partially supported | Yes (Fonts, All Files opens Fonts) | Glyph mask preview; 3/25 proved; startup pin mismatch | Glyph PNG export; fresh direct 3-glyph export |
| movie | 6 | Partially supported | Yes (Movies, All Files) | MODS decode 6/6; in-app preview not tested all 6 | MP4 via pinned FFmpeg; fresh decode exit 0 |
| audio | 3 | Partially supported | Yes (Audio, All Files) | Playback/list; only 1/3 full/playback proven | WAV/MIDI/native; fresh bounded WAV/MIDI/sample |
| cell | 138 | Partially supported | Yes (Sprites cell view, All Files) | Cell compose; 3 banks/18 PNGs proved | No export (gap) |
| cell-animation | 108 | Partially supported | Yes (Sprites cell view, All Files) | 3 banks x 6 frames PNG hashes | No export (gap) |
| script | 1,068 | Partially supported | No (panel headless; All Files route none) | 1,055/1,068 parsed/bitmaps; 13 DAT refused | No export (gap) |
| unknown | 1,111 | Partially supported | No (504 `.bats` headless only; 607 no reader) | 504/504 bitmaps headless | No export (gap) |
| battle-action | 1,011 | Unsupported | No (branch v1/15 pending merge) | Branch headless 1,011/1,011; not at head | No export (gap) |
| event-script | 736 | Unsupported | No (branch v1/16 pending merge) | Base reader helper only; branch headless 736/736 | No export (gap) |
| data-table | 303 | Export only | No (CLI only) | No viewer | CLI CSV/JSON 177/303 read, 126 refused |
| texture-member | 5,609 | Unverified | Host exists (Textures) | No family-wide run | No family-wide proof |
| effect-table | 107 | Unsupported | No | None | None |
| screen-layer | 38 | Unsupported | No | None | None |
| sound-defines | 4 | Unsupported | No | None | None |
| minimap-manifest | 3 | Unsupported | No | None | None |
| code | 42 | Unsupported | No | None (non-game platform data) | None |
| rom-region | 1 | Unsupported | No | None (non-game data) | None |
| unreferenced | 7,463 | Unsupported | No | None (inventory gap) | None |

## 6. Recent viewer work reviewed - reachable vs. built-but-unreachable

- Animation frame preview: 16,551 clips enumerated in the clip finder; 5 representative real clips rendered
  (4 kinds, 2 modes), plus a fresh `eb0000.nsbca` posed-model frame PNG SHA-256 `c70146bb9ad323b6`.
  Sample evidence only; not all 15,065 animation inventory rows. Frame preview controls exist in
  `AnimationsPage.cs`; 478 animation files remain refused.
- Packaged text-table reader in `DqixGameplayData.cs`: `DqixGameplayGrid.LoadWorkspaceAsync` was probed
  headless: 1,681 containers, 63,285 members, 47,286 accepted text tables, 282,917 rows, 0 refused, ~112 s.
  **Not wired**: the main window calls `LoadDirectoryAsync` (`src/DqixDesktop/DqixTextureViewer.cs:6595` at audited head),
  not workspace loading from `DqixAllFilesCatalog.MemberIndexReady`. This is a v1/06 handoff item.
- Font MES preview: 3 of 25 font rows have preview/export evidence; fresh direct `DqixFontLibrary.Export`
  closed a 3-glyph export with local manifest pin `401c...`, but startup binding on the scratch workspace fails
  `The checkpoint binds no font package. The font stage receipt differs from its checkpoint pin.`
  The All Files router does open the Fonts tab for an MES font row, with a note that the Fonts panel lists
  glyph masks rather than MES metric rows.
- Movie: 6/6 MODS decoded to source frame count (7,996 frames, 656.833 s, 0 audio); fresh MP4 export
  for `to_be_conteinued_A.mods` (289,084 B, SHA `863c0b2dc9aae0b1`) decoded by pinned FFmpeg with exit 0.
  Meaningful in-app preview was not tested on all 6.
- Minimap: 268/268 OBG rows rendered, 0 failed, 261 distinct PNG SHA-256 hashes; routed to Maps in All Files
  at audited head (the old matrix gap text was stale). Preview only; no OBG export.
- Collision: `Test-DqixCollision` PASS 48 checks; 1,178/1,178 `.col2` validated, 109,122 triangles, 158,412 cells;
  hover PNG 13,103 B and view PNG 12,838 B; routed to Maps 3D area view at audited head. No standalone export.
- Cell and cell-animation: catalog 138/138 and 108/108 decoded; real probe proved 3 banks x 6 frames = 18 PNG
  hashes and refused one NCER-only package (`jr_cell_sub_obj`: 0 NANR); routed to Sprites cell view at audited
  head. No export.
- Script: real probe parsed 1,055/1,068 (BMDJ 755, BMMP 283, BMED 12, BPOS 5), 13 DAT refused, 18,395
  instructions, 1,055 table bitmaps. `DqixScriptPreviewPanel` exists in `DqixGameplayData.cs` but has no
  main-window route; All Files still returns no viewer for `script`.
- Battle-action: branch `v1/15-battle-action-viewer` (`55b4a59`) is not in the audited head. Its headless
  proof: 1,011/1,011 parsed, 0 refused, 117,236 records, 1,949 sections, 1,011 bitmaps, 997 distinct hashes,
  14 duplicate pairs. Pending merge; no export.
- Event-script: branch `v1/16-event-script-viewer` (`7f1181c`) is not in the audited head. Base only has
  `DqixEventScriptPreview` reader helper. Branch headless proof: 736/736 parsed, 0 refused, 646,542 instructions,
  17,382/17,382 strings, 736 bitmaps, 735 distinct hashes. Pending merge; no export.

Built-but-unreachable panels / wiring handoff to v1/06:
1. `DqixScriptPreviewPanel` (`DqixGameplayData.cs:969`) for script and unknown `.bats`; All Files route returns none.
2. `DqixGameplayGrid.LoadWorkspaceAsync` packaged text reader (`DqixGameplayData.cs:161`); not called by the main window.
3. `DqixBattleActionPreviewPanel` on pending branch `v1/15` (`55b4a59`); merge then route.
4. `DqixEventScriptPreviewPanel` on pending branch `v1/16` (`7f1181c`); merge then route.
5. `DqixEventScriptPreview` on the audited head is a reader helper only, not a panel.

Viewers that cannot export what they show (gaps): minimap, cell, cell-animation, script, unknown,
collision (standalone), and the pending battle-action/event-script panels (no export on branches either).
Map export exists but only 3/667 rows have real export proof. Animation frame preview shows rendered frames
while AnimationsPage export is clip JSON only (no image/video export from that panel).

## 7. Remaining no-viewer resource families and prioritized work

Remaining no-viewer rows (no functional viewer at audited head):
- Asset families: data-table 303 (Export only via CLI; no integrated viewer); effect-table 107;
  screen-layer 38; sound-defines 4; minimap-manifest 3. Subtotal 455 rows.
- Non-asset rows: code 42; rom-region 1; unreferenced 7,463. Subtotal 7,506 rows.
- Total: **7,961 / 104,031 census rows = 7.652527%** (455 asset rows + 7,506 non-asset rows).
  Against the 96,568 non-gap denominator: 8.243932%. Excluding unreferenced inventory gaps: 498 / 96,568 = 0.515683%.

Not counted in that no-viewer total because a viewer exists but is not reachable or not yet merged:
script 1,068 (headless panel), unknown 1,111 (504 headless `.bats` + 607 raw), battle-action 1,011 (pending branch),
event-script 736 (pending branch), plus texture-member 5,609 (host exists, unverified).

Prioritized remaining viewer work is in `prioritized-remaining-viewer-work-2026-12-16.md`.
Feature freeze is respected: no new family decoder (effect-table, screen-layer, sound-defines,
minimap-manifest, data-table framing, unknown raw bins, etc.) was started in this audit.

## 8. External dependencies (detail in missing-functionality-2026-12-16.md)

- **FFmpeg 4.4+** (pinned 139,274,240 B, SHA-256 `6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d`):
  required by movie preview and movie MP4 export. Runtime copy in the prepared workspace is
  `Runtime/tools/ffmpeg.exe`; source repo `tools/ffmpeg/` has only LICENSE/README, so a fresh source build
  needs the pinned binary supplied. Fresh probe used the workspace copy and decoded its output with exit 0.
- **Apicula build 3d4e91e** (pinned SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`):
  required helper for model preview/area map load (`DqixAreaScenes.Load` startup binding); present in prepared
  workspace `Runtime/tools/apicula-latest-windows/apicula.exe`. The glTF export path wrote its own glTF in the
  fresh probe. No libMobiclip was found in the tree or runtime; FFmpeg is the movie decoder.
- **Blender 5.3.1**: external consumer only. It imported 5 recorded glTF files; it is not a runtime dependency
  of DQIX Asset Explorer.
- **Windows / .NET Framework / Windows PowerShell 5.1**: runtime/test platform; audio playback is Windows-dependent.
- **User ROM**: required input; no ROM is shipped.

## 9. Known evidence gaps and stale artifacts

- No GUI screen was opened or visually reviewed. All preview evidence is headless output/log evidence.
- Fresh map export probe was blocked on the scratch workspace by startup-bound area helper hashes
  (`Area helpers must be startup-bound: DqixAreaScenes.cs`); the documented 3-map real export record is cited
  instead of a fresh run. This is a probe/setup limit, not evidence that the product map export is broken.
- Fresh startup font binding on the reference workspace fails with a checkpoint stage-fonts receipt/pin mismatch;
  direct library export succeeded with the workspace's actual manifest hash. The pin mismatch is a real open defect
  for that workspace state and is listed in remaining defects.
- `texture-member` has no family-wide run; it remains Unverified and is not counted as supported.
- Old docs (`feature-status.md`, `completion-status.md`, old top lines of `per-resource-capability.md`,
  `viewer-frame-previews-2026-12-16.md` lines before the fresh-seed notes) are stale where they disagree with this audit;
  the matrix CSV and this audit supersede their top-line counts.
- `DqixCensusRules.Proofs()` stale `sequence` entry and stale proof text are known and not edited here.
