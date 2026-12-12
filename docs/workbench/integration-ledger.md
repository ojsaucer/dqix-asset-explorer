# INT-01 integration ledger

One row per source branch that merged into `csharp-migration`. Every row names the tip that was merged,
what it brings, what it needs, what conflicted, the evidence taken on the integrated tree, and the
defects that remain. The V1 ledger (`v1-task-ledger.md`) keeps the measured history; this page is the
index a later agent reads first.

Merged into `csharp-migration` in the owner's order. The merge command is `git merge --no-ff <tip>`; a
newer whole-file copy never replaces newer work.

| Branch | Tip merged | Modules | Dependencies | Conflicts and decision | Evidence on the integrated tree | Status | Defects |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `v1/01-infrastructure` | `ab51307` (merge `173d59b`) | `Workspace/RuntimeLayout.cs`, `Workspace/WorkspaceContract.cs`, `WorkspaceLocator`, `StartupService`, `Program.cs` single-file start, `DqixMovieTools` staging body, `docs/specs/*`, 17 `tests/v1-01` scripts | `DqixRuntimeLayout`, `DqixWorkspaceContract`, a published single file for 6 suites | `Program.cs`: kept this branch's exception guard and took `Open(args, true)`; `DqixMovieTools`: kept one two-argument overload and the cancel overload, removed a duplicate and one stale `ffmpeg` name; `RELEASE_NOTES`: kept current notes plus a single-file section; census script: took v1/01's 233-line copy | Gate 130 suites, 1 skip; NARC 15; coverage 254; UI smoke 74/77; DarkMode 33; ThumbnailShutdown 63; RuntimeLayout 30 | merged | The model resources now require a converter file at construction (tests name a placeholder). v1/01 shipped 11 test scripts with no registry row; they are `unverified`. |
| `v1/02-catalog` | `08e5bfb` (merge `c81f81a`) | `DqixModelResources.cs` (root and desktop copy), `Initialize-DqixSymbolsHelpers.ps1`, `Test-DqixAreaModelManifest.ps1`, `docs/specs/model-texture-binding.md`, capability page | `DqixAreaScenes.ReadArchive`, the archive area files, `DqixNarc` | `Initialize-DqixSymbolsHelpers.ps1`: kept this branch's superset (NARC, decompressor, cell reader/view). No viewer or cell-view file taken from the branch, by the owner's instruction. Loose own-TEX0 binding and area-archive binding both survive | Gate 130 suites, 1 skip; NARC 15; coverage 254; UI smoke 74; build 10 warnings, 0 errors | merged | The branch's claim of "1,464 more with an image" is not re-measured here; the total model-binding count on the accepted workspace is not part of the gate. |
| `v1/03-census` | `718afdd` | census scripts, docs | none at runtime | none | Gate 130 suites; census measurement re-run | merged | none known |
| `v1/04-shell` | `e25d5d5` (already an ancestor) | `Shell/AnimationsPage.cs`, `Shell/MoviesPage.cs` | `DqixShellLayout`, `DqixWindowTheme` | no merge needed; the page files were already in the tree | wired on 2026-12-11: both pages are tabs, Media nav rows and Navigate items; self-test reports all 12 sections PASS | merged and wired | collision is not in the Maps panel; it is exported as the area `.col2` |
| `v1/05-multimedia` | `96d5bb6` (merge `d313dda`) | `DqixMovieTools` player lock, audio playback rules | FFmpeg with the `mods` demuxer and `mobiclip` decoder | none | branch report: 6 of 6 movie probe runs, 0 stalls; not yet repeated on this tree | merged | a real FFmpeg is absent on this machine, so `MovieOneFile` cannot run |
| `v1/06-desktop` | `cee818a` (merge `3943cf2`) | packed texture banks, Models capture skip, gameplay grid cap, UI smoke panel list | `DqixWorker`, `DqixGameplayData` | smoke panel list and capture merge decisions recorded in §5.26 | UI smoke 69 at merge, 74/77 now; Workers 32; Gameplay cap honoured | merged | the Models tab has no whole-window picture by design (named skip) |

## Rules kept during the integration

1. A branch tip is merged with `--no-ff`; the merge commit names the branch and the decision.
2. A conflict is resolved per hunk. A whole-file copy is used only when it is strictly newer and the
   other side has no change in that file.
3. A new helper is added to `CompileAll2.ps1`, `dqix-release-files.json` and
   `DqixPreparationStages.ps1` in the same commit, or the release and preparation suites fail.
4. Both copies of a ported helper and `tests/workbench/helper-port-drift.json` change in one commit.
5. A suite that cannot run keeps `unverified` and names its blocker. A skip is never a pass.

## Defects carried into the next cycle

- Collision has no panel of its own: the Maps geometry export writes the area `.col2` as a separate
  OBJ and its standing line says the surface is not decoded (GUI-01 note).
- `Test-DqixWorkspaceContract.ps1` passed on 2026-12-12 with 73 checks. The theme moved into
  `workspace.json` (`Preferences.DarkMode`): a legacy `VIEWER_USER_DATA\preferences` file is read as it
  is and migrated by `Upgrade`, and the viewer reads and writes the workspace file when it exists.
  The accepted workspace was not changed.
- The model index cache is in `<workspace>\Cache\ModelIndex` and now hits: 1.4 s from the saved index
  against 32.6-39.1 s rebuilds before the footer fix (2026-12-11). A cold workspace still pays one
  build (PERF-02).
- `Test-DqixMovieStaging.ps1` needs a real `.mods` movie; it finds one under the accepted workspace.
- The capture trial-hide branch is `UNPROVEN` (`Test-DqixCaptureTrialHide.ps1`).
- `artifacts\DQIXAssetExplorer.exe` is a build product, not committed; the single-file suites need it
  rebuilt on the machine that runs them.

## 5.30 - 2026-12-12: the merged tree, the collision layer and the two open blocks

- `v1/01-infrastructure` (`8312f4d`) and `v1/03-census` (`41e293b`, then `89a52d5`) merged without a
  conflict. The archive readers from v1/01 now exist in both helper copies, with the drift record.
- The census is read by header name in `DqixRefusedFamilies.cs` (path, offset and size); its old
  fixed indexes read path 1 and offset 5, which the three added columns shifted. Every other consumer
  already used a header map, including `DqixEventScript.cs`.
- Collision is a labelled switch in the Maps panel (`CollisionLayer`, "Collision layer (.col2)"). The
  geometry export reads each `.col2` beside the area script with `DqixCollision` and writes real
  triangles to `<map>.collision.obj`; `CollisionDecoded` and `GeometryScope` in the JSON report now
  follow the result instead of a standing "not decoded" line. Self-check proves the switch is mounted.
- `ReadArchiveEntry` lost its unused-record refusal in `e8bfb70`; it is restored by name.
- Remaining defect: `Test-DqixAudioBrowser.ps1` fails at its synthetic pool, where entry 1 now reads
  4 notes (`0,0,0,72`) because the entry walks to the end of the shared command area. The assertion
  encodes the older entry-bounded rule. The gate stops there (exit 1) and was not widened.
- Not implemented: the settings move into `workspace.json`. The tree is red on a gate suite and the
  move changes two tests and the workspace contract, so it needs its own green baseline first.
- The splitter GDI+ error is guarded: `DqixThemedSplit` drops a resize with no room and records a
  refused paint instead of showing the error. `tests/ui/Test-DqixThemedSplit.ps1` proves it with 13
  checks and no window shown.
- PERF-02: `-PerformanceProbe` now prints the eight agreed numbers as `PERF|<name>|<ms>`, and
  `Test-DqixPerformance.ps1` writes them to a CSV and a Markdown table and fails when a name is
  missing. Run on the accepted workspace 2026-12-12: workspace open 4,987 ms (9,416 asset rows),
  cold catalog build 6,520 ms, archive expand 12 ms, sound list 29 ms, model to glTF 140 ms. Three
  rows are `not measured: needs window`: cold start to first window visible, first frame of a model
  preview, one texture page. Runs vary with machine load; the earlier run of the same build gave
  4,464/6,374/21/10/125 ms.
- `-StartupProbe` hung for 400 s with an empty log on 2026-12-12 and no suite used it, so it is
  retired: the code is removed and `-PerformanceProbe` is the one measurement path. The cause was not
  pursued, by owner decision.
