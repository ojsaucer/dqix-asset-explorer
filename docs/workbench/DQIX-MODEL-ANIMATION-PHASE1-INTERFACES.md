# DQIX model animation — Phase 1 frozen interfaces

> Historical design record from 2026-10; it is not current release state. See
> `docs/README.md` and `docs/release/STATUS.md`.

**Status: FROZEN.** This document is authoritative for **names, signatures, field sets and exact
message strings**. `DQIX-MODEL-ANIMATION-PHASE1-PLAN.md` remains authoritative for rationale,
scope and acceptance gates. `DQIX-MODEL-ANIMATION-RESEARCH.md` holds the evidence receipts.

If this contract and the plan disagree on a name or a string, **this document wins**. If a verified
fact in the code contradicts this document, stop and report the conflict instead of guessing.

## 0. Rules for every implementer

- Edit **only** the one file you are assigned. Do not touch any other file.
- Do not attempt to compile: the five model files are compiled together by `Add-Type` at
  integration, and the other four files may not have been updated yet. A file that cannot yet
  compile on its own is expected.
- Follow the surrounding code exactly: same brace style, 4-space indent, `Check(condition, "message")`
  style bounds, no LINQ where the file does not already use LINQ, no new dependencies beyond the
  `using` list already present in the file.
- Only verified facts. Never invent a bound, a default or a fallback. If something is unknown,
  reject it explicitly with a message listed here.
- Do not run git commands.
- Re-read your own diff at the end against the checklist at the bottom of your section.

## 1. Shared facts (verified, do not re-derive)

### 1.1 WPF matrix convention used throughout

`System.Windows.Media.Media3D.Matrix3D` is row-vector: a point transforms as `p' = p · M`.
`m.Append(n)` mutates `m` to `m · n` (apply `m` first, then `n`).
Therefore the existing helper `World(node)` produces, for a joint node,
`World(j) = L_j · L_parent · … · L_root` (`L` = the node's `<matrix>` local), i.e. child local first.

### 1.2 Collada dialect emitted by the pinned apicula build (`--all-animations`)

Read the real reference file before coding: `%TEMP%\opencode\z077a_e3\outdir\z077a_e3.dae`
(411 KB, under the local user's `%TEMP%` directory). Verified shape:

- One `<animation id="animN-jointM">` **per joint per clip**.
- Exactly five children, in this order:
  1. `<source>` time values — `<float_array>` of `F` numbers, `F-1` intervals at 60 Hz, first `0`.
  2. `<source>` matrices — `<float_array>` of `F × 16` numbers, `accessor … stride="16"`.
  3. `<source>` interpolation — `<Name_array count="F">` whose every token is `LINEAR`.
  4. `<sampler>` with exactly three `<input>`: semantics `INPUT`, `OUTPUT`, `INTERPOLATION`
     in that order, each `source="#…"`. No `interpolation` attribute is written.
  5. `<channel source="#animN-jointM-sampler" target="jointN/transform"/>`
     — note: **no leading `#`** in `target`, and the `/transform` suffix.
- `<library_animation_clips>` holds `<animation_clip id="anim0" name="skill2" end="1.7666…">`
  with one `<instance_animation url="#animN-jointM"/>` per joint of that clip.
- Matrix numbers are written row-major into 16 floats: translation lands at indices 3, 7, 11,
  which is exactly what the existing `Matrix(d, bindValidation)` helper already assumes.
- The model instance node (`id="node" name="<model>"`) is a sibling of the joint nodes and carries
  an identity (or absent) matrix; joint nodes are nested directly under `visual_scene`.

### 1.3 Message-string contract

Any rejection that the test suite matches with the bare pattern `Unsupported COLLADA feature` must
begin with exactly that phrase. Never reword those. Every other string below is matched by pattern
too, so keep the quoted fragment intact even if you extend the message with counts.

## 2. `DqixModelGeometry.cs` (implementer 1)

### 2.1 Change the version constant

`DqixModelGeometry.Version` becomes exactly:

```
"dqix-animated-dae-5-joint-clips-stepped"
```

### 2.2 New public types (place near `DqixModelPart` / `DqixModelMesh`)

```csharp
public sealed class DqixModelJointTrack
{
    public int Joint;              // joint ordinal, unique within its clip
    public double[] Times;         // strictly increasing, Times[0] == 0
    public Matrix3D[] Frames;      // Frames.Length == Times.Length, step samples
}

public sealed class DqixModelClip
{
    public string Name;            // from <animation_clip name="…">
    public double Duration;        // max over tracks of Times[Times.Length - 1]
    public List<DqixModelJointTrack> Tracks = new List<DqixModelJointTrack>();
}
```

Do **not** add `Frames`, `SampleRate` or any other convenience field to these two types.
Derived values are computed by `DqixModelSkin` (section 3) so there is one implementation.

### 2.3 `DqixModelMesh` additions (exact field names)

```csharp
public List<DqixModelClip> Clips = new List<DqixModelClip>();
public Matrix3D InstanceWorld;
public Point3D[] BindPositions;
public int[] JointParent;
public Matrix3D[] JointRestLocal;
public Matrix3D[] JointStaticAbove;
public Matrix3D[] JointInverseBind;
public int[] InfluenceCount;
public int[] InfluenceJoint;
public double[] InfluenceWeight;
```

### 2.4 Invariants other files depend on

These are the contract; three other files are written against them.

- `InstanceWorld` is set for **every** mesh (skinned or not): the existing `world` value at the
  point the instance geometry is placed.
- `BindPositions` is the raw `<skin>` POSITION array (unposed, before `InstanceWorld`).
- `part.Positions` keeps **today's** values exactly (world-transformed). No change to that path.
- `InfluenceCount == null` **iff** there is no `<skin>`. This null-ness is the only "is this mesh
  poseable" signal other files use.
- For a skinned mesh, all of `BindPositions`, `JointParent`, `JointRestLocal`, `JointStaticAbove`,
  `JointInverseBind`, `InfluenceCount`, `InfluenceJoint`, `InfluenceWeight` are non-null and:
  - the four joint arrays all have the same length `J` (= joint count);
  - `InfluenceCount.Length == BindPositions.Length`;
  - `InfluenceCount[v] ∈ 1..5`; `InfluenceJoint`/`InfluenceWeight` are flat arrays of length
    `Count.Length * 5`; slot `v*5+i` for `i < InfluenceCount[v]` is the influence; the weights for
    vertex `v` sum to exactly `1.0` (same check as today);
  - `JointParent[j]` is the ordinal of the nearest ancestor **joint** node, or `-1` for a root
    joint. The resulting graph is acyclic (parent is a strict tree ancestor).
  - `JointRestLocal[j]` is `Local(jointNode_j, bindValidation: true)`;
  - `JointStaticAbove[j]` is `JointRestLocal[j]⁻¹ · World(jointNode_j)`, i.e. the product of all
    ancestor locals (joint and non-joint) above the joint. In WPF order:
    `var above = JointRestLocal[j]; above.Invert(); above.Append(worldOfJoint);`
    (Inverse applied **first**, then append. This is `L⁻¹·W`, not `W·L⁻¹`.)
  - `JointInverseBind[j]` is the inverse bind matrix as written.
- `Clips` may be empty. When non-empty: every clip has `Tracks.Count >= 1`, `Duration >= 0`
  (`Duration == 0` is legal for a single-sample clip — that is a valid still pose, **not** an
  error, so do not add a `Duration > 0` check), and per track
  `Times.Length == Frames.Length >= 1`, `Times[0] == 0`, strictly increasing, `Joint` in
  `0..J-1` and unique within the clip. Frames are read with the existing `Matrix(d, true)`, i.e.
  the same matrix dialect the bind matrices use (apicula writes both from one code path).

### 2.5 Parser changes

**(a) Generic attribute scan.** In the recursive scan that currently calls `Ref(...)` for attributes
named `url`, `source`, `target`: **skip the `target` attribute of `<channel>` elements**. Rationale
below. `url` on `<instance_animation>` and `source` on `<channel>`/`<input>` are still scanned.

**(b) Feature reject list.** Remove `"library_animations"` from the bounded
`Unsupported COLLADA feature` reject list. Leave every other entry untouched. Do **not** add
`library_animation_clips` to that list — it is now parsed.

**(c) Skin block.** Keep every existing check and message. Additionally:

- Hoist the joint-name array and joint nodes so the animation section can see them.
- Build `JointRestLocal`, `JointInverseBind`, `JointParent`, `JointStaticAbove` as described.
- Validate ancestry depth with `Check(++depth <= 512, "COLLADA joint ancestry depth limit.")`.
- Reject a node used as two joints in one `<skin>` (ambiguous ordinal), message
  `"Ambiguous duplicate skin joint."`.
- Replace the influence **check-only** loop with a loop that also **fills** `InfluenceCount`,
  `InfluenceJoint`, `InfluenceWeight`. Preserve the existing messages verbatim:
  `"Skin counts mismatch."`, `"Skin influence limit."`, `"Skin index bounds."`,
  `"Unsupported: nonunit skin weights. …"`, `"Trailing skin indices."`.
  The unit-weight test stays **exact equality** with `1.0`.

**(d) Instance/geometry block.** Record `result.InstanceWorld = world;` where `world` is computed,
and fill `BindPositions` from the shared `positions` array for every mesh.

**(e) Animation section** (after the skin/geometry block, before `return`). New logic:

```
animationLibraries = all <library_animations> elements
clipsLibraries     = all <library_animation_clips> elements

Check(count(animationLibraries) <= 1, "Unsupported COLLADA feature: duplicate animation libraries.")
Check(count(clipsLibraries)     <= 1, "Unsupported COLLADA feature: duplicate animation-clip libraries.")
if none(animationLibraries):
    Check(none(clipsLibraries), "Unsupported COLLADA feature: animation clips without animations.")
    -> no clips; done
Check(skin present, "Unsupported COLLADA feature: animations require a skinned model.")
Check(one(clipsLibraries), "Unsupported COLLADA feature: animations without clips.")
```

Then, for the single `<library_animations>`:

- Every child must be `<animation>`: else `"Unsupported animation library child: " + LocalName`.
- It must contain at least one `<animation>`: else
  `"Unsupported COLLADA feature: empty animation library."`.
- Parse each `<animation>`; accumulate `aggregate += 16L * samples` and
  `Check(aggregate <= 4000000, "animation sample limit")`.
- Parse the single `<library_animation_clips>`: every child must be `<animation_clip>` else
  `"Unsupported animation-clip library child: " + LocalName`.

Per `<animation>`:

- children exactly 5 in the order source, source, source, sampler, channel:
  else `"Unsupported animation element shape."`.
- sampler `<input>` count exactly 3 with semantics `INPUT`, `OUTPUT`, `INTERPOLATION` in order:
  else `"Unsupported animation sampler inputs."` / `"Unsupported animation sampler semantics."`.
- no `<input>` may carry an `interpolation` attribute other than `LINEAR`:
  else `"Unsupported animation interpolation."`.
- time source: float_array, stride 1; `1 <= samples <= 3600` else
  `"Unsupported animation sample count."`; first value exactly `0`, strictly increasing, else
  `"Animation times must be strictly increasing from zero."`.
- output source: float_array, stride 16; `samples * 16 == numbers.Length` else
  `"Animation output count mismatch."`; each frame via the existing `Matrix(d, true)`.
- interpolation source: `<Name_array count="samples">` with `samples` tokens, all `LINEAR`:
  else `"Unsupported animation interpolation markers."`.
- channel target (strip one optional leading `#`): must be `<jointId>/transform` with exactly one
  `/`, and `<jointId>` must resolve to a node that is a joint of this `<skin>`:
  - malformed → `"Unsupported animation channel target."`
  - resolves to a non-joint / unknown node →
    `"Animation channel target is not a skin joint in the active scene."`
- channel `source` must resolve to this animation's `<sampler>` element:
  else `"Animation channel does not reference its sampler."`.
- Record the animation by its `id` with `{times, frames, joint ordinal}`.

Per `<animation_clip>`:

- name: non-empty, ≤ 256 chars, no character `< ' '` and not `(char)127`:
  else `"Invalid animation clip name."`.
- children: only `<instance_animation>`, at least one: else `"Unsupported animation clip shape."`.
- every `url` must resolve to a parsed `<animation>`: else `"Unresolved animation reference."`.
- an animation may be referenced by **exactly one** clip: else
  `"Animation referenced by more than one clip."`.
- a joint may appear at most once in a clip: else `"Duplicate joint track in one clip."`.
- `end` attribute, if present, must be a finite `>= 0` number within `1e-3` of the maximum track
  time: else `"Invalid animation clip end."` / `"Animation clip end disagrees with its tracks."`.
- Build `DqixModelClip { Name, Duration = max track last time, Tracks }`.
- After all clips: every parsed animation was referenced, else
  `"Unsupported COLLADA feature: unreferenced animations."`.

Note the deliberate consequence: appending a second `<library_animations/>` to an already-animated
DAE must fail with the **duplicate animation libraries** message (which begins with the required
phrase). This is a live test assertion — keep that check first.

### 2.6 Checklist for implementer 1

- [ ] Version string exact.
- [ ] `DqixModelClip.Tracks` is `List<DqixModelJointTrack>`.
- [ ] No convenience fields added to the new types.
- [ ] `InfluenceCount == null` exactly when there is no skin.
- [ ] `JointStaticAbove[j] == Local⁻¹ · World`, computed with `Invert()` then `Append()`.
- [ ] Every `Unsupported COLLADA feature` message listed above reproduced verbatim.
- [ ] Existing messages unchanged (nonunit weights, influence limit, trailing indices, …).
- [ ] `part.Positions` path untouched.
- [ ] Channel `target` excluded from the generic `Ref()` scan; all other `url`/`source` still scanned.

## 3. `DqixModelRaster.cs` (implementer 2)

Append one public static class at the end of the file. **This file must keep its stated
dependency contract**: BCL + `System.Drawing` + WPF value types only. Do not reference
`DqixModelResources`. Add a private `static void Check(bool condition, string error)` that throws
`System.IO.InvalidDataException` — same *style* as `DqixModelResources.Check`, not the same method.

```csharp
public static class DqixModelSkin
{
    public static bool Supported(DqixModelMesh mesh);
    public static int Frames(DqixModelClip clip);
    public static double SampleRate(DqixModelClip clip);
    public static void Pose(DqixModelMesh mesh, int clipIndex, double seconds);
}
```

Frozen semantics:

- `Supported(mesh)` ⇔ `mesh != null && mesh.InfluenceCount != null && mesh.BindPositions != null
  && mesh.JointParent != null`. This is the only gate callers need.
- `Frames(clip)` = maximum `Times.Length` over `clip.Tracks`, or `0` when there are no tracks.
- `SampleRate(clip)` = `1.0 / (Times[1] - Times[0])` from the **first** track with `Times.Length >= 2`,
  or `0` when none. (The dialect writes one uniform source rate for all tracks.)
- `Pose(mesh, clipIndex, seconds)`:
  - `Check(Supported(mesh), "Skeletal pose is unavailable for this scene.")`
  - `Check(finite && seconds >= 0, "Animation time bound.")`
  - `clipIndex == -1` means **rest**: every joint uses `JointRestLocal[j]`.
  - `clipIndex >= 0` indexes `mesh.Clips`; out of range is
    `Check(clipIndex < mesh.Clips.Count, "Animation clip ordinal bound.")`.
  - For each track: `k` = the **last** index with `Times[k] <= seconds`, clamped to the final
    sample; `local[track.Joint] = track.Frames[k]`. This is step sampling — **no interpolation**.
  - world matrices parent-before-child, iteratively (no recursion), with a `done[]` guard:
    `world[j] = local[j] · (JointParent[j] >= 0 ? world[JointParent[j]] : JointStaticAbove[j])`
    i.e. `var w = local[j]; w.Append(JointParent[j] >= 0 ? world[JointParent[j]] : JointStaticAbove[j]);`
  - skin matrices: `S[j] = JointInverseBind[j] · world[j]`
    (`S[j] = JointInverseBind[j]; S[j].Append(world[j]);`).
  - per vertex `v`, accumulate `Σ_i weight(i) · (S[joint(i)] · BindPositions[v])` as **doubles**,
    then apply `InstanceWorld` **last** (`mesh.InstanceWorld.Transform(point)`;
    skip the multiply when `InstanceWorld.IsIdentity`). Result must be finite:
    else `Check(false, "Posed geometry exceeds finite coordinate bounds.")`.
  - write the posed points into **every** `part.Positions`, in order (all parts share vertex
    count and ordering): mismatch is `Check(false, "Posed mesh vertex count mismatch.")`.
  - Pose mutates `mesh` in place. Same `(mesh, clipIndex, seconds)` must produce bit-identical
    positions (deterministic: only `+`, `*` on doubles).

Why the rest case is not bit-identical to the static path, and why that is fine: at rest the skin
path evaluates `Σ w · IBM_j · World_j · p`, which the bind residual bounds at `< 2e-4`. Callers
therefore **must not** call `Pose` unless a clip is actually selected (section 4).

### 3.1 Checklist for implementer 2

- [ ] File's dependency comment stays true (no `DqixModelResources` reference).
- [ ] Local `Check`; `InvalidDataException`.
- [ ] `Supported` is exactly the four-part null test.
- [ ] `SampleRate` uses the first track with ≥ 2 samples; returns `0` otherwise.
- [ ] Step sampling picks the **last** `Times[k] <= seconds`; no lerp anywhere.
- [ ] World composition is `local · parent`; root uses `JointStaticAbove`.
- [ ] `InstanceWorld` applied after the weighted sum, skipped when `IsIdentity`.
- [ ] All four public members present with those exact names/signatures.

## 3.2 Smooth (interpolated) pose sampling — ADDENDUM

Stepped sampling was Phase 1's conservative default. It is **not** what the DS does: Nitro NSBCA
stores per-joint SRT keys and the hardware interpolates them, so apicula's 60 Hz `LINEAR` samples are
a resampling of an inherently interpolated motion. Smooth sampling reconstructs that. It is
display-side only: no cache, receipt or `Version` constant changes.

Frozen additions to `DqixModelSkin`:

```csharp
public static void Pose(DqixModelMesh mesh, int clipIndex, double seconds);              // == smooth
public static void Pose(DqixModelMesh mesh, int clipIndex, double seconds, bool smooth);
public static bool Smooth(DqixModelJointTrack track);   // true when interpolation is safe for this track
```

Frozen semantics:

- `Pose(mesh, clip, seconds)` is exactly `Pose(mesh, clip, seconds, true)`. **Smooth is the default.**
- `smooth == false` reproduces the step behavior byte-for-byte: `k` = last index with
  `Times[k] <= seconds`, use `Frames[k]`.
- `smooth == true`: `k` = last index with `Times[k] <= seconds`.
  - If `k` is the final index, or `seconds` equals `Times[k]` exactly, use `Frames[k]` **verbatim**
    (no reconstruct round-trip) so every authored key stays bit-exact.
  - Otherwise `u = (seconds - Times[k]) / (Times[k+1] - Times[k])` and interpolate per joint.
  - If either neighbouring frame is not decomposable, use `Frames[k]` for **that joint only**
    (step fallback); never emit non-finite coordinates and never throw.
- `clipIndex == -1` (rest) ignores the mode.
- Determinism: identical `(mesh, clipIndex, seconds, smooth)` yields bit-identical positions.

**Decomposition — must be derived from the real data, not assumed.** The upper-left 3×3 of a joint
local is a per-axis SRT. Two candidate readings exist for the row-vector convention:
row-scaled (`A = diag(s)·R`) and column-scaled (`A = R·diag(s)`). Implementer 2 must decide which
holds **empirically** with a probe over every joint frame of the real animated DAE
(`%TEMP%\opencode\z077a_e3\outdir\z077a_e3.dae`) by measuring which reading yields an orthogonal `R`
(`R·Rᵀ ≈ I`, `det ≈ +1`); report the maximum orthogonality residual for each candidate. Then:
- `T` = the three offsets; `S` = the three per-axis scales under the verified reading;
- `R` = the rotation; slerp `R` along the **shortest arc**; lerp `T` and `S`;
- rebuild `A' = diag(s')·R'` (or the verified column form) and set the offsets to `T'`.
- Non-decomposable = any row/column norm ≤ 1e-12, `det < 0`, or any non-finite component.

Verification the probe must report: (a) round-trip error `Pose(...,smooth:false)` vs the rebuilt
frame at every authored key — must be `0`; (b) max orthogonality residual of the chosen reading;
(c) the interpolated pose at a non-key time differs from the stepped pose; (d) the per-vertex delta
across a key boundary does not spike relative to mid-key deltas (that spike is the "jumping" being
fixed); (e) a synthetic non-decomposable track falls back to step without throwing.

### 3.2.2 Correctness guards (added after a shipped defect)

The first implementation passed every Phase-1 test and still rendered visibly wrong geometry. Two
measured causes:

1. **Quaternion sign convention.** `ToQuaternion` read the vector part with the textbook
   column-vector signs. Because the parser transposes the DAE matrix (`DqixModelGeometry`), a stored
   3x3 is the *transpose* of that form, so the function returned the conjugate:
   `FromQuaternion(ToQuaternion(R)) == R^T` (measured endpoint error `0.5176`). `Slerp` therefore
   returned `R(u)^T`, rotating every joint the wrong way and diverging from its own endpoints — worst
   discontinuity at an authored key `104.28` units, versus `0.0096` after correcting the sign.
   Fixed in `ToQuaternion`.

2. **Orthogonalisation residual.** Rebuilding through a quaternion forces an exactly orthogonal
   rotation, discarding the source's `~2.6e-4` fixed-point quantisation, so the smooth path differs
   from a stored key by a small constant even when both bracketing keys are *identical* (`5.5e-5` in
   matrix terms; at most `0.0068` units, about `0.007` screen pixels, on the reference model).
   Authored keys stay bit-exact because they are returned verbatim. Documented, not "fixed": the
   rebuilt rotation is the geometrically cleaner of the two.

Mandatory invariants for any pose interpolation:

- `FromQuaternion(ToQuaternion(R)) == R` for every stored frame — round-trip identity, not transposition.
- One-sided limits at every authored key converge to the key value (`O(step)`, never `O(1)`).
- The interpolated pose at a mid-key time lies **between** its two bracketing keys.
- The regression fixture must make a joint **rotate** between keys, with a hand-computed midpoint
  direction. A translating-only fixture cannot detect a transposed rotation, which is why the defect
  above shipped unnoticed.

### 3.2.1 Checklist for implementer 2

- [ ] Both `Pose` overloads; 3-arg delegates to smooth.
- [ ] Step behavior unchanged when `smooth == false`.
- [ ] Authored keys bit-exact under smooth (verbatim frame, no round-trip).
- [ ] Decomposition reading chosen from measured orthogonality, not assumed; residual reported.
- [ ] Per-joint step fallback; no exceptions, no non-finite output.
- [ ] `Smooth(track)` returns whether that track is safely interpolable.
- [ ] Deterministic.

## 4. `DqixModelResources.cs` (implementer 3)

### 4.1 Constants and identity

- `Version` becomes exactly `"dqix-model-cache-4-source-material-srt-animation"`.
- `Limitations` must still contain the exact fragment `"Nonunit skinning is unavailable."` and must
  state: rest pose is the default, attachments are same-container evidence only, clips are
  step-sampled at source rate and are **not** certified game-time assignment.

New public type (near `DqixModelOptions`):

```csharp
public sealed class DqixAnimationMember
{
    public string Path;      // local absolute source path
    public string SHA256;    // inventory hash, lowercase hex
    public string Name;      // leaf file name
    public long Bytes;       // inventory byte length
}
```

`DqixModelContext` additions:

```csharp
public readonly List<DqixAnimationMember> Animations = new List<DqixAnimationMember>();
public int WithheldAnimations, WithheldModels;
```

`DqixModelResult` additions:

```csharp
public int AttachedAnimations;
public string AnimationDisposition;
```

Identity: `Identity(context)` appends, as the final term,
`"\n" + String.Join("\n", c.Animations.Select(m => m.SHA256.ToLowerInvariant() + " " + m.Name))`.
The ordered attached hashes are therefore already covered by `context.Id`.

### 4.2 Index build (`BuildIndex`) — attachment

During the existing single CSV streaming pass, keep creating contexts as today **and** collect
side tables keyed by the `Parent` column value:

- `BMD0` rows: increment a per-container model count; store a candidate
  `(Parent, LocalPath(Path), SHA256)`; hard-bound the candidate list (`< 60000`).
- `BCA0` rows (= NSBCA; the receipt proves every `BCA0` row is an NSBCA member and none is
  `.nsbta`/`.nsbtp`): append `DqixAnimationMember` to that container's list with
  `Path = LocalPath(Path)`, `SHA256`, `Name = leaf`, `Bytes = inventory bytes`.
  Bounds: `< 128` members per container, `< 20000` containers, per-container byte sum
  `<= 33554432`, and the hash must be valid hex.

After the pass, **before** `index.Contexts.AddRange(...)`, run one attachment pass over every
context (occurrence-derived and inventory-only alike):

1. Find candidates matching this context by `NativeSHA256` (case-insensitive) **and**
   `NativePath` (case-insensitive). If that is not exactly one candidate, leave the context with
   `Animations` empty, `Withheld*` `0` and disposition `none` — there is no same-container proof.
2. Let `parent` = that candidate's container. Read its model count and member list.
3. No members → `none`.
4. Attach only when `modelCount == 1` **and** `members.Count <= 64` **and**
   Σ`Bytes` `<= 16777216`: add all members, sorted by `Name` (ordinal) then `SHA256` (ordinal),
   then recompute `context.Id = Identity(context)`.
5. Otherwise set `WithheldAnimations = members.Count`, `WithheldModels = modelCount`, and
   recompute `context.Id` (empty list ⇒ unchanged value).

Re-keying `context.Id` after insertion is intentional: the pre-attachment dedupe has already run and
the dictionary keys are never read again. Do not re-dedupe, and never use `contexts.ContainsKey`
after this point.

### 4.3 Conversion (`ConvertBounded` + `Load`)

`ConvertBounded` gains an `IList<string> extraInputs` parameter (position: after `source`). When it
is non-null and non-empty, quote-append each staged input to the argument line and append
`--all-animations`. `Load` is the only caller.

In `Load`, after `VerifyNative` and before the binding work, **always** stage the animation members
(cache hit or miss): for member `i` (0-based, in attachment order) read `member.Path` with the
existing bounded `ReadBytes` (cap `4194304`), require
`bytes.LongLength == member.Bytes` and a SHA256 match, then write
`Path.Combine(pending, "anim-" + i + ".nsbca")`. Add a running total bound
`<= 16777216`. Rejection message (must contain `animation member changed`):
`"Same-container animation member changed; rebuild the index: " + member.Name`.

Pass the staged list as `extraInputs` to `ConvertBounded`. After both conversion hashes are
re-verified, re-verify each animation source hash the same way the model source is verified (message
must contain `changed`).

After parsing the DAEs, when `extraInputs` is non-empty require **every** parsed mesh to carry
exactly that many clips, else
`Check(false, "Unavailable: converter did not attach the staged same-container animations (" + mesh.Clips.Count + " of " + extraInputs.Count + ").")`.

### 4.4 Cache key, merge, receipt

- Cache key: add an explicit attached-animation identity term
  (`context.Animations.Count` + the ordered SHA256 values) in addition to `context.Id`.
- `Merge(..., out bool clipMismatch)`: clips may be combined only when every merged mesh has an
  identical clip signature (per clip: name and per-track frame count, in order). When the signature
  matches, `merged.Clips` = the first mesh's clips. When it does not, keep the first mesh's clips
  and set `clipMismatch = true`. The skeleton/pose fields
  (`InstanceWorld`, `BindPositions`, the four joint arrays, the three influence arrays) are copied
  onto `merged` **only when exactly one mesh was merged** — so a multi-geometry scene has clips but
  `InfluenceCount == null`, hence is not poseable and `DqixModelSkin.Supported` is false.
  `Load` appends `"; animation merge mismatch"` to `AnimationDisposition` when `clipMismatch`.
- `AttachedAnimations = extraInputs.Count`.
- `AnimationDisposition`:
  - attached: `"same-container-source-bound: N clip(s)"` (singular/plural — the test matches the
    `same-container-source-bound:` prefix);
  - none: `"none"`;
  - withheld: `"withheld: container holds N models"` (`N` = `WithheldModels`).
- Provenance/details, when members were attached, must contain: the phrase
  `same-container evidence only`, the phrase `not certified game-time assignment`, each member's
  leaf name **and** SHA256, and one line per clip with name, frame count, duration in seconds and
  joint-track count, plus the step-sampled note. When withheld, state the container's model count
  and that Phase 1 attaches only single-model containers.

### 4.5 Checklist for implementer 3

- [ ] `Version` exact; `Limitations` keeps `Nonunit skinning is unavailable.`
- [ ] `DqixAnimationMember` field names/types exact.
- [ ] Identity term is the ordered `SHA256 Name` list, appended last.
- [ ] Attachment requires `NativeSHA256` + `NativePath` (both case-insensitive) to match exactly one
      candidate **and** that container to hold exactly one `BMD0`.
- [ ] Attach caps: ≤ 64 members, ≤ 16 MB; index caps: < 128 members, < 20000 containers,
      ≤ 32 MB/container, < 60000 candidates.
- [ ] Members sorted by `Name` ordinal then `SHA256` ordinal before attaching or staging.
- [ ] Staging is unconditional and happens on cache hits too, after `VerifyNative`.
- [ ] `ConvertBounded` appends inputs quoted then `--all-animations`.
- [ ] Per-mesh clip-count check uses the exact `Unavailable:` prefix.
- [ ] Re-key `context.Id` in both attach and withhold branches; never re-dedupe afterwards.
- [ ] Skeleton fields copied onto `merged` only for a single-mesh merge.
- [ ] Disposition strings exact.

## 5. `DqixModelPreview.cs` (implementer 4)

### 5.1 Frozen public API added to `DqixModelBrowser`

```csharp
public System.Collections.Generic.IReadOnlyList<DqixModelClip> Clips { get; }
public bool SelectClip(string name);
public void ClearClip();
public void PlayAnimation(string name);
public void PauseAnimation();
public void ShowAnimationFrame(int frame);
public double AnimationTime { get; }
public int AnimationFrame { get; }
public bool IsAnimating { get; }
public string CaptureFrameAt(string fileName, int width, int height, double seconds);
```

`StatusText` and every existing member keep their current behavior.

### 5.2 Frozen behavior

- **Rest by default.** On load the result is shown at rest with no clip selected, and the static
  render path must be byte-identical to today. `DqixModelSkin.Pose` is called **only** when a clip
  is actually selected — never for the default view. (Rest is only approximately identical.)
- **Strip enabled** iff the current mesh has `Clips.Count > 0`. Disabled (`Enabled = false`) when
  there are no clips, including before any result exists.
- Combo: item 0 is exactly `"Rest pose (no clip)"`, then one item per clip labelled
  `"<name> (<frames> frames, <duration> s)"`. Selection maps `clipIndex = comboIndex - 1`
  (`-1` = rest).
- Buttons: `Play`/`Pause` (text follows `IsAnimating`), `Slower` = ×0.5 of source time,
  `Normal` = ×1, `Faster` = ×2, `Advanced...` toggles a hidden panel. Speed is clamped to
  `[0.25, 4]`; disable `Slower`/`Faster` at their limits.
- Advanced panel: a numeric source-frame stepper (min 0), the sample rate (`DqixModelSkin.SampleRate`)
  and a clip info line (name, frames, duration, joint tracks, step-sampled note). Hidden by default.
- Playback: `System.Windows.Forms.Timer`, `Interval = 33`. On tick,
  `time += speed * 0.033`, then wrap `time %= Duration` (a clip loops). Recompute the pose **only**
  when the quantized frame changes, where
  `frame = clamp(floor(time * SampleRate + 1e-6), 0, Frames - 1)`; a clip with `Frames <= 1` or
  `SampleRate == 0` is a still pose and does not animate.
- `ShowAnimationFrame(f)`: `f` must be in `[0, Frames-1]`;
  `AnimationTime = SampleRate > 0 ? f / SampleRate : 0`.
- `AnimationTime` / `AnimationFrame`: current clip values; `0` when at rest.
- `SelectClip(name)`: exact ordinal name match against `CurrentResult.Mesh.Clips`; on match select it
  (pausing playback) and return `true`; otherwise return `false` and change nothing.
  `ClearClip()` selects rest (`clipIndex = -1`).
- `PlayAnimation(name)`: `SelectClip(name)` then start; unknown name throws
  `InvalidDataException("No such animation clip: " + name)`. When there is no poseable mesh
  (legacy WPF, or `!DqixModelSkin.Supported`), selection still works but Play does not animate.
- `CaptureFrameAt(fileName, width, height, seconds)`: requires `CurrentResult != null` and
  `clipIndex >= 0` (`Check` messages: `"No verified embedded preview."`,
  `"Select an animation clip before capturing a clip frame."`,
  `"Animation capture time bound."`). It poses **transiently** at the exact `seconds` — stopping the
  timer, posing, capturing through the existing `CaptureFrame` (so the foreground/framebuffer checks
  still apply), then restoring the prior pose and timer state — and returns the same value
  `CaptureFrame` returns (the saved path). Two calls with the same `seconds` must yield
  byte-identical PNGs.
- Legacy WPF fallback: rest pose only, and `StatusText` says so.
- `Suspend()` and `Dispose()` stop and dispose the timer.

Status text: unchanged when there are no clips. When clips exist, keep the existing base sentence
and append e.g. `" N same-container clips (smooth/stepped at source rate; approximate timing)."`
reflecting the active mode, plus either `" Playing '<name>' (frame F/T)."` or
`" Showing '<name>' (frame F/T)."`.

**Smooth-motion toggle (addendum).** Add a `Smooth motion` checkbox to the Advanced panel, checked by
default, and this public member on `DqixModelBrowser`:

```csharp
public bool SmoothMotion { get; set; }   // default true
```

Read it on every `ApplyPose`/`CaptureFrameAt` call and pass it to `DqixModelSkin.Pose`. Setting it
must not change clip selection or playback state, and must re-pose the current frame. The static
(no clip) path must still never call `Pose`.
Keep the exact existing phrases `Some textures unavailable`, `no verified original texture`,
`Preview only - `, `Drag to rotate, scroll to zoom.` and `Static approximation; exports use original
PNGs.` — live assertions depend on them.

### 5.3 Checklist for implementer 4

- [ ] Public members exactly as listed; `Clips`/`AnimationTime`/`AnimationFrame`/`IsAnimating` are
      read-only.
- [ ] Default view never calls `Pose`; static captures stay byte-identical.
- [ ] Strip disabled when `Clips.Count == 0`.
- [ ] Combo item 0 exact string `Rest pose (no clip)`.
- [ ] Timer 33 ms; wrap on `Duration`; pose only on quantized-frame change.
- [ ] Step-sampled frame math matches `DqixModelSkin`; no interpolation in the UI.
- [ ] `CaptureFrameAt` restores prior pose/timer state and is repeatable.
- [ ] Legacy path shows rest + status note; no crash.
- [ ] Timer stopped/disposed in `Suspend`/`Dispose`.
- [ ] Existing status phrases preserved verbatim.

## 6. Downstream owners (not subagents)

Implementer of the tests/harness may rely on all of the above plus:

- `DqixModelContext.Animations`, `.WithheldAnimations`, `.WithheldModels`;
- `DqixModelResult.AttachedAnimations`, `.AnimationDisposition`;
- `DqixAnimationMember.Path/SHA256/Name/Bytes` (public, so PowerShell can construct and substitute
  one without mutating the shared instance);
- the `DqixModelBrowser` API in section 5.1.
