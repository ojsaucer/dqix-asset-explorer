# V1.0 completion audit

Read-only Dragon Quest IX Asset Explorer, audited against the owner's definition: *a resource
family is functionally complete when its assets are discoverable, meaningfully inspectable and
exportable in their original form and, where applicable, a useful standard format.*

Verdicts below are based on measurements recorded in `feature-status.md` and on the headless suites.
Nothing here is a claim about on-screen behaviour: **no GUI surface has been viewed by the agent.**

## Per-family verdict

| Family | Discoverable | Inspectable | Native export | Converted export | Verdict |
| --- | --- | --- | --- | --- | --- |
| Packages (`NARC`, `GPC1`, `GPC2`, nested, LZ10) | yes | member list, stored/decoded sizes, per-member description | one member at a time or whole package | not applicable | **complete** |
| Models (`BMD0`, including map models in `.amdj`) | yes | node/shape/material/texture counts, pose clips, skinned mesh render | `.nsbmd` member bytes | OBJ + MTL + PNG + skeleton JSON, posed OBJ + JSON | **complete**, with normals unskinned |
| Textures (`BTX0`/`NSBTX`, embedded `TEX0`) | yes | format, size, palette count, palette the material names | `.nsbtx` member bytes | PNG per texture | **complete** for models with texels; 194 models name textures no archive carries |
| Animation clips (`BCA0`, `BTP0`, `BMA0`, `BTA0` family) | yes | channel list, frame count, sampled values, clip JSON | member bytes | clip JSON, posed mesh | **complete** for the formats the readers accept |
| Audio (`SDAT`: `SWAR` samples, `STRM` streams) | yes | 726-row list for `bgm.sdat`, codec, duration | member bytes | WAV | **complete** for samples and streams; sequences (`SSEQ`) listed but not played |
| Text resources (`str_*.bin`) | yes | string count, block size, encoding, the strings | member bytes | UTF-8 text + JSON | **complete for text**; the records that bind strings to slots are not interpreted |
| Movies (`MODS`) | yes | frame count, size, fps, codec, keyframe table | frame table JSON + GOP slices | none (no pixel decode) | **container only** - deliberately, see backlog |
| Map archives (`.ambl`/`.amdj`) | yes | member rows describe BMBL, `.dat` text, NSBTX texture counts; `.amdj` holds real `BMD0` models | member bytes | same as models/textures | **complete** except `BMBL` layout |
| Fonts | yes (pack browsable) | the pack holds one 536-byte `.mes` file; no glyph table is present in the game data tree (the only `RTFN` container in the dump is `data/dwc/utility.bin`) | member bytes | none | **raw only, and correctly so** |
| Any other container (`.pac`, `mapt`, `bats`, `bcfg`, unknown signatures) | yes | size + signature + "no interpreter", or the members if it is an archive | original bytes, byte-identical | none | **raw only by design** |

## What genuinely blocks a V1.0 release

1. **No human has seen the GUI.** Every panel, including the new movie/text rows, is covered by
   headless tests only. This is the single largest release risk and cannot be closed by the agent:
   it needs one pass on a machine with the ROM prepared, opening the Models, Audio and All Files
   tabs. Everything else below is smaller than this.
   **Releasing V1.0 now awaits only that pass.** The steps, the correct result for each, and what to
   report are in `gui-pass-checklist.md`; it takes about ten minutes. While writing that checklist
   one gap was found and closed: whole-package export (`ExportSelectedArchive`) existed but no
   control called it, so the movie, text and package export routes had no button. The All Files
   panel now has an **"Export archive..."** button that calls it.
2. **194 models name textures that no archive in the tree carries.** They report the gap and never
   substitute; a user will see a textureless model in those cases. Acceptable for V1.0 if the
   release notes say so.
3. **Text-to-screen binding is not interpreted.** Text tables list strings in order; which string
   belongs to which menu slot is unknown. If "read the game's dialogue in order" is a V1.0 goal, this
   is a blocker; if "extract the strings" is the goal, it is complete.
4. **Video has no picture.** Labelled as container-only in the UI text and docs. Not a blocker
   unless video preview is in V1.0 scope.
5. **Map geometry `BMBL` is uninterpreted.** Its bytes export; its layout does not. The map *models*
   (`BMD0` inside `.amdj`) are fully handled, so this is narrower than it sounds.

## Where the freeze could reasonably move (raised here, not acted on)

- The 194 missing-texture models might be closable by searching sibling archives beyond the model's
  own file. That is new research, not a small fix, and is left alone under the freeze.
- If video preview matters for V1.0, the Mobiclip port estimate in `post-release-backlog.md`
  applies; the audit does not recommend starting it.

## Not in scope and not blocking

Scripts, game logic, NPC behaviour, collision, environment reconstruction, ROM writing, region
support: excluded by the freeze, and nothing in the shipped code depends on them.
