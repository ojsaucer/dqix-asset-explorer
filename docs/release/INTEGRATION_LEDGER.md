# Integration ledger, V1.0

> Historical integration ledger from the 2026-12-12 cycle. Branch heads, artifact sizes and open items below are superseded by the 2026-12-15 audit in `docs/release/STATUS.md`; the 158 MB artifact named here is not the current one-file exe.

Branch: `release/v1.0-integration`.
Base: `d7acc36`, the tip of `csharp-migration` on 2026-12-12.
Role: Agent 1, integration authority.

**Integrated** means the feature compiles, is reachable in the app and passes its tests. A feature that
only compiles is `built`, not `integrated`. A feature that only ran on the owner's ROM is `real-ROM`,
not `integrated`.

## 1. Why this start

`csharp-migration` at `d7acc36` is the start because it is the only branch where all of these are true
at once on 2026-12-12:

- the ROM-free gate ran green: 131 suites, 622 PASS lines, 0 fail, 1 skip report, exit 0;
- the two newest branch merges (`4168048`, `e59261b`) are inside it and the gate was re-run after them;
- the desktop app builds with 0 errors and `-SelfCheck` opens every section;
- the performance probe and its script exist and write eight named numbers.

The newest commit in the repository is not the start: `v1/07-multimedia` (`716938d`) adds no commit
that is not already in this tree, and `v1/01`, `v1/02` and `v1/03` have moved past the tips merged
here. Their new commits are listed below as open integration items, not as the base.

## 2. Branch inventory, 2026-12-12

Counts are `git rev-list --count release/v1.0-integration...<branch>` (behind/ahead).

| Branch | Tip | Behind | Ahead | State | Reason |
|---|---|---:|---:|---|---|
| `master` | `715a28a` | 298 | 0 | superseded | No commit here is missing from the integration tree. Keep as the public base only. |
| `csharp-migration` | `d7acc36` | 0 | 0 | current | The chosen base. Gate green. |
| `dotnet10-compat` | `24484d1` | 291 | 1 | experimental | One commit: the .NET 10 build compiles with WFO1000 suppressed. Not merged: the shipped app builds on .NET 10 here, but the suppression is unreviewed. |
| `gui-consolidation` | `cf1c59d` | 216 | 0 | duplicated | Fully inside the integration tree. |
| `research/unidentified` | `7f0c996` | 220 | 6 | conflicting, partial | Six research commits that decode `.col2` sections and triangles. They conflict in meaning with the census work in `v1/03`; the code in the integration tree wins, and the notes stay as documentation. |
| `v1/01-infrastructure` | `a8eeb82` | 165 | 5 | missing from integration | Bounded cancel of four exports, Apicula wait end, archive dispatch in the shipped PowerShell copy, texture-write containment proof. Moved after the merge of `8312f4d`. |
| `v1/02-catalog` | `e0b97aa` | 173 | 5 | missing from integration | Material clip export, frame-rate correction, decoded-bank cache by name, VIS-04 to VIS-06 handoff. Moved after `4168048`. |
| `v1/03-census` | `b86e698` | 158 | 3 | missing from integration | Collision meshes from the scene script, map extent from `.col2`, mesh-scale shift. Moved after `e59261b`. |
| `v1/04-shell` | `e25d5d5` | 167 | 0 | duplicated | Inside the integration tree. |
| `v1/05-audio-port` | `a832ea0` | 183 | 0 | duplicated | Inside the integration tree. |
| `v1/05-multimedia` | `96d5bb6` | 202 | 0 | duplicated | Inside the integration tree. |
| `v1/06-desktop` | `cee818a` | 201 | 0 | duplicated | Inside the integration tree. |
| `v1/07-multimedia` | `716938d` | 74 | 0 | duplicated | Inside the integration tree. |

No branch was merged without a check of its content. Nothing is marked `integrated` from a branch tip
that is only reachable by name.

## 3. Features

`Tests` names the suite that proves the feature on the tree. `Real-ROM` says whether a run on the
owner's ROM exists for it.

| Feature | Source | Commit | Location | Depends on | State | Conflicting implementation | Resolution | Tests | Real-ROM | Limits |
|---|---|---|---|---|---|---|---|---|---|---|
| Workspace contract and adoption | `csharp-migration` | `a34053d` | `Workspace/WorkspaceContract.cs` | `AtomicFile` | integrated | none | keep | `tests/v1-01/Test-DqixWorkspaceContract.ps1`, 73 checks | read-only on the accepted workspace | Legacy map names only |
| Theme in `workspace.json` | `csharp-migration` | `ec96781` | `WorkspaceContract.cs`, `DqixTextureViewer.cs` | contract | integrated | older `viewer-preferences.json` | workspace file wins; old file read and migrated | contract suite | not run | Viewer write path untested on a real window |
| Preparation pipeline | `master` | `d515f8c` | `Prepare-DqixWorkspace.ps1`, `DqixPreparationStages.ps1` | ROM | integrated | none | keep | Preparation suites, gate | owner's ROM prepared | Cache identity is per stage |
| Catalog build and rows | `csharp-migration` | `8ff19ea` | `StartupService`, `DqixTextureViewer` library | checkpoint | integrated | `v1/02` `e0b97aa` adds bank cache | merged `4168048`; the five newer `v1/02` commits stay open | gate suites | accepted workspace, 9,416 rows | Cold build 6,520 ms measured |
| Model and animation load | `csharp-migration` | `8ff19ea` | `DqixModelResources.cs` | textures | integrated | `research/unidentified` notes | code wins | gate suites, 0 fail | not run | Unmeasured on new ROMs |
| Texture resolution | `csharp-migration` | `d515f8c` | `DqixTextureExport.cs`, `DqixModelResources.cs` | NARC, NSBTX | integrated | none | keep | gate suites | owner's ROM exports | — |
| Audio list and SSEQ walk | `csharp-migration` | `a8e0c8c`, `fbb336d` | `DqixAudioInventory.cs` | SDAT | integrated | — | entry-bounded with followed targets | `Test-DqixAudioBrowser.ps1`, 38 checks; walk proof driver | 1,900 used records, 14,329 notes | Rendered 6,188,127 ms from the audit |
| Movie playback | `v1/05-audio-port` | `a832ea0` | MP4 worker in `DqixTextureViewer.cs` | FFmpeg | built | — | keep | gate suites | not run | Worker cancel timing not re-measured |
| Map geometry and collision | `csharp-migration` | `eb68e2e` | `DqixMapGeometryExport.cs`, `DqixCollision` | `.amdj`, `.col2` | integrated | `v1/03` `b86e698` places collision meshes from the scene script | collision export kept; scene placement open | `Test-DqixAreaScenes.ps1`, 11 checks | C01M14: 9 parts, 1,536 vertices, 512 triangles | Scene placement not integrated |
| Placement dialects in the manifest | `csharp-migration` | `fbb336d` | `DqixAreaModelManifest.cs` | census | integrated | — | both counts, never one | manifest run | C01M14: 27 + 21 = 48 | — |
| Export baskets and guards | `csharp-migration` | `d515f8c` | `DqixTextureExport.cs`, `DqixExportRules` | workspace | integrated | — | keep | gate suites | owner's ROM | — |
| Worker cancellation | `v1/01-infrastructure` | `a8eeb82` | export workers | — | built | — | open: five commits not merged | not proved here | not run | Merge pending |
| GUI navigation and shell | `v1/04-shell` | `e25d5d5` | `Shell/*`, `DqixTextureViewer.cs` | — | integrated | — | keep | gate suites, `-SelfCheck` | `-SelfCheck` all sections | Windowed acceptance is in the owner's batch |
| Splitter guard | `csharp-migration` | `ec96781` | `Shell/DqixThemedSplit.cs` | — | integrated | — | keep | `tests/ui/Test-DqixThemedSplit.ps1`, 13 checks | no window | Real-window run pending |
| Decoders | `csharp-migration` | `3a08bba`, `eb68e2e` | `DqixRefusedFamilies.cs`, readers | census | integrated | `research/unidentified` `.col2` decode | reference kept, reader wins | reader suites | corpus reads | 1,093 distinct families not all wired |
| Performance measurement | `release/v1.0-integration` | this branch | `Program.cs` `-PerformanceProbe`, `Test-DqixPerformance.ps1` | workspace | integrated | `-StartupProbe` (retired) | one measurement path | script run, 8 rows | accepted workspace | 3 rows need a window |
| Dependency packaging | `gui-consolidation` | `cf1c59d` | `Build-DqixRelease.ps1`, `dqix-release-files.json` | — | built | — | open | release suites | not run | Single-file contents not yet audited |

## 4. One implementation per service

| Service | Chosen implementation | Other sources | State |
|---|---|---|---|
| Catalog | `StartupService` + `DqixViewerLibrary` | `v1/02` bank cache (merged part only) | one |
| Preparation | `Prepare-DqixWorkspace.ps1` chain | none | one |
| Model and animation load | `DqixModelResources.cs` | research notes | one |
| Texture resolution | `DqixTextureExport.cs` | none | one |
| Audio | `DqixAudioInventory.cs` | `v1/05-*` branches are inside it | one |
| Movie | MP4 worker in the viewer, FFmpeg external | `v1/05-multimedia` inside | one |
| Export | `DqixExportRules` + family exporters | `-FamilyProbe` uses the same code | one |
| Worker cancellation | existing cancel tokens | `v1/01` newer commits | open |
| GUI navigation | `Shell/*` | `v1/04` inside | one |
| Decoders | census readers | research notes | one |
| Dependency packaging | `Build-DqixRelease.ps1` | none | unproved |

## 5. Retirement

`-StartupProbe` is retired on 2026-12-12. It hung for 400 s with an empty log and no suite used it.
`-PerformanceProbe` is the one measurement path, and it prints the eight agreed numbers.

## 6. Branch rule

| Agent | Scope | Branch |
|---|---|---|
| Agent 1 (integration authority) | integration, release engineering, packaging, CI | `release/v1.0-integration` |
| Agent 2 | decoders, exports, capability matrix | `v1/03-census` |
| Agent 3 | desktop, onboarding, viewers | `v1/04-shell` |
| Agent 4 | independent QA and acceptance | `qa/acceptance` (no code changes) |

No agent pushes to `release/v1.0-integration` except Agent 1. A branch is merged only by Agent 1, only
by its tip commit, and only after the ROM-free gate passes on the merge result.

## 7. Acceptance workspace and refusal split

One workspace serves every agent and the owner; no second preparation is run.
`C:\Users\johnn\Desktop\v1-acceptance\ws-clean`, build `a5bbe96f69256d97/b-251d452f2153`, ROM
`C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`.

Census structure refusals after the LZ10 decode rule and the package probes, from `census.csv`
(**total 661**, down from 1,105):

| Structure detail | Rows |
|---|---:|
| no NARC, GPC1/GPC2 (plain or prefixed) or PAC magic | 347 |
| type byte is not LZ10 | 307 |
| declared decoded size below the payload header | 4 |
| shorter than a GPC header (32 bytes) | 2 |
| no `#def` header | 1 |

The LZ10 rule is now decode, not compare: the stream is unpacked and the result must equal the declared
size. A declared size below the payload is normal slack, and the 444 rows that the length comparison
refused decode to exactly their declared size. Agent 2's case `B01M0600.nsbta` (543 bytes, declares
532, payload 539) reads `wrapped: LZ10 wrapper`, and so does `B01M05.amdj!B01M05N1.nsbta`.

Rows now accepted as PAC named-record chains: **121**. The five named chains are `battleaction.dat`
(53 records), `spell.dat` (14), `spell2.dat` (14), `bg_qm.pac` (3) and `bg_lv5.pac` (3).
Rows accepted as containers with the GPC magic five bytes in: **2** (label `ok (prefixed GPC)`).
The second census run on 2026-12-12 gave the same total, 1,105, with the same six-way split.

## 8. Audio count of record

The SDAT inventory is Agent 2's `Invoke-DqixSdatInventory.ps1`. It owns the published audio numbers, and
this branch builds **no second SDAT reader**:

| File | Sequences or archives | Samples | Streams |
|---|---:|---:|---:|
| `bgm.sdat` | 82 sequences | 723 | 3 |
| `se_btl.sdat` | 936 archives | 835 | — |
| `se_norm.sdat` | 462 archives | 543 | — |
| Total entries | 5,131 | | |

The driver itself is not in this tree yet (it arrives with a later `v1/03-census` tip). Until it is
here, these numbers are quoted as Agent 2's count, not as a measurement of this branch. The existing
sound-effect audit on this branch answers a different question (1,900 used records, 14,329 notes) and
is not a replacement for the inventory.

## 9. Merge journal

| Step | Tip | Result |
|---|---|---|
| v1/02-catalog | `e0b97aa` | merged `9abf011`; one conflict in the texture-bank index comment, resolved to the integration tree's wording plus its counters |
| v1/03-census | `9e8c780` | merged `ccca477`; automatic, no conflict |
| v1/01-infrastructure | `734ff45` | **not merged in this pass.** Nine conflicted files, two of them whole-file rewrites (`DqixAllFilesBrowser.cs` +4,046 lines here against +32 there). Merging it needs a dedicated pass that replays its small cancel patches onto the rewritten files. Listed below. |

## 9. Open integration items

1. Merge `v1/01` (`734ff45`) in its own pass. Its cancel work is small and its file list is large:
   `DqixAllFilesBrowser.cs`, `DqixWork.cs`, `DqixMovieTools.cs`, `DqixAudioInventory.cs`, the two
   `DqixModelResources.cs` copies, `Test-DqixSpritePreview.ps1`, `Test-DqixWorkers.ps1` and the drift
   record. The plan is to replay each small cancel patch onto the rewritten file and keep the
   integration tree's strict tests.
2. Decide the `dotnet10-compat` suppression: keep the .NET 10 build or drop the branch.
3. Audit the single-file artifact for contents, dependencies and notices.
4. Single-file artifact. Approved design, not started:
   - embed `apicula.exe`, `ffmpeg.exe`, `dqix-context-rules.json`, `dqix-language-evidence.json` and
     `dqix-preparation-manifest.json` as `EmbeddedResource`;
   - add one tool cache that extracts to `Runtime\tools\<tool>\<version>\` with a version stamp and its
     SHA-256, writes to a `.part` file, verifies the hash, keeps a good file, deletes a bad one, and
     throws one plain sentence when the workspace cannot be written;
   - point `DqixRuntimeLayout.FindConverter` and the movie tool at that cache before any beside-exe
     path, and stop copying the nine `.cs` helpers into publish;
   - register the new helper in `CompileAll2.ps1`, `dqix-release-files.json`, the startup fingerprint
     and `DqixPreparationStages.ps1`, then prove it by running the exe alone in an empty folder with a
     model export and a movie conversion.
5. `v1/01` replay with the cancel sweep.

## 10. Paired sources: one file, one copy

Six helper files exist twice: at the repository root and under `src/DqixDesktop`.

| File | Root copy | Compiled copy |
|---|---:|---:|
| `DqixTextureViewer.cs` | 5,877 lines | 8,294 lines |
| `DqixModelResources.cs` | 8,921 | 8,920 |
| `DqixResearchStore.cs` | 368 | 369 |
| `DqixTextureCatalog.cs` | 368 | 369 |
| `DqixTextureExport.cs` | 615 | 621 |
| `DqixViewerStartup.cs` | 601 | 602 |

`src/DqixDesktop/DqixDesktop.csproj` excludes the root copies and compiles the `src/DqixDesktop` copies. The
PowerShell application compiles the root copies through `CompileAll2.ps1` and its startup fingerprints.

So an edit to one copy does nothing for the other. The `DqixTextureViewer.cs` "drift" of 2,294 lines in
107 hunks is not unexplained divergence: it is two copies that were edited separately. Agent 3's texture
export fix did nothing until the same change landed in the compiled copy.

Ruling recorded here: `src/DqixDesktop` is the copy the shipped app runs. The root copies serve the
PowerShell host only, and a change must land in both or in neither. The release gate fails on a new pair
with no reason (`Test-DqixReleaseSafety.ps1`).

Who uses which copy, one line per pair:

| File | Assembly and host that uses each |
|---|---|
| `DqixTextureViewer.cs` | `DqixDesktop` assembly (net10.0-windows, WinForms) uses `src\DqixDesktop`; Windows PowerShell 5.1 `Add-Type` host uses the root copy |
| `DqixModelResources.cs` | same split |
| `DqixResearchStore.cs` | same split |
| `DqixTextureCatalog.cs` | same split |
| `DqixTextureExport.cs` | same split |
| `DqixViewerStartup.cs` | same split |

The root (hub) copies are **dev-only**: they exist so the PowerShell host and its suites can compile, and
they must never appear inside a release bundle. If one appears there, the bundle is wrong, not the copy.

The six stay because the binding differs: the root copy takes `PSObject` rows from PowerShell, the
`src\DqixDesktop` copy takes `DqixRow` from the app. Rewriting a binding during stabilization is a design
change. The eventual fix is one source that generates both bindings, never two copies kept in step by
hand. Until then, the guard is the safety net.

## 11. Artifact of record

| Field | Value |
|---|---|
| Path | `src\DqixDesktop\bin\Release\net10.0-windows\win-x64\publish\DQIXAssetExplorer.exe` |
| Size | 158,999,442 bytes |
| SHA-256 | `c733619f3f77a26c43080cfeae3105f684fb9868a6ee36b0108740a1ff3bf42b` |
| Version | pre-release, head `d8624d7`, no tag |
| Owner | confirmed 2026-12-12 |

D-1 is ABSENT on this build. `-SelfCheck` on the prepared workspace `ws-clean` passed the workspace
guard at the normal start path and opened every section, exit 0, with no window.

The same run shows the build is not yet one file: the exe alone in an empty folder stops with
"The application build output is incomplete: the model code identity needs four files."

Paired sources stay as they are, each with a reason, and the release gate now fails on a new pair:
the root copies bind `PSObject` for the PowerShell host, the `src\DqixDesktop` copies bind `DqixRow`
for the app. Deleting either side means changing that binding model, which is a design change, not a
tidy-up.

## 12. Clean preparation run of record

Run 2026-12-12 from the tree, no script run by hand, no stage output edited by hand. Every stage executed
or verified under its own receipt, then the launcher was validated in a fresh process.

| Field | Value |
|---|---|
| Build | `C:\Users\johnn\Desktop\v1-acceptance\ws-prep3\a5bbe96f69256d97\b-1d73e6bb6acf` |
| Result | `Preparation complete: launcher validated textures, fonts and candidate-only symbols generated from this ROM.` exit 0 |
| `TEXTURE_LIBRARY\assets.csv` | 15,961 data rows |
| `TEXTURE_LIBRARY\occurrences.csv` | 20,954 data rows |
| `.nsbmd` occurrence rows | 9,221, from 7,877 distinct source paths |
| Checkpoint | `checkpoint\viewer-checkpoint.json`, SHA-256 `09B2060C7DA7975E5375CE7B8A1DE58343CD3EE3408143F07BB6A3345ABE27FC` |
| Recovery | examined 4,658, recovered 0, 344 review items |

The accepted build `b-251d452f2153` holds 0 `.nsbmd` occurrence rows. This one holds 9,221, so the
model rows now reach the library. The difference is the texture export: `TEXTURE_EXPORT\files.csv`
resolves 8,789 `.nsbmd` rows as `nitro-input` and 4,321 as `compressed-expanded`, so the model textures
are candidates and the library keeps their occurrences.

### What zero recovery means

The recovery stage looks for one narrow kind: an unresolved row whose bytes are a Nitro payload behind
LZ10 or NARC. On this ROM nothing is left in that state, so it examines 4,658 wrappers, recovers 0 and
reviews 344. That is a true result and must never read as "the ROM has no such resources". The stage
writes `resources.csv` (header only), `review.csv` and `summary.json` with the counts, and the log line
names them. It stopped throwing because a broken scan and an honest zero must not look the same. The
library stage still throws when `.nsbmd` rows are 0, so a real gap cannot pass.

### Two defects this run found and fixed

1. The recovery stage compiled `DqixAssetContainers` and `DqixGraphics` in two `Add-Type` calls, and the
   first list left out `DqixGp2Extractor`. A resumed run verifies the earlier stages instead of running
   them, so no other script had compiled the types first, and the stage died at `Preparing: recovery`.
   One call now compiles the seven files the texture export compiles, which defines all three types.
2. `Initialize-DqixViewerStartup.ps1` line 118 held two `HelperHashes.Add` statements merged into one
   malformed line (`$hashes['a.cs','b.cs']`). The launcher could not parse the file, so the build failed
   its last check. It is now two calls. All 333 root `*.ps1` files parse.

### Single-file identity and embedded tools

Item 4 of §9 is partly done. The model code identity was bound to four files beside the exe, which a
single file cannot have. It now binds four parts: the exe hash, `Modules[0].ModuleVersionId`, the assembly
version and `Environment.Version` (`DqixModelOptions.CompiledIdentity`, filled by
`StartupService.BindCompiledIdentity`). The count is four bound parts, not four files; a directory build
still hashes its files as before.

`apicula.exe` and `ffmpeg.exe` are `EmbeddedResource` in `DqixDesktop.csproj` and
`DqixRuntimeLayout.EnsureBundledTools` writes them on first use into `<workspace>\Runtime\tools`
(`apicula-latest-windows\apicula.exe`, `ffmpeg.exe`) through a `.part` file, hash check, and delete of a
bad file. A workspace that cannot be written gets one sentence naming the folder.

Measured on the published single file, 298,275,670 bytes, SHA-256 `e8a5326c…0cea17`:

- alone in an empty folder, `-Workspace ws-prep3 -SelfCheck` → `SELF-CHECK: all sections opened`, exit 0;
- both tools written into the build's `Runtime\tools` with the recorded hashes;
- `-Gltf …T00GDS01.nsbmd -Out …` → 1 mesh, 1 skin, 1 material, 1 image, 1 of 1 mesh textured, exit 0.

Not done: a movie conversion through the embedded decoder, and the publish folder still carries the three
JSON files and the nine `.cs` copies. The exe does not read them; removing them is the remaining tidy-up.

### Defect that outranks the embedding

Notes 55 and 56 describe a release defect in the preparation identity: a build can carry a stage folder
with no receipt, and a reused stage is accepted without proof that the current code would write the same
output. The acceptance build `b-251d452f2153` is exactly that shape: `preparation-identity.json` names a
`textures` key, three receipts say `Mode: reused` from `b-8cfaa7e078e8`, and `TEXTURE_EXPORT` holds
12,893 `files.csv` rows, which the note records as 1,009 short of what the current code writes. The fix, endorsed for this pass:
before any consumer reads a build, assert for every stage folder that exists that (1) a receipt exists,
(2) its `StageKey` equals the identity's key, and (3) `StageReceipt.Verify` names no problem; refuse the
build and name the unaccounted folder otherwise. Decide whether `INCOMPLETE.txt` blocks a consumer or
only warns, and make every viewer say which one it is.

### Merge candidates named, not merged

A3's export work is the candidate for the merge: `v1/04-shell` `265d8ac` (`-ExportAll`, refuse protected
folders, ask before writing into a folder that holds files, dated subfolder, counts read from disk, stop
on Cancel), plus `00af047` and `61239b6`. The movie pacing pair `555cbae` and `89037d2` is also a
candidate. Rules to keep with them: an unused music list entry is skipped and counted, never a refusal
(note 52, `265d8ac`); a single file write is never cut in half, and Cancel must be pressable at any time
and stop before the next item (note 59). None of this is merged here, and no gate has run on it.
