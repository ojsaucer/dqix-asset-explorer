# Missing map textures and blank models: causes, proved cross-area rule and refusals (Agent 2, 2026-12-23)

Branch `work/q2e-missing-textures`, rebased onto the newest release head `1655da0`
(`gitlab-dqix` release branch, which includes `f97c739`, the q1g viewer-controls merge
`5c83424` and the q3f gate-honesty merge `f173c57`; `origin` release branch remained at
`a3340cb`). The earlier docs commit was rebased to `c4b7c7c`; this report and the code/tests are
committed on top. Worktree: `C:/Users/johnn/Desktop/dqix-wt/q2e-missing-textures`. Version remains
0.8.0. All real-data checks used a local copy of the read-only prepared workspace map tree under
the worktree scratch directory; the raw ROM, accepted workspace and external prepared workspace
were not modified.

## Completed

- Fetched both release heads, rebased the branch and docs commit onto `1655da0`, then implemented
  the narrow cross-area identical-copy fallback in `src/DqixDesktop/Maps/DqixAreaScenes.cs`.
- Rechecked the game-side loader evidence: the decompiled loader has no cross-zone texture lookup.
  `QueueZoneAMBLLoad_0201403c` loads only the current area's `.ambl`; `FinishZoneAMBLLoad_02014108`
  loads that archive's `.nsbtx` members in archive order; `LoadZoneTextureSet_0201445c` prepends the
  zone chain; `SwitchZone` resets the texture arena. The data proof is different: the same exact
  16-byte texture name occurs with identical stored texture content and identical decoded image
  bytes for the material palette in two or more independent area banks, aligned with the existing
  VIS-07b identical-copy rule in `docs/specs/model-texture-binding.md`.
- Applied the narrow rule to every one of the 43 remaining missing map-texture rows against all
  681 `.ambl` archives (737 banks):
  - **21 rows (19 distinct names, 15 areas) covered**: exact name in >=2 independent banks; every
    carrier has one texture content identity, one palette carrier, and one decoded image identity.
  - **22 rows refused**: 15 single-bank-only rows, 2 multi-bank-different-copy rows
    (`F56/tex`, `M09M12/m09m01wal01`), 4 names absent from every bank, and `S14M04` native-rotation
    refusal. No name similarity, nearest match, or single-copy fallback is used.
- The fallback exposes only the proved texture and palette pair to the frame builder. A donor bank
  cannot supply any other texture or palette without its own proof. Own-chain textures keep
  precedence, so `S14M04` is never offered to the fallback.
- Updated `scripts/Test-DqixAreaScenes.ps1` with rom-free rule assertions and real checks for the
  bound Z05M01 entry and the refused B07M07, M09M12, C01 and S14M04 cases; updated its map-panel UI
  test to expect Z05M01 with no missing texture and to select the still-refused B07M07 entry.
- Updated `tests/v1-01/Test-DqixMapSceneExport.ps1` for Z05M01: 16 images, the cross-area source
  provenance, no missing-texture entry and no missing marker.
- Proved the fix on the real ROM workspace: loaded all 30 affected areas and every one of the 43
  rows; 21 covered rows PASS with a bound PNG and pixel-changing texture render, 22 refused rows
  PASS with their proof reason. No model-viewer file owned by Agent 1 was touched; the 183 pink
  materials, rendering decisions and version 0.8.0 are unchanged.

## Verified

### Game-side evidence and rule boundary

- The vendor loader proves what the game itself opens for a zone, but it does not provide a
  cross-zone name lookup. Cross-area binding therefore cannot be justified by a loader lookup. It
  is limited to the case where the ROM data itself proves identical copies: the exact material
  texture name is present in two or more independent area banks, all carrying the same stored
  texture bytes/format/size (`DqixTextureEvidence.ContentIdentity`) and the same decoded RGBA image
  for the material palette (`DqixTextureEvidence.Decode`). This is the same identical-copy proof
  shape already used by VIS-07b, not a name search.
- `CrossAreaBinding(texture, palette, candidates)` refuses when there are zero carriers, one
  carrier, a carrier missing the texture or palette identity, differing texture identities, or
  differing palette/image identities. For >=2 identical carriers it returns the label
  `cross-area identical-copy fallback (N identical banks): <minimum source>` using ordinal source
  order for determinism.
- `TryCrossAreaDonor` scans all top-level `.ambl` archives in the map folder, records each exact
  texture name per area/member bank, validates the exact texture and palette on every carrier,
  caches refusals, and inserts only the proved texture/palette pair into the model's donors. The
  existing own-chain donors (model TEX0 first, then own `.ambl` banks) remain first; a name already
  present in the own chain never enters the fallback. Refusal text is appended to the existing
  missing-texture detail so the reason is visible in the panel and report.

### Covered map entries (21 rows / 19 distinct names / 15 areas)

| Area | Model / material | Texture | Carrier check across 681 `.ambl` | Rule result | Real-ROM probe |
|---|---|---|---|---|---|
| B02M03 | B02M0300 Material201 | d03m02csl01 | 8 banks, all texture and image identities identical: B02M02/B02M02T1.nsbtx, B02M04/B02M04T1.nsbtx, D03M02/D03M02T1.nsbtx, D03M03/D03M03T1.nsbtx, D03M04/D03M04T1.nsbtx, D03M05/D03M05T1.nsbtx, D03M06/D03M06T1.nsbtx, D03M07/D03M07T1.nsbtx | COVERED: cross-area identical-copy fallback (8 identical banks): B02M02/B02M02T1.nsbtx | area-placement (phase 0, diff 2 px, frame 3685 px) |
| B02M03 | B02M0300 Material128 | d03m02str02 | 6 banks, all texture and image identities identical: B02M04/B02M04T1.nsbtx, D03M03/D03M03T1.nsbtx, D03M04/D03M04T1.nsbtx, D03M05/D03M05T1.nsbtx, D03M06/D03M06T1.nsbtx, D03M07/D03M07T1.nsbtx | COVERED: cross-area identical-copy fallback (6 identical banks): B02M04/B02M04T1.nsbtx | area-placement (phase 0, diff 2 px, frame 3081 px) |
| B02M06 | B02M0600 d04m02wak03 | d04m02wak03 | 2 banks, all texture and image identities identical: B02M05/B02M05T1.nsbtx, D04M02/D04M02T1.nsbtx | COVERED: cross-area identical-copy fallback (2 identical banks): B02M05/B02M05T1.nsbtx | area-placement (phase 0, diff 10 px, frame 1426 px) |
| B02M18 | B02M1800 d14m03grd01 | d14m03grd01 | 5 banks, all texture and image identities identical: B02M20/B02M20T1.nsbtx, D14M02/D14M02T1.nsbtx, D14M03/D14M03T1.nsbtx, D14M06/D14M06T1.nsbtx, D14M07/D14M07T1.nsbtx | COVERED: cross-area identical-copy fallback (5 identical banks): B02M20/B02M20T1.nsbtx | area-part (phase 0, diff 29 px, frame 11091 px) |
| B06M11 | B06M1100 Material31 | c04m00stn01 | 4 banks, all texture and image identities identical: B06M09/B06M09T1.nsbtx, B06M10/B06M10T1.nsbtx, C04/C04M00T1.nsbtx, D17M07/D17M07T2.nsbtx | COVERED: cross-area identical-copy fallback (4 identical banks): B06M09/B06M09T1.nsbtx | area-placement (phase 0, diff 1 px, frame 3192 px) |
| C04M04 | C04M0400 Mat_c04m01wal06 | c04m01wal06 | 7 banks, all texture and image identities identical: C04M02/C04M02T1.nsbtx, C04M03/C04M03T1.nsbtx, C04M05/C04M05T1.nsbtx, C04M06/C04M06T1.nsbtx, C04M07/C04M07T1.nsbtx, C04M08/C04M08T1.nsbtx, C04M09/C04M09T1.nsbtx | COVERED: cross-area identical-copy fallback (7 identical banks): C04M02/C04M02T1.nsbtx | area-placement (phase 0, diff 136 px, frame 1428 px) |
| C04M07 | C04M0700 Mat_c04m01wal02 | c04m01wal02 | 10 banks, all texture and image identities identical: B06M02/B06M02T1.nsbtx, B06M03/B06M03T1.nsbtx, C04M01/C04M01T1.nsbtx, C04M02/C04M02T1.nsbtx, C04M03/C04M03T1.nsbtx, C04M04/C04M04T1.nsbtx, C04M05/C04M05T1.nsbtx, C04M06/C04M06T1.nsbtx, C04M08/C04M08T1.nsbtx, C04M10/B06M03T1.nsbtx | COVERED: cross-area identical-copy fallback (10 identical banks): B06M02/B06M02T1.nsbtx | area-placement (phase 0, diff 1 px, frame 2504 px) |
| C04M09 | C04M0900 Mat_c04m01wal02 | c04m01wal02 | 10 banks, all texture and image identities identical: B06M02/B06M02T1.nsbtx, B06M03/B06M03T1.nsbtx, C04M01/C04M01T1.nsbtx, C04M02/C04M02T1.nsbtx, C04M03/C04M03T1.nsbtx, C04M04/C04M04T1.nsbtx, C04M05/C04M05T1.nsbtx, C04M06/C04M06T1.nsbtx, C04M08/C04M08T1.nsbtx, C04M10/B06M03T1.nsbtx | COVERED: cross-area identical-copy fallback (10 identical banks): B06M02/B06M02T1.nsbtx | area-placement (phase 0, diff 1 px, frame 2162 px) |
| C04M09 | C04M09G2 Mat_c04m01wal02 | c04m01wal02 | 10 banks, all texture and image identities identical: B06M02/B06M02T1.nsbtx, B06M03/B06M03T1.nsbtx, C04M01/C04M01T1.nsbtx, C04M02/C04M02T1.nsbtx, C04M03/C04M03T1.nsbtx, C04M04/C04M04T1.nsbtx, C04M05/C04M05T1.nsbtx, C04M06/C04M06T1.nsbtx, C04M08/C04M08T1.nsbtx, C04M10/B06M03T1.nsbtx | COVERED: cross-area identical-copy fallback (10 identical banks): B06M02/B06M02T1.nsbtx | isolated-part-hidden (phase hidden, diff 302 px, frame 302 px) |
| D17M07 | D17M0706 Mat_d17m01wal06 | d17m01wal06 | 5 banks, all texture and image identities identical: B06M05/B06M05T1.nsbtx, B06M07/B06M07T1.nsbtx, D17M04/D17M04T1.nsbtx, D17M05/D17M05T1.nsbtx, D17M06/D17M06T1.nsbtx | COVERED: cross-area identical-copy fallback (5 identical banks): B06M05/B06M05T1.nsbtx | area-placement (phase 0, diff 66 px, frame 2160 px) |
| E01M04 | E01M0403 t41sdw6 | x02m01sdw03 | 2 banks, all texture and image identities identical: X02M01/X02M01T1.nsbtx, X02M02/X02M02T1.nsbtx | COVERED: cross-area identical-copy fallback (2 identical banks): X02M01/X02M01T1.nsbtx | area-placement (phase 0, diff 1 px, frame 18926 px) |
| F01M02 | F01M0200 Mat_f01clf02_ | f01clf02 | 5 banks, all texture and image identities identical: E01M01/E01M01T1.nsbtx, F01/F01M00T1.nsbtx, F01M01/F01M01T1.nsbtx, F43/F43M00T1.nsbtx, M01M12/M01M12T1.nsbtx | COVERED: cross-area identical-copy fallback (5 identical banks): E01M01/E01M01T1.nsbtx | isolated-part-hidden (phase hidden, diff 633 px, frame 633 px) |
| F01M02 | F01M0200 Mat_f01clf08_ | f01clf08 | 2 banks, all texture and image identities identical: F01/F01M00T1.nsbtx, F43/F43M00T1.nsbtx | COVERED: cross-area identical-copy fallback (2 identical banks): F01/F01M00T1.nsbtx | isolated-part-hidden (phase hidden, diff 329 px, frame 329 px) |
| F01M02 | F01M0200 Mat_f01clf10_ | f01clf10 | 4 banks, all texture and image identities identical: E01M01/E01M01T1.nsbtx, F01/F01M00T1.nsbtx, F01M01/F01M01T1.nsbtx, M01M12/M01M12T1.nsbtx | COVERED: cross-area identical-copy fallback (4 identical banks): E01M01/E01M01T1.nsbtx | isolated-part-hidden (phase hidden, diff 340 px, frame 328 px) |
| F01M02 | F01M0200 Mat_f01grs02_ | f01grs02 | 5 banks, all texture and image identities identical: E01M01/E01M01T1.nsbtx, F01/F01M00T1.nsbtx, F01M01/F01M01T1.nsbtx, F43/F43M00T1.nsbtx, M01M12/M01M12T1.nsbtx | COVERED: cross-area identical-copy fallback (5 identical banks): E01M01/E01M01T1.nsbtx | isolated-part-hidden (phase hidden, diff 469 px, frame 469 px) |
| F01M02 | F01M0200 Mat_f01grs06_ | f01grs06 | 5 banks, all texture and image identities identical: E01M01/E01M01T1.nsbtx, F01/F01M00T1.nsbtx, F01M01/F01M01T1.nsbtx, F43/F43M00T1.nsbtx, M01M12/M01M12T1.nsbtx | COVERED: cross-area identical-copy fallback (5 identical banks): E01M01/E01M01T1.nsbtx | isolated-part-hidden (phase hidden, diff 95 px, frame 55 px) |
| M10M06 | M10M0600 Mat_m10m01wal02 | m10m01wal02 | 2 banks, all texture and image identities identical: M10M01/M10M01T1.nsbtx, M10M02/M10M02T1.nsbtx | COVERED: cross-area identical-copy fallback (2 identical banks): M10M01/M10M01T1.nsbtx | area-placement (phase 0, diff 46 px, frame 2061 px) |
| R04M05 | R04M0500 Material648 | r03m01hus01 | 6 banks, all texture and image identities identical: R03M01/R03M01T1.nsbtx, R03M02/R03M02T1.nsbtx, R03M03/R03M03T1.nsbtx, R03M04/R03M04T1.nsbtx, R03M05/R03M05T1.nsbtx, R03M06/R03M06T1.nsbtx | COVERED: cross-area identical-copy fallback (6 identical banks): R03M01/R03M01T1.nsbtx | area-placement (phase 0, diff 12 px, frame 3336 px) |
| T02M99 | T02M9900 Mat_t02m01grd05_ | t02m01grd05 | 10 banks, all texture and image identities identical: B05M01/B05M01T1.nsbtx, B05M02/B05M02T1.nsbtx, B05M03/B05M03T1.nsbtx, T02M01/T02M01T1.nsbtx, T02M02/T02M02T1.nsbtx, T02M03/T02M03T1.nsbtx, T02M04/T02M04T1.nsbtx, T02M05/T02M05T1.nsbtx, T02M06/T02M06T1.nsbtx, T02M07/T02M07T1.nsbtx | COVERED: cross-area identical-copy fallback (10 identical banks): B05M01/B05M01T1.nsbtx | area-part (phase 0, diff 6 px, frame 19190 px) |
| X03M03 | X03M0303 Mat_x03m03sky02_ | x03m03sky02 | 4 banks, all texture and image identities identical: X03M04/X03M04T1.nsbtx, X03M05/X03M05T1.nsbtx, X03M06/X03M06T1.nsbtx, X03M09/X03M09T1.nsbtx | COVERED: cross-area identical-copy fallback (4 identical banks): X03M04/X03M04T1.nsbtx | isolated-part-hidden (phase hidden, diff 450 px, frame 450 px) |
| Z05M01 | Z05MO01A Mat_z01ds02_ | z01ds02 | 2 banks, all texture and image identities identical: Z01M01/Z01M01T1.nsbtx, Z03M01/Z03M01T1.nsbtx | COVERED: cross-area identical-copy fallback (2 identical banks): Z01M01/Z01M01T1.nsbtx | isolated-part-occluded (phase 0, diff 3340 px, frame 19200 px) |

### Refused map entries (22 rows / 18 distinct names / 16 areas)

| Area | Model / material | Texture | Carrier check across 681 `.ambl` | Rule result | Real-ROM probe |
|---|---|---|---|---|---|
| B06M10 | B06M1000 Material30 | c04m00grd03 | 1 bank only: C04/C04M00T1.nsbtx | REFUSED: single-bank copy (C04/C04M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| B06M11 | B06M1100 Material30 | c04m00grd03 | 1 bank only: C04/C04M00T1.nsbtx | REFUSED: single-bank copy (C04/C04M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| B07M07 | B07M0702 Mat_x04m23wal06_ | x04m23wal06 | 1 bank only: X04M23/X04M23T1.nsbtx | REFUSED: single-bank copy (X04M23/X04M23T1.nsbtx); single copy elsewhere is refused | refused as expected |
| C01 | C01M0000 c01grd02 | c01m00grd02 | 0 banks in 681 .ambl archives / 737 banks | REFUSED: no area archive bank carries the name | refused as expected |
| D04M02 | D04M0220 d04m03pol01 | d04m03pol01 | 1 bank only: D04M03/D04M03T1.nsbtx | REFUSED: single-bank copy (D04M03/D04M03T1.nsbtx); single copy elsewhere is refused | refused as expected |
| D04M02 | D04M0224 d04m03pol01 | d04m03pol01 | 1 bank only: D04M03/D04M03T1.nsbtx | REFUSED: single-bank copy (D04M03/D04M03T1.nsbtx); single copy elsewhere is refused | refused as expected |
| E01M02 | E01M0200 f02pol01 | f02pol01 | 1 bank only: F02/F02M00T1.nsbtx | REFUSED: single-bank copy (F02/F02M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| E01M02 | E01M0200 f02pth02 | f02pth02 | 1 bank only: F02/F02M00T1.nsbtx | REFUSED: single-bank copy (F02/F02M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| E01M06 | E01M0601 m09sdw06 | m09sdw06 | 1 bank only: M09/M09M00T2.nsbtx | REFUSED: single-bank copy (M09/M09M00T2.nsbtx); single copy elsewhere is refused | refused as expected |
| E01M06 | E01M0601 m09sdw07 | m09sdw07 | 1 bank only: M09/M09M00T2.nsbtx | REFUSED: single-bank copy (M09/M09M00T2.nsbtx); single copy elsewhere is refused | refused as expected |
| F01M02 | F01M0200 Mat_f01ham01_ | f01ham01 | 1 bank only: F01/F01M00T1.nsbtx | REFUSED: single-bank copy (F01/F01M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| F01M02 | F01M0200 M_f01wtr01_1 | f01wtr01 | 1 bank only: F01/F01M00T1.nsbtx | REFUSED: single-bank copy (F01/F01M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| F01M02 | F01M0200 Mat_f01wtr01_ | f01wtr01 | 1 bank only: F01/F01M00T1.nsbtx | REFUSED: single-bank copy (F01/F01M00T1.nsbtx); single copy elsewhere is refused | refused as expected |
| F06 | F06M0400 Mat_f06pth01 | f06pth01 | 0 banks in 681 .ambl archives / 737 banks | REFUSED: no area archive bank carries the name | refused as expected |
| F56 | F56M1100 tex | tex | 2 banks, 2 texture identities/2 images: F40/F40M00T1.nsbtx, H08/H08M01T1.nsbtx | REFUSED: area banks carry different texture bytes | refused as expected |
| M09M12 | M09M1200 Material7 | m09m01wal01 | 9 banks, 2 texture identities/2 images: M09M01/M09M01T1.nsbtx, M09M02/M09M01T1.nsbtx, M09M02/M09M02T1.nsbtx, M09M03/M09M03T1.nsbtx, M09M07/M09M07T1.nsbtx, M09M08/M09M08T1.nsbtx, M09M09/M09M09T1.nsbtx, M09M10/M09M10T1.nsbtx, M09M11/M09M11T1.nsbtx | REFUSED: area banks carry different texture bytes | refused as expected |
| M10M03 | M10M0300 Mat_m10m01gds02 | m10m01gds02 | 1 bank only: M10M01/M10M01T1.nsbtx | REFUSED: single-bank copy (M10M01/M10M01T1.nsbtx); single copy elsewhere is refused | refused as expected |
| S14M04 | S14M04E1 Mat_s14m01wll01_ | s14m01wll01 | own S14M04/S14M04T1.nsbtx carries the name and palette; rotation refused | REFUSED: native texture rotation is not enabled in the bounded SRT proof | refused as expected |
| X03M09 | X03M0900 Mat_x03m09clf01_ | x03m09clf01 | 0 banks in 681 .ambl archives / 737 banks | REFUSED: no area archive bank carries the name | refused as expected |
| X04M08 | X04M0800 Mat_X04_test_ | x04_test01 | 0 banks in 681 .ambl archives / 737 banks | REFUSED: no area archive bank carries the name | refused as expected |
| X04M25 | B07M0702 Mat_x04m23wal06_ | x04m23wal06 | 1 bank only: X04M23/X04M23T1.nsbtx | REFUSED: single-bank copy (X04M23/X04M23T1.nsbtx); single copy elsewhere is refused | refused as expected |
| X05M09 | X05M0902 Mat_x05m05win02_ | x05m05win02 | 1 bank only: X05M13/X05M13T1.nsbtx | REFUSED: single-bank copy (X05M13/X05M13T1.nsbtx); single copy elsewhere is refused | refused as expected |

Counts: covered 21 + refused 22 = 43 rows; covered 19 + refused 18 = 37 distinct names (no name
appears in both groups); 15 covered areas + 17 refused areas, with `B06M11` and `F01M02` present in
both sets, = 30 distinct areas. The 22 refused rows split as:
15 single-bank-only absent-own-chain rows, 2 multi-bank-different-copy rows, 4 absent-from-all-bank
rows, and 1 own-bank native-rotation row (`S14M04`).

### Model table (5 IDs, current-head real-ROM raster checks)

| ID | Source / geometry | Cause found | Real-ROM evidence at `f97c739`/rebased base | Fix or refused reason |
|---|---|---|---|---|
| 1237 | `data/effect/ev145000000.chr > ev145000000.nsbmd`; 2 parts, 4 tris each, flat Z=0 | Collapsed bind-pose triangles: every rest triangle has duplicate vertex pairs (3D area ~1e-6); the model is a line/trail effect until posed. Not alpha and not culling. | Rest fill 0 px (wireframe 69 px), even with two-sided and ignore-alpha retries. Clip `ev145000000` (15 frames, 5 tracks) frame 0 still degenerate; mid pose 3,797 px with fitted bounds and 42,298 px with the fixed rest camera. Textures have alpha 0..247, `NativeAlpha=0`, `HasAlpha=True`, single-sided. | Refused: would require playing a clip by default (timing change) or synthesizing rest width; model files are Agent 1's. |
| 3598 | `E01M06.amdj > E01M0602.nsbmd > decoded.nsbmd`; 4 parts x 8 tris, bounds 34.132x1.843x23.973 | Sparse sky/cloud quads: 0.6-unit quads spread over a 34x24 area; at canonical 256x192 yaw 0.5, pitch 0.15 each quad is sub-pixel (screen bbox ~120x16, wireframe 19 px), so no pixel centre lands inside a triangle. Not alpha: ignore-alpha retry also 0 px. | 256x192: 0 px; 512x384: 12 px; 1024x768: 28 px; 2048x1536: 165 px; 256x192 pitch 0.6: 9 px; yaw 2.0: 2 px. Textures 34x34 alpha 0..246, `NativeAlpha=31/0/0/0`, `HasAlpha=True`, single-sided. | Refused: requires higher default render resolution/supersampling/framing or drawing change; model files are Agent 1's. |
| 4790 | `M09.amdj > M09M00DD.nsbmd`; 1 part, 2 tris, vertical door plane | Edge-on at the canonical view yaw: door plane spans (0,1.977,0), (-0.567,1.977,-1.044), (0,0,0), (-0.567,0,-1.044); its plane is parallel to the forward ray at yaw 0.5, projected width 0.2 px. Not alpha and not single-sided culling. | yaw sweep 256x192: yaw 0 -> 5,303 px; 0.25 -> 2,744; 0.5 -> 0; 0.75 -> 2,818; yaw 1 -> 5,348; 1.5708 -> 9,443. `NativeAlpha=31`, `DoubleSided=True`, `HasAlpha=True`, texture 66x66 has 3,058 opaque texels. | Refused: requires camera-yaw/drawing change; model files are Agent 1's. |
| 508 | `data/effect/b010011.chr > b010011.nsbmd`; 5 parts, 154 tris | Native clip collapses every vertex to one point from frame 0 through frame 13, then explodes the mesh; mid frame 10 is zero-area, so 0 px is the true geometry result. Rest mesh is a tiny 0.00025 cluster (radius 0.000187) that the camera zooms into (1,914 px). Not a camera fit issue at mid and not alpha. | Frame sweep with rest camera: frame 10 centre (0,27.75,14), extents 0x0x0 -> 0 px; frame 14 extents ~9.9x12.0x22.2 -> 0 px; frame 20 extents ~39.5x39.1x23.6 -> 0 px. Refit mid camera radius also 0. | Refused: would require changing animation interpretation/timing or repairing native clip; model files are Agent 1's. |
| 5054 | `M12M03.amdj > M12M0303.nsbmd > decoded.nsbmd`; 1 part, 2 tris, material `m01m01fire03_scr` | Missing palette `m01m01fir10_pl`: the own `M12M03T1` bank has texture `m12m01fir10` at index 4 but no palette of that name; no bank in the workspace carries the palette (pink evidence record). Current head renders the documented C-rule pink result rather than a blank: full 4,395 px all pink; production 44x44 thumbnail recipe gives 334 non-background / 265 pink pixels. | `NativeAlpha=31`, `DoubleSided=False`, `HasAlpha=False`; full render 4,395/4,395 pink; `LoadThumbnail` + `ThumbnailRasterOptions(44,44)` 334 px (265 pink), texture count 0 because the material is refused. | Refused: no palette exists to bind; documented 183-pink/117-model exception must stay. |

### Real-ROM check ledger

| Check | Result |
|---|---|
| Release fetch and rebase onto newest release head | **Passed** (GitLab release `1655da0`; branch rebased cleanly; docs commit `c4b7c7c`; origin release remained `a3340cb`) |
| Read-only carrier classification of all 43 map entries against 30 `.amdj` owners and all 681 `.ambl` archives (737 banks) | **Passed** (21 covered / 15 single-bank / 2 different-copy / 4 absent / 1 rotation; all 43 classified) |
| Synthetic `CrossAreaBinding` rule checks | **Passed** (zero-carrier, single-bank, >=2 identical with source sort, different texture bytes, different palette/image bytes, unproved carrier, bank-count label) |
| `scripts/Test-DqixAreaScenes.ps1 -SkipRealAreas -SkipUI` | **Passed** (30 checks; includes 7 cross-area assertions) |
| `scripts/Test-DqixAreaScenes.ps1 -Workspace <local map workspace>` with UI | **Passed** (110 checks; Z05M01 bound cross-area, B07M07/M09M12/C01/S14M04 refused, UI selects B07M07 refused entry and Z05M01 has no missing texture) |
| `tests/v1-01/Test-DqixMapSceneExport.ps1 -Workspace <local map workspace>` | **Passed** (59 checks; Z05M01 16 images, cross-area provenance, no missing texture) |
| Real-ROM render probe for all 43 entries (30 areas): covered entries bound, PNG present, texture changes rendered pixels | **Passed** (43/43: 21 covered PASS, 22 refused PASS; 13 full-area renders [11 area-placement, 2 area-part], 7 hidden-state isolated part renders, 1 occluded-target isolated part render; detailed per-row results in tables above) |
| Model raster checks `1237`, `3598`, `4790`, `508`, `5054` | **Passed** (same findings as previous report; no model-viewer change) |
| Map NARC decode/`BTX0` validation for 30 affected areas | **Passed** (all `.nsbtx` valid; no omitted texture member) |
| 183 pink materials / rendering decisions | **Preserved** (no change to pink exceptions, rendering, visibility or timing; version 0.8.0) |

Render-mode note: 7 covered rows are hidden in every native day phase by existing visibility flags
(`C04M09G2`, `F01M02` x5, `X03M03`); their bound model parts were rendered in isolation and show
the bound texture. `Z05M01/z01ds02` is a visible state but its small plane is occluded/coplanar in
all tested full-area yaw views (area frame 19,200 px; isolated bound part 3,340 px changed by the
texture). No visibility or rendering decision was changed to force hidden or occluded parts into
the area frame.

## Remaining

- 22 map rows remain refused: 15 single-bank copies (proof of cross-area sharing fails), 2
  multi-bank-different copies (`F56/tex` with 2 banks, `M09M12/m09m01wal01` with 9 banks and 2
  texture identities), 4 names absent from every bank (`C01/c01m00grd02`, `F06/f06pth01`,
  `X03M09/x03m09clf01`, `X04M08/x04_test01`), and `S14M04/s14m01wll01` (own texture present but
  native rotation refused by the bounded-SRT proof).
- The five model cases remain documented diagnoses; no blank/pink model was changed because each
  fix would alter viewer drawing, camera, animation timing, or a model-viewer file owned by
  Agent 1.
- The 183 pink material parts across 117 models remain unchanged, including `5054`; `S14M04`'s
  rotation refusal matches that exception.

## Measurements

- Missing map rows after excluding the four earlier fixed entries: **43 entries / 30 areas / 37
  distinct names**. Covered by the proved rule: **21 rows / 19 names / 15 areas**. Refused:
  **22 rows / 18 names**: 15 single-bank-only rows (12 names), 2 different-copy rows (2 names),
  4 absent rows (4 names), 1 rotation row (1 name).
- Bank scan: **681 `.ambl` archives, 737 banks** indexed for all missing names; covered carriers
  per name range from 2 to 10 identical banks (for example `B02M03/d03m02csl01` = 8, `C04M07` and
  `C04M09` `c04m01wal02` = 10, `Z05M01/z01ds02` = 2, `E01M04/x02m01sdw03` = 2, `R04M05/r03m01hus01`
  = 6, `T02M99/t02m01grd05` = 10). `M09M12/m09m01wal01` has 9 banks with 2 texture identities and
  2 decoded images; `F56/tex` has 2 banks with 2 identities and 2 images.
- Real-ROM render ledger: **43/43 PASS**, 0 failed, 0 skipped, 0 not run. Covered rows: 21 PASS,
  including 2 `area-part` views, 11 `area-placement` views (full-area frame changing target
  pixels), 7 `isolated-part-hidden` bound-part renders and 1 `isolated-part-occluded` bound-part
  render (`Z05M01`, full-area frame 19,200 px; isolated target 3,340 px changed). Per-row frame
  and changed-pixel counts are in the two tables above.
- Test counts after rebase: synthetic area checks **30**; full area checks with UI **110**; map
  scene export checks **59**.
- Model raster pixels at 256x192 (background `(28,32,42)`, pink `(230,65,175)`):
  `1237` rest 0 (wire 69), mid 3,797 fitted / 42,298 rest camera; `3598` 0 / 12 / 28 / 165 at
  256 / 512 / 1024 / 2048, pitch 0.6 9, yaw 2.0 2, wire 19; `4790` yaw 0.5 0, yaw 0 5,303,
  yaw 0.25 2,744, 0.75 2,818, yaw 1 5,348, 1.5708 9,443, wire 167; `508` rest 1,914, mid frame 10
  0 (extents 0x0x0), frames 14-20 0; `5054` full 4,395 pink, production thumbnail 334 non-bg /
  265 pink (texture count 0).
- Probe notes: `3598` screen vertex bbox at canonical 256x192 was x 70.3..190.6,
  y 88.5..104.2; `4790` screen x width was 0.2 px at yaw 0.5; `1237` rest bounds
  X +/-1.727583, Y +/-0.229341, Z 0; `508` rest radius 0.000187425 around
  (0, 13.874932, 6.999990).

## Defects

- No reader defect was proved in the 30 map areas: the reader loads every own `.ambl` bank,
  decodes every `.nsbtx`, and the missing names are truly absent from the own archive chain.
- The remaining refusals are rule outcomes, not silent failures: single-bank copies fail the
  >=2-independent-bank proof, differing copies have no single image to bind, the 4 absent names
  have no carrier, and `S14M04` fails the bounded-SRT rotation proof. Every refused panel/report
  entry includes the reason.
- Existing visibility hides 7 covered states in every phase and occludes the small `Z05M01` shadow
  plane in full-area views; their bound parts render with the correct texture in isolation without
  changing rendering decisions.
- Model defects/observations remain: `1237` collapsed rest effect (animation-only visibility);
  `3598` sparse sub-pixel sky quads at default framing; `4790` door plane exactly edge-on at
  canonical yaw; `508` native clip collapses to a zero-area point for frames 0-13; `5054` missing
  palette documented C-rule pink failure (current thumbnail fallback makes the 44x44 image
  non-blank).

## Integration

- Base: `work/q2e-missing-textures` rebased onto newest release head `1655da0`
  (`gitlab-dqix` release branch); the `origin` release branch is still `a3340cb`.
  Docs commit `c4b7c7c` is the rebased prior report; the code/test/report update is the next commit.
- Product change: only `src/DqixDesktop/Maps/DqixAreaScenes.cs`. Tests changed:
  `scripts/Test-DqixAreaScenes.ps1` and `tests/v1-01/Test-DqixMapSceneExport.ps1`. Report changed:
  `docs/workbench/q2e-missing-textures-2026-12-23.md`.
- No model-viewer UI file (`DqixModelPreview.cs`, `DqixModelGeometry.cs`, `DqixModelRaster.cs`,
  `DqixTextureViewer.cs`, `DqixModelResources.cs` or Agent 1 tests) was touched. No version text,
  drawing, timing, 183-pink behaviour or rendering decision changed; version remains 0.8.0.
- No ROM, accepted workspace, archive snapshot or tag was changed. Temporary probe workspace,
  caches and logs stayed inside the worktree scratch area and are removed before the commit.
- Push target: `work/q2e-missing-textures` to both `origin` and `gitlab-dqix` (rebased branch; use
  lease-protected force if the remote holds the old pre-rebase tip).

## Next action

- Master merges the branch. No further legal fix exists for the 22 refused map rows under the
  proved rule: new carrier data is needed for the 4 absent names, owner evidence for single-bank
  or differing-copy rows, and a bounded-SRT rotation proof/permission for `S14M04`. For the five
  model IDs, authorize a drawing/camera/timing change or an Agent 1 viewer change if any is to be
  made visible; `5054` stays pink unless a palette carrier is proved.

## Blockers

- 15 single-bank-only map rows: proof of sharing fails (only one other area bank carries the
  name; single-copy fallback is refused).
- 2 multi-bank-different-copy rows (`F56/tex`, `M09M12/m09m01wal01`): no single texture/palette
  content identity; choosing one would be a guess.
- 4 absent names (`c01m00grd02`, `f06pth01`, `x03m09clf01`, `x04_test01`): zero carriers in all
  681 `.ambl` archives / 737 banks.
- `S14M04/s14m01wll01`: native rotation refused by the bounded-SRT proof; 183 pink exceptions
  stay.
- Models `1237`, `3598`, `4790`, `508`: no-drawing/timing-change rule and Agent 1's model-viewer
  files block fixes; `5054` has no palette carrier.
