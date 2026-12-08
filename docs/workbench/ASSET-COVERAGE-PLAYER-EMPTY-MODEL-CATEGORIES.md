# Candidate categories for "empty" player archive models (Worker C)

Status: research notes only. Categories below are inferred/candidate/unknown;
none is proven and no game semantics are claimed. Source of truth for
labels: `DqixPlayerAssemblyPart.Status` (`proven`, `inferred`, `candidate`,
`unknown`).

## Sources and anchors

- `chara_pc.gp2`: 796 models, 0 animations (model-only archive).
- `chara_pd.gp2`: 1,117 models, 27 animations (model + animation archive).
- `.bcfg` files: one per animation-bearing container; structure observed but
  not decoded (see `DQIX-MODEL-ANIMATION-RESEARCH.md` section 4).
- Palettes: texture/palette bindings are separate resources; mesh identity
  must be hashed independently of palette.
- Runtime assembly: the game composes parts at runtime; archive membership
  alone is not proof of slot semantics.

## Candidate categories

| Category | Likely source | Evidence status | Confidence | Next research step |
|---|---|---|---|---|
| Base body meshes (torso/limb shells) | `chara_pc.gp2`, `chara_pd.gp2` | inferred | medium | Compare skeleton IDs and vertex counts across both archives |
| Equipment / armor overlays | `chara_pd.gp2` | candidate | low | Inspect material/texture bindings and attachment transforms |
| Hair and face variants | `chara_pc.gp2` | inferred | low | Group by mesh topology and palette slot usage |
| Palette/color variants (same mesh) | palettes | candidate | medium | Hash geometry independently of palette and compare |
| Runtime-assembled composites | runtime assembly | candidate | low | Reproduce one assembly from explicit part selections |
| Empty / no-surface geometry | converter "empty geometry" rejection | inferred | medium | Verify vertex/index counts and bounds per member |
| Animation-target rigs / skeleton-only entries | `chara_pd.gp2` (27 clips) | candidate | low | Match bone counts to model skeletons |
| Shared / reused parts (NPC or monster) | `enemy.gp2` cross-reference | unknown | low | Compare member hashes with enemy archive members |
| Gender / age variants | `chara_pc.gp2` | unknown | low | Inspect skeleton IDs; no naming evidence available |
| BCFG-indexed runtime parts | `.bcfg` | unknown | low | Decode BCFG header/table structure |

## Notes

- "Empty" here means a model member that has no standalone previewable surface
  (or no animation binding) in the current pipeline, not a claim about game
  intent.
- Any category promoted to `proven` requires hash-bound evidence and an
  explicit skeleton-compatibility check (see `DqixPlayerAssemblyCompatibility`).
- No automatic assignment of all 1,000+ multi-model archive members is
  authorized; assignment remains explicit and labeled.
- BCFG decoding is deferred; until decoded it cannot be treated as an
  authoritative assignment table.