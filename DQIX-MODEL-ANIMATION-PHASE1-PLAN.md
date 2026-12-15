# DQIX model animation — Phase 1 implementation plan

> Historical plan from 2026-10; names and behavior may differ from current code.
> Current release state is in `docs/release/STATUS.md` and `docs/README.md`.

Companion to `DQIX-MODEL-ANIMATION-RESEARCH.md` (evidence and receipts). This document is a
plan, not an implemented change: it specifies exactly what to change in the five model
files (plus tests and documentation) to display **same-container skeletal (NSBCA)
animations** in the embedded software preview, with deterministic captures and the
existing verification discipline preserved.

## Goal (Phase 1)

When a previewed model's source container is one of the 1,741 single-model containers that
also hold NSBCA members (1,925 clips), the viewer:

1. verifies and stages those same-container animation members exactly like the model
   member (SHA256-bound, inventory-bound);
2. converts the model **with** its animations (`--all-animations`) and parses the resulting
   `<library_animations>` / clips;
3. offers clip selection and Play/Pause/Slower/Normal/Faster/Advanced playback using
   CPU per-frame linear-blend skinning in the software preview;
4. captures deterministically (byte-identical for a given time), and
5. labels everything as *same-container pairing, not certified game-time assignment*.

Rest-pose display, static rendering, captures and every existing behavior stay
byte-compatible when no clip is selected.

## Scope table

| Item | Phase 1 decision |
| --- | --- |
| Data | NSBCA only (5,804 occurrences). NSBTA/NSBTP/NSBMA not converted, not shown. |
| Pairing rule | Container holds exactly one BMD0 member **and** that member is this context's model; then attach all of the container's BCA0 members. |
| Coverage | 1,741 containers / 1,925 clips (98.6% of same-container BCA0). Excluded: `s205.chr` (2 models) and `chara_pd.gp2` (1,117 models) — with an explicit provenance note. |
| Converter invocation | `convert "<source.nsbmd>" "<anim-0.nsbca>" … -o out --all-animations` (explicit list, fresh output dir, 20 s bound unchanged). `--all-animations` because the default heuristic (`same animated-object count`) is known to false-negative (hero `cut05nk` receipt). |
| Interpolation | None. Source samples are step-sampled (last sample with time ≤ t). No matrix-lerp semantics are claimed. |
| Playback rate | Timer-driven, 33 ms by default (≈30 updates/s, sprite-tab parity); Slower/Faster = ×0.5 / ×2 of source time. Labeled approximate. |
| Renderer | Software rasterizer only (default path). Legacy WPF debug renderer shows the rest pose; status text says so. |
| Caches | New `Version` constants; cache key covers animation member hashes. Old caches are orphaned by the key change and pruned. |
| Tests | `Test-DqixModelPreview.ps1` line 354 reject flips to accept + malformed rejects; validation harness goes to schema v2 with animated-frame evidence. |

## File-by-file changes

### 1. `DqixModelGeometry.cs` — parse clips, keep skeleton/influence data

`Version` → `"dqix-animated-dae-5-joint-clips-stepped"` (line 45).

New public types (same file, near `DqixModelPart`/`DqixModelMesh`):

```csharp
public sealed class DqixModelJointTrack {
    public int Joint;                 // ordinal into the skin joint list
    public double[] Times;            // seconds, strictly increasing
    public Matrix3D[] Frames;         // row-vector matrices, apicula print order
}
public sealed class DqixModelClip {
    public string Name;               // nitro internal name (animation @name)
    public double Duration;           // max last sample (seconds)
    public List<DqixModelJointTrack> Tracks;
}
```

Additions to `DqixModelMesh`:

```csharp
public List<DqixModelClip> Clips = new List<DqixModelClip>();
public Matrix3D InstanceWorld;        // the world matrix already applied to part positions
public Point3D[] BindPositions;       // raw DAE POSITION array (geometry space)
// skeleton (only when a skin exists; currently discarded):
public int[] JointParent;             // nearest ancestor joint ordinal, or -1
public Matrix3D[] JointRestLocal;     // Local() of each joint node
public Matrix3D[] JointStaticAbove;   // static ancestry above the nearest ancestor joint
public Matrix3D[] JointInverseBind;   // per joint, as validated today
public int[] InfluenceCount;          // per vertex, 1..5 (existing vcount rule)
public int[] InfluenceJoint;          // flattened stride 5
public double[] InfluenceWeight;      // flattened stride 5
```

Parser changes:

- Remove `library_animations` from the reject list (line 224) but keep the other
  features (`morph`, `instance_node`, …) rejected.
- In the skin branch (296–348): keep the existing validations unchanged (they gate the
  dialect), and additionally **store** joint names order, `JointParent`
  (nearest ancestor that is also a joint; validate depth ≤ 512, acyclic by construction),
  `JointRestLocal` = `Local(node)`, `JointStaticAbove` = product of locals of ancestors
  above the nearest ancestor joint (computed with existing `World` walk, then
  `JointRestLocal.Invert()`-corrected: `Above = World(node) × Local(node)⁻¹` in WPF
  row-vector order), `JointInverseBind`, and the per-vertex influences from
  `vcount`/`v` (replacing the current check-only loop; the nonunit-weights rejection at
  line 345 stays).
- Store `BindPositions` (the shared `positions` array) and `InstanceWorld` (`world`) and
  keep the existing world-transformed `part.Positions` exactly as today.
- New `library_animations` validation (strict dialect, apicula-collada only):
  - `<animation id="animN" name="...">`; require the element order/shape apicula writes:
    `<source>` (float_array + accessor), `<sampler>`, `<channel>`;
  - every `<channel>` target must be `#<jointId>/transform` where `<jointId>` resolves to
    a node that is a **skin joint** in the active scene; any other target → reject;
  - `<sampler input=…>` must resolve to a float source with 1..3600 strictly increasing,
    finite, first-sample-0 times; `interpolation` absent or `"LINEAR"` (reject `STEP` etc.);
  - `<sampler output=…>` must be a float source whose accessor has stride 16 and
    `count == times.Length` (array length = count × 16), finite matrices within the
    existing numeric bounds;
  - clip names: non-empty, ≤256 chars, no control characters; duplicates are allowed
    (kept, disambiguated in UI);
  - aggregate bound: Σ (tracks × frames × 16) ≤ 4,000,000 numbers, read as doubles and
    stored as matrices, else reject with "animation sample limit"; existing 500k-per-array
    and 8 MB document limits still apply;
  - animations without a skin, or with zero valid tracks → reject as unsupported dialect
    (apicula only emits joint clips for skinned models).
- The existing `Merge` (in `DqixModelResources.cs`) must also merge/compare `Clips`
  (require identical clip name/frame sets across merged DAEs, else drop animations and
  record it in provenance).

### 2. `DqixModelResources.cs` — index, stage, convert, key, receipt

`Version` → `"dqix-model-cache-4-source-material-srt-animation"` (line 51).

- `Limitations` (line 53) becomes:

  > STATIC/REST DEFAULT with same-container skeletal clips: bind-neutral rest pose,
  > geometric normals, diffuse lighting, two-sided surfaces. Attached clips are
  > same-container evidence (apicula --all-animations), step-sampled at source rate, not
  > certified game-time assignment. No DS lighting/alpha/culling equivalence, pattern/
  > material animation, equipped-player assembly or replacement/export. Nonunit skinning
  > is unavailable.

  (Keep the exact substring `Nonunit skinning is unavailable` — the test at
  `Test-DqixModelPreview.ps1` line 205 asserts it.)
- `BuildIndex` (lines 175–258): while streaming `files.csv` once, also collect a
  `Parent → { BMD0 count, BCA0 members[(Path, SHA256, Bytes, leaf name)] }` map
  (bounded: ≤20,000 containers, ≤128 animation members and ≤32 MB per container).
  After the pass, attach to each context whose model member row matched (by
  `NativeSHA256` **and** `Path` case-insensitively):
  - the container's animations when its BMD0 count == 1 and the matched row is that BMD0;
  - otherwise set `WithheldAnimations` (count) for the provenance note.
  `DqixModelContext` gains `List<AnimationMember> Animations` and `int WithheldAnimations`.
- `Identity(...)` (line 170): append the ordered animation list
  (`\n` + join of `SHA256`+`Name`) so context identity, cache keys and stale-detection
  change whenever a container's animation set changes.
- `DqixModelResult` gains `int AttachedAnimations` and `string AnimationDisposition`
  ("same-container-source-bound: N clips" / "none" / "withheld: container holds N models").
- `Load` (lines 839–960):
  - stage `source.nsbmd` as today; then, for each attached animation member (sorted by
    leaf name ordinal, then SHA): verify file exists, hash, and **byte-verify against the
    inventory** (`ReadBytes` ≤ 4 MB each), copy to `pending\anim-<i>.nsbca`;
  - `ConvertBounded` (705–741): new parameter `IList<string> extraInputs`; arguments
    `convert "source.nsbmd" "anim-0.nsbca" … -o "converted"`, plus `--all-animations`
    when `extraInputs.Count > 0`. Keep: fresh output requirement, 20 s timeout, 64 KB
    log cap, `stdout.log`/`stderr.log`/`conversion.json` receipts, 16 MB output cap;
  - progress text (line 872): "Converting one exact model with N same-container
    animations (--all-animations; 20-second limit)…";
  - cache key (855–856): add `AttachedAnimations` identity (the same ordered hashes used
    in context identity);
  - after parsing DAEs: when `extraInputs.Count > 0`, require **every** parsed mesh to
    carry exactly `extraInputs.Count` clips; otherwise fail as
    `"Unavailable: converter did not attach the staged same-container animations"`;
  - receipt/provenance: add a per-clip list (`name`, frames, duration) and the pairing
    tier line; keep `CacheFiles` shape (anim files live at the cache root; the only
    subdirectory stays `converted`) so `VerifyReceipt` covers them automatically;
  - caps: ≤64 attached members and ≤16 MB total staged animation bytes per context
    (real max: 8 members / 64,228 bytes).
- `Merge` (803–838): combine `Clips` only when all merged meshes agree (same count and
  same per-clip name/frame signature); otherwise keep the first mesh's clips and append
  "animation merge mismatch" to `AnimationDisposition`.

### 3. `DqixModelRaster.cs` — pose helper (no raster changes)

Add one static class; the rasterizer entry point (line 153) is untouched because it
consumes `part.Positions`, which the pose paints in place:

```csharp
public static class DqixModelSkin
{
    // Returns the per-joint sample index used for the clip at time t
    // (last sample with time <= t, clamped to the last sample).
    public static void Pose(DqixModelMesh mesh, int clipIndex, double seconds);
}
```

`Pose` computes, for each joint `j`: `local(t) = track.Frames[k]` (k = step sample) when
the clip animates `j`, else `JointRestLocal[j]`; then `world(j,t)` parent-before-child:
`world = (parent >= 0 ? world(parent,t) : JointStaticAbove[j]) · local(t)`
(`Matrix3D.Append`); skin matrix `S_j = JointInverseBind[j] · world(j,t)` (the same
composition the existing residual check validates at rest); for every vertex
`v' = InstanceWorld · (Σ w · S_j · BindPositions[v])`, written into each part's
`Positions[i]` (parts share the mesh vertex array by construction). At a rest clip this
reproduces today's positions — that equality is an explicit test gate, not an assumption.
Bound everything with the existing `DqixModelResources.Check` style; no I/O, BCL + WPF
geometry only (file contract).

### 4. `DqixModelPreview.cs` — clip UI, playback, deterministic capture

- Layout: one extra auto-size row under the canvas for the animation strip (mirror the
  sprite tab): `Animation` label, clip `ComboBox` (item 0 = "Rest pose (no clip)"),
  `Play`/`Pause`, `Slower`, `Normal`, `Faster`, `Advanced...` toggle, plus an advanced
  panel row with a numeric **source frame** stepper, the sample rate, and the clip info
  line (name, frames, duration, joints sampled). The strip is disabled when
  `CurrentResult.Mesh.Clips.Count == 0`.
- Playback: `Forms.Timer` 33 ms; on tick `time += speed * 0.033`, `time %= Duration`
  (clip loops; a single-frame clip is labeled "still pose"); recompute
  `frame = DqixModelSkin.Pose(...)` only when the quantized frame changes; re-render via
  the existing `RenderSoftwareFrame`. Pause keeps the current pose. `DS screen`/resize
  re-renders the current pose (existing `RelayoutSurface` path).
- Public capture/test surface (deterministic, no UI state):
  - `IReadOnlyList<DqixModelClip> Clips`
  - `bool SelectClip(string name)` / `void ClearClip()`
  - `void PlayAnimation(string name)`, `void PauseAnimation()`, `void ShowAnimationFrame(int frame)`
  - `double AnimationTime`, `int AnimationFrame`, `bool IsAnimating`
  - `string CaptureFrameAt(string fileName, int width, int height, double seconds)` —
    poses at exactly `seconds`, renders at the requested size, saves, then restores the
    current pose/frame state.
- Status/provenance: when clips exist, status reads e.g. "Preview only — N same-container
  clips (step-sampled; approximate rate). Playing 'stand' (frame 12/107)." Provenance adds
  the per-clip table, the staged member hashes, and the exact pairing tier sentence
  ("same-container evidence; not certified game-time assignment"). When the legacy WPF
  renderer is active: "legacy WPF debug renderer shows the rest pose only."
- Dispose (581–595): stop and dispose the new timer; existing state cleared.

### 5. `DqixTextureViewer.cs` — tab text only

- Line 1813: tab text `"3D models (static preview)"` → `"3D models"` (keep
  `Name = "ModelTab"`; `NavigateTo("Models")` mapping unchanged).
- Line 1814 placeholder text updated to mention that same-container skeletal clips play
  in the preview when available and that derived renders are never picks/exports.
- No other change: `OpenModels`, shared search, section state and Suspend/Dispose paths
  already flow through `DqixModelBrowser`.

## Tests

### `Test-DqixModelPreview.ps1`

- Replace the reject at line 354 with an **accept** fixture: a small hand-built animated
  DAE (2-joint skeleton, 2 clips, known matrices) with hand-computed expected posed
  vertex positions after `DqixModelSkin.Pose` (exact coordinates, not screenshots).
- New rejects (same `DaeReject` helper): channel target that is not a skin joint;
  `interpolation="STEP"`; output count ≠ time count; non-increasing first sample ≠ 0;
  >3600 samples; animation library without a skin; animation sample aggregate over limit;
  control characters in clip name.
- Real-model assertions (add one animated representative to the `$representatives` list,
  e.g. `z077a_e3.chr`'s model context — exact pattern chosen from the run's
  `contexts.csv`): `Clips.Count ≥ 1`, non-empty names, `AttachedAnimations` matches;
  `CaptureFrameAt(t0)` twice → byte-identical; `CaptureFrameAt` at a moved frame differs
  from t0 when the clip has motion; `CaptureFrame` (static path) unchanged from the
  pre-change capture for a non-animated representative.
- Cache: reload is a hit with the same clips; tamper an attached `anim-*.nsbca` in the
  cache → "cache changed"; tamper the source animation member file → "changed" rejection;
  rebuild regenerates.
- Update the report `Limitations` string (line 469) and any count claims; keep the
  `Nonunit skinning is unavailable` assertion satisfied by the new text (`z000a` remains
  a rejection — unchanged behavior, same message).

### `Invoke-DqixModelValidation.ps1`

- `SchemaVersion` 1 → 2 (resumes from v1 receipts are intentionally invalidated; the
  invocation key also changes with helper hashes).
- New per-item fields: `Animations`, `Clips`, `AnimationCoverage`
  (`none` | `same-container` | `withheld`), `AnimatedFramePath`, `AnimatedFrameSHA256`,
  `AnimatedFrameDisposition` (`still-clip` | `moved`).
- When `Clips > 0`: capture the first frame and a second frame at `Duration/2` via the new
  `CaptureFrameAt`, store the second PNG next to `<contextId>.png`, and require SHA
  inequality (movement) unless the clip is flagged still.
- Summary counters: `RenderedWithClips`, `AnimatedMovementObserved`; qualification text
  gains "same-container pairing, not certified game-time assignment".
- GIF/export paths and the rest of the harness are unchanged.

## Documentation

- `DQIX-MODEL-ANIMATION-RESEARCH.md`: add nothing (kept as the evidence record); optionally
  append the implemented version strings once Phase 1 lands.
- `DQIX-VIEWER-README.md`:
  - lines 612–616 (current static-approximation statement) — describe rest-by-default,
    same-container clips, step sampling, approximate rate, and that pattern/material
    animation, equipped assembly and replacement/export remain outside;
  - lines 787–789 ("Animated 3D characters/monsters … outside this pass") — narrow the
    exclusion to pattern/material animation, equipped assembly and nonunit-skinning;
  - the 3D models section gains an "Animation" paragraph with the pairing-tier labeling
    and the deterministic-capture note;
  - line 452 is a historical snapshot statement — leave it or mark it as historical.
- `DqixModelResources.Limitations` and the in-app status/provenance strings per §2/§4.

## Addendum: smooth sampling (owner-requested; supersedes "Interpolation: none")

Phase 1 shipped step sampling (`local(t) = Frames[k]`). The owner asked for smooth
motion to better match the DS. Nitro NSBCA stores per-joint **SRT keys** and the
hardware interpolates them; apicula's 60 Hz `LINEAR` samples are a resampling of that
motion, so interpolating between them reconstructs hardware behaviour rather than
approximating it.

Measured on the real animated reference (`z077a_e3`, 18 joints x 107 samples = 1,926
joint frames), not assumed:

- Decomposition reading: **row-scaled** `A = diag(s)·R` wins (max `|R·Rᵀ − I| =
  2.63e-4`, `det(R) ∈ [0.99999997, 1.0]`) over column-scaled (`1.34e-1`, `det` down to
  `0.9904`). The residual is the fixed-point quantisation of the stored rotation, not
  the reading.
- The defect being fixed: stepped sampling jumps **87.58** at a key boundary against
  **0** mid-key (ratio infinite); smooth gives **61.37** vs **52.16** (ratio **1.18**).
- Authored keys stay bit-exact (**0** delta): the stored frame is used verbatim, and
  smooth vs step agree exactly at every key.

Scope: display-side only (`DqixModelRaster.cs` plus an Advanced-panel toggle). No
cache, receipt or `Version` change. Smooth is the default; the stepped path remains for
comparison. A per-joint fallback steps any frame not decomposable as a reflection-free
SRT (zero row norm, `det < 0`, non-finite) instead of emitting a fitted result.

Gate 1 is unchanged and now covers both modes: the hand-built fixture asserts exact
coordinates (smooth at `t=0.5` gives `5`; stepped gives `0`).

**Post-implementation correction.** The first smooth build shipped a defect: `ToQuaternion` read the
vector part with column-vector signs, but the parser transposes the DAE matrix, so it returned the
conjugate and `Slerp` returned `R(u)^T`. Joints rotated the wrong way — worst key discontinuity
**104.28** units, and the mid-key pose sat **78** units from both of its keys that were only **9.4**
apart. Corrected by matching the sign convention; the same measurements are now **0.0096** and
"between its keys" (**4.70 / 4.67**). A rotating-fixture regression test was added, because the
original translating-only fixture cannot observe a transposed rotation. A residual
`~0.007`-pixel orthogonalisation difference from the source's fixed-point quantisation is documented,
not removed.

## Acceptance gates (all must hold)

1. Parser: fixture coordinates exactly match hand computation; every new malformed case
   rejects; `z000a` still rejects with `nonunit skin weights`.
2. Static regression: for a model without clips, captured PNGs are byte-identical to the
   pre-change captures for the same inputs and camera; all existing assertions pass
   (counts updated only where the report string changed).
3. Animated sample: clips discovered, playback moves pixels, `CaptureFrameAt` is
   byte-deterministic, cache hit preserves clips, both tamper tests reject.
4. `Invoke-DqixModelValidation.ps1` completes with schema v2 on a context CSV containing
   at least one animated and one non-animated context (`AnimationCoverage` correct;
   `moved` observed for the animated one).
5. No new cache/receipt shape violations (single `converted` subdirectory; file/byte caps);
   no native asset, export, or library catalog change.
6. `Legacy WPF renderer + clip` path renders rest pose and says so (no crash).

## Out of scope (follow-on phases)

- **Phase 2**: cross-container attachment (`--all-animations` over libraries, e.g. hero
  attack clips) behind an explicit opt-in control, labeled tentative.
- **Phase 3**: same-container NSBTA/NSBTP playback (683 + 46 containers, verified above) —
  texture SRT per frame and pattern frame swap in the software preview.
- **Phase 4**: `.bcfg` decode (authoritative pairing/timing), NSBMA decode, GLB
  `EXT_property_animation` path, nonunit skinning.

## Risks / rollback

- Both `Version` constants change → old model caches are orphaned (pruned by the existing
  `Prune()`); tests rebuild in fresh `run_*` directories. Rollback is reverting the two
  constants and the code (no data migration exists or is needed).
- Code-size growth is bounded to the five files plus tests/docs; no new runtime
  dependency, no new tool, converter SHA unchanged.
- Converter command lines grow by ~40×80 bytes worst case — far below any shell bound,
  and `ConvertBounded` already writes stdout/stderr/conversion receipts.
