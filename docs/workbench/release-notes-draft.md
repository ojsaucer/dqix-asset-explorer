# Release notes draft — DQIX portable research workbench

Status: historical draft, not approved release notes. The current correction and
verification record is `execution-2026-10-20/correction-progress.md`, supplemented
by `execution-2026-10-20/parallel-closeout.md`. No candidate is frozen and no new
clean-room or human/DPI acceptance is implied. Older counts and untested-case lists
below are historical until reconciled against the final candidate.

## Portable operation

- A flat application bundle defaults to its contained `DQIX_DATA` workspace. An
  explicitly marked portable layout can use `app/` and `data/` siblings; explicit
  workspace parameters/environment overrides remain supported. The conceptual
  settings/reference directory layout is not a claim that these files all ship.
- Projects live under `projects/<id>/` as `project.json`, `research/`, `generated/`, `outputs/`, optional `rom/`.
- Paths are stored relative to an explicit root; traversal, rooted, and reparse-point paths are rejected.
- Normal browsing and the bounded source-cited pilot need no checkout or network.
  The flat bundle does not ship the default nested reviewed citation index; a
  metadata review packet supplies its own index for the read-only citation CLI.
- Browser shell (Explore/Research), diagnostics, research store, and preparation cache are implemented as testable model layers.

## Migration

- Durable schemas carry `schemaVersion`; unknown newer schemas open read-only or fail clearly, older schemas migrate with backup first.
- Legacy data remains readable/importable; existing LocalAppData/development projects are never migrated without explicit consent.
- Embedded absolute paths in prepared data are enumerated and affected records rebuilt/reconnected instead of disabling integrity checks.

## Backup and recovery

- Project backup copies the whole project with a timestamp suffix; restore replaces the target directory.
- Durable research writes use a temp-write + replace path with a retained transaction
  journal (`.dqix-journal.json`); interrupted saves are detected and require explicit
  recovery. Physical power-loss and exFAT behavior are **not** certified.
- `project.lock` uses a lease with ownership tokens; second instance is rejected; stale
  locks are recoverable by explicit opt-in.
- Synthetic fault injection, cancellation, and recovery tests pass; real disk-full and
  device-disconnect behavior is not exercised.

## Deferred editor work

- Change-set schema is reserved (`changeSetSchemaVersion`) but no editing or application is implemented.
- Compiled-host adoption and mechanical module moves remain deferred pending parity evidence.
- The Research tab is connected in the main viewer and honors save/discard on close. The
  browser shell panes and Explore/Research mode are bound to the real viewer for state
  retention; the navigator/inspector redesign remains deferred. The viewer opens a
  borrowed research store until the user creates/opens a project. There is no project
  auto-load on startup.
- Proposals are local-only; upstream submission and naming acceptance are deferred.

## Known limitations

Untested acceptance-matrix cases (not claimed supported):

- Portable root creation on exFAT; spaces/non-ASCII paths; drive-letter change.
- Read-only folder, low disk, missing dependency, corrupt cache, cancellation, interrupted migration.
- Multiple ROMs; disconnected-source reconnect.
- Controlled startup failure Code 1 end to end (root cause still unknown; not falsely diagnosed).
- Theme/high-DPI/keyboard behavior: manual record captured 2026-10-19. Nav text clipping
  at 150%/200% and missing Alt accelerators were fixed later that day and await owner
  re-verification. Dark theme for the scene/area viewer is fixed in source 2026-10-19;
  pending owner re-verify. Still open: a preview/library render artifact (not
  reproduced in a read-only real-data attempt; see
  `docs/workbench/render-artifact-investigation.md`). Numeric G0
  performance budgets are still not agreed; a full-cohort warm/cold baseline was
  captured 2026-10-19 (`performance-baseline-2026-10-19.md`) and external-drive
  hardware was unavailable.
- Release bundle absence of game data/private receipts/test outputs (source-only bundle
  verified; full binary bundle `RELEASE_BUNDLE_CLEAN_20261020_R3` built and manifest-checked
  2026-10-20; fresh-user package acceptance **passes for the public first-run scope**;
  R2 remains historical partial).
- Fresh-user package (2026-10-20): clean R3 extraction, fresh default-workspace
  preparation (EXIT=0, 34.1 min), default discovery, Textures, Sprites, Maps, Models
  (lazy index), and optional-Symbols behavior pass. `MapSources=268`,
  `FullRowsResolved=268`, 1,446 sprite sources, 8,806 model contexts. See
  `docs/workbench/fresh-user-acceptance-2026-10-20.md`.
- Public map source slice: all 268 OBG sources are indexed with source-byte hashes and
  copied into `TEXTURE_LIBRARY`; real `C01M0001.obg` preview verified with zero native-tile
  admissions; `Test-DqixMapSources.ps1` 13 checks. The R3 fresh preparation produced the
  268-row index with `NativeTileTargets=0`; maps are browse-only and map relocation is
  unverified.
- Symbols are now explicitly optional in source: the launcher uses a private package only
  when present, the viewer defaults to no package with a clear unavailable status, and
  the README says so. The private symbol workflow remains available when installed. The
  fresh R3 GUI reports the explicit unavailable state.
- `RELEASE_BUNDLE_CLEAN_20261020_R3`: 94 files on disk / 93 manifest entries, zip
  1,282,951 bytes, all hashes matched, no game assets or symbol package. The final fresh
  R3 run used the default in-bundle workspace; packaged `-ValidateOnly` with default
  discovery exited 0 with `MapSources=268` and `FullRowsResolved=268`; the actual launcher
  plus packaged GUI checks show Textures/Sprites/Maps/Models and optional-Symbols. Default discovery against
  external prepared data still correctly requires relocation.
- Monster relationship provider tests pass; real-ROM proof still pending (R05). The
  naming pilot now demonstrates one real prepared chain (numeric ID 2, USA/en combat)
  in the viewer, but that is one monster, one prepared workspace, no second-person
  review, no bestiary/animation semantics, and no upstream acceptance.
- Decomp reference index is now generated from the reviewed pilot manifest and the pinned
  checkout `e40c44b` with exact-only matching (12/12 symbols, 13/13 source ranges, 0
  unresolved; deterministic format 2); coverage is limited to that manifest. A read-only
  citation check consumes the index for stored proposal/claim/relationship pins
  (`DqixCitationCheck.cs`/`.ps1`, viewer Research tab + standalone window + CLI, 102
  checks): exact-only, explicit statuses/reasons, no writes, not verification and no
  upstream acceptance. There is still no index updater or upstream submission (R06
  addressed for the reviewed slice).
- G2/G3 end-to-end pilot is partially exercised against real prepared data (numeric
  monster ID 2: viewer investigation -> cited hypothesis -> local review -> export ->
  reopen). The metadata-only second-person review packet and its reviewer round trip are
  implemented and tested synthetically only; no human second-person review or manual
  acceptance has been exercised. A fresh R3 ROM preparation now passes for package
  acceptance, but no fresh-ROM-backed naming investigation has been run; G4 evidence not
  recorded.

## Remaining limitations

- Windows only; packaging implies no new cross-platform support claim.
- Optional sections (fonts, battle UI evidence) may be unavailable in a fresh public workspace.
- Historical Code 1 root cause remains unknown.
- `Reviewed` means locally reviewed, never accepted upstream.
- Gate status: contract/diagnostics/portable/decomp/research/browser/workflow/cache suites
  pass (31/31 workbench gate including prepared-workspace relocation, project source
  reconnect, conservative research schema migration, the minimal repair/reconnect UI,
  the viewer shell binding, the reviewed decomp reference index, the read-only citation
  check and the second-person review packet); packaged startup and release safety pass;
  binary bundle `RELEASE_BUNDLE_CLEAN_20261020_R3` built and manifest-checked
  2026-10-20 (R3: 94 files, no game assets); fresh-user package acceptance **passes for
  the R3 public first-run scope** (R2 remains historical partial/fail); G2–G4 evidence
  remains incomplete.

## Capability status (Stage 3)

| Capability | Status | Evidence |
|---|---|---|
| Portable root defaults and layout | Implemented | `DqixPortableProject` model; startup-portability audit |
| Project directory layout | Implemented | `DqixPortableProject`; completion status P1 |
| Relative path storage and traversal/rooted/reparse rejection | Implemented | `DqixPortableProject` path checks; 22 checks |
| Offline decomp reference index (commit-bound URLs) | Implemented (reviewed, exact-only) | `data/reference-index/reference-index.json` (format 2, `e40c44b`); `DqixDecompReference` generator; 135 + 8 checks |
| Source-bound monster naming pilot | Real-data demonstrated (local hypotheses only) | `DqixMonsterNamingPilot.cs/.ps1`, `dqix-monster-naming-pilot-sources.json`; 39 synthetic + 17 optional private adapter checks; opt-in real-data viewer workflow 23 checks (twice) for numeric monster ID 2 |
| Browser shell model (Explore/Research) | Implemented (synthetic) | `DqixBrowserShellModel.cs/.ps1`; 22 model checks + `Test-DqixViewerShellBinding.ps1` 65 actual-form checks (mode control, shared instance with the research panel, state retention, page-bounded panes, status, stale guard, preview pause) |
| Diagnostics model/helpers | Implemented | `DqixDiagnostics.cs/.ps1`; Get/Export/Summary helpers |
| Research store model | Verified | `DqixResearchStore.cs/.ps1`; 136 checks |
| Preparation cache model | Verified | `DqixPreparationCache.cs/.ps1`; 18 checks |
| Schema version enforcement (durable schemas) | Verified | `DqixResearchStore` validation; contracts tests (17 assertions) |
| Legacy data readability/import | Implemented | `DqixResearchStore` import path |
| Project backup (timestamp suffix) and restore | Verified | `DqixPortableProject` backup/restore; 22 checks |
| Staged writes (temp file then replace) | Implemented | `DqixPortableProject` durable writer; retained transaction journal + explicit recovery tested |
| `project.lock` concurrency guard | Verified | Lock races fixed; ownership-aware release tested |
| Disk-full/disconnect/cancellation preservation | Partial | Synthetic fault injection/recovery passes; physical power-loss/exFAT and device disconnect not exercised |
| `generated/` disposable, never contains research | Implemented | Design and contracts |
| Change-set schema reserved (no editing/application) | Deferred | `changeSetSchemaVersion` reserved only |
| Compiled-host adoption and mechanical module moves | Deferred | Organization plan only; no moves performed |
| Main-form wiring of browser/research UI | Partial | Research tab connected with save/discard on close; Explore/Research shell mode, query/filter/layout/selection/preview-context state and page-bounded panes bound to the real viewer (`Test-DqixViewerShellBinding.ps1`, 65 checks); navigator/inspector redesign and sub-browser pane mirroring still open |
| Scene/area viewer dark theme | Fixed in source 2026-10-19; pending owner re-verify | Local dependency-free `DqixAreaTheme` in `DqixAreaScenes.cs` themes `DqixAreaBrowser` and `DqixAreaAssociationsForm` whole control trees incl. the owner-drawn gallery; viewer propagates `DarkMode` at open on both the map and Models area launch paths; 3D canvas and native pixels unchanged; native ListView headers/scrollbars, ComboBox dropdowns and scrollbars keep system colors; `Test-DqixDarkMode.ps1` 33 assertions |
| Local proposals and review links | Verified | `DqixResearchWorkflow`; 18 checks + 45 actual-control checks (upstream submission deferred) |
| Second-person review packet (metadata only) | Implemented (synthetic mechanics only) | `New-DqixSecondPersonReviewPacket.ps1`; 71 checks + 28-check reviewer probe; explicit redactions, byte determinism, refusal guarantees; no human second-person review executed; CLI-only (no UI wiring) |
| Monster relationship provider (synthetic) | Verified | 39 checks; real-ROM proof pending (R05) |
| Citation check against the reviewed index (read-only) | Implemented (synthetic, reviewed-index exact-only) | `DqixCitationCheck.cs`/`.ps1`; 115 checks + independent 23-check probe; viewer Research tab (`CheckCitations`), standalone window and CLI; explicit statuses/reasons including repository identity before commit; no writes, not verification, coverage limited to the reviewed 12 symbols / 13 source ranges |
| Decomp reference importer | Implemented (reviewed, exact-only) | Reviewed generation from the pilot manifest + pinned checkout `e40c44b`; 135 checks; 12/12 symbols and 13/13 source ranges resolved; scaffold config deleted; coverage limited to the manifest (R06) |
| Source-only release bundle | Verified | Packaging succeeded; full bundle audit pending |
| Packaged startup smoke (synthetic) | Verified | 23 startup checks; `PreparationStarted=False` |
| Clean-room gate (`Test-DqixCleanRoom.ps1`) | Blocked | Process hangs (CPU idle, no output); not completed |
| External-drive and manual acceptance | Partial | External-path/drive simulations pass; manual record: preview/library render artifact open; nav clipping, Alt accelerators and scene/area dark theme fixed in source awaiting owner re-verify |
| Numeric performance budgets | Deferred | Full-cohort warm/cold baseline captured 2026-10-19 (warm startup 23.6-24.1 s, cold 51.35 s, warm search 272.7 ms, peak ~780 MiB); external-drive hardware unavailable; budgets not agreed (R04) |
| Monster provider compile issue (stale) | Verified | Test passed during review |
| Migration with backup before schema change | Implemented (research only, conservative) | v1->v2 plan/apply with retained backup, atomic replace and post-write re-validation (99 checks); incomplete v1 packages stay read-only and Blocked, no invented fields; project schemas have no older version |
| Reconnect/relocation of prepared workspace | Implemented (synthetic + real-shaped probe) | v2 relative pointer, plan/apply repair with backups and hash binding; 87 checks; real external-drive move still deferred |
| Repair/reconnect UI | Implemented (synthetic) | `Open-DqixSourceRepair.ps1` startup prompt + dialog (plan first, never auto-apply); Research tab panel status/connect/clear only through the held session lease; 91 + 53 checks; accepted external sources are retained only for the open session and re-verified per status read; first-source linking and persistent external reconnect remain deferred |
| Embedded absolute path rebind/rebuild | Implemented for prepared pointer/checkpoint | `Repair-DqixPreparedWorkspace.ps1`; future preparation writer still emits v1 until changed |
| Upstream submission and naming acceptance | Deferred | Proposals local-only |
| ROM rebuilding, painting UI, new regional support | Deferred | Out of scope this pass |
