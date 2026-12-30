# Checkpoint ROM-free gate result, `fe463e5`, 2026-12-30

## Run identity

| Field | Value |
|---|---|
| Release head tested | `fe463e5cbfa1ce4c946a6ce07c04b07939f1298f` (`release/v1.0-integration`, fetched 2026-12-30) |
| Release commit in test | `fe463e5` (Let the clean-room accept the enclosing gate's own lease) |
| Worktree | `C:\Users\johnn\Desktop\dqix-wt\agent4-gate-fe463e5` (clean detached worktree at `fe463e5`) |
| Machine | `JAY` |
| Shared lock | `J:\dqix-locks\operation.lock`, name `gate`, taken for the whole run by `scripts\Test-DqixPublicReadiness.ps1` through `ci\Invoke-DqixExclusive.ps1`. `J:\dqix-locks` was empty before the run and after the run. |
| Gate command | `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File scripts/Test-DqixPublicReadiness.ps1 -JunitPath J:\dqix-agent4-gate-fe463e5-2026-12-30\gate-junit-fe463e5.xml` |
| Gate start | 2026-12-30 07:20:38.367 -07:00 |
| Gate end | 2026-12-30 07:27:11.054 -07:00 |
| Result | `exit 0`, `policy=PASS`, full gate in one run (no continuation needed) |
| Gate log | `J:\dqix-agent4-gate-fe463e5-2026-12-30\full-gate-fe463e5.log` (SHA-256 `bede97d6fb7cc22c51dd50182d287d9141631bc44f1beff761a31dc8560b82d2`) |
| Gate JUnit | `J:\dqix-agent4-gate-fe463e5-2026-12-30\gate-junit-fe463e5.xml` (SHA-256 `d8243cb6aa3eddedf69a2fdf8c5835e8ef535ecdfefa8692b5cc9a101cbcdf3e`) |
| Exit code file | `J:\dqix-agent4-gate-fe463e5-2026-12-30\full-gate-fe463e5.exit` (`0`) |

## Result on all 158 gate suites

| Measure | Value |
|---|---|
| Gate suites registered | 158 |
| Suites reported | 158 |
| Passed in gate | 146 |
| Failed in gate | 0 |
| Skipped in gate | 12 (15 skip reports) |
| Policy | `policy=PASS` |
| Expected passed by registry and skip allowlist | 146 (158 Gate=true suites minus 12 allowlisted skips) |

No skipped suite is counted as a pass.

## Clean-room self-lock fix

`Test-DqixReleaseSafety.ps1` passed inside the gate. The lease fix `f7946a0` is in `fe463e5`.

```text
Running Test-DqixReleaseSafety.ps1
Verified 114 required runtime files and notices (source-only=True).
Verified 114 required runtime files and notices (source-only=True).
PASS: 145 release/path/discovery checks. Synthetic fixtures retained: C:\Users\johnn\AppData\Local\Temp\opencode\dqix-release-safety-b50d606253cf4912bea1b49ebd00b3cd
GATE-SUITE|Test-DqixReleaseSafety.ps1|ran|10889|0|0
```

The self-lock refusal did not come back.

## Gate build record

- `GATE-BUILD|done|net10.0-windows|ms=17210`
- `src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll`: 7,920,128 bytes, SHA-256 `5dd2ec5e5b3d1a2c9e0f3bebbcbe2044b2727e0a32d9b159bd9f49a59db1e5d7`
- `src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.exe`: 162,816 bytes, SHA-256 `5aacc860877a7e8ea6db86b5bd82c9674f1709e7fa5abdcd73e4809c0dd167df`

## Skipped suites and missing game sample

None of these 12 skipped suites is counted as passed.

- `Test-DqixFontSealedExport.ps1`: missing ROM-prepared font data (`scripts\FONT_MASK_LIBRARY` and `scripts\UNPACKED\data\data\pack_lv5\fi_s7.bin`).
- `Test-DqixMapGeometryContract.ps1`: missing prepared map assets (B01M05, B01M06, B01M07) and the converter with real map assets for the glTF scene export.
- `Test-DqixGpcVerifier.ps1`: missing `scripts\UNPACKED\data\data\effect\ev99_liner.gp1` (real packed GP1 and GPC2 sample).
- `Test-DqixObg.ps1`: missing ROM-built `scripts\regional-map-evidence\obg-source-layout-proof.csv`.
- `Test-DqixOptionalFonts.ps1`: missing private `FONT_MASK_LIBRARY` (2 optional-font assertions skipped).
- `Test-DqixOverlayEvidence.ps1`: missing `scripts\UNPACKED\y9.bin`.
- `Test-DqixPlayerPreviewRealSample.ps1`: missing ROM-built `DQIX_DATA\evidence\player-model-samples-full-v2\manifest.json` and a prepared workspace for the headless first-open proof.
- `Test-DqixPlayerPreviewWorkspaceInventory.ps1`: missing ROM-built `DQIX_DATA\evidence\index\equipment-inventory-index.json`.
- `Test-DqixPreviewBackground.ps1`: missing font mask bank in `scripts\UNPACKED\data\data\pack_lv5`.
- `Test-DqixSymbolNativeAudit.ps1`: missing real ROM file `scripts\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`.
- `Test-DqixTextureCoverage.ps1`: missing fixture `scripts\TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd`.
- `Test-DqixTextureEvidence.ps1`: missing `scripts\UNPACKED\data\data\ani\arrow0.spr` (native SPR sample).

The allowlist of the gate is unchanged: the same 12 suites are allowlisted, and all 12 reported skipped.

## Timings

| Run | Gate wall time | Suite sum time | Build time |
|---|---|---|---|
| Full gate (158 suites) | 392,796 ms (6 min 32.8 s) | 1,354,217 ms | 17,210 ms |

Other gate metrics from the log: setup 813 ms, process wait 1,349,478 ms, output scan 1,080 ms, summary 172 ms. Workers: 4.
