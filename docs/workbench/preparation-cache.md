# Preparation cache and incremental reuse

The compiled helper cache used by the gate and tests (`DQIX_COMPILE_CACHE`) is
separate from the preparation stage cache described here; see
[helper-compile-cache.md](helper-compile-cache.md).

Status: implemented and gate-verified on 2026-12-08; stage identity and
relative-path contracts updated 2026-12-18. ROM-free acceptance:
`Test-DqixPreparationIncremental.ps1` (631 checks) and
`Test-DqixPreparationContracts.ps1` (35 checks). This document records the
dependency map, the identity model, and what is deliberately still not done.

## The defect this replaces

Before this change `Invoke-DqixRomPreparation.ps1` computed one fingerprint over
**every** release-allowlisted file plus the pinned tool, and its first 12 hex
characters named the `b-*` build directory. Every stage receipt also had to match
that single value.

Consequences:

* Editing the viewer form, a research panel, a launcher or `README.md` changed
  the fingerprint, so the next preparation created a **new build directory** and
  re-ran all eleven stages.
* Because the build directory *was* the cache key, stage reuse could only happen
  inside one directory. There was no way to reuse a verified `UNPACKED` tree in a
  later build.
* `-Force` added a random suffix, guaranteeing a cold start.

Evidence from the owner workspace (`DQIX_DATA/a5bbe96f69256d97`) before the
change: two build directories from the same morning.

| Build | Fingerprint prefix | Stage receipts | Content |
|---|---|---|---|
| `b-72d226a18304` | `72d226a18304` | 1 (extraction) | `UNPACKED`, 260 MB, interrupted |
| `b-b174f8608d15` | `b174f8608d15` | 11 (complete) | full pipeline, checkpoint |

Both were produced within five minutes of each other from the same ROM; only
application files differed.

## Identity model

`DqixPreparationStages.ps1` is the single authority. It declares, per stage, the
output directory, the upstream stages whose receipts it consumes, and the exact
files whose contents can change that stage's output.

| Identity | Inputs | Used for |
|---|---|---|
| Source | full ROM SHA256 + region/revision + extraction schema | ROM scope directory `DQIX_DATA/<romhash16>` |
| Data | ROM SHA256 + union of all declared stage dependencies | **build directory name** `b-<12>` |
| Stage | ROM SHA256 + that stage's dependencies + upstream stage keys | receipt validation, reuse decisions |
| Application | every release-allowlisted file + pinned tool | release evidence, recorded in the pointer |

The data fingerprint is the union of every stage's declared dependencies, so a
stage key can never change while the build name stays the same. Files that
cannot change prepared bytes are named explicitly in
`Get-DqixPreparationApplicationFiles`; anything else must belong to a stage or
the identity model throws.

`Invoke-DqixRomPreparation.ps1` is not a stage dependency: it is generic staging,
capture, verification and activation code. The invocation that produces each
stage's bytes lives in the registry, so changing how a stage is produced always
changes that stage's key.

## Stage dependency map

`shared` = `DqixPreparationStages.ps1` (declares the invocation), present in every
stage.

| Stage | Directory | Upstream | Dependencies |
|---|---|---|---|
| extraction | `UNPACKED` | — | `Extract-DqixRom.ps1`, `DqixRomImport.cs` |
| fonts | `FONT_MASK_LIBRARY` | extraction | `Export-DqixFontMasks.ps1`, `DqixFileSafety.ps1`, `Initialize-DqixSymbolsHelpers.ps1`, `DqixFontMaskExtractor.cs`, `DqixFonts.cs` |
| symbols | `SYMBOL_LIBRARY_ROM` | extraction | `Export-DqixRomSymbols.ps1`, `Initialize-DqixSymbolsHelpers.ps1`, `DqixRomSymbolExtractor.cs`, `DqixSymbols.cs`, `DqixGraphics.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs`, `DqixArchiveExtraction.cs` |
| textures | `TEXTURE_EXPORT` | extraction | `Export-DqixTextures.ps1`, `Verify-DqixDependencies.ps1`, `Extract-DqixRom.ps1`, `DqixRomImport.cs`, `DqixArchiveExtraction.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs` |
| 2d | `TEXTURE_2D` | textures | `Export-Dqix2D.ps1`, `DqixGraphics.cs` |
| maps | `TEXTURE_MAPS` | 2d | `Export-DqixMapSources.ps1`, `DqixWorkspace.ps1`, `DqixFileSafety.ps1` |
| candidates | `TEXTURE_CANDIDATES` | 2d | `Get-DqixTextureCandidates.ps1`, `DqixGraphics.cs`, `DqixGraphicsAdmission.ps1`, `DqixTextureEvidence.cs`, `DqixWorkspace.ps1`, `dqix-sprite-layout-evidence.json` |
| context | `TEXTURE_CONTEXT` | candidates | `Set-DqixCandidateContext.ps1`, `dqix-context-rules.json`, `dqix-language-evidence.json` |
| metadata | `TEXTURE_METADATA` | textures, 2d, context | `Add-DqixReplacementMetadata.ps1`, `Add-DqixVerifiedRawMetadata.ps1`, `DqixAssetContainers.cs`, `DqixGraphics.cs`, `DqixTextureEvidence.cs`, `DqixRawMaterialContext.cs`, `dqix-asset-links.json` |
| library | `TEXTURE_LIBRARY` | metadata, maps | `Build-DqixTextureLibrary.ps1`, `DqixTextureCatalog.cs`, `DqixCatalogIntegrity.ps1`, `DqixGraphicsAdmission.ps1`, `dqix-language-evidence.json`, `dqix-sprite-layout-evidence.json` |
| checkpoint | `checkpoint` | library, fonts, symbols | `New-DqixRomCheckpoint.ps1`, `DqixCatalogIntegrity.ps1`, `DqixFileSafety.ps1`, `DqixGraphics.cs`, `DqixTextureCatalog.cs`, `DqixResourcePackages.ps1`, `DqixWorkspace.ps1`, `DqixPreparationFiles.cs` |

`Get-DqixObgCandidates.ps1` is referenced by candidate research but is not in the
release allowlist, so it is not a shipped stage dependency.

## Reuse rules

A stage is reused from another build only when all of the following hold:

1. the donor receipt is schema 1, for the same stage, the same ROM, the same
   output directory, and a **matching stage key**;
2. the donor output directory exists and its receipt lists at least one file;
3. after copying, every copied file matches the donor receipt's SHA256 and the
   copied file set is exactly the receipt's set (no extra, missing or duplicate
   files);
4. no copied text output (`.csv`, `.json`, `.txt`, `.xml`, `.html`, `.js`, `.md`,
   `.log`) contains the donor build's absolute path, because outputs must stay
   bound to the active data root.

A failed reuse deletes only the directory this run created, then executes the
stage normally. The donor is never modified. A receipt inside the active build
with a different stage key is still a hard error, not a silent rebuild.

The launcher validation and the final fresh re-hash of all data files are
unchanged: a stage is never activated on stale or unverified bytes.

## Plan mode

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Prepare-DqixWorkspace.ps1 `
    -RomPath <rom> -Workspace <data-root> -Plan
```

Reports the ROM identity, both fingerprints, the build directory, and each
stage's structural decision (`hit`, `stale`, `reuse` + donor, or `run`), and
writes nothing. It is structural: stage bytes are verified when preparation
actually runs. `-Plan` never prepares implicitly and never replaces `-Force`.

## Measured behaviour

All measurements from the owner workspace on this machine. Preparation figures
are the recorded stage receipts of the completed build `b-b174f8608d15`.

### Where a full preparation spends its time

| Stage | Produced | Files written |
|---|---|---|
| textures | 507.7 s | 77,036 |
| candidates | 472.0 s | 23,466 |
| library | 312.0 s | 32,132 |
| 2d | 225.9 s | 13,337 |
| checkpoint | 216.4 s | 1 |
| metadata | 180.2 s | 3 |
| context | 77.7 s | 3 |
| extraction | 35.8 s | 7,521 |
| fonts | 13.8 s | 540 |
| maps | 11.6 s | 2 |
| symbols | 7.2 s | 120 |
| **total** | **2,060 s (~34 min)** | |

### What each mechanism is actually worth

| Measurement | Value |
|---|---|
| Application-only edit (viewer, research, launcher, README) | 0 s of data work; the build directory, every stage receipt and every byte are reused |
| Reuse a verified extraction stage instead of producing it | 12.5 s verify vs 35.8 s produce (7,521 files, 244 MB) |
| Best case for reuse of all independent early stages | ~57 s (extraction + fonts + symbols) |
| `-Plan` end to end (119 release files + 256 MB ROM hashed, read-only) | 9 s |

This corrects an earlier framing in this document. Stage reuse by donation is
worth roughly a minute, not a rebuild: extraction, fonts and symbols are the
cheap stages. The large win is the identity split — an application-only edit
costs nothing instead of 34 minutes — and that is what the change delivers.

### Startup (the handoff's separate instrumentation target)

`Start-DqixTextureViewer.ps1 -CheckpointPath <checkpoint> -ValidateOnly`:

| Case | Wall time |
|---|---|
| Warm startup cache (existing `VIEWER_USER_DATA\startup-cache`) | 19.4 s |
| Cold startup cache (fresh `-CacheDirectory`) | 23.6 s |

So rebuilding the startup index costs about **4 s**. On a warm hit the launcher's
own phase log reports:

| Phase | Time |
|---|---|
| Reading checkpoint | 0.06 s |
| Compiling verified viewer helpers (`Add-Type`, ~70 files) | 2.78 s |
| Verifying ROM-bound package hashes (receipts, manifests, 592 package files, every manifest source) | 2.45 s |
| Decoding every font mask and symbol candidate (539 masks, 53 candidates) | **11.75 s** |
| Verifying sprite-layout approvals | 0.12 s |
| Verifying the four catalog manifests (first pass only now) | ~0.8 s |

The launcher previously reported the two middle steps as one phase. The split is
now permanent, so the progress window distinguishes "verifying hashes" from
"decoding", and the timings above are separated by the log itself.

### Kept: the exhaustive decode (measured rejection)

Against a floor of about 21 s, the ROM-bound step breaks down as **2.45 s of hash
verification** and **11.75 s of decoding**. The decode calls `ReadNative` for every
font mask and every symbol candidate, so per image it re-hashes the file and, for
symbols, re-hashes every source and evidence input — on top of what
`Confirm-DqixResourcePackages` already verified.

That overlap is not redundancy that can be dropped. The two steps prove different
things:

| Step | Proves |
|---|---|
| Hash verification | The bytes are exactly the ones preparation produced and the checkpoint pinned: receipts, manifests, all 592 package files, and every manifest source. |
| Exhaustive decode | The *current* decoder can read those bytes: `DqixFonts.cs` / `DqixSymbols.cs` still parse every mask and compose every candidate context, and geometry/`VerifyInputs` still hold. A hash cannot catch a decoder or format regression, because the bytes would still match. |

Options considered and rejected now, with their numbers:

| Option | Saving | Why not taken |
|---|---|---|
| Decode a bounded sample per package | ~11 s | Trades per-entry coverage for speed; a mask that fails only at entry 500 would surface when the user clicks it instead of at startup. Not a redundancy finding, so it stays a correctness decision. |
| Skip the decode when the decoder helper hashes are unchanged | ~11 s | Needs a durable receipt (new schema) to remember that a given decoder already decoded this package. That is a reviewed design, not a startup tweak. |
| Parallelise the 592 decodes | ~8 s (estimate, unmeasured) | Threads in the startup path that hands a library to the UI thread, for a once-per-session cost. An estimate is not evidence, so it is not claimed. |

Decision: **keep both steps**. The decode is the only check that the shipped viewer
can still read the shipped package, and the recorded split is now the budget any
future proposal has to beat.

### Removed: the second hashing pass over every startup input

`DqixViewerStartup.Load` hashed every authoritative input twice: once to build the
cache key while comparing against the checkpoint's expected SHA256, then again
over the same retained streams just before returning (phases `startup.hash-final-pass`,
logged as "Rechecking …").

| Measurement | Value |
|---|---|
| Second pass, from the launcher's phase log | 1.54 s (0.82 assets.csv, 0.20 occurrences, 0.23 candidates, 0.22 review, 0.09 helpers) |
| Warm start before removal | 22.1 s |
| Warm start after removal (two runs) | 20.9 s, 21.0 s |
| "Rechecking" phases after removal | 0, with `Status=verified`, `CacheState=warm` |

The pass is genuine duplication rather than a guard, because it cannot observe
different bytes. Every input is opened with `FileShare.Read` and held until the
`finally`, and Windows enforces both directions (measured with a probe): while the
startup holds such a handle, a write open is refused; and if a writer already holds
the file with share `ReadWrite`, the startup's read open fails outright. A file
that could change is therefore never the file being read. The pin against the
checkpoint's expected SHA256 in the first pass is unchanged, so a tampered input
still fails loudly with `AUTHORITATIVE HASH MISMATCH` before any cache is trusted.

The code comment records the dependency: if that share mode is ever relaxed, the
second pass must come back.

Narrowing the startup-cache binding would therefore save at most ~4 s and would
risk serving a stale index. **Not done, deliberately.** The dominant startup cost
is the exhaustive decode of the ROM-bound package (11.75 s of the ~21 s start),
which the hashes cannot replace; making it cheaper needs a reviewed, measured
correctness contract, not a cache-key change.

## Acceptance matrix (all ROM-free)

`Test-DqixPreparationIncremental.ps1` asserts:

| Scenario | Expected | Result |
|---|---|---|
| No change | identical data, application and every stage key | pass |
| Viewer / research / launcher / README / preparation-cache edit | data identity and every stage key unchanged; application identity changes | pass |
| Extraction decoder (`DqixRomImport.cs`) | every stage key changes | pass |
| 2D decoder (`Export-Dqix2D.ps1`) | extraction, fonts, symbols unchanged; 2d and its dependents change | pass |
| Evidence input (`dqix-sprite-layout-evidence.json`) | upstream stages unchanged; candidates and dependents change | pass |
| Different ROM | every stage key changes | pass |
| Missing or empty dependency hash | identity throws | pass |
| Every release file classified exactly once | identity throws on gaps, duplicates, or app-only stage dependencies | pass |
| Matching donor | stage not executed; content and receipt recorded as `reused`; donor untouched | pass |
| Second run in the same build | receipt verified, action not executed | pass |
| Different stage key | donor refused, stage executed | pass |
| Corrupted donor | reuse rejected, stage executed, no stale content left | pass |
| Donor output containing its own path | reuse rejected, stage executed | pass |
| Tampered receipt in the active build | hard error retained | pass |
| Plan | deterministic, reports reuse/hit, creates no directory, modifies nothing | pass |

Full gate: `Test-DqixPublicReadiness.ps1` → all 21 suites pass, including under an
attached console. Each suite now runs with stdin detached (EOF, never an
interactive prompt) and a per-suite bound (`-SuiteTimeoutMinutes`, default 20),
so a stalled suite fails the gate instead of hanging it silently. Before this
change the gate stalled locally at `Test-DqixPreparationContracts.ps1`; the same
suite passes in seconds once its stdin is not a console.

## Deliberately not done

* **Legacy builds are not adopted.** The two existing build directories have
  receipts without stage keys, so they cannot prove which code produced them.
  The first preparation after this change is therefore a full run; every later
  application-only edit reuses it. Nothing existing is deleted or rewritten.
* **No `-Force` bypass.** `-Force` still starts a cold build with a random
  suffix.
* **Startup-cache binding is unchanged.** It was measured, not assumed: the index
  costs ~4 s to rebuild, while the ROM-bound step costs 2.45 s of hashing plus
  11.75 s of decoding in a ~21 s warm start. Narrowing the binding would buy ~4 s at the cost of a
  possible stale index, so it is rejected on evidence. `DqixPreparationStages.ps1`
  is release-allowlisted but deliberately absent from the startup binding: the
  launcher never loads it, and adding it would force a pointless index rebuild.
* **`DqixPreparationCache.cs` is the standalone receipt model and resource store.**
  The pipeline authority for stage keys is still `DqixPreparationStages.ps1`.
  The cache model was corrected on 2026-12-18 (current-context check, sidecar
  hash, `ResultHash` verification, strict JSON parser) and extended with
  resource-level incremental processing; see
  [incremental-resource-processing-2026-12-18.md](incremental-resource-processing-2026-12-18.md).
* **No automatic cache cleanup.** Old build directories are retained; removing
  them stays an explicit owner action.
* **The clean-room gate was not run.** It needs the ROM and ~20–40 minutes and
  requires explicit approval.

## Reclaiming space

Builds are never removed automatically. `Clear-DqixPreparationBuilds.ps1` is the
only supported way, and it refuses to act unless it is told twice:

| Guard | Behaviour |
|---|---|
| No flags | Lists every build with scope, stage receipts, `INCOMPLETE` marker and whether it is active. Writes nothing. |
| `-Build` only | Refuses; a build name alone never removes anything. |
| `-EnableCleanup` only | Refuses; the opt-in flag alone never removes anything. |
| `-EnableCleanup -Build X` | Refuses; the confirmation argument is still missing. |
| `-ConfirmBuild Y` where `Y` differs from `X` (including case) | Refuses. |
| Target is the build named by `prepared-workspace.json` | Refuses. Prepare or repair another build first. |
| Name is not `b-` plus 12 lowercase hex digits | Refuses, before touching the disk. |
| Path is not a direct child of a ROM scope, or a scope is a junction | Refuses. |
| Any reparse point inside the build | Refuses; a recursive delete could otherwise leave the build. |
| All guards pass | Deletes exactly that directory, then verifies the scope, the sibling builds and the pointer still exist. |

`Test-DqixPreparationCleanup.ps1` covers these paths (71 checks) against synthetic
temp workspaces, including a junction inside a build, a junctioned scope, a build
outside any scope, and a static check that no other script references the command.
It has never been run against the owner's data workspace: the tool deletes run
directories, which stays an explicit human decision.

## V1.0 changes (2026-12-11, branch `v1/01-infrastructure`)

- **Stage bodies are dependencies.** `StageTable` declares, per stage, the C# file under
  `src/DqixDesktop/Preparation` that produces its bytes. That file is part of the stage's key in both
  places: the source tree (`PreparationIdentityCalculator.Compute`) and a shipped build
  (`StageManifest`). A change to `TwoDStage.cs` moves the `2d` key and its dependents, and nothing
  upstream. Both paths build the same lines and give the same stage keys and data fingerprint. The
  application fingerprint still differs, because a shipped build has no source files to hash; it is
  recorded, not used for reuse.
- **A missing dependency fails closed.** `StageManifest.Write` refuses to write a manifest when a
  declared file or body is missing, and `FromShippedManifest` refuses a manifest that omits one.
- **Every stage is a transaction.** A journal (`preparation-transaction.json`) is written before a
  stage touches anything; the older output is kept aside; the stage record is written last, in one
  atomic step. A cancel, a failed stage or a killed process leaves the last valid output in place, and
  the next run recovers it and writes `recovery-<id>.json`. Receipts, identity and run records, repair
  receipts and the activation pointer (`prepared-workspace.json`) are written atomically. The
  checkpoint is written inside the staged folder, so its atomicity is the folder move.
- **Discovery refuses an unfinished build.** `BuildActivation` reads the marker, the run record, the
  identity record and one record per stage; `CheckpointLocator` accepts only a build that passes.
- **One preparation per build.** `.preparation.lock` is held for the whole run; a second process is
  refused by name.
- **A moved build reads only its own data.** The recorded manifest folder is used only while it is
  inside the build; otherwise the same folder name beside the checkpoint. The old location is never a
  fallback.
- **A stage records the folder it will occupy.** The 2D stage wrote its temporary folder into
  `files.csv` and `images.csv`, so every path in them was dangling after the move; the records now
  name the build's own folder.

## V1.0 incremental resource processing (2026-12-18)

- `DqixPreparationCache.cs` now contains a resource-level incremental engine
  (`DqixResourceStore`) with stable resource identities, SHA-256 content
  fingerprints, independent decoder and processor versions, dependency edges,
  content-addressed artifacts, a deterministic `resource-manifest.json` and an
  incremental `resource-index.json`.
- Only resources whose content, decoder version, processor version, dependency
  state or artifact bytes changed are reprocessed. Unchanged records are kept
  byte-identical, and incremental results are byte-identical to a clean full run.
- The cache receipt model fixes Agent 1's audit item 5: `IsValidReceipt` checks
  the current context, `IsCorrupt` compares a sidecar SHA-256, `ReadReceipt` uses
  a strict JSON parser and rejects a mismatched `CacheKey`, and `OutputPath`
  verification checks `ResultHash`.
- ROM-free tests: `Test-DqixPreparationCache.ps1` (29 checks) and
  `Test-DqixResourceIncremental.ps1` (161 checks after the 2026-12-18 validation additions, added to the gate).
  Benchmark driver: `tests/workbench/Measure-DqixResourceIncremental.ps1`.
- `resource-index.json` records the hash of the manifest it was built from
  (`ManifestSHA256`). The index is written before the manifest, which is the
  commit point. An index that does not match the manifest on disk is rejected
  on load and rebuilt on the next apply, so an interrupted write cannot leave a
  trusted stale index.
- After the manifest commit succeeds, the store removes its own
  `objects/<sha256>` files that no record in the new manifest references. It
  deletes nothing before the commit, so a failed or interrupted run keeps the
  committed manifest and all its objects valid. A pre-existing unreferenced
  object is cleaned by the next successful apply and tolerated unchanged when
  that apply does not commit.
- **Stages wired to the store (A2, 2026-12-18):** `DqixStageResourceSession`
  (`src/DqixDesktop/Preparation/StageResources.cs`) connects `textures`, `2d`,
  `candidates` (2D sprite/tile path) and `library` to `DqixResourceStore` using
  the shared `dqix-preparation-stages.json` rows, build-relative paths and the
  declared dependency hashes already computed by preparation identity. Each
  stage keeps its output layout and formats, reuses valid cached resources,
  processes only changed/missing ones, and falls back to a full stage rebuild
  when the stage store is absent, damaged or empty. `-Force` builds fresh
  without a stage store. Stores live at `<build>/.prepared-resources/<stage>`.
  Not yet wired: Nitro context caching in `candidates`, and `fonts`/`symbols`
  or non-resource stages (`maps`, `context`, `metadata`, `checkpoint`,
  `inventory`, `recovery`), which keep stage-level receipt reuse only.
- ROM-free gate suites (gate pin 144): `Test-DqixStageWiringLibrary.ps1` (22 checks),
  `Test-DqixStageWiringTextures.ps1` (36), `Test-DqixStageWiringTwoD.ps1`
  (18) and `Test-DqixStageWiringCandidates.ps1` (14).
- Evidence, benchmark table and the Agent 3 interface are in
  [incremental-resource-processing-2026-12-18.md](incremental-resource-processing-2026-12-18.md).

## Next steps
1. Startup cost floor is now known and split: 2.78 s of helper compilation,
   2.45 s of ROM-bound hash verification and 11.75 s of exhaustive decoding. A
   cheaper start needs a reviewed contract for the decode (sampling, or a
   receipt that remembers a decoder already decoded a pinned package) — not a
   cache tweak, and not a silently weakened check.
2. Extend the registry to any new data-producing stage before it ships, and keep
   `Test-DqixPreparationIncremental.ps1` green; it fails closed on unclassified
   files.
3. Only after the loop is fast and trustworthy: P1 inventory and archive graph
   (see the handoff backlog).
