# Handoff from Agent 02 (catalog) to Agent 02 (decoders and exports)

Date: 2026-12-12. Branch: `v1/02-catalog`, head `a5e6748`.

## What is here and proved

**The chain gate.** A model whose archive names an area (a proved chain) takes its texels from that
area's bank load order and from nothing else. A model with no proved chain may fall back to one bank
in the build that carries the exact name.

**The identical-copy rule.** A name that no proved chain bank carries may still bind when every
candidate bank holds byte-identical texture data (SHA-256 over the stored texel bytes, the format,
the size and the palette data). The provenance then reads
`unique-name fallback (N identical banks)`. A candidate that differs is refused.
`DqixNsbtxLibrary.TextureStamp` is the comparison; `DqixNsbtxLibrary.Index` makes loose `.nsbtx`
files and every `.nsbtx` member of every `.ambl` area archive candidates.

**The per-name cache.** A parsed bank (dictionary and palettes, no texels) is keyed `source|stamp`;
the decoded texels are keyed `parsed key|name#palette`. `DqixNsbmd.ReadTex0(..., bool decode = true)`
skips the texel pass for a scan and `DqixNsbmd.PaletteFor` is public. Census: 127 s against 178 s for
the snapshot cache, 22,357 hits of 38,734 requests. With the identical-copy archive scan the same run
costs 199 s to 265 s; the owner accepted that cost and asked for a note in the spec that a warm run
past 300 s makes an archive name index the next speed task.

**VIS-04 material animation.** A model's own folder is its container; NSBTA and NSBTP clips there bind
to the export. `<model>.materials.json` is the standard side-car: material name, frame count, the five
stored channels, the rotation as sin and cos (4096 = 1.0), and the pattern keys with the texture the
model carries and the PNG written for it. The UV transform stays raw because glTF 2.0 has no portable
UV-SRT channel, and applying it needs the material's wrap rule. The owner confirmed this end state on
2026-12-12 and said not to bake per-frame materials and not to export NSBMA colour tracks this pass.
Corpus: 3,397 NSBTA tracks (3,392 bound), 171,620 frames; 244 NSBTP tracks, 5,172 keys, all 5,172
resolving; 0 refused; 1,461 clip files sit in a folder with no model.

## What VIS-04 to VIS-06 still need

- **VIS-05, NITRO cell and screens: not started.** 108 `.NANR` files wait under
  `TEXTURE_2D/pac`; `DqixResourceCatalog.FamilyOf` already names a NANR a cell animation.
  `DqixNitroCell` and `DqixNitroCellView` are untouched. A cell needs NCER (arrangement), NCGR
  (tiles), NCLR (palette) and NANR (frame list) from the same package, and the harness must show the
  frame it draws, not just parse the record.
- **VIS-06, map geometry: not started on this branch.** The app already has an `-MapGeometry` headless
  mode that writes OBJ files and a JSON record for one map; the decoder branch needs the OBJ and MTL
  writer with real triangles and the `.col2` path that master ships, so both agree.
- **Tests.** Every proved rule has a check in `Test-DqixGltfExternalTexture.ps1` (26 checks) and a
  section in `docs/specs/model-texture-binding.md`. Add VIS-05 and VIS-06 rules the same way, never
  only in a work note.

## Files to keep in step

`DqixModelResources.cs` (root, compiled by PowerShell) and `src/DqixDesktop/DqixModelResources.cs`
(built by the app) must stay identical in the new code; `Test-DqixHelperDrift.ps1` compares the review
record. `docs/specs/model-texture-binding.md` holds the rules; `docs/workbench/model-texture-lost-16.md`
holds the 16 models the chain gate took off the borrowed image.

## Commits

- `52c7eea` Export the material clip a model's own container holds.
- `a5e6748` Record the refreshed per-material run and the six labelled models.

## What I need from this branch next

Nothing is blocked. The owner asked for VIS-05 and VIS-06 in that order after VIS-04, and the desktop
work moved to another branch, so this branch can stay on decoders and exports.
