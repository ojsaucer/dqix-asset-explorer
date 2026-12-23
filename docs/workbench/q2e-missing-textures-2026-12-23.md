# Missing map textures and blank models: causes and refusals (Agent 2, 2026-12-23)

Branch `work/q2e-missing-textures`, base release head `f97c739` (fetched before this report;
`origin` release was still `a3340cb`, `gitlab-dqix` release was `f97c739`). Worktree:
`C:/Users/johnn/Desktop/dqix-wt/q2e-missing-textures`. Version remains 0.8.0. No product code,
test, model-viewer UI file, drawing or timing was changed. All real-data checks used the read-only
workspace copy `J:/q4-coverage/ws-copy/b-0cf8eb52468f` and the copied ROM data; the raw ROM and
accepted workspace were not modified.

## Completed

- Read-only research first: rechecked the game's zone texture chain in the decomp, then checked
  every one of the 43 remaining missing map-texture entries (after the four earlier format-7 fixes:
  `H05`, `H11`, `X01M05`, `M09M12/m09m12wal01`) against the real `.ambl` and `.amdj` archives.
- Checked all 681 `.ambl` archives' decoded `.nsbtx` banks for every missing texture name, and
  checked own-archive members, `.nsbtx` validity, maplist9 membership, `.dat` region codes and
  duplicate archives. Result: **no area skipped, no NARC member left unpacked, no name mismatch,
  38 entries present only in other areas' banks, 4 names present in no bank, 1 native-rotation
  refusal.** No legal fix exists under the proved own-area-chain rule.
- Ran fresh real-ROM model-raster probes at `f97c739` for `1237`, `3598`, `4790`, `508`, `5054`.
  Found the exact causes of all five; none is a renderer alpha/culling defect and none has a fix
  allowed by the no-drawing-change and model-viewer-file rules.
- No product change was committed. No scratch file remains outside the repository: the temporary
  `VIEWER_USER_DATA/q2e-probe` directory created in the workspace copy by the probes and the
  temporary junction workspace under `%TEMP%\dqix-q2e` were removed and verified absent.

## Verified

### Proved chain rule used for every map row

- `FinishZoneAMBLLoad_02014108` (`references/dqix-matching/src/Combat/Main/func_02014108.cpp`)
  walks the current map's `.ambl` NARC. Pass 0 calls `LoadZoneTextureSet_0201445c` for every
  `.nsbtx` member; pass 1 sends `.dat` to `func_0205e104` (mini-map code), `.bmbl` to the BMBL
  loader, `.bpos` to the BPOS loader. No other archive is opened for textures, except the two
  grotto zone-ID ranges in `QueueZoneAMBLLoad_0201403c` (`Z0%dM01.ambl` / `Z0%dM99.ambl`).
  None of the 30 areas is in those ranges; all 30 are in `maplist9.bin` and each has its own
  `.ambl` and `.amdj`.
- `LoadZoneTextureSet_0201445c` prepends each bank to the zone chain; the BMDJ mask is an
  animation-retarget selector, not a texture selector. `SwitchZone` resets the texture arena and
  `firstModel_418_=NULL`. Therefore binding a bank from another area is not legal.
- All 30 `.ambl` archives decoded cleanly; every stored `.nsbtx` starts with `BTX0`; the only
  members are `.bmbl`, `.dat`, `.bpos` and `.nsbtx` (no omitted texture member). For every one of
  the 42 absent rows, the exact 16-byte texture name and its `_pl` palette name occur in the own
  `.amdj` model's material record (the reason it is requested) but **not** in any own `.ambl`
  bank, and not in any other own `.ambl`/`.amdj` member. Case/substring check in the own banks
  also found no name match. Missing models contain no `TEX0` section, so own-model TEX0 cannot
  supply the image.
- `.dat` opcode `0x68` codes (for example `F01M02`→`F01`, `F56`→`F40`, `B06M10/11`→`C04`,
  `X03M09`→`X03M03`, `R04M05`→`C01`) drive the `.bmmp` mini-map association, not the texture
  chain (see the loader comments in `DqixAreaScenes.cs` around `ReadAreaMapCode`). A texture
  found in the `.dat` region's bank is still outside the proved chain.
- `X04M25.ambl` is byte-for-byte identical to `B07M07.ambl` (SHA-256
  `f9a9fc0e…c002`), and `B07M0702.nsbmd` is byte-identical in both archives; both rows therefore
  report the same missing `x04m23wal06`. The other byte-identical `.ambl` pairs (`S07/S07M07`,
  `B06M03/C04M10`) have no missing-texture rows here.

### Map table (43 entries, 30 areas, 37 distinct texture names)

Cause keys: **A** = absent from own archive chain, present only in other area bank(s);
**B** = absent from own chain and from all 681 `.ambl` banks (no bank in the ROM workspace carries it);
**C** = texture/palette present in own bank, refused by the native-rotation rule.
All rows are **refused**, not fixed: A would require binding outside the proved area chain;
B has no carrier; C is the documented native-rotation refusal kept with the 183 pink materials.

| Area | Model / material | Missing texture | Cause | Evidence (own bank; exact carriers) | Refused reason |
|---|---|---|---|---|---:|
| B02M03 | B02M0300 Material201 | d03m02csl01 | A | own B02M03T1 absent; 8 other banks (B02M02, B02M04, D03M02–07) | cross-area binding not proved |
| B02M03 | B02M0300 Material128 | d03m02str02 | A | own B02M03T1 absent; 6 other banks (B02M04, D03M03–07) | cross-area binding not proved |
| B02M06 | B02M0600 d04m02wak03 | d04m02wak03 | A | own B02M06T1 absent; B02M05, D04M02 | cross-area binding not proved |
| B02M18 | B02M1800 d14m03grd01 | d14m03grd01 | A | own B02M18T1 absent; B02M20, D14M02/03/06/07 | cross-area binding not proved |
| B06M10 | B06M1000 Material30 | c04m00grd03 | A | own B06M10T1 absent; C04/C04M00T1 | cross-area binding not proved |
| B06M11 | B06M1100 Material30 | c04m00grd03 | A | own B06M11T1 absent; C04/C04M00T1 | cross-area binding not proved |
| B06M11 | B06M1100 Material31 | c04m00stn01 | A | own B06M11T1 absent; B06M09, B06M10, C04, D17M07T2 | cross-area binding not proved |
| B07M07 | B07M0702 Mat_x04m23wal06_ | x04m23wal06 | A | own B07M07T1 absent; X04M23/X04M23T1 | cross-area binding not proved |
| C01 | C01M0000 c01grd02 | c01m00grd02 | B | own C01M00T1/T2 absent; 0 banks in all 681 AMBL | no texture in ROM workspace |
| C04M04 | C04M0400 Mat_c04m01wal06 | c04m01wal06 | A | own C04M04T1 absent; C04M02/03/05/06/07/08/09 | cross-area binding not proved |
| C04M07 | C04M0700 Mat_c04m01wal02 | c04m01wal02 | A | own C04M07T1 absent; 10 banks (B06M02/03, C04M01–06/08/10) | cross-area binding not proved |
| C04M09 | C04M0900 Mat_c04m01wal02 | c04m01wal02 | A | own C04M09T1 absent; same 10-bank carrier set | cross-area binding not proved |
| C04M09 | C04M09G2 Mat_c04m01wal02 | c04m01wal02 | A | own C04M09T1 absent; same 10-bank carrier set | cross-area binding not proved |
| D04M02 | D04M0220 d04m03pol01 | d04m03pol01 | A | own D04M02T1 absent; D04M03/D04M03T1 | cross-area binding not proved |
| D04M02 | D04M0224 d04m03pol01 | d04m03pol01 | A | own D04M02T1 absent; D04M03/D04M03T1 | cross-area binding not proved |
| D17M07 | D17M0706 Mat_d17m01wal06 | d17m01wal06 | A | own D17M07T1/T2 absent; B06M05/07, D17M04/05/06 | cross-area binding not proved |
| E01M02 | E01M0200 f02pol01 | f02pol01 | A | own E01M02T1/T2 absent; F02/F02M00T1 | cross-area binding not proved |
| E01M02 | E01M0200 f02pth02 | f02pth02 | A | own E01M02T1/T2 absent; F02/F02M00T1 | cross-area binding not proved |
| E01M04 | E01M0403 t41sdw6 | x02m01sdw03 | A | own E01M04T1/T2 absent; X02M01, X02M02 | cross-area binding not proved |
| E01M06 | E01M0601 m09sdw06 | m09sdw06 | A | own E01M06T1/T2 absent; M09/M09M00T2 | cross-area binding not proved |
| E01M06 | E01M0601 m09sdw07 | m09sdw07 | A | own E01M06T1/T2 absent; M09/M09M00T2 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01clf02_ | f01clf02 | A | own F01M02T1 absent; E01M01, F01, F01M01, F43, M01M12 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01clf08_ | f01clf08 | A | own F01M02T1 absent; F01, F43 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01clf10_ | f01clf10 | A | own F01M02T1 absent; E01M01, F01, F01M01, M01M12 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01grs02_ | f01grs02 | A | own F01M02T1 absent; E01M01, F01, F01M01, F43, M01M12 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01grs06_ | f01grs06 | A | own F01M02T1 absent; E01M01, F01, F01M01, F43, M01M12 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01ham01_ | f01ham01 | A | own F01M02T1 absent; F01/F01M00T1 | cross-area binding not proved |
| F01M02 | F01M0200 M_f01wtr01_1 | f01wtr01 | A | own F01M02T1 absent; F01/F01M00T1 | cross-area binding not proved |
| F01M02 | F01M0200 Mat_f01wtr01_ | f01wtr01 | A | own F01M02T1 absent; F01/F01M00T1 | cross-area binding not proved |
| F06 | F06M0400 Mat_f06pth01 | f06pth01 | B | own F06M00T1 absent; 0 banks in all 681 AMBL | no texture in ROM workspace |
| F56 | F56M1100 tex | tex | A | own F56M00T1 absent; exact16 only F40 and H08 banks | cross-area binding not proved |
| M09M12 | M09M1200 Material7 | m09m01wal01 | A | own M09M12T1 absent; 9 M09 banks (M09M01–03/07–11 chain copies) | cross-area binding not proved |
| M10M03 | M10M0300 Mat_m10m01gds02 | m10m01gds02 | A | own M10M03T1 absent; M10M01/M10M01T1 | cross-area binding not proved |
| M10M06 | M10M0600 Mat_m10m01wal02 | m10m01wal02 | A | own M10M06T1 absent; M10M01, M10M02 | cross-area binding not proved |
| R04M05 | R04M0500 Material648 | r03m01hus01 | A | own R04M05T1 absent; R03M01–06 | cross-area binding not proved |
| S14M04 | S14M04E1 Mat_s14m01wll01_ | s14m01wll01 | C | own S14M04T1 and NSBMD TEX0 carry name; loader says native texture rotation not enabled | native rotation refusal (183 pink exception kept) |
| T02M99 | T02M9900 Mat_t02m01grd05_ | t02m01grd05 | A | own T02M99T1 absent; 10 banks (B05M01–03, T02M01–07) | cross-area binding not proved |
| X03M03 | X03M0303 Mat_x03m03sky02_ | x03m03sky02 | A | own X03M03T1 absent; X03M04/05/06/09 | cross-area binding not proved |
| X03M09 | X03M0900 Mat_x03m09clf01_ | x03m09clf01 | B | own X03M09T1 absent; 0 banks in all 681 AMBL | no texture in ROM workspace |
| X04M08 | X04M0800 Mat_X04_test_ | x04_test01 | B | own X04M08T1 absent; 0 banks in all 681 AMBL | no texture in ROM workspace |
| X04M25 | B07M0702 Mat_x04m23wal06_ | x04m23wal06 | A | archive identical to B07M07; own B07M07T1 absent; X04M23 only | cross-area binding not proved |
| X05M09 | X05M0902 Mat_x05m05win02_ | x05m05win02 | A | own X05M09T1/T2 absent; X05M13/X05M13T1 | cross-area binding not proved |
| Z05M01 | Z05MO01A Mat_z01ds02_ | z01ds02 | A | own Z05M01T1 absent; Z01M01, Z03M01 | cross-area binding not proved |

Count check: A = 38 entries (29 areas), B = 4 entries (4 areas), C = 1 entry (1 area) → 43
entries across 30 areas; 38 + 4 + 1 = 43. Distinct names: 37 (32 A, 4 B, 1 C).

### Model table (5 IDs, current-head real-ROM raster checks)

| ID | Source / geometry | Cause found | Real-ROM evidence at `f97c739` | Fix or refused reason |
|---|---|---|---|---|
| 1237 | `data/effect/ev145000000.chr > ev145000000.nsbmd`; 2 parts, 4 tris each, flat Z=0 | Collapsed bind-pose triangles: every rest triangle has duplicate vertex pairs (3D area ~1e-6); the model is a line/trail effect until posed. Not alpha and not culling. | Rest fill 0 px (wireframe 69 px), even with two-sided and ignore-alpha retries. Clip `ev145000000` (15 frames, 5 tracks) frame 0 still degenerate; mid pose 3,797 px with fitted bounds and 42,298 px with the fixed rest camera. Textures have alpha 0..247, `NativeAlpha=0`, `HasAlpha=True`, single-sided. | Refused: would require playing a clip by default (timing change) or synthesizing rest width; model files are Agent 1's. |
| 3598 | `E01M06.amdj > E01M0602.nsbmd > decoded.nsbmd`; 4 parts × 8 tris, bounds 34.132×1.843×23.973 | Sparse sky/cloud quads: 0.6-unit quads spread over a 34×24 area; at canonical 256×192 yaw 0.5, pitch 0.15 each quad is sub-pixel (screen bbox ~120×16, wireframe 19 px), so no pixel centre lands inside a triangle. Not alpha: ignore-alpha retry also 0 px. | 256×192: 0 px; 512×384: 12 px; 1024×768: 28 px; 2048×1536: 165 px; 256×192 pitch 0.6: 9 px; yaw 2.0: 2 px. Textures 34×34 alpha 0..246, `NativeAlpha=31/0/0/0`, `HasAlpha=True`, single-sided. | Refused: requires higher default render resolution/supersampling/framing or drawing change; model files are Agent 1's. |
| 4790 | `M09.amdj > M09M00DD.nsbmd`; 1 part, 2 tris, vertical door plane | Edge-on at the canonical view yaw: door plane spans (0,1.977,0), (-0.567,1.977,-1.044), (0,0,0), (-0.567,0,-1.044); its plane is parallel to the forward ray at yaw 0.5, projected width 0.2 px. Not alpha and not single-sided culling. | yaw sweep 256×192: yaw 0 → 5,303 px; 0.25 → 2,744; 0.5 → 0; 0.75 → 2,818; yaw 1 → 5,348; 1.5708 → 9,443. `NativeAlpha=31`, `DoubleSided=True`, `HasAlpha=True`, texture 66×66 has 3,058 opaque texels. | Refused: requires camera-yaw/drawing change; model files are Agent 1's. |
| 508 | `data/effect/b010011.chr > b010011.nsbmd`; 5 parts, 154 tris | Native clip collapses every vertex to one point from frame 0 through frame 13, then explodes the mesh; mid frame 10 is zero-area, so 0 px is the true geometry result. Rest mesh is a tiny 0.00025 cluster (radius 0.000187) that the camera zooms into (1,914 px). Not a camera fit issue at mid and not alpha. | Frame sweep with rest camera: frame 10 centre (0,27.75,14), extents 0×0×0 → 0 px; frame 14 extents ~9.9×12.0×22.2 → 0 px; frame 20 extents ~39.5×39.1×23.6 → 0 px. Refit mid camera radius also 0. | Refused: would require changing animation interpretation/timing or repairing native clip; model files are Agent 1's. |
| 5054 | `M12M03.amdj > M12M0303.nsbmd > decoded.nsbmd`; 1 part, 2 tris, material `m01m01fire03_scr` | Missing palette `m01m01fir10_pl`: the own `M12M03T1` bank has texture `m12m01fir10` at index 4 but no palette of that name; no bank in the workspace carries the palette (pink evidence record). Current head renders the documented C-rule pink result rather than a blank: full 4,395 px all pink; production 44×44 thumbnail recipe gives 334 non-background / 265 pink pixels (the earlier audit's list-blank was before the `d9ec965` thumbnail fallback). | `NativeAlpha=31`, `DoubleSided=False`, `HasAlpha=False`; full render 4,395/4,395 pink; `LoadThumbnail` + `ThumbnailRasterOptions(44,44)` 334 px (265 pink), texture count 0 because the material is refused. | Refused: no palette exists to bind; documented 183-pink/117-model exception must stay. |

### Real-ROM check ledger

| Check | Result |
|---|---|
| Read-only data classification of 43 map entries against real `.ambl`/`.amdj` and all 681 banks | **Passed** (43/43 classified; no reader/unpack/unpacked-member/name-mismatch defect; all 43 remain refused) |
| Map render check for fixes | **Skipped** — no product change was made and no map binding is legal |
| Map NARC decode/`BTX0` validation for 30 affected areas | **Passed** (all `.nsbtx` valid; no omitted texture member) |
| 1237 rest blank / mid-pose visible | **Passed** (0 px rest; 3,797 px fitted mid, 42,298 px fixed-rest-camera mid) |
| 3598 sub-pixel diagnosis | **Passed** (0 px at 256×192; 12/28/165 px at 512/1024/2048; alpha retry still 0) |
| 4790 edge-on diagnosis | **Passed** (0 px yaw 0.5; 5,303 px yaw 0 and 2,744–9,443 px at other yaws) |
| 508 mid-pose collapse diagnosis | **Passed** (frame 10 zero extents, 0 px with rest or refit camera) |
| 5054 pink/missing-palette diagnosis | **Passed** (full 4,395 pink; production 44×44 thumbnail 334/265 pink; palette absent) |
| Model render check for fixes | **Skipped** — no allowed product change (would change viewer drawing/camera/timing or model-viewer files) |

## Remaining

- All 43 map entries remain documented refusals. A future change needs an owner decision on a
  proved cross-area/shared-bank rule (for 38 entries), new carrier data (4 names absent from all
  banks), or the native-rotation proof/permission (1 entry `S14M04`).
- The five model cases remain documented diagnoses; no blank/pink model was changed because each
  fix would alter viewer drawing, camera, animation timing, or a model-viewer file owned by
  Agent 1 on `work/q1g-viewer-controls`.
- The 183 pink material parts across 117 models are unchanged, including `5054`; `S14M04`'s
  rotation refusal matches that exception.

## Measurements

- Missing map rows: **43 entries / 30 areas / 37 distinct names** (after excluding the four
  earlier fixed entries). Present only in other area banks: **38 entries / 32 names**. Absent from
  all 681 `.ambl` banks: **4 entries / 4 names** (`c01m00grd02`, `f06pth01`, `x03m09clf01`,
  `x04_test01`). Own-bank rotation refusal: **1 entry / 1 name** (`s14m01wll01`).
- Own-archive scan: all 30 `.ambl` decoded; every `.nsbtx` starts `BTX0`; no extra member kind;
  31 distinct placed models carry the 43 rows (`B07M0702` is shared by `B07M07` and byte-identical
  archive `X04M25`).
- `X04M25.ambl` SHA-256 `f9a9fc0eb71ccb84af01b6eb1c7ad4b90dde271422eb569a7845d47c7407c002`
  equals `B07M07.ambl`; `X04M25.amdj` has the same `B07M0702.nsbmd` member bytes (SHA prefix
  `a7776fa2e7e1`).
- Model raster pixels at 256×192 (background `(28,32,42)`, pink `(230,65,175)`):
  `1237` rest 0 (wire 69), mid 3,797 fitted / 42,298 rest camera; `3598` 0 / 12 / 28 / 165 at
  256 / 512 / 1024 / 2048, pitch 0.6 9, yaw 2.0 2, wire 19; `4790` yaw 0.5 0, yaw 0 5,303,
  yaw 0.25 2,744, 0.75 2,818, yaw 1 5,348, 1.5708 9,443, wire 167; `508` rest 1,914, mid frame 10
  0 (extents 0×0×0), frames 14–20 0; `5054` full 4,395 pink, production thumbnail 334 non-bg /
  265 pink (texture count 0).
- Probe notes: `3598` screen vertex bbox at canonical 256×192 was x 70.3..190.6,
  y 88.5..104.2; `4790` screen x width was 0.2 px at yaw 0.5; `1237` rest bounds
  X ±1.727583, Y ±0.229341, Z 0; `508` rest radius 0.000187425 around
  (0, 13.874932, 6.999990).

## Defects

- No reader defect was proved in the 30 map areas: the reader loads every own `.ambl` bank,
  decodes every `.nsbtx`, and the missing names are truly absent from the own archive chain.
- Map rows A are stale/cross-area material references (or reused battle/credits models) whose
  textures only exist in other areas' archives; binding them would break the proved
  `FinishZoneAMBLLoad` / `LoadZoneTextureSet` chain. Rows B are absent from the ROM workspace.
  Row C is the known bounded-SRT rotation refusal.
- Model defects/observations: `1237` collapsed rest effect (animation-only visibility); `3598`
  sparse sub-pixel sky quads at default framing; `4790` door plane exactly edge-on at canonical
  yaw; `508` native clip collapses to a zero-area point for frames 0–13; `5054` missing palette
  documented C-rule pink failure (current thumbnail fallback makes the 44×44 image non-blank).
- The earlier audit's list-blank for `5054` does not reproduce at `f97c739`: the current
  `ThumbnailRasterOptions` fallback renders 334 px (265 pink) with the production recipe.

## Integration

- Base: `work/q2e-missing-textures` from release head `f97c739` (`gitlab-dqix/release/...`);
  `origin/release/...` remained at `a3340cb`. Both remotes were fetched before this report.
- Product changes: none. No model-viewer UI file (`DqixModelPreview.cs`, `DqixModelGeometry.cs`,
  `DqixModelRaster.cs`, `DqixTextureViewer.cs`, `DqixModelResources.cs` or tests) was touched.
  No version text, drawing, timing or 183-pink behaviour changed; version remains 0.8.0.
- Only this workbench report was added under `docs/workbench/`; no ROM, accepted workspace,
  archive snapshot or tag was changed. The temporary probe cache outside the repo was removed.
- Push target: `work/q2e-missing-textures` to both `origin` and `gitlab-dqix`.

## Next action

- Jay/owner decision needed before any code change: authorize a proved shared/cross-area bank
  rule for the 38 A entries, obtain carrier data for the 4 B names, or enable the bounded-SRT
  rotation proof for `S14M04`. For models, authorize a drawing/camera/timing change or an
  Agent 1 viewer change if any of `1237`, `3598`, `4790`, `508` is to be made visible; `5054`
  stays pink unless a palette carrier is proved. No further legal fix remains on this branch.

## Blockers

- A (38 entries): no legal own-chain carrier; cross-area binding is prohibited by the proved
  zone chain.
- B (4 names): absent from all 681 `.ambl` banks and all own archive members; no ROM carrier to
  bind.
- C (`S14M04`): native rotation is refused by the bounded-SRT proof and shared model-viewer
  code is owned by Agent 1; 183 pink exceptions must stay.
- Models: no-drawing/timing-change rule and Agent 1's model-viewer files block fixes for
  `1237`, `3598`, `4790`, `508`; `5054` has no palette carrier.
