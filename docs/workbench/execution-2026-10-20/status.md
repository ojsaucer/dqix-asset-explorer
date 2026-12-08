# Goal-alignment execution status

Date: 2026-10-20. Authority: `docs/workbench/GOAL-ALIGNMENT-EXECUTION-PLAN-2026-10-20.md`.
Status vocabulary: Pending, Running, Implemented, Verified, Blocked.

## Candidate frozen and validated; fresh preparation complete (2026-10-21)

Owner authorized candidate freeze and fresh ROM preparation. Both are now complete.

- Source bytes: 93 release files, source-tree SHA256
  `E569E539F24BE8BB3D0DC53CFFF8F2F4C4088B53B3BC98EFFA2D74A2779000FA`
  at HEAD `76c109e98c7fe47ae46df4c545591d127fe2e6a3`; the full registered gate
  (**46/46 rows**) passed with no source changes
  (`%TEMP%\opencode\workbench-candidate-freeze.log`).
- Canonical clean-room candidate: `C:\q\cand-20261021-191428`; app manifest
  SHA256 `B1A3CD7D2F7F37D5D67D307E145906FC417F67E7FA1ACD418C5815F71C7BC7F3`,
  93 entries; archive SHA256
  `BBCD4358905510C2D877B3119F328ADBC762FA64C9A8F36ED3A39C511929461E`.
- Fresh preparation: checkpoint SHA256
  `F26141158D4ED709CB452C4C74445EBB81197A0AB431EC68A8304390453F7EFF`;
  15,961 canonical assets, 20,954 occurrences and 268 maps. Launcher validation
  passed and no game assets were published into the app bundle.
- R2 packaged research: **45/45 PASS** on the build directory
  (`C:\q\r2-20261021-195545`) and **45/45 PASS** again on the extracted archive
  (`C:\q\r2-archive-20261021-202054`).
- Q2 internal-NTFS relocation: **44 checks PASS** across the pre/post evidence
  (`C:\q\q2-20261021-195815\q2-evidence.json`): old test-owned root unavailable,
  explicit repair, default flat `DQIX_DATA` discovery, saved selection, and research
  projects reopening. The copied derived cache did not preserve its private ACL;
  it was preserved aside and the moved default launcher recreated a private cache.
  That is a copy-fixture limitation; a normal NTFS move preserves ACLs.
- F2 canonical performance: **PASS**, no failed checks
  (`C:\q\f2-20261021-201426\output\performance.json`). Warm search **272.342 ms**
  (limit 500), native preview **46.429 ms** (250), map preview **93.178 ms** (250),
  cold first useful **12,491.5 ms** (60,000), first model **45,073.402 ms**
  (180,000), warm heartbeat p95 **103.331 ms** (200), cache growth flat at
  `142310643` bytes across three cycles.
- Freeze record: `docs/workbench/execution-2026-10-20/candidate-freeze-20261021.json`.
  The candidate remains frozen; no commit, publication, or release was performed.
- A Q2 setup pointer initially resolved the canonical checkpoint and rewrote its path
  field. It was restored byte-for-byte from the untouched disposable copy and
  verified at `F261...7EFF` before Q2 and F2; no canonical app, asset, or checkpoint
  content remains changed.
- H3a/H2b manual findings remain open, and human/visual/DPI/exFAT acceptance remains
  Blocked/Not tested. This is not release acceptance.

## Current checkpoint — owner recheck follow-up (2026-10-21)

The owner's recheck reports Fonts, Ctrl+Backspace and real DPI 150/200% pass;
sprite timing and model-viewport cropping remain failed, and owner H7 history
discoverability failed. H4b, H8 and assistive-tech are skipped/unreported. The owner
attachment has no build ID. Plain-English **Explain it simply** and visible
**Show review history** navigation were added after that feedback; focused guidance
suite is **75 PASS**. Latest development recheck bundle:
`owner-ready-20261021-191155`, manifest
`B1A3CD7D2F7F37D5D67D307E145906FC417F67E7FA1ACD418C5815F71C7BC7F3`, 93 entries,
zero mismatches, packaged Research **45 PASS**. Sprite Normal is now the prior 4x rate
with an 8x ceiling; DS-screen fits below 256x192. Final registered gate: **46 distinct
suites PASS**, exit 0, zero source changes (`%LOCALAPPDATA%\Temp\opencode\u3dc3c`).
The earlier 47-row run duplicated the timing suite and is superseded. Owner H2b/H3a
confirmation remains pending; no fresh ROM preparation or release was run in this
continuation.

**Owner launch incident (resolved):** the handoff launcher had literal `` `r`n ``
escapes instead of real newlines, and the bundle's `app` folder had lost 11
allowlisted runtime files, so the app could not start. The bundle was rebuilt from
its intact archive, verified 93/93 present and hash-matched, and relocated to
`C:\Users\johnn\Desktop\dqix-owner-recheck-20261021`. From there the exact launcher
validates (exit 0), the GUI opens in 8.5 s, and the packaged Research workflow
passes 45 checks. The cause of the file deletion is still unidentified and is
recorded as an open follow-up in
`execution-2026-10-20/owner-recheck-bundle-incident.md`.

**Owner authorization (2026-10-21):** freeze the candidate and run fresh ROM
preparation. This supersedes the prior hold only for those operations; no commit,
publication, or release is authorized. The exact current bytes passed the full
**46/46** registered rows with no source changes
(`%TEMP%\opencode\workbench-candidate-freeze.log`); the clean-room run is now the
canonical candidate build and fresh preparation.

## Latest — owner-finding implementation verified; recheck bundle ready

Read `owner-review-implementation-checkpoint.md` first. The corrected tree passes the
registered gate: **45/45 PASS, exit 0, zero changed source files** (`fin-3e2f51`).
A path-budget defect the gate exposed is corrected: the durable writer reserved 60
characters for retained journals but needed 61, so it now refuses over-budget paths
with one actionable reason before creating anything, and the session budget uses the
same constant (`Test-DqixTransactionPathBudget.ps1`, 5 checks).

Owner recheck bundle `recheck-20261021-145744` is built and verified: 93 manifest
entries with zero mismatches and zero source/package differences, packaged dependency
verification 92 files, packaged research **45 PASS**. Failed-rows-only instructions
are in `docs/workbench/OWNER-RECHECK-2026-10-21.md`.

Still open: animation calibration, real 150%/200% DPI confirmation, the H8 import
round trip, independent second-person review, external-device/exFAT cases, candidate
freeze and fresh-ROM preparation. No commit, publication or release approval.

## Latest — owner manual results received; acceptance failed

See `owner-review-results-2026-10-21.md`: **4 sections Pass / 4 Fail / 1 Skipped**.
The font Ctrl+5 crash is diagnostic/source-confirmed; subsequent startup cancellation
is recorded but its cause is unresolved. Model resizing/scene GDI+, animation,
Ctrl+Backspace and real-DPI findings remain open. The owner's highest-priority
requested improvement is plain-language Research guidance. H6 shutdown Cancel
passed. H7 saved review details are confirmed on disk by a non-mutating read, but
their visibility after reopen remains uncertain. Prior automated green is not
manual acceptance and does not close these owner findings.

## Latest — human review build ready, native-model measurement passed

`human-review-preparation.md` identifies the current packaged review build and
launcher. Packaged research **45 PASS**; existing-data performance **all budgets
PASS**, exit 0. Native-model cache populated during the cold startup-cache sample
then stayed stable through three warm samples; old pending directories **45 -> 45**,
zero new names, checkpoint hash unchanged. No cache was deleted. An outer inventory
total-summing error was corrected from saved JSON file lists and documented without
rerunning or discarding results. Manual instructions/feedback template are in
`docs/workbench/HUMAN-REVIEW-2026-10-21.md`. Automated timings are finished, so the
owner can start the manual session. This is not candidate/fresh-ROM or human acceptance.

## Latest — thumbnail shutdown integrated (synthetic)

Current stable-source integration: **39/39 PASS**, release safety **108 PASS**,
public readiness **17/17 PASS**. The independent integrator replay closes the
original P2 paint failure for reviewed UI-thread paths (**4/4 probes PASS**).
Second-agent rereview was blocked by a usage limit; no agent sign-off is claimed.
See `thumbnail-shutdown-integration-closeout.md`. Earlier pending/unfixed statuses
below are historical. Native-model remeasurement, live-writer-safe crash-orphan
policy and candidate/human/device acceptance remain separate work.

## Thumbnail fix follow-up — implementation returned, review pending

Independent review returned **request changes** for a confirmed bitmap-lifetime
defect during final shutdown: retained live galleries can paint disposed images.
The implementation worker is correcting it and adding coverage from the independent
probe. Prior 43-check green and the in-flight master do not close this finding.
See `thumbnail-shutdown-independent-review.md`.

`thumbnail-shutdown-fix.md` records the implemented cancellation/drain/resource
lifecycle correction, 43 new synthetic checks and seven targeted passing suites.
Independent review and the actual **39-script** master are now running. Do not
carry the earlier unfixed-diagnostic status forward as if no implementation exists,
or call the fix integrated before those results return.

Count correction: current AST has 39 distinct registrations; the earlier
`f02e63e\workbench.log` has 38 actual passing table rows despite its reported 37
label. Preserve exit/result evidence, but use these inspected counts going forward.

## Latest parallel closeout (2026-10-21)

See `parallel-closeout.md` for the current continuation, including a deliberately
failing synthetic thumbnail-shutdown diagnostic. It confirms active factories and
retained cache memory after browser disposal; cancellation/drain/disposal is now a
local engineering blocker. Historical integrated green below does not cover that
diagnostic. R4 occurrence-image containment is corrected (60 checkpoint assertions).
The new dependency-default regression passes (3 checks). An initial deeply nested
TEMP integrated run failed five path-length cases; failure evidence is retained and
compact-root reruns are tracked in the closeout report. No failed run is a pass.
The compact-root targeted rerun and 36-script master exposed workspace rollback
and repair-diagnostic assertion failures. Independent diagnosis led to a shorter
restore sibling filename (boundary regression passes; workspace suite 90 PASS) and
raw-summary/on-disk containment checks (repair UI 95 PASS). The 36-script run remains
34 PASS / 2 FAIL historical evidence. The final **37/37 registered-script run PASS**
returned exit 0 with zero changes to the five snapshotted corrected source/test
files. Log: `%TEMP%\opencode\f02e63e\workbench.log`. This does not cover the
deliberately failing thumbnail diagnostic or establish candidate/human acceptance.
See the closeout report for exact logs and new test registration.

The actual packaged startup script has cold/warm visible-window measurements, but
not established first-useful-result or CMD/VBS timings. No fresh preparation,
candidate freeze, commit or release was performed in this continuation.

## Active correction execution

Latest: independent re-reviews of the corrected transaction, checkpoint and
acceptance paths returned. Their concrete findings were fixed; see
`Q1-rereview.md`, `checkpoint-rereview.md`, `acceptance-rereview.md` and the top of
`correction-progress.md`. The final tree compiles; targeted repair (14), portable
map (158), workspace (90), repair UI (91), checkpoint (56/53/67), performance
contract (50), research-review (44) and viewer-selection (60) suites pass.
Packaged R1 on the final development bundle passes 45 checks:
`%TEMP%\opencode\dqix-final3-bundle-20261020-224538`, release manifest SHA256
`2DF1195DAA374707FBB6F65EAA204EFD0E1ADF616DFD87DD4467964062203DA9`;
R1 evidence: `%TEMP%\opencode\r1-final3-20261020-224544`. This is not a frozen candidate.

**Owner accepted the F1 `warm-search` overage as within acceptable limits
(2026-10-20).** This is an accepted deviation, not a technical pass: three
corrected-byte runs remain `Fail` at 539.686, 550.235 and 653.72 ms against the
unchanged 500 ms ceiling; the profile run also measured heartbeat p95 230.204 ms
over 200 ms. No budget was relaxed, no sample dropped and no warm-up cycle added.
The two non-profile runs passed every other F1 budget, including startup-cache
stability. Final integrated acceptance: **35/35 registered scripts PASS**
(`workbench-final3.log`; the master runner registers 35, not 36); release safety
**108 PASS**; public readiness **17/17 suites PASS**. Checkpoint producer suites
pass separately (56/53/67). Gate C is technically unblocked by the owner
disposition; human/DPI and exFAT/power-loss acceptance remain Blocked/Not tested,
and no candidate freeze or preparation has occurred.

The owner clarified that the correction order is an implementation assignment.
See `correction-progress.md` for current implementation and exact targeted results.
Transaction/recovery, checkpoint validation and UX/performance corrections are
implemented; the independent re-reviews returned and their concrete findings were
corrected. Final integrated regression is 35/35, with checkpoint suites separate
(56/53/67). The older handback and Verified labels below are historical evidence,
not the current candidate-readiness determination. No candidate freeze/preparation
yet; the accepted F1 deviation is no longer a candidate-readiness blocker. Separate
explicit freeze/long-operation approval and candidate/human acceptance remain outstanding.

## Historical development evidence (superseded by active correction execution above)

The following sections through I1/Gate B retain the results and open findings as
recorded at those earlier checkpoints. Their "current", "latest", "open" and
Blocked labels are historical, not instructions or claims about the final3 tree.
Recovery is now implemented and interruption-tested; the current bundle, re-review,
35/35 integrated result and owner-accepted F1 deviation are recorded above.

### Historical continuation: retained-backup safety fix

- Repair now stores retained originals under the ROM scope's
  `.dqix-repair-backups\<transaction>` directory, outside all receipt-managed
  stages. It does not weaken the stage verifier or discard old backups.
- `Test-DqixPortableMapRelocation.ps1`: **60 checks PASS**, including the real
  `DqixPreparationFiles.Verify` for maps/library/checkpoint after legacy and
  relative-row relocations. Log: `%TEMP%\opencode\portable-map-backup-fix.log`.
- `Test-DqixWorkspaceRelocation.ps1`: **87 checks PASS**. A Windows path-length
  regression from long backup names was found and fixed with compact unique
  transaction/suffix names. Log: `%TEMP%\opencode\workspace-backup-fix.log`.
- Full acceptance: **33/33 PASS**, log
  `%TEMP%\opencode\workbench-acceptance-backup-fix.log`; compile: `compile ok`;
  release safety: **108 PASS**, log
  `%TEMP%\opencode\release-safety-backup-fix.log`.
- These results supersede earlier backup-location findings and 53-check map
  results below. The last measured development bundle predates this repair-only
  change; its R1/F1 results remain evidence for those exact earlier bytes, not a
  certification of the latest tree.
- Crash recovery remains unresolved. The read-only subagent design is retained
  in `interrupted-repair-design.md`; no journal/recovery implementation or
  interruption acceptance is claimed. Gate C remains Blocked.

## I0 preflight (Verified)

- Repository HEAD: `76c109e98c7fe47ae46df4c545591d127fe2e6a3`
  (`Record fresh R3 preparation and acceptance`).
- `git status --short` at execution start:
  - `?? DebugCleanRoom.ps1` (pre-existing untracked item; preserved)
  - `?? docs/workbench/GOAL-ALIGNMENT-EXECUTION-PLAN-2026-10-20.md`
- Available storage on the working volume: 39.8 GiB free (internal NTFS).
- PowerShell 5.1.26100.9711, .NET Framework 4.0.30319.42000, Windows
  10.0.26300.0. No new dependency or UI framework is introduced.
- Reference ROM located without copying:
  `Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`,
  268,435,456 bytes, SHA256
  `A5BBE96F69256D973C145D92E69BB8813B6F07EDF28ABFD9D69B9C2C75599B32`.
  This matches the recorded R3 acceptance identity.
- Existing R3 fresh prepared workspace (read-only validation):
  - Root: `%TEMP%\opencode\dqix-r3-fresh-20261020-073746`
  - Pointer: `DQIX_DATA\a5bbe96f69256d97\prepared-workspace.json`, schema 1.
  - Checkpoint: `...\b-b5c37d1a7365\checkpoint\viewer-checkpoint.json`.
  - Recorded and actual checkpoint SHA256 both
    `DDBE2F3BF07E16DB608F74025E2EAE219681E1BF2B5FC995C1201FA3EEF98062`.
  - Checkpoint schema 1, status `validated`, `ArtifactValidated=true`,
    `PublicationPerformed=false`; 15,961 canonical assets, 20,954 occurrences.
  - Map index: 268 rows; every current row uses an absolute `SourcePath`.
- Facilities:
  - Internal NTFS workspace only. No removable/exFAT test volume is available;
    those acceptance rows will be recorded Not tested.
  - GUI automation is available (owned windows). No genuine separate 100/150/200%
    DPI environment and no independent human reviewer are available. Agent-controlled
    screenshots are not human usability evidence.
- Long-operation permission: **Not granted.** The assignment to execute this plan is
  not the separate explicit approval required by I3 for ROM preparation/clean-room.
  Synthetic and existing-data work proceeds; Gate D remains blocked unless separate
  approval is supplied.
- Untracked user work is preserved. No reset, force deletion, or broad file move is
  authorized.

## Frozen map path contract (I0 decision)

1. New public map rows store `SourcePath` **relative to the prepared data
   workspace**. Source labels, `OriginalId`, `SourceSHA256`, and all other row fields
   are unchanged.
2. The map reader receives an explicit data root, resolves the relative path once,
   and rejects rooted relative fields, traversal/empty segments, device/stream syntax,
   and reparse-point escapes before reading bytes.
3. Every read validates SHA256 and the parsed OBG layout before preview use.
4. Legacy absolute rows remain readable only when the absolute path is inside the
   validated prepared data workspace. Relocation of such rows is explicit, plan-first,
   backed up, and hash-preserving.
5. No new durable schema version is introduced by this change. The existing v2
   prepared-workspace pointer remains the relocation output.

## Hash dependency inventory for map-index changes (P1 input)

Changing the map index changes these dependent records:

- `TEXTURE_MAPS\obg-sources.csv` and its SHA256/bytes in `stage-maps.json`.
- `TEXTURE_LIBRARY\obg-sources.csv` (copy) and its SHA256/bytes in
  `stage-library.json`.
- Checkpoint `Inputs["obg-sources.csv"]` and the `Manifests` entry named
  `obg-sources.csv` in `viewer-checkpoint.json`.
- `prepared-workspace.json.CheckpointSHA256` after the checkpoint is rewritten.
- `stage-checkpoint.json` SHA256/bytes for the rewritten checkpoint.
- Any viewer startup cache keyed by the checkpoint/manifest hashes (expected rebuild;
  cache is derived, never evidence).
- `TEXTURE_MAPS\summary.json` binds only `InventorySHA256`, not map row paths, so it
  is unchanged unless the inventory changes.

`TEXTURE_MAPS` and `TEXTURE_LIBRARY` copies are both owned by the same validated
checkpoint. Repair must update both copies or refuse the whole operation. Partial
repair is never acceptable.

## P1 portable map evidence (Verified synthetic; Q1 follow-ups)

Implementation points now in the working tree:

- `Export-DqixMapSources.ps1` requires `-DataRoot` and writes hash-bound
  workspace-relative `SourcePath` values; it validates the OBG header/layout inline
  without loading `DqixGraphics`.
- `Repair-DqixPreparedWorkspace.ps1` plans and validates both map copies plus every
  dependent hash, stages all writes, updates the v2 pointer atomically, retains
  per-file backups, refuses partial/invalid plans, and treats repeated apply as a
  no-op. Rollback is exercised by the relocation test.
- `DqixWorkspace.ps1` adds `Get-DqixSafeRelativePath` and reads pointer/checkpoint
  JSON with `Get-Content -Raw -Encoding UTF8`.
- `DqixTextureViewer.cs` resolves relative map rows against an explicit data root,
  rejects rooted/traversal/device/reparse escapes, and validates SHA256 plus the
  parsed OBG layout before preview.
- `New-DqixViewerCheckpoint.ps1` validates relative rows against its explicit
  `SourceRoot` and permits legacy absolute rows only inside it; callers must pass
  the prepared data root because the default is the code directory. Producer-side
  map-row validation in `New-DqixRomCheckpoint.ps1` remains an open Q1 finding.

Verification commands and exact results:

- `CompileAll2.ps1` -> `compile ok`.
- `Test-DqixMapSources.ps1` -> 14 checks.
- `Test-DqixPortableMapRelocation.ps1` -> 53 checks. Fixture coverage: legacy
  unmoved v1, relocation into a path with spaces/non-ASCII, plan-only writes,
  retained backups, v2 pointer, relative rows, repeated apply no-op, actual
  startup/map-reader resolution, traversal/rooted/reparse rejection,
  tampered/missing OBG, bad-map refusal, read-only apply denial and retry,
  partial-copy refusal, both-copies-missing refusal, successful relative-row
  relocation with checkpoint-receipt update, and rejection of an absolute legacy
  row when no data root is supplied. Latest evidence:
  `%TEMP%\opencode\dqix-portable-map-59af2afbfdbc458798326c3e4a294b17`.
- `Test-DqixWorkspaceRelocation.ps1` -> 87 prepared-workspace relocation checks.
- `Test-DqixWorkbenchAcceptance.ps1` -> all 33 scripts passed after the
  independent-review fixes, including the portable map and research-navigation
  tests. Log:
  `%TEMP%\opencode\workbench-acceptance-20261020-postfix.log`.
- `Test-DqixReleaseSafety.ps1` -> 108 release/path/discovery checks; latest
  evidence:
  `%TEMP%\opencode\dqix-release-safety-82973c6534614f34a58cc554f67ee451`.
- Independent audit follow-ups fixed: relative-row relocation now updates
  `stage-checkpoint.json`; both missing map copies are refused; full-path map
  `Inputs` keys are recognized; and reparse ancestry is rejected before a
  thumbnail read. The continuation also moved backups outside stage directories.
  Open findings retained for Q1: crash atomicity after the
  checkpoint rewrite, producer-side
  268-row/distinct-source validation, checkpoint source-root defaults, incomplete
  device aliases, nested-scope plan listing, and CLI content serialization.

## R1 packaged research evidence (development only)

- Harness: `Test-DqixFreshPackageResearch.ps1`. It requires an extracted bundle
  outside the checkout, a candidate checkpoint outside the checkout, and fresh
  portable/output roots. It performs no ROM preparation.
- Historical R3 bundle development reference:
  `%TEMP%\opencode\dqix-r3-fresh-20261020-073746`; release manifest SHA256
  `3B0C80BB78D4A1C07AD8570E6CF5DB07747F49DA21F4120C109C8887DF1DAEF4`;
  44 packaged-research checks passed against it before U2.
- Historical post-fix development bundle (superseded by final3 above):
  `%TEMP%\opencode\dqix-postfix-bin-20261020-182859` (93 files, includes the
  pinned converter); release manifest SHA256
  `436A5095ABA509C82B6BF0109133C7422580A78CC1F2156E92FCC3164BB27B6E`.
  Package hashes: viewer `1136BF12...6F2BE1A`, research panel
  `1BE84EA9...54612D5F`, research store `5AD22179...F869EC175D`, pilot
  `E9623BC9...C6D01BF64`, startup `13B21195...B2910A68A8B`, launcher
  `4A8A4CFD...45182CB75`.
- Earlier development bundles: post-I1
  `%TEMP%\opencode\dqix-post-i1-bundle-20261020-171759` (manifest
  `F5BD9E1A...D3DDD5A`) and U2
  `%TEMP%\opencode\dqix-u2-bundle-20261020-162721` (manifest
  `E162FF59...BFCCBF8`). Their evidence is historical, not current.
- Checkpoint: `...\b-b5c37d1a7365\checkpoint\viewer-checkpoint.json`, SHA256
  `DDBE2F3BF07E16DB608F74025E2EAE219681E1BF2B5FC995C1201FA3EEF98062`.
- Catalog: 15,961 assets, 20,954 occurrences, 1,446 sprite sources, 268 map
  sources, cold cache, fingerprint `80CCCAD0...2CD1BC3D`.
- Historical result: PASS, 45 packaged-research checks on that post-fix bundle.
  Evidence: `%TEMP%\opencode\r1-postfix-bin-output-20261020-183720`; earlier
  post-I1 evidence:
  `%TEMP%\opencode\r1-post-i1-output-20261020-171845`.
- The structured pin now carries the reviewed source hash:
  `SourcePinContentFingerprint=b9e4548ae64a4031dfbeaa7d320651774f5495ea8e3dd88f83b4ef1bd12ded0a`.
  The U2 code copies it only when repository, commit, region, module, address and
  symbol still match the selected citation; changing the asset or proposal
  selection clears the pending citation.
- Control path exercised: fresh catalog -> investigate numeric record 2
  (`she-slime`, model `z000b`, proof
  `proof:8fcb49936a86ad8d90f5a38faf32f203f7dcdbc3ddd9ac19d6babb6fa98dc28e`,
  native leaf `4C8BCE4B...6FBE3C`) -> two exact texture bindings -> explicit
  combat-model-loader citation -> local hypothesis -> save/close/reopen ->
  explicit proposal selection -> local review -> JSON+Markdown export ->
  second-project import -> deliberate same-ID conflict (entity keep-existing,
  proposal use-incoming) -> reopen. Also covers cancellation, unavailable
  citation index, tampered disposable source refusal and byte-unchanged
  originals.
- Baseline `Test-DqixMonsterNamingWorkflow.ps1` against the same R3 data passed
  23 checks (repository code); private reports remain outside the release.
- Reproducibility note: the first U2 run failed before the reopened proposal was
  explicitly selected, so local review was not linked; the harness now selects
  the reopened row before review. A later U2 run reproduced
  `Investigation unavailable: Stale or modified proof; rerun investigation.`
  (evidence:
  `%TEMP%\opencode\r1-u2b-output-20261020-163002\failure.json`). The harness now
  waits for `PageReady` and `InspectorReady` before investigating; two subsequent
  runs passed 45/45. The cause is not established; both outcomes and the flake
  signal are retained. Final R1 acceptance still requires the I3 candidate.
- The review is an **automated local review**, not independent human acceptance.
  No DPI, runtime execution, ROM preparation or upstream verification is claimed.

## U1 research navigation evidence (audit complete)

- Harness: `Test-DqixResearchNavigationAcceptance.ps1`; 36 checks against the real
  main form/research panel with a synthetic 4x4 PNG library and a disposable
  project. No ROM/checkpoint/game data.
- Evidence: `%TEMP%\opencode\researchnav-8cb93ccb49de\ux-audit.json` plus six
  recorded screenshots. Result: PASS 36 checks, 5 harness findings.
- Ranked punch list: `docs/workbench/execution-2026-10-20/ux-audit.md`. It records
  six findings total (the sixth is R1's optional structured fingerprint gap):
  980x650/font-scale content collapse, buried/hardcoded investigation entry,
  cramped evidence/citation area, unnamed selected-asset label, investigation
  failure not shown at the action, and the optional citation fingerprint.
- Production UI was not changed in U1. Stable behaviors verified: shell mode/tab
  binding, three research sub-tabs, accessible investigation controls, selected
  identity retention, evidence/proposal separation, draft retention, distinct
  proposal/main search queries, explicit unavailable citation state, idle failed
  investigation with no mutation, rapid tab changes, theme propagation, no
  duplicate mnemonics, readable artifacts and byte-unchanged synthetic input.
- U2 resolved the six baseline findings; the post-U2 harness now reports 43 checks,
  0 findings. See the U2 section below.

## U2 research usability slice (Verified)

- Production changes: `DqixResearchPanel.cs` and the error-routing portion of
  `DqixTextureViewer.cs`. No research schema, automatic citation, automatic review,
  guessed relationship or full navigator rewrite was introduced.
- Implemented: bounded scrollable project strip; named `Source investigation...`
  bridge; scrollable 170 px evidence area; named/focusable `Citation check...`
  jump; named selected-asset label; investigation failure shown at the action;
  citation fingerprint propagated only after field-for-field pin revalidation.
- Harness: `Test-DqixResearchNavigationAcceptance.ps1`, 43 checks, 0 findings.
  Latest evidence: `%TEMP%\opencode\researchnav-1ba3905918f9\ux-audit.json`
  plus six screenshots. Post-U2 layout metrics: normal research-pages height
  `250`, minimum `113`, simulated cumulative `1.25x` height `121`, cumulative
  `1.5x` height `31`; evidence/preview `304x170` and `220x170`.
- Full synthetic gate after the independent-review fixes:
  `Test-DqixWorkbenchAcceptance.ps1` PASS, 33/33 scripts, including
  `Test-DqixViewerShellBinding.ps1`, `Test-DqixResearchWindow.ps1`,
  `Test-DqixNavigation.ps1`, `Test-DqixDarkMode.ps1`, and the new
  `Test-DqixResearchNavigationAcceptance.ps1`. Latest log:
  `%TEMP%\opencode\workbench-acceptance-20261020-postfix.log`.
- Independent read-only code review found and led to two bounded fixes: stale
  investigation previews are cleared on a new result, and the citation jump is
  disabled without a research session. Open non-blocking follow-ups are recorded
  in `ux-audit.md` (viewer `LastError`/shell error lifecycle, implicit first-asset
  selection, and several harness assertions that are weaker than their claims).
- The U2 author also ran the U1 audit and integration; this is not independent
  human/visual acceptance.

## F1 candidate/cohort performance evidence (development)

- Harness: `Measure-DqixCandidatePerformance.ps1`; `Measure-DqixNavigation.ps1`
  is now an explicit-argument compatibility entry point. Both require an extracted
  candidate, explicit checkpoint, fresh cache root and fresh output root. The
  historical repository checkpoint and hardcoded `113340` count are gone.
- Historical pre-correction full run against the post-fix binary bundle/R3 checkpoint:
  PASS, one cold application-cache sample plus three warm samples. Evidence:
  `%TEMP%\opencode\perf-out-postfix4-20261020-183322\performance.json`.
- Ceiling results (maximum sample): cold first useful `11,489.0 ms` (<=60,000);
  warm first useful `8,150.7 ms` (<=30,000); warm search `410.7 ms` (<=500);
  native preview `122.7 ms` (<=250); map preview `60.3 ms` (<=250); first model
  availability `44,287.5 ms` (<=180,000); warm peak `328.7 MiB` (<=1,024 MiB);
  heartbeat p95 `180.5 ms` (<=200) and maximum `452.0 ms` (<=1,000); startup
  application-cache bytes identical across the three warm cycles
  (`155,876,771` each). The search maximum is close to budget on this host.
- A preceding full run against the same bundle failed honestly and is retained:
  `%TEMP%\opencode\perf-out-postfix3-20261020-182905` measured warm search
  `487.7` (pass) but native preview `496.7` (fail), with heartbeat p95 `194.8`
  and maximum `483.1`. The isolated native/search stalls track host scheduling
  pauses, not named search work; the final run passed with the same budgets.
- Earlier post-I1 full runs intermittently missed the search ceiling and are
  also retained: `171937` (search `618.0`, p95 `394.6`), `172421` (search
  `648.7`, p95 `376.4`), `173033` (search `616.3`), and `173824` (search
  `563.7`). A profile run (`173542`) measured search `606.3` with profiling
  overhead, so its native-preview figure is not acceptance timing. The harness
  warms the query path, waits for a quiescent `PageReady` baseline, primes the
  heartbeat timer, measures until the filtered result count (thumbnail paint
  excluded), records individual maxima, and now fails fast on a model-index
  error. The source-only bundle lacks `apicula.exe`; F1 uses the 93-file binary
  development bundle.
- Limits: cold means a fresh application cache only, not a cold OS disk cache.
  First useful results run from worker process start to `PageReady` plus
  `InspectorReady`, excluding `.cmd`/`.vbs` shell latency. Warm search measures
  filtered result availability, not thumbnail paint/decode. The model cache is
  the existing derived cache in the prepared workspace and was not cleared.
  Heartbeat is an agent-controlled 50 ms timer probe, not a human usability
  result. No external/removable media was measured. These are F1 development
  measurements, not F2 candidate acceptance.

## I1 / Gate B evidence (synthetic)

- Complete uncommitted diff inspected; no reset, revert, force deletion or broad
  file move was performed. Pre-existing `DebugCleanRoom.ps1` remains untouched.
  `CompileAll2.ps1` -> `compile ok`.
- `Test-DqixPortableMapRelocation.ps1` -> 53 checks. It builds 268 synthetic map
  sources, moves the complete workspace to a path with spaces and non-ASCII
  characters, makes the test-owned old root absent, repairs/validates the
  checkpoint and receipts, and opens the actual map reader. The actual map
  preview succeeds after relocation and reports the parsed `24 x 16` layout;
  partial map copies, both-missing map copies, and a bare absolute legacy row
  without an explicit data root are refused without mutation. Relative-row
  relocation now also updates `stage-checkpoint.json`.
- Full `Test-DqixWorkbenchAcceptance.ps1` -> 33/33 scripts PASS, including the
  portable map, workspace relocation, research window, research selection,
  shell binding, navigation, dark mode and research-navigation suites. Log:
  `%TEMP%\opencode\workbench-acceptance-20261020-postfix.log`.
- `Test-DqixReleaseSafety.ps1` -> 108 checks PASS; `Test-DqixPublicReadiness.ps1`
  -> all 17 ROM-free suites PASS. Final logs:
  `%TEMP%\opencode\release-safety-final3.log` and
  `%TEMP%\opencode\public-readiness-final3.log`.
- Gate B's synthetic moved-workspace proof is satisfied. Q1 still requires a
  separate independent reviewer; this session's subagent audit and inspection
  do not replace independent human/session sign-off.

## Task and gate table

| Task/Gate | Owner | Base SHA | Status | Evidence | Next dependency |
| --- | --- | --- | --- | --- | --- |
| I0 preflight | integrator | 76c109e | Verified | this file | P1/R1/U1 |
| P1 portable map producer/repair | integrator | 76c109e | Verified (synthetic; re-review) | 14 repair-review/158 portable/90 workspace checks; full acceptance 35/35 | I1/Q1 |
| R1 fresh package research harness | integrator | 76c109e | Implemented (development-verified) | 45/45 packaged checks on final3 development bundle; final waits for I3 | I3/R2 |
| U1 UX audit/harness | integrator | 76c109e | Verified (audit) | 36 baseline checks/5 findings; post-U2 43 checks/0 findings; `ux-audit.md` | U2 |
| I1 / Gate B | integrator | 76c109e | Verified (synthetic) | full acceptance 35/35; portable relocation 158 checks; moved-root map preview | Q1 independent review |
| U2 research usability slice | integrator | 76c109e | Verified (development) | 44 research-review/60 viewer-selection checks; full acceptance 35/35 | I2 |
| F1 performance harness | integrator | 76c109e | Implemented (measurement Fail; owner-accepted deviation) | Three retained runs exceed unchanged warm-search 500 ms: 539.686, 550.235, 653.72; all other non-profile budgets pass; startup cache stable | Owner accepted; F2 still requires candidate freeze approval |
| Q1 independent safety review | independent session | 76c109e | Verified (technical re-review) | `Q1-rereview.md`, `checkpoint-rereview.md`, `acceptance-rereview.md`; residual low items recorded | I2 |
| I2 / Gate C | integrator | 76c109e | Verified (technical; F1 deviation owner-accepted) | full 35/35, release safety 108, public readiness 17/17; owner accepted warm-search overage | Candidate freeze approval |
| I3 / Gate D | integrator | 76c109e | Blocked | long-operation approval Not granted | explicit approval |
| R2 fresh candidate research | integrator | 76c109e | Blocked | depends on Gate D candidate | I3 |
| Q2 relocation acceptance | independent session | 76c109e | Blocked | Q1/I2 technical evidence returned; no I3 candidate | Approved I3 candidate |
| F2 candidate measurement | integrator | 76c109e | Blocked | No I3 candidate; F1 failure retained as owner-accepted deviation, not a pass | Approved I3 candidate; unchanged F2 budgets |
| I4 human/visual acceptance | integrator | 76c109e | Blocked | no independent human reviewer/DPI facility | Gate F dependency |
| I5 final report | integrator | 76c109e | Blocked (handback written) | `final-report.md`; gates D/E/F and Q2 remain blocked; Q1 technical re-review returned | approval and candidate/human dependencies |

## Stop conditions

- Fresh preparation/clean-room is not run without separately recorded approval.
- No owner settings, devices, mounted volumes, user processes, or original
  project/source directories are changed to make a test possible.
- Missing human/DPI/exFAT facilities are recorded as Blocked or Not tested; they are
  never converted into passes.

## Next available work

The bounded correction order in `correction-handback.md` has been implemented;
re-reviews and final integrated regression returned as recorded at the top of
`correction-progress.md`. Do not restart those completed corrections from the
historical recovery design or older open-findings lists.

1. Preserve final3 development evidence and the owner-accepted F1 deviation, with
   unchanged failed samples and budgets. It is not a technical performance pass.
2. Await separate explicit approval for candidate freeze and long ROM operations;
   no freeze, fresh preparation or clean-room run is currently authorized.
3. Only after approval, identify/freeze the exact candidate and perform I3, then
   R2/Q2/F2 on those bytes. Development results are not candidate certification.
4. Obtain genuine human/DPI acceptance; unavailable exFAT/power-loss facilities
   remain Not tested. Gates D/E/F remain Blocked, not Complete.

Preserve all work and pre-existing `DebugCleanRoom.ps1`; no commit, publication or
release action is authorized by this handback.
