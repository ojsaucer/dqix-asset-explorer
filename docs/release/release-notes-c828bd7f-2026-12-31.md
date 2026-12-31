# Release notes: DQIX Asset Explorer 0.8.0, head `c828bd7f`

Date: 2026-12-31. Branch: `release/v1.0-integration`. Release head:
`c828bd7f9210261c1e06a002a327ac70e9dc3640` (the gated and built commit; integration branch
pushed at `487cd903358be3cb8aa54bbda8b04227ac78f00f`). Product version stays `0.8.0`
(`0.8.0+c828bd7f9210261c1e06a002a327ac70e9dc3640`). The tag is not cut yet.

## Test exe

| Field | Value |
| --- | --- |
| Path | `J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe` |
| Size | 157,135,360 bytes |
| SHA-256 | `50f62c2f587999abde468c682f59c2060241ff0c5342548a9c93a03e3b7af9de` |
| Version | `0.8.0` (`ProductVersion` `0.8.0+c828bd7f9210261c1e06a002a327ac70e9dc3640`) |
| Contents | Single-file exe with apicula and ffmpeg inside |

Jay tested this exe in the real window on 2026-12-31. After monster preview with the animation
playing, then load another monster, he said: "No more crashes from that scenario".

## Changes since `e5ce831d`

23 commits on `release/v1.0-integration` from `e5ce831d` to `c828bd7f`, from 2026-12-30 and
2026-12-31.

### 2026-12-30

- `8311d33` Fix monster autoplay and soften GPU grid floor (Agent 3). Merged in `6a98fb4`.
- `75c1873` Fix map GPU context lifetime and wheel zoom (Agent 2). Adds the map GPU swap
  regression harness `tests/agent2/map-gpu-swap/`. `a8f04d5` cleans its file ending. Merged
  in `493ca6c`.
- `d779490` Render transparent monster thumbnail masters at stand frame; `2bdcee9` Record
  transparent sample thumbnails accurately (Agent 1). Adds
  `scripts/Regenerate-DqixMonsterThumbnailMasters.ps1`. Merged in `dc9d0a2`.
- `dd56802` Scope Stand pose policy to monster model masters (Agent 1). Merged in `dc9d0a2`.
- `ecbb1e4` Dispose model preview GPU viewport on owner thread (Agent 3). Adds
  `tests/agent3/Test-DqixModelGpuLifetime.ps1`. Merged in `8b75c1b`.

### 2026-12-31

- `f302427` Assign owner to thumbnail master regeneration script (Agent 1).
- `0d04dfb` Prefer canonical monster thumbnail masters (Agent 1). The catalog now prefers the
  raster-12 Stand master. Thumbnail audit: 438/438. Merged in `c6c30a8`.
- `8258605` Frame monster camera at stand pose and round grid floor (Agent 3). Merged in
  `d80b55a`.
- `db44cfc` Avoid stale GPU redraw during monster switch (Agent 2). Adds
  `tests/agent2/Test-DqixMonsterSwitchNavigation.ps1` (10 checks). Merged in `12214fc`;
  `32f4c11` registers the navigation check in `tests/registry.json`.
- `eb0d11b` Reset model vertex bindings before procedural grid draws (Agent 2). The crash
  guard: disable model vertex attribute arrays 0 to 5 before the procedural grid draw. Adds
  `tests/agent2/Test-DqixGpuGridModelSwap.ps1` and registers it. Merged in `4fcc1e0`.
- `487cd90` Exercise animated model swap cancellation under GPU load (Agent 2). The harness now
  follows Jay's sequence. Merged in `c828bd7` (the release head).

### Crash fix detail

The new dump showed `glDrawArrays` through the grid pass while a model swap was deleting the
old vertex buffers. `eb0d11b` disables vertex attribute arrays 0 to 5 before the procedural
grid draw because that grid quad is built from `gl_VertexID` and does not use model attributes.

Harness result on `c828bd7`: 401 assertions, 100 animated GPU renders, 20 browser
create/swap/teardown cycles using Jay's sequence, no crash. The same harness crashed on the
unchanged `32f4c11` renderer. GDI/USER handles rose 0/4 to 18/22, so handle stability is
unproven.

## ROM-free gate on this head

| Field | Value |
| --- | --- |
| Log | `J:\dqix-agent4-gate-c828bd7-2026-12-31\gate.log` |
| JUnit | `J:\dqix-agent4-gate-c828bd7-2026-12-31\gate-junit.xml` |
| Suites | 158 registered, 158 reported |
| Passed | 146 |
| Skipped | 12 suites (15 skip reports) |
| Failed | 0 |
| Exit code | 0 |
| Wall time | 446,774 ms (7 min 26.8 s) |

No skipped suite is counted as a pass. The 12 skipped suites are the unchanged allowlist.

## Skipped suites and why each is allowed

These suites need ROM-derived assets or a real ROM that is not in the gate checkout. The
allowlist lets them skip on a clean checkout; they still have to run on a machine with the
assets. They are not passes on this head.

| Suite | Why it is allowed to skip |
| --- | --- |
| `Test-DqixFontSealedExport` | Missing ROM-prepared font data (`scripts\FONT_MASK_LIBRARY` and `scripts\UNPACKED\data\data\pack_lv5\fi_s7.bin`). The package and banks are built from the ROM and not committed. |
| `Test-DqixMapGeometryContract` | Missing prepared map assets (B01M05, B01M06, B01M07) for geometry export, and no ROM map assets or converter for the glTF scene export. |
| `Test-DqixGpcVerifier` | Missing real packed GP1 and GPC2 sample `scripts\UNPACKED\data\data\effect\ev99_liner.gp1`. Synthetic decoder checks did run. |
| `Test-DqixObg` | Missing ROM-built `scripts\regional-map-evidence\obg-source-layout-proof.csv`. Synthetic OBG checks did run. |
| `Test-DqixOptionalFonts` | Missing private `FONT_MASK_LIBRARY`; 2 optional-font assertions skipped. 21 optional-font assertions passed. |
| `Test-DqixOverlayEvidence` | Missing `scripts\UNPACKED\y9.bin` for the real overlay and runtime-evidence cases. |
| `Test-DqixPlayerPreviewRealSample` | Missing ROM-built player model sample bundle (`DQIX_DATA\evidence\player-model-samples-full-v2\manifest.json`) and a prepared workspace for the headless first-open proof. |
| `Test-DqixPlayerPreviewWorkspaceInventory` | Missing ROM-built `DQIX_DATA\evidence\index\equipment-inventory-index.json`. |
| `Test-DqixPreviewBackground` | Missing font mask bank in `scripts\UNPACKED\data\data\pack_lv5`; the four font-mask export cases did not run. |
| `Test-DqixSymbolNativeAudit` | Missing real ROM file `scripts\Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`; the three tamper refusals did not run. The six synthetic checks did run. |
| `Test-DqixTextureCoverage` | Missing fixture `scripts\TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd`. |
| `Test-DqixTextureEvidence` | Missing native SPR sample `scripts\UNPACKED\data\data\ani\arrow0.spr`; the native SPR and wide-SPR cases did not run. |

## Known gaps

- **Handle counts rise.** The animated GPU swap harness reported GDI/USER handles rose from
  0/4 to 18/22 after 20 browser create/swap/teardown cycles. Handle stability is not proven.
- **Real-Avalonia layouts were never visually verified.** No real window was opened for this
  head by Agent 4; the checks are ROM-free tests, code-level checks and the renderer harness.
  The Slime and F02 acceptance runbooks are updated for this head but not run.
- **The crash was seen in the real window.** The fix is proven at the renderer level: the
  harness passes on `c828bd7` and crashed on the unchanged `32f4c11` renderer. Jay confirmed
  the same scenario is free of crashes on the exe built from this head.
- **12 allowlisted suites skipped.** They need ROM-derived assets not present in this
  checkout; a skip is not a pass.
- **No clean-room run with a local ROM is recorded on this head.** The gate above is the
  ROM-free readiness gate.
- **Tag not cut.** The tag is pending; nothing public is pushed by these notes.

## Verification of these notes

The test exe size and SHA-256 were read from
`J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe`
with `stat` and `sha256sum`. `ProductVersion` was read from the file version info. The gate
counts and skip reasons were read from `gate.log`. Commit ids and titles were read from
`git log e5ce831d..c828bd7f`.
