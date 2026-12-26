# Agent 4 independent check: Agent 1 a31fb96 and Agent 3 f965e95 (2026-12-26)

Scope: verification only. No product code edited, no merge, no exe build. Workspace:
`C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`. Both commits
were exported with `git archive` to a temp folder and run headless there. Release head
checked for integration overlap: `06c2937`.

## Agent 1: a31fb96 (base 5f313d9)

- Ran Agent 1's own verifier from the export:
  `PASS: checks_passed=1014 checks_failed=0; attempted=415 before_converted=0 after_converted=13 after_refused=402; groups=11; mode2_packs=10 cells=345 before_cells_differ=335 before_pixels_differ=274376 after_cells_differ=0 after_pixels_differ=0 ref_rule_end_ok=10/10`.
- Independent source-byte check (own Python parser and rasterizer, separate from Agent 1 code and
  production C#), 4 of 13 conversions:
  - `fat:102!0!0` and `fat:102!0!4` (`cell_cm_fr.pac`, 2 NCGR/2 NCLR/2 NCER): my fit matrices
    re-derive unique perfect matching NCER-NCGR=1 and NCER-NCLR=1 and select the exact pairing in
    the evidence. Strict edge holds: 24/24 and 216/216 tiles, mapping 0x10, 4bpp. My per-cell
    pixel hashes equal the evidence independent hashes (6 and 25 cells), and production hashes
    equal independent hashes.
  - `fat:1404` (`obj_minimap`) and `fat:1447` (`tmap_field_obj`): loose same-directory exact-stem
    set has exactly 1 NCGR/1 NCLR/1 NCER; 209/209 and 48/48 tiles covered; 4bpp; my pixel hashes
    equal the evidence for 44 and 7 cells.
  - Member SHA-256 values match the manifest and evidence in all 4 rows.
- Independent pixel check for mode 2 (own renderer; unit=4 reference, unit=1 before), 3 of 10 rows:
  - `fat:1395!0!1`: 40 cells, before 39 cells / 14,249 pixels differ, after 0/0; combined hashes
    equal the evidence `168e00d4…`, `b073d0f3…`; coverage 300/320 (stays refused).
  - `fat:1395!3!1`: 40 cells, before 39 / 14,187, after 0/0; hashes `2204fb06…`, `941297d0…`; 296/316.
  - `fat:1430!0!2`: 29 cells, before 28 / 39,631, after 0/0; hashes `51189a35…`, `77cfb53c…`; 708/716.
  - All three have NCER mode 2 and NCGR mapping 0x200010. My total on 3 rows: 109 cells, 106
    cells / 68,067 pixels differ before, 0 after. This agrees with the report totals on these rows.
- Honest limits: the source diff changes only `src/DqixDesktop/Graphics/DqixNitroCell.cs` and
  `src/DqixDesktop/Export/DqixCovGapExports.cs`, and only adds a mapping-mode check and
  `tile * (1 << mode)` addressing. Full tile coverage is kept (the 10 mode-2 rows stay refused).
  No test file or existing check was changed; the other 3 files are new. No ASCII name guess, no
  pink fix, no naming change in the diff. Mode-2 pixels were checked headless only.

## Agent 3: f965e95 (base ca7d16e)

- `tests/agent3/Test-DqixUnpackedFileCount.ps1`: exit 0, `PASS unpacked file count proof checks=6`
  (6 of 6, including the real workspace at 7,521 files).
- `tests/agent3/Invoke-DqixLedgerSection8Proof.ps1`: exit 0, `PASS section8 proof checks=29
  preview_passes=94684 rejected=0`.
- My own incomplete-workspace run of `Verify-DqixUnpackedFileCount.ps1` (2 files on disk, inventory
  names 3, plus one non-workspace row that must be ignored): exit 1,
  `FAIL unpacked file count/set mismatch: expected=3 actual=2 missing=1 extra=0; evidence=inventory …; first_missing=data/sub/c.bin`.
  After adding the third file: exit 0, `PASS unpacked file count=3`.
- Preview count rule: the builder helper was called directly with manifest-pass rows for
  `blank_png` and `empty_geometry`. Both give `preview pass rejected: preview_state=… is not a render`
  and neither is in the render-state set (counted as a render = False). The five render states
  are still accepted.
- Honest limits: the builder diff only adds optional columns and the new lazy section 8 columns.
  The old `preview=yes` test is replaced by a render-state allow-list that excludes `blank_png`
  and `empty_geometry`; no check was removed or loosened. The committed ledger and manifests were
  not regenerated (as Agent 3 states). Headless only.

## Merge readiness (read-only check against 06c2937)

`git merge-tree --write-tree 06c2937 a31fb96` and `git merge-tree --write-tree 06c2937 f965e95`
both exit 0 (no conflicts). Note: `a31fb96` brings its base `5f313d9` files
(`docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md` and the two
`tests/agent1/*CoverageCapabilityEvidence*` scripts) which are not on `06c2937` today.

## Not checked

- Any visible screen or GUI path.
- Pipeline result for either branch.
- After-probe / after-ledger numbers (need Agent 2's fresh probe and Agent 3's rebuild).
- Tier: all results are headless only.
