# Player animation compatibility plan

Research-only plan. This pass modifies no code, ROM, archive, or extracted asset.

## Evidence vocabulary

- **[Measured]** read from the hash-bound local inventory or member bytes.
- **[Decomp]** established by the local USA decomp/API references.
- **[Traced]** observed in the runtime/base-model investigation; semantic joins may
  still be candidate evidence.
- **[Candidate]** reproducible association that is not a game-time proof.
- **[Blocker]** missing evidence that must cause a rejection/unknown result, not a guess.

## Current inputs

### `chara_pd.gp2` inventory

**[Measured]** Archive SHA-256 is
`4a12bb78abbc0e26fbe5a0de5947630dbc565f1ed88de792f264c9a3a5f33f26`;
the archive has 1,385 members: 1,117 NSBMD, 207 NSBTX, 28 BCFG, 27 NSBCA,
and 6 CHR. The authoritative read-only receipts are:

- `%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022\player-archive-inventory.json`
- `%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022\player-archive-member-inventory.json`

**[Measured]** The BCFG/NSBCA set is named primarily by `md0200m/w` through
`md0213m/w`, plus `d_hane` (and the inventory's corresponding member hashes and
byte lengths). BCFG members are 96 bytes; NSBCA members are 896–2,652 bytes in
the inspected set. Same stem is a useful fixture key, not proof of pairing.

**[Measured]** `chara_pc.gp2` contains no BCFG or NSBCA. Do not silently use its
796 models as animation targets for this test.

### Local decomp/API evidence

**[Decomp]** `include/Resource/BCFG.h` exposes records with fixed-width name,
start/end time, frame rate, and animation index/alternate information, plus
`SearchAnimationByName`, `GetAnimationRecord(index)`, and `GetNumAnimations`.

**[Decomp]** `Object3D.cpp` loads the first NSBMD as `pModel_`, maps NSBCA to
animation type 0, and loads BCFG as the type-0 package. Relevant anchors are
`LoadType0AnimationFromFile` (`0x02036120`),
`LoadType0AnimationPackageFromBCFGScript` (`0x02036294`),
`BCFG::SearchAnimationByName` (`0x02034768`), and
`Object3D::GetLoadedAnimationRecord` (`0x02037558`).

**[Decomp]** `MaybeSetRegularAnimation(name, flags)` performs BCFG name lookup;
`MaybeSetBCFGAnimation(index, flags)` selects by ordinal. The runtime rejects an
unavailable track, and `SetNormalizedAnimationTime` provides deterministic
scrubbing. Record the selected name *and* ordinal; never substitute one for the
other.

### Traced base-model boundary

**[Traced]** The party base object is the traced runtime object `idx*12+0x13`;
adjacent offsets include weapon `+0x14`, shield `+0x15`, head `+0x1b`, accessory
`+0x1c`, and extra `+0x1d`. This is an object-graph anchor, not an archive-member
identity.

**[Traced]** The inspected equipment/base evidence includes `p_w024`, `p_s009`,
`p_h030b`, `p_b162`, `p_b209`, and `p_p256` among ten hash-bound members. Some
have numeric SBC skin terms, but no authoritative joint names, skeleton ID,
animation load, or frame sample was captured. Their animation status is
**unknown**. Do not promote a visually plausible item model to the player base.

## Bounded compatibility test

### Fixture and limits

Run one read-only fixture at a time, with exact archive/member hashes retained:

1. Select one explicitly traced or separately proven player-base NSBMD. If none
   is proven, use a clearly labelled **candidate** target and keep the outcome
   non-authoritative.
2. Test at most four same-stem pairs from `chara_pd.gp2`, selected to cover two
   body variants (`m`/`w`) and two distinct NSBCA sizes. Include one deliberate
   cross-stem pair as a negative control.
3. Load one NSBMD, its candidate BCFG, and one NSBCA at a time. Bound decoded
   input to 16 MiB, BCFG records to 256, and animation samples to 3,600.
4. Preserve archive SHA-256, GP2 member index/offset, member bytes/hash, native
   signature, BCFG record name/index/start/end/rate, and every rejection reason.

### Gate A — native and package identity

**Pass:** NSBMD and NSBCA have bounded valid native headers/blocks; BCFG parses;
the target and clip have exact source hashes; no wrapper or member ambiguity.

**Fail/blocker:** invalid/truncated native data, missing BCFG/NSBCA, ambiguous
member identity, or cross-container input without an explicit traced load path.
Label `invalid-header`, `missing-resource`, or `association-unknown`.

### Gate B — skeleton compatibility

Compare target NSBMD and NSBCA before applying it:

- joint count;
- joint ordinal/order and available raw names;
- parent hierarchy and rest/bind/inverse-bind transforms where available;
- every NSBCA track target ordinal and target existence;
- scale/translation/rotation channel shape and frame bounds.

**Pass:** every target resolves, count/order/hierarchy agree, and the runtime or
equivalent bounded application creates animation data against that exact
`pModel_` with no rejected target. **Fail:** `joint-count-mismatch`,
`joint-order-mismatch`, `track-target-mismatch`, `missing-bone`, or
`create-data-rejected`. Numeric SBC object count alone is not a pass.

### Gate C — named and indexed selection

For a passing skeleton pair, exercise both paths independently:

1. Select a BCFG record by exact name with `MaybeSetRegularAnimation` and record
   the returned/loaded record name and ordinal.
2. Select the same record by `MaybeSetBCFGAnimation(ordinal)` and verify the
   selected record has the same identity and NSBCA source.
3. Select a second record by ordinal only, if present, and record whether its
   name agrees. An ordinal mismatch is evidence against assuming parallel NSBCA
   order.

**Pass:** name and index select the same record, or a documented discrepancy is
   retained as a real result. **Blocker:** name table parses but timing/extension
   resolution or BCFG-to-NSBCA association cannot be proven.

### Gate D — normalized time and pose sampling

Use `SetNormalizedAnimationTime` at normalized times
`0.0, 0.25, 0.5, 0.75, 0.999, 1.0`; clamp/reject out-of-range values explicitly.
For each sample, capture posed joint matrices and a deterministic render of the
same camera/model. Record BCFG start/end/frame rate and the effective sample
time. Do not infer timing from file size or GIF delay.

**Pass:** all six samples apply without target rejection, remain finite, and the
end sample is deterministic/repeatable. **Blocker:** missing duration/frame-rate
decode, invalid time range, NaN/overflow, or pose changes that cannot be tied to
the selected clip.

### Gate E — bounded GIF sampling

Produce one provenance-labelled GIF only for a Gate-D pass: 12 frames at 12 FPS,
sampling normalized time `i/11` for `i = 0..11`. Render the same target/camera,
use the existing GIF exporter (`DqixAnimatedExport.ExportGif`), and retain its
sidecar plus GIF SHA-256. Verify frame count, dimensions, centisecond delays,
loop metadata, and that frame 0/11 correspond to normalized 0/1 samples.

GIF success proves export/sampling plumbing, not game-time animation semantics.
Label the artifact `proven-compatible-preview` only after Gates A–D; otherwise
`candidate-preview` or `blocked`.

## Result schema and decision

One row per model/BCFG/NSBCA trial should include exact source identity, selected
name/index, timing, skeleton comparison, track-target result, normalized sample
hashes, GIF hash, status, and reason codes. Keep rejected and unknown rows.

Promote to **proven compatible** only when exact identity, native structure,
skeleton comparison, successful `CreateData(pModel_)`, both selection paths,
all normalized samples, and GIF verification pass. Same stem, same archive,
matching byte lengths, converter output, visual similarity, or traced object
offsets alone remain **candidate**.

## Explicit blockers

1. The local inventory does not prove which of 1,117 NSBMDs is the party base or
   that BCFG ordinal N maps to NSBCA ordinal N.
2. The traced ten-member set contains no BCFG/NSBCA and no applied animation;
   its skeleton evidence is insufficient for promotion.
3. Existing readers expose useful structure but not a canonical cross-model
   skeleton identity or complete native timing/loop semantics.
4. Until a runtime trace joins a selected base model, package, and clip, all
   cross-stem and cross-container pairings remain blocked or candidate.
