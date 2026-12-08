# Traced player model compatibility

Date: 2026-10-22. Research-only, read-only report for the ten members named by
the runtime trace. Status words are **proven**, **inferred**, **candidate**, and
**unknown**; a valid Nitro parse is not by itself a player-slot proof.

## Sources and method

- Runtime evidence: `%LOCALAPPDATA%\Temp\opencode\asset-coverage-runtime-validation-20261022\all-equipment-runtime.json`, `player-equipment-evidence.json`, `weapon-shield-runtime.json`, and `rusty-sword-runtime.json`.
- Archive: `chara_pc.gp2`, USA player archive, SHA-256 `7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5`; inventory total 1,373 members (796 NSBMD, 551 NSBTX, 26 CHR).
- Existing readers: `DqixGpcVerifier.cs` (member extraction/hash), `DqixTextureEvidence.cs` (bounded BMD0/BTX0/material dictionaries), and `Test-DqixNativeGeometryEvidence.cs` (MDL0 shapes, primitive counts, SBC skin terms). The per-member pass is retained at `...\asset-coverage-runtime-validation-20261022\nsb-target-inspection.json`.
- Runtime paths were captured by DeSmuME Lua hooks; visible equipment names and screenshot/save-state changes are **candidate** semantic evidence, not an authoritative object-table mapping.

## Archive/member identity

| member | index / offset | stored / decoded bytes | decoded SHA-256 | trace slot / status |
|---|---:|---:|---|---|
| `p_w024.nsbmd` | 889 / 1,569,388 | 1,135 / 1,748 | `d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c` | Rusty Sword, weapon **candidate** |
| `p_s009.nsbmd` | 746 / 1,527,164 | 646 / 936 | `0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6` | Rusty Shield, shield **candidate** |
| `p_h030b.nsbmd` | 372 / 917,308 | 527 / 904 | `bff55b6e6fe6e5e7d9a4a152d1fadd9f0af5bfdd9a7cd3dba2264998354f66b4` | Alefgard helm, hat **candidate** |
| `p_h030a.nsbtx` | 1,348 / 916,856 | 451 / 708 | `a840289651427ad25209938e72dc4d149e29b7fb730a369dea1330b8a2de8f65` | helm texture, external join **candidate** |
| `p_m193.nsbmd` | 144 / 1,141,960 | 1,701 / 3,844 | `c5ca5ba1b8996b4321478c5a8eab30cd30b2ed39d8d1099485204e771375d5ea` | hat-trace companion, semantic role **unknown** |
| `p_b162.nsbmd` | 808 / 427,240 | 3,828 / 8,696 | `de1e6c1432b666f3cd2dbaf0fb6ba3fe850fb3d90eb8094e603d18c55711b66e` | Dragon warrior armour, chest **candidate** |
| `p_g286.nsbtx` | 212 / 884,528 | 193 / 260 | `880f87bfb38220b5fd5deeb4efa857ed4694b6cf2551ba619bd8eb5b0e2b4f39` | Dragon warrior gloves, hands **candidate** |
| `p_b209.nsbmd` | 576 / 528,072 | 3,620 / 8,756 | `5d1c8e226ae8a266f5d1c5b5c89c16c920f9543b5b3f096c25f7c2b427a3ee84` | Dragon warrior trousers, legs **candidate** |
| `p_p256.nsbmd` | 1,320 / 1,432,380 | 2,138 / 4,908 | `1a02639757077b7a6e3c654d89182a728d17b265ae805e9e34754d3c8aa50de8` | legs-trace companion, semantic role **unknown** |
| `p_r120.nsbtx` | 246 / 1,509,820 | 195 / 260 | `ded455d5535d64deb15e9da02c29f13b75d6eac4b12cc38f7decb7d911ebae46` | Celestial shoes, shoes **candidate** |

## Native model and texture evidence

| member | parsed model evidence | material/texture evidence | compatibility label |
|---|---|---|---|
| `p_w024` | 1 model, 1 shape, 48 declared/parsed vertices, 19 polygons, 1 object; no SBC skin terms | `p_w024_00` / `p_w024_00_pl` | geometry/material **proven**; slot **candidate**; external image bytes not resolved |
| `p_s009` | 1 model, 1 shape, 6 vertices, 2 polygons, 1 object; no skin terms | `p_s009_00` / `p_s009_00_pl` | geometry/material **proven**; slot **candidate** |
| `p_h030b` | 1 model, 1 shape, 32 vertices, 16 polygons, 1 object; no skin terms | `p_h030a_00` / `p_h030a_00_pl` | model binding **proven**; external pair **candidate** |
| `p_h030a` | BTX0: one 32x32 format-3 image (512 bytes), one 32-byte palette; names `p_h030a_00`, `p_h030a_00_pl` | exact raw/display names match the BMD binding | model-to-texture name join **proven**; game-time attachment **candidate** |
| `p_m193` | 1 model, 3 shapes, 90 declared vertices, 41 polygons, 1 object; no skin terms | `p_m193_00` and `_01` with matching palettes; material 2 reuses `_00` | native parse/material **proven**; hat relationship **unknown** |
| `p_b162` | 1 model, 4 shapes, 194 vertices, 97 polygons, 14 objects; skin terms at store slots 10 and 13, 2 terms each, 128/128 | `a_b162_00`, `a_b162_01`, then `a_b162_00`, and `p_a000_00`; all have palette names | geometry/material **proven**; external texture resolution **candidate** |
| `p_g286` | not a model; BTX0 one 8x16 format-3 image (64 bytes) plus 32-byte palette, names `p_a000_00` / `_pl` | no inspected BMD requests this exact texture in the traced set | texture **proven**; gloves attachment **unknown/candidate** |
| `p_b209` | 1 model, 3 shapes, 180 vertices, 88 polygons, 14 objects; skin slots 5, 8, 15, each 2 terms at 128/128 | `a_b209_00` twice and `p_a000_00`; matching palette names | geometry/material **proven**; legs slot **candidate** |
| `p_p256` | 1 model, 2 shapes, 140 vertices, 64 polygons, 14 objects; skin slots 2 and 5, each 2 terms at 128/128 | `p_p256_00`, then `p_r000_00`, with palette names | geometry/material **proven**; legs companion **unknown** |
| `p_r120` | not a model; BTX0 one 8x16 format-3 image (64 bytes) plus 32-byte palette, names `p_r000_00` / `_pl` | name matches `p_p256` material 1, but no shoes model was inspected | texture **proven**; shoes attachment **candidate** |

## Animation, skeleton, and bone gaps

- No NSBCA/NSBTA/NSBMA/NSBTP/BCFG member was among these ten, and no animation
  was applied or frame-sampled. Animation compatibility is therefore **unknown**
  for every row; runtime visibility is not animation proof.
- Numeric SBC evidence is present only in `p_b162`, `p_b209`, and `p_p256`.
  The readers prove bounded joint/object references and 128/128 two-term skin
  weights, but do not expose authoritative native joint names, hierarchy,
  canonical skeleton IDs, rest/bind matrices, or cross-model equivalence.
- `objects = 14` is structural evidence, not proof that these parts share the
  player skeleton. The remaining one-object models have no parsed skin terms;
  whether they are rigidly attached and to which parent bone is **unknown**.
- Required next evidence is a runtime matrix/bone capture for each part,
  exact target-model skeleton comparison, and sampled NSBCA application with no
  rejected targets. Filename prefixes, archive order, visual similarity, and
  runtime kind values do not close those gaps.

## Conclusion

All ten members are exact, hash-bound archive leaves with valid BMD0/BTX0
structure. Geometry and local material dictionaries are **proven** where the
reader parsed them. The trace supports the listed visible-item associations as
**candidate**; it does not prove complete player assembly. The only exact
cross-member model/texture name resolution in this set is `p_h030b` to
`p_h030a`; `p_r120` similarly supplies the `p_r000_00` names requested by
`p_p256`, but its shoes meaning remains **candidate**. No code, ROM, or game
asset in the repository was modified.
