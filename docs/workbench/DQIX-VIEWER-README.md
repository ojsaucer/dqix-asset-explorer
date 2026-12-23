# Private DQIX texture viewer

> **Current public setup:** see [README.md](README.md). This document preserves
> historical private validation/research notes; old checkpoint, timing, release,
> and availability statements below are not the public first-run contract.
> Public bundles never include the private font/symbol packages discussed here.
> Map-area paragraphs were updated 2026-12-15 for automatic `AREA_MODEL_MANIFEST`
> and the F20 bank alias; the rest keeps its dated records.

Double-click **Open-DqixTextureViewer.cmd** (or **Open-DqixTextureViewer.vbs**) to open
the Windows desktop app. The launcher starts the viewer without leaving a console
window open; the brief loading window appears while the catalog is verified, and a
startup failure is reported in a dialog plus a diagnostic under
`VIEWER_USER_DATA\startup-cache`. It uses Windows PowerShell and Windows Forms already
available on this machine. No new SDK, web server, internet connection, or upload is
required.

## Owner-approved navigation redesign

The owner explicitly approved the four-section activation on 2026-10-13 at 16:34 after reviewing
the documented trade-offs. The active release is the sealed **attempt-v2
candidate-final** snapshot with **734 functional assertions**. It is not the
later cancellation-fixed review variant. The dedicated Fonts addition described below
is a subsequent authorized change with fresh receipts; the historical verification report
has not been rewritten.

- **Textures - original images:** browse and select original PNGs.
- **Sprites - assembled sprites:** inspect supported assembled sprites and use
  **Select images used by this sprite** to add their admitted original images.
- **Maps - game maps:** inspect derived maps; **Show original tile** returns to
  Textures without clearing its search, the map state, or selected images.
- **Models:** the index, conversion and software rasterizer remain lazy.
  Select an original file to start its model preview automatically. Models with
  same-container NSBCA clips can play them (smooth by default); model previews are never picks.
- **Fonts - inspection masks:** loaded only on first visit, separate from the
  canonical texture library, original-image basket and saved texture groups.
- **Symbols - palette contexts:** lazy source/index-based inspection with separate
  picks and exact-byte PNG plus metadata export. A missing package reports
  **Symbols unavailable** without preventing use of the other sections.

### Symbols package/evidence contract (prepared integration)

The Symbols implementation has synthetic schema/guard coverage and a separately
approved **real main-context vocation palette** package: 13 vocation groups
rendered from the original RGB555 bank and independently checked across all
3,328 RGBA pixels. Its full inventory remains 53 source identities, not 53
unique images. In the current default package all 40 English battle cells remain
palette-unresolved, as do the 13 separate sub-engine vocation contexts. A separate
non-activated additive candidate is described below. The verified main context is specifically
the main engine after the English topmenu resources load, using cursor cell42
and bank7; it does not certify other screens, runtime changes, fades or blend
effects. Unresolved sources retain explicit blockers and no substitute image.
Do not turn manifest flags or diagnostic images into palette proof.

`Build-DqixSymbolLibrary.ps1` takes explicit `-Workspace`,
`-SourceEvidenceManifestRelative`, `-SourceEvidenceManifestSHA256` and
`-PackageRelative`. It consumes independent PNGs and source/evidence receipts,
never infers a palette and never writes a ROM. It creates a fresh persistent
workspace-local package, verifies it in a staging sibling, then renames it into
place; failed staging output retains `INCOMPLETE.txt`. Do not overwrite packages.
No game payloads, owner ROM paths or session-state defaults are embedded in code.

Schema v1 (`DqixSymbols.cs`) uses `Kind: source-bound-symbol-inspection`,
`Producer`, `Coverage`, `SyntheticFixture`, source/evidence `Id/Path/SHA256`
records, and entries `Id/Family/Index/Width/Height/LayoutFingerprint/SourceIds`,
`UnresolvedReason` and explicit `Contexts`. Every context binds `Id/Status`,
exact PNG `Png/SHA256`, row-major R,G,B,A `RgbaSHA256`, palette source IDs,
`PaletteSourceId/PaletteOffset/PaletteLength/PaletteEncoding/PaletteFingerprint`,
`Bank/IndexZero/AlphaRule/ConsumerProof`, evidence IDs and
`ProofPath/ProofSHA256`. Palette fingerprints are checked against actual source
byte slices, not copied flags. Independent receipts use
`Kind: independent-symbol-pixel-proof`, `SchemaVersion: 1`, `EntryId`,
`ContextId`, `SyntheticFixture` and `BindingSHA256`, computed with
`DqixSymbolLibrary.ComputeBinding(manifest, entry, context)`. That binding
includes all exact referenced source/evidence hashes, layout, palette range/bank,
color/alpha semantics, consumer proof and PNG/RGBA hashes. Receipts must come
from the approved independent source adapter; this generic builder is not such
an adapter and is not a palette-resolution claim.

The launcher accepts `-SymbolPackageRelative` (default `SYMBOL_LIBRARY`) and
`-SymbolManifestSHA256`, which is required for real proven-game-color contexts
and must identify an explicitly approved independent native evidence package.
Checksum/ComputeBinding correspondence alone is not independent native proof.
The private `Open-DqixTextureViewer.cmd` and `Open-DqixTextureViewer.vbs` launchers
explicitly select the prepared
`SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J` package and pin its approved
manifest SHA256 `66FB16A8C417E37A8F87673DB8F139B29906C7F4D10BC17D0DD26502F56AF96A`.
It carries over the 21 proven game-colour contexts and the eight diagnostic
previews of `SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H` byte-identically and adds 58
candidate palette-bank contexts for the 24 previously preview-less identities and
their adjacent cells.
This affects newly opened viewers only, not existing windows or
the texture checkpoint. Direct script invocation without Symbols options still
looks for `SYMBOL_LIBRARY`; pass the package and hash explicitly when using it.
No checkpoint activation or owner-window restart is performed by these scripts.
Selecting a source automatically loads its context when only one is available, including
the first result after filtering. When several contexts exist none is chosen for
you: the pane lists every context with its evidence class, and previewing never
adds export picks. There is no implicit choice
between variants, candidate banks or a guessed grayscale fallback. Candidate and
general diagnostic contexts are always listed and previewable by default, but each
keeps its own status (**candidate-palette-unverified** or
**palette-unverified**) and is never a game-colour claim; a candidate or diagnostic
is never auto-selected over a proven context. Synthetic fixture packages are
prominently marked. Color
proof does not establish native replacement readiness. Backgrounds and 1/2/4/8x
zoom are display-only; exports retain exact PNG bytes and alpha.
For an unresolved source, **Pick unresolved metadata only** is a separate
explicit action: its export record includes the exact blocker and no PNG or
selected palette context. This permits preserving all 53 identities in one
export containing 13 verified-color PNGs and 40 explicitly unresolved
metadata-only records; it does not resolve any of those 40 palettes. These
13/40 counts describe the earlier main-only package; the default launcher now
selects the 21-proven/8-diagnostic/58-candidate package described below.

#### User-authorized grayscale/tint package

`SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H` is a fresh additive candidate, pinned to
`1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573`.
Parent verification is complete; this package was the launcher default before
`SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J` superseded it, and its contexts are
carried into the successor byte-identically. The package retains all **53 canonical identities,
21 proven contexts and their exact PNG/proof bytes**. Only English battle
cells **32..39** gain automatically viewable grayscale index diagnostics.
The other **24 palette-unresolved identities** still have no guessed preview in
this package; the successor package adds candidate previews for them below.
Cell31's user review as stun is semantic confidence, not palette proof. Cells
23/28/29 and 32..39 are shown as **UNCATEGORIZED**; no debug-tile or other new
semantic certification is made.

Selecting any designated cell immediately composes its original 4bpp NCGR
indices using original NCER mapping2, selector byte scale128, native16x16
OAM geometry and zero-index transparency. No checkbox is needed for
these eight specifically authorized cells. **Diagnostic tint...** opens one
WinForms `ColorDialog` (not a 16-color palette editor); **Reset grayscale**
restores the grayscale ramp. The prominent label is **USER DIAGNOSTIC COLORS —
NOT GAME PALETTE PROOF**. Selection/filter/context reselection defaults to
grayscale. Proven contexts cannot be tinted.

The transformation is explicit: index0 produces RGBA(0,0,0,0); indices1..15
are opaque with each sRGB channel equal to integer
`(index * chosenTintChannel + 7) / 15`. Grayscale uses tint(255,255,255), giving
index*17. This is a user diagnostic visualization, never an inferred game
palette, fade state or replacement-ready asset.

**Export current PNG...** recomposes the exact current diagnostic tint at native
size; **Pick selected context** captures the current tint at pick time for
later **Export selected PNGs + metadata**. Changing/resetting the preview or
selecting another cell does not recolor an existing pick. Re-pick explicitly
to update it. Neither operation modifies package PNGs. Both export routes
record selected `grayscale` or `#RRGGBB` sRGB tint, diagnostic status,
transformation, original source/index recipe, original bounds/OAM placement,
source/evidence fingerprints, and separate output PNG/RGBA hashes.
`Entry.Contexts[].SHA256/RgbaSHA256` remain the immutable packaged grayscale
reference; `OutputSHA256/OutputRgbaSHA256` identify the actual exported tint.
Zoom/background remain preview-only.

`Build-DqixSymbolDiagnostics.ps1` refuses existing destinations and verifies the
old package and frozen proofs before/after creating a new package. Runtime
preview/export independently re-extract original GPC/PAC leaves, verify NCGR/
NCER hashes and exact OAM selectors/bounds, and compare the stored grayscale
raster against the original index composition. Native index byte verification
does **not** certify diagnostic colors. Protected receipts use
`DqixProtectedInputs.ps1`: workspace paths are relative only after canonical
containment; external canonical inputs retain their complete absolute paths.
Mutable root feature code is separately fingerprinted, not mistaken for
immutable native proof inputs.

Run `Test-DqixSymbolDiagnostics.ps1 -ManifestSHA256 <candidate-pin>` in fresh
Windows PowerShell `-STA` for all53 navigation, all21 unchanged native RGBA
contexts, all8 grayscale/nontrivial-tint pixel/alpha comparisons, native bounds,
both export routes, captured picks, filtering and corrupt-source/wrong-context
rejection. This is private diagnostic verification, not new palette admission.

#### Candidate palette-bank package (current default)

`SYMBOL_LIBRARY_CANDIDATE_BANKS_20261016_J` is the current launcher default,
pinned to
`66FB16A8C417E37A8F87673DB8F139B29906C7F4D10BC17D0DD26502F56AF96A`.
It carries the 21 proven and eight diagnostic contexts over byte-identically and
adds 58 candidate contexts: one encoded NCER attr2 bank for cells
0..6,17..20,25,30,31; four HP-cascade banks (0,4,5,6) for cells 7..16, where which
bank appears depends on the unit's HP ratio and so none of the four is chosen for
you; and one bank-invariant composition for cells 36..39 that is byte-identical
under every bank their consumer can reach. Candidates are source-bound and
pixel-proved exactly like any other context, but they are not admitted game
palettes and not native consumer bindings.

There is no opt-in switch: the Symbols pane lists every proven, candidate and
diagnostic context by default and each row and tile states its class. A cell with
several candidates is never auto-resolved, so no bank is silently preferred;
choosing a context is display-only until you explicitly pick it. Every candidate
preview and export keeps `candidate-palette-unverified` and the **CANDIDATE — NOT
AN ADMITTED GAME PALETTE AND NOT A NATIVE CONSUMER BINDING** label. The library
still withholds a candidate from any caller that does not ask for one, so the
provenance gate is unchanged. `Test-DqixSymbolCandidateBanks.ps1` verifies the
carry-over, the per-cell candidate shape and rasters, the browser's default
listing and tile priority, and the single default launcher pin; nothing there
admits a palette or activates a package.

#### Additive battle candidate (private, review before activation)

`Merge-DqixSymbolBattleSubset.ps1` accepts explicit workspace-relative baseline,
battle adapter and proof-directory inputs, independently reviewed manifest,
consumer-proof and native-instruction pins, and a **fresh** `-PackageRelative`.
It joins only original English cells 21,22,23,24,26,27,28,29 in their bounded
`sub-battle-status-cellNNN-original-bank-loaded` contexts, with banks
11,13,11,13,15,12,12,13. Cell25/bank14 remains blocked; cell29 retains source/index
naming, not certified death semantics. No all-state fade, later override or
sub-vocation palette claim is made.

The result preserves all 53 canonical source identities and their layout
fingerprints: 13 immutable main vocation PNG/proofs plus eight battle PNGs,
32 explicitly unresolved battle identities and 13 separate pending sub-vocation
contexts. CSV-string and typed-numeric OAM layouts are compared field-by-field
against original NCER geometry; they are not blindly substituted. Source/evidence
IDs are collision-free. Only the eight changed schema-correspondence receipts
are rebuilt through the actual `DqixSymbolLibrary.ComputeBinding`, after original
source extraction, external-pin `DqixPaletteContexts.Resolve` and independent
`BattleSubsetPixels` verification. This is not a repeated native trace or a new
native consumer proof.

`SymbolBattleSubsetValidation.ps1` contains reusable validation functions.
The helper initializer and generic builder accept optional
`-AdditionalHelperPaths` to compile existing independent proof helpers in the
same .NET Framework assembly; ordinary callers retain their previous behavior.
Proof helpers contain no embedded game payload. Root merge/test scripts have
no embedded owner ROM paths, native bytes or automatic approval pins.

Use `Test-DqixMergedSymbolEvidence.ps1` with the same independently approved
inputs, candidate pin and pinned merge receipt. It checks all 21 actual native
contexts against every raw-source RGBA pixel, reuses both independently approved
resolvers, exercises actual hidden ListBox/filter auto-preview, and exports all
53 explicit picks: **21 byte-exact PNGs and 32 metadata-only records**. Run
`Test-DqixMergedSymbolNavigation.ps1` separately in a fresh Windows PowerShell
`-STA` process with explicit candidate package/hash and `-CheckpointPath` for
actual hidden startup and all six sections. Generated caches/selections remain
inside the test run. The old evidence-integration test deliberately remains
bounded to its 13-main/40-unresolved proof.

Neither merge nor tests change `Open-DqixTextureViewer.cmd`,
`Open-DqixTextureViewer.vbs`, launcher defaults,
checkpoint/package pins, existing owner windows or owner selections. Parent
review and any normal-launch switch are a **separate activation step**. The owner
has preapproved verified additive unique assets for activation without another
confirmation; source/pixel/export validation is still required, and this does not
authorize removal, replacement or restarting existing viewer windows. Candidate
assets, native-derived leaves, private receipts, original inputs and proofs are
never public-release content; only our own reusable code may be released.

Exports use a fresh child directory and `INCOMPLETE.txt` until PNG/source/proof
verification and metadata finish. Sources, packages, owner selections, library
inputs, helper destinations, path traversal, UNC paths and reparse points are
guarded. Every preview re-resolves the explicit context and re-checks the exact
packaged PNG bytes, geometry, RGBA pixel proof and palette/proof binding without
re-hashing the large original sources; picks and exports additionally recheck the
manifest and all palette-context sources/evidence. No stale image cache bypasses
these checks. Separate picks, search, details and context survive section
navigation without touching Fonts'
immutable manifest or saved texture groups.

Run `powershell.exe -NoProfile -STA -File .\scripts\Test-DqixSymbols.ps1
-HiddenNavigation` for actual helper compilation/startup, all six hidden
sections, synthetic 53-identity exports, variant pixels, diagnostic/unresolved
states and failure guards. Synthetic receipts under `TEST_SYMBOLS` are fixtures,
not real-game completion evidence.

`Test-DqixSymbolEvidenceIntegration.ps1` additionally takes explicit `-Workspace`,
`-ApprovedPackageRelative`, `-ApprovedManifestSHA256`, `-PreparedPackageRelative`
and `-CheckpointPath`, plus `-ResolverBindingRelative`,
`-ApprovedResolverBindingSHA256`, `-ResolverInputsRelative` and
`-ResolverInputsSHA256`. It preserves the approved adapter, builds a fresh private
package outside the proof tree, checks all 13 actual PNGs against original source
index/RGB555/alpha bytes, exports their exact PNG bytes and exercises all six
sections through actual hidden startup. Native `Layout`, `PendingContexts` and
`SourceBoundReceipts` metadata are preserved in the built package, Details and
export `SourceManifest`, rather than discarded by the generic typed view.
The independently executed native-consumer proof is supplied by the approved
adapter; this integration harness neither guesses consumers nor claims
ComputeBinding supplies that proof. Current actual receipts are private files
under `TEST_SYMBOLS\actual-*`; no owner restart, visible UI, checkpoint activation
or ROM write is performed.

Before production/preview/export, that producer invokes the reusable
`DqixPaletteContexts.Resolve(contextId, bindings, externallyApprovedBindingSHA256,
resources)` and checks all 13 returned native images against the independently
approved PNG RGBA, then binds the validation receipt and resolver helper
fingerprint into the fresh package metadata and completion. The external pin
comes from the parent-reviewed native-context proof: neither a freshly computed
candidate binding hash nor a manifest flag is treated as approval. The resolver
uses existing Graphics/NCLR/RGB555 readers and verifies named/indexed containers,
PCMP/logical/hardware bank, consumer, engine, alpha and explicit patch contracts.
The actual main context is the only real consumer certified here; a second
bank-table/patch mechanism has synthetic tests only. The resolver does not
discover arbitrary native consumers or certify other runtime appearances.
No original approved adapter/PNG/native receipt is regenerated just to invoke
this reusable API.

### 3D rendering and texture sampling

The model preview is drawn by an embedded software rasterizer
(`DqixModelRaster.cs`), replacing WPF 3D on the Models tab. It point-samples the
same verified native-addressing atlas PNGs the loader already publishes. The DS
3D hardware has no texture filter (`TEXIMAGE_PARAM` has no filtering bit), so it
point-samples; the default `Nearest` mode reproduces that instead of the WPF
sampler's forced bilinear filtering. A `Bilinear` mode exists only to compare
display output and is not a claim about hardware behaviour. The rasterizer adds
per-pixel depth, two-sided flat lighting matching the retained
`AmbientLight(150,150,150)` + `DirectionalLight(-1,-2,-3)` scene, colour-key
discard and alpha blending. It is a display-only derivative: native PNG pixels,
exports and picks are unchanged, and nothing is upscaled or resampled to build it.
The preview renders at the DS's native 3D resolution, 256x192, and is upscaled only
for display with nearest-neighbour integer scaling (letterboxed so pixels stay
square); the preview screen is the DS screen, not a higher-resolution re-render.
The **DS screen (256x192)** checkbox in the Tools row turns this off so the model
renders at the full surface resolution for a bigger, easier view; starting with it
off is `DQIX_MODEL_DS_SCREEN=0`.

The retained WPF 3D path (`Viewport3D` + `ImageBrush` with
`BitmapScalingMode.NearestNeighbor`) is kept behind a debug flag for one release;
set `DQIX_MODEL_LEGACY_WPF=1` before launching to select it. It still does not
guarantee unfiltered 3D textures, which is why the software path is now the
default. The retained pose captures position, UV, triangle-order and missing-UV
guards, not the pixel-exact output of either renderer.

Texture UVs are always perspective-correct; the renderer never uses affine
(screen-linear) interpolation, so strongly depth-sloped polygons do not warp.
Texture sampling and edge anti-aliasing are explicit and opt-in, so captures stay
deterministic by default (nearest sampling, no anti-aliasing):

- `DQIX_MODEL_SAMPLING=bilinear` selects the display-comparison sampler
  (default `nearest`).
- `DQIX_MODEL_SSAA=2`..`4` supersamples polygon edges and box-downsamples them.
  The DS anti-aliases opaque polygon edges only (never texture interiors), so this
  is a display refinement, not texture filtering; `1` (off) is the default.

Both controls are exposed on the preview object (`Sampling`, `Supersample`, and
`DsScreen`) and re-render the current frame in place when changed. They only affect
display; no native pixels are resampled.

For reference, the real DS 3D engine texture-maps affinely, so an affine mode
would be closer to hardware; this preview deliberately keeps perspective-correct
UVs because the hardware-accurate warp is a defect, not a feature, to reproduce.

Models without texture coordinates remain explicitly untextured; no coordinates
are invented and no texture is bound to those surfaces. The sampling evidence
does not certify every indexed model as rendered or visually faithful. A screen
capture attempt was blocked by display DPI, so hardware/display equivalence is
not claimed. Fresh evidence is under
`TEXTURE_LIBRARY_V2.work\completion-pass-20261013\model-sampling`.

### Same-container skeletal clips

A model whose source container also holds NSBCA animation members can play those
clips in the preview. Attachment is **same-container evidence only**: the model and
its clips must come from the same NARC container, the container must hold exactly one
admitted BMD0 model, and the animation members are re-hashed against the pinned index
before every conversion. A container that holds more than one model is never guessed
at; those clips are withheld and reported. This is not a claim about which clip the
game plays, when, or whether a given character uses it; that assignment is decoded
evidence, not inference, and is not performed here.

Clips are sampled at the converter's measured source rate (60 Hz for the sampled
models). **Smooth motion** is the default: each joint's local matrix is resolved into
translation, per-axis scale and a rotation quaternion, and rotation is slerped between
adjacent keys, which is what the DS hardware does with NSBCA SRT keys. Authored keys
are used verbatim, so keyframes are exact; between keys the rebuilt rotation is
exactly orthogonal, so it differs from the stored frame by the source's own fixed-point
quantisation (measured at most about 0.007 screen pixels on the reference model).
A per-joint fallback steps any frame whose
matrix cannot be decomposed as a reflection-free SRT (for example a mirrored or
degenerate transform) instead of emitting a fitted result. The **Smooth motion**
checkbox in the Advanced animation tools switches to raw stepped sampling for
comparison. Timing is approximate and is not a certified reproduction of game-time
playback. Multi-model scenes keep their clips but are shown at rest. The rest pose
remains the default and is byte-identical to the pre-animation static render.

### Enemy battle animations

Monster previews automatically discover animations inside the corresponding
`enemy.gp2 > <monster>.mon` package. These commonly split the model and idle
clips into a compressed `.cchr` NARC and battle motions into a sibling compressed
`.cmot` NARC. Previously the flat native inventory did not expose these nested
clips, leaving most recovered monsters without animation attachments.

Both archives are now verified as exact members of the same `.mon`, and the
selected native model must be the package's only BMD0 model. The **Animation**
menu includes the clips actually present, retaining their internal names such
as `stand`, `attack1a`, `damage`, `death`, and `skill1`. No cross-container opt-in
is needed for this verified same-package path. Rest pose remains the default.

Original packages are not rewritten; staged animation files live only in derived
preview caches. Each load, including a cache hit, replays the recorded NARC/LZ10 steps and verifies the
package and decoded clip hashes. Details records the source chain. This change
attaches skeletal clips; action-specific material/colour/pattern assignments
remain withheld rather than applying every battle action's material tracks at once.
Ambiguous multi-model packages are withheld explicitly rather than paired by
filename or joint count. Package membership does not certify the game's battle
action table, looping rules, or timing; BCFG/BACT interpretation is not added here.

Run `Test-DqixMonsterBattleAnimations.ps1` for synthetic extraction, source-proof,
tampering and cancellation checks; add `-NativeSmoke` for index coverage and real
monster battle-pose/render/cache checks. An optional `-CheckpointPath` selects a
different validated private checkpoint. Reports go to fresh directories under
`TEXTURE_LIBRARY_V2.work\monster-battle-animations`.

The current checkpoint indexes **4,156 skeletal clips across all 595 recovered
monster contexts** (1–15 clips per context). This is attachment coverage, not a
claim that every clip has been visually validated.

Validation passed 113 monster-animation checks: all 41 clips across `b003a`,
`z000a`, `z077a`, and `z053c` sampled successfully, with visible attack renders
and deterministic cache-hit poses. Existing geometry (471), automatic preview
loading (44), and thumbnail (96) checks also passed. This is loader/rasterizer
evidence, not certification of battle-action timing or hardware fidelity.

### Bounded monster animation sweep

`Invoke-DqixMonsterAnimationSweep.ps1` audits all recovered monster contexts in
the selected checkpoint without opening or controlling the owner's viewer.
It loads each model through the production source-bound pipeline, checks poses
at 0%, 25%, 50%, 75%, and 100% of every parsed clip, and saves a 256×192 rest
image plus a midpoint image for each clip. Still clips can repeat sample times.
Finite-coordinate checks, motion measurements and unusually large bounds are
recorded separately from fixed-camera visibility and texture coverage.

Defaults are 595 models, 30 minutes total, 60 seconds per model and 1,536 MB per
worker, with fresh workers after 100 models. The parent watchdog stops only its
own test worker/converter processes. The converter's existing 20-second and
output-size limits remain in force. Original archives, native assets, picks and
owner preferences are not written. Only test reports and derived caches change.

Example (Windows PowerShell):

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Invoke-DqixMonsterAnimationSweep.ps1
```

The printed output directory contains:

- `model-results.csv`, `clip-results.csv`, `failures.csv`, and `review.csv`;
- `completion.json` with actual completed/remaining coverage;
- hash-bound per-model receipts under `items`, frame evidence under `frames`,
  and isolated worker logs under `logs`.

Resume with `-OutputDirectory <that same directory>`. Valid completed results
are reused only when code/profile, source/texture dependencies and saved frame
hashes still match. `-RetryFailures` retries each previous failure once per new
invocation. `-StartupCacheDirectory` can reuse a test startup cache; its normal
input verification still runs. Create `cancel.request` in the output directory
to stop at a preserved boundary. Changed code/profile requires a new output
directory rather than overwriting older evidence.

Low foreground or movement/extent above eight times the rest extent produces a
**review flag**, not an automatic claim of a broken animation: disappearance or
off-camera movement can be legitimate. Source/parse/pose/render errors and time
or memory bounds remain distinct. Clips blocked by a model-load failure are
explicitly untested. This is sampled automated coverage, not exhaustive
keyframe inspection or certification of game-time behaviour.

`Test-DqixMonsterAnimationSweep.ps1` checks the numerical metrics, cancellation,
path guards, and resume invalidation for edited sources, frames and receipts.

The first broad run, `run_3554312797ab45f9bd324896330282a3`, stopped on a
startup-script profile change after 102 monsters / 654 clips / 3,270 pose
evaluations: no hard failures, 98 passing models and four review models. Its six
review clips are `attack0a`/`sake` on `z000a`, `z000a_f`, `z000b`, and `z000b_f`:
the saved fixed-camera midpoint is blank despite finite, moderately displaced
poses. These remain camera/visibility review items, not proven animation defects.
The remaining 493 models were not tested by that run. A fresh-profile full run
is stored separately in `run_20261018_fresh_595`; do not merge the two profiles
or call the earlier run complete. That second run also stopped on a code-change
guard, this time `DqixModelRaster.cs`: 111 models / 721 clips / 3,605 pose
evaluations completed, with 103 passing models and eight review models (13
fixed-camera visibility flags). Its 112th item is classified `profile-changed`,
not an animation defect; 484 models therefore remain unvalidated in that run.
No clip sampling failures were observed. Further full runs require stable
startup/model/rendering sources or a separately prepared immutable validation
snapshot; repeatedly restarting against concurrent edits does not complete
coverage.

### Expanded static geometry layouts

The static geometry parser accepts validated shared vertex COLOR and NORMAL
streams in addition to POSITION and TEXCOORD. Across the 648 contexts previously
rejected at that layout check, 541 now pass geometry parsing: 539 retain UVs and
two are explicitly untextured. Another 107 encounter later unsupported or invalid
data checks. These are context counts, not unique newly rendered models.

Source colors and normals are retained as metadata; this change does not certify
vertex-color or native-lighting fidelity. Position, UV and material-index checks
use hash-bound converted data, not independent native-command equivalence.
Derived model caches include the new geometry parser version automatically.
Validation receipts are under
`TEXTURE_LIBRARY_V2.work\completion-pass-20261013\model-compatibility`.

### Model preview fixes (2026-10-18)

- Joint parent transforms are read directly from the scene hierarchy instead of
  recovering them by matrix inversion. Neutral-bind validation remains required;
  genuinely singular/non-neutral skins are not silently replaced with identity.
- Warped concave quads now use the same source-order fan as other nonplanar
  quads. This is a labelled **preview approximation**, not DS rasterization
  equivalence. Planar concave quads retain their interior-diagonal checks.
- Empty converter exports now report **Empty geometry** and explain that there
  is no standalone surface. They are distinct from multiple geometries in one
  DAE file; those layouts remain unsupported. No placeholder mesh is invented.

`Test-DqixModelGeometryPreview.ps1` covers these paths, rendering, cancellation
and invalid-data guards. Its optional `-RetainedQueue` accepts a retained geometry
queue CSV for read-only regression checks. Optional `-CheckpointPath` also loads
and renders two previously blocked real sources through the production loader,
using the current source index rather than historical context IDs.
In the retained 555-context queue,
all 55 formerly blocked nonplanar-concave contexts now parse; all 152 empty
exports remain explicitly unavailable. These are parser counts, not proof of
texture completeness or game-accurate rendering. Parser versioning automatically
isolates the new derived caches; original assets are unchanged.

Shared search and applicable category/subcategory/source filters affect only the
active section. Each section keeps its own query, filters, position, page and
inspection state during the session. The original-image basket and saved groups
stay global. **Export selected PNGs...** exports only selected original PNGs with
all aliases and verification, never an assembled sprite, map or model image.
The separate **Export current PNG...** action on Symbols and supported SPR
assembled previews does not use or modify that original-image basket.

Use **Details** for technical hashes, offsets and full bindings. Original names
are retained; friendly asset names are not guessed. Ready, Loading, Preview only,
Some textures unavailable and Preview unavailable distinguish actual availability;
policy exclusions are not presented as unsupported formats. Ctrl+1 through Ctrl+6
switch sections; Ctrl+F focuses search. Approximate sprite playback controls and
loaded model camera state are retained.

## Dedicated Fonts

`FONT_MASK_LIBRARY` is a persistent sealed derived package: **539 identities,
537 native PNG masks, 127 proportional spacing records** across `s7`, `me` and
`f8`. Bank/index/raw-key identities retain duplicates. Both zero-width entries
are explicitly metadata-only with no fake PNG; the blank 8×8 entry is retained.
Native geometry is width×12 or 8×8. Display zoom is nearest-neighbor only.

These are **white / transparent occupancy inspection masks, NOT game colors**.
Palette and display-transparency investigation is deferred. Coverage is complete
only for these enumerated banks, not all game fonts or observed runtime usage.
Verified ASCII **input** labels do not certify displayed glyph Unicode. Visual
descriptions and context-dependent input roles remain distinct from unresolved
meanings; no special-key Unicode mapping is invented. **Details** retains raw
records, keys, indices, metrics, confidence and lookup/duplicate information.

Search, bank filter, current entry, zoom, Details and font picks survive section
roundtrips. Check font rows to pick them (separate from the texture basket), then
**Export selected masks + metadata**. Exports copy exact sealed native PNG bytes,
include selected-entry metadata/source seals and all spacing records for selected
proportional banks; metadata-only exports contain no PNG. Outputs are new unique
directories. Source/package/canonical/helper-input ancestry and reparse-point
destinations are rejected; changed hashes produce explicit errors. Failed exports
retain an `INCOMPLETE.txt` marker. Font picks are session-local, not saved texture
groups. There is no runtime dependency on historical session folders.

Fresh Fonts fingerprints, tests and validation receipts:
`TEXTURE_LIBRARY_V2.work\fonts-activation-20261013`. Historical 734-assertion
receipts and the documented model-cancel/reselect workaround remain unchanged.

## Preview background

Use **2D background (preview only)** above the inspector to choose **White**
(255,255,255), **Black** (0,0,0), **Gray** (128,128,128), or **Checkerboard**.
Checkerboard is the existing default. It also restores the original thumbnail
cell background; the three solid choices apply behind transparent thumbnail
pixels as well as the larger previews.

This is one global, **in-session display preference** for the Textures native
inspector, assembled Sprites, Maps and Fonts, plus texture/sprite result
thumbnails. It repaints immediately and survives section switches without
changing zoom, picks, image pixels/alpha, native PNGs, thumbnail/cache files or
exports. It is not saved for the next launch. Models retain their separate,
unchanged dark WPF background; this option is for 2D inspection only. Font mask
white pixels can disappear against White: choose Black or Gray to inspect them.

Fresh background implementation/test/fingerprint receipts:
`TEXTURE_LIBRARY_V2.work\preview-background-20261013`. Historical Fonts and
734-release receipts are not rewritten. As with any source change, the existing
startup helper fingerprint detects this update; visual asset/cache identities
are not changed or regenerated.

## Dark mode

Tick **Dark theme** in the **View** menu (the check mark shows the current state;
there is no toggle on the page) to recolor the whole viewer
window for easier viewing: the form, section navigation, filter and action bars,
buttons, search and details fields, drop-downs, result lists/grids, and the Maps,
Models, Fonts and Symbols section controls. It is a **display-only** look plus a
**remembered preference**: the next launch restores it.

The choice is stored as a small `viewer-preferences.json` in a dedicated
`preferences` directory beside the saved-selection store (default
`VIEWER_USER_DATA\preferences`, so it remains separate from native assets,
manifests and saved groups and is git-ignored). Only a dedicated local,
current-user, non-reparse directory that is not inside a protected
source/library/manifest tree is used; loading and saving are best-effort, so an
unavailable or unsafe store never blocks the viewer and simply does not persist.
The loading window shown before the main window is not themed, and no new
launcher switch is required.

Dark mode never changes native PNG bytes, pixels/alpha, thumbnail/cache files,
picks, saved groups, manifests or exports, and it survives section switches. The
2D preview canvases, the tile gallery and the Model viewport keep their own
inspection backgrounds, so checkerboard transparency, font mask white pixels and
model pixels stay easy to judge; only the surrounding chrome changes. Owner-drawn
list rows derive their readable text colors from the active background, so Maps,
Fonts and Symbols rows remain legible in either mode. As with any source change,
the existing startup helper fingerprint detects this update; visual asset/cache
identities are not changed or regenerated.

Run `powershell.exe -NoProfile -STA -File .\scripts\Test-DqixDarkMode.ps1`: 17 assertions
cover the preference store (fresh default, round-trip, fail-closed malformed or
unsupported schema, protected-tree rejection) and the live toggle (dark chrome,
untouched preview canvas and grid thumbnail column, exact light restore,
persistence, survival of section switches and unchanged native PNG bytes). Only a
tiny immutable fixture is written under a fresh `TEST_DARK_MODE` run.

### Accepted measurements and remaining limits

The unchanged full-readiness observer measured three fresh sequential warm runs
of **39.1197 / 40.7058 / 41.1674 seconds**, median **40.7058 seconds** versus the
fresh original **35.3834 seconds**: **+5.3224 seconds / +15.04%**. The owner accepted
this documented startup regression; the old exact threshold is not claimed met.
Peak memory was **807,305,216 bytes** versus **968,912,896 bytes**. Book
search/inspection was **338.533 ms** versus **637.088 ms**; sprite-switch median
**95.264 ms** versus **216.193 ms**; native-switch median **89.925 ms** versus
**344.470 ms**; map navigation/search **193.151 ms** versus **230.129 ms**.
These are measured local comparisons, not noise-free or universal speed promises.
The separate cold rebuild was **79.033 seconds**. Maximum measured loading
heartbeat gap was **1,286.655 ms**; startup is not claimed stall-free.

The 734 assertions cover navigation38, desktop/maps79, models301, native exports143,
saved selections115 and cache/parser58. The fifteen prepared usability scenarios
are not claimed newly executed: 52 existing evidence references were revalidated.
Owner usability feedback, manual accessibility/screen-reader checks, physical
per-monitor DPI and remaining scenario automation are still pending.

Historical limitation of this explicitly selected snapshot: after cancelling a model
conversion, **Show model** can remain disabled. Reselect a model source to restore
the action. Cancellation and stale-result rejection still work. The later recovery
fix was verified separately but is **not included** in this approved snapshot.
The later automatic-preview update restores retry availability after Cancel;
the limitation above describes the original snapshot, not the current source.
No equipped-player assembly, cross-container or inferred animation assignment, new
native admission, ROM write-back or general model-format support is added.

Fresh activation evidence, prior-source/docs/status backups and runtime seals:
`TEXTURE_LIBRARY_V2.work\viewer-redesign-20261013\release-activation-20261013-owner1634`.
The bounded activation probe uses actual default `-ValidateOnly` without creating
a viewer window or saved-selection store. Existing owner windows are not restarted.
The startup/model measurements below are historical receipts, not current-release
benchmarks; their artifacts remain unchanged.

## Result thumbnails, grid layout and keyboard paging

Every section now shows a **display-only thumbnail** beside its rows or tiles.
Textures and Sprites reuse the existing result thumbnails; Maps, Fonts and Symbols
use owner-drawn rows with a 44×44 preview, the entry label and a secondary
geometry/context line. These preview surfaces follow the same **2D background**
display preference described above.

**Grid layout** (the **View** menu item; its check mark shows the current state and
there is no toggle on the page) applies to every
thumbnail section except Models. Textures and Sprites keep their 100-item paging and
show the same page as thumbnail tiles with the same export pick boxes as the list.
Maps, Fonts and Symbols switch their entire filtered entry list to an unpaged tile
gallery that reuses the same picks and search; Fonts and Symbols reuse their row
thumbnails, while Maps tiles are rendered from the native map at the tile's own size,
so a map that already fits its tile is shown 1:1 instead of stretching the 44×44 row
thumbnail. The choice is one **in-session** display preference (not saved for the
next launch) shared across those sections; it has no effect on Models, which keeps
its own model preview.

While the active results list or grid has focus, **Left** and **Right** page the
Textures/Sprites results, exactly like the Previous/Next buttons. They do nothing
while a text box is being edited, so typing, search and filters are unaffected.
Up/Down move within any tile grid and Space toggles the focused tile's export pick
(where a pick box applies).

Thumbnails are derivatives only: nothing is exported from them and no native PNG
bytes, pixels/alpha, picks, zoom or cache files change. A thumbnail that already fits
its box is copied 1:1; one that must shrink is reduced with a premultiplied area
average, so the whole image is represented instead of dropping most of its pixels.
Maps decode OBG previews in
bounded background work; Symbols resolve only a sole proven context or an authorized
grayscale diagnostic, and unresolved identities show "no preview" rather than a
guessed palette. Fonts and Symbols read each visible mask/preview through a
display-only path (the sealed package was already hash-verified at load), so
browsing does not re-hash original sources; their exports still re-verify exact
mask/PNG bytes through the native read. Thumbnail work is queued and processed one
item at a time, and failed keys are remembered and never retried. Font rows keep
their separate, session-local pick
boxes (drawn on the owner-drawn list) and are toggled by clicking the box or
pressing Space.

## Verified, responsive startup

The launch message and a loading window appear **before viewer helper compilation
and catalog verification**. Verification, strict CSV/cache loading, search indexing
and saved-selection identity checks run off the STA UI thread. Cancel or close the
loading window to stop safely; an error is displayed explicitly, never replaced
by an empty or supposedly successful viewer. Native page thumbnails also load
in bounded background work, with stale-page and disposal guards.

The rebuildable cache lives in `VIEWER_USER_DATA\startup-cache`, **not** in saved
selections or native assets. Its private current-user directory rejects reparse
points and protected source/manifest/export locations. Every launch hashes actual
checkpoint, manifest, helper, policy and approval bytes before and after loading;
timestamps never authorize reuse. The versioned cache has bounded record lengths,
a full checksum, cancellable exclusive builder coordination and atomic publication.
Stale/corrupt caches are reported and rebuilt only from verified inputs. Missing or
changed authoritative inputs fail. `startup-<process-id>.json` diagnostics record
catalog state or failure; they do not certify a rendered usable page.

The default startup retains compact identity/search/path records. Complete original
columns, JSON, whitespace/newlines and row order remain available on demand for
inspection and selected exports. Before the first native page, only the **268 map
source rows** are materialized as full PSObjects, not the 252,510 asset/occurrence
rows. Export still validates the complete catalog identity and protection scope
while resolving only the selected full metadata. Do not substitute projected
records for full provenance.

**Measured on the identical expanded cohort:** the pre-optimization three-run
median usable native page was **110.275 seconds**. Verified warm-cache runs were
**31.516 / 30.999 / 30.544 seconds**, median **30.999 seconds** (about **71.9% less
time**). Median peak process working set fell from **3,682.24 MiB** to
**902.44 MiB**. A separate actual cold cache rebuild reached a usable page in
**74.960 seconds**, peak **1,128.77 MiB**. These are local measurements, not universal
latency promises or filesystem-cold claims.

The unchanged readiness observer requires the real first 100 native thumbnails,
painted verified first-asset inspection and provenance, unchanged filters/features,
and an acknowledged owned-textbox input event. Loading-window visibility is **not**
the performance endpoint. The observed loading window appeared around 2.25–3.00
seconds from process creation including benchmark setup, with hundreds of UI
heartbeats during work. The final control/map handoff caused a measured maximum
heartbeat gap of about 0.54–0.72 seconds; it is not a zero-stall claim.

Evidence is in `TEXTURE_LIBRARY_V2.work\startup-20261013\completion`.
It includes 79 actual expanded desktop assertions (maps, native exports and real
owned folder picker), 143 export regressions, 115 saved-selection/protection
assertions, 42 cache/parser regressions and exact comparison of **9,156,060 full
CSV cells** plus **6,319,450 compact values**. Three successful baseline exits
are available from original runs 2/3 and an additional unchanged pre-edit run;
the earlier run-1 exit-code metadata gap and excluded hidden-window timeout remain
disclosed in the historical evidence.

`-ValidateOnly` remains window-free. `-CacheDirectory` may select another permitted
private local cache directory. The cache is disposable, not an authoritative
replacement library. Do not remove it while a viewer is using it. Historical map
completion/checkpoint/manifests and owner selections are unchanged.

For embedded 3D inspection, consume the existing catalog/library after
validated handoff; reuse `DqixViewerAsset` identity fields and `FindOccurrences`
for bounded lookup. `Row`/`Occurrences` return complete metadata on demand, and
`library.Export` retains selected-only export plus complete source protection.
The legacy library-wide `Assets`/`Occurrences` properties intentionally materialize
all rows if explicitly requested—do not use them in a startup or model-index loop.
Keep model preview work bounded/cancellable and separate from native admissions,
and re-run the same usable-page gate after adding any startup work.

## Embedded static 3D inspection

Open **Models**. The model browser and source index are created
on demand, not during native first-page startup. The section browses the broader
source index; **Show related models** from Textures applies the current image's
context. Selecting a source starts its preview automatically, including the first
selected row after indexing or filtering. A new selection cancels the previous
request; stale results cannot replace the selected model. Loading remains
asynchronous and may take time. **Cancel** stops the attempt without automatically
retrying; **Retry model** tries the selected source again. Leaving Models cancels
pending work; returning retries an interrupted selection. Rotate by dragging or using
the rotate button; use zoom, Fit and Reset to adjust the camera.
**Details** identifies native source/member
hashes, admitted texture bindings, native sampling flags and rendering limitations.

The index contains **4,480 source contexts**, not 4,480 certified renderable models.
Each requested model is checked separately. Verified examples include NPC
`np028a`, complete enemy `z001a`, object `kanoke` and wolf `s108`: four embedded
renders totaling 1,047 vertices and 595 triangles, with six textured materials.
Materials use exact source-specific texture/palette identities and native
repeat/mirror/clamp parameters, not filename similarity or dictionary order.

The rebuildable derived cache is separate from native textures and saved selections.
For bounded development verification, `Invoke-DqixModelValidation.ps1` accepts
an explicit checkpoint, a CSV of exact `ContextId` values, and a private output
directory. Run it in a fresh Windows PowerShell STA process. It uses separate
startup/model caches, never opens a visible viewer, and saves actual 640x480
offscreen renderer frames with source/helper-bound receipts. A scene must contain the
expected triangles and more than 100 foreground pixels below the text overlay
to count as rendered. This does not certify hardware display or native DS fidelity.
Use `MaxItems`, `MaxMinutes`, and `MaxWorkingSetMB` to bound a chunk; rerun the
same command to resume matching completed items. `bounded-incomplete` is not a
completed validation. A `cancel.request` file in the output directory stops work.
Unverified geometry and explicit load/render failures are recorded separately
from fully textured, partially textured, and untextured rendered results.

`Test-DqixModelSourceRelationships.ps1` verifies rejected alias contexts against
their original NARC containers without changing historical manifests. An exact
unique member match proves the relationship; duplicate or absent payloads do not.
These proof reports, frames and caches are private game-derived local outputs,
not files to include in a public release. Any public release contains only our
own generated code; users generate their assets from their own ROMs.
Source, converter, helper and admitted PNG identities are checked before cache reuse.
Cancel stops pending work; changing source discards stale results. Missing or
unproven material bindings are visibly labeled untextured, not guessed. Unsupported
or empty geometry is explicitly unavailable, including `b022a_c`. Nonunit skin
weights (e.g. `z000a`) are now normalized per vertex instead of rejected, so
those models load with their authored influence weights scaled to sum to one.

These remain **display approximations**: the default is a bind-neutral rest pose with
geometric normals, two-sided diffuse display and explicit triangulation of nonplanar
quads. Models with same-container NSBCA members can additionally play those clips,
sampled at source rate with smooth SRT interpolation (stepped optional). They do not
reproduce DS hardware lighting, alpha, culling, quantization or game-time animation
assignment exactly, and there is no equipped-player assembly. Derived model renders
never become native picks, replacement PNGs or exported assets; native PNG export is
unchanged.

Combined verification passed **349 model assertions**, 79 desktop/map assertions,
143 export assertions and 115 saved-selection/protection assertions. The model count
is current and includes same-container clip playback (301 before it); the other suites
predate that change and do not exercise the model animation panel. Four actual
embedded renders and byte-exact exports of six native assets with eleven occurrences
were checked. The older isolated map harness still has a teardown/reporting failure;
it is not counted as passing. The current full 268-map desktop regression passes.

With 3D helpers integrated, three fresh warm-cache launches reached the same usable
native-page endpoint in **37.867 / 36.469 / 36.687 seconds**, median **36.687 seconds**.
This is slower than the startup-only 30.999-second median, but still about **66.7%
faster** than the 110.275-second original baseline, with no peak-memory regression.
A separate derived-cache rebuild took **93.646 seconds**. The maximum measured
loading heartbeat gap was about **0.80 seconds**; loading is not claimed stall-free.
Model indexing/conversion is not included in native-page readiness and begins only
when requested. The Textures **Hide images used by 3D models** option derives its
own bounded admitted-source scan on first use; it never builds the full model
index. Evidence is in
`TEXTURE_LIBRARY_V2.work\static-model-20261013\completion`.

## Inspecting images

- Search source names, original IDs, texture names, or source contexts.
- Filter by category, subcategory, or exact source. Shared images retain their
  different source roles rather than receiving a forced single category.
- Tick **Hide images used by sprites** to exclude every original image that an
  assembled sprite contributes from the Textures list. It is available only on
  the original-images tab and is a browsing filter only: picks, saved groups,
  exports and manifests are unchanged, and **Select all matches** honors it.
- Tick **Hide images used by 3D models** to exclude every original image that an
  admitted source-bound 3D model uses. It uses the same admitted source identity
  the Models section indexes and shares the same original-images-tab scope and
  browsing-only guarantees as the sprite option. The set is derived on first use
  from the admitted occurrence rows, never during startup, and is then remembered
  for the rest of the session.
- The contextual original-image preview shows the original at 1:1. Optional integer display zoom
  does not resize, rewrite, or upscale the PNG.
- The **Assembled 2D preview** tab assembles supported SPR parts using their source
  coordinates, palette, and draw order. Choose a source occurrence when a native
  texture belongs to multiple sprites, then step through the source frames.
- Source part-to-canonical-image mappings appear under **Advanced**. Previews are
  viewing derivatives, not replacement textures or additional library assets.
- **Details** preserves the complete occurrence mappings.

## Browsing whole sprites

Choose **Sprites** in the section navigation to browse source sprites instead
of individual native texture parts. Each row represents one exact source/hash
group, with an assembled first-frame thumbnail and the count of available native
textures. Selecting a row opens its assembled preview. Search, filters and paging
work in both modes; native texture browsing remains the default.

Click **Select images used by this sprite** to add every admitted native texture contributing
to that source across all mapped frames. Existing picks are retained and shared
textures are selected only once. **Select all matches** in sprite mode selects
the union of native textures for every matching source, including other pages.
If some source parts are not mapped to admitted textures, the app explains the
limitation rather than generating replacements or guessing missing parts.

**Export current PNG...** exports the currently inspected assembled SPR frame
without first selecting any parts. It composes the signed native pieces in their
original draw order using the source-embedded RGB555 palette and transparency,
at the current frame's original header width/height. It is not a tile sheet,
screenshot, zoomed image or background composite. There is no extra trimming:
origin (0,0), native frame bounds and all signed piece positions are recorded in
`assembled-export.json`; clipping matches the existing static renderer. The larger
stable display canvas is excluded. Native source/palette hashes and exported PNG/
RGBA verification accompany the PNG in a fresh guarded export folder.

This uses the already admitted **original-source-embedded SPR palette for static
inspection**, not a new runtime-effective palette proof or diagnostic palette
substitution. The UI and metadata retain that limitation. Runtime anchoring,
transforms, fades, animation/GIF/sheets and replacement readiness are not claimed.
Missing, corrupt, mismatched or stale sources/previews cannot export a fallback.
The existing **Export selected PNGs...** batch still copies original native part
PNGs only; custom picks, automatic source/model previews and other sections remain
independent.

In **Symbols**, **Export current PNG...** copies a proven source-bound assembled
context PNG byte-for-byte, with the existing palette/proof verification and export
guards. It needs no pick and leaves custom batch picks unchanged. A sole proven
context still auto-loads; unresolved or ambiguous contexts cannot export a PNG.
Diagnostics and candidates are never silently selected as game colors: they are
listed alongside the proven contexts and require an explicit context selection.
The eight user-authorized
grayscale cells described above automatically preview as diagnostics and export
the exact selected grayscale/tint, retaining `diagnostic-palette-unverified` and
**NOT GAME PALETTE PROOF** in UI and metadata. Composition metadata retains native raster bounds and the
original NCER crop origin (for example -8,0), rather than resetting source placement.
Display background and zoom never enter either export.

Focused hidden validation: `Test-DqixCurrentAssembledPng.ps1` takes explicit
`-Workspace`, `-SymbolPackageRelative`, `-SymbolManifestSHA256` and `-CheckpointPath`.
It exercises the actual current-export button handlers for all 21 approved
Symbols contexts and representative original SPR frames, checking native RGBA/
alpha, dimensions, placement metadata and stale/corrupt/wrong-source guards.
Generated PNGs/receipts are private; public releases remain our own code only.

## 3D area / scene inspection

### Declared area-model associations

The **Maps** tab now offers **Open matching 3D area** after verifying a location
OBG. `minimap.gp2 > C01M0001.obg`, for example, opens C01 on the Stornway town-map
route. On click, the original OBG, selected area's manifest slice and original
area archives are re-hashed before opening the scene browser. The Maps selection
and original-image picks stay untouched. The usual link uses an exact
six-character zone key and its BMBL `...00` group; the alternate
`D01M0101_MG` image and F38's extra-zero group have separately pinned source
hashes. This is structural resource evidence, **not** a location-name proof or a
model association based on similar filenames.

All **244 location-map OBGs** in the verified 268-source Maps index now have a
destination: **240 single supported scene links**, **two explicit choices**, and
**two evidence-only blocked scenes**. O00's world map lets you choose O00a/O00b:
their original `O00.ambl` BMBL names both variants, and both 3D scenes load. The
shared S07 group likewise requires a choice between S07 and S07M07; neither is
silently preferred. D17M04 and F21 declare texture banks not stored under
those names in their AMBL archives. Their button reads **View area evidence (3D
blocked)** rather than claiming a working preview. F20 is supported: its BMBL
declares `F020M00T1` and its AMBL stores `F20M00T1.nsbtx`; the unique leading-zero
alias is recorded in the manifest (`StoredName`, `Aliased: true`), and the loader
uses the same unique alias. Zero or multiple matches stay blocked; no other bank
alias is guessed.
The other **24 OBGs** are UI graphics, including bars, markers, backgrounds,
setup screens and texture strips—not standalone location maps. A completed,
current `AREA_MODEL_MANIFEST` is required. Run
`Test-DqixMapAreaNavigation.ps1` in a fresh Windows PowerShell `-STA` process:
its `map-area-coverage.json` records every indexed source, status, target and
blocker. The C01 town-map label is for orientation, not an independently proven
in-game location-name table.

In the separate **Areas / scenes** window, click **Model associations** to open
a read-only inspector. It lists the selected map's BMBL-matched BMDJ `0x6c`
declarations, their stored `.nsbmd` members, collision/package kinds, companions,
placement keys, source hashes and every map-file occurrence of the same decoded
model hash. Stored-but-undeclared models appear as **unattached**; missing members,
unavailable bank selections and blocked areas remain explicit. Names and prefixes
are never used to infer an association. Four `.amdj` variants (O00a/b and
O01a/b) have no same-stem `.ambl`, but their shared O00/O01 AMBL BMBL groups
name each variant exactly; the manifest and loader use those original shared
archives rather than treating the variants as unattached or inventing a bank.

The inspector consumes a completed `AREA_MODEL_MANIFEST` in the workspace.
Preparation and startup build it automatically in C#
(`DqixAreaModelManifestBuilder.Ensure`, merged at `bd7d3d8`) at
`<workspace>\AREA_MODEL_MANIFEST`, with `dqix-area-model-manifest.json`, its
summary, a source stamp and hash-receipted `areas/<area>.json` slices. A matching
manifest is reused only after the source stamp and slice receipts verify; a
changed source or older/incomplete output is rebuilt, and the previous output is
kept until the replacement completes. `DQIX_AREA_MODEL_MANIFEST` can point to a
separate output directory **before launching** the viewer; otherwise it uses the
workspace's `AREA_MODEL_MANIFEST`. `Get-DqixAreaModelManifest.ps1` remains an
optional manual generator that calls the same C# analyzer and writes the same
hash-receipted slices. The inspector re-hashes the selected original AMBL/AMDJ
and its slice before showing records; missing, changed, incomplete or older
manifests show an explicit error. Reopen the inspector after changing the output.
Generating or inspecting associations does not modify original archives, native
texture picks, model caches or exports.
The only loader change is selecting an original shared AMBL when its BMBL names
the requested O00/O01 variant, plus the unique leading-zero bank alias recorded
in the manifest. The verified pilots are F02, S03 and B01M05;
`Test-DqixAreaModelManifest.ps1` also checks shared O00/O01, C04M10/B06M03 and F20.
Other cross-archive texture-bank resolution remains a research question, not an
automatic fallback. The full survey at `bd7d3d8` has 669 areas, 661 supported
and 8 blocked; see
[docs/workbench/area-model-manifest-2026-12-15.md](../../workbench/area-model-manifest-2026-12-15.md).

In **Models**, choose **Areas / scenes...**, select an area resource code (for
example `F02`, `S03`, or `B01M05`), then **Load area**. Restart an already-running
viewer after updating its helpers. Areas are discovered directly from the original
`UNPACKED/data/data/map` AMBL/AMDJ archives, independently of texture admission.

- Drag to orbit, wheel to zoom, or use **Fit**. Scenes render at 256×192 with
  native repeat/mirror/clamp addressing, including large repeated terrain UVs.
- **Time state 0–3** selects script visibility states; these are deliberately not
  assigned guessed morning/day/night labels.
- **Play patterns** and **Source frame** evaluate native NSBTP texture **and
  palette** keys. Inspection frames/s is adjustable and is not certified game
  timing. Each pattern loops independently for inspection.
- **Details** records original archive hashes, member indices/ranges, stored and
  decoded hashes, and every detected omission. Original assets and replacement
  picks are untouched; scene derivatives are removed when the window closes.

This first scene milestone supports script-selected groups, named resources,
translation/scale hierarchy, shared texture banks, and pattern playback.
Skeletal/NSBMA/NSBTA/BCFG animation, event state, nonzero placement rotations,
generated grotto assembly, and exact DS lighting/alpha are **not yet evaluated**.
Unsupported resources are reported rather than guessed. F02 currently omits
`F02M0300` because its converter output contains nonfinite numeric data; the
remaining scene still loads. Scene previews are not native replacement/export
assets. See `DQIX-SCENE-AREA-RESEARCH.md` for source references and remaining work.

Validation: `powershell -NoProfile -STA -ExecutionPolicy Bypass -File
.\scripts\Test-DqixAreaScenes.ps1` checks real pilot scenes, source keys, shared textures,
visibility, rendering, cancellation, UI disposal, and unchanged archive hashes.

## OBG map inspection

The viewer supports the **Maps** section when its
validated checkpoint includes `obg-sources.csv`. The current default checkpoint
selects the map cohort.

The map cohort checkpoint at
`TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json`
has passed artifact validation with **113,340 canonical PNGs / 139,170 source
occurrences**, preserving all 24,800 baseline images and 42,261 baseline
occurrences. Complete OBG accounting verifies 96,909 admitted native targets
and 1,021 withheld targets, with no unexplained targets or assembled previews
admitted as native assets. Of the admitted targets, 214 alias baseline images;
the other 96,695 deduplicate to 88,540 new canonical images. The independent
coverage audit has zero global input errors and verifies all 6,167 supplied
recoveries. The expanded desktop test passes 79 assertions, including map
inspection, Japanese-source exclusion and byte-exact native tile export; launcher
validation also passes. The native-target census matches all 139,170 occurrences,
with no parsing, byte, name-identity or ancestor-identity errors.
The reviewed policy and checkpoint are activated for the next launcher run;
an already open owner viewer is never restarted.

- Search and choose an original map resource name. Maps are decoded on demand
  from hash-verified source bytes, using the embedded palette and native layout.
- Inspect the complete source layout at native resolution, without game scrolling,
  cropping, script overlays, player positioning or animation.
- Select a native tile index to see its exact pixel offset, shared palette
  location, source hash and admission status in **Details**. **Show original tile**
  opens its unchanged 8x8 PNG in Textures, preserving section state and picks.
- Assembled maps cannot be picked or exported as replacement textures. Native
  picks and export continue to use admitted PNGs and their complete occurrences.
- Explicitly excluded sources remain labeled inspection-only. Decoding a file
  does not override language or replacement policy.

The verified `minimap.gp2` corpus has 268 OBG resources and 97,930 indexed native
tiles, including regional/world/town/dungeon maps and some UI resources. These
are source/target counts, not counts of unique regional maps or deduplicated PNGs.
Full-context review identified five Japanese-text resources to withhold from
English/Neutral admission: `name0`, `pd_ab_kari`, `pd_ab_main01`, `pd_ab_title`,
and `T99MAP01`. Existing treasure-map graphics from `minimapt.gp2` are separate.

The collector's explicit `-ObgOnly` mode generates native 8x8 candidates and
separate inspection previews. It requires the source hashes in the coverage
ledger; unknown inputs, unsupported color modes and invalid tile references
are not decoded speculatively. Native tiles, source palette words and layout
metadata remain distinct; an assembled preview does not imply ROM write-back.

## Named saved selections

Enter a name beside **Saved selection**, then click **Save selection** to preserve the
current native texture IDs. Choose that name and click **Load selection** to restore it.
Loading replaces current picks; if nonempty picks differ, a confirmation defaults
to **No**. Overwriting an existing name also requires confirmation. Names are
case-sensitive. Clearing current picks does not delete saved groups.

Groups persist across viewer restarts in `VIEWER_USER_DATA\selections`, separately
from native assets and manifests. They record exact IDs, pixel hashes and dimensions.
Malformed or stale groups fail explicitly without changing current picks. The
launcher accepts `-SavedSelectionDirectory` for a different permitted state folder.
Approved overwrites retain a backup of the previous group.

## Sequence inspection

Named clips and their next-record/frame links are parsed from the original SPR.
Playback begins paused. Choose an **Animation** and click **Play**; click **Pause**
to stop. **Slower**, **Faster**, and **Normal** adjust the visual preview speed.
No timing checkbox or clock configuration is required. Where possible, the viewer
initially selects a clip with changing frames; still poses are explicitly labeled.

**Advanced** reveals individual source-frame stepping, the numeric preview update
rate, part mappings, and technical limitations. These controls are hidden by default.

The viewer follows source links and thresholds at an approximate visual rate.
Normal uses 30 preview updates/second; it is not a certified game clock.
Exact game timing/transforms research is deferred at the owner's request until
stronger decomp evidence is available. The current approximate preview is retained.
It does not reproduce runtime camera,
rotation, scaling, anchoring, or gameplay-controlled lifetime. The fixed preview
canvas uses an upper-left inspection origin, not a claimed game-space origin.
Invalid sequences remain unavailable; their static source frames can still be
inspected. This is not content-aware animation or image generation.

Animated 3D characters/monsters, equipped-player assembly, generic tile-sheet
composition, NCER/NANR, and `.lia` layouts are outside this pass. Unsupported assets still have native PNG
inspection and export where they exist in the validated library.

## One-click folder export

1. Check the native images you want. Selection survives paging and filter changes.
   **Select all matches** selects the full filtered result, not just the page.
2. Click **Export selected PNGs...** and choose a parent folder.
3. The app creates a fresh export folder containing:
   - One byte-identical PNG per selected canonical image.
   - `assets.csv` / `assets.json` and `occurrences.csv` / `occurrences.json`.
   - Hash/dimension/copy verification and an export completion report.

The export contains all occurrences of each selected image, including distinct
source roles. This does not authorize replacing every alias in the game.
Source/archive binaries are not copied. Native and canonical output paths in
the export manifests resolve to the exported PNGs; original source identities and
workspace-relative replacement metadata remain preserved.

Export never overwrites an existing result or writes into protected source/library
trees. Cancellation and errors leave explicitly incomplete reports; only a fully
verified result is reported as completed. This original-image batch excludes
assembled previews; use their separate **Export current PNG...** action above.
Export checks protected paths and asset/occurrence identities across the complete
library, but materializes full metadata only for selected images and their aliases.

## Inputs and limitations

The default input is the fresh validated checkpoint at
`TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json`.
It contains **113,340 canonical PNGs / 139,170 source occurrences**. The map pass
preserves all 24,800 baseline PNGs and 42,261 occurrences, adding 88,540 canonical
native tiles and 96,909 occurrences. Startup is still the existing synchronous
loader; responsive loading and startup optimization are the next implementation
phase. A blank startup period does not mean that this expanded cohort is unusable.

The previous binding-review pass added 39 unchanged native PNGs and 72 occurrences: 68 reviewed language candidates
and four exact static-material-bound PAC texture targets. The 68 candidates add
36 canonical images; the four PAC targets add three, because two parts are exact
duplicates. Twenty-three development-copy occurrences are explicitly marked
aliases of existing runtime images, not new development-only assets.

All 96 Unknown candidates were visually reviewed at native resolution. Sixty-eight
were admitted under exact-source/hash English or Neutral evidence; 28 remain
withheld for ambiguous/mixed text or unproven bindings. The 84 explicitly
non-English candidates remain excluded. The static binding pilot preserves all
16 raw name bytes and uses common material indices; it never assigns palettes by
display names, dictionary order or co-residence. One already represented pilot
target was deliberately not duplicated.

The four PAC targets were collection omissions, not failures of the previous
palette resolver: both resolvers produce the same pixels when given these exact
leaves. Of 235 pilot targets audited, 231 remain unproven; external model contexts
and runtime-selected palettes were not guessed. `-StaticMaterialBindingsOnly`
is an explicit bounded collector mode, not a change to default decoding or a
claim that raw-name inspection alone authorizes image admission.

The owner-reviewed book and earlier numeral/pictorial admissions remain included.
Original libraries, the earlier 24,753-image checkpoint and the previous
24,761-image cohort remain unchanged. Reopening the launcher loads the new cohort;
an already open viewer is not restarted and its current picks are not discarded.

The current cohort is artifact-validated and its source coverage audit has been
rerun at `TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\coverage-audit\summary.json`.
It accounts for 108,555 source identities and independently verifies all 6,167
recovered resources, with no global input errors, missing source dispositions
or recovery verification failures. This is accounting coverage, **not** proof that
every texture or usage has been exported.

The original input checkpoint and earlier audits remain unchanged. A fresh,
hash-bound validation/census companion is at
`TEXTURE_LIBRARY_V2.work\provenance-binding-evidence-20261012\completion.json`.
It separates inferred aliases from existing unknown byte identities and groups
filename/parent-format hints without claiming they are verified formats.
No formerly recognized opaque containers remain unverified in this audit.
Unknown payload formats, unreferenced container bytes and incomplete usages still
prevent full-game completeness. No inferred alias projections remain. One ambiguous
SPR-like/LZ10 review display reference remains unverified; wrapper bytes are not
assigned to that unproven leaf. This is not a fully replacement-ready pack.
The original 60 unresolved/shared-category cases remain honestly labeled. Three
new PAC images have no certified game-role classification, bringing the current
Unclassified total to 63; visual neutrality does not prove an object identity.

The fresh raw-inclusive target inventory is at
`TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\gap-inventory\summary.json`:
143,476 known native targets (including the 97,930 OBG tiles), all 139,170
occurrences matched, no inspection/identity errors, and 2,747 targets still
needing palette/layout evidence. The 1,133 candidate-only targets (including
the 1,021 withheld OBG tiles) and 426 policy-review targets are not automatic
missing-image claims.
Unknown byte hashes are separate and are not a count of unknown formats.

Final integration/runtime evidence is at
`TEXTURE_LIBRARY_V2.work\binding-review-completion-20261013\completion.json`.
It records full native-image validation, 1,271,070 preserved candidate-field
checks, all 6,167 recovery proofs, 65 real desktop assertions, a byte-exact export
of 67 selected images with 117 source occurrences, and 32,288 unchanged baseline files.

### Independent archive verification

The new read-only `DqixGpcVerifier.cs` independently checks GPC2 metadata and
member payloads, and packed GP1 decoding to GPC1. It supports the proprietary
raw, LZ, four/eight-bit Huffman and RLE prefixes, verifies filename CRC32 values
and CP932 byte round trips, and retains original table indexes and byte ranges.
All 1,673 previously opaque containers passed the bounded reader, exposing
53,643 member entries including archive aliases. This does not add PNGs or
authorize recompression/archive replacement.

Unused GPC2 payload gaps remain explicit usage blockers, not presumed padding
or nongraphics. Invalid/unsupported containers also remain blocked. The audit
imports this reader directly; it does not accept old exporter statuses as proof.
Pinned local decomp evidence is recorded under
`TEXTURE_LIBRARY_V2.work\gpc-verification-evidence-20261012`.

Alternate PAC inventory spellings (`archive.pac::member`) are joined to
independently enumerated member identities only after the exact parent, unique
member name and actual SHA256 match. Original source spellings remain in the
ledger's source/alias fields and keep their stable keys. Duplicate names or
conflicting bytes cannot authorize a join; archive aliases never inherit picks,
occurrences or usage completeness. All ten formerly inferred PAC cases are now
independently bound, with 2,006 redundant spelling nodes joined.

### Hierarchical source references

A catalog `SourcePath` can legitimately locate a containing archive instead of
the decoded leaf resource. The coverage audit accepts that association only when
the referenced file hash (and declared hash, when present) matches and every
ancestor-to-leaf step is independently indexed. It records both hashes, exact
member steps and ranges in the separate `ProvenanceBindings` column; it never
assigns container bytes or paths to the leaf.

In Symbols, `Sources[].Path` is workspace-relative to the actual hashed
container/native input or explicitly generated diagnostic ramp; it is not an
implicit decoded-leaf file path. `SourceManifest.Entries[].Layout` retains
native object geometry and leaf fingerprints. Diagnostic `ConsumerProof`
(also exported as `NativeIndexContext`) names the exact GPC English PAC member,
NCGR/NCER leaves and hashes, cell, mapping and selector scale. It means an index
recipe, **not** a native palette-consumer proof. `PaletteSourceId` for these
contexts identifies only the generated diagnostic sRGB ramp, not game NCLR
bytes. Proven-context fields keep their existing game-palette meanings.
SPR current-frame exports instead use the validated admitted `SourcePath`
and `SourceSHA256` of the actual SPR document, with embedded palette byte range
and fingerprint explicitly recorded. Never decode a root-container `SourcePath`
as though it were an SPR leaf or claim diagnostic palette bytes are native.

Different source-root spellings are also permitted only when they resolve to
the same physical root file, matching root hash and matching independently decoded
member-index chains and leaf hashes. Equal-byte sibling files at different paths
do not qualify. Bad declarations, missing/unverified edges and ambiguous wrapper
references remain explicit blockers. These proofs are read-only, not archive
rebuilding permission, and do not modify the original occurrence manifests.

The current audit records 5,298 proof records for 5,297 source nodes and resolves
all 5,293 former provenance-byte blocker records. One review reference remains
blocked: `data\map\Z03M01.amdj > Z03AR04A.col2 > LZ10`. Its wrapper's SPR-like
header is not sufficient to prove a decoded leaf, so it retains no leaf hash/path
or claimed existence. That is an explicit format-investigation case, not a damaged PNG.

The supplementary offline gallery is at
`TEXTURE_LIBRARY_V2.work\gallery-viewer-20261012\gallery.html`; it remains a native
asset browser, not the desktop assembled-preview interface.

For a different explicitly validated checkpoint:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Start-DqixTextureViewer.ps1 -CheckpointPath C:\path\viewer-checkpoint.json
```

`-ValidateOnly` compiles the helpers and validates the imported checkpoint without
opening a window. Always use a fresh process after changing C# helpers. Historical
pipeline fingerprints are not silently refreshed or reused by this viewer.

### Recovery baselines and fresh checkpoints

`Snapshot-DqixCoverageBaseline.ps1` records original unpacked files, the cohort
manifests and canonical PNG byte hashes in a fresh output directory. Its verify
mode rejects changed/missing files, an altered original-file set or modified
baseline records. The coverage-first baseline is at
`TEXTURE_LIBRARY_V2.work\coverage-first-baseline-20261012`: 24,753 canonical PNGs,
7,522 original files and five manifests. This protects historical bytes; it does
not measure extraction completeness.

```powershell
.\scripts\Snapshot-DqixCoverageBaseline.ps1 -BaselineDirectory .\TEXTURE_LIBRARY_V2.work\coverage-first-baseline-20261012
```

`New-DqixViewerCheckpoint.ps1` validates a fresh composite cohort against a baseline
manifest directory. It checks native PNG dimensions/pixels, approved candidate
pixels, per-asset occurrence totals, preserved IDs/image paths and every baseline
occurrence field, with canonical paths normalized across manifest locations.
The output must be fresh. Artifact validation does not set `CoverageAudited` or
`FullyExported`; a separate, bound independent coverage audit is still required.
It does not change the launcher's default or restart an open viewer.

### Native graphics gap inventory

`Analyze-DqixTextureGaps.ps1` independently enumerates known native texture entries,
SPR parts and native sheets, distinguishing them from models without embedded
textures, palettes, layouts, usage data and unknown bytes. It detects partially
represented resources rather than treating any occurrence as a complete export.
Its defaults select the current audited cohort; outputs must be fresh.

```powershell
.\scripts\Analyze-DqixTextureGaps.ps1 -OutputDirectory .\TEXTURE_LIBRARY_V2.work\my-new-gap-inventory
```

Matching requires exact native offsets/entry identities, source/index-chain proofs,
decoded hashes and source-specific context. Wrapper-source metadata is not compared
directly to decoded-leaf hashes. Earlier leaf-only reports incorrectly flagged five
already represented map textures; native re-decoding proved exact pixel equality,
and those reports are superseded. Duplicate merge guards prevented fake additions.

The new read-only verified-leaf resolver reuses the existing authoritative archive
walk and independently indexed ancestry. It materialized all 44 recognized leaves
without usable extracted paths, checking original roots and every indexed step.
Bytes/proofs remain in fresh evidence outputs, never in original game files.
Seven strict Nitro name-reader rejections remain explicit; no parser assumptions
were relaxed. Neither unknown bytes nor unresolved palette/layout targets are
asserted to be missing PNGs or used for a game-wide completion percentage.

### Optional raw Nitro name inspection

The seven rejected resources now pass a separate, bounded structural inspection:
61 texture entries and 61 palette entries retain their exact 16-byte names,
block/entry indices and native ranges. Strict/default reading and all collectors
remain unchanged. Enable inspection explicitly:

```powershell
.\scripts\Analyze-DqixTextureGaps.ps1 -InspectRawNitroNames -OutputDirectory .\TEXTURE_LIBRARY_V2.work\my-new-raw-name-inventory
```

Opaque names have no display lookup key. Inspection never assigns palettes,
matches resources by transliterated text, admits images or enables replacement.
All 61 additional targets remain evidence-needed. The current raw-inclusive report
is `TEXTURE_LIBRARY_V2.work\raw-nitro-current-gaps-20261013\summary.json`: 45,546
known native targets, all 42,189 current occurrences matched and zero inspection
errors. The earlier strict report remains preserved.

The ambiguous COL2 wrapper was independently proven to be a complete 482-byte
LZ10 stream yielding a 776-byte native type-3 resource, with matching sibling
headers and an exact native loader route. This rules out a malformed-SPR
diagnosis; it does not establish a graphics payload or full native body semantics.
The authoritative audit still leaves the unrecognized display leaf unset.
Evidence is in `TEXTURE_LIBRARY_V2.work\col2-structural-evidence-20261013`.

### Updated decomp evidence

The coverage-first review pinned `decomp-matching` at
`145f00825a2607a0365c447ce08f5b359bf72e1f`, 47 commits ahead of the earlier pin.
New matched code clarifies a packed image loader and runtime hair/skin/eye palette
overrides and RGB555 recoloring. The packed loader alone does not establish a named
SPR-file association. Runtime palette changes do not prove missing static palette
files or authorize guessed appearance variants. Existing source-specific layout
approvals keep their original evidence pins.

Nitro texture/palette lookup compares all 16 raw name bytes, including bytes after
embedded NULs; decoded names are only presentation. Static model bindings join
texture and palette material-index lists, not dictionary ordinals or similar names.
Those dictionary/binding implementations are unchanged since the earlier pin.
Unreferenced indexed textures still require their actual source-context binding.

## Validation

The viewer tests use the actual desktop form, source-linked inspection controls,
checkbox selection across filters, native folder picker, and byte-exact exports.
They capture only the test app's own window, never the desktop or other apps.

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Test-DqixTextureViewer.ps1
.\scripts\Test-DqixTextureSelection.ps1
.\scripts\Test-DqixSavedSelections.ps1
.\scripts\Test-DqixGpcVerifier.ps1
.\scripts\Test-DqixSpritePreview.ps1
.\scripts\Test-DqixPrivateCohort.ps1
.\scripts\Test-DqixLanguageEvidence.ps1
.\scripts\Test-DqixCoverageBaseline.ps1
.\scripts\Test-DqixViewerCheckpoint.ps1
.\scripts\Test-DqixVerifiedLeaf.ps1
.\scripts\Test-DqixTextureGapAnalysis.ps1 -RealWrappedSources
.\scripts\Test-DqixRawNitroNames.ps1 -SevenCurrentSources
```

All activity and outputs remain private. This pass performs no upscaling, native
encoding, archive rebuilding, game write-back, or publication.
### Prepared C5 raw-material candidate (not the default checkpoint)

The bounded eleven-occurrence raw-name cohort is prepared under
`TEXTURE_LIBRARY_V2.work\completion-pass-20261013\texture-recovery\release`.
It adds eight pixel identities and three source aliases of two existing images:
the full candidate contains **113,348 PNG identities / 139,181 occurrences**.
The prior 113,340/139,170 manifests, native files and default checkpoint remain
unchanged. The separate 539-entry/537-mask font package and current model geometry,
UV/missing-UV guards and software rasterizer are retained; this is not whole-game coverage.

Candidate validation, with no window:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Start-DqixTextureViewer.ps1 `
  -CheckpointPath ".\TEXTURE_LIBRARY_V2.work\completion-pass-20261013\texture-recovery\release\checkpoint-final\viewer-checkpoint.json" `
  -CacheDirectory ".\TEXTURE_LIBRARY_V2.work\completion-pass-20261013\texture-recovery\release\candidate-startup-cache" `
  -ValidateOnly
```

For a deliberate owner-approved candidate window, use the same explicit paths,
omit `-ValidateOnly`, and pass a dedicated `-SavedSelectionDirectory`. This does
not replace the launcher's production default. Do not restart an existing owner
window or modify the default checkpoint to review this candidate.

`DqixTextureEvidence.Read()` remains strict. Opaque runtime material reads require
an explicit bounded original archive/index proof, exact sixteen-byte texture and
palette identities, and an unambiguous common-material-index association.
`raw16:HEX` is a display token, never Unicode decoding or a normalized binding key.
New metadata remains `MappedReadOnly` with `EncodingVerified=false`; native ROM
writeback and font color semantics are not enabled. Existing model material masks,
scaling/UV and static-rendering limitations still apply.
