# Model-load timing on the real prepared workspace (2027-01-01)

Branch: `work/agent4-model-timing-2027-01-01` (off `1a942f8d`, plus cherry-picked synthetic
workspace commits `9360ec3` and `66c7943` from the prior piece).

No product source (`src/`) was changed. The pieces added are the offscreen timing probe, the
PowerShell harness, its ROM-free gate test, a registry entry, this document, and a small synthetic
workspace fixture change (distinct `synthB` model bytes, see Defects and fixture notes).

## What was run

The harness drives the real `MainWindow`, `MainWindowViewModel`, `MonsterWorkflowNativeHost`,
`ModelViewport` and `TextureInspectorPanel` in a real Avalonia process, offscreen at
`Position=(-6000,-6000)`, size 900 x 566.67, with `Window.Show()` and the real `MainWindow.OnOpened`
startup path. No visible window is shown. It uses the existing prepared workspace from the prior
acceptance work; nothing was prepared and no ROM was read:

`J:\dqix-acceptance-dc9f30c-2026-12-31\fresh\workspace\a5bbe96f69256d97\b-251d452f2153`

Commands:

```powershell
# Real workspace measurement (writes plan.json, build.log, probe.log, report.json, flow log)
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Measure-DqixModelTiming.ps1 `
  -Mode real -Workspace "J:\dqix-acceptance-dc9f30c-2026-12-31\fresh\workspace\a5bbe96f69256d97\b-251d452f2153" `
  -OutputDirectory "J:\dqix-model-timing-2027-01-01\real-run"

# ROM-free synthetic workspace gate/self-check
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\agent4\Test-DqixModelTiming.ps1
```

The probe is `tests/agent4/DqixModelTimingProbe` (Release build forced with `#if DEBUG` error).
The driver is `scripts/Measure-DqixModelTiming.ps1`. It builds the probe in Release, writes
`build.log`, runs it with `dotnet run --no-build --no-launch-profile`, and writes the logs/report
under `-OutputDirectory`.

## Metric definitions

All timestamps are `Stopwatch` readings polled every 2 ms on the UI thread with
`Application.DoEvents()` (no GPU sync or frame compositor wait is added).

- **Selection-to-thumbnail visible**: clock starts immediately before
  `viewModel.UpdateSelectionAsync(item, new[]{item})`; stops at the first poll where the target item
  has `HasThumbnail` and a visible visual-tree `Image` bound to that item with a non-null source and
  non-zero bounds. Caveat: in this run every target catalog thumbnail was already visible before
  selection (`thumbnailHadBitmapBeforeSelection=true` and `thumbnailVisibleBeforeSelection=true`
  for all 40 measurements); the number is therefore the selection update time until that visible
  thumbnail is confirmed, not a thumbnail decode/generation cost. The probe still records thumbnail
  bitmap availability because the workspace's thumbnail cache started empty and fills during app
  open/list.
- **Selection-to-first valid live 3D frame**: stops at the first poll where the host's
  `SelectedModelCode` equals the target's expected model code, the viewport backend is `GPU` (not
  pending/unavailable), the reason is a presented animated-model preview, `RenderedPartCount > 0`,
  and the viewport is visible with non-zero bounds. It requires the real GPU frame reported by the
  app, not just the mesh load.
- **Selection-to-texture-panel-texture**: the app is on the Textures tab (switched once after the
  initial warm-up model). Stops at the first poll where the panel is visible and settled (counts
  text is no longer "Inspecting verified model texture bindings"), `SelectedTexture` is non-null,
  a different object from before the selection, and the selected texture has a non-empty `Name`
  and `Identity`. Time to the panel's explicit settled unavailable state is recorded separately
  when the plan does not require a texture (synthetic fixture only).
- **Open-to-first-frame**: starts before `AppBuilder.SetupWithoutStarting()`, includes `MainWindow`
  construction/`Show()`, `MainWindowViewModel.InitializeAsync()`, `StartupService.Open`, model-index
  open/build, initial selection `monster:0004` (dracky, z007a), model load and first valid GPU frame.
  `viewModelReadyMs` and `appSetupMs` are recorded separately.

Cold/warm: the workspace started with no `Cache/ModelIndex`, no `VIEWER_USER_DATA/model-cache`, and
an empty `VIEWER_USER_DATA/thumbnail-master-v1`. The probe warms the UI with `monster:0004` in
Preview, switches to Textures, then runs a cold pass over all 20 targets and a warm pass over the
same 20 targets in order. `cacheHit` is the model browser's own model-cache result flag: all 20
cold selections were misses and all 20 warm selections were hits. "Cold" here means first time for
that model in this process/workspace run, not a machine reboot; the model index was built during
open.

## Models measured (5 per class, 20 total)

Joint counts are the Apicula DAE joint counts surveyed before this run and confirmed by the report's
mesh joint counts. Ids and codes were resolved against the real workspace semantic index.

| Class | Entity id | Name | Model code | Joints | Why chosen |
|---|---|---|---:|---:|---|
| small | monster:0001 | slime | z000a | 5 | smallest classic rig |
| small | monster:0002 | she-slime | z000b | 5 | same small class |
| small | monster:0003 | metal slime | z000c | 5 | same small class |
| small | monster:0116 | rockbomb | z006a | 6 | small non-slime rig |
| small | monster:0179 | king slime | z012a | 8 | upper end of small class |
| mid | monster:0007 | firespirit | z011a | 17 | mid rig used by earlier offscreen work |
| mid | monster:0127 | admirer | z045b | 13 | lower end of mid class |
| mid | monster:0263 | abyss diver | z084b | 17 | mid rig used by texture-inspector probe |
| mid | monster:0307 | Tyrantula | b010a | 18 | upper end of mid class |
| mid | monster:0308 | Grand Lizzier | b011a | 17 | story-boss mid rig |
| large | monster:0301 | Wight Knight | b004a | 28 | large rig (>= 24 joints) |
| large | monster:0302 | Morag | b005a | 26 | large rig |
| large | monster:0310 | Dreadmaster | b013a | 25 | large rig |
| large | monster:0317 | King Godwyn | b020a | 27 | large rig |
| large | monster:0320 | Corvus | b023a | 27 | large rig |
| shared-variant | monster:0614 | Psaro | b104a | 19 | shares exact body model member with base monster:0504 |
| shared-variant | monster:0769 | Nokturnus | b112a | 21 | shares exact body model member with base monster:0514 |
| shared-variant | monster:0654 | Rhapthorne | b111a | 17 | shares exact body model member with base monster:0513 |
| shared-variant | monster:0621 | Estark | b105a | 21 | shares exact body model member with base monster:0505 |
| shared-variant | monster:0602 | Malroth | b101a | 24 | shares exact body model member with base monster:0501 |

Shared variants: each target and its base entity both record the same verified body model path in
the semantic index, for example
`UNPACKED/data/data/pack_lv5/enemy.gp2!b104a.mon!b104a.cchr!b104a.nsbmd`, and both display the
same name. These target entities reuse the base model's resources through that shared member path
while having distinct entity ids (for example `monster:0614` and `monster:0504`).

## Environment and run conditions

From `J:\dqix-model-timing-2027-01-01\real-run\report.json`:

- Machine `JAY`, Windows 11 Home 10.0.26300, x64.
- CPU Intel Core i7-9750H @ 2.60 GHz, 12 logical processors, 17,009,004,544 bytes RAM.
- Video adapters reported by CIM: NVIDIA GeForce RTX 2060 (driver 32.0.15.9159), Intel(R) UHD
  Graphics 630 (driver 31.0.101.2121), and Virtual Desktop Monitor (virtual adapter). The report's
  headline `gpuName` is the physical NVIDIA adapter. The offscreen OpenGL context's adapter was not
  logged by the app, so this does not prove which adapter rendered the frames.
- .NET SDK 10.0.405, .NET runtime 10.0.16, build configuration Release.
- Git commit `66c79432df85a361bd052c9f7a0cd89a07cf8a7b` on branch
  `work/agent4-model-timing-2027-01-01` with uncommitted timing changes applied.
- Run timestamps: started 2027-01-01T08:36:20Z, finished 2027-01-01T08:39:50Z (one run).
- Poll interval 2 ms, app setup 2933.5 ms.
- Cache before: no model-index cache, no model-cache, thumbnail cache directory present but empty.
  Cache after: 1 model-index file, 327 model-cache files, 203 thumbnail files.
- The machine is a normal shared desktop, not an isolated benchmark machine; timings were noisy
  (outliers up to several seconds). No pinning, priority change, or idle-desktop guarantee was used.

## Results (single run, n = 5 per class per pass)

All values are milliseconds, median (min-max). `thumb` = selection-to-thumbnail visible; `frame` =
selection-to-first valid live GPU frame; `texture` = selection-to-texture-panel-texture. Full
per-selection values, cache flags, names, texture identities and memory snapshots are in
`real-run/report.json`.

| Class | Pass | n | Joints (median) | Thumb median (min-max) | First frame median (min-max) | Texture median (min-max) |
|---|---|---:|---:|---:|---:|---:|
| small | cold | 5 | 5 | 310.876 (276.273-491.568) | 1193.326 (1093.908-1415.845) | 534.358 (406.117-694.308) |
| small | warm | 5 | 5 | 366.431 (323.896-1912.886) | 1178.469 (945.498-2482.846) | 610.824 (425.469-2020.878) |
| mid | cold | 5 | 17 | 367.957 (250.397-432.930) | 1939.678 (1457.759-4010.669) | 617.804 (398.839-784.634) |
| mid | warm | 5 | 17 | 243.333 (232.886-416.097) | 999.638 (666.229-2119.238) | 363.826 (319.131-566.712) |
| large | cold | 5 | 27 | 386.776 (342.678-631.009) | 1597.228 (1582.971-2577.714) | 639.503 (535.993-934.951) |
| large | warm | 5 | 27 | 333.133 (307.467-1110.106) | 1416.603 (1034.205-2141.173) | 634.560 (497.288-2141.173) |
| shared-variant | cold | 5 | 21 | 524.927 (333.597-1406.724) | 1973.565 (1801.097-4479.498) | 1017.801 (542.936-1579.913) |
| shared-variant | warm | 5 | 21 | 382.663 (258.888-533.825) | 2053.661 (1253.630-2694.776) | 1253.630 (709.971-2847.454) |

Open-to-first-frame (one sample, cold): **130,849.494 ms** (130.85 s), view-model ready
47,024.861 ms, app setup 2,933.524 ms. Initial model dracky `monster:0004` z007a rendered on GPU
with 130 triangles, 2 parts, 9 joints, 2 textures, 4 attached animations and 4 clips; cache miss;
no index-ready recovery used.

Integrity of the run: 40/40 selections succeeded (`selectionFailures=0`, no failed targets), all 40
texture outcomes were `texture` with a non-empty selected texture name, 0/20 cold selections were
model-cache hits, and 20/20 warm selections were model-cache hits.

## Memory and process handles

Measured in the probe process with `Process.GetCurrentProcess()` and
`GC.GetTotalMemory(false)` at five points. These are snapshots, not a leak test.

| Snapshot | Working set MB | Private MB | Managed heap MB | Handles | Threads |
|---|---:|---:|---:|---:|---:|
| before app setup | 30.7 | 8.7 | 1.2 | 247 | 8 |
| after open/first frame | 953.5 | 921.5 | 550.1 | 975 | 70 |
| after 40 selections | 1006.0 | 967.4 | 595.5 | 970 | 63 |
| after window close | 969.0 | 929.2 | 604.7 | 959 | 60 |
| after close + GC | 945.0 | 905.2 | 475.3 | 932 | 60 |

Handles rose from 247 before setup to 932 after close and GC; managed heap fell from 604.7 MB to
475.3 MB after GC but stayed far above the 1.2 MB start. Memory was measurable, but one run with
workspace caches cannot prove or rule out a leak: it shows retained caches/static data and handles
that do not return to baseline immediately. A repeated open/close or repeated selection cycle over
many iterations would be needed to test a leak rate.

## Defects and fixture notes

### 1. Warm saved model-index cache can drop the index-ready notification

Product code (not changed): `DqixModelBrowser.StartIndex` posts index completion through
`Ui`/`BeginInvoke` and the model host reacts to `IndexReadyChanged`. With an existing saved
`Cache/ModelIndex/*.idx`, `MonsterWorkflowNativeHost.SelectMonsterEntity` can run while
`IndexReady` is still false (`rendererIndexReady=False` in the flow log), so no context resolution
or frame starts even though the browser later reports index ready.

Evidence from a warm-cache synthetic rerun (`J:\dqix-model-timing-2027-01-01\defects\`):

- `synth-test4-mainwindow-flow.log`: `monster-selection id=monster:9002 ... rendererIndexReady=False`
  with no following `monster-context-resolution`; `synth-test4-report.json` timed out with
  `selected=monster:9002;code=synthB;parts=0;backend=pending;reason=Waiting for the selected
  verified model frame.;indexReady=True;indexFailed=False;busy=False;browserError=`.
- `synth-test5-report.json`: probe recovery re-sent the selection at 18,366 ms after detecting the
  same condition (`indexReadyRaceRecoveryUsed=true`), confirming the recovery workaround. The
  synthetic warm fixture then hit a separate ambiguity noted below.
- The probe's measured real run started cold (`cacheBefore` absent) and did not hit this race;
  `indexReadyRaceRecoveryUsed=false`. The probe keeps the recovery as a diagnostic fallback only.

### 2. Ambiguous matching when two renderer contexts have the same native model hash

`MonsterWorkflowNativeHost.SelectVerifiedBodyModel` refuses when more than one context matches by
expected path/hash (`matches=2`; "Verified body model has multiple renderer contexts; no model was
guessed."). The original synthetic workspace gave `synthA.nsbmd` and `synthB.nsbmd` identical bytes,
so selecting `monster:9002`/`monster:9001` on a warm cached index could produce two matching
contexts. For this piece the synthetic generator was changed (test fixture only, no product source)
so `synthB.nsbmd` has MDL0 info-block name `cube` and a distinct SHA-256 while keeping the same one
part/two triangles/one joint/one texture/one clip; the prior synthetic gate's hash assertion was
updated to the distinct expected hashes. The real workspace targets all resolved to one context
(`matches=1` in the flow log).

### 3. Synthetic texture panel limitation (fixture, not a product defect)

Synthetic models are loose files (`UNPACKED/synthetic/<code>.nsbmd`) with no package member `!`
chain. `DqixTextureInspector` requires a package member path (`Model source must include a package
member path.`), so the synthetic panel settles as explicitly unavailable rather than showing a
texture. The synthetic gate asserts that settled unavailable state; real measurements above all
showed real textures. No product source was changed to work around this.

## ROM-free synthetic gate self-check

`tests/agent4/Test-DqixModelTiming.ps1` (registry `Gate: true`, `Classification: rom-free`) creates
a fresh synthetic workspace with `scripts/New-DqixSyntheticWorkspace.ps1`, starts with caches
absent, runs `Measure-DqixModelTiming.ps1 -Mode synthetic` in Release, and checks 60 assertions:
cold/warm selection of `monster:9001` (`synthA`) after open on `monster:9002` (`synthB`), visible
thumbnail, GPU frame (2 triangles, 1 part, 1 joint, 1 texture, 1 clip), texture panel explicit
settled unavailable, summary medians/counts, cache transition, memory/handle snapshots, and no
failures. Last run: 60 PASS, 34.1 s (`J:\dqix-model-timing-2027-01-01\gate.log`).

## What these numbers do not prove

- They do not prove interactive perceived latency on a visible window or a typical warm reopen:
  this was an offscreen probe with 2 ms polling, `Application.DoEvents()`, a single 900 x 566.67
  window, and one run on a shared desktop with noisy outliers. Open-to-first-frame has one sample
  and includes first-time model-index build and cache creation.
- They do not prove which physical GPU adapter the OpenGL context used (NVIDIA and Intel adapters
  are present; the report selects NVIDIA as the headline adapter only by CIM ordering).
- Selection-to-thumbnail-visible is not thumbnail generation: all target thumbnails were already
  in the list before selection; the number reflects selection update time until the already-visible
  thumbnail is confirmed.
- The warm pass is warm in the same process and workspace cache, not a cold app restart; the cold
  pass is the first selection per target in that process after app open.
- Single-run medians/ranges describe this machine and run, not an SLA or a universal rig 
  scaling law: the class ranges overlap and outliers dominate some maxima.
- Memory and handle snapshots are single-run observations; they do not prove or rule out a leak.
- The synthetic gate proves harness mechanics and the ROM-free synthetic fixture path only; it
  cannot exercise real package-member textures, real rig variety, or the warm-index race unless a
  warm cached synthetic rerun is deliberately repeated.

## What is needed for stronger answers

- Repeated runs on an idle, controlled machine (or several runs) with and without warm process
  caches, and separate open-to-first-frame timing for cold workspace index vs warm index.
- A probe path that measures thumbnail decode/generation when the thumbnail is not yet available,
  or a pre-selection clear/eviction, if thumbnail generation latency is the target question.
- Fixing the dropped index-ready callback in product code (reported here, not changed) and adding
  a warm-cache real-workspace run to verify it.
- A multi-cycle open/close and selection loop with GC and handle tracking to assess leaks, rather
  than single snapshots.
