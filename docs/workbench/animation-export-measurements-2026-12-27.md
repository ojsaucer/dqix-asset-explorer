# Animation export measurements on the USA release

Date: 2026-12-27. Author: Agent 3 (coverage ledger and CI).
Branch: `work/agent3-ledger-ci-2026-12-26`. Base: `1ea93a6`.

This is a measurement and report document only. It changes no product code, no ledger and no
executable. It does not run Blender. It holds no ROM-derived asset; only aggregate counts and
numeric ranges are recorded. Working scripts and logs stayed in `%TEMP%\dqix-anim-measure` outside
the repository.

It answers the measurable open items from section 9 of
`docs/workbench/animation-export-research-2026-12-27.md`: items 1, 2, 3, 4 and 5 of this turn.

## 1. Inputs and method

- **ROM identity (read-only).** `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`, read for hashing
  only: SHA-256 `A5BBE96F69256D973C145D92E69BB8813B6F07EDF28ABFD9D69B9C2C75599B32`, 268,435,456 bytes.
  Asset bytes came from the prepared workspace copy made from that ROM and were opened read-only.
- **Ledger rows (schema 3 at `1ea93a6`).** Animation family: 15,065 rows over 11,348 unique
  content hashes: BCA0 10,484 / 6,920; BTA0 1,685 / 1,638; BMA0 2,322 / 2,235; BTP0 574 / 555.
- **Byte lookup.** 11,347 of the 11,348 unique files matched a decoded file in `TEXTURE_EXPORT\files.csv`
  by raw content SHA-256. 499 BMA0 map members exist there only as compressed rows; they were
  decoded with `DqixLzDecompressor.Decompress` (LZ10/LZ11). The one missing BCA0
  (`ev001_kenhikari.nsbca`) was read from `UNPACKED\data\data\effect\ev001_kenhikari.pac` with
  `DqixGraphics.ReadPac`. Coverage: 11,348 / 11,348 files decoded, 0 failures.
- **Readers.** Compiled helpers from `1ea93a6` (`scripts/CompileAll2.ps1`, cache in temp):
  `DqixNsbca.Read` for BCA0, `DqixAreaScenes.ReadMaterialTracks` for BTA0 (`uv=true`) and BMA0
  (`uv=false`), `DqixAreaScenes.ReadPatterns` for BTP0. Headless PowerShell 5.1. Total run time
  about 6 minutes.
- **Counting units.** *Unique row* = one result per distinct content hash. *Total row* = summed over
  the ledger rows that share the hash (identical bytes give the identical clip; duplicates only
  repeat the result). One BCA0 file holds one clip on this corpus, so BCA0 clip count = file count.
  BTA0/BMA0 hold one clip per file. BTP0 holds one pattern per file.

## 2. Clips that end on a repeat of the first frame (item 1)

Equality test, exact, per family:

- **BCA0.** Clip with F frames; eligible when F >= 2. For every track, the decoded translation and
  scale channels (doubles from /4096 fixed-point) and the decoded 3x3 rotation matrix are compared
  at frame 0 and frame F-1 with exact equality (`==`); an absent rotation is null on both sides.
  The clip repeats when every component of every present channel is equal.
- **BTA0 / BMA0.** File with any track of F >= 2 frames. All five decoded integer channels of every
  track (SDK sampler applied) are compared at frame 0 and frame F-1 with integer equality. BTA0
  translation is compared as stored fixed-point values: a wrap-equivalent translation (last value
  differs from the first by a whole texture width) is **not** counted as a repeat.
- **BTP0.** Pattern with F >= 2 frames and at least one track. The effective key at frame 0 and at
  frame F-1 (`Sample`: last key at or before the frame, key 0 before the first key) must have the
  same texture name and palette name on every track. Empty patterns (0 tracks) are excluded.

| Family | Clips unique / rows | Excluded single-frame or empty (unique / rows) | Eligible unique | Repeat unique | Repeat % | Eligible rows | Repeat rows | Repeat % |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| BCA0 | 6,920 / 10,484 | 3 / 3 | 6,917 | 2,886 | 41.72% | 10,481 | 4,778 | 45.59% |
| BTA0 | 1,638 / 1,685 | 24 / 26 | 1,614 | 23 | 1.43% | 1,659 | 25 | 1.51% |
| BMA0 | 2,235 / 2,322 | 49 / 82 | 2,186 | 1,573 | 71.96% | 2,240 | 1,616 | 72.14% |
| BTP0 | 555 / 574 | 5 empty / 5 | 550 | 21 | 3.82% | 569 | 21 | 3.69% |

Float tolerance (honest statement): BCA0 uses exact equality. A second pass with tolerance
`|delta| <= 1e-6` on every component selects the same 2,886 clips and 4,778 rows; no clip lies in
the gap between exact and tolerance equality (`maxDiffTolOnlyClips = 0`). The largest absolute
component difference between first and last frame among non-repeating BCA0 clips is 9,355.797.
BTA0, BMA0 and BTP0 are integer or name comparisons and do not involve float tolerance.

Detail and qualifications:

- **BCA0:** 6,920 clips, 100,155 tracks, frames per clip 1 to 1,801. 342 eligible clips (392 rows)
  have no channel that changes at any frame and so trivially repeat; excluding them, **2,544 of
  6,575 clips with motion (38.69%)** repeat the first pose (4,386 of 10,089 rows, 43.47%). Repeat
  clips by category (unique repeats / files): effect 212 / 1,418; other 1,206 / 2,737; enemy-pack
  954 / 1,536; map 94 / 311; chara 420 / 918. R2's EU figure is 2,654 / 6,230 (42.60%), close to
  the USA unique 41.72%.
- **BTA0:** 4,972 tracks, 123 repeating tracks; every eligible file changes at least one channel.
  Categories (unique repeats / files): effect 3 / 683; other 2 / 8; enemy-pack 10 / 90; map 8 / 855;
  chara 0 / 2.
- **BMA0:** 16,999 tracks, 12,890 repeating tracks; every eligible file changes at least one
  channel. The high share is colour/fade tracks that return to their start values at the last
  frame. Categories: effect 835 / 1,252; other 17 / 34; enemy-pack 100 / 149; map 447 / 499; chara
  174 / 301.
- **BTP0:** 876 tracks, 70 repeating tracks, 28,857 keys. Non-map (model export) cases: 12 of 45
  patterns (26.67%; 12 of 49 rows, 24.49%). Map cases: 9 of 505 non-empty patterns (1.78%).
  Categories (unique repeats / files): effect 12 / 43; chara 0 / 1; other 0 / 1; map 9 / 510.

## 3. BTA0 rotation sample unit length (item 2)

Sample set: channel 2 (rotation) at every frame of every track in all 1,638 unique BTA0 files
(4,972 tracks), 1,350,512 track-frame samples. Each 32-bit sample decodes to signed sine (low 16
bits) and signed cosine (high 16 bits), fx16 (4096 = 1.0); norm = sqrt(sin^2 + cos^2) / 4096.
Stated tolerance: `|norm - 1| > 0.001`. Also checked 0.0005 and 0.01.

- **min norm 1.000000, max norm 1.000000, samples outside tolerance: 0** (also 0 at 0.0005 and
  0.01). Every sample is the identity pair sine 0, cosine 4096. Map: 1,177,489 samples, non-map:
  173,023 samples, all identity. Distinct rotation pairs across the corpus: 1.
- **Independent raw check** (direct parse of the BTA0 block structure, not the helper reader): in
  all 1,638 files and 4,972 tracks, channel 2 has bit 29 set (constant) with payload `0x10000000`
  (identity); **0 tracks store a sampled or non-identity rotation channel**. Channels 0 and 1
  (scale) do vary: 102 and 437 sampled tracks, 4,861 and 3,918 constant at 1.0, 9 and 617 constant
  at another scale; decoded distinct scale values 804 (S) and 1,763 (T).
- **Consequence:** USA BTA0 never animates rotation. The exactness of an `atan2` conversion is
  therefore not exercised by any USA clip; rotation stays identity, and only UV scale and
  translation carry motion. This removes the rotation risk for the USA corpus. The raw check found
  no parse failures (0 of 1,638 files).

## 4. BMA0 word order (item 3)

Confirmed order of the five MAT0 info words on USA: **0 diffuse, 1 ambient, 2 specular
(reflection), 3 emission, 4 polygon alpha**.

- **Decomp (USA):** `include/Graphics/NSBXX/NSBXX.h` lines 314-320 declares the Track fields as
  `diffuse_, ambient_, reflection_, emission_, alpha_`; `src/Graphics/NSBXX/MAM.cpp` lines 210-220
  reads them in that order and places reflection in the low half and emission in the high half of
  `paramSPE_EMI_`.
- **Preview code:** `src/DqixDesktop/Models/DqixModelRaster.cs` lines 1427-1432: channel 0
  diffuse, 1 ambient, 2 specular, 3 emission, 4 alpha. No change needed.
- **USA data checks** (2,235 unique files, 16,999 tracks, 913,290 track-frame samples): alpha word
  range 0 to 31, 0 samples outside; colour words (0 to 3) outside BGR555 bit-15-clear range: 0;
  word 3 is zero in **all** files; word 2 is non-zero in 20 files (20 files where word 2 differs
  from word 3). This fits reflection/specular being animated occasionally while emission stays
  unused; the order itself rests on the decomp and preview code.
- **Sample `eb0500.nsbma`** (2 tracks, `Material353` and `Material354`, 16 frames): words 0 and 1
  constant white `0x7FFF`, words 2 and 3 constant zero on both tracks, word 4 alpha range 0 to 31,
  first and last 0. Matches R2's description.
- **Spec file to correct:** `docs/specs/nsbma.md` lines 19-20 list word 2 as emission and word 3 as
  specular (swapped); line 50 repeats "emission, specular" in that order. In code,
  `src/DqixDesktop/DqixModelResources.cs` lines 3651 and 3659 (comments) and line 3670 (JSON name
  array `{ "diffuse", "ambient", "emission", "specular", "polygonAlpha" }`) also swap the two
  labels. The values read are correct; the labels in the JSON clip export are not. Not changed
  here (measurement only).

## 5. BTP0 pattern variant cost (item 4)

Counts over the 555 unique BTP0 files (555 patterns, 876 tracks, 28,857 keys):

| Case | Files | Rows | Patterns (empty) | Tracks | Variant materials (distinct states, sum over tracks) | Distinct (texture, palette) sets (per-file union) | Added JSON (bytes) | With exporter extras (bytes) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| effect | 43 | 43 | 43 (0) | 239 | 828 | 187 | 251,954 | 421,356 |
| chara | 1 | 4 | 1 (0) | 1 | 3 | 3 | 1,253 | 1,865 |
| other | 1 | 2 | 1 (0) | 1 | 2 | 2 | 852 | 1,256 |
| **Model cases (non-map)** | **45** | **49** | **45 (0)** | **241** | **833** | **192** | **254,059** | **424,477** |
| map | 510 | 525 | 510 (5) | 635 | 2,973 | 2,931 | 1,166,629 | 1,770,430 |
| **All BTP0** | **555** | **574** | **555 (5)** | **876** | **3,806** | **3,123** | **1,420,688** | **2,194,907** |

Corpus-global distinct (texture, palette) pairs: 1,180 (1,177 texture names, 1,073 palette names).
Every non-map BTP0 pattern has tracks; the 5 empty PAT0 patterns are all map cases.

**Estimate method.** One export file per model; a static variant material for each distinct
effective (texture, palette) state of each pattern material track; one image and one texture entry
per distinct (texture, palette) pair per file (shared across tracks in the file); one variant name
per distinct pair per file; one mapping entry per variant material (one primitive per material
assumed); 140 bytes per file with a pattern for root `extensionsUsed`/variant list and sampler
additions. Byte lengths are summed from the real exporter's JSON shapes (`DqixModelResources.cs`
11100-11110) with the actual names and fixed-width numbers:

- material `{"name":"<material>_<tex>_<pal>","pbrMetallicRoughness":{"baseColorTexture":{"index":0,"extensions":{"KHR_texture_transform":{"offset":[0,0],"rotation":0,"scale":[1,1]}}},"metallicFactor":0,"roughnessFactor":1},"doubleSided":true}`;
- image `{"uri":"images/pattern_<tex>_<pal>.png"}` (palette-suffixed to keep palettes apart; the
  sidecar today writes `pattern_<texture>.png`, so this URI is a few bytes longer per image);
- texture `{"sampler":0,"source":0}`; mapping `{"material":0,"variants":[0]}`; variant name
  `{"name":"v0000"}`;
- "with exporter extras" adds the exporter's `extras` block (textureName, provenance,
  textureContentSha256 as 64 hex digits, nativeAlpha, nativeDoubleSided; 16-character provenance
  assumed) to every variant material.

**Not included:** PNG payload bytes and, for GLB, bufferView alignment and padding. The sidecar
path already writes the pattern PNGs; variants would embed the same PNGs again inside the
glTF/GLB. Pattern texture pixel sizes were not measured here. The all-BTP0 JSON total is 1.42 MB
(1.36 MiB); the earlier full-file pass printed 1,421,388 bytes because it charged the 5 empty
files 140 bytes each (700 bytes difference).

**Reading.** The all-BTP0 cost (3,806 variant materials over 3,123 image sets, about 1.42 MB of
JSON before PNG bytes) is dominated by map cases (510 files, 82% of the JSON bytes), which are
outside the model export path. For the 45 model-export cases the cost is 833 variant materials
over 192 image sets: about 254 KB of JSON (about 424 KB with extras), on average 5.6 KB per file
(about 305 bytes per variant material), plus the embedded PNG bytes for 192 images.

## 6. Effect on the section 8 recommended defaults (item 5)

Only the points the numbers touch:

- **Option 10 (repeated closing frame): refinement only.** Default stays **(a) keep all stored
  keys**. Because 41.72% of eligible BCA0 clips (45.59% of rows; 38.69% among clips with motion)
  and 72.0% of eligible BMA0 files return to their first state on the last frame, the measurement
  supports offering **(c) trim-last-key checkbox** in the export dialog in the first
  implementation (a first/last channel equality check), instead of deciding on (c) later. It
  remains opt-in; stored keys stay the default.
- **Option 4 (colour/alpha transport): no default change.** (a) stays. Note for implementation:
  the emission word is zero on all 2,235 USA BMA0 files, so `emissiveFactor` pointer channels are
  constant zero and can be omitted when constant; specular (option (b)) is non-zero in only 20
  files (0.9%).
- **Options 3 and 5 (UV SRT and pattern flipbook): no default change.** USA BTA0 rotation is
  always identity, so the rotation half of the `KHR_texture_transform` pointer channel is constant
  0 on this corpus. For patterns, the variant cost for model cases is small in JSON (about
  254 KB across 45 files, plus 192 PNG images), while the map cases carry the bulk of the cost;
  (a) sidecar + PNG first, (b) variants as the next small step after the Blender check still
  stands.
- No other section 8 default changes. Options 1, 2, 6, 7, 8 and 9 are not touched by these
  measurements. The Blender import check (T3/T4/T5) and the map scene animation remain open.

## Completed

- Measured repeat-first-frame clips for BCA0, BTA0, BMA0 and BTP0 (unique and total rows), BTA0
  rotation unit length, BMA0 word order, and BTP0 variant set counts and added JSON size.
- Wrote this document only. No product code, no ledger change, no executable, no Blender run.

## Verified

- ROM read-only identity: SHA-256 `A5BBE96F...C75599B32`, 268,435,456 bytes; prepared workspace
  copy opened read-only.
- Coverage: 11,348 of 11,348 unique files decoded, 0 decode failures; 0 raw BTA0 parse failures;
  0 BMA0 samples outside BMA0 field ranges; all excluded single-frame and empty units counted.
- Branch `work/agent3-ledger-ci-2026-12-26` was at `1ea93a6` and clean before this document; this
  document is the only change.

## Remaining

- Blender 5.3.1 import validation (T3, T4, T5) was not run: it needs Jay's machine and is a later
  piece.
- Map scene animation export was not measured (outside this turn's items).
- Pattern PNG payload bytes for the variant option were not measured (texel payload depends on
  the texture; JSON cost is reported).
- All five requested measurement items were run; none is left as not run.

## Measurements

- Repeat first frame (unique / total rows): BCA0 2,886 / 6,917 (41.72%) and 4,778 / 10,481
  (45.59%); BTA0 23 / 1,614 (1.43%) and 25 / 1,659 (1.51%); BMA0 1,573 / 2,186 (71.96%) and 1,616
  / 2,240 (72.14%); BTP0 21 / 550 (3.82%) and 21 / 569 (3.69%). BCA0 exact and 1e-6 tolerance
  counts identical; 342 constant BCA0 clips repeat trivially; 38.69% of moving BCA0 clips repeat.
- BTA0 rotation: 1,350,512 samples, min norm 1.000000, max norm 1.000000, 0 outside 0.001; all
  identity; 4,972 of 4,972 tracks store rotation constant identity.
- BMA0: word 2 specular/reflection, word 3 emission, word 4 alpha (0 to 31); word 3 zero in all
  2,235 files; word 2 non-zero in 20 files.
- BTP0 variants: 3,806 variant materials / 3,123 image sets all cases; 833 / 192 model cases; add
  about 1.42 MB JSON all cases and about 254 KB JSON for model cases (about 2.19 MB and about
  424 KB with extras), before PNG bytes.
- Included in this document: the tables and method above; no raw asset data.

## Defects

Pre-existing findings confirmed, none fixed by this document-only task:

1. `docs/specs/nsbma.md` lines 19-20 list word 2 as emission and word 3 as specular; the decomp
   (`MAM.cpp` 210-220) and the preview (`DqixModelRaster.cs` 1427-1432) use word 2 specular and
   word 3 emission.
2. `DqixModelResources.cs` lines 3651 and 3659 (comments) and line 3670 (JSON name array) repeat
   the swapped BMA0 labels; the JSON clip export therefore labels channel 2 emission and channel 3
   specular.

## Integration

- Document path: `docs/workbench/animation-export-measurements-2026-12-27.md`.
- Commit alone on `work/agent3-ledger-ci-2026-12-26` directly above `1ea93a6`; push once to
  `gitlab-dqix`; no force-push.
- No product source, test, ledger or helper change; no drift baseline change; no ROM-derived data
  committed.

## Next action

- Jay: confirm the option 10 refinement (keep stored keys by default, add the opt-in trim
  checkbox) and the remaining section 8 choices; decide whether variants are wanted given the
  measured model-case cost.
- Separate fix task: correct the BMA0 word-2/word-3 labels in `docs/specs/nsbma.md` and
  `DqixModelResources.cs` 3651, 3659, 3670.
- Agent 2: merge this document commit after `1ea93a6` into `release/v1.0-integration`.
- Later: Blender validation on Jay's machine; measure pattern PNG payload if variants are chosen.

## Blockers

- None for this measurement task.
- Blender validation and manual look need Jay's local Blender 5.3.1 and read-only workspace (later
  piece); no external service or credential is needed.
