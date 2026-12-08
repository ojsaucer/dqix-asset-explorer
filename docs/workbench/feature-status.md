# Feature status

Living record for the feature-delivery phase. Four states are kept apart on purpose,
because they are different claims:

- **Implemented** - the code path exists and is reachable from the product surface.
- **Synthetically verified** - an automated suite exercises it on constructed input, and
  that suite is green in the ROM-free gate.
- **Real-data verified** - it has been run against an accepted owner bundle and the
  measured numbers are recorded in a receipt. Nothing in this repository is in this state
  yet; that is what the bundle unlocks.
- **Manually accepted** - a person has used it on real data and said so.

A row may be implemented and synthetically verified while real-data verification is
outstanding. It is never marked verified on the strength of a synthetic fixture.

| Capability | Implemented | Synthetically verified | Real-data verified | Manually accepted |
| --- | --- | --- | --- | --- |
| All Files: resource identity by full source path, ancestry and native id | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: lazy enumeration that skips reparse points | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: bounded, streamed hexadecimal inspection and ranges | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: guarded export (workspace containment, no overwrite, streamed hash) | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| All Files: batch extraction with identity column and escape refusals | yes | yes (`Test-DqixAllFilesBrowser.ps1`) | no | no |
| Model/animation: clip identity by source path, ancestry and native kind | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |
| Model/animation: duplicate clip file names counted and surfaced | yes | yes (`Test-DqixModelAutoLoad.ps1`) | no | no |
| Native NSBTP (BTP0) pattern clips read per material and exported as JSON | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 47/47 ROM containers | no |
| Native NSBTA (BTA0) UV translation read; scale/rotation reported undecoded | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 695/695 ROM containers | no |
| Native NSBMA (BMA0) material colour read from the runtime's info words | yes | yes (`Test-DqixModelAutoLoad.ps1`) | yes: 1616/1616 ROM containers | no |
| All Files panel: decoded clip summary and "Export native clip as JSON" for nsbtp/nsbta/nsbma | yes | yes (`Test-DqixAllFilesBrowser.ps1`, `Test-DqixModelAutoLoad.ps1`) | no | no |


## What the identity change replaced

Before this cycle the All Files surface identified an entry by its path for listing but
carried no identity beyond it: `DqixAllFileEntry` held only `RelativePath`, `FullPath`
and `Length`, the status line printed the leaf-level path with no ancestry, and nothing
counted two files that share a leaf name. A resource is now identified by its
workspace-relative full source path, with the container chain recorded separately and a
native identifier carried when a container knows one. Leaf names remain display labels.

## Animation identity (cycle 2)

The four inventory sites in `DqixModelResources.cs` that built a clip row with
`Name = Path.GetFileName(path)` now build it through `DqixAnimationIdentity.Create`,
which keeps the leaf as a display label and adds the workspace-relative source path
(`Identity`), the container chain (`Ancestry`) and the native kind (`NativeId`, `(none)`
when unknown - never a zero id). Ordering keys moved from the leaf to the identity, so
two clips that share a file name keep a stable order instead of collapsing into one
indistinguishable row. A duplicated clip file name is counted
(`DuplicateLeafCount`) and appended to `AnimationBinding` when it occurs, so the surface
says out loud that two rows share a name and are distinct by source path.

The identity primitives live beside the model index rather than beside
`DqixResourceIdentity`, because several suites compile the model helper set without the
All Files helper; the meaning of the two is the same.
## Native animation readers (cycle 3)

`DqixAnimationFormats` reads BTP0, BTA0 and BMA0 into one shape: `Kind`, `Source`,
`Frames`, `FrameRate` (60, the only cadence any source states), and a list of channels
carrying `Target` (material name), `Name`, `Unsupported`, `Note`, optional `Step` and
`LastInterp`, and `Values`. `Describe` renders one line and `ToJson` writes a
deterministic document; `WriteJson` refuses an existing destination and returns the hash
of exactly the bytes written. These are the three formats apicula deliberately does not
export (BTA and BTP) or does not read at all (BMA), so nothing here duplicates the
existing skeletal conversion.

BTP expands each keyframe's hold-until-next semantics into one value per frame, and
names the texture and palette tables so an export is resolvable. BTA decodes only U and
V translation (fixed 1.10.5); channels 0-2 are recorded as unsupported with their raw
flag instead of being written as zeros, because no published parser decodes texture
scale or rotation. BMA reads the five info words in runtime order (diffuse, ambient,
emission, specular, polygon alpha), expands BGR555 samples to RGB, keeps `Step` and
`LastInterp` for machine use, and derives the clip length from the last interpolated
frame because MAT0 carries no frame count that the runtime reads; stored samples are
exported unblended rather than inventing the runtime's per-field average.

Every offset is bounds-checked before it is followed, and the container invariants
(stamp, byte order mark, version, declared size, section range) are checked first, so a
truncated or wrapped file fails closed. Fixtures for all three are hand-built in the
suite; no ROM is involved.

## Clip surface in the panel (cycle 4)

The All Files panel now shows the decoded summary of a selected `nsbtp`, `nsbta` or
`nsbma` file in its status line and exports it as JSON through "Export native clip as
JSON". The panel holds two delegates (`ClipSummaryProvider`, `ClipExporter`) rather than
calling the readers, because several suites compile the panel on its own; the viewer
supplies `DqixAnimationClipActions.Summary` and `.Export`, which bound the read, dispatch
on the extension and reuse the readers. A selection that is not a clip, a build with no
exporter wired in, and an export that refuses all end in a status line rather than an
exception, and every path is driven by the gated suites.

## Real-data verification (2026-12-08)

Target: `Dragon Quest IX - Sentinels of the Starry Skies (USA) (En,Fr,Es).nds`,
268,435,456 bytes at the repository root, opened read-only and never copied, moved or
staged (`.gitignore` ignores `*.nds`; `git status` stays clean).

Method: a read-only scan of the whole image for each container stamp, keeping only
candidates that satisfy every container invariant (byte order mark `0xFEFF`, version 1,
declared size inside the file, header size `0x10`, section offset in range, the expected
section stamp at that offset with a section range inside the file). Each candidate is then
handed to the reader as an exact `size`-byte slice, so a reader that follows an offset past
its slice fails instead of reading the neighbour.

| Format | Header-valid containers | Parsed | Failed |
| --- | --- | --- | --- |
| BTP0 (PAT0) | 47 | 47 | 0 |
| BTA0 (SRT0) | 695 | 695 | 0 |
| BMA0 (MAT0) | 1616 | 1616 | 0 |
| BCA0 (JNT0) | 5378 | not read here (converted by apicula) | - |

Sample identities from the image: `nsbtp` at 0x4A0BF1C (220 bytes, 9 frames, 2 channels,
0 undecoded), `nsbta` at 0x7C5DCC0 (340 bytes, 89 frames, 10 channels, 10 undecoded) and
at 0x8228670 (212 bytes, 21 frames, 5 channels, 4 undecoded), `nsbma` at 0x49FD278
(248 bytes, 11 frames, 15 channels) and 0x49FE688 (472 bytes, 14 frames, 35 channels).

### Defects the real data found, and what changed

The synthetic fixtures had encoded a reading that the image contradicted. Each failure was
kept as the case that drove the fix, and the fixtures were rebuilt to the corrected layout:

- BTP0 at 0x4A0BF1C: refused with "track entries are not offsets". The PAT0 track
  dictionary entry is the 8-byte record itself (key count, unknown, keyframe offset
  relative to the animation), not a 4-byte offset to a record elsewhere.
- BTA0 at 0x7C5DCC0: refused with "track range". The SRT0 track dictionary entry is the
  0x28-byte record itself, the same inline shape as BTP0's tracks and BMA0's material
  records.
- BMA0 at 0x49FD278: refused with "dictionary entries are not material records". The MAT0
  section dictionary points at an `M.0.AM` animation; the five-word material records live
  in that animation's own dictionary, and the animation header carries the frame count the
  runtime never reads.
- BMA0 at 0x4A05944 (352 bytes): refused with "sampled channel range (offset 272, count 13,
  section 332)". Sampled data offsets are relative to the resource (the MAT0 section), not
  to the animation.
- 46 further BMA0 containers and 11 BTA0 containers refused with "no material records" /
  "no material tracks": those animations carry an empty dictionary. That is degenerate but
  legal, so the refusal was removed and the clip reports zero channels.

### What real data has not verified yet

NSBMD (`BMD0`) and NSBTX (`BTX0`) containers: zero header-valid candidates in the image,
because models and textures are compressed inside the `.pac`/`GP2` archives rather than
stored as bare containers. Model and texture real-data verification therefore needs the
preparation pipeline's extraction, not a bare scan; it is not claimed here.

## Outstanding real-data work per item

Every row above needs an accepted owner bundle for real-data verification. Nothing else
is missing for the synthetic state; the bundle is required only for certification, and a
single missing artifact blocks that one item's certification rather than the workstream.
