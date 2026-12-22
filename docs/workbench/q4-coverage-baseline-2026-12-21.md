# Q4 Part A and B: Coverage baseline and ranked gaps (2026-12-21)

Agent 4, branch `work/q4-coverage-acceptance` (from `d740c2c`). Scope: refresh the
canonical asset coverage ledger against the accepted workspace, reconcile the counts,
measure preview and converted-export coverage, verify raw-export coverage, and rank
the remaining usable gaps. Part C is separate:
`docs/workbench/q4-windows-acceptance-2026-12-21-agent4.md` (partial, not finished).

Method: I recomputed every figure below from the committed `docs/workbench/coverage-ledger.csv`
and the three evidence manifests with an independent script, and I re-ran
`ci/Build-DqixCoverageLedger.ps1` against the recorded inventory and evidence root (section 3).
I did not run a new ROM preparation, a new preview pass or a new converted-export pass.
No GUI check was run for this part. PC load was not idle (another asset-explorer window was
open); no timing here is a speed measurement.

## 1. Inputs (read-only)

| Input | Size | SHA-256 |
| --- | --- | --- |
| ROM `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds` | 268,435,456 B | `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32` |
| Inventory `...\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json` | 71,842,366 B | `8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee` |
| Raw export manifest (Agent 1) `docs/workbench/agent1-raw-export-2026-12-18/universal-raw-export-manifest-2026-12-18.csv` | 96,568 rows | `5a8cd6251967de7a7269d6b6aa1b6e307def60694465ac782526c594680b5534` |
| Preview manifest (Agent 2) `docs/workbench/manifests/agent2-preview-manifest.csv` | 104,031 rows | `194daa23357e2f47d4c9da446ee10f4d352d229e18667fd657d05f99c80451f6` |
| Converted-export manifest (Agent 2) `docs/workbench/manifests/agent2-converted-export-manifest.csv` | 104,031 rows | `f36fd1152f29209cff4e4646397ae3be6d0234475639d1eccdc70ae1dabafafd` |

Accepted workspace: `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f`
(ROM scope `a5bbe96f69256d97`, generation `b-0cf8eb52468f`). It was not passed to any exe
and not written. Headless runs used a copy on `J:` (see the Part C report).

Recorded workspace facts (from stage receipts and `startup-validation.log`, read only):

- Extraction stage was reused (7,521 files in `UNPACKED`); texture stages were executed
  (textures 77,036 files; 2d 13,337; candidates 23,529); fonts 540; symbols 120.
- `startup-validation.log`: CanonicalAssets 16,026; Occurrences 21,042; SpriteSources
  1,478; MapSources 268; FontEntries 539; SymbolEntries 53.
- Store counts below come from the 2026-12-21 fresh-rebuild record
  (`docs/workbench/database-integrity-2026-12-19/real-rom-validation-2026-12-21.md`):
  textures 7,481 + 2d 14,844 + candidates 1,997 + library 21,042 = **45,364 resources**,
  all four stages executed. They were not recounted from the accepted workspace here.

## 2. Reconciliation of the universal inventory

| Measure | Count |
| --- | --- |
| Resource occurrences (rows) | 104,031 |
| By layer | rom 7,516; member 89,044; region 8; gap 7,463 |
| In-scope (non-gap) rows | 96,568 |
| Unique content hashes, all rows | 55,471 |
| Unique content hashes, non-gap rows | 55,295 |
| Duplicate occurrences | 48,560 rows in 7,499 groups; 90,351,054 B of repeated bytes |
| Rows that are in a duplicate group | 56,059 |
| Containers opened / refused | 8,193 opened, 0 refused (NARC 6,049; GPC2 1,671; PAC 466; CountOffset 5; GPC1 2) |
| Nesting depth | 0: 14,987; 1: 78,824; 2: 4,192; 3: 6,028 (max depth 3) |
| Unknown family | 8,574 = 7,463 unreferenced gap rows + 1,111 non-gap rows |
| Classification (all rows) | identified 34,650; probable 60,807; unknown 8,574 |
| Non-gap unknown rows | 1,111: 515 unknown/unknown, 85 tdata CountOffset, 504 `.bats` (LZ10), 4 game font bank, 3 loose BIN |
| Workspace check | 7,521 matched, 0 mismatched; RefusedEntries 296 |

"The `.bats` 504" are the wrapper-only rows that carry raw export and generic inspection.

## 3. Canonical ledger regeneration

Command (background, default output paths into this worktree):

```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File ci/Build-DqixCoverageLedger.ps1 `
  -InventoryPath C:/Users/johnn/Desktop/v1-acceptance/a2-reconciliation-2026-12-15/inv-run1/universal-inventory.json `
  -EvidenceRoot C:/Users/johnn/Desktop/v1-acceptance
```

A first attempt with `-TimingsCsvPath` pointed at `J:` failed after about 19 minutes with
`COVERAGE LEDGER FAILED: source file is missing: J:/q4-coverage/out/coverage-timings.csv`:
`coverage-timings.csv` is a read-only input source and must not be overridden. The
second run used the defaults.

Result: **PASS**, exit 0, elapsed 1,149,713 ms (19.16 min, 19:00:58-19:20:09 MST; PC not idle, another asset-explorer window open; not a speed measurement).

- Ledger: 43,234,616 B, 104,031 data rows (+ header = 104,032 lines), SHA-256
  `e615fa022f70584f75d62eb200a902d2b8f6ebeeac82624829501eb460be0479` - byte-identical to
  the committed ledger. All coverage figures in section 4 are unchanged.
- Summary JSON and summary Markdown were rewritten. The diff is only the spelling of
  recorded input paths (forward slashes from the command line instead of
  `%USERPROFILE%...`) and the derived summary SHA-256. No coverage number changed.
- `coverage-timings.csv` was not changed (SHA-256
  `49ea487e3f445209121e6cc204dfcd6e13deedf9c0a9cba47b364295a94faf8a`).
- Verifier `tests/coverage/Verify-DqixCoverageLedger.ps1`: **PASS**, exit 0, 68,339 ms
  (19:20:19-19:21:29 MST), `rows=104031 non_gap=96568 ledger_sha256=e615fa02...e0479`,
  duplicate and classification accounting PASS, all capability lines match.
- Route accounting: specialized viewer 95,922; generic inspector 646; no panel 7,463
  (all gap rows); non-gap specialized viewer 95,922 + generic inspector 646 = 96,568.
- Input paths in the summary are `C:/Users/johnn/...` because of the command above; the
  earlier committed summary used `%USERPROFILE%` and backslashes.

## 4. Coverage against the ledger

The ledger is the authority. The manifest checks agree with it except for the 3 gap rows
noted below.

### Raw export

| Measure | All rows | Non-gap rows |
| --- | --- | --- |
| `raw_export = yes` | 96,571 | 96,568 / 96,568 (100%) |
| `raw_export_hash_match = yes` | 96,571 | 96,568 |
| `hash_verification = yes` | 96,571 | 96,568 |
| `raw_export = not_measured` | 7,460 | 0 |

- The raw manifest has 96,568 rows, all unique, all PASS, 0 failures, 0 missing. Its
  SHA-256 and byte counts equal the inventory for every row. Its IDs equal the exact
  non-gap set.
- The 3 extra ledger rows with `raw_export = yes` are unreferenced gap rows
  (`gap:0x00000200`, `gap:0x04D539FC`, `gap:0x04F3B3FC`) covered by the older-exe receipt.
  They are not in the raw manifest. This is the only ledger/manifest difference (3 rows);
  it is explained and unchanged from the previous baseline.
- Fresh disk re-hash of all 96,568 raw files was not repeated in this turn. Agent 1's
  manifest records it (2026-12-18). The per-row inventory hash check stays required.

### Preview coverage

| Measure | Count | Percent |
| --- | --- | --- |
| `preview = yes`, all rows | 82,963 | 79.748344% of 104,031 |
| `preview = yes`, non-gap | 82,963 / 96,568 | 85.911482% |
| Unique non-gap contents with a preview | 43,897 / 55,295 | 79.386925% |
| `preview = no`, non-gap | 13,605 | 9,502 are "not measured"; 4,103 are refusals or no viewer |
| `preview_family_run = yes` (supplementary) | 3,428 | - |

Preview manifest check: 104,031 rows, 82,963 pass (all scope `full_row`, pin and hash
match), 21,068 refused and each has a reason, 0 mismatches with the ledger.

### Converted-export coverage

| Measure | Count | Percent |
| --- | --- | --- |
| `converted_export = yes`, all rows | 83,579 | 80.340475% of 104,031 |
| `converted_export = yes`, non-gap | 83,579 / 96,568 | 86.549375% |
| Unique non-gap contents with converted export | 44,984 / 55,295 | 81.352744% |
| `converted_export = no`, non-gap | 12,989 | 8,885 are "not measured"; 4,104 are refusals or no viewer |

Converted manifest check: 104,031 rows, 83,579 pass (output SHA-256 and byte counts
present), 20,452 refused with a reason, 0 mismatches with the ledger.

Other ledger columns: `failure = yes` 29,655 (22,192 non-gap, 74,376 not_applicable);
`gui_verification` is `not_verified` for all 104,031 rows. A skipped check is not a pass;
no GUI verification is claimed here.

## 5. Usability gaps by family (non-gap rows)

Source: `docs/workbench/q4-coverage-gap-by-family-format-2026-12-21.csv` and
`docs/workbench/q4-coverage-gap-reasons-2026-12-21.csv` (reasons grouped; 578 reason rows).

| Family | Non-gap rows | Raw yes | Preview yes | Preview gap | Converted yes | Converted gap |
| --- | --- | --- | --- | --- | --- | --- |
| text | 49,041 | 49,041 | 47,589 | 1,452 | 47,589 | 1,452 |
| animation | 15,065 | 15,065 | 15,046 | 19 | 15,046 | 19 |
| model | 8,822 | 8,822 | 0 | 8,822 | 8,821 | 1 |
| package | 8,193 | 8,193 | 8,189 | 4 | 0 | 8,193 |
| texture-member | 5,609 | 5,609 | 3,652 | 1,957 | 3,652 | 1,957 |
| sprite | 1,526 | 1,526 | 1,526 | 0 | 1,526 | 0 |
| texture | 1,495 | 1,495 | 1,495 | 0 | 1,495 | 0 |
| collision | 1,178 | 1,178 | 1,178 | 0 | 1,178 | 0 |
| unknown (non-gap) | 1,111 | 1,111 | 507 | 604 | 507 | 604 |
| script | 1,068 | 1,068 | 1,068 | 0 | 1,068 | 0 |
| battle-action | 1,011 | 1,011 | 1,011 | 0 | 1,011 | 0 |
| event-script | 736 | 736 | 736 | 0 | 736 | 0 |
| map | 667 | 667 | 0 | 667 | 0 | 667 |
| data-table | 303 | 303 | 289 | 14 | 289 | 14 |
| minimap | 268 | 268 | 268 | 0 | 268 | 0 |
| cell | 138 | 138 | 128 | 10 | 128 | 10 |
| cell-animation | 108 | 108 | 108 | 0 | 108 | 0 |
| effect-table | 107 | 107 | 107 | 0 | 107 | 0 |
| code | 42 | 42 | 0 | 42 | 0 | 42 |
| screen-layer | 38 | 38 | 38 | 0 | 38 | 0 |
| font | 25 | 25 | 25 | 0 | 0 | 25 |
| movie | 6 | 6 | 0 | 6 | 6 | 0 |
| sound-defines | 4 | 4 | 3 | 1 | 3 | 1 |
| audio | 3 | 3 | 0 | 3 | 3 | 0 |
| minimap-manifest | 3 | 3 | 0 | 3 | 0 | 3 |
| rom-region | 1 | 1 | 0 | 1 | 0 | 1 |
| **Total (non-gap)** | **96,568** | **96,568** | **82,963** | **13,605** | **83,579** | **12,989** |

Unreferenced gap rows (7,463) have their own ledger rows and are not part of the non-gap
totals. The 3 rows with raw export included above in section 4 are the only gap rows with
evidence.

### Gap reasons (largest groups)

| Family / format | Rows | Kind | Reason |
| --- | --- | --- | --- |
| model BMD0 | 8,822 | preview | not measured: model first-frame preview is not claimed by the glTF export; no GUI/exe build was run. Converted: 8,821 pass, 1 refusal. |
| package (all) | 8,193 | converted | not measured for 8,189 (NARC 6,049, GPC2 1,669, PAC 466, CountOffset 5); 4 refused (2 empty GPC2, 2 GPC1). Preview: 8,189 pass, 4 refused. |
| texture-member | 1,957 | preview + converted | no standalone canonical image in TEXTURE_LIBRARY for 1,831 (BNSC 690, BNCG 408, BNCL 370, NCGR 224, NCLR 139); BCFG header clip count outside 1..256 for 126. |
| text DQIX-text-table | 1,162 | preview + converted | string block offset outside the file (636 + 16 + 5 rows), record count outside 1..65536 (502 rows), small remainder. |
| text NAT | 290 | preview + converted | record count outside 1..65536 / not a DQIX text table; many rows are not DQIX text tables. |
| map BMBL | 667 | preview + converted | not measured: no per-row map harness manifest in this pass. |
| unknown | 604 | preview + converted | 515 "Unknown entry ... generic inspector...", 85 tdata CountOffset, 4 game font bank (not measured). |
| code | 42 | preview + converted | "No viewer for code entries yet." (overlay 35, NDS-header 1, FNT-table 1, FAT-table 1, ARM9 image 1, ARM7 image 1, etc.). |
| animation | 19 | preview + converted | BTA0 "frame count" 14; BTP0 "no pattern tracks" 5. |
| data-table NAT | 14 | preview + converted | layout not proved (itemdt / names block / stride). |
| cell RECN | 10 | preview + converted | affine object not drawn 5; empty static cell 5. |
| movie MODS | 6 | preview | not measured: movie in-app preview has no per-row harness output; MP4 export is recorded separately (converted 6 pass). |
| audio SDAT | 3 | preview | not measured: audio playback not measured per row; one sequence per archive as WAV export (converted 3 pass). |
| minimap-manifest | 3 | preview + converted | "No viewer for minimap-manifest entries yet." |
| font MES | 25 | converted | not measured: manifest is glyph-level and not mapped to this MES occurrence row. |
| sound-defines SADL | 1 | preview + converted | "refused: no #def header." |
| rom-region banner | 1 | preview + converted | "No viewer for rom-region entries yet." |
| model BMD0 | 1 | converted | member `s043??01.nsbmd` not found in `data\data\chara_sub\s043f01.chr` (row `fat:1965!0`). |

## 6. Part B: ranked remaining gaps

Ranking rule: resources with verified raw export and a missing useful preview or
converted export, ordered by user benefit, number of affected rows and implementation
cost. "Rows" are non-gap occurrences.

| Rank | Gap | Affected rows | Asset type | Difficulty | User benefit | Why this rank |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Model first-frame preview evidence | 8,822 preview (converted: 8,821 pass) | 3D model BMD0 | Low-Medium: product already renders models and exports glTF; add a per-row first-frame preview probe/manifest | Very high: models are the largest visual family; 65% of all remaining preview gaps | Removes the largest gap by running existing code per row; no new decoder. |
| 2 | Texture-member preview/export | 1,957 (1,831 no standalone canonical image + 126 BCFG refused) | BNSC 690, BNCG ~406, BNCL 370, NCGR 224, NCLR 139, BCFG 126 | Medium for NCGR/NCLR pair preview; Medium for BNSC; research for BNCG/BNCL and BCFG script variants | High: users click texture members and expect an image | Pixels are the core export value; existing readers cover NCGR/NCLR. |
| 3 | Text refusals | 1,452 (DQIX 1,162, NAT 290) | DQIX text tables and NAT | Medium-High: decode refused headers/offsets; decide whether NAT rows are text | High: dialogue and names are user-facing | Large and visible, but needs format research; 290 NAT may be non-text and can be reclassified. |
| 4 | Map per-row preview/export evidence, and 3D-map links | 667 preview + 667 converted; plus link gap (219/669 unlinked in the 2026-12-16 record) | BMBL maps | Medium for per-row evidence (preview and glTF scene export exist in the product); research for links | High: maps are a headline feature | Evidence gap is cheap to close; links need format work. |
| 5 | Package converted-export definition/evidence | 8,193 converted (preview 8,189 pass) | NARC, GPC2, PAC, CountOffset | Low-Medium: decide whether a package's converted export is a member bundle; record a manifest, or mark packages as containers | Medium: package rows are 8.5% of non-gap rows, but members are separately listed and counted | Big row count; mostly a definition/evidence task, not a decoder task. |
| 6 | Unknown non-gap rows | 604 (515 generic inspector, 85 tdata CountOffset, 4 game font bank) | unknown / tdata | Research; the 515 include placeholders and non-asset entries | Low for placeholders; Medium for 85 tdata | Owner decision is better than building viewers for non-asset placeholders. |
| 7 | Harness-only evidence gaps | animation 19, data-table 14, cell 10, movie 6, audio 3, minimap-manifest 3, font 25, model 1 | small formats | Low for font (glyph manifest mapping), movie/audio (per-row harness), model (missing-member record); High for BTA0/BTP0/NAT layouts | Low-Medium | Each is small; fix the cheap evidence ones with the corresponding agent. |
| 8 | Code and banner viewers | 42 code, 1 rom-region | ROM code, banner | High for code; Low for banner | Low | Not user assets; report as out of scope unless the owner disagrees. |

Totals: 13,605 non-gap preview gaps and 12,989 non-gap converted gaps. Of these,
9,502 preview and 8,885 converted gaps are **not measured** (missing manifest rows, not
missing product code); 4,103 preview and 4,104 converted gaps are **refusals or no viewer**.

## 7. Known open gaps checked against the current ledger and manifests

| Item | Status on 2026-12-21 | Evidence |
| --- | --- | --- |
| 2 empty GPC2 refusals (`fat:6638`, `fat:7487`) | **Still open** (expected refusal). `data/data/scenario/D06G0.gp2` and `X04P0.gp2`, 28 B each, 0 members. Raw export yes and hash match; preview and converted refused: "A package with no members is not a package." (`DqixGpcVerifier.cs:305`). | Ledger, both manifests. |
| 7,069 texture/sprite association refusals | **Stale figure; not re-measured in a window.** That count is from the 2026-12-16 audit. Current per-row coverage: texture 1,495/1,495 pass, sprite 1,526/1,526 pass, texture-member 3,652/5,609 (1,957 refused). Later commits added the BCFG preview and the generic-inspector fallback. A fresh link/association count on this head needs the GUI/harness on screen. | Ledger + manifests; prior audit docs. Do not claim the 7,069 is fixed. |
| 219/669 3D maps unlinked | **Recorded in the 2026-12-16 changelog (450 linked / 219 unlinked); older BUILD-RECEIPT says 419/250.** Not re-measured this turn. Current per-row map preview/converted is 0/667 only because no per-row manifest exists. | Ledger; changelog note; BUILD-RECEIPT. |
| Cell PNG export | **Open in the window.** No cell export button found; only "Play" (`DqixTextureViewer.cs:2081`). API exists: `DqixViewerExports.ExportCellFrame` (`DqixGameplayData.cs:1227`). Coverage: 128/138 preview+converted; 10 refused (5 affine, 5 empty). | Source reading + ledger. |
| Scripts export action | **Open in the window.** `RunExportPreview` shows "Preview export is not wired for Scripts yet." for the ScriptTab (`DqixTextureViewer.cs:10188`). Coverage: script 1,068/1,068 preview+converted in the manifest (separate export path). | Source reading + ledger. |
| Symbols | **Optional, needs an evidence package.** Self-check opens Symbols on the accepted workspace copy (`SYMBOL_LIBRARY_ROM`, 53 entries). On a workspace without the optional symbol package the section is unavailable (prior record; not re-opened in a window). | Part C log. |
| Player Preview | **Diagnostic, controlled samples only** (prior record). Not changed by this pass. | Prior matrix record. |

Other checks: `minimap-manifest` 3 rows have no viewer; `sound-defines` SADL 1 row refused
(no `#def` header); `rom-region` banner 1 row has no viewer; BCFG has partial coverage:
3,652 rows show the clip list (preview+converted pass) and full playback is not claimed.

## 8. Old versus new figures, with the reason for each change

| Figure | Last recorded (directive / committed ledger) | This pass (2026-12-21) | Reason for change |
| --- | --- | --- | --- |
| Ledger file size / lines / SHA-256 | 43,234,616 B; 104,032 lines; `e615fa02...e0479` | Same: 43,234,616 B; 104,032 lines; `e615fa02...e0479` (summary JSON/MD re-recorded with forward-slash input paths and new summary hash) | Regeneration reran the generator from the same inventory and evidence root (exit 0, PASS, 19.16 min); ledger bytes and every coverage figure are identical. Summary diff is path spelling only. |
| Occurrences | 104,031 | 104,031 | Same inventory (`8710c8d0...`). No change. |
| Unique contents (all / non-gap) | 55,471 / 55,295 | 55,471 / 55,295 | Same inventory. No change. |
| Duplicate occurrences / rows in groups | 48,560 / 56,059 | 48,560 / 56,059 | Same inventory. No change. |
| Unknown (all / non-gap) | 8,574 / 1,111 | 8,574 / 1,111 | Same. No change. |
| Raw export (non-gap) | 96,568 / 96,568 | 96,568 / 96,568 | Verified against the raw manifest; unchanged. |
| Preview yes (non-gap) | 82,963 (85.911482%) | 82,963 (85.911482%) | Unchanged. |
| Converted export yes (non-gap) | 83,579 (86.549375%) | 83,579 (86.549375%) | Unchanged. |
| Workspace stores | 45,364 = 7,481 + 14,844 + 1,997 + 21,042 | 45,364 (= same split) | Same figures in the 2026-12-21 fresh-rebuild record; accepted workspace store counts not recounted. |

## 9. Limits

- No new preparation, preview or converted run was made. The numbers describe the
  recorded evidence and the ledger built from it.
- The ledger regeneration re-ran the generator from the same inventory and evidence root;
  it does not add evidence by itself.
- GUI verification is 0 of 104,031 rows in the ledger. Part C windowed checks are not run.
- The 2026-12-21 fresh rebuild record is used only for the store counts, as labelled.
