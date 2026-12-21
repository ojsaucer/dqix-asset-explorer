# Incremental Resource Processing — 2026-12-18

Agent 2 implementation for Jay's "Master Agent Directive: Incremental Database Preparation & Cache Reliability".
This piece implements resource-level incremental processing and fixes the standalone preparation cache model
identified in Agent 1's audit (`docs/workbench/preparation-cache-audit-2026-12-18.md`).

## Scope and constraints kept

- Branch: `work/agent2-index-consistency`, based on `gitlab-dqix/release/v1.0-integration` at
  `7172809e6df5078df7d4514299e856f581670c50`. The original incremental engine was merged as `1d0d8c4`.
- No executable was built. No ROM preparation was run. The prepared workspace
  `C:/Users/johnn/Desktop/dqix modding/DQIX_DATA/a5bbe96f69256d97` was read only.
- No new release-allowlisted file was added. The work stays in `DqixPreparationCache.cs` and
  `DqixPreparationCache.ps1`, both already application-only in the preparation identity, so no stage key changed.
- No schema-version or migration system was added; database persistence and versioning remain Agent 3's area.
  The interface offered to Agent 3 is described below.
- The existing full-rebuild path remains the fallback: an absent, corrupt or empty manifest schedules every
  resource, and the stage pipeline (`Invoke-DqixRomPreparation.ps1`, `PrepareService.cs`) is unchanged.
- The 183 pink materials, binding rules, raw-export hash guard (96,568/96,568) and prepared-workspace data were
  not touched. `v0.8` was not touched.

## What changed

| File | Change |
|---|---|
| `DqixPreparationCache.cs` | Fixed the standalone receipt cache model and added the resource-level incremental engine (`DqixResourceStore`, `DqixResourceDescriptor`, `DqixResourceRecord`, `DqixResourcePlan`, `DqixResourceIndex`, `DqixIncrementalResourceIdentity`, strict JSON reader/writer). |
| `DqixPreparationCache.ps1` | Added `New-DqixResourceStore`, `New-DqixResourceDescriptor`, `Get-DqixResourcePlan`, `Invoke-DqixIncrementalResourcePreparation`, `Get-DqixResourceDecoderVersions`, `Get-DqixResourceProcessorVersions`; updated `Test-DqixPreparationReceipt`. |
| `Test-DqixPreparationCache.ps1` | Added coverage for current-context rejection, sidecar hash corruption, `CreatedAt` round-trip and `ResultHash` output verification (29 checks). |
| `Test-DqixResourceIncremental.ps1` | New ROM-free regression suite (135 checks), including interrupted index/manifest writes. Registered in `tests/registry.json` and added to `Test-DqixPublicReadiness.ps1` gate list. |
| `tests/workbench/Measure-DqixResourceIncremental.ps1` | Benchmark driver for before/after processing measurements, extended in A2 with synthetic sessions for the four wired stages (`textures`, `2d`, `candidates`, `library`). |
| `docs/workbench/incremental-resource-processing-2026-12-18/benchmark.json` | Measured benchmark output. |

### A2 stage wiring (2026-12-18, branch `work/agent2-wire-stages` at base `5cc2e25`)

- `src/DqixDesktop/Preparation/StageResources.cs` adds `DqixStageResourceSession`, the thin shared layer between a
  stage and `DqixResourceStore`. It reads the stage's row in `dqix-preparation-stages.json`, derives the stage's
  decoder version from its declared `Files` and `Tools` hashes and its processor version from its declared
  `Bodies` and `Scripts` hashes (the maps already computed by `PreparationIdentityCalculator`, or read from the
  source tree), resolves build-relative paths through `PreparationPaths`, plans, records per-resource output
  and commits through the store's existing lock, staging and atomic index-then-manifest protocol. A GUI or
  viewer file is not in any stage row, so editing it changes no version. A disabled session (no stage table or
  dependency hashes) plans every resource as processed and `Commit` is a no-op, which keeps the full-rebuild
  fallback. Each stage store lives at `<build>/.prepared-resources/<stage>`; `Open(stage, build, force)`
  removes only that stage store on `-Force`.
- `PrepareService.cs` passes `identity.DependencyHashes` and `sourceRoot` to the session before the stage
  loop and before each single-stage run; no file is rehashed per stage.
- Wired stages: `textures` (`TextureStage.cs`, per top-level root file under `UNPACKED/data`, including its
  archive subtree), `2d` (`TwoDStage.cs`, per directory/group resource), `candidates` (`CandidateStage.cs`,
  per 2D sprite/tile group) and `library` (`LibraryStage.cs`, per candidate image row). Each stage keeps its
  existing stage order, output layout, formats and relative-path rules, logs one
  `<Stage> resource store: N processed, M reused` line when active, and falls back to processing every
  resource when the store is absent, damaged or empty.
- Not wired yet: the Nitro context half of `candidates` (`CandidateNitro.cs` contexts still run on every stage
  run), and stages that do not produce per-resource decoded outputs through this engine (`fonts`, `symbols`,
  `maps`, `context`, `metadata`, `checkpoint`, `inventory`, `recovery`). They finish through the existing
  stage receipt and identity reuse only.
- New ROM-free gate suites (gate pin 140 -> 144 on integration): `Test-DqixStageWiringLibrary.ps1` (22 checks), `Test-DqixStageWiringTextures.ps1`
  (36 checks), `Test-DqixStageWiringTwoD.ps1` (18 checks) and `Test-DqixStageWiringCandidates.ps1`
  (14 checks, 2D sprite/tile path). All compare incremental trees byte-for-byte with clean full rebuilds in
  fresh folders and cover fresh, no-change zero processing, one resource changed, new resource/archive,
  GUI/viewer-only zero processing, decoder and processor hash changes and damaged-store fallback.

### Cache model corrections (Agent 1 audit item 5)

- `IsValidReceipt` now has a five-argument form with the current context and rejects a changed context.
  The former four-argument form is kept for existing callers; `Test-DqixPreparationReceipt` uses the context
  form when `-Context` is supplied.
- `IsValidReceipt` with an output path verifies `ResultHash` against the output file's SHA-256.
- `WriteReceipt` writes a sidecar `<receipt>.sha256` hash. `IsCorrupt` compares the file bytes with that hash,
  parses the JSON and recomputes the receipt key; a missing sidecar, malformed JSON or tampered key is corrupt.
- `ReadReceipt` uses the strict JSON parser, includes `CreatedAt` on write and read, and rejects a receipt
  whose stored `CacheKey` does not match its fields.

## Resource-level identity and persistence

A resource record has:

- `Identity`: `<kind>|<sourcePath>|<containerChain>` from `DqixIncrementalResourceIdentity.Build`.
  The container chain distinguishes archive members (`member[0003]`), nested members
  (`member[0003]/member[0001]`) and duplicate leaf names in different archives. Two copies of the same
  content in different places are two identities with one shared content hash.
- `ContentSHA256` and `Bytes`: content fingerprint, not a timestamp or filename.
- `DecoderVersion`: from the decoder sources declared for that kind.
- `ProcessorVersion`: from the processing stage body declared for that kind; independent of the decoder version.
- `DependsOn`: resource identities this resource is derived from.
- `Artifacts`: `{Path, SHA256, Bytes}` in the content-addressed object store `objects/<sha256>`.
- `Status` and `Reason`: `ok` or a named `refused` result.
- `Fields`: optional metadata from the processor.

The store keeps two deterministic files with no timestamps:

- `resource-manifest.json` (`Kind: dqix-resource-manifest`, `SchemaVersion: 1`): records sorted by identity.
- `resource-index.json` (`Kind: dqix-resource-index`, `SchemaVersion: 1`): `ManifestSHA256` (hash of the
  manifest it was built from), `Count`, `Kinds`, `Content` (content hash to identities, so duplicates are
  visible), `Dependencies`, `Dependents` (reverse edges) and `Artifacts` (artifact hash to identities).

### Invalidation rules

A resource is scheduled for processing when:

| Condition | Reason |
|---|---|
| No record for its identity | `new` |
| Kind, source path or container chain differs from the record | `identity-fields-changed` |
| Content SHA-256 or byte size differs | `content-changed` |
| The kind's decoder version differs | `decoder-changed` |
| The kind's processor version differs | `processor-changed` |
| The dependency list differs | `dependencies-changed` |
| A dependency was removed in this run | `dependency-removed` |
| A referenced artifact object is missing or its bytes do not match the recorded hash | `artifact-missing` |
| Any dependency was processed in this run | `dependency-changed` (transitive) |

Existing records not in the current discovery are removed from the manifest and index. Unchanged records are
kept as they are; the index is updated only for removed and processed identities, and the result is verified
equal to a clean full build in the tests.

### Safe persistence and reproducibility

- A per-store lock (`.resource.lock`, shared mode `None`) refuses a second concurrent run.
- New artifacts are written to a staging folder, hashed, and moved into the content-addressed `objects/`
  folder before the manifest is replaced. After the manifest commit succeeds, the store removes its own
  `objects/<sha256>` files that no record in the new manifest references; before the commit it deletes
  nothing, so a failed or interrupted run leaves the old manifest and its objects valid. A pre-existing
  unreferenced object is cleaned on the next successful apply and left unchanged when that apply does
  not commit.
- `resource-manifest.json` and `resource-index.json` are written with temp-file, flush and one-step replace.
  The index is written first and the manifest last; the manifest is the single commit point. The index records
  `ManifestSHA256`. A crash between the two writes leaves the index hash unequal to the manifest on disk with
  either write order, so the next `LoadIndex` rejects the index and the next `Apply` rebuilds it, even when the
  record count did not change. A legacy index without the hash field is also rejected and rebuilt.
  An exception from the processor deletes the staging folder and leaves the previous manifest and index bytes
  unchanged.
- A leftover `.staging-*` folder from an interrupted process is removed on the next run.
- Incremental results are byte-identical to a clean full run with the same final inputs and versions
  (manifest and index compared in the test and in every benchmark scenario).

## Required behavior verification

| Change | Expected processing | Evidence |
|---|---|---|
| One texture changes | Reprocess that texture | Test `one-texture`: 2 processed (texture and its dependent preview), 611 reused; benchmark 1.1 s vs 15.1 s full. |
| Texture decoder changes | Reprocess affected texture resources | Test `texture-decoder`: 6 texture resources plus the dependent preview; models and archive reused. Benchmark 361 processed of 613 (360 textures + 1 dependent) vs 613 full. |
| One model changes | Reprocess model and dependent previews | Test `one-model`: model and its preview only, other model/preview reused; benchmark 2 processed, 906.6 ms vs 17.7 s full. |
| New archive added | Process new archive and descendants | Test `new-archive` (extra archive plus member and nested member in the test): only new identities processed. Benchmark new archive plus 11 resources processed of 624, 1.39 s vs 15.7 s full. |
| Unrelated viewer changes | No resource processing | Test: viewer-only edit leaves all decoder and processor versions unchanged. Benchmark `unrelated-viewer`: 0 processed, 1.51 s vs 15.5 s full. |
| No changes | Reuse existing results | Test: 0 processor calls, manifest and index byte-identical. Benchmark: 0 processed; warm repeat 0.99 s vs 16.6 s full. |

## Regression tests run

All run with `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File <script> < /dev/null`:

| Suite | Result |
|---|---|
| `Test-DqixPreparationCache.ps1` | PASS, 29 checks |
| `Test-DqixResourceIncremental.ps1` | PASS, 135 checks |
| `Test-DqixPreparationIncremental.ps1` | PASS, 553 checks |
| `Test-DqixPreparationContracts.ps1` | PASS, 35 checks |
| `Test-DqixStageWiringLibrary.ps1` | PASS, 22 checks |
| `Test-DqixStageWiringTextures.ps1` | PASS, 36 checks |
| `Test-DqixStageWiringTwoD.ps1` | PASS, 18 checks |
| `Test-DqixStageWiringCandidates.ps1` | PASS, 14 checks |
| `Test-DqixTestRegistry.ps1` | PASS, 3,146 checks (276 scripts, 13 drivers, 144 gate suites, 5 unverified) |

The engine suite covers: full run, no change, one texture change, duplicate content / duplicate resource
identity, nested archive member identities, `sheet` preview dependent on a texture, texture decoder change,
model change, model processor version change, new archive and descendants, removal of an unreferenced resource,
removal of a referenced model and reprocessing of its dependent once, corrupt artifact object, named refusal,
interrupted run keeping the previous manifest and index, stale staging cleanup, incremental equals clean full,
viewer-only edit leaving versions unchanged, texture decoder edit changing only the texture decoder version,
texture processor edit changing only the texture processor version, fail-closed validation (duplicate identity,
missing version, self-dependency, invalid hash, escaping artifact path, unknown status, refused resource with
artifacts), corrupt manifest rebuild, crash between index and manifest writes (stale index next to a newer
manifest with the same record count, index ahead of the manifest, legacy index without a manifest hash) with
index rebuilt identical to a clean full run, and concurrent-run refusal.

## Benchmarks

### Synthetic resource store

`tests/workbench/Measure-DqixResourceIncremental.ps1 -ResourceCount 600 -ExtraMembers 10` produced
`docs/workbench/incremental-resource-processing-2026-12-18/benchmark.json`.

Fixture: 613 resources initially (360 textures, 120 models, 120 previews, 12 archives, 1 texture-dependent
preview), 624 after the extra archive and 10 members. Each resource writes a deterministic 1,024-byte artifact.
The content-addressed store holds 618 unique objects at the end. "Before" is a clean full run on the same
state in a fresh store. "After" is the incremental run on the existing store.

| Scenario | Total | Before processed | Before wall | After processed | After wall | Manifest / index equal to clean full |
|---|---:|---:|---:|---:|---:|---|
| `initial-full` | 613 | 613 | 15,423.9 ms | 613 | 22,311.5 ms | yes / yes |
| `no-change` | 613 | 613 | 15,116.0 ms | 0 | 13,168.7 ms | yes / yes |
| `one-texture` | 613 | 613 | 14,766.8 ms | 2 | 982.9 ms | yes / yes |
| `texture-decoder` | 613 | 613 | 14,511.2 ms | 361 | 7,135.0 ms | yes / yes |
| `one-model` | 613 | 613 | 14,268.5 ms | 2 | 988.3 ms | yes / yes |
| `new-archive` | 624 | 624 | 16,462.1 ms | 11 | 1,488.8 ms | yes / yes |
| `unrelated-viewer` | 624 | 624 | 16,095.9 ms | 0 | 1,025.0 ms | yes / yes |
| `no-change-repeat` | 624 | 624 | 17,077.5 ms | 0 | 1,108.2 ms | yes / yes |

Notes:

- The first `no-change` run directly after the full store creation measured 13.2 s; the warm repeat measured
  1.1 s. Both did zero processing. The first-run cost is file-system/antivirus warm-up on this machine; it is
  reported as measured rather than omitted.
- The 13–17 s "before" wall time is dominated by this machine's per-file cost: the processor writes one small
  artifact per resource and PowerShell's file I/O is slow here. The point is the processed count and the ratio,
  not an absolute time for real game resources.
- `ViewerEditChangedVersions` is `false` in the benchmark: copying the decoder and processor sources, editing
  `DqixTextureViewer.cs`, and recomputing the version helpers returned identical maps.

### Synthetic wired-stage sessions

The same run (SchemaVersion 2 in `benchmark.json`) adds `WiredStages` rows from the shared
`DqixStageResourceSession` layer for the four wired stages, using their real entries from
`dqix-preparation-stages.json`. Each row runs the stage's store session over synthetic resources (four per stage;
`textures` has four archives plus two textures) with deterministic 1,024-byte artifacts. After each scenario the
manifest and index bytes were also compared with a clean full store built in a fresh folder (all `true`).

| Stage | Scenario | Processed | Reused | Wall | Manifest / index equal to clean full |
|---|---|---:|---:|---:|---|
| `textures` | fresh | 6 | 0 | 569.0 ms | yes |
| `textures` | no-change | 0 | 6 | 109.2 ms | yes |
| `textures` | gui-only | 0 | 6 | 75.8 ms | yes |
| `textures` | viewer-only | 0 | 6 | 84.4 ms | yes |
| `textures` | decoder-change | 6 | 0 | 158.2 ms | yes |
| `textures` | one-resource | 1 | 5 | 173.8 ms | yes |
| `textures` | new-archive | 1 | 6 | 125.5 ms | yes |
| `2d` | fresh | 4 | 0 | 119.0 ms | yes |
| `2d` | no-change | 0 | 4 | 132.9 ms | yes |
| `2d` | gui-only | 0 | 4 | 50.6 ms | yes |
| `2d` | viewer-only | 0 | 4 | 67.3 ms | yes |
| `2d` | decoder-change | 4 | 0 | 212.8 ms | yes |
| `2d` | one-resource | 1 | 3 | 125.2 ms | yes |
| `2d` | new-archive | 1 | 4 | 146.6 ms | yes |
| `candidates` | fresh | 4 | 0 | 138.8 ms | yes |
| `candidates` | no-change | 0 | 4 | 70.8 ms | yes |
| `candidates` | gui-only | 0 | 4 | 50.6 ms | yes |
| `candidates` | viewer-only | 0 | 4 | 57.4 ms | yes |
| `candidates` | decoder-change | 4 | 0 | 146.0 ms | yes |
| `candidates` | one-resource | 1 | 3 | 103.0 ms | yes |
| `candidates` | new-archive | 1 | 4 | 96.7 ms | yes |
| `library` | fresh | 4 | 0 | 123.9 ms | yes |
| `library` | no-change | 0 | 4 | 70.1 ms | yes |
| `library` | gui-only | 0 | 4 | 66.5 ms | yes |
| `library` | viewer-only | 0 | 4 | 49.7 ms | yes |
| `library` | decoder-change | 4 | 0 | 106.5 ms | yes |
| `library` | one-resource | 1 | 3 | 115.7 ms | yes |
| `library` | new-archive | 1 | 4 | 94.1 ms | yes |

`GuiFileDeclared` and `ViewerFileDeclared` are `false` for all four stage rows: neither file is in any stage
declaration, which is why their edits process zero resources. These rows measure the shared stage-session/store
layer; actual decoder and output parity for each wired stage is covered by the four `Test-DqixStageWiring*.ps1`
suites above.

### Real prepared workspace: read-only counts

These counts come from the completed prepared build `b-50987fd22d0f-35e64eab` without modifying it:

| Data | Rows |
|---|---:|
| `TEXTURE_EXPORT/files.csv` | 77,359 |
| Top extensions in that export | `.bin` 23,635; `.nsbmd` 13,105; `.nsbca` 10,604; `.bcfg` 3,718; `.chr` 2,870; `.nsbta` 2,552; `.nsbma` 2,303; `.nsbtx` 2,226 |
| `TEXTURE_LIBRARY/assets.csv` | 15,961 |
| `TEXTURE_LIBRARY/occurrences.csv` | 20,954 |
| `TEXTURE_CANDIDATES/candidates.csv` | 21,107 |

The engine was not run on the prepared workspace because it is read-only and no ROM preparation is allowed in
this piece. The stages listed under A2 stage wiring now call it; the remaining unwired stages are listed there.

## Integration with Agent 3 (database persistence and versioning)

Agent 3 owns database schema versions, migrations and startup compatibility. This piece adds no competing
migration system. The interface offered is:

- Input records: `resource-manifest.json` records keyed by stable `Identity`, carrying `ContentSHA256`,
  `DecoderVersion`, `ProcessorVersion`, `DependsOn`, `Artifacts[].SHA256`, `Status`, `Reason` and `Fields`.
- Relationships: `resource-index.json` `Dependencies` and `Dependents` edges, and `Content`/`Artifacts` maps
  that preserve duplicate identities.
- Persistence rule Agent 3 can rely on: unchanged records in the new manifest are identical to the previous
  committed records, and the manifest/index pair is only replaced after new artifact bytes are complete.
- Artifacts are content-addressed at `objects/<sha256>`; a database row can reference an artifact by hash.

## Remaining and next steps

1. `textures`, `2d`, `candidates` (2D path) and `library` are wired to the store. Still outstanding: the Nitro
   context half of `CandidateStage`/`CandidateNitro`, and the other resource-decoding stages (`fonts`,
   `symbols`) if Master wants per-resource reuse there. A real-ROM preparation to exercise the wired stages on
   game data was not run in this piece (not allowed).
2. Agent 3 can consume the manifest/index records for database persistence and own schema versioning.
3. Agent 4 can benchmark the integrated pipeline on the real prepared workspace once stage wiring exists.
4. Add donor reuse for resource manifests across builds if Master decides stage-level donor reuse uses them.

## Defects found and handled

- `DqixResourceIdentity` name collision with the existing class in `DqixAllFilesBrowser.cs` was caught during
  integration checking; the new class is named `DqixIncrementalResourceIdentity`.
- A dependent of an already-removed dependency was reprocessed on every run in the first implementation. The
  plan now invalidates the dependent only when the dependency is removed in the current run (`dependency-removed`)
  and reuses the committed result on later runs; the test covers both the first removal and a stable rerun.
- `DqixPreparationCache.IsValidReceipt` accepted a changed context, `IsCorrupt` compared no hash, and
  `ReadReceipt` used substring checks; all three are corrected and tested.
- Master review found that a crash between the manifest write and the index write could leave a stale index
  when the record count did not change, because the index was only rebuilt on a count mismatch or manifest
  error. Fixed by writing the index first, making the manifest the commit point, and storing
  `ManifestSHA256` in the index. `LoadIndex` rejects an index that does not match the manifest on disk, and
  `Apply` rebuilds it. The new crash test covers both write orders and the legacy index, and compares the
  rebuilt manifest and index bytes with a clean full store.
