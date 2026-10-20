# Fresh-user packaged acceptance — 2026-10-20

Status: **PARTIAL / FAIL for full-tab acceptance.** The core 2D texture/sprite path
passes. The public preparation pipeline does not produce maps or models, and the public
bundle does not contain the symbol package hardcoded by the launcher.

## Environment

- Bundle: `RELEASE_BUNDLE_CLEAN_20261020_R2`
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

## Startup

- Default discovery with no `-CheckpointPath` and no `-RomPath` finds the prepared
  checkpoint from the bundle's `DQIX_DATA`.
- `Start-DqixTextureViewer.ps1 -RomPath <rom> -ValidateOnly` exits 0 both with and
  without the VBS symbol arguments.
- The actual GUI launches and is visible; the Textures tab is populated and responsive.

## Passing scope

- Archive extraction and release manifest integrity.
- Packaged dependency closure.
- ROM preparation, checkpoint activation, and launcher validation.
- Default checkpoint discovery.
- GUI launch and 2D texture browsing.
- 1,446 sprite sources are present in the prepared catalog.

## Gaps found

### 1. Maps are empty

The source data is present: `TEXTURE_2D\files.csv` contains **268** minimap OBG rows and
`TEXTURE_EXPORT` contains **268** `.obg` files. The public preparation pipeline has no map
candidate stage, and the bundle does not contain `Get-DqixObgCandidates.ps1` or the
private `binding-review-audit-20261013\coverage.csv` ledger that script requires.
The checkpoint therefore has `MapSources=0`; the Maps tab shows an empty preview and
retains a stale texture status line.

### 2. Models are empty

The fresh workspace contains **0** `.nsbmd` files under `UNPACKED` and **0** model rows in
`TEXTURE_LIBRARY\assets.csv`. The private fixture expects 4,480 model contexts, but the
public preparation pipeline has no model extraction/index stage. The Models tab opens
empty.

### 3. Symbols are unavailable

`Open-DqixTextureViewer.vbs` hardcodes
`-SymbolPackageRelative SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J`, but that package is
not in the public bundle. The Symbols tab fails closed with a visible
`Symbols unavailable: Could not find a part of the path ...` message; startup itself
still succeeds. This is graceful but contradicts the README's Symbols claim.

### 4. Fonts/Battle UI

These remain optional as documented and are not counted as a failure.

## Verdict

Do **not** mark the fresh-user packaged acceptance gate passed. The public bundle is a
working 2D texture/sprite browser, but Maps, Models, and Symbols do not meet the current
README/feature claims. The next decision is to either:

1. extend the public preparation/release to include map, model, and symbol inputs, or
2. explicitly narrow the public scope and README to the 2D texture/sprite path, and stop
   passing a private symbol package from the VBS launcher.

No production code was changed by this acceptance run.

## Evidence

- Preparation log:
  `%TEMP%\opencode\dqix-fresh-user-20261020-025702\fresh-user-preparation.log`
- GUI captures:
  `%TEMP%\opencode\dqix-fresh-captures-8b80f53e401f4dd8a79c92d009e36661\`
  (`textures3.png`, `maps3.png`, `models2.png`, `symbols2.png`)
- The GUI was left open on the Textures tab for owner inspection; it was not closed by
  the test.
