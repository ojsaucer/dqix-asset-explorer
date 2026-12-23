# Consistent UI, ROM-only setup, and universal preview export

> Historical proposed plan from 2026-10-16. Current release state and records are
> listed in `docs/README.md`.

Status: proposed implementation plan, 2026-10-16. No runtime behavior is changed by
this document. Existing uncommitted model/resource work is an input to review, not
something to overwrite. This plan supersedes older planning statements that model
renders cannot be exported; it does not make them native or replacement-ready.

## Outcome and boundaries

- The only user-supplied input is a supported DQIX ROM. No unpacked directory,
  decomp checkout, evidence package, palette file, converter download, or manual
  preparation script is required. Normal operation works offline.
- All six sections (Textures, Sprites, Maps, Models, Fonts, Symbols) share browsing,
  list/grid switching, preview actions, terminology, and state-preservation rules.
- Every available visual preview can be exported as a PNG. Every supported timed
  preview can be exported as GIF or animated WebP, including interpolated poses.
- New **1× / Normal** means today's **0.5×**. This is an owner-requested inspection
  baseline, not newly established native game timing.
- Categorization can grow into decomp-backed, context-aware browsing without
  renaming source identities or confusing a useful preview with verified game use.

ROM-only input does not mean every format is decoded, every palette is known, or
all ROM revisions are supported. Unsupported assets remain discoverable with an
explicit reason. A missing image is never replaced with a guessed, certified-looking
render. Exporting a rendered model is distinct from exporting editable geometry.

## 1. Current gaps verified in the working tree

| Area | Current implementation | Required change |
| --- | --- | --- |
| Startup | `Start-DqixTextureViewer.ps1` defaults to a historical checkpoint under `TEXTURE_LIBRARY_V2.work`; initial extraction expects `UNPACKED` | Add validated ROM import and reproducible preparation; remove release dependence on development folders |
| Dependencies | `Export-DqixTextures.ps1` expects Apicula, Narchive, and DQIXDecompress in workspace tool directories | Audit, package/license, replace, or integrate each required tool; never ask users to supply it |
| Fonts/Symbols | Font builder consumes historical evidence CSVs/PNGs; Symbols builder consumes a separately prepared, pinned source-evidence manifest | Implement ROM-backed producers using reviewed rules; do not simply copy private packages into the release |
| List/grid | `DqixTileGallery`, `DqixThumbnailStore`, and grid adapters already serve Textures, Sprites, Maps, Fonts, Symbols | Reuse them for Models and align behavior across adapters |
| Model browsing | `DqixModelPreview.cs` has a plain `ListBox`, lazy index/conversion, and no shared grid adapter | Add source-bound, cached thumbnails and the shared list/grid interaction |
| Still export | Original texture export, assembled SPR PNG, and font/symbol export exist; model capture helpers write to an internal cache | Provide one user-facing preview export route across all sections, including maps and models |
| Model timing | 33 ms timer adds a fixed `0.033 * speed`; Normal and reset paths use `1.0` | Separate elapsed time, playback multiplier, and rendering cadence |
| Smooth playback | `AdvanceAnimation` returns when the quantized source-frame index is unchanged | In smooth mode render fractional-time poses even within the same source-key interval |
| Sprite timing | Displayed multiplier is update rate / 30; Normal is 30, with step duration `(DurationTicks + 1) / rate` | Rebase inspection Normal to 15 ticks/s without changing source duration records or claiming native tick proof |

Existing SRT interpolation and `CaptureFrameAt` are useful starting points, not
missing features to rewrite. Existing palette evidence classes, native-byte
verification, protected-output paths, and independent proof requirements survive.

## 2. Shared browsing and preview contract

Introduce small shared services/adapters, not a wholesale UI rewrite. Proposed
helpers must remain compatible with Windows PowerShell 5.1 / the current .NET
Framework `Add-Type` build and be registered in startup fingerprints and tests.

Each section exposes:

- Stable source/context identity, display label, thumbnail request, current preview
  description, details, and capability flags with unavailable reasons.
- Capabilities such as `StillImage`, `TimedPreview`, `InterpolatedSampling`,
  `NativeExport`, and `MetadataOnly`. Determine these per selected item/context,
  not just by tab. Native export and rendered-preview export are separate actions.
- A common preview recipe: source hashes, explicit context/palette, frame or clip,
  sampling mode, timing profile, camera, render options, and output bounds.
- A render-at-time entry point used by preview, capture, and thumbnail adapters.
  Pixel-backed static assets can return their original raster; this does not force
  every asset through the 3D renderer.

### UI rules

1. Keep search, filters, list/grid toggle, result count, Details, and **Export
   preview…** in consistent locations. Type-specific controls occupy a predictable
   secondary toolbar. Static entries do not show misleading active playback controls.
2. Use **Export original…**, **Export preview…**, and **Export metadata…** consistently.
   Retain the original-image basket and separate font/symbol picks; a preview click
   or export never changes them. Do not force unlike assets into the texture basket.
3. Offer list and grid in every section, including Models. Preserve the selected
   source/context, query, filters, sort, page/scroll position, and loaded preview when
   toggling layout. Use the same keyboard navigation and selection cues.
4. Persist global display preferences (theme, layout, preview background, default
   playback/smooth settings) in the existing preference store. Keep per-section
   inspection state separate. Pause inactive sections; retain their position and
   resume only on explicit Play. No animation jump on returning to a tab.
5. Share theme and background choices across previews where supported, with explicit
   transparency semantics. Keep inspection background separate from chrome. A font
   mask remains a mask, a model remains a derived render, and a candidate symbol keeps
   its evidence badge in both layouts.
6. Standardize Loading, Ready, Preview only, Metadata only, and Unavailable states,
   with actionable reasons. Errors in one optional decoder do not disable other tabs.
7. Verify keyboard-only use, focus visibility, screen-reader labels, long labels,
   high DPI, dark/light themes, and empty/loading/error layouts across all six tabs.

## 3. Model thumbnails and universal grid

Extend `DqixTileGallery` / `DqixThumbnailStore` with a Models adapter, sharing the
underlying verified render/cache pipeline rather than creating a second converter.

- Default thumbnail: deterministic rest pose, fixed neutral lighting/background,
  fitted canonical camera, fixed aspect ratio, and a small bounded render size.
  Clicking still opens the full interactive preview. No animated grid tiles by default.
- Prioritize visible entries, then a small adjacent-page prefetch. Use a bounded
  worker queue, conversion deduplication, cancellation, and generation tokens so
  stale searches cannot populate a new page. Avoid WPF/UI-thread dependencies.
- Never share mutable posed meshes between thumbnail, live preview, and export
  workers. Use isolated pose buffers or verified immutable input plus worker state.
- Persist disposable thumbnail derivatives in a ROM-scoped cache, with bounded
  memory/disk use and eviction. Keys include exact model/material/palette dependencies,
  converter/parser/renderer versions, camera recipe, and output dimensions.
- Cache successful renders separately from availability failures. Retry failures
  when dependency fingerprints change. A thumbnail cache hit cannot bypass source
  or context validation; corrupt/stale entries rebuild safely.
- Distinguish Loading, Unavailable, and explicitly Untextured; no unrelated fallback
  image. Evidence/status labels remain readable without selecting the tile.
- Keep list and grid thumbnails appropriately sized; reuse the existing separate
  row/tile sizing rather than stretching a tiny list thumbnail into a grid tile.

Acceptance: all tabs switch layouts without losing state; warm model browsing
reuses thumbnails; fast scrolling/search cancellation does not freeze input, leak
bitmaps, or overwrite the selected preview. Record cold/warm latency, UI heartbeat,
memory and cache size on a representative large result set before setting budgets.

## 4. Correct playback speed and smooth sampling first

### One timing model, three independent quantities

Keep authored source timestamps/ticks unchanged. Define a versioned inspection
timing profile plus a user multiplier `u`, with the UI default and Normal both `u=1`.

- Models: `sourceSeconds = startSourceSeconds + elapsedWallSeconds * 0.5 * u`.
- SPR inspection: baseline ticks/s becomes `15 * u` instead of `30 * u`;
  preserve strict `elapsed > DurationTicks` semantics, link order, and terminal holds.
- Thus new 2× matches old 1×, and new 0.5× matches old 0.25×. Keep all speed labels,
  buttons, limits, resets, status details, saved preferences, and export settings in
  the new multiplier system. Source rate and effective playback rate are distinct
  fields; do not relabel a measured 60 Hz source as a measured 30 Hz source.
- Apply this provisional rebase to current approximate model/SPR playback. Future
  natively verified timing uses an explicit versioned profile, not a hidden blanket
  correction. Migrate old defaults to new Normal; if explicit old speeds are stored,
  version and convert them to preserve their requested physical speed.

Use a monotonic clock (`Stopwatch`) for wall time. Timers request repaint; they do
not define animation time. Re-anchor the clock on pause/resume, seek, speed change,
clip change, and tab suspension so stalled ticks do not accumulate drift or jumps.
If rendering is slow, skip obsolete display requests, not animation time. Report
achieved display FPS separately from playback speed.

### Smooth means fractional source time

- Target 60 display updates/s when practical, independently of source key density
  and playback speed. Make a lower display budget an explicit performance option.
- In smooth mode, evaluate the existing translation/scale lerp and quaternion slerp
  at every requested presentation time. Only stepped mode may skip rendering when
  the selected source sample is unchanged. Update integer frame labels separately.
- Example: with 60 Hz source keys at new Normal, 60 output frames/s advance source
  time by `1/120` s per output frame, exposing mid-key poses rather than only keys.
- Keep authored keyframes exact and existing non-decomposable/reflected-transform
  fallbacks explicit. Do not smooth sprite image changes with invented crossfades;
  only interpolate channels with supported, evidenced transform semantics.
- Audit clip endpoint/loop conventions, including last-key duration versus a full
  sample interval. Specify loop wrapping and holds once for preview and export;
  do not invent an interpolation across the loop seam without support.

Acceptance: synthetic-clock tests prove new Normal is old half-speed, with no
pause/speed-change drift; half-key renders show real intermediate poses, including
multiple poses inside one integer source-frame interval. Static/rest-pose rendering
and raw source data remain unchanged. Keep timing marked approximate.

## 5. Export any preview

Add a shared export dialog/service (proposed `DqixPreviewExport.cs`) backed by each
section's preview adapter. Keep native-original exporters intact.

| Preview | Still output | Animated output |
| --- | --- | --- |
| Texture/image/tile sheet | PNG | When an actual timed preview exists |
| Assembled sprite | PNG of selected composition | GIF / animated WebP for supported sequence inspection |
| Map/layer | PNG of selected rendered map/layer | When an actual timed preview exists |
| 3D model | PNG of current pose/camera/render settings | GIF / animated WebP of selected supported clip, stepped or smooth |
| Font | PNG of actual mask/visualization | Only if a timed preview is implemented |
| Symbol | PNG of explicitly selected context/current diagnostic tint | Only if a timed preview is implemented |
| No visual preview | Metadata with blocker, no invented image | Unavailable with reason |

### Still capture contract

- Default is **preview content**, not a screenshot of toolbars: native raster bounds
  for 2D, current camera/pose/render recipe for 3D. Offer **capture visible view**
  separately for explicit zoom, padding, background, or viewport framing.
- Preserve transparent alpha by default where the renderer supports it. Background
  compositing is explicit. Existing byte-exact original/mask/context export remains
  available; re-encoded or transformed preview output is not called byte-exact.
- Expose source/native, current preview, and custom bounded output sizes where
  meaningful. Distinguish rerendering a model at a new resolution from upscaling its
  256×192 DS-screen render. Remove capture-helper heuristics that reject legitimate
  small, blank, or mostly transparent previews; validate actual render success.
- Separate rendering-to-buffer from writing into the internal model capture cache.
  A shared export service owns destination validation and user-visible output.

### Animation capture contract

- Choose clip/sequence, start/end or one complete loop, playback multiplier, output
  FPS (including 30/60 presets), dimensions, loop count, background, and sampling
  mode. Offer source-step/variable-delay capture and fixed-FPS smooth capture where
  supported. Still-only previews do not get a fake animation option.
- Sample offline at deterministic presentation timestamps, not by recording UI
  timer events. At fixed FPS `F`, output time is `i/F`; map it through the same timing
  profile and user multiplier as live preview. Interpolated times are not rounded
  to source frame indices. Use a half-open loop interval to avoid duplicating its
  endpoint, and define final partial-frame delays and terminal holds explicitly.
- Show expected duration, frame count, and estimated workload before starting.
  Stream frames through a bounded queue with cancellation/progress; bound dimensions,
  duration, frame count, temporary storage, and encoder time. Do not keep entire
  long animations uncompressed in memory.
- Bundle approved GIF and animated-WebP encoding support, offline. Prefer lossless
  animated WebP for faithful color/alpha. Explain GIF palette/transparency limits;
  quantize consistently across frames to avoid flicker. GIF's 10 ms delay units
  cannot represent every 60 FPS interval exactly: distribute rounding error across
  frames to preserve total duration rather than slowing every frame equally.
- Reopen/decode output to check dimensions, frame ordering, delays, total duration,
  looping and alpha behavior. Test disposal/blend rules, not just successful writes.
- Freeze the selected recipe/context at export start and use isolated renderer
  state. Export must not change live camera, selected clip, tint, picks, or playhead;
  cancel/failure also restores any temporarily paused state.

All exports go into fresh destinations with the existing traversal/reparse/protected
input guards and an incomplete marker until verified. Sidecar metadata records ROM
identity, source hashes, context/evidence class, recipe, timing-profile version,
sampling mode, output timestamps/delays, and encoder version. Do not emit owner paths.
Candidate colors, font masks, approximate timing, and derived model renders retain
their limitations. Editable model/scene export is a separate future capability, not
a prerequisite for exporting the visible model preview.

## 6. ROM-only preparation and packaging

1. **Dependency audit:** inventory every startup/build/export input and classify it
   as app code, redistributable tool, reviewed rule, ROM-derived data, or private
   development evidence. Test the dependency graph, not just the launcher defaults.
2. **Open ROM:** file picker/drag-drop, header/game/revision validation and ROM hash;
   open read-only. Start with explicitly supported revisions (current evidence is
   USA-focused); reject unsupported ROMs clearly rather than applying USA addresses
   to another region. Report free-space and preparation expectations.
3. **Managed workspace:** use a dedicated per-user, ROM-hash-scoped root, separated
   from the app, input ROM, and exports. No hardcoded owner paths, historical run
   names, or dependency on the current working directory. Allow a safe alternate
   workspace when storage requires it.
4. **Extraction:** implement/integrate bounded NDS FNT/FAT and required ARM9/overlay
   extraction plus wrapper/container decoding. Validate offsets, lengths, nesting,
   member paths, and decompression sizes. Reuse current readers where appropriate.
5. **Reproducible producers:** orchestrate extraction, inventory, candidate discovery,
   image decoding, context resolution, fonts, symbols, validation, and a new viewer
   checkpoint. Parameterize current scripts instead of assuming `TEXTURE_EXPORT`,
   `UNPACKED`, or historical proof folders. Models and thumbnails remain lazy.
6. **Evidence without extra inputs:** ship reviewed, versioned decoder/context rules
   and independent validation procedures permitted for distribution; derive required
   game bytes and images locally. Historical owner packages/PNGs/receipts are not
   release resources. Never generate a fresh hash and treat it as independent proof.
   If a historical proof cannot yet be reproduced from the ROM plus shipped rules,
   port that producer/validator or expose the unresolved state; ROM-only parity is
   not complete until all supported preview families have reproducible producers.
7. **Resume/rebuild:** fingerprint ROM, tools, schemas, helpers, and rules per stage;
   lock runs, validate resumed outputs, stage atomically, and retain incomplete
   diagnostics. Rebuild only affected derivatives; never overwrite the input ROM,
   sealed source packages, user selections, or exports.
8. **Offline app bundle:** include all required licensed tools and runtime components
   or replace non-redistributable dependencies. Verify tool hashes and architectures,
   include notices, and provide bounded child-process handling. GIF/WebP encoders
   are part of this audit. A missing internal dependency is an app installation
   problem, not a request for more game resources or an automatic download.
9. **First-run UX:** one progress flow with stage descriptions, cancellation,
   retry/resume, and diagnostics; then open ready sections. Lazy optional preparation
   cannot leave a supported tab permanently dependent on a developer action.

Acceptance: a clean Windows user profile can launch a copied release offline with
only a supported ROM, prepare and browse all six sections, generate model thumbnails,
and export still/animated previews. Historical workspace directories, existing
caches/packages, decomp files, and developer tools are absent from this test.

## 7. Context-aware categorization foundation and later expansion

Create a versioned relationship index shared by all sections, rather than adding
independent filename heuristics to each grid.

- Separate canonical asset identity from occurrences and usage contexts. One image
  may belong to several monsters, locations, menus, palettes, or language variants.
- Retain original names/raw IDs and link archive/member, texture/material, model,
  animation, palette/engine/bank, language, runtime consumer, entity, and location.
- Record decomp commit, source symbol/table, ROM revision and byte dependencies,
  resolver version, evidence class, and unresolved/conflicting relationships.
  Ship reviewed mappings/resolvers; no runtime decomp checkout or network is required.
- Build first on verified existing context rules, monster `modelName` table links,
  zone `ARC:/<name>` resource relations, and runtime-resource evidence. Review the
  current in-progress GP2/resource-role work before integration. A decomp lead alone
  is not permission to assert a palette, animation assignment, or semantic label.
- Distinguish observed source facts, proven native bindings, candidates, and user
  annotations. Unknown and multiply-used assets stay searchable; category filters
  must not hide them or change existing admission rules implicitly.
- Expose consistent sort/filter facets (name, type, category, entity/location,
  context, source, evidence, availability) and related-asset navigation. Include the
  selected context in thumbnails and export recipes so variants do not collide.
- Store user tags/saved searches separately from evidence. Later category expansion
  is additive and migrates by stable identity, not current row position or label.

## 8. Delivery order and verification gates

| Milestone | Deliverables and main touchpoints | Gate |
| --- | --- | --- |
| M0 — contracts and baseline | Capability matrix; dependency graph; immutable preview recipe; capture existing navigation/export/timing behavior | Every current preview family and external input accounted for; no uncommitted work overwritten |
| M1 — playback correction | Shared timing helper; `DqixModelPreview.cs`, `DqixTextureViewer.cs`, sprite adapter; updated details/tests | New Normal = old half-speed; fractional smooth poses visible; pause/seek/resume/loop tests pass |
| M2 — common browsing | Shared browser adapter; Models thumbnail pipeline; reuse galleries/stores; preference migration | All six tabs have list/grid parity and preserved state; bounded/cancellable thumbnail work |
| M3 — universal still export | Preview export service/dialog; adapters for every section; guarded output and sidecars | Every visible preview exports independently of native picks; source pixels/proof labels preserved |
| M4 — animated export | Offline sampler; bundled encoders; GIF and animated WebP; source-step/smooth modes | Decoded duration/frames/loops correct; interpolated samples included; cancellation leaves live state intact |
| M5 — ROM-only release | ROM importer, parameterized producers, reproducible font/symbol generation, dependency bundle, launcher | Clean-profile offline ROM-only test passes for browsing and all applicable exports |
| M6 — richer context | Relationship index, reviewed resolvers, common facets/related navigation | Proven and unknown/multiple contexts coexist; no guessed native assignment or asset loss |

Start the ROM/dependency audit in M0: producer and redistribution blockers must not
wait until M5. Establish stable context IDs early; the full semantic classification
effort can follow the UI/export work. Deliver and test milestones incrementally.

Extend existing `Test-DqixModelPreview.ps1`, `Test-DqixSpritePreview.ps1`,
`Test-DqixNavigation.ps1`, `Test-DqixPreviewBackground.ps1`, `Test-DqixDarkMode.ps1`,
font/symbol/export and startup tests. Add focused synthetic-clock, thumbnail-cache,
universal-preview-export, animation-encoding, and clean-room-ROM tests. Synthetic
expected poses/pixels and independent decoding checks must not rely solely on the
production renderer agreeing with itself.

Include corrupt/stale caches, changed ROM/context, wrong revision, missing internal
tool, malformed resource, disk-full, cancellation/retry, concurrent conversion,
read-only install location, spaces/non-ASCII paths, source mutation, and unsafe
output destinations. Verify original files and ROM hashes are unchanged afterward.
Use fresh isolated test workspaces rather than deleting existing user data. Do not
restart owner windows, activate a checkpoint, rewrite historical receipts, or
distribute ROM-derived assets as part of implementing this plan.
