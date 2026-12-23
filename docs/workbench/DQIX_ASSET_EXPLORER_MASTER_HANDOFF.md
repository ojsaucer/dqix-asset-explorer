# DQIX Asset Explorer — Master Agent Handoff

> Historical implementation directive from 2026-12-08; its baseline and counts keep
> that date. Current release state is in `docs/release/STATUS.md` and the
> documentation map is `docs/README.md`.

**Review baseline:** 2026-12-08 · `ojsaucer/dqix-asset-explorer` · `master` · `20d1122c16c6f0839ac76fe128b34de5aece51ef`  
**Primary mission:** universal, faithful, read-only DQIX asset discovery, browsing, inspection and export through one desktop application.  
**First execution priority:** stop unnecessary database preparation and establish a fast, safe, reproducible development loop.

This is an implementation directive, not a statement that the proposed capabilities already exist. Reconcile it with the current checkout, especially `AGENTS.md`, before editing. Keep existing safety rules; request approval for actual policy changes. Treat previous plans and historical receipts as evidence, not instructions overriding this mission. Do not overwrite owner work or start expensive local-ROM operations without explicit authorization under current repository policy.

## 1. Mission, scope and definition of done

Given a legally obtained, supported USA `YDQE` Dragon Quest IX ROM, the program must eventually expose every filesystem resource and known nested resource in a single GUI. Users should be able to navigate by native path, archive hierarchy, resource type and verified semantic relationship; inspect properties and raw bytes; preview meaningful content; and export exact native files or usable converted representations as applicable.

- **Discovery is independent of decoding.** Unknown files are first-class catalog entries, never invisible or silently skipped. Unsupported is not synonymous with corrupt.
- **Extraction is independent of preview.** A user can export native bytes even when the resource cannot be rendered.
- **Fidelity before aesthetics.** Preserve raw bytes, palette/material/animation context, source identity, multiplicity, and exact evidence. Approximation must be labeled. Never fabricate content to make a preview look complete.
- **One application, one canonical catalog, one resource identity, one export interface.** Specialized viewers may remain modular, but do not proliferate competing databases, pipelines or standalone applications.
- Preserve existing Windows PowerShell 5.1/.NET Framework/WinForms/WPF workflow for now. Do not rewrite into another language/framework or bring back the Switch/3DS game runtime. The separate ports are research sources only.
- No ROM write-back, patching, gameplay features, emulator development, redistribution of ROM data or extracted copyrighted assets. Other regions/revisions are future scope and must not be silently treated as USA data.
- Report full-game coverage only after it is evidenced. It is the goal, not an already achieved claim. Do not downgrade the goal to match the current implementation.

Completion means every FAT entry and supported container member is reconciled against source counts; all discoverable resource occurrences and supported binary/system regions are accounted for; original bytes are accessible; every identified format has documented and tested applicable decoding/preview/export capabilities; unsupported/unexplained items and limitations are transparent. For unrecognized formats keep a backlog, not an artificial 100% score. Do not interpret a synthetic fixture or a single representative sample as exhaustive ROM proof.

## 2. Existing implementation — reuse, do not start over

| Component | Current responsibility / action |
|---|---|
| `DqixRomImport.cs`, `Extract-DqixRom.ps1` | FAT/FNT extraction, overlays, unnamed entries, executable data, ROM identity. Retain checks; export stable FAT IDs and offsets to universal inventory. |
| `Export-DqixTextures.ps1`, `DqixArchiveExtraction.cs`, `DqixAssetContainers.cs`, `DqixGpcVerifier.cs`, `DqixGp2Extractor.cs`, `DqixLzDecompressor.cs` | Recursive archive discovery, parent IDs/hashes, NARC/GPC1/GPC2, GP1, LZ10/LZ11. Promote the generic discovery portion, not another competing walker. |
| `Invoke-DqixRomPreparation.ps1`, `Prepare-DqixWorkspace.ps1`, `DqixWorkspace.ps1`, `DqixPreparationFiles.cs` | Staged preparation, workspace identity, receipts and containment. Correct overly broad invalidation while preserving integrity. |
| `DqixPreparationCache.cs`, `DqixViewerStartup.cs`, `Initialize-DqixViewerStartup.ps1` | Existing cache and startup mechanisms. Inspect and extend; distinguish data cache, derived index and compiled code. |
| `DqixAssetCapability.cs`, `DqixAssetCapabilityAdapter.cs`, `DqixAssetCoverage.cs`, `DqixAssetLinks.cs` | Status, failure taxonomy, provenance, counts and relationships. Evolve additively to support independent capabilities. |
| `DqixTextureCatalog.cs`, `DqixGraphics.cs`, `DqixTextureExport.cs`, `DqixPaletteContexts.cs`, `DqixSpritePreview.cs` | Texture, palette and sprite handling. Preserve original-vs-derived distinctions and export baskets. |
| `DqixModelResources.cs`, `DqixModelGeometry.cs`, `DqixModelPreview.cs`, `DqixModelRaster.cs`, `DqixAreaScenes.cs`, `DqixPlayer*` | Existing 3D, area, animation and player-part systems. Improve source relationships and export, reuse existing converter. |
| `DqixFonts.cs`, `DqixSymbols.cs`, `DqixRomSymbolExtractor.cs` | Font masks and bounded battle UI candidate contexts, not universal verified glyph mapping or palette proof. |
| `DqixAudioInventory.cs`, `DqixAudioBrowser.cs` | Native metadata and bounded PCM WAV playback; not full SDAT parsing or native playback. |
| `DqixBrowserShellModel.cs`, `DqixBrowserAdapter.cs`, `DqixTextureViewer.cs` | Shared shell state plus large existing form; adapt incrementally into universal browser. |
| `DqixDecompReference.cs`, `DqixResearchStore.cs`, `DqixResearchWorkflow.cs`, `DqixCitationCheck.cs` | Existing evidence, naming and research persistence. Use for verified semantics. |
| `CompileAll2.ps1`, `dqix-release-files.json`, `.github/workflows/test.yml`, `Test-DqixPublicReadiness.ps1`, `Test-DqixCleanRoom.ps1` | Compile registration, safe release allowlist, automated and private certification gates. Keep all synchronized. |

Baseline caveats: historical G2 full-family receipt (2026-10-24) lists 22,045 non-deduplicated family entries, 27,038 occurrences, 18,411 classified viewable, 1,721 metadata-only, 1,913 assembly-required. This is **not** ROM-wide coverage; models/player-part overlap and status classification differs by family. Only three audio entries were inventoried in that scope. The latest observed CI run failed, preceding run passed; failed job logs returned 404 and did not establish cause. Do not claim a source regression without diagnosis. Historical completion-status and README may disagree with newer acceptance documents. First reconcile rather than trust the oldest document.

Source anchors:
- [Repository and baseline](https://github.com/ojsaucer/dqix-asset-explorer/tree/20d1122c16c6f0839ac76fe128b34de5aece51ef)
- [Failed CI run](https://github.com/ojsaucer/dqix-asset-explorer/actions/runs/48011227118)
- [Coverage receipt](https://github.com/ojsaucer/dqix-asset-explorer/blob/master/docs/workbench/ASSET-COVERAGE-G2-FULL-FAMILY-RECEIPT.json)
- [Final acceptance boundary](https://github.com/ojsaucer/dqix-asset-explorer/blob/master/docs/workbench/ASSET-COVERAGE-FINAL-ACCEPTANCE-STATUS.md)

## 3. P0 — eliminate routine full database rebuilds

### 3.1 Confirmed architectural problem

`Invoke-DqixRomPreparation.ps1` computes one fingerprint from every release-allowlisted file and the pinned tool. Its first 12 characters identify the `b-*` preparation directory; all stage receipts require that same fingerprint. A changed UI/runtime file can therefore cause a new preparation directory when preparation is invoked, even if no data-producing code changed. `-Force` adds a random suffix. Existing stage reuse is largely within that exact build directory and verifies the full output set. `DqixPreparationCache.cs` has a separate cache-key model, but its presence is not evidence that the primary pipeline schedules incremental builds.

This is a source-confirmed mechanism, not proof that every reported rebuild was caused by it. Instrument the real developer workflow first: capture whether the cost is full preparation, startup-cache regeneration, resource-package validation, model/thumbnail cache, or application Add-Type compilation. Report each separately.

### 3.2 Immediate workflow (existing commands)

Use a known-good compatible checkpoint for GUI-only changes, with the exact current path from the owner's existing prepared workspace. Do not hardcode a historical receipt's absolute path. Use a fresh PowerShell process so Add-Type does not retain old classes.

```powershell
# Existing launcher; no new preparation requested.
$checkpoint = 'D:\DQIXData\<existing-rom-scope>\<existing-build>\checkpoint\viewer-checkpoint.json'
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Start-DqixTextureViewer.ps1 -CheckpointPath $checkpoint

# Existing noninteractive startup validation, subject to existing checks.
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Start-DqixTextureViewer.ps1 -CheckpointPath $checkpoint -ValidateOnly

# Compile current helpers; no ROM preparation.
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\CompileAll2.ps1

# Existing ROM-free gate. Run relevant individual Test-Dqix*.ps1 first.
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixPublicReadiness.ps1
```

If compatible checkpoint validation fails, diagnose the exact mismatch; do not edit manifests, copy private packages, forge hashes, skip protected inputs, or automatically run `-Force`. Preserve the original validated checkpoint and use its official repair path if moved. Verify against actual arguments in current source before invoking any script. Existing real-data tests may have their own required paths or flags; read `param()` first. A test that requires a user action is not an unattended automated pass.

### 3.3 Target data architecture (incremental implementation)

Propose a schema-versioned, dependency-aware stage cache and keep it backward compatible through a reviewed migration. No global data invalidation solely because the GUI or documentation changed. Separate these identities:

1. **Source identity** = full ROM SHA256 + region/revision + extraction schema. Immutable original source bytes, FAT IDs, offsets and original paths. Do not bind to the entire release hash.
2. **Container expansion identity** = source object hash + relevant parser/decompressor code/config version + container schema. Deduplicate payload storage without losing occurrences. Maintain a graph of archive parents/members and compression transformations.
3. **Decoder identity** = exact input content/occurrence context + declared decoder code and transitive helpers + relevant configuration/tool binary hashes + output schema. Material/texture/animation joins must include actual dependency IDs/hashes.
4. **Catalog identity** = inventory and relevant decoder receipts + catalog schema and policy. Avoid touching unrelated data; update only changed rows or rebuild the lightweight index from retained outputs if simpler.
5. **Preview identity** = decoded inputs + preview recipe + renderer/thumbnail version + palette/camera/animation context as relevant. Derived previews are disposable, never source authority.
6. **Application identity** = runtime/GUI binary or source hash for compilation and release reproducibility; does not invalidate the source or decoder caches unless those code dependencies actually changed. Preserve complete build fingerprint as release evidence, not as every data stage's cache key.

Proposed cache key (illustrative; use a canonical length-safe serialization):

```text
SHA256(canonical({
  stage, schemaVersion, sourceRomHash, inputIdsAndHashes,
  upstreamReceiptHashes, relevantCodeHashes, toolHashes, configHash
}))
```

Explicitly declare stage dependencies in one registry; hash transitive helpers, not just the primary script. If dependencies are uncertain, invalidate conservatively and log the reason. Do not use a manually bumped version as the only proof of unchanged decoder code. A stage should emit its key, dependency keys, expected file list and hashes, item/byte counts, timing, validation status and deterministic result identity. Wall-clock fields are metadata, not content keys.

Existing pipeline stages include extraction, fonts, symbols, textures/archive scan, 2D, maps, candidates, context, metadata, library and checkpoint. Model resources and previews are also lazily indexed in the viewer. Build the dependency graph from **actual input/output reads**, not stage names or the order of this list. Use independent stages where evidence supports it, and leave valid old checkpoints readable. Prefer a thin orchestration change over a full database-engine rewrite. A new DB technology is not required for cache separation.

Cache safety requirements:
- Immutable verified stage outputs; staged temp directory and atomic activation of a completed receipt/pointer; no in-place mutation of shared artifacts.
- Verify source/outputs against their expected identities; on mismatch report the affected stage and rebuild only its dependency closure with permission. Never trust file existence, modified time or length alone as integrity proof. Keep full verification mandatory for release and when source integrity is uncertain; optimize repeated checks only with a reviewed, measured correctness contract.
- Preserve prior valid workspace and last good pointer on cancel, failure or interruption. Distinguish missing, stale, corrupt, canceled and valid cache states. Use existing no-links/path-containment/lock guards. Do not delete historical data automatically. Add explicit, safe, opt-in cache cleanup later.
- Concurrent workers read immutable shared stages and write isolated temporary outputs. Coordinate publication with existing leases/locks. Do not allow simultaneous preparation writers to clobber the active pointer.
- Keep schema/format compatibility explicit. A new decoder may require a new derived index, not a new ROM extraction. A read-only developer checkpoint must never masquerade as fresh release acceptance.

### 3.4 Proposed developer tooling (not current commands)

Add one documented entry point (suggested `Invoke-DqixDev.ps1`) only after inspecting existing launchers. Proposed modes:

| Mode | Behavior |
|---|---|
| `-Mode Test -Area Audio` | Compile/test only relevant module and dependents with fixtures. No ROM. |
| `-Mode Launch -CheckpointPath ...` | Open latest compatible local checkpoint; never auto-prepare in dev mode. |
| `-Mode Plan -CheckpointPath ...` | Dry run, display which stages are cache hits/misses and why; no writes or rebuild. |
| `-Mode Rebuild -Stage Audio` | Recompute affected stage and actual dependents with existing immutable sources, only on explicit authorized request. |
| `-Mode Verify -CheckpointPath ...` | Validate reused real-data checkpoint and run focused smoke suite. |
| `-Mode CleanRoom -RomPath ...` | Explicit isolated fresh preparation, release-only or agreed milestone gate. |

These names are suggestions, not commands that exist today. Reuse an existing equivalent if found. Require an explicit switch for full extraction; never silently fall back to it. Local config points to one approved checkpoint and ROM without exposing user paths in Git. `-WhatIf`/plan must report estimated changed stages and prior measured costs. Save timings in ignored local logs. Prefer a single owner batch for final screenshots and approval.

### 3.5 Mandatory cache acceptance tests

| Change/scenario | Expected behavior |
|---|---|
| No changes | Cache hit all stages, same asset identities and content hashes. |
| GUI color/layout/search | Zero extraction or decoder stages rerun. Application compile/UI tests only; lightweight index validation/rebuild only if required. |
| Audio decoder change | Only audio/dependent catalog/preview outputs invalidated. Texture/model/font hashes unchanged. |
| Texture palette or decoding change | Only affected texture-related outputs and actual dependents recomputed. |
| Archive parser change | Affected archive outputs and actual dependent resources invalidated; unmodified ROM extraction reused. |
| One archive change in synthetic fixture | Unrelated archive outputs stay reusable. |
| Tool binary/config/schema change | Precisely the dependent stages invalidated, with reason. |
| Changed ROM hash | Separate ROM scope; no stale cross-ROM associations. |
| Changed or missing cached artifact | Detected/refused; never claimed verified. |
| Interrupted or canceled build | Existing valid pointer untouched; incomplete output never accepted. |
| Concurrent worker/read | No partial stage visible; deterministic final receipts. |
| Fresh versus incremental | Equivalent deterministic semantic inventory and decoded outputs for same inputs; compare canonical hashes/counts, excluding path/time metadata. |

Record baseline and after measurements on same machine/ROM/storage. Log cache hit rate, actual stage action time vs hashing/validation time, time to first useful GUI result, memory and disk growth. Do not claim speedup without measurements. Acceptance: UI-only change followed by explicit existing-checkpoint launch causes zero expensive preparation actions; no-op rerun does not re-extract; cache integrity tests pass; at least one real decoder edit proves targeted reuse; clean-room gate remains intact. Aim for >90% reduction in routine preparation work, not by weakening checks.

## 4. Testing policy — fastest trustworthy test first

Use multiple levels; no routine task needs every level. Timings below are desired budgets, not current benchmarks.

| Level | Test | Target | When |
|---|---|---|---|
| T0 | Static checks, compile, small unit tests | Seconds | Every edit |
| T1 | Focused synthetic regression suites | 10–60 s | Every task |
| T2 | Tiny generated cross-family test workspace | <2 min | Contract/UI changes and PRs |
| T3 | Read-only existing full-ROM checkpoint smoke tests, targeted real samples | 1–3 min for common checks | Relevant integration/fidelity changes |
| T4 | Fresh isolated local-ROM clean-room and actual packaged launcher | 20–40+ min baseline | Release certification, relevant major preparation changes, explicitly approved milestones |
| T5 | Human visual/audio/accessibility acceptance on exact candidate | Batched | Release or behavior not reliably automated |

Create `tests/fixtures/` synthetic builders for NDS FAT/FNT, named/unnamed NARC, GPC1/GPC2, duplicate archives, compression, tiny textures/tiles/palettes/sprites, geometry/animation, SDAT relationship examples, text/table records, corrupted and unknown data. Use hand-authored or generated bytes that are safe to redistribute. Never commit real game samples or copy private ROM material into CI fixtures. Local private sample manifests can reference real source paths by hash and expected structure; keep private outputs out of Git. Reuse existing `tests/workbench` and tests rather than duplicate fixtures. A synthetic fixture must be labelled synthetic, not evidence of real DQIX compatibility.

Audit the ~162 `Test-Dqix*.ps1` scripts. Current ROM-free gate runs 20 explicit suites; classify each script as ROM-free, fixture-only, real-checkpoint, fresh-ROM, UI/manual, dependency-blocked or retired. Include high-value ROM-free archive, audio, asset coverage, player, and shell contracts in CI after verifying flags. Add tests to an authoritative machine-readable registry by area and prerequisites. Use CI matrix/parallel independent processes where safe; no shared mutable directories; run all changed-area tests and dependent contract tests. Maintain a periodic/merge gate for all safe suites, not just whichever a worker chose. Never label missing prerequisites as a pass. Avoid using CI as an excuse to duplicate local clean-room runs.

For UI testing, use existing WinForms control tests (actual interactions), deterministic selection/preview readiness signals and known fixtures, not fixed sleeps or screenshot-only checks. Check at 1920x1080/100% plus representative DPI and resize cases. Test stale selection, keyboard navigation, batch export, cancellation, closing, repeated tab switching and corrupt data. A human may be necessary for audio fidelity, rendering artifacts and usability; batch requests with one checklist and exact candidate identity. Agents should perform every automated check possible before involving owner. Report PASS/FAIL/SKIPPED/BLOCKED with commands, exit status, exact commit, fixture/checkpoint hash and timing. No fabricated tests or claims from prior runs on different bytes.

## 5. Universal resource catalog — shared contract

Target representation; evolve existing schemas additively after reviewed design. Do not create a competing catalog per decoder.

```text
ResourceOccurrence: occurrenceId, romSha256, rootFatId/systemRegion,
  nativePath, parentOccurrenceId, memberId/index, sourceOffset/length,
  contentId, storedHash, decodedHash?, compressionChain, nameEvidence,
  discoveryStatus, failureReason?
ResourceContent: contentId (SHA256 + length), nativeSignature, formatId,
  classificationConfidence, decoderId/version, capabilityFlags,
  sourceRefs, metadata, diagnostics
ResourceRelationship: fromId, toId, role, confidence, evidenceRef
DerivedArtifact: sourceIds/hashes, recipe/version, outputHash,
  exportClass (native/decoded/preview), limitations
```

Use stable occurrence identity from ROM identity + FAT/member chain + native structural index, not scan-order numbers, display names or temporary paths. Identical bytes in different contexts must remain separate occurrences; deduplicated payloads are a storage optimization. Do not promote identical content into identical semantics automatically. Preserve original encoding/names; numbered fallback is not a known native filename. Keep both stored compressed bytes and decoded member bytes when applicable; distinguish exact native stored export from decompressed logical resource export. Keep raw exports byte-exact to their stated source, with hashes. Support a safe filename mapping and manifest for collisions/traversal/unsafe names.

Discovery must cover `UNPACKED/data` plus unnamed FAT entries, overlays, executable/system outputs and other explicitly supported ROM regions. Avoid claiming arbitrary ROM padding or carved byte signatures as valid files. Unknown files are discoverable; byte signature guesses are candidates until structural validation. Current walker deduplicates full archives and restricts Nitro LZ decompression to selected extensions. Retain duplicate logical member paths and expand detection only with structural validation, bounds/depth/size/cancellation checks. Distinguish malformed vs unsupported vs heuristic match; do not accept decompression solely from a first-byte marker.

Provide independent capabilities: `Enumerated`, `RawExportable`, `FormatIdentified`, `StructurallyDecoded`, `Previewable`, `ConvertedExportable`, `RelationshipsResolved`, `Verified`, each with status/reason/evidence. Use existing `DqixAssetCapability` taxonomy as a compatibility adapter. Avoid conflating any one flag with total completeness. Provide format-specific applicable operations; raw and native logical export are not the same as derived PNG/GLB/WAV.

Format handler contract: identify from bounded bytes/context, enumerate nested resources, decode structured data, inspect metadata, resolve dependencies, produce preview, export native and converted formats, validate against fixture/oracle. All operations take cancellation and return explicit results/errors. Handlers do not directly manage the GUI or write to the canonical source. Share parser primitives and conversion tool wrappers. Export service centralizes safe paths, manifests, bulk selection, collision handling, cancellation and incomplete output markers.

## 6. Unified GUI — incremental integration

Retain the current shell and specialized viewers. New `All Files` view is the first vertical slice after inventory. Navigation must include original hierarchy, archive drill-down, categories, unknown/unresolved and global search. Add virtualized rows/paging and lazy previews as needed, not thousands of eagerly created controls. Asset inspector has native metadata, path/member chain, hashes, relationships, capability state, errors and hex/text view. All entries expose a native export action; known formats also expose supported converted exports. Bulk export and per-format options share one queue and progress surface; preserve separate native/derived baskets and do not change semantics of existing PNG export.

Selection must drive preview and inspector consistently; cancel previous asynchronous work and discard stale results. Preserve selection when switching filters. Make unsupported actions explain the reason, not silently disappear. Expose search by native name/path/format/signature/verified label and filter by support status. Semantic names augment original paths; user annotations remain distinct. Keep source-relative, portable references and existing protected-root behavior. Display exact compatibility failure if a chosen checkpoint is incompatible.

User workflow: open existing prepared ROM → search or browse categories/hierarchy → select anything → inspect/preview → follow associated assets → export native or choose converted format. Unknown resource: browse → hex view → export bytes → optionally record hypothesis/evidence. No external command-line knowledge required for end users. Development-only commands remain documented.

## 7. Research resources — reuse before reverse-engineering

For every external source, record exact repository URL, commit/version, license, retrieval date, relevant source paths/lines, format/revision, what is actually supported and independently verified sample comparison. Prefer pinned read-only reference checkouts outside shipped runtime or ignored `references/` directories; do not vendor large projects or ROM-derived generated code. Existing source citations (`DqixDecompReference` and evidence JSON) should be extended rather than replaced. Consult at least one known implementation before designing a new decoder. Check license compatibility; tools with incompatible/no clear license may be studied as references or independently run as test oracles only within their terms, not copied/distributed. Runtime dependency adoption requires owner-approved design and notices; a research-only dependency does not automatically become a shipped tool.

### DQIX-specific resources (highest priority)

| Resource | Investigation target |
|---|---|
| [DQIX/dqix-decomp](https://github.com/DQIX/dqix-decomp) | Matching data structures, resource loaders, compression, archive paths, localization, model/animation binding, game tables, symbols and script dispatch. Existing code references `include/Filesystem/GPC.h`, `include/Filesystem/FileIO.h`, `src/Combat/Main/ExtractFileFromGP2.cpp`; confirm paths at chosen pin. |
| [DQI-haX organization](https://github.com/DQIX) / [wiki candidate](https://github.com/DQIX/wiki) | Format discoveries, community tools, runtime names; verify wiki availability/pin. |
| [DQIX/ArchiveTool](https://github.com/DQIX/ArchiveTool) | GP2 and compression extraction; independent oracle against managed readers, particularly member names, counts, byte payloads and edge cases. Do not ship repacking features. |
| [DQIX/dqix-script-disasm](https://github.com/DQIX/dqix-script-disasm) | Initialization/event scripts, context-specific opcode interpretation. Do not infer opcode semantics across contexts. Verify direct repo/pin. |
| [sackchief/dqix-enhanced](https://github.com/sackchief/dqix-enhanced) | Texture identity/override path, resource loading, audio/music replacement and export, native runtime evidence. Inspect actual implementations and licenses, not feature claims alone. |
| [recompsmith/Dragon-Quest-IX-Modern](https://github.com/recompsmith/Dragon-Quest-IX-Modern) | Fork of Enhanced; inspect only relevant differences, including cinematic and asset processing. Do not treat fork and parent as independent corroboration. |
| [birabittoh/DQ9Recompiled](https://github.com/birabittoh/DQ9Recompiled), [ndsrecomp](https://github.com/birabittoh/ndsrecomp) | Independent recompiled runtime; compare resource handling, debug labels, filesystem and graphics/audio behavior. Links from prior work; verify pins/availability. |
| [DQ9-Remastered](https://github.com/dq9-remastered/DQ9-Remastered) | EU research; useful structural leads, do not reuse revision-specific addresses/IDs on USA without proof. |
| [ojsaucer/DQIX-3DS](https://github.com/ojsaucer/DQIX-3DS) | Owner's separate port: reuse verified resource and graphics research, cross-check animation and emulator oracle methodology. Never merge port runtime here. |
| [DQ9 code intelligence sandbox](https://github.com/DaisukeDaisuke/empty/releases/download/1.0.0/dq9-code-v4-sandbox.zip) | Previously discussed clangd/ripgrep-based symbol/reference discovery. Inspect archive contents/entry points/licensing and provenance, pin hash, sandbox execution, run against proper local decomp revision. Do not commit prebuilt/generated game code or trust its symbol output without corroboration. Optional research accelerator, not runtime dependency. |

### Generic DS tools and format references

| Resource | Application |
|---|---|
| [ndspy documentation](https://ndspy.readthedocs.io/en/stable/) / [source](https://github.com/RoadrunnerWMC/ndspy) | FAT/FNT, NARC, LZ, SDAT and standard DS formats; excellent independent parser oracle and fixture generator where legal. |
| [Apicula](https://github.com/scurest/apicula) | Existing pinned Nitro 3D converter. First expose/reuse conversion and determine supported model/animation paths. Current project pin is `3d4e91e` per DEPENDENCIES.md; do not silently upgrade. |
| [NitroPaint](https://github.com/Garhoogin/NitroPaint) | 2D graphics, palette/tile/cell/background interpretation and independent comparisons. |
| [nitrogen](https://github.com/jorgecafe/nitrogen) | Candidate Nitro/glTF converter. Compare model/animation/material fidelity with Apicula; no mandatory migration. |
| [VGMTrans](https://github.com/vgmtrans/vgmtrans) | SDAT sequence/instrument extraction to MIDI/SF2/DLS; inspect CLI/library feasibility. |
| [sdatxtract](https://github.com/oreo639/sdatxtract) | SDAT resource extraction candidate. |
| [DualRip](https://github.com/TetraSsky/DualRip) | WAV rendering of DS sequences and effects via driver emulation; evaluate as oracle/optional tool, not evidence of DQIX compatibility. |
| [Gericom/MobiclipDecoder](https://github.com/Gericom/MobiclipDecoder) | DS MODS video decoding candidate; test exact DQIX variant, audio and frame timing. |
| [mobipeg](https://github.com/quatric/mobipeg) | Alternative MODS decoder/export candidate; evaluate maturity, license and dependencies. |
| [GBATEK](https://problemkaputt.de/gbatek.htm) | DS hardware/format reference, graphics and sound semantics. |
| [melonDS](https://github.com/melonDS-emu/melonDS), [DeSmuME](https://desmume.org/) | Runtime oracle for in-game graphics, audio, animation, palette and resource-use comparison. Capture only local evidence. |
| [Ghidra](https://github.com/NationalSecurityAgency/ghidra), [NTRGhidra](https://github.com/pedro-javierf/NTRGhidra) | Read-only static analysis of ROM/overlays when decomp/source evidence is insufficient. Verify plugin support. |

Resource candidates are not all tested or installed. In particular the symbol sandbox, external tools' license compatibility, and their exact USA DQIX format fidelity need validation. No downloads or dependency changes are authorized by this list alone.

## 8. Ordered execution backlog

Each milestone must deliver a usable integrated slice, explicit tests and a coverage delta or performance measurement. Do not wait for every format to be reverse engineered before exposing raw files.

| ID | Deliverable | Exit condition |
|---|---|---|
| P0-01 | Reconcile CI and current state; instrument baseline timings | Determine actual CI failure or documented blocker; fresh source-based baseline; no full-ROM preparation without approval. |
| P0-02 | Existing-checkpoint developer launch and focused tests | UI-only change verified without preparation; documented reproducible command, no auto-rebuild. |
| P0-03 | Stage dependency map, cache plan and key contracts | Dry-run cache decisions deterministic; tests of changed UI/decoder/archive inputs. |
| P0-04 | Incremental verified stage reuse + atomic activation | Mandatory cache acceptance matrix passes; old valid checkpoint retained; compare incremental/fresh when approved. |
| P0-05 | Synthetic mini-workspace and test registry/CI | High-value ROM-free suites registered; per-area tests and deterministic fixture builders. |
| P1-01 | Root ROM inventory and archive graph | All FAT IDs reconciled incl. unnamed/overlay entries; explicit supported system regions. |
| P1-02 | Recursive archive/compression enumeration | Independent parser cross-checks; member counts/bytes, duplicate occurrence paths and unresolved entries reconciled. |
| P1-03 | All Files GUI, hex view and raw export | Every catalog entry accessible; byte/hash verification and safe batch extraction. |
| P2-01 | Existing texture/sprite/map/font/symbol/model adapters | Existing viewers consume shared identities; no loss of verified export semantics. |
| P2-02 | Native SDAT inventory | All native entries/relationships; sequences, banks, wave archives/samples, streams/effects; raw exports. |
| P2-03 | Audio preview/export | Evaluate established tools; native sequence/bank/wave playback/render and usable MIDI/SF2/WAV where applicable; label approximations. |
| P2-04 | Video | Confirm actual MODS/other inventory; decoder probe, frame timing/audio, native export + standard video conversion. |
| P2-05 | 3D model and animation export | Reuse Apicula where feasible; native, static GLB/DAE/OBJ and animated GLB when verified; preserve rig/material dependencies. |
| P2-06 | Graphics fidelity | Finish applicable 2D composition, palette, fonts/glyph mapping and UI context work using existing evidence. |
| P2-07 | Map/area/scene and collision | Identify formats first; inspect geometry, transforms, links, tilemaps; export standard geometry/images/JSON as applicable. |
| P2-08 | Game text, scripts and structured data | Identify actual DQIX formats from inventory; decode proven records, control codes, localization, scripts, items, monsters, NPCs and other tables; CSV/JSON/TXT. Unknown fields remain explicitly labeled. |
| P2-09 | Remaining proprietary/unknown formats | Prioritize by uncovered occurrences/bytes/usefulness; use reference evidence and bounded targeted probes. |
| P3-01 | Verified relationships and player assembly | Exact context proof, not proximity or matching filename; equipment/monster/area/sound joins; label diagnostic or incomplete assemblies. |
| P3-02 | Performance/polish and fresh candidate certification | Measured startup/search/preview/bulk export, automated regression + approved clean-room + batched manual review. |

Parallelize only independent work after contract approval. P0 cache and inventory ownership must be coordinated. Research-only workers can independently investigate audio, video, scripts and existing 3D converters while cache contracts are implemented. Do not let them create alternate pipelines. After P1, prioritize decoder work based on measured inventory and owner usefulness. Task IDs above are proposed; consolidate into the existing backlog instead of maintaining two conflicting systems.

## 9. Coverage and correctness metrics

Maintain a machine-readable report plus a concise GUI dashboard. Distinguish physical ROM files, supported system regions, archive members, logical occurrences, deduplicated content, and derived objects. Use explicit denominators; unknown and failed entries count. Track format and family separately; do not sum cross-family views as unique objects. Report top unresolved formats/extensions/signatures and reasons, total bytes, counts, confidence and prior/current delta.

| Metric | Target |
|---|---|
| Enumerated FAT entries / total FAT entries | 100% |
| Enumerated members / declared members of structurally recognized containers | 100%; report opaque containers separately |
| Native export verified / all accessible discovered occurrences | 100% |
| Identified / discovered resources | Progress toward 100%; unknowns explicit |
| Decoded / applicable discovered resources | Progress toward 100%; unknown applicability separately tracked |
| Previewable / preview-applicable resources | Progress toward 100%; nonapplicable recorded |
| Converted export / export-applicable resources | Progress toward 100% |
| Unsupported, corrupt, unclassified and blocked | Count and reasons; never hide |
| Incremental vs clean-room result equivalence | Same deterministic semantic inventory and outputs on same input |
| Routine GUI-driven full rebuilds | Zero |

A passing parser test means only tested behavior. A decoder is supported for a format/revision when representative, malformed, dependency and end-to-end fixtures pass and actual sample compatibility is documented. If exhaustive per-file verification is absent, show tested vs untested. Distinguish a structurally valid export from an authentic in-game rendering. Never report 100% because every format has a placeholder handler. Maintain source evidence for claims.

## 10. Agent operating protocol

At the start of each session: read `AGENTS.md`, current state/backlog, relevant source/tests, `DEPENDENCIES.md`, coverage and prior failed approaches. Inspect `git status` and current revision; do not reset another worker's edits. Claim one bounded task with intended files, dependency edges, and acceptance criteria. Run minimal baseline tests. Search existing implementation and external evidence before writing new code. Implement a minimal vertical slice, test it, and integrate it into the actual application/manifest. Avoid large rewrites, speculative infrastructure, parallel duplicate decoders, excessive planning documents and feature creep. Keep C# compatibility with PowerShell 5.1 Add-Type until a reviewed migration is approved.

Persist one concise current-state file (suggested `PROJECT_STATE.md`, or designate the existing completion-status document) and one machine-readable backlog/coverage registry; archive obsolete planning material instead of repeatedly expanding status prose. Keep exact task status, dependencies, last test command/result/commit, cache impact, evidence links, blocker, next action. Use one branch/worktree per parallel worker where supported; isolate generated outputs, commit only own changes; integration owner checks shared contracts, release allowlist, startup/compiler registration, and regression gates. Never commit private paths, ROMs, raw assets, generated PNGs, decrypted/extracted material, local receipts or caches. Historical committed receipts contain local paths: avoid reproducing those paths and review future redaction policy. Do not rewrite history without owner approval.

Task closeout template (keep compact):

```text
Task ID / commit:
User-visible capability or measurable improvement:
Changed files and cache invalidation impact:
Source evidence (pinned URL/path/line or local sample hash):
Tests actually run (command, result, timing, fixture/checkpoint):
Coverage delta (denominator and limits):
What remains unverified or blocked:
Next concrete action:
Owner input needed (none unless truly necessary):
```

Escalate only for missing legal ROM access, truly necessary owner consent, irreversible operation, dependency/license decision, incompatible schema change, or irreducibly manual verification. Bundle requests and offer a specific decision with evidence and default recommendation. Do not repeatedly ask the owner to rebuild the database or test every micro-change. Honor current rule that fresh ROM preparation, clean-room run and release build require explicit approval. A future owner-approved policy may delegate **targeted non-destructive** rebuilds within a budget; do not assume authorization now. If Windows/ROM/dependency unavailable, run what can actually run, record blocker and leave actionable commands, never invent results.

## 11. Immediate instruction to next agent

Start with P0-01 and P0-02. Read `Invoke-DqixRomPreparation.ps1` lines around the fingerprint and Stage function; inspect `DqixWorkspace.ps1`, `Initialize-DqixViewerStartup.ps1`, `DqixPreparationFiles.cs` and `DqixPreparationCache.cs`. Reproduce the owner-reported rebuild mechanism using synthetic or compatible existing data, without starting a full preparation. Check current CI status and attempt to retrieve actionable logs. Run focused ROM-free tests. Write a short cache dependency map and implement the smallest safe no-rebuild development path. Prove GUI-only changes do not touch immutable ROM data; then implement granular stage reuse and the acceptance matrix. Only after the development loop is fast and trustworthy should agents undertake broad format expansion.

**Do not request the user to rebuild just to test a UI edit. Do not bypass integrity checks to avoid a rebuild. Do not claim completion while unseen or unsupported resources are omitted.**

## Review limitations

This handoff is based on the cited repository snapshot, historical receipts, prior discussions and public tool documentation. The Windows application and private ROM workspace were not executed; external decoders and the symbol sandbox were not installed or tested; CI failure logs were unavailable. Proposed cache modes, targets, schemas, output formats and milestone numbering are design recommendations, not existing guarantees. Re-verify current code and permissions before implementation. No repository files were modified by the review.
