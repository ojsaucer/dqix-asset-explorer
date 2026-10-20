# Fresh-user packaged acceptance — 2026-10-20

Status: **PARTIAL / FAIL for full-tab acceptance.** The core 2D texture/sprite path
and the Models tab pass. The R2 preparation pipeline does not produce map sources, and
the public bundle omits the optional symbol package. Source-level fixes for both are
recorded below; R2 itself was not rebuilt.

## Environment

- Bundle: `RELEASE_BUNDLE_CLEAN_20261020_R2` (historical run; R3 follow-up below)
- Extracted archive: `%TEMP%\opencode\dqix-fresh-user-20261020-025702`
- Extracted manifest: **92/92 files**, 0 hash mismatches; no `DQIX_DATA` existed before
  preparation.
- ROM: `Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`
- ROM SHA256: `A5BBE96F69256D973C145D92E69BB8813B6F07EDF28ABFD9D69B9C2C75599B32`
- ROM identity: supported, `YDQE` / `DRAGONQUEST9`.

## Preparation

Command (non-interactive fresh-user path):

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Prepare-DqixWorkspace.ps1 `
  -RomPath "<reference USA ROM>" -NoGui
```

Result: **EXIT=0**, about 40 minutes; the preparation log ends with
`Preparation complete: launcher validation passed.` The actual packaged launcher was
validated in a fresh child process with exit 0.

Prepared pointer:

- `DQIX_DATA\a5bbe96f69256d97\prepared-workspace.json`
- ROM identity matches the supplied ROM.
- Checkpoint hash matches the pointer.
- Checkpoint status `validated`, `ArtifactValidated=True`,
  `PublicationPerformed=False`.
- `CanonicalAssets=15961`, `Occurrences=20954`, `SpriteSources=1446`,
  `MapSources=0`, `FullRowsResolved=0`.
- Model inputs are present in `TEXTURE_EXPORT\files.csv` (**13,105** `.nsbmd` rows).
  `TEXTURE_LIBRARY\assets.csv` is a texture table and is not the model index.

## Startup

- Default discovery with no `-CheckpointPath` and no `-RomPath` finds the prepared
  checkpoint from the bundle's `DQIX_DATA`.
- `Start-DqixTextureViewer.ps1 -RomPath <rom> -ValidateOnly` exits 0 both with and
  without the VBS symbol arguments.
- The actual GUI launches and is visible; the Textures tab is populated and responsive.
- The Models tab populates after its lazy index completes. The first capture at roughly
  20 seconds was premature; a capture after about 2.5 minutes showed model contexts with
  the first context ready.

## Passing scope

- Archive extraction and release manifest integrity.
- Packaged dependency closure.
- ROM preparation, checkpoint activation, and launcher validation.
- Default checkpoint discovery.
- GUI launch and 2D texture browsing.
- 1,446 sprite sources are present in the prepared catalog.
- Models tab: the lazy index reads `TEXTURE_EXPORT\files.csv` (13,105 `.nsbmd` rows);
  model contexts appear and the first context is ready. This is GUI-level availability,
  not the private full model-preview certification, which is fixture-bound to the
  113,340-asset checkpoint.

## Gaps found

### 1. Maps are empty

The source data is present: `TEXTURE_2D\files.csv` contains **268** minimap OBG rows and
`TEXTURE_EXPORT` contains **268** `.obg` files. The public preparation pipeline has no map
candidate stage, and the bundle does not contain `Get-DqixObgCandidates.ps1` or the
private `binding-review-audit-20261013\coverage.csv` ledger that script requires.
The checkpoint therefore has `MapSources=0`; the Maps tab shows an empty preview and
retains a stale texture status line.

### 2. Symbols are optional

The R2 launcher unconditionally passed the private
`SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J` package, which is not in the public bundle.
The Symbols tab failed closed with a visible missing-path message; startup itself still
succeeded. The source policy now treats Symbols as optional: the launcher passes the
private package only when the folder exists, the viewer defaults to no package, and the
tab reports `Symbols unavailable: No optional symbol evidence package is configured.`
The public README now describes Symbols as optional. This policy is not in R2.

### 3. Fonts/Battle UI

These remain optional as documented and are not counted as a failure.

## Source follow-up — map slice

After this acceptance run, the public preparation gained a bounded map-source stage:

- `Export-DqixMapSources.ps1` reads the complete 268-row minimap OBG inventory,
  parses each native source, and binds each row to the source bytes by SHA256.
- The `maps` stage writes `TEXTURE_MAPS\obg-sources.csv` and a source-only summary;
  the library stage copies the index into `TEXTURE_LIBRARY` so the checkpoint carries
  `obg-sources.csv`.
- Scope is **browse-only**: no native tile admissions, no private coverage ledger, no
  inspection PNGs, and no assembled replacement assets. The viewer renders the assembled
  map preview directly from each hash-verified OBG source.
- Real-data verification on the fresh workspace: **268** sources, **0** native tile
  targets; `C01M0001.obg` previewed at 200 x 248 with 719 tiles and status
  `Preview only - ... 0 of 719 original tiles available. source-preview-only.` The
  preview capture is `%TEMP%\opencode\dqix-public-map-preview.png`.
- `Test-DqixMapSources.ps1` covers the exact 268-source gate, hash-bound rows,
  source-only output, and fresh-output/incomplete-corpus rejection: **13 checks**.
- This slice is **not in `RELEASE_BUNDLE_CLEAN_20261020_R2`** and the existing fresh
  checkpoint was not rebuilt. The R2 Maps tab therefore remains empty until the next
  bundle build and fresh preparation. `OBG` source paths are absolute, so prepared-
  workspace relocation with maps is not yet verified.

## Source follow-up — symbol policy

- `Open-DqixTextureViewer.vbs` now checks for the optional
  `SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J` folder before passing its package/hash
  arguments. A public bundle without the folder does not pass a private package.
- `Start-DqixTextureViewer.ps1` defaults to no symbol package; `DqixSymbolBrowser`
  reports `Symbols unavailable: No optional symbol evidence package is configured.`
  and disables symbol tools instead of resolving a missing path.
- The private package workflow remains available when the folder is present;
  `Test-DqixSymbolCandidates.ps1` still passes its launcher-pin checks (140 checks) and
  `Test-DqixSymbols.ps1` passes 206 checks.
- A real prepared-workspace probe with no package navigated to Symbols and reported the
  configured-unavailable status without a null/preview failure.
- This policy is **not in R2**; the package must be rebuilt before public acceptance.

## R3 package verification

`RELEASE_BUNDLE_CLEAN_20261020_R3` was built from the reviewed source after the map and
symbol slices:

- **94 files** on disk, **93 manifest entries** (92 source files + the pinned Apicula
  tool), zip **1,282,951 bytes**; every manifest hash matched. No game assets and no
  symbol package are included.
- Packaged `Start-DqixTextureViewer.ps1 -CheckpointPath <real fresh map checkpoint>
  -ValidateOnly` exited **0**: `CanonicalAssets=15961`, `Occurrences=20954`,
  `SpriteSources=1446`, **`MapSources=268`**, **`FullRowsResolved=268`**.
- Packaged GUI captures show the Maps tab populated with real map names and the Symbols
  tab reporting `Symbols unavailable: No optional symbol evidence package is configured.`
  (`%TEMP%\opencode\r3-maps.png`, `%TEMP%\opencode\r3-symbols.png`).
- This is **not** a fresh preparation run. The map file was generated from the existing
  fresh `TEXTURE_2D\files.csv` and copied into the existing library; R3's
  `Prepare-DqixWorkspace.ps1` has not been run end-to-end. The next acceptance action is
  a fresh ROM preparation with R3, which requires explicit owner approval.
- R3 default discovery against a pointer copied into the package correctly refused to
  treat the external prepared data workspace as in-scope (`relocation is required`); the
  validation above used an explicit checkpoint. Do not claim R3 default discovery until
  a fresh in-scope preparation is run.

## Verdict

Do **not** mark the fresh-user packaged acceptance gate passed. The public bundle is a
working Textures/Sprites/Models browser, but Maps and Symbols do not meet the current
README/feature claims. The owner selected the fix path. The map source and optional-
symbol policy slices are verified in source, and R3 package verification passed against
the existing prepared data. The remaining acceptance action is a fresh ROM preparation
with R3 and default discovery, which requires explicit owner approval.

No production code was changed by this acceptance run; subsequent slices update the
package and this record.

## Evidence

- Preparation log:
  `%TEMP%\opencode\dqix-fresh-user-20261020-025702\fresh-user-preparation.log`
- GUI captures:
  `%TEMP%\opencode\dqix-fresh-captures-8b80f53e401f4dd8a79c92d009e36661\`
  (`textures3.png`, `maps3.png`, `models2.png`, `symbols2.png`)
- Completed Models capture: `%TEMP%\opencode\dqix-fresh-models-after150.png`.
  The earlier `models2.png` was taken before lazy indexing finished and is not evidence
  of an empty Models tab.
- Map source slice: `%TEMP%\opencode\dqix-public-map-preview.png`,
  `Test-DqixMapSources.ps1` (13 checks), and the real `obg-sources.csv` in
  `%TEMP%\opencode\dqix-map-sources-real-90525304a8944dbb953634b9955e69e9`.
- Symbol policy: `Test-DqixSymbols.ps1` 206 checks;
  `Test-DqixSymbolCandidates.ps1` 140 checks; real no-package probe reported
  `Symbols unavailable: No optional symbol evidence package is configured.`
- The GUI was left open on the Models tab for owner inspection; it was not closed by
  the test.
