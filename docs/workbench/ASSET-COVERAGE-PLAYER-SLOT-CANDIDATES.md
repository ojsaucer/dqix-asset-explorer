# Candidate slot mappings for player assembly (Worker C)

Status: research notes only. All mappings are inferred/candidate/unknown; no game
semantics are claimed. Labels follow `DqixPlayerAssemblyPart.Status`
(`proven`, `inferred`, `candidate`, `unknown`).

## Sources and anchors

- `chara_pc.gp2`: 796 models, 0 animations (model-only archive).
- `chara_pd.gp2`: 1,117 models, 27 animations (model + animation archive).
- `.bcfg` files: one per animation-bearing container; structure observed but not
  decoded.
- Palettes: separate texture/palette resources; mesh identity hashed independently
  of palette.
- Runtime assembly: the game composes parts at runtime; archive membership alone is
  not proof of slot semantics.

## Candidate slot mappings

| Slot | Candidate source | Status | Confidence | Evidence required before promotion |
|---|---|---|---|---|
| body | `chara_pc.gp2`, `chara_pd.gp2` | inferred | medium | Skeleton ID match; vertex/index/bounds hash; geometry hash independent of palette/material |
| face | `chara_pc.gp2` | inferred | low | Mesh-topology grouping; palette slot usage; skeleton compatibility |
| hair | `chara_pc.gp2` | inferred | low | Mesh-topology grouping; palette slot usage; runtime hair/skin/eye overrides are not static proof |
| equipment | `chara_pd.gp2` | candidate | low | Material/texture bindings; attachment transforms; skeleton compatibility |
| palette | palettes (separate resources) | candidate | medium | Geometry hash independent of palette; material-index binding; no guessed appearance variants |

## Skeleton compatibility

- A part is attachable only when its `SkeletonId` matches the target skeleton, or a
  recorded `DqixPlayerAssemblyCompatibility` entry marks it compatible with a stated
  reason and confidence.
- `chara_pd.gp2` animation clips (27) are same-container multi-model and cannot be
  assigned per model without additional evidence; excluded unless explicitly selected
  by the user.
- Bone counts and joint ordering must be compared; same skeleton ID alone is not
  proof.

## Transforms

- Part bindings carry offset (X/Y/Z) and scale (X/Y/Z); a zero scale component is
  rejected.
- Attachment transforms are candidate data until verified against a reproduced
  assembly.
- Transforms are never inferred from filename or visual similarity.

## Explicit user selection

- Assembly uses only explicitly selected part IDs; no hidden automatic selection of
  ambiguous parts.
- Animation clips attach only when evidence or explicit user selection supports them.
- User-selected assemblies are labelled `user-selected` provenance and do not become
  `proven` semantics.
- No complete player is invented from visually similar parts.

## Evidence requirements (promotion to `proven`)

1. Source hash (SHA256) for part and archive.
2. Geometry hash independent of palette/material.
3. Skeleton compatibility record with reason and confidence.
4. Attachment transform verified in a reproduced assembly.
5. Explicit, hash-bound fixture (see `player-assembly-minimal.json`).

## Non-claims

- No slot above is proven; filenames and archive membership do not prove slot
  semantics.
- BCFG files are undecoded and are not an authoritative assignment table.
- Runtime palette overrides (hair/skin/eye) do not prove static palette files or
  appearance variants.