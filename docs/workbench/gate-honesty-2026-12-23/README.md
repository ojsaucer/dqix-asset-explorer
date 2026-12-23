# Gate honesty work and evidence

Branch: `work/q3f-gate-honesty`, base `release/v1.0-integration` `f97c73904c17`.
Date: 2026-12-23.

## What changed

1. `tests/Run-DqixFullGate.ps1` reads every stdout and stderr line from a suite. Any line that
   reports a skip makes the suite a `skip`, even when other checks in the suite passed. The log
   keeps the suite's `PASS` lines and `SKIP` lines under the skip result, so partial coverage
   stays visible. `-OutputDir` keeps the per-suite output files for evidence.
2. `scripts/Test-DqixPublicReadiness.ps1` uses the same rule: any skip report makes the suite
   `skipped`, even when `PASS` lines also exist. The `GATE-SUITE|...|skipped|...` line, the JUnit
   `<skipped>` element, and the summary count now agree. The PASS lines of a skipped suite are
   kept in JUnit `<system-out>`. The summary line says how many suites were logged skipped.
3. Both gate entry points rebuild `src/DqixDesktop/DqixDesktop.csproj` in Release before any
   suite runs. They build the plain `net10.0-windows` output and the `win-x64` output, because
   suites read both folders. A build failure stops the gate. The build log names the SDK and the
   SHA-256 and size of the four built app files.
4. The `Layout after restart` self-test now checks the current layout. The restarted window opens
   on All Files, the list pane is collapsed on that page, the left navigation is hidden, and the
   six top menus are File, 2D, 3D, Data, Text, and View. A second probe opens Textures and checks
   that the saved list width, search, and chosen asset come back there. No production behavior
   changed; only the self-test expectation and the probe's menu and navigation lines changed.
5. `ci/Run-DqixPipeline.ps1` matches the updated summary line. `tests/workbench/helper-port-drift.json`
   carries the new `DqixTextureViewer.cs` hash, byte count, and line count.

## Verification

- Stale-binary proof: before the gate, the Release DLL was the old build from base source:
  non-RID SHA-256 `e7a12fed36bd...`, win-x64 SHA-256 `b29afb7809a4...`. The gate rebuilt both
  before the suite ran. After the run the DLLs were `00d27dfed30c...` and `4d6b957048c4...`
  (the current source). `Test-DqixPreparationRecovery.ps1` passed 25 checks. See
  `stale-build-proof.log`.
- Skip-classifier proof: `Test-DqixSymbolNativeAudit`, `Test-DqixMapGeometryContract`, and
  `Test-DqixObg` exited 0 with skip lines after PASS lines. All three were logged `skip`, and
  their partial PASS lines stayed in the log. Summary: `suites=3 pass=0 fail=0 skip=3`. See
  `classifier-skip-proof.log`.
- Self-test window-layout run against the prepared workspace before the fix: `Layout after restart`
  failed. After the fix: 5 passed, 0 failed, 0 skipped; the restart row passed. See
  `selftest-before.txt` and `selftest-after.txt`.
- Full gate on this branch: exit 0. `GATE-START` through `GATE-END` took 374,493 ms.
  Build step: 7,499 ms for `net10.0-windows`, 6,932 ms for `win-x64`.

## Full gate result

Command:

    powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts\Test-DqixPublicReadiness.ps1 -JunitPath <evidence>\gate-junit.xml

| Result | Suites |
| --- | ---: |
| Passed | 133 |
| Failed | 0 |
| Skipped | 12 |
| Not run | 0 |
| Total | 145 |

Skip reports: 14 from 12 suites. JUnit reports `tests=145 failures=0 errors=0 skipped=12`.
Per-suite results are in `suite-results.tsv`.

## Skip ledger: missing fixtures

Every gate skip in this run is a missing fixture. A skipped suite did not prove these cases.
No fixture was invented or faked, and no suite was deleted or weakened.

| Suite | Skip report(s) | Missing fixture | What did not run |
| --- | ---: | --- | --- |
| `Test-DqixPreviewBackground.ps1` | 1 | `scripts\UNPACKED\data\data\pack_lv5` (ROM-prepared font mask bank) | Four font-mask export cases |
| `Test-DqixSymbolNativeAudit.ps1` | 1 | `scripts\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds` (real ROM) | Three ROM tamper refusals; six synthetic checks did run |
| `Test-DqixOptionalFonts.ps1` | 1 | Private `FONT_MASK_LIBRARY` bundle (ROM-prepared font data) | Two optional-font cases; 21 assertions did run |
| `Test-DqixFontSealedExport.ps1` | 1 | `scripts\FONT_MASK_LIBRARY` and `scripts\UNPACKED\data\data\pack_lv5\fi_s7.bin` | Pin, entry counts, three-bank export, wrong-pin refusal |
| `Test-DqixMapGeometryContract.ps1` | 2 | Prepared map assets for B01M05/B01M06/B01M07 | Map geometry export and glTF map scene export; 20 guard checks did run |
| `Test-DqixGpcVerifier.ps1` | 1 | `scripts\UNPACKED\data\data\effect\ev99_liner.gp1` | Packed GP1, real GPC2, corruption cases; synthetic decoders did run |
| `Test-DqixObg.ps1` | 1 | `scripts\regional-map-evidence\obg-source-layout-proof.csv` | OBG research corpus validation; synthetic OBG checks did run |
| `Test-DqixOverlayEvidence.ps1` | 1 | `scripts\UNPACKED\y9.bin` | Real overlay and runtime-evidence cases |
| `Test-DqixPlayerPreviewRealSample.ps1` | 1 | `DQIX_DATA\evidence\player-model-samples-full-v2\manifest.json` (ROM-built sample bundle) | Real Rusty Sword render cases |
| `Test-DqixPlayerPreviewWorkspaceInventory.ps1` | 1 | `DQIX_DATA\evidence\index\equipment-inventory-index.json` (ROM-built index) | Equipment inventory panel cases |
| `Test-DqixTextureCoverage.ps1` | 2 | `scripts\TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd` | Texture coverage case; two skip lines name the same missing model |
| `Test-DqixTextureEvidence.ps1` | 1 | `scripts\UNPACKED\data\data\ani\arrow0.spr` | Native SPR and wide-SPR cases |

## Evidence files

- `gate.log`: full gate console log, including the build log, every suite's output, every
  `GATE-SUITE` line, and the skip list.
- `gate-junit.xml`: JUnit report from the same run.
- `suite-results.tsv`: every suite with passed, failed, skipped, or not run status.
- `stale-build-proof.log`: gate run with a stale Release DLL; the log shows the rebuild first.
- `classifier-skip-proof.log`: skip classification proof for the three suites with partial checks.
- `selftest-before.txt`, `selftest-after.txt`: window-layout self-test before and after the fix.
