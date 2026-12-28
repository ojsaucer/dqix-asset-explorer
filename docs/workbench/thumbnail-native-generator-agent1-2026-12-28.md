# Native thumbnail generator — Agent 1 (Phases 2 and 6)

Date: 2026-12-28
Branch: `work/agent1-native-thumbnail-generator-2026-12-28`
Base: `release/v1.0-integration` @ `f4053b742d7c46ca1206232996a620226e2301ef` (rebased from `7c23ebe` onto Agent 2's limiting-axis cached display fix `f4053b7`; earlier base `c7c3557` added Agent 3's scheduler merge `1126057`/`dcef417` and the CI pin move)

## Scope

Owned work from the thumbnail shared contract (`thumbnail-shared-interfaces-2026-12-27.md`):

- Thumbnail identity: `src/DqixDesktop/Models/DqixThumbnailIdentity.cs`
  (`DqixThumbnailContract`, `DqixThumbnailPoseChoice`, `DqixThumbnailRenderOptions`,
  `DqixThumbnailResolvedPose`, `DqixThumbnailIdentity`, `DqixThumbnailKey`).
  `IdentityVersion = dqix-thumbnail-identity-1`, `MasterStoreVersion = dqix-thumbnail-master-1`,
  canonical master `256x256`, display size clamp `1..256`, key/master key are SHA-256 of the
  10-line fingerprint, `size=WxH`.
- Generator: `src/DqixDesktop/Models/DqixThumbnailGenerator.cs`
  (`DqixThumbnailGenerator`, `IDqixThumbnailGenerator`, `DqixThumbnailGenerateResult`,
  `DqixThumbnailFallbackReason`, `DqixThumbnailGeneratorKind`).
  One in-process generator produces the canonical 256x256 master per master identity.
  `DqixThumbnailRequest`, `DqixThumbnailResult` and `DqixThumbnailPriority` are owned by
  Agent 3's `DqixThumbnailScheduler.cs`; the rebase removed the duplicate provisional contract
  (`DqixThumbnailContractProvisional.cs`, deleted) and the duplicate request/priority definitions
  from the generator so the scheduler types are the single definitions.
- Raster/pose edits: `DqixModelResources.cs` (verified native bytes, fractional NSBCA pose,
  preview skin evaluation, `ConverterRejected` filter, and `CopyAddressing` cache isolation),
  `DqixModelRaster.cs` (`DqixModelTexture.FromBitmap`, `UsedTurnedYawFallback`).
  `DqixModelPreview.cs` keeps Agent 3's scheduler cutover (`DqixModelBrowserThumbnailGenerator`
  wraps `DqixThumbnailGenerator.GenerateMaster`); its conflict was resolved to the release side.
- Registration: all helper lists/maps that include `DqixModelPreview.cs` now also include the
  two new files (`CompileAll2.ps1`, `Initialize-DqixViewerStartup.ps1`,
  `Initialize-DqixSymbolsHelpers.ps1`, `DqixHostCompile.ps1`, `DqixPreparationStages.ps1`,
  `DqixPreparationCache.ps1`, and the script/test helper lists), plus
  `DqixDesktop.csproj`, `data/dqix-release-files.json`, `ApplicationFiles.cs`,
  `BundledSources.cs`, `data/dqix-file-owners.json`. Rebase conflicts kept both sides' entries
  (Agent 3's scheduler/store/cache files plus Agent 1's identity/generator files). The gate pins
  moved from 155 total / 143 passed to **156 total / 144 passed** (12 allowlisted skips unchanged)
  because the union adds `Test-DqixNativeThumbnailGenerator.ps1` on top of release's 155 suites:
  `scripts/Test-DqixPublicReadiness.ps1` and `ci/Run-DqixPipeline.ps1` carry 156/144, and the
  `ci/Invoke-DqixGateJob.ps1` comment names 156. Keeping 155/143 would fail the readiness and
  pipeline pin checks on the 156-suite union.
- New regression suite: `Test-DqixNativeThumbnailGenerator.ps1` (registered in
  `tests/registry.json` and `Test-DqixPublicReadiness.ps1`).

Not owned here: cache/master store (Agent 2), scheduler/UI cutover (Agent 3).

## Native path

`DqixThumbnailGenerator.GenerateMaster` runs the native path first, all in process:

1. Read and verify native bytes via `DqixModelResources.VerifiedNativeBytes` (read-only ROM/cache).
2. Decode NSBMD with `DqixNsbmd`, NSBCA with `DqixNsbca`, NSBTA/NSBMA material tracks with
   `DqixAreaScenes.ReadMaterialTracks`.
3. Build poses with `DqixModelPoseBuilder` (full model and fractional frame interpolation).
   The pose rule is shared with the converter path: `stand` clip when present, check 0, 50 and
   80 percent of the clip, then the other-clip, rest, ignore-alpha and turned-yaw fallbacks in
   the contract order; real alpha is ignored only when alpha-on pixels are not visible.
4. Bind textures through `DqixTextureEvidence`/`DqixModelResources.ResolveExportBindings`
   including palette, material transparency, culling, texture addressing (`PreviewTextureSampling`)
   and flat-colour materials. A binding with neither verified pixels nor a flat colour is a
   verification failure, not a flat-shaded render. The shared binding cache copies `Addressing`
   in and out (`CopyAddressing`) because `DqixModelSkin.ApplyMaterialAnimation` mutates the
   part's `Addressing` in place (BTA0 UV SRT); callers get their own copy like a fresh resolve.
5. Rasterize with `DqixModelRasterizer` using the same camera/render recipe as the converter
   thumbnails (`DqixThumbnailRenderOptions.CanonicalMaster()`, recipe `dqix-model-raster-11`).

The native path runs no apicula subprocess, writes no COLLADA file, and loads no complete
animation collection. NSBCA animations that apicula rejects (single-frame clips or curves with
`begin >= end`) are filtered with `DqixNsbcaAnimation.ConverterRejected` so native clip selection
matches the converter clip set.

If the native path cannot produce a verified faithful render, the existing converter path runs
and the result records `FallbackReason` and `FallbackDetail`. Flat-shaded/incomplete native
renders are never reported as native.

## Measurement

Fixed sample: the prepared archive's model index (`8804` contexts), systematic rows
`index 0, 220, 440, ... < 8804` (41 rows) plus six named rows `s000`, `s001`, `s002`,
`eb0100`, `eb0320`, `ev999990300` — 47 rows total.

Method: for each row, generate the canonical master with `DqixThumbnailGenerator` (native first,
converter fallback recorded), and independently generate the current converter reference pose
through `DqixModelPreview`'s converter renderer for the same row. Compare the resulting 256x256
RGBA images pixel by pixel. Skips: 0 rows. Failures: 0 rows.

Results (log: measurement run 2026-12-28, worktree `agent1-native-thumb`):

| Metric | Value |
| --- | --- |
| Rows sampled | 47 |
| Native generator | 46 (97.9%) |
| Converter fallback | 1 (2.1%) |
| Fallback reason | `NativeVerificationFailed` x1 (`p_h190b.nsbmd`: material 0 has no verified texture or flat colour; binding refused an external duplicate texture) |
| Rows failed / empty | 0 / 0 |
| Rows visible | 47 / 47 |
| Pose match vs converter reference | 46 / 46 native rows |
| Native rows pixel-exact | 41 / 46 (89.1%) |
| Native rows with any pixel diff | 5 / 46 (plus 1 fallback row matches its reference) |
| Differing pixels (all 46 native rows, 3,014,656 total) | 22,150 (0.73%) |
| Big-difference pixels (`maxChannelDiff > 24`) | 21,285 |
| Maximum channel difference | 189 |
| Mean absolute channel difference | 0.32 |
| Mean native generation time (47 rows, warm cache) | 593.6 ms |
| Mean converter reference time (47 rows, converter cache pre-warmed) | 373.4 ms |

These are the numbers from the final run after rebasing onto `f4053b7` and keeping the
`et0401` cache fix (log: `measure-rb7.log`). Timings are noisy under concurrent machine load
and vary widely across runs (130–594 ms native, 234–412 ms converter reference); the converter
reference timing is not a speedup claim: the converter cache was pre-warmed.

Per-row differences on native rows:

| Row | Diff pixels | Max channel diff | Finding |
| --- | --- | --- | --- |
| `z010b.nsbmd` | 17,043 | 189 | Native NSBCA semantics: the `stand` track for `body` has no translation channel, so the native pose keeps the node rest translation `(0,13,1)`. The cached apicula DAE clip writes translation `(0,0,0)` for that joint, collapsing body/head/arms to waist height in the converter reference. Native is the faithful pose; converter reference is wrong on this row. |
| `ev175100500.nsbmd` | 4,788 | 178 | Rest pose; geometry identical. Diff confined to repeated ground texture region. Adjacent palette texels swapped, caused by floating-point interpolation/triangle-order ties at texel boundaries between DAE text floats and exact native integer texel UVs. Visually equivalent. |
| `d_f013.nsbmd` | 317 | 157 | Rest pose; geometry identical. Diff confined to double-sided ear texture; adjacent palette texels swapped at texel boundaries, same origin as above. Visually equivalent. |
| `s001.nsbmd` | 1 | 17 | Single edge pixel float rounding. |
| one decoded row (`decoded.nsbmd`) | 1 | 8 | Single edge pixel float rounding. |

### `et0401.nsbmd` mismatch: cause and fix

After the rebase the native-first measurement showed `et0401` differing by 10,956 pixels (max
channel diff 99), visible as the smoke/effect trails being brighter in native than in the
converter reference. Diagnosis on the rebased tree:

- Both paths resolved the same pose: `clip=et0401`, `first-clip`, frame fraction 0.8, attempt 2,
  no ignore-alpha or turned-yaw fallback. Both had the same 8 shapes/8 materials/8 visible draws,
  the same material names, 18-frame BTA0/BMA0 tracks, and at material frame 13 the same part
alphas (31, 31, 17, 17, 28, 28, 28, 28). Static `NativeAlpha` is 0 on every binding.
- Order-dependent probe (`probe-et0401-rev.ps1`): converter-rendered **first** on a fresh
  process matched the saved native image pixel-for-pixel (`diff=0 max=0`); native-rendered
  **second** differed by `diff=10,956 max=99`. In the original native-first probe the converter
  second differed by the same 10,956/99. Only the path that ran second was wrong.
- Cause: `DqixModelResources`'s shared binding cache (`CachedBindingSnapshot`) stored
  `Address = binding.Address` by reference and returned the same `Addressing` object on a cache
  hit. `DqixModelSkin.ApplyMaterialAnimation` mutates the part's `Addressing` in place while
  applying the frame-13 BTA0 UV SRT (e.g. material 2 `ScaleY=2048`, `VMultiplier=0.5`,
  `VOffset=0.2751`). Whichever generator ran first changed the cached static addressing, and the
  second generator started from that animated transform.
- Fix: `CopyAddressing` in `DqixModelResources` now deep-copies `Addressing` both when storing a
  binding snapshot and when hydrating one from the cache, so callers always own an isolated copy.
  This is a small edit in Agent 2's `DqixModelResources.cs`; it is listed for Agent 2 review below.
- After the fix the same native-first measurement gives `et0401 diff=0 max=0` and the cached
  converter-first/first-render equivalence holds. The native pose is the faithful one: both paths
  agree when started from fresh addressing, the pose choice is identical, and only the mutated
  static UV transform on the second cache-hit path caused the difference. No pose rule changed.

No row produced a flat-shaded native render. The measured native success rate is 46/47
(97.9%) on this fixed sample; no 90 to 95 percent target is claimed beyond these numbers.

## Checks

- `scripts/CompileAll2.ps1` exits 0.
- New suite `Test-DqixNativeThumbnailGenerator.ps1`: 52 checks, PASS (rerun after the final identity edit).
- Focused suites run after the cache fix and identity `Clone` restore: names
  `Test-DqixNativeThumbnailGenerator.ps1`, `Test-DqixHelperDrift.ps1`,
  `Test-DqixFileOwnership.ps1`, `Test-DqixTestRegistry.ps1`, `Test-DqixModelThumbnails.ps1`,
  `Test-DqixModelGeometryPreview.ps1`, `Test-DqixResourceIncremental.ps1`,
  `Test-DqixThumbnailTransparency.ps1`, `tests/agent3/Test-DqixThumbnailScheduler.ps1`: all exit 0.
- `Test-DqixModelThumbnails.ps1` first failed on the rebased release test with
  `[DqixThumbnailIdentity] does not contain a method named 'Clone'` (Agent 3's scheduler test used the
  provisional identity's `Clone`). `DqixThumbnailIdentity.Clone` was restored and the suite passes
  with 204 checks.
- Full gate after rebasing onto `f4053b7`
  (`tests/Run-DqixFullGate.ps1 -Log $TEMP/agent1-r2/gate6.log -OutputDir $TEMP/agent1-r2/gate6-out`,
  with `DQIX_COMPILE_CACHE=$TEMP/agent1-r2/cc`):
  `SLICE SUMMARY suites=156 pass=144 fail=0 skip=12 no-code=0`, exit 0. This matches the updated
  pins in `scripts/Test-DqixPublicReadiness.ps1` and `ci/Run-DqixPipeline.ps1` (156 total,
  144 passed, 12 allowlisted skips). The gate run includes `Test-DqixNativeThumbnailGenerator.ps1`,
  `Test-DqixModelThumbnails.ps1`, `Test-DqixHelperDrift.ps1` and
  `tests/agent3/Test-DqixThumbnailScheduler.ps1`, all pass.
- Skipped suites are the 12 allowlisted ones (missing ROM or prepared fixture in this checkout):
  `Test-DqixFontSealedExport.ps1`, `Test-DqixGpcVerifier.ps1`, `Test-DqixMapGeometryContract.ps1`,
  `Test-DqixObg.ps1`, `Test-DqixOptionalFonts.ps1`, `Test-DqixOverlayEvidence.ps1`,
  `Test-DqixPlayerPreviewRealSample.ps1`, `Test-DqixPlayerPreviewWorkspaceInventory.ps1`,
  `Test-DqixPreviewBackground.ps1`, `Test-DqixSymbolNativeAudit.ps1`,
  `Test-DqixTextureCoverage.ps1`, `Test-DqixTextureEvidence.ps1`.
- An earlier gate run without `DQIX_COMPILE_CACHE` produced one failure in
  `Test-DqixMonsterSemanticViews.ps1` (`compiled product assembly was not found` because
  `CompileAll2.ps1` loaded the product in memory); that suite passes when run with the cache
  variable set, and passed in the final gate run above.

## Notes for integration

- Duplicate request/result types for Agent 2: before the rebase, `DqixThumbnailContractProvisional.cs`
  (Agent 3's temporary bridge) defined copies of the identity/generator/request types and
  `DqixThumbnailGenerator.cs` defined its own `DqixThumbnailPriority` and `DqixThumbnailRequest`.
  On this branch the provisional file is deleted and the duplicate priority/request definitions
  are removed from the generator; the single definitions are now `DqixThumbnailPriority`,
  `DqixThumbnailRequest` (`RequestId`, `Context`, `Identity`, `Priority`, `CacheOnly`,
  `Completed: Action<DqixThumbnailResult>`) and `DqixThumbnailResult` in Agent 3's
  `DqixThumbnailScheduler.cs`, plus Agent 1's `DqixThumbnailGenerateResult` returned by
  `IDqixThumbnailGenerator.GenerateMaster(DqixThumbnailRequest, CancellationToken)`.
- Agent 2 cache defect fixed here: `DqixModelResources.CachedBindingSnapshot.Address` was a
  shared mutable `Addressing` reference (store and hydrate); `CopyAddressing` now isolates it.
  This changes `DqixModelResources.cs` (Agent 2's file) by 25 lines; Agent 2 should review and
  regenerate `tests/workbench/helper-port-drift.json` history if their branch also edits it.
- No framing/resize/pose rule changed. Rebase onto `f4053b7` kept Agent 2's `FitDisplay`
  limiting-axis code in `DqixThumbnailCache.cs` and Agent 3's scheduler test untouched. The
  master rule stays 256x256 square, yaw 0.5, pitch 0.15, 90% fit with 5% margin; no native
  picture is corrected toward the old narrow framing. Agent 3's scheduler merge picture change
  (157/160 rows) remains with Agent 3.
- The converter DAE pose difference on `z010b` is a converter defect, not a native regression;
  if converter parity is required later, the converter DAE animation sampler would need to keep
  node rest translation when a translation channel is absent.
