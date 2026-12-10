# Post-release backlog (after Asset Explorer V1.0)

Everything here is deliberately **out of V1.0 scope**. V1.0 ships a read-only explorer that
discovers, describes, previews and exports each resource family it covers; fidelity beyond that,
runtime behaviour and editing are deferred. Nothing in this file blocks the release, and nothing
in it should be started without owner approval.

## Video: Mobiclip picture decoding

**What V1.0 does.** `MODS` movies are described (frame count, size, rate, codec, audio state), the
frame table and keyframe table are read, the frame table is exported as JSON and each keyframe span
is exported as a native slice. No pixels.

**What is missing.** Pictures. Codec 10 is MobiClip: H.264-like prediction with its own residual and
motion-vector VLC tables, an 8x8 IDCT, halfpel-only motion compensation, and YCgCo colour with
swapped chroma planes on DS.

**Size/risk estimate.** Porting a decoder from a working reference (Gericom's `MobiclipDecoder`,
with `pleonex/PlayMobic` as the MODS-specific cross-check) is roughly 2,000-4,000 lines of C#:
bit reader, VLC tables (several hundred constants), inverse transform, motion compensation, the
reference-frame ring, and the colour conversion. Risk is dominated by validation, not by the
port: a subtle VLC off-by-one shows up as progressive smear rather than an error, so it needs a
frame-by-frame comparison against known-good output. Realistic effort: one to two focused weeks
plus a validation harness, and it would still be a fidelity feature rather than a new family.
Recommendation: keep out of V1.0; it adds no new assets, only a preview of assets already
discoverable and exportable.

## Runtime fidelity

| Item | Why it is deferred |
| --- | --- |
| Exact Nitro curve interpolation (NSBTA/NSBTP/NSBMA timing, loop modes) | The clips are decoded and exported with their channel data; matching the shipped player's sampling exactly changes no exported byte. |
| Skinning normals and the `0x06` load-multiply form | Posed meshes are already produced from the bone matrices; the difference is shading and a rarer script form. Medium size, low asset value. |
| Hardware-perfect audio mixing, looping and resampling | Samples and streams decode to WAV; the DS mixer's exact volume ramps and loop points are runtime behaviour. |
| GPU-accurate rasterisation, fog, polygon modes, hardware culling | Materials record these fields; emulating them is a renderer, not an explorer. |

## Deferred families and depth

- Script disassembly and interpretation (`scenario/*.npc`, `*.gp2` event scripts).
- Map geometry `BMBL`: map archives are browsable and their members exportable, but the block
  layout itself is not interpreted (the `.ambl` members measured so far are placement descriptors
  plus textures, not meshes).
- Semantic naming and relationship research beyond what files declare.
- Additional ROM regions (EU/JP) and their differing file sets.
- Complete player customisation assembly and equipment permutation logic.
- NPC behaviour, collision, environment reconstruction, gameplay logic: explicitly out of scope.
- ROM modification, repacking, asset editing: explicitly out of scope.

## Known gaps left visible in V1.0

- 2,666 models name a texture they do not show: 2,641 are ambiguous (several archives carry the
  name, so no pick is made) and 24 name 58 textures no archive carries; the gap is reported and
  nothing is substituted. Binding by name (`DqixNsbtxLibrary`) resolved 1,844 of the 4,510.
- 758 sibling `BTX0` members are parsed, but a model binds one sibling only.
- 27 text tables decode as Shift-JIS and have not been visually checked.
- The Models tab, audio panel, movie and text surfaces are covered headlessly; none has been
  viewed on screen by the agent.
