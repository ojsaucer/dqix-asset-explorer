# Viewer frame previews and coverage closures, 2026-12-16

Branch `v1/10-viewer-frame-previews`, base `12c9003` (pushed on `v1/08-viewer-coverage-audit`;
remote `release/v1.0-integration` was still at `091ff12` when this branch started, so the
previous audit/fix commit is the base). Read-only workspace probes:
`C:/Users/johnn/Desktop/dqix-ws-nops2/a5bbe96f69256d97/b-7cba6c682658`. Inventory:
`C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json`
(104,031 rows). No exe was built or packaged. GUI panels were not opened; all proofs are headless
on real data and are labelled as full or sample.

## 1. AnimationsPage frame preview (15,065 animation rows; sample preview proof)

Changed `src/DqixDesktop/Shell/AnimationsPage.cs`:
- `Scan` now prefers `TEXTURE_EXPORT/assets` when present, then `UNPACKED`, then the workspace root.
  It enumerates only `.nsbca`, `.nsbta`, `.nsbtp`, `.nsbma`, skips reparse points, has a 30 s deadline
  and a raised cap of 20,000 files (`MaxClips`). Before this change the page scanned only
  `UNPACKED` and listed 0 clips on the reference workspace.
- Added `DqixAnimationFramePreview.Render(clipPath, frame, width, height)`:
  - skeletal `.nsbca` with a sibling `.nsbmd` (same stem first, then a single sibling model) renders
    a posed mesh through the existing `DqixModelPoseActions.RenderBitmap` path (`mode=posed-model`);
  - every other clip, and skeletal clips with no usable sibling model, draws the decoded channel
    values as a frame graph (`mode=channel-graph`) through `DqixAnimationClipActions.Load`. The
    channel graph is decoded values only, not a mesh or texture render.
- Added controls `AnimationFramePreview`, `AnimationFrameNumber`, `AnimationPreviewStatus` to the
  right panel above the clip text; frame stepping clamps to the decoded frame count and disposes
  the previous bitmap. Controls report: all 7 required names present, none missing.

Real-data probe (`a2-anim-preview-probe.ps1`, compiled with `CompileAll2.ps1` plus
`$DqixCompileExtras` = `Shell/DqixThemedSplit.cs`, `Shell/AnimationsPage.cs`):
- Extracted clip files found: **16,551** = 10,604 `.nsbca`, 2,552 `.nsbta`, 1,092 `.nsbtp`,
  2,303 `.nsbma`; 8,571 clips are in a directory that holds at least one `.nsbmd` (7,535 model
  directories), 7,980 are not.
- Rendered **5 representative real clips** (sample, not the full 15,065 inventory rows):
  | clip | kind | mode | frames | bitmap | SHA-256 (first 16) |
  | --- | --- | --- | ---: | --- | --- |
  | `eb0000.nsbca` + `eb0000.nsbmd` | nsbca | posed-model | 11 | 240x180 | `c70146bb9ad323b6` |
  | `attack1a.nsbca` (no sibling model) | nsbca | channel-graph, 57 ch | 19 | 240x180 | `115142658f02e6b1` |
  | `e001.nsbta` | nsbta | channel-graph, 10 ch | 89 | 240x180 | `642543ba0460ffce` |
  | `stand.nsbtp` | nsbtp | channel-graph, 2 ch | 18 | 240x180 | `603b1acbb1aa4f1e` |
  | `ev031600300.nsbma` | nsbma | channel-graph, 70 ch | 41 | 240x180 | `4c85dc4819f3ec48` |
- Honesty: the preview path is proved on 5 real clips across all four kinds and both modes. The
  full 15,065 animation rows were not frame-rendered; this is a sample, not 100% preview proof for
  the animation family.

## 2. Gameplay grid packaged text members (before/after)

Changed `DqixGameplayData.cs`:
- Added `DqixGameplayGrid.LoadWorkspaceAsync(directory, members, reader)`: reads the existing loose
  `str_*.bin` and `*.mes` files plus catalog members whose leaf ends in `.bin`, `.mes` or `.nat`,
  using the supplied member reader. Each package is opened once, a member is kept only when
  `DqixTextTable.Looks` and `DqixTextTable.Read` accept it, and `ShowRows(read, 0)` applies the
  existing 20,000-row display cap while the status line carries the total loaded count. `Cancel`
  still leaves the table unchanged.
- Added `DqixEventScriptPreview` (section 5) in the same file.

Real-data counts:
- Before (earlier `-GameplayProbe` on the same workspace): **110 tables, 6,451 rows**. Loose files in
  the build's `UNPACKED` directory alone: 14 `str_*.bin` + 0 `.mes`; the reference root holds
  multiple build/asset copies, which is why the loose scan found 110.
- After, headless package test (`a2-gp-text-probe.ps1`, same `DqixArchiveMemberActions.Members` +
  `DqixTextTable.Looks/Read` + `DqixGameplayData.FromTable` path): 1,806 archive files attempted,
  **1,681 readable NARC/GPC1/GPC2 containers** (125 other containers returned null and were not
  read by this reader), 63,285 members examined, **47,286 accepted text tables, 282,917 gameplay
  rows**, 0 refused tables. Wall time was 112 s on this workspace, so the worker load is slow and
  must show progress/cancel.
- Wiring status: the API exists and is proved headless, but the main window is owned by `v1/06`.
  Integration handoff: in `src/DqixDesktop/DqixTextureViewer.cs` replace
  `GameplayGrid.LoadDirectoryAsync(root)` (line 6331) with
  `GameplayGrid.LoadWorkspaceAsync(root, AllFilesCatalog.MemberIndexSnapshot(), DqixArchiveMemberActions.Members)`
  and also call it from `AllFilesCatalog.MemberIndexReady` (next to the TextBrowser hook at lines
  5294-5299). Until that lands, the Gameplay page in the app still shows only loose files.

## 3. Sprite wide-v4 refusals (closed by exact-source approval; real counts)

Real-data scan (`a2-sprite-probe.ps1`, `a2-sprite-pkg3.ps1`):
- Inventory sprite rows: **1,526** = 1,300 loose `UNPACKED` files + 159 extracted
  `TEXTURE_EXPORT/assets` files + 67 members inside three PAC containers (`def_icon.pac` 23,
  `spr_eq.pac` 38, `spr_jr.pac` 6).
- Workspace scan of all **1,459** `.spr` files (loose + extracted assets) through
  `DqixSpritePreview.Load(bytes, sha, DqixSpriteLayoutApproval.Approves(sha))`:
  **1,459 accepted, 0 refused**; **60** wide version-4 files accepted with approval (all
  256x192 frames, parts 256x128 + 256x64), 49 distinct hashes.
- Package member scan of all **226** inventory package rows (using `DqixArchiveView.Read`, which
  also reads PAC, and matching member name + inventory SHA): **226 accepted, 60 wide approved,
  0 refused**, 0 missing, 0 SHA mismatches. Union with the 1,300 loose files gives all 1,526
  inventory rows accepted.
- Check of the failure table (v1/24 cleanup): `docs/workbench/resource-failures.csv` has 37
  `SPRITE-LANGUAGE-ADMITTED-WIDE-V4` rows; **all 37/37 hashes are in
  `DqixSpriteLayoutApproval.ApprovedHashes`** (49 hashes cover 60 paths), and 0 are outside it.
  The old 37-refusal sentence no longer describes the code. On 2026-12-16 (v1/24) those 37 rows
  were changed to status `PASS` historical admitted entries with the approval reference in
  reason and evidence; their class, paths and hashes are kept, and 0 `FAIL` rows remain in the
  class. No v1/06 file was edited; the approval record covers them. Sprite PNG frame hashes were
  not separately rendered for all 60 in this probe; acceptance here is `DqixSpritePreview.Load`
  decoding proof.

## 4. Texture inventory join: 1,495 inventory rows vs 2,226 catalog rows

Per-row join is in `docs/workbench/texture-inventory-join-2026-12-16.csv` (1,495 rows, 311,540 bytes, SHA-256 `657729873a981baf3f7a8f22cebac7d774bba69c6bdfd49f31d8953d903a759a`). Join key: SHA-256 of the inventory row against `TEXTURE_EXPORT/files.csv` rows with extension `.nsbtx`. `catalog_decoded_ids` is now populated for 737 inventory rows (769 links to 734 derived rows).

Exact counts:
- Inventory category `texture`: **1,495 rows, 1,340 distinct SHA-256** (40 hashes repeat across 155 duplicate-content occurrences). Every inventory row matches at least one catalog source row by SHA-256.
- Catalog `.nsbtx` rows: **2,226 rows, 2,059 distinct SHA-256**:
  - **1,492 source rows** = 734 `compressed-expanded` (LZ10-wrapped source retained) + 758 `nitro-input` plain source files; 1,340 distinct SHA-256.
  - **734 derived rows** = `... > decoded.nsbtx` plain `nitro-input` rows with `Parent` = compressed source Id; 719 distinct SHA-256. Every compressed source has exactly one derived child.
- Exact join: **5,545 inventory-to-source row pairs; 1,492 distinct source rows matched; 0 unmatched inventory rows; 0 unmatched source rows; 0 derived rows without a source parent**. There are 189 inventory rows with 2 or more source matches. The 1,495 inventory rows vs 1,492 source rows is a 3-row difference at equal 1,340 distinct SHA-256; it is not only three duplicate-content occurrences (155 inventory rows are duplicate-content occurrences and 40 hashes repeat). The join CSV and manifest carry all pairs.
- 2,226 catalog rows are 1,492 source rows + 734 derived rows. They are not competing counts with the 1,495 inventory rows.

Per-row texture export manifest (v1/23): `docs/workbench/export-texture-full-manifest-2026-12-16.tsv` (1,495 data rows, 507,058 bytes, SHA-256 `0297b216b40cc205d0eaa3ecce123c580867a9114d66a4f520e4c6c98f0fea68`; tab-separated). Result: **1,495/1,495 inventory rows pass, 0 refused; row-sum 23,585 PNG, 29,155,522 bytes**. Row `sha256` is the SHA-256 of sorted UTF-8 lines `textureName<TAB>width<TAB>height<TAB>pngBytes<TAB>pngSHA256\n`; `width,height` are the first PNG dimensions for that bank. `export_kind` is `source` or `derived`; `export_file` is the workspace-relative path with `/`.

Catalog accounting from the same manifest: **1,492/1,492 source rows pass** (23,452 PNG, 28,995,513 B) + **734/734 derived rows pass** (22,694 PNG, 28,594,775 B) = **2,226/2,226 catalog rows pass, 0 refused, 46,146 PNG, 57,590,288 B**. This reproduces the 2026-12-11 catalog run. Unique decoded files: 1,340 (719 derived + 621 plain source), all pass, 22,843 PNG, 28,425,372 B, wall 219,027 ms with 8 threads; duplicate-content rows reuse the existing hash.

Method: existing `DqixNsbtx.Read` / `AttachMissing` and `DqixNsbmdExport.WritePng`; no new decoder. The 734 packed sources use the prepared workspace's existing derived `decoded.nsbtx` child row. Direct `AttachMissing` on packed source bytes fails before payload use (`TEX0 at 20 declares 1409286144 bytes, past 17269`), because existing code reads the packed bytes as `TEX0`. The derived row avoids that with no code change.

## 5. No-viewer family moved: event-script SB2 reader (736 rows)

Added `DqixEventScriptPreview` in `DqixGameplayData.cs` (runtime reader, no new file): parses the
SB2 header with the same bounds proved in `tests/readers/event/DqixEventScript.cs`, walks the
code region (shape A to `entry_offset`, shape B open-ended), and returns named refusal reasons,
shape, instruction/opcode/arg/string-reference counts and the first 64 instruction offsets. It
does not decode the entry layout or resolve string arguments; the preview text says so.

Real workspace probe (`a2-sb2-probe2.ps1`) across `data/data/{event,event_lv5,evspt_lv5,scenario,menu}`
including nested containers and loose `.stb` files:
- **736 `.stb` files found, 735 parsed, 1 refused** (0 archive read failures);
- shapes: 703 `code-then-entries`, 32 `code-open-ended`; **1,126,572 instructions**;
- the one refusal is `scenario/title_gyalel.stb`:
  `opcode 0x4b40 claims 76 arguments at 0xe22c` (the walk does not land on `entry_offset`).
- The 2026-12-11 run recorded 734 parsed + 2 refused because its path could not reach
  `inevent.pac!inevent.stb`; the workspace archive reader reaches the PAC member and parses it
  (735 + 1). Viewer/panel routing for this family is still a `v1/06` main-window handoff; this is a
  proved reader, not a claimed UI panel.

Update (v1/18-v1/19): `DqixEventScriptPreviewPanel` uses the proved three-word instruction shape and parses all 736 rows with 0 refused; `scenario/title_gyalel.stb` parses (21 instructions, 1 section). The 735/736 probe above is an earlier reader version and is superseded. Full-row export later passed 736/736 rows (735 distinct PNG SHA-256, 35,687,618 B); see `viewer-coverage-audit-2026-12-16.md` and `export-full-row-manifest-2026-12-16.tsv`.

No-viewer families still without a viewer after this branch (inventory rows): unknown 1,111,
script 1,068, battle-action 1,011, event-script 736 (reader added, panel not wired), data-table
303, effect-table 107, code 42, screen-layer 38, sound-defines 4, minimap-manifest 3, rom-region 1;
unreferenced 7,463 remains an inventory gap, not an asset family.

## Checks

- `CompileAll2.ps1`: exit 0, `compile ok`.
- `Test-DqixGameplayData.ps1`: exit 0, `PASS: 38 gameplay-data checks`.
- `Test-DqixWorkers.ps1`: exit 0, `PASS: 32 worker checks`.
- `Test-DqixModelAutoLoad.ps1`: exit 0, `PASS: 258 checks`.
- `Test-DqixSpritePreview.ps1`: **failed to start (exit 1)** because the worktree lacks
  `TEXTURE_LIBRARY_V2.work/context-refinement-20261012/research/Sprites.md`; no test assertion ran.
  A skipped/unrun test is not passed.
- AnimationsPage probe compiled `Shell/DqixThemedSplit.cs` and `Shell/AnimationsPage.cs` through
  `CompileAll2.ps1` extra paths: compile ok, controls present, 5 real clips rendered.
- Not run: full synthetic suite, full ROM-free gate, exe build/package, GUI window clicks or
  screenshots (per instruction).

## Defects / caveats

- `Test-DqixSpritePreview.ps1` needs a research file outside this worktree; it did not execute.
- Gameplay package text load is 112 s on the reference workspace and displays at most 20,000 rows
  per view (total loaded count is in the status line); main-window wiring and MemberIndexReady
  refresh are pending `v1/06`.
- AnimationsPage probe covers 5 real clips; 15,065 animation rows are not all frame-rendered, and
  clips in a directory with multiple models and no same-stem model fall back to the channel graph.
- Event-script preview/export parses 736/736 rows, 0 refused; `title_gyalel.stb` parses (21 instructions); the old 735/736 figure from the earlier reader is superseded.
- No visual GUI inspection was done, so layout/theming of the new Animations controls is unverified.
