# Prioritized Remaining Viewer Work - 2026-12-16 (head 24f2be7)

Branch `v1/17-viewer-export-audit`, audited head `24f2be7`. Feature freeze is in effect:
**do not start new family decoders**, do not do 2.0 re-import/editing, do not make unrelated architecture
changes, and do not edit v1/06-owned files (`DqixTextureViewer.cs`, `DqixAllFilesBrowser.cs`, `AllFilesPage.cs`).
The items below are existing-viewer consolidation, evidence completion, and wiring already-built panels.
Row counts are inventory rows out of 104,031.

## P0 - Existing viewers and already-built wiring (do first)

1. **Merge and wire pending event-script and battle-action panels (1,747 rows).**
   - Merge `v1/15-battle-action-viewer` (`55b4a59`, 1,011 rows) and `v1/16-event-script-viewer`
     (`7f1181c`, 736 rows) into integration (Master action; not this branch).
   - v1/06: add main-window panel hosting and All Files routes for `battle-action`, `event-script`.
   - Evidence to add after wiring: headless panel proof already exists (1,011/1,011 and 736/736);
     add a real GUI/route smoke test and document that both panels are preview-only (no export).
2. **Wire the packaged text-table reader already in `DqixGameplayData.cs` (47,286 tables/282,917 rows, 49,041 text rows).**
   - `DqixGameplayGrid.LoadWorkspaceAsync` is built and headless-proved (1,681 containers, 63,285 members,
     47,286 tables, 282,917 rows, 0 refused, ~112 s). Main window still calls `LoadDirectoryAsync`
     (`DqixTextureViewer.cs:6595`). v1/06 should switch the Gameplay tab/All Files member-ready path to
     `LoadWorkspaceAsync` with progress and cancel, then measure load memory/time on real data.
   - Add export proof for packaged tables (CSV/JSON readback) once loaded in the GUI.
3. **Route `DqixScriptPreviewPanel` for script and unknown `.bats` (1,068 + 1,111 rows).**
   - Panel exists in `DqixGameplayData.cs:969`; headless proof 1,055/1,068 parsed/1,055 bitmaps and
     504/504 `.bats` bitmaps. v1/06: main-window panel instantiation + All Files route for `script` and
     `unknown` `.bats`; keep 13 refused DAT and 607 raw unknown rows explicit.
   - Document preview-only (no export) and add a GUI route smoke test.
4. **Resolve font startup binding pin mismatch (25 rows, currently 3/25 proved).**
   - Current error: `The checkpoint binds no font package. The font stage receipt differs from its checkpoint pin.`
   - Fix the checkpoint/stage-fonts receipt pin for the prepared workspace or refresh the expected pin with evidence;
     re-run the Fonts tab startup binding and the 3/25 preview/export proof; then expand font coverage if rows decode.
   - Keep `DqixFontLibrary.Export` direct 3-glyph proof as regression evidence.

## P1 - Close evidence gaps and user-visible limits in existing viewers

5. **Sprite post-approval all-row export/hash pass (1,526 rows).**
   - Re-run all-row frame PNG export after wide-v4 approval; replace the conflicting old 4,592 PNG vs
     12-refused record with one current count/hash set; record the 60 wide rows explicitly.
   - Make `Test-DqixSpritePreview` self-contained (external `Sprites.md` dependency) if needed for repeatable gate.
6. **Animation preview/export proof completion (15,065 rows, 478 refused).**
   - Expand frame-preview proof beyond the 5 real clips (+1 fresh) to a documented family-wide or stratified
     real-data pass; record refused 478 and wrapper-only handling.
   - Clarify/cover export limit: AnimationsPage exports clip JSON only (3 real + 1 fresh verified), no image/video
     export from the preview. If a frame export is later approved it is a new feature, not part of this freeze.
7. **Map and collision evidence (667 map rows; 1,178 collision rows).**
   - Re-run real map geometry export with startup-bound area helper hashes on a scratch workspace and record
     hashes for the 3 documented maps; try a broader real sample only if setup allows.
   - Add per-file collision route smoke test and document that standalone collision export is absent
     (collision is exported only inside map geometry export).
8. **Movie and audio proof completion (6 movie rows; 3 audio rows).**
   - Movie: confirm meaningful in-app preview and MP4 export on all 6 MODS with the pinned FFmpeg
     (fresh sample passed decode exit 0); document the FFmpeg source-tree packaging gap.
   - Audio: prove full render/playback for the other 2 SDATs (currently 1/3 full); record output hashes and
     note the 17 unresolved bgm notes if still present.
9. **Text/data-table and gameplay evidence (49,041 text rows; 303 data-table rows).**
   - Re-run gameplay full CSV/JSON readback on a packaged-table set after wiring; record 795 text refusals and
     126 data-table refusals explicitly.
   - Decide whether the CLI text exporter (177/303 read, 126 refused) is enough as "Export only" for v1.0;
     do not start a new data-table framing decoder during freeze — only integrate if already implemented.
10. **Cell/cell-animation (138 + 108 rows) and texture-member (5,609 rows) evidence.**
    - Cell: run a broader family sample and document the NCER-only refusal (`jr_cell_sub_obj`: 0 NANR);
      preview-only, no export; do not add a new exporter in freeze without approval.
    - Texture-member: run family-wide preview/export evidence or explicitly classify/close as Unverified
      in the release notes; no new decoder work in freeze.
11. **Correct stale census proof and stale docs (not owned by this branch).**
    - Assign owner to update `DqixCensusRules.Proofs()`: remove stale `sequence` entry or make it consistent,
      update minimap/event-script/battle-action/sound-defines/script proof text, and keep "27 resource families"
      as the single term. Do not edit `DqixCensusRules.cs` from this audit branch.
    - Supersede stale archived docs and keep the matrix CSV as the routing test input
      (`Test-DqixAllFilesPage.ps1:1138` reads it; preserve columns `family,format,rows,status,viewer_host,evidence,gap`).

## P2 - No-viewer asset families (explicitly deferred during feature freeze)

12. **Do not start new decoders during freeze** for:
    - data-table 303 (Export only already; 126 refused; no integrated preview),
    - effect-table 107,
    - screen-layer 38,
    - sound-defines 4,
    - minimap-manifest 3.
    After freeze, prioritize by user value: data-table framing/preview integration first (already has 177/303 CLI read),
    then effect-table, screen-layer, sound-defines, minimap-manifest. Each needs a separate approved design and decoder
    scope; none is in this audit.

## P3 - Non-asset rows and manual verification

13. **Non-asset rows** (code 42, rom-region 1, unreferenced 7,463) stay raw/hex-only; document as not previewable
    game assets and do not count them as missing viewers in release messaging (but keep them in the 104,031 census).
14. **GUI visual verification session** (pending; not done in this audit): open each reachable viewer with real data and
    check: Text/Gameplay loose + packaged, Animations frame preview controls, Fonts after pin fix, Movies preview all 6,
    Maps minimap/collision area, Cell view, script/battle/event panels after v1/06 routing, and All Files open behavior.
    Record screen-level acceptance separately from headless evidence.

## Explicit non-goals for v1.0 freeze
- No new family decoders; no 2.0 re-import or editing; no unrelated architecture changes; no new runtime files or
  dependencies; no schema changes without design; no changes to `DqixTextureViewer.cs`, `DqixAllFilesBrowser.cs`,
  `AllFilesPage.cs` from this audit branch; no `accept:release`, no tag move, no exe build/package.
