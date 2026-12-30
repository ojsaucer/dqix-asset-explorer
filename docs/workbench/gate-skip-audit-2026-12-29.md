# Gate skip audit — 2026-12-29 (Agent 4)

Scope: current ROM-free full gate, pinned at 156 suites
(`scripts/Test-DqixPublicReadiness.ps1`). No gate was run, merged or changed for
this audit. Facts only.

## Sources and status wording

- Current gate pins: `ExpectedSuiteCount = 156`, `ExpectedPassedSuites = 144`,
  12 entries in `AllowedSkips`.
- Latest 156-suite full-gate records:
  `docs/workbench/agent2-gate-compile-cache-fix-2026-12-28.md` records two branch
  runs as `SLICE SUMMARY suites=156 pass=144 fail=0 skip=12 no-code=0`, exit 0
  (14 min 09 s and 14 min 07 s). It records the 12 skips as the allowlisted
  missing-ROM/fixture suites, unchanged.
- Per-suite skip lines and reasons: the saved 151-suite log
  `J:/q4-rc-2026-12-25/evidence/gate-46e4381.log` records
  `SKIPS: 15 skip report(s) from 12 suite(s)` and the same 12 gate-suite names
  that are in the current allowlist. No saved 156-suite per-suite log was found
  in the workspace or on `J:`. The five suites added to the gate after that log
  are `tests/agent3/Test-DqixThumbnailScheduler.ps1`,
  `Test-DqixNativeThumbnailGenerator.ps1`,
  `tests/agent2/Test-DqixConsolidatedConversions.ps1`,
  `Test-DqixMonsterSemanticViews.ps1` and `Test-DqixSemanticIndex.ps1`; none is
  in `AllowedSkips`, and the latest 156-suite record still has 12 skipped.
  `docs/workbench/ci-gate-scoping-2026-12-26.md` also records 12 allowlisted
  suites and 15 skip reports for the 153-suite gate of that date.
- Current gate classification: `Read-SuiteResult` counts a suite skip when a
  line matches `SKIPPED:`, `SKIP:`, `SKIP`, `WARNING:.*skip`, or
  `(<number>) skipped` with a positive number. Any such suite gets status
  `skipped` (`suiteSkips > 0`). A suite with no skip report gets status `ran`.
  Only `ran` suites are counted in `passed`; skipped suites are not counted as
  passed. The gate prints `GATE-COUNTS|passed=144|skipped=12|failed=0|total=156|full=1|policy=PASS`
  and exits 0. Its own sentence is: a skipped suite is not a pass.
- Therefore, strictly by recorded status, there are **0** suites with status
  `ran`/passed that have a skip report, and **0** suites status-passed with an
  internal skipped check in the saved logs. The 12 suites with skipped checks
  all exit 0 and are recorded as `skipped`, not `passed`.
- If "passed" means "exit code 0 / gate overall PASS", those 12 suites are the
  "passed with skips" set listed below. Every one has a recorded reason; there
  are **0** skip lines with "no reason recorded".

## 1. Suites that exit 0 with skipped checks

All 12 are current allowlisted suites. Skip count is the gate's skip-report line
count, which is the number the gate totals. The last column names the skipped
cases stated in the reason.

| Suite | Gate skip reports | Recorded skip reason | Skipped cases named in reason |
| --- | ---: | --- | --- |
| `Test-DqixPreviewBackground.ps1` | 1 | `SKIP Preview background font export: font mask bank in scripts/UNPACKED/data/data/pack_lv5 is not in this checkout.` | Four font-mask export cases did not run. |
| `Test-DqixSymbolNativeAudit.ps1` | 1 | `SKIP this machine has no ROM at <checkout ROM path>. The native certificate cases mutate a copy of the real ROM.` | Three tamper refusals did not run; six synthetic branch/literal/refusal checks ran; no file copied. |
| `Test-DqixOptionalFonts.ps1` | 1 | `21 optional-font assertions passed; 2 skipped because private FONT_MASK_LIBRARY is absent from this bundle.` | 2 optional-font assertions. |
| `Test-DqixFontSealedExport.ps1` | 1 | `SKIP this checkout has no ROM-prepared font data (FONT_MASK_LIBRARY; UNPACKED/data/data/pack_lv5/fi_s7.bin).` | Pin, entry counts, three-bank export and wrong-pin refusal did not run. |
| `Test-DqixMapGeometryContract.ps1` | 2 | `SKIP: map geometry export: a rom-free test has no prepared map assets; proved by -FamilyProbe map on 2026-12-10 (B01M05, B01M06, B01M07)`; `SKIP: map scene export: the glTF scene needs the converter and real map assets; proved by tests/v1-01/Test-DqixMapSceneExport.ps1` | Map geometry export and map scene export. |
| `Test-DqixGpcVerifier.ps1` | 1 | `SKIP GPC verifier real files: scripts/UNPACKED/data/data/effect/ev99_liner.gp1 is not in this checkout. The synthetic decoders did.` | Packed GP1, real GPC2 and corruption cases did not run. |
| `Test-DqixObg.ps1` | 1 | `SKIP Obg research corpus validation: proof CSV is not accessible at scripts/regional-map-evidence/obg-source-layout-proof.csv. The synthetic OBG checks did run.` | Obg research corpus validation. |
| `Test-DqixOverlayEvidence.ps1` | 1 | `SKIP Overlay evidence: scripts/UNPACKED/y9.bin is not in this checkout.` | Real overlay and runtime-evidence cases did not run. |
| `Test-DqixPlayerPreviewRealSample.ps1` | 2 | `SKIP the real player-model sample bundle is not in this checkout (DQIX_DATA/evidence/player-model-samples-full-v2/manifest.json). It is built from the ROM and is not committed.`; `SKIP no prepared workspace is available for the headless Player Preview first-open proof. Set DQIX_PLAYER_PREVIEW_WORKSPACE to a prepared workspace, or run from a checkout with DQIX_DATA.` | Real Rusty Sword render cases did not run; first-open proof did not run. The suite also prints `NOT RUN: extra prepared-workspace first-open proof`; the gate does not count that line as a skip report. |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | 1 | `SKIP the equipment inventory index is not in this checkout (DQIX_DATA/evidence/index/equipment-inventory-index.json). It is built from the ROM and is not committed.` | Inventory panel cases did not run. |
| `Test-DqixTextureCoverage.ps1` | 2 | `SKIP Texture coverage: fixture missing: scripts/TEXTURE_EFFECTS/assets/a000005/files/ev999993200.nsbmd ... That model is absent from every local build ...`; `SKIPPED: Test-DqixTextureCoverage.ps1 (missing ev999993200.nsbmd in TEXTURE_EFFECTS).` | One distinct cause (missing `ev999993200.nsbmd` fixture), reported on two lines. |
| `Test-DqixTextureEvidence.ps1` | 1 | `SKIP Texture evidence: scripts/UNPACKED/data/data/ani/arrow0.spr is not in this checkout.` | Native SPR and wide-SPR cases did not run. |

Totals: **15 gate skip reports** from **12 suites**. There are **14 distinct
reasons** because `Test-DqixTextureCoverage.ps1` reports the same missing
fixture twice.

## 2. Grouping over the full 156-suite gate

| Measure | Count |
| --- | ---: |
| Suites in full gate | 156 |
| Suites that pass clean (status `ran`, 0 skip reports) | 144 |
| Suites that exit 0 with skips (current status `skipped`) | 12 |
| Suites with status `passed`/`ran` plus an internal skip report | 0 |
| Failed suites | 0 |
| Total gate skip reports | 15 |
| Distinct skip reasons | 14 |
| Skip lines with no reason recorded | 0 |

## 3. Avalonia window classification

Facts about the targeted window:

- The Avalonia shell is on unmerged branch
  `work/agent3-avalonia-ui-2026-12-29`. Its document
  `docs/workbench/avalonia-shell-2026-12-29.md` says: build and 11 launch runs
  passed; skipped checks were new-project unit tests (none exist), Linux
  build/run, WinForms gate (WinForms project untouched) and UI click/drag
  automation. The shell shows cached texture/icon previews; maps show
  "Preview unavailable"; 3D and GPU viewport are pending; the Export menu says
  the export service is not connected yet.
- The current 156-suite gate runs no Avalonia test. Every skipped suite below
  runs in the Windows/WinForms desktop code or in backend helper code, not in
  the Avalonia window.
- **0 of the 12 skipped suites execute the Avalonia window.** Two hide real
  desktop window/panel paths in the existing WinForms window; two more touch
  WinForms font UI/export; eight are backend/data checks with no
  Avalonia-window path.

| Suite | Classification | Why |
| --- | --- | --- |
| `Test-DqixPlayerPreviewRealSample.ps1` | **Real untested UI/window path (WinForms, not Avalonia)** | The first-open proof constructs `DqixTextureViewer` and calls `NavigateTo('Player Preview')`; real sample cases render the Rusty Sword preview. Both need ROM-built files/workspace absent from this checkout. Avalonia has no Player Preview panel yet, so this path is untested in the existing window and absent from Avalonia. |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | **Real untested UI/window path (WinForms, not Avalonia)** | It checks the WinForms `DqixPlayerPreviewBrowser` inventory controls (`PlayerPreviewStatus`, `EquipmentRows`, `InventorySearch`) with the ROM-built inventory index. Avalonia has no equivalent Player Preview inventory panel in the current shell. |
| `Test-DqixPreviewBackground.ps1` | **WinForms font UI/export path; not Avalonia** | Only the four font-mask export cases are skipped; the preview canvas/background checks ran. This is font-mask export, not an Avalonia window path. |
| `Test-DqixOptionalFonts.ps1` | **WinForms font UI path; not Avalonia** | 21 optional-font assertions passed; the 2 skipped assertions concern the private font package in the WinForms font browser. Not an Avalonia-window path. |
| `Test-DqixFontSealedExport.ps1` | **Backend/data only; harmless for Avalonia window** | Missing ROM-prepared font package/banks. Tests sealed font export, not the Avalonia window. |
| `Test-DqixMapGeometryContract.ps1` | **Backend/data only; harmless for Avalonia window** | Missing prepared map assets (and converter on the other branch). Avalonia currently shows maps as "Preview unavailable" and has no tested 3D map path. |
| `Test-DqixSymbolNativeAudit.ps1` | **Backend/ROM only; harmless for Avalonia window** | No ROM; native certificate tamper checks skip. No window path. |
| `Test-DqixGpcVerifier.ps1` | **Backend/fixture only; harmless for Avalonia window** | Missing unpacked GP1; real GP1/GPC2/corruption cases skip. Synthetic decoders ran; no window path. |
| `Test-DqixObg.ps1` | **Backend/research data only; harmless for Avalonia window** | Proof CSV is outside the checkout; synthetic OBG checks ran. No window path. |
| `Test-DqixOverlayEvidence.ps1` | **Backend/fixture only; harmless for Avalonia window** | Missing `UNPACKED/y9.bin`; synthetic overlay checks ran; no window path. |
| `Test-DqixTextureCoverage.ps1` | **Backend/fixture only; harmless for Avalonia window** | Missing `ev999993200.nsbmd` fixture in `TEXTURE_EFFECTS`. Avalonia reads prepared texture-library images; this is a missing ROM-derived fixture and model-coverage path. |
| `Test-DqixTextureEvidence.ps1` | **Backend/fixture only; harmless for Avalonia window** | Missing `UNPACKED/ani/arrow0.spr`; native SPR/wide-SPR decode cases did not run. No window path. |

No current skip comes from another machine or an audio device. The
`Test-DqixAudioWavPlayback.ps1` no-waveform-device skip branch exists, but it
does not trigger in the recorded full gate (the suite passes clean). The
Windows-only converter `apicula.exe` is named in the map-geometry suite's
converter-absent branch; the recorded skip line is the prepared-map-assets
branch.

Hidden-skip check on the saved 151-suite log: no status-`ran` suite has a skip
report. The only `skip` words in `ran` suites are PASS assertion text in
`Test-DqixModelViewportResize.ps1` ("NativeAlpha outside 0..31 is skipped"),
`Test-DqixAudioBrowser.ps1` ("10 notes skipped") and
`Test-DqixCandidatePerformanceContract.ps1` ("query selection skips
whole-catalog matches"). In the five later suites, only
`Test-DqixMonsterSemanticViews.ps1` mentions a real-workspace skip; that
optional block runs only when `-Workspace` is passed and is documented as not
part of the ROM-free gate. With the gate's empty `-Workspace` it prints no skip
line and the suite passes its synthetic checks (213 checks in the agent2
record). `Test-DqixAreaScenes.ps1` is deliberately run with
`-SkipRealAreas -SkipUI`; `Test-DqixViewerCheckpoint.ps1` recorded `NotRun {}`
in the saved log.

## 4. Estimates for alternative gate states

Current gate record (no change):

- Passed clean: 144
- Skipped: 12
- Failed: 0
- Total: 156
- Skip reports: 15
- `GATE-COUNTS|passed=144|skipped=12|failed=0|total=156|full=1|policy=PASS`, exit 0.

If the 12 exit-0 skip suites are placed in a separate **"pass with skips"**
state:

- Passed clean: 144
- Passed with skips: 12 (15 skip reports)
- Skipped: 0
- Failed: 0
- Total: 156
- Gate would read `passed=144|passed-with-skips=12|skipped=0|failed=0|total=156`.
  It would still exit 0 if the policy accepts the 12 allowlisted pass-with-skips
  suites; the allowlist count would need to move from 12 skipped to 12
  pass-with-skips.

If the 12 exit-0 skip suites are counted as **fail**:

- Passed: 144
- Failed: 12
- Skipped: 0
- Total: 156
- `GATE-COUNTS|passed=144|skipped=0|failed=12|total=156|full=1|policy=FAIL`, exit 1.

## Differences from older records

- `docs/workbench/gate-honesty-2026-12-23/gate.log` (145 suites) records 14 skip
  reports from 12 suites. The count rose to 15 when
  `Test-DqixPlayerPreviewRealSample.ps1` gained the separate prepared-workspace
  first-open skip (seen in the 151-suite q4 log). The 12-suite set did not
  change; later suites added for 154, 155 and 156 suites are not skip
  allowlisted.
- `docs/workbench/ci-gate-scoping-2026-12-26.md` records the same 12 suites and
  15 skip reports at 153 suites, with the gate policy treating a skipped suite
  as not passed.

## Limits

- A 156-suite per-suite `GATE-SUITE`/`SKIPS` log was not found in the saved
  records. Per-suite counts and reasons come from the 151-suite saved log and
  the unchanged 12-entry current allowlist; the 156-suite total counts come
  from the latest agent2 156-suite record.
- No gate run, merge, test edit or script edit was made for this audit.
