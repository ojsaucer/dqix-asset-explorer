# GitHub readiness review

> Historical review from 2026-10-18; its bundle counts and remediation status keep
> that date. Current release state is in `docs/release/STATUS.md` and
> `docs/release/BUILD-RECEIPT.md`.

Reviewed 2026-10-18 against HEAD `4636e83` plus the existing working tree.

## Remediation status (2026-10-18)

The findings below are the **original, pre-fix review**, retained for traceability.
The remediation changes are not committed or pushed.

- [x] Public packaging uses an explicit 62-file runtime allowlist, plus only the
  licensed/pinned Apicula executable. No font/symbol packages or generated assets.
- [x] Packaging and clean-room tooling refuse existing outputs instead of deleting
  them. Output/ancestor junctions and protected-path overlaps are rejected.
- [x] Owner selected MIT. Added the source license, exact upstream Apicula 0BSD
  notice, mandatory notice/runtime checks, and corrected dependency documentation.
- [x] Replaced native Narchive/DQIXDecompress use in the first-run exporter with
  managed archive readers and corrected LZ10/LZ11 decoding, including long tokens.
- [x] Rebuilt preparation as explicit extraction, export, candidate, context,
  metadata, library, checkpoint, and actual launcher-validation stages. Stage
  reuse checks full ROM/code/output hashes; interrupted stages cannot report success.
- [x] ROM import preserves filesystem and runtime evidence files, including the
  Nitro ARM9 footer. Code and data roots are separate. Compact directory names
  remain bound to full SHA256 identity receipts, with collision rejection.
- [x] Fixed headless startup; the launcher validated the existing private catalog
  (113,340 images / 139,170 occurrences) with a fresh cache.
- [x] Added native-source hashes, pixel/thumbnail checks, occurrence joins and
  counts to checkpoint validation; empty/singleton/invalid catalogs are tested.
- [x] Preview exports enforce ancestor-link guards and protected roots in every
  section, including section-local buttons and model GIF exports.
- [x] Added public setup documentation, a ROM-free test runner, Windows CI, and
  portable regression tests. Machine-specific scratch scripts remain on disk but
  are excluded from Git eligibility.
- [x] All **17 ROM-free suites** pass: **720 checks plus two export smoke tests**.
  Includes explicit data-root and resumable-stage contract regressions.
- [x] Real-ROM follow-up verified twelve unsafe-name NARCs retain all twelve
  exact indexed payloads. Unsafe embedded names are never filesystem destinations.
- [x] Repaired real-ROM tail stages passed: context, metadata, a 15,955-image /
  20,942-occurrence library, full checkpoint validation, and the actual launcher.
  A separate probe indexed 8,794 model contexts and loaded a verified textured
  wolf mesh with application code and data in separate directories.
- [x] Removed remaining owner-specific absolute paths from eligible source/docs;
  the basic credential/local-owner-path scan now has zero working-tree hits.
  This does not scrub earlier commits; no history rewrite was performed.
- [x] Receipt capture/verification uses a managed file walk with the same full
  SHA256, containment, ancestor-link, exact-file-set and cancellation checks.
  Added guards for empty directory junctions and explicit stage timing records.
- [x] Large-dataset receipt comparison passed: all 77,036 paths and SHA256 values
  match the previous completed receipt. Native capture took 608.5 seconds versus
  approximately twenty-two minutes previously; receipt comparison took 3.4 seconds.
- [x] Fixed test-harness process handling: success/failure exit codes are explicit,
  stdout/stderr are drained concurrently, and an unavailable exit code cannot pass.
  Zero/nonzero exits, large simultaneous streams, and timeout behavior are tested.
- [x] Local-ROM integration passed, qualified as **cold generation plus fully
  verified resume**, not one uninterrupted cold run. The optimized cold run produced and fully
  validated 15,961 images / 20,954 occurrences, and its actual launcher passed.
  The final code/tool fingerprint correctly rejected a missing Apicula executable;
  all other bundle files were unchanged. Three temporary bundle copies lost that
  executable while the original remained pinned; the cause is not established.
  Integration bundles now default outside Temp. A byte-identical persistent
  application bundle successfully revalidated every cold-generated stage through
  normal code/ROM/output-pinned resume, activated the validated workspace pointer,
  passed final startup, and retained all pinned application/dependency hashes with
  no extra bundle files. No game assets were published. Earlier failed runs and
  the former one-hour timeout remain recorded, not relabeled as passes.
- [ ] A single uninterrupted run under the new persistent validation-root default
  has not been observed. The successful recovery establishes resume/integration
  correctness, not the cause of the temporary executable disappearance.
- [ ] Visible UI/high-DPI/screen-reader verification remains a manual follow-up.

Fonts and Battle UI's historical evidence packages are deliberately not shipped
or silently copied. Those optional sections may be unavailable in a fresh public
workspace; this is documented rather than presented as full private-catalog parity.

## Original verdict

The existing private catalog works, but the project is **not ready to advertise as
a reproducible ROM-only public release**. The biggest gaps are release safety,
first-run orchestration, and tests that do not enforce successful first-run startup.
A source-only work-in-progress publication is a separate, smaller milestone; it
must not include private packages, generated game assets, or unlicensed tools.

No commit, push, release build, bulk cleanup, ROM modification, or history rewrite
was performed during this review. Existing source changes were left intact.

## Findings, in priority order

### 1. Blocker: the release builder includes private game-derived packages

- `Build-DqixRelease.ps1:47-55` copies `FONT_MASK_LIBRARY` and **every** directory
  matching `SYMBOL_LIBRARY*`, including historical/candidate/diagnostic packages.
- The inspected font package contains 537 PNGs; the launcher-selected symbol
  package contains 87 PNGs. These are not merely application configuration.
- `DEPENDENCIES.md:26-33` misleadingly describes derived masks/packages as not
  ROM-derived. Being transformed or hash-verified does not establish redistribution
  rights. This also contradicts `DQIX-UI-CONSISTENCY-ROM-ONLY-PLAN.md:33`.

**Required:** make the public bundle code-only plus explicitly licensed dependencies;
generate game-derived data locally from the user's ROM. Use an explicit reviewed
allowlist, not directory wildcards. Keep any private packaging workflow separate.

### 2. Blocker: caller-supplied output paths can trigger destructive cleanup

- `Build-DqixRelease.ps1:19-20` recursively deletes an existing `-OutputPath`
  before checking whether it is the repository, a source directory, or its ancestor.
- `Test-DqixCleanRoom.ps1:18-20` similarly deletes an arbitrary supplied workspace.
- `Prepare-DqixWorkspace.ps1:103-104` deletes a checkpoint directory before calling
  a producer that requires that directory not to exist.

**Required:** reject existing destinations by default; validate containment,
source/input overlap, and reparse-point ancestors before writing. Prefer a fresh
staging directory and successful validation before publishing output.
These destructive paths were inspected, not executed.

### 3. High: the public release file list is incomplete

`Build-DqixRelease.ps1:24-44` omits startup requirements including
`DqixGraphicsAdmission.ps1`, `dqix-sprite-layout-evidence.json`, and
`dqix-language-evidence.json`. It also omits the candidate/library producers needed
to finish a ROM-only build. Missing files are silently skipped.

`Initialize-DqixViewerStartup.ps1:27-38` requires the admission script and JSON
files. The release dependency verifier does not check this runtime file closure.

**Required:** define and verify a complete runtime manifest, fail on missing required
files, and smoke-test the actual staged bundle outside the development workspace.

### 4. High: first-run preparation cannot reliably produce a usable viewer

- `Prepare-DqixWorkspace.ps1:49,60-61`: cancellation state is initialized only in
  the GUI branch; `-NoGui` then reads an undefined variable under strict mode.
  Reproduced independently using the actual cancellation-check function.
- `Prepare-DqixWorkspace.ps1:78-109`: archive/texture export is not the full
  candidate/library pipeline. No library builder is invoked before checking for
  `assets.csv`, so preparation can announce completion without a checkpoint.
- `Prepare-DqixWorkspace.ps1:103-105` precreates the checkpoint output directory;
  `New-DqixRomCheckpoint.ps1:21` rejects it. The contract mismatch was reproduced.
- Existing output-directory presence is treated as stage completion, without a
  completion receipt or matching ROM/code/input fingerprints.
- The managed extractor emits FAT/FNT files under a hash-scoped `rom` directory,
  while startup still verifies evidence paths under the code workspace's
  `UNPACKED` tree (`Initialize-DqixViewerStartup.ps1:38,63-64` and
  `DqixGraphicsAdmission.ps1:11-16`). The extractor does not produce all of the
  header/ARM9/overlay layout expected by those evidence consumers.

**Required:** implement one explicit, resumable ROM-to-validated-checkpoint pipeline;
separate code, data, and user-state roots; reject incomplete stages; report success
only after real startup validation. Thread cancellation through the work itself.

### 5. High: headless launcher validation fails

With a real existing checkpoint, `Start-DqixTextureViewer.ps1 -ValidateOnly` fails
at line 126: `$bar` has not been initialized when the GUI branch is skipped.

Calling `Initialize-DqixViewerStartup.ps1` directly with the same checkpoint and
a fresh cache succeeds, loading 113,340 canonical images and 139,170 occurrences.

**Required:** initialize optional controls before the conditional GUI branch and
test the launcher entry point, not just the underlying loader.

### 6. High: ROM/workspace selection is not identity-bound

- `Prepare-DqixWorkspace.ps1:72` selects the first hash-looking directory rather
  than the directory corresponding to the supplied ROM hash.
- `Export-DqixTextures.ps1:32` selects the first directory of any kind.
- `Start-DqixTextureViewer.ps1:30-40,49-55,79-83` selects the first recursively
  discovered checkpoint and can reuse one before considering the supplied ROM.
- Without an explicit workspace/checkpoint, the launcher prompts for a ROM before
  trying its historical default checkpoint, and does not first discover the default
  managed application-data workspace.

**Required:** return a structured extraction/preparation result containing the exact
identity, data root, and checkpoint. Never rediscover these using `Select-Object
-First 1`. Test two ROM identities, unrelated subdirectories, and repeated launches.

### 7. High: the managed decompressor is both incorrect and unwired

`DqixLzDecompressor.cs:69-86` uses incorrect LZ11 token selection and length
formulas. The valid fixture `11 04 00 00 40 41 20 00`, representing `AAAA`, throws
`LZ11 backref bounds`. The two-byte form should use high nibbles 2 through 15 and
length nibble + 1; high nibbles 0 and 1 select the longer forms.

Separately, `Verify-DqixDependencies.ps1:15` says the native decompressor is no
longer required, but `Export-DqixTextures.ps1:56-59` still requires
`Release/DQIXDecompress.exe`. The release builder does not copy that directory,
and no production caller uses the new managed helper.

**Required:** correct and independently test all LZ11 forms, truncation, bounds,
and overlap behavior, then actually integrate the replacement and align the
dependency manifest. Do not claim replacement based on adding an unused helper.

### 8. High: preview exports weaken existing protected-path guarantees

- `DqixPreviewExport.cs:39-61` checks only the final directory for reparse points,
  not its ancestors. A synthetic ancestor junction to a protected directory was
  accepted by the real validator.
- `DqixFonts.cs:225-230` and `DqixSymbols.cs:554-557` pass empty protected-root
  lists from their section-specific preview-export buttons.

**Required:** reuse the existing canonical-path/ancestor-link guards and include
the package, native inputs, library, saved selections, and other protected roots
for every UI export route. Test PNG and GIF destinations through ancestor junctions
and exports attempted inside packages.

### 9. High: the new checkpoint's validation claim is too strong

`New-DqixRomCheckpoint.ps1:27-59` validates canonical PNG pixels but does not
validate occurrence-to-asset joins, canonical paths, original-image identities,
or per-asset occurrence counts before setting `ArtifactValidated = true`.

A synthetic catalog with valid canonical pixels and two occurrences pointing to
nonexistent assets was accepted as `validated`. A separate singleton-occurrence
fixture failed on `.Count` because the conditional assignment unwraps the array.
The existing `New-DqixViewerCheckpoint.ps1:73-114` contains substantially stronger
reusable validation rules; baseline preservation can remain a separate concern.

**Required:** share the applicable validators and cover empty, singleton, duplicate,
missing-source, invalid-join, changed-image, and changed-manifest cases.

### 10. High: clean-room tests can pass without the promised outcome

`Test-DqixCleanRoom.ps1:56-89` makes library/checkpoint production optional, catches
library failures as warnings, and prints SKIP when no usable checkpoint exists.
It never launches the viewer validator. A green result therefore does not establish
that a fresh user can run the application.

**Required:** require a nonempty validated library, checkpoint, packaged runtime
dependencies, and successful launcher `-ValidateOnly` in a genuinely isolated
workspace with no development artifacts available. Keep optional research tests
separate from mandatory release gates.

### 11. Publication gate: licenses and dependency notices remain unresolved

There is no project `LICENSE` or `THIRD-PARTY-NOTICES.txt`. The source license is
an owner decision. No license/notice files were found in the inspected bundled tool
directories. `DEPENDENCIES.md` acknowledges missing notices, but the builder skips
them if absent and can still report success.

**Required:** choose the source license, verify the exact upstream tool versions
and redistribution terms, include their notices, and make missing notices fatal
for binary releases. Do not infer rights to derived game images from tool licenses.

## Public-facing polish

- Add a root `README.md` explaining the project, Windows/PowerShell 5.1 requirements,
  supported USA ROM scope, current limitations, setup status, and test commands.
  The 1,400-line `DQIX-VIEWER-README.md` mixes user instructions and historical
  private research. For example, lines 1075-1087 still describe old timing and
  animated-model exclusions, while lines 1118-1120 call startup synchronous.
  Separate current instructions, architecture, research history, and roadmap.
- Add a ROM-free Windows test runner/CI job. Clearly separate synthetic tests,
  optional local-ROM integration tests, and interactive/high-DPI accessibility
  checks. Never upload integration artifacts containing game imagery or local paths.
- Extend `.gitignore` intentionally for `LICENSE`, notices, `.github`, and any
  chosen source/test/docs layout. The current default-deny rule ignores all of
  these, as well as Python helpers referenced by research documents. Keep the
  default-deny protection for ROMs, tools, exports, caches, and private receipts.
- Parameterize or exclude `FindLz.ps1`, `RunCmp.ps1`, and `Test-Extract.ps1`.
  They are local scratch scripts, not portable tests. Redact owner-specific paths
  from public documentation. Do not delete them as part of an unrelated cleanup.
- Review text evidence/status JSON for publication suitability. In particular,
  `texture-export-status.json` is historical session/release state rather than a
  portable runtime default. Removing it later would not remove it from history.
- Resolve source-encoding policy deliberately: five PowerShell scripts contain
  non-ASCII bytes without a UTF-8 BOM, a Windows PowerShell 5.1 portability concern.
  `git diff --check` also reports extensive CRLF-related diagnostics under the
  existing `* -text` policy. Do not bulk-normalize byte-pinned sources/receipts;
  distinguish line-ending noise from real whitespace and invalidate caches when
  authored source bytes intentionally change.
- The new asset-link helper is compiled but its load/resolve functions have no
  production call sites. Treat it as preparatory research, not an integrated feature.
- Add contributor instructions, a version/changelog policy, and issue templates
  requesting logs without ROMs, extracted assets, or private evidence packages.

## Checks performed

- Inventoried all 194 Git-eligible files: 168 tracked plus 26 untracked at review
  start, with 38 tracked files modified and nothing staged.
- Parsed all 135 top-level PowerShell scripts: zero parser errors. All eight
  top-level JSON files parse. All 27 production startup C# helpers compile together.
- Inspected reachable local history: 25 commits, 315 distinct blobs, approximately
  9.3 MB of uncompressed blob content; no ROM, image, or executable file paths.
  This is not a legal audit of text-embedded content or a comprehensive secret scan.
- A basic eligible-file credential/local-path scan found owner-path references in
  scratch scripts/docs; no credential-pattern hits. No claim of exhaustive secret
  detection is made.
- Passed **532 targeted assertions/checks**: startup 58, inspection timing 87,
  geometry previews 43, validation snapshots 10, protected inputs 13, synthetic
  texture round-trip 105, synthetic area scenes 11, and synthetic symbols 205.
- Passed both new PNG and three-frame GIF service smoke tests.
- Successfully loaded the existing real private catalog through the underlying
  initializer using a fresh cache; separately reproduced the launcher failure.
- Independently reproduced the LZ11, ancestor-junction, checkpoint output-contract,
  invalid occurrence acceptance, singleton-occurrence, and headless cancellation
  issues described above.

Tests wrote fresh ignored run folders and synthetic/cache fixtures. The release
builder and full clean-room pipeline were not run because of the identified
deletion/packaging risks. No visible UI usability, screen-reader, high-DPI,
whole-ROM reconstruction, or exhaustive model/animation validation was performed.

## Recommended order

1. Fence off public release contents and destructive output handling.
2. Fix first-run identity/data-root orchestration, runtime dependency closure,
   decompression, and checkpoint validation.
3. Fix preview-export guards and enforce a genuine clean-room launch gate.
4. Resolve licensing, write public onboarding docs, and add ROM-free CI.
5. Review/stage coherent source commits; explicitly inspect the staged file list
   and diff before any push. Build and publish binaries only after the isolated
   bundle passes the mandatory release gates.
