# Release closeout, 2026-12-26

Branch: `release/v1.0-integration`. Product version stays `0.8.0`. No tag. No publish.

- Merge head (code and artifact of record): `0a822d4863bc03797924ee70a099331ec4aac07b`
  (`--no-ff` merge of Agent 3's `work/v1-viewer-completion` tip
  `f56031b1f98c39dbd06f7e9f44f4a62a26dd09f6` onto `24d3836a32429821348d6499b99064e94a3bf9d2`;
  no conflicts; no viewer file edited by the merge).
- Baseline before this cycle: `a5ace9fcd54ce4cbd65ba6cb46c43638f51c30cd`.
- Portable exe: `C:\ci\artifacts\DQIXAssetExplorer-0a822d4863bc.exe`, 301,228,886 bytes,
  SHA-256 `9b63231e488b972863d429aed6715eca150555eb5468eb52203ac124fb2600a3`,
  ProductVersion `0.8.0+0a822d4863bc.0a822d4863bc03797924ee70a099331ec4aac07b`.
- ROM-free gate at `0a822d48`: exit 0, 151 suites, 139 ran, 12 skipped, 0 failed, 15 skip reports
  from 12 suites (a skipped suite is not a pass). Gate metric total 671,204 ms; suite run
  2,248,639 ms; workers 4.
- Ledger counts are unchanged from `24d3836`; the ROM scan and the ledger builder were not rerun.
- GitLab pipeline `3248487183` on `0a822d48`: **success** (https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3248487183).
  `smoke:runner` 30.09 s, `validate:repository` 49.10 s, `build:desktop` 58.39 s,
  `test:rom-free-gate` 941.40 s (PASS 151 suites, 15 skip reports from 12 suites, exit 0, ledger
  verifier PASS), manual `package:portable` 207.53 s (success; same 301,228,886 bytes and
  SHA-256 as the local build), manual `build:linux-portable` failed (optional, `allow_failure`:
  the pinned FFmpeg download returned 9 bytes instead of 179,597,070). `accept:release` not run.
- Update: the optional `build:linux-portable` job is dropped for now because its pinned FFmpeg URL is dead; this is a CI-only change with no effect on the exe at `0a822d4`.
- Closed 2026-12-26 from Agent 4's acceptance report: **D-2** (unreadable `prepared-workspace.json` now prints the plain `Cannot read <path>. Access is denied. Choose a file or folder you can read, then run again.` sentence in `-ValidateOnly` and `-SelfTest`, exit 2; wording-only change in `CheckpointLocator.cs` and `Program.cs`) and **D-5** (`Verify-DqixContainerIndependent.ps1` no longer hard-codes 7,521 unpacked files; it checks the 5,928 candidates against the workspace file list, so it works for 6,060 or 7,521 files with all real checks kept).

## 11. Consolidated metric table

One table. Every metric names how it was measured. Baseline `a5ace9fcd54c` sits beside current
`0a822d4863bc`. Counts are occurrences unless the row says unique content hashes or package rows.
The non-gap denominator is 96,568 (104,031 minus 7,463 unreferenced gap rows).

| Metric | How measured | Baseline `a5ace9fcd54c` | Current `0a822d4863bc` |
| --- | --- | --- | --- |
| Inventory occurrences | `universal-inventory.json` pin `8710c8d0…`; ledger row count | 104,031 | 104,031 |
| Non-gap / gap occurrences | Ledger `layer` and `family` counts | 96,568 / 7,463 | 96,568 / 7,463 |
| Unique content hashes, all / non-gap | Ledger `content_sha256` distinct counts | 55,471 / 55,295 | 55,471 / 55,295 |
| `discovery` | Ledger column, yes all / non-gap; accounting only, not support | 104,031 / 96,568 | 104,031 / 96,568 |
| `source_bytes_resolved` | Ledger column, yes all / non-gap | 104,031 / 96,568 | 104,031 / 96,568 |
| `classification` yes | Ledger column, yes all = non-gap | 95,457 | 95,457 |
| `classification` no | Ledger column, unknown non-gap rows | 1,111 | 1,111 |
| `routing` | Ledger column, yes all / non-gap | 104,031 / 96,568 | 104,031 / 96,568 |
| `metadata` | Ledger column, yes all (12 non-gap) / not measured all (96,556 non-gap) | 13 / 104,018 | 13 / 104,018 |
| `hex_inspection` | Ledger column, yes all (10 non-gap) / not measured all (96,558 non-gap) | 11 / 104,020 | 11 / 104,020 |
| `raw_export` | Ledger column, yes all (96,568 non-gap) / not measured all | 96,571 / 7,460 | 96,571 / 7,460 |
| `raw_export_hash_match` | Ledger column, yes all (96,568 non-gap) / not measured all | 96,571 / 7,460 | 96,571 / 7,460 |
| `hash_verification` | Ledger column, yes all (96,568 non-gap) / not measured all | 96,571 / 7,460 | 96,571 / 7,460 |
| `preview` yes all / no all | Ledger column after canonical manifest, the 2026-12-25 supplement and the scoped-refusal policy | 82,963 / 21,068 | 94,684 / 9,347 |
| `preview` yes / no non-gap | Same column, non-gap denominator 96,568 | 82,963 / 13,605 | 94,684 / 1,884 |
| `preview_family_run` yes / not measured non-gap | Ledger column | 3,428 / 93,140 | 3,428 / 93,140 |
| `converted_export` yes all / no all | Ledger column; current verified by `Verify-DqixConvertedExportDefinition.ps1` PASS | 83,579 / 20,452 | 83,579 / 20,452 |
| `converted_export` yes / no non-gap | Same column | 83,579 / 12,989 | 83,579 / 12,989 |
| `gui_verification` | Ledger column, not_verified non-gap | 96,568 | 96,568 |
| `failure` yes all / not_applicable all | Ledger column (not-applicable = named refusals and gap rows) | 29,655 / 74,376 | 20,991 / 83,040 |
| `failure` yes / not_applicable non-gap | Same column | 22,192 / 74,376 | 13,528 / 83,040 |
| Converted export common format, yes | Ledger column; verifier PASS (current run: checks=132,552 rows=104,031 yes=95,564 no=739 not_run=0 not_applicable=7,728) | 95,446 | 95,564 |
| Converted export common format, no | Same column, non-gap | 1,122 | 739 |
| Converted export common format, not_run / not_applicable | Same column, non-gap | 0 / 0 | 0 / 265 |
| Package rows / preview yes / converted export yes | Package family rows; verifier PASS package_yes=8,191 package_preview_yes=8,191 | 8,193 / 8,189 / 8,191 | 8,193 / 8,191 / 8,191 |
| Preview-passing package rows without converted export | Package proof | 0 | 0 |
| `not_applicable_reason` rows | Ledger column | 7,463 (7,461 padding, 1 ROM tail, 1 DSi header) | 7,728 (7,461 padding, 1 ROM tail, 1 DSi header, 265 `.svn` metadata) |
| ROM-free gate suites | `scripts/Test-DqixPublicReadiness.ps1` full run at the head | Not run this cycle | 151 total / 139 ran / 12 skipped / 0 failed, exit 0, 15 skip reports |
| Portable exe | Local package build (`ci/Run-DqixPipeline.ps1 -Stage package`) and `ci/Save-DqixArtifact.ps1` | No exe measured at `a5ace9f` in this cycle | `C:\ci\artifacts\DQIXAssetExplorer-0a822d4863bc.exe`, 301,228,886 bytes, SHA-256 `9b63231e488b972863d429aed6715eca150555eb5468eb52203ac124fb2600a3` |

Not measured in this cycle: real-ROM clean-room run on `0a822d48`, GUI verification (the ledger
`gui_verification` column stays `not_verified`), and any ledger regeneration (counts are the
`24d3836` ledger counts).

## Gate at `0a822d4863bc`

Command: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Test-DqixPublicReadiness.ps1`
on the normal-DPI host. Result: exit 0. 151 suites, 139 ran, 12 skipped, 0 failed. 15 skip reports
from 12 suites:

| Suite | Skip reason |
| --- | --- |
| `Test-DqixPreviewBackground.ps1` | Font mask bank is not in this checkout. |
| `Test-DqixSymbolNativeAudit.ps1` | No ROM on this machine; native certificate cases need the ROM copy. |
| `Test-DqixOptionalFonts.ps1` | 2 reports: private `FONT_MASK_LIBRARY` is absent from this bundle. |
| `Test-DqixFontSealedExport.ps1` | No ROM-prepared font data in this checkout. |
| `Test-DqixMapGeometryContract.ps1` | 2 reports: needs prepared map assets and real map assets for the glTF scene. |
| `Test-DqixGpcVerifier.ps1` | Packed GP1 real file is not in this checkout. |
| `Test-DqixObg.ps1` | Obg proof CSV is not accessible. |
| `Test-DqixOverlayEvidence.ps1` | `y9.bin` is not in this checkout. |
| `Test-DqixPlayerPreviewRealSample.ps1` | 2 reports: sample bundle is not in this checkout; no prepared workspace set. |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | Equipment inventory index is not in this checkout. |
| `Test-DqixTextureCoverage.ps1` | 2 reports: `ev999993200.nsbmd` is missing from `TEXTURE_EFFECTS`. |
| `Test-DqixTextureEvidence.ps1` | `arrow0.spr` is not in this checkout. |

## Commits merged this cycle

- `2332f3e` — merge of Agent 2 `work/coverage-completion` (`297bf36`).
- `24d3836` — regenerated `docs/workbench/coverage-ledger-summary.md` pin.
- `0a822d4` — merge of Agent 3 `work/v1-viewer-completion` (`f56031b`, includes `1bbf3a6`,
  `02e5125`, `7f57b13`, `01266db`, `bdf15e2`). The three layout test scripts
  (`Test-DqixModelViewportResize.ps1`, `Test-DqixModelAutoLoad.ps1`, `Test-DqixModelThumbnails.ps1`)
  only add 96 DPI and text-rendering harness setup before any control exists; no assertion was
  changed or removed.
