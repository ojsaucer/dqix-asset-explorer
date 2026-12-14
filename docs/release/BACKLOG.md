# Backlog, V1.0 integration

The one backlog for the release branch. An item leaves this file when a commit and a check close it.
`docs/workbench/post-release-backlog.md` is a different list: it holds work that is out of V1.0 scope.
`docs/release/STATUS.md` keeps the current facts; this file keeps the open work.

Owner key: A1 integration, A2 readers, A3 window, A4 QA.

## 2026-12-14, the area-scenes suite was split, not dropped

`Test-DqixAreaScenes.ps1` holds two kinds of check. The synthetic ones (script header, rejected malformed
scene and pattern headers, raster addressing) need no ROM and stay in the ROM-free gate. The real ones read
F02, S03 and B01M05 from the unpacked map tree, so they need a prepared workspace and exit 2 with NOT RUN
without one. The real ones are now their own entry, `Test-DqixAreaScenesReal.ps1`, classified
`real-checkpoint`; the synthetic ones keep the gate entry. The gate runs 134 suites. Real result: 56
checks, exit 0, on `b-0cf8eb52468f`, the accepted clean build prepared 2026-12-14. The first real run was
on `b-251d452f2153`, the workspace A2 damaged; the map tree in it was intact, and the record says that
workspace was not clean.

## Gap 2 closed, 2026-12-14: the Movies page lists from the build catalog

The Movies page built its rows with a recursive `*.mods` walk of the whole workspace, so it showed 36
rows in a workspace that held six movies in six build folders. The page now reads
`TEXTURE_EXPORT\files.csv` through `DqixMovieCensus.Read`, the same reader `-FamilyProbe movie` uses,
and `Directory.GetFiles` and `Directory.EnumerateFiles` are gone from that path. It came in with
`fix/gap2-movies-catalog` at `0ae02cd`. New suite `tests/v1-01/Test-DqixMovieCatalogPage.ps1`: 27
checks, 0 failed, exit 0 on `a5bbe96f69256d97/b-0cf8eb52468f`; with a build that is absent it prints NOT
RUN and exits 2, so it is registered `real-checkpoint` and the gate stays at 134 suites.

Evidence, at the labels the record already carries: discovery, identification, structural decode and
original extraction are confirmed for all six movies; standard export is confirmed for TD only
(6,904,431 bytes, 256x192, 12 fps, `mp4 decode: exit 0 with no error`); the other five exports are read
from a record; meaningful in-app preview is **NOT tested**, because it needs a window; the full
intersection is **NOT tested**.

Unruled, not fixed here: `-MovieProbe` throws at its own `Application.SetUnhandledExceptionMode` line
(`src/DqixDesktop/Program.cs:570`) after a successful export and decode. Agent 3 could not compare
against the base build, so the cause is not known; the line is left alone.

## Blocks a fresh user

| # | Item | Owner | Why it blocks | Evidence of the state |
|---|---|---|---|---|
| 1 | The one-file app cannot find the map converter, and waits blind for it | A3, then A1 | A fresh ROM can start preparation and then stall at the map stage | `fix/p0-selftest-map-wait` holds `4b45ead`, `ba280f2`, `239ec5b`, `2fabb19`; not merged. A3 finishes the three clean-test faults. |
| 2 | Build identity: a stage folder can be reused without proof that the current code writes the same output | A1 | A prepared build can mix old output with new code | `Test-DqixBuildIdentity.ps1` refuses a folder nothing accounts for (`fe1e24c`). The receipt-vs-current-key check is still open. |
| 3 | The map resolver returns 268 rows of a 15,680-row catalog | A3 | The model index starts nearly empty | `STATUS.md`, P1 |

## Release records and infrastructure

| # | Item | Owner | Note |
|---|---|---|---|
| 4 | Replay of `v1/01` (cancel and containment) and `v1/04-qa` (refusal proofs) | A1 | One commit group at a time, gate after each. See `BRANCH-RECONCILIATION.md`. |
| 5 | Transport and distribution of the 300 MB exe | owner | **Stopped by directive on 2026-12-14.** Distribution is a release requirement, not a development step. The chunked probe failed on `piece-0181` with the same TLS error as one large send, and the job is removed from CI. |
| 6 | Byte-for-byte reproducibility of the portable exe | A1 | Not measured. The version string carries the commit, so a same-commit double build is the only honest test. |

## Feature work, after Phase 0 closes

| # | Item | Owner | Branch |
|---|---|---|---|
| 7 | Batch export (`-ExportAll`, textures, music, volume) | A3 | `v1/04-shell` `265d8ac`, `00af047`, `61239b6`, `b32245d`, `da71d81` |
| 8 | Sprite export volume and audio page completion | A3 | `v1/04-shell` `16b9d64`, `ab0ff5d`, `3da33cc` |
| 9 | Scenario text page and `SCRIPT_STRINGS` in the page and the export | A2, A3 | `v1/03-census` `29433b7`, `58d0250`; the stage and `Export-DqixScriptStrings.ps1` already exist |
| 10 | Movie pacing correction | A3 | `v1/04-shell` `555cbae`, `89037d2` |

## Carried by the merge of `fix/p0-selftest-map-wait` (f242782), 2026-12-14

A gap, never a pass: `Test-DqixLibraryStage.ps1` is not reported, because the library has the same
pixels at a different stored resolution.

## Replay, 2026-12-14

Taken, one commit each, with the targeted test named:

| Piece | From | Test that ran |
|---|---|---|
| FFmpeg stops at once on a movie cancel | `v1/01` `af4eaf7` | `Test-DqixMovieStaging.ps1` 13 checks 0 failed; `Test-DqixExportSafety.ps1` 22 assertions |
| A stopped or failed map export removes its fresh folder | `v1/01` `c47e517` | `Test-DqixMapGeometryContract.ps1` 10 checks |
| Library output refuses a junction; both viewer copies name the removed folder | `v1/01` `2398cc7` | build 0 errors; `Test-DqixExportSafety.ps1` |
| Refusal-sentence check and F-09 call site | `v1/04-qa` `783818d`, `18bf7ea` | **Nothing to take**: `tests/qa/Check-DqixRefusalWording.ps1` and `Check-DqixKnownDefects.ps1` are identical to the branch tip in this tree. Only the branch's report pages are missing |

Left out, with the reason:

| Item | Why it is left out |
|---|---|
| `v1/04-shell` `97325a9` (every row bound to the member it came from) | It conflicts with `Test-DqixRowOwnership.ps1` in this tree. Two row-ownership rules would stand at once. Settle which one is the rule before either goes in. |
| `v1/01` `Program.cs` cancel-sweep switches and `tests/v1-01/Test-DqixCancelSweep.ps1` | The test drives `-CancelSweep` style switches that this head does not have. Adding them means new switches in `Program.cs`, which A3 is in for the map converter. |
| `v1/01` token-aware ROM read (`DqixRomImport.Read(romPath, token)`) and the Apicula stop | Preparation and startup path. A3 is in that path now; one agent at a time. |
| `v1/01` `Test-DqixTextureWrites.ps1` | A new `Test-Dqix*.ps1` needs a `tests/registry.json` entry and a gate hook; it does not come in with a one-line replay. |

## Kept as reference, not as work

- `research/unidentified` (6 commits): `.col2` and BMBL notes. The reader in the tree wins.
- `dotnet10-compat` (1 commit): a `WFO1000` suppression the tree does not need.
- `checkpoint/*` (8 commits): unreviewed snapshots, captured as-is.
