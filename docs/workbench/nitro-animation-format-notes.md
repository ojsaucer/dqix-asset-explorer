# Nitro animation formats: what is documented, what is guessed

Notes gathered before writing any animation parser, so the parser rests on published
structure rather than on the shape of whatever bytes this game happens to contain.
Sources are named per claim. Nothing here has been checked against a DQIX asset yet; the
"open" list says which claims are unverified.

## Container and dictionary (all four formats)

Little endian. Header: `0x00` stamp (`BCA0`/`BTA0`/`BTP0`/`BMA0`), `0x04` u16 BOM
`0xFEFF`, `0x06` u16 version 1, `0x08` u32 file size, `0x0C` u16 header size `0x10`,
`0x0E` u16 section count 1, then `0x10` u32[N] section offsets from file start.
Each section is stamp + u32 size + a dictionary; dictionary data entries are u32 offsets
relative to the section. Names are 16-byte NUL-padded ASCII and are the join key for
material-targeted animation. The Patricia tree can be skipped when reading.
(GBATEK 3D video pages; scurest/nsbmd_docs.txt.)

## Frame count

Every one of the four stores `u16 num_frames` at animation offset `0x04`. No framerate,
seconds or loop flag is documented anywhere; playback is assumed 60 Hz (apicula issue
65: "All animations play at 60fps"). In NSBCA the authoritative range is each sampled
curve's start/end frame (end exclusive) with `num_samples = (end - start) / rate`.

## NSBCA (BCA0, JNT0): skeletal

Animation `"J\0AC"`: `0x04` u16 num_frames, `0x06` u16 num_tracks, `0x08` u32 unknown
(observed 3), `0x0C` pivot offset, `0x10` basis offset, `0x14` u16[T] track offsets
(plain array, not a dictionary). Track: `0x00` u16 flags, `0x02` u8 dummy, `0x03` u8
target_index; channels follow in fixed order TX,TY,TZ,rotation,SX,SY,SZ with the flags
saying which are absent or constant. Sampled curve header: u32 bitfield (bits 0-15 start
frame, 16-27 end frame, 28-29 width 32/16 bit, 30-31 log2 rate) plus u32 data offset.
Rotation is a u16 index: bit15 selects pivot vs basis matrices.

## NSBTA (BTA0, SRT0): texture coordinate

Animation `"M\0AT"`: `0x04` u16 num_frames, `0x06` u16 unknown, `0x08` dictionary of
tracks keyed by material name, element size `0x28` = five channels of 8 bytes. Channel:
u16 keyframe count, u16 flags (`0x1000` sampled, then u32 offset; otherwise inline
value). Only channels 3 and 4 (U and V translation) are decoded by any open tool.

## NSBTP (BTP0, PAT0): texture pattern

Animation `"M\0PT"`: `0x04` u16 num_frames, `0x06` u8 texture name count, `0x07` u8
palette name count, `0x08`/`0x0A` u16 name table offsets, then a dictionary of tracks
keyed by material name. Track: u32 keyframe count, u16 unknown, u16 keyframe offset.
Keyframe: u16 frame, u8 texture index, u8 palette index. Values hold until the next
keyframe.

## NSBMA (BMA0, MAT0): material colour

GBATEK is explicitly speculative here. The real layout comes from decompiled Nitro
runtime code: the dictionary's data entries are five u32 info words in the order
diffuse, ambient, emission, specular, polygon alpha. Each word packs bits 0-15 as
constant value or keyframe offset, bits 16-28 as the last interpolated frame, bit 29 as
"constant", and bits 30-31 as a step mask. Colour channels read u16 BGR555 samples,
alpha reads u8. Targets resolve by 16-byte material name against the model's material
list. (RushRE/SonicRushAdventure-Decomp nsbma.c; pret/pokediamond NNS_G3D_nsbma.s.)

## What nothing decodes

- NSBCA u32 at animation+0x08; NSBTA u16 at animation+0x06; NSBTP track u16; the second
  1.19.12 word in scale curves and samples.
- NSBTA channels 0-2 (scale/rotate): GBATEK's errata suggests texture S/R/T, no parser
  proves it. Channel flags other than 0x1000 are undecoded everywhere.
- NSBCA track target: `target_index` versus name-based mapping is genuinely ambiguous;
  the runtime resolves joint animation objects to nodes by name while the file carries
  only an index. Check against this project's node order before trusting either.
- NSBMA num_frames is probably the u16 at 0x04; the runtime never reads it.

## Reference implementations and licences

| Project | Use | Licence |
| --- | --- | --- |
| scurest/nsbmd_docs | reading: curve and rotation tables, BTP, partial BTA | no LICENSE file: read and cite, do not copy prose |
| scurest/apicula | port: 0BSD, JNT0/PAT0/SRT0 readers, rotation decode | permissive, safe to port |
| turtleisaac/Nds4j | second opinion + writer for synthetic fixtures | GPL-3.0: verify only, no code copying |
| DQIX/dqix-decomp | engine call sites | Unlicense |
| Nitro runtime decomp (RushRE, pret/pokediamond) | MAT0 ground truth | Nintendo code: reference only |

apicula exports joints to COLLADA/glTF but never exports BTP or BTA (neither format
expresses texture changes), and has no NSBMA support; that is the gap this project's
animation export has to fill itself.

## Verification plan without a ROM

1. Hand-build a constant-only clip per format (~120 bytes for BTP) asserting header
   invariants: file size equals length, BOM, header size 0x10, every section offset in
   range, dictionary size arithmetic, ascending keyframe frames below num_frames.
2. NSBCA: one all-constant track (flags say translation absent, rotation constant into a
   single pivot matrix) then one sampled curve with rate 0 to pin num_samples.
3. NSBMA: constant-only, bit 29 set with a BGR555 value for all five channels, checking
   colour decode and alpha byte.
4. Cross-check bytes against a second implementation (apicula as reader, Nds4j in a
   separate process as a writer) rather than trusting one reading.
