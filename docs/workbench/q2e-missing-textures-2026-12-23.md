# Missing map textures and blank models: causes, proved cross-area rules, selector and whole-ROM search (Agent 2, 2026-12-23)

Branch `work/q2e-missing-textures`, started from `6ed3c5c` after the prior report was
pushed. The merge of `6ed3c5c` had not landed when this follow-up started: the origin
release branch head was `a3340cb` and the gitlab-dqix release branch head was `1655da0`;
both were unchanged and `6ed3c5c` was not an ancestor of either. This work therefore
continued on the **same branch `work/q2e-missing-textures`**. Worktree:
`C:/Users/johnn/Desktop/dqix-wt/q2e-missing-textures`. Version remains 0.8.0. All
real-data checks used a local copy of the read-only prepared workspace map tree and
a local copy of the unpacked ROM under the worktree scratch directory; the raw ROM,
accepted workspace and external prepared workspace were not modified. Scratch files
and test receipts are removed before the commit.

## Completed

- Checked both release heads and confirmed the `6ed3c5c` merge had not landed; used the
  same branch `work/q2e-missing-textures` from `6ed3c5c`.
- **15 single-bank copies (11 names, 10 areas).** Widened the cross-area fallback in
  `src/DqixDesktop/Maps/DqixAreaScenes.cs` with a unique exact-name carrier proof.
  `CrossAreaBinding` accepts one carrier only when all three proofs hold:
  1. the exact 16-byte texture name occurs in exactly one of the indexed `.ambl` banks
     (681 `.ambl` archives, 737 banks);
  2. the material's exact texture + palette binding names the exact texture and palette,
     and either the 16-byte material name contains the exact texture name or the area's
     `.dat` opcode `0x68` layout code prefixes the carrier's area name;
  3. the carrier's stored texture and palette decode to a complete valid image
     (non-empty texture, palette, width, height, format 1-7 and decoded RGBA identity).
  The bound label is `cross-area unique-copy fallback: <source>`. All 15 rows now bind
  (see the proof table below); none is refused.
- **2 differing copies (`F56/tex`, `M09M12/m09m01wal01`).** Added a contextual texture
  version selector in the map material panel. It appears only when the loaded scene has
  more than one real carrier group for an exact name. Versions are complete real carriers
  grouped by exact stored texture identity + decoded image identity, ordered by minimum
  ordinal source; only real carriers of the exact material texture/palette are listed,
  nothing guessed. Each version shows a 40x40 preview and the full source area
  archive/member plus identical-bank count. Version 1 is selected by default until the
  user picks; a pick reloads the scene so the render and export use that version. Panel
  status and export/report provenance show
  `cross-area differing-copy selection (version i of n): <source>`. Screenshots of both
  versions for both maps are under
  `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/`.
- **4 absent names.** Searched the whole local unpacked-ROM copy, not just `.ambl` banks:
  raw string scan over all files and a logical scan expanding GPC members, NARC members,
  LZ10/LZ11 payloads and nested NARC payloads. The exact names occur only in their own
  `.amdj` material-binding dictionaries (`C01.amdj`, `F06.amdj`, `X03M09.amdj`,
  `X04M08.amdj`); no `.ambl` bank or other container, texture or palette carries them.
  They remain absent as decodable textures and stay refused.
- Updated `scripts/Test-DqixAreaScenes.ps1`: synthetic unique-copy/refusal/export-choice
  assertions; real checks for all 15 single-bank rows, both differing-copy maps (default
  version 1, explicit chosen version 2, previews, bank lists, evidence), all four absent
  names and `S14M04`; UI selector checks for visibility/hidden state, previews, default,
  invalid pick refusal, picked version, reload and export choices.
- Updated `tests/v1-01/Test-DqixMapSceneExport.ps1`: F56 default and chosen, M09M12 default
  and explicit-choice overload checks for scene report provenance, glTF material/image and
  changed PNG bytes; added F56/M09M12 source hashes to the unchanged-archive check.
- Proved on the real ROM workspace: all 43 map rows loaded and classified
  (38 covered, 5 refused); 17/17 newly covered render states pass the pixel-change render
  proof; both differing-copy maps pass default and chosen version checks and PNG/export
  differences; all 174 area scene checks, 35 synthetic checks, 67 map export checks and
  3181 registry checks passed. Five model IDs remain unchanged diagnoses (see model table).
- Added selector screenshots:
  - `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/selector-F56-default.png`
  - `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/selector-F56-chosen.png`
  - `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/selector-M09M12-default.png`
  - `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/selector-M09M12-chosen.png`

## Verified

### Rule boundary and no-guess constraints

- Own-chain donors keep precedence: model TEX0 first, then the area's own `.ambl` banks.
  A name already present in the own chain never enters the cross-area fallback, so
  `S14M04/s14m01wll01` still fails the bounded-SRT rotation proof rather than borrowing
  another copy.
- Identical-copy rule unchanged: exact name in at least two independent banks, all
  carriers with identical stored texture identity and identical decoded image identity
  for the material palette; label `cross-area identical-copy fallback (N banks): <source>`.
- Unique-copy rule: only the three proofs above; a single carrier with incomplete or
  invalid decode, or with a failed material/layout reference match, is refused with the
  reason. The fallback exposes only the proved texture/palette pair to the frame builder.
- Differing-copy selector: only complete real carriers become versions; a guessed source
  is rejected by `SelectTextureVersion` (UI test covers `H08/GUESS.nsbtx`); default
  version 1 until picked; chosen value is carried into panel status, static export choices
  used by existing export delegates, explicit export overloads, and scene report
  `TextureSources` (`TextureSource` and `PaletteSource` both name the chosen version).
- No Agent 1 model-viewer file was edited (`DqixTextureViewer.cs`, `DqixModelPreview.cs`,
  `DqixModelGeometry.cs`, `DqixModelRaster.cs`, `DqixModelResources.cs` and Agent 1 tests
  untouched). No menu structure change; no rendering, visibility, timing or 183-pink rule
  changed; version 0.8.0; no release-version text appears in changed files or this
  report.

### 15 single-bank copies: unique exact-name carrier proofs

All 15 rows have exactly one matching `.ambl` carrier among 681 `.ambl` archives / 737
banks. Every carrier decoded completely. Reference proof is either the material name
containing the exact texture name or the `.dat` opcode `0x68` layout code matching the
carrier area prefix. Render proof is the local 256x192 area camera (or 128x128 isolated
part camera fitted to used triangle vertices) comparing the bound texture against a
null target texture on that part; `framePx` is non-background pixels and `diffPx` is
changed pixels. The real-ROM probe bound all 15 rows with the unique-copy label.

| Area | Model / material | Texture | Unique carrier (681/737) | Reference proof | Decoded shape | Real-ROM row | Render proof |
|---|---|---|---|---|---|---|---|
| B06M10 | B06M1000 Material30 | c04m00grd03 | C04/C04M00T1.nsbtx (1 bank) | `.dat` code `C04` prefixes carrier area `C04` | 64x64 fmt 3, 15 colors | PASS bound | isolated 128x128, frame 37, diff 40 |
| B06M11 | B06M1100 Material30 | c04m00grd03 | C04/C04M00T1.nsbtx (1 bank) | `.dat` code `C04` prefixes carrier area `C04` | 64x64 fmt 3, 15 colors | PASS bound | isolated 128x128, frame 618, diff 693 |
| B07M07 | B07M0702 Mat_x04m23wal06_ | x04m23wal06 | X04M23/X04M23T1.nsbtx (1 bank) | material name contains exact texture | 64x16 fmt 3, 16 colors | PASS bound | area 256x192, frame 39040, diff 2 |
| D04M02 | D04M0220 d04m03pol01 | d04m03pol01 | D04M03/D04M03T1.nsbtx (1 bank) | material name contains exact texture | 32x64 fmt 3, 16 colors | PASS bound (2 rows) | isolated 128x128, frame 1840, diff 1840 |
| D04M02 | D04M0224 d04m03pol01 | d04m03pol01 | D04M03/D04M03T1.nsbtx (1 bank) | material name contains exact texture | 32x64 fmt 3, 16 colors | PASS bound (2 rows) | isolated 128x128, frame 1840, diff 1840 |
| E01M02 | E01M0200 f02pol01 | f02pol01 | F02/F02M00T1.nsbtx (1 bank) | material name contains exact texture | 32x64 fmt 3, 16 colors | PASS bound | area 256x192, frame 5178, diff 2 |
| E01M02 | E01M0200 f02pth02 | f02pth02 | F02/F02M00T1.nsbtx (1 bank) | material name contains exact texture | 64x64 fmt 3, 16 colors | PASS bound | area 256x192, frame 5178, diff 3 |
| E01M06 | E01M0601 m09sdw06 | m09sdw06 | M09/M09M00T2.nsbtx (1 bank) | material name contains exact texture | 64x32 fmt 6, 18 colors | PASS bound | area 256x192, frame 32686, diff 3 |
| E01M06 | E01M0601 m09sdw07 | m09sdw07 | M09/M09M00T2.nsbtx (1 bank) | material name contains exact texture | 16x16 fmt 6, 24 colors | PASS bound | isolated 128x128, frame 37, diff 63 |
| F01M02 | F01M0200 Mat_f01ham01_ | f01ham01 | F01/F01M00T1.nsbtx (1 bank) | material name contains exact texture | 32x16 fmt 6, 27 colors | PASS bound | isolated 128x128, frame 177, diff 207 |
| F01M02 | F01M0200 M_f01wtr01_1 | f01wtr01 | F01/F01M00T1.nsbtx (1 bank) | material name contains exact texture | 32x32 fmt 3, 16 colors | PASS bound (2 rows) | isolated 128x128, frame 1258, diff 1258 |
| F01M02 | F01M0200 Mat_f01wtr01_ | f01wtr01 | F01/F01M00T1.nsbtx (1 bank) | material name contains exact texture | 32x32 fmt 3, 16 colors | PASS bound (2 rows) | isolated 128x128, frame 1021, diff 1021 |
| M10M03 | M10M0300 Mat_m10m01gds02 | m10m01gds02 | M10M01/M10M01T1.nsbtx (1 bank) | material name contains exact texture | 32x32 fmt 3, 15 colors | PASS bound | area 256x192, frame 5765, diff 14 |
| X04M25 | B07M0702 Mat_x04m23wal06_ | x04m23wal06 | X04M23/X04M23T1.nsbtx (1 bank) | material name contains exact texture | 64x16 fmt 3, 16 colors | PASS bound | area 256x192, frame 39040, diff 2 |
| X05M09 | X05M0902 Mat_x05m05win02_ | x05m05win02 | X05M13/X05M13T1.nsbtx (1 bank) | material name contains exact texture | 32x32 fmt 1, 19 colors | PASS bound | isolated 128x128, frame 86, diff 114 |

### 2 differing copies: selector, default, chosen version and export

| Map / texture | Versions (ordinal source order) | Default | Chosen option | Real-ROM result |
|---|---|---|---|---|
| F56 / `tex` palette `tex_pl` | v1 `F40/F40M00T1.nsbtx` (1 bank; 64x64 fmt 4, 56 colors; image `07B7611DA2433D32`); v2 `H08/H08M01T1.nsbtx` (1 bank; 64x64 fmt 4, 45 colors; image `8A7CB8A5D81F345D`) | v1 | v2 `H08/H08M01T1.nsbtx` | both versions bind, previews exist, missing-texture count 0; default render label v1, chosen label v2; texture bytes differ in 1984 pixels; exported PNG hashes differ |
| M09M12 / `m09m01wal01` palette `m09m01wal01_pl` | v1 `M09M01/M09M01T1.nsbtx` (8 banks: M09M01, M09M02/M09M02T1, M09M03, M09M07-M09M11; 15 colors; image `73D06DB811BDCF55`); v2 `M09M02/M09M01T1.nsbtx` (1 bank; 16 colors; image `6673CBF595C7D59E`) | v1 | v2 `M09M02/M09M01T1.nsbtx` | both versions bind, previews exist, missing-texture count 0 (package-state entry remains); default render label v1, chosen label v2; area render changes 3 px; texture bytes differ in 11245 pixels; exported PNG hashes differ |

- F56 chosen v2 uses the chosen texture payload and export PNG, but its one remapped
  triangle uses three vertices with the same UV `(0.17773438, 0.69335937)`, which samples
  texel `(11,44)` with the same BGRA `(123,239,206,255)` in both versions. Rendered pixels
  are therefore identical by the material's own UV data (65 isolated pixels, 0 changed);
  the texture-vs-null proof changes 21 pixels and the exported PNG differs.
- M09M12 chosen v2 changes 3 pixels in the 256x192 area camera and uses the chosen
  export PNG; the selector's own previews visibly show the two wall textures.
- Selector screenshots show the map panel with the selector under the object tree:
  title `Texture version (used in render and export):`, 40x40 preview thumbnails, full
  version source names, bank counts, radio selection for default and chosen states, and
  the status line `Texture version <name>: <source> (i of n).` The selector is hidden for
  all maps without differing carriers (verified for B07M07, F02 and other tests).

### 4 absent names: whole-ROM search result

Local unpacked ROM copy root: `J:/q4-coverage/ws-copy/b-0cf8eb52468f/UNPACKED`
(read-only copy used as input; not modified).

- Raw string scan: 7521 files, 256,085,005 bytes, 0 hits for the four exact names and
  their prefixes.
- Logical scan (GPC + NARC + LZ payloads, nested NARC up to depth 3): 7521 files,
  1671 GPC containers / 53,639 GPC members, 9,313 NARC containers / 51,872 NARC members,
  11,166 LZ payloads, 633,368,254 logical bytes, 203 counted decode errors, 45 exact
  needle hits and 62 control hits.
- All exact occurrences are inside the four own `.amdj` archives (member offsets):
  - `c01m00grd02`: `C01.amdj` offset 2767 (texture name field) and 3431 (palette field);
    `c01m00grd` prefix variants account for the other prefix hits (45 logical hits total
    for the `c01m00grd*` family).
  - `f06pth01`: `F06.amdj` offsets 452 (`Mat_f06pth01`), 704 (texture field), 960
    (palette field).
  - `x03m09clf01`: `X03M09.amdj` offsets 2903 (`Mat_x03m09clf01_`), 3659 (texture field),
    4419 (palette field).
  - `x04_test01`: `X04M08.amdj` offsets 2438 (texture field) and 3078 (palette field).
- No `.ambl` bank, GPC member, other NARC member, other data file or palette carries any
  of the four names. They are dead texture references for the reader: name strings exist
  only in the owning model's material-binding dictionaries, with no stored texture or
  palette bytes to decode. They remain refused (not guessed, not substituted). The 203
  logical-scan decode errors were counted but not individually classified; the raw scan
  (0 hits) and the per-archive `.ambl` index (0 carriers) agree with the finding, so this
  is recorded as a scan limitation rather than a hidden carrier.
- Controls found in the scan: `c04m00grd03`, `f01ham01`, `z01ds02`, `m09m01wal01`.

### 5 remaining refused rows

| Area | Model / material | Texture | Proof reason | Real-ROM probe |
|---|---|---|---|---|
| C01 | C01M0000 c01grd02 | c01m00grd02 | no area archive bank carries the name and no whole-ROM carrier exists; only own `.amdj` binding strings | refused as expected (prefix absent carrier) |
| F06 | F06M0400 Mat_f06pth01 | f06pth01 | no area archive bank carries the name and no whole-ROM carrier exists; only own `.amdj` binding strings | refused as expected |
| X03M09 | X03M0900 Mat_x03m09clf01_ | x03m09clf01 | no area archive bank carries the name and no whole-ROM carrier exists; only own `.amdj` binding strings | refused as expected |
| X04M08 | X04M0800 Mat_X04_test_ | x04_test01 | no area archive bank carries the name and no whole-ROM carrier exists; only own `.amdj` binding strings | refused as expected |
| S14M04 | S14M04E1 Mat_s14m01wll01_ | s14m01wll01 | own S14M04/S14M04T1.nsbtx carries name and palette; native rotation refused by bounded-SRT proof | refused as expected |

Totals: **43 rows = 38 covered + 5 refused**. Covered rows: 21 identical-copy rows
(19 names, 15 areas) + 15 unique-copy rows (11 names, 10 areas) + 2 differing-copy
selector rows (2 names, 2 areas) = 38 rows. The 30 affected areas are unchanged; F01M02
and B06M11 appear in both identical and unique sets. Distinct names: 19 identical + 11
unique + 2 differing = 32 covered names; plus 4 absent names and 1 rotation name = 37
distinct names total; 38 covered rows include repeated material/area rows.

### Whole real-ROM render and classification ledger

| Check | Result |
|---|---|
| Real-ROM probe over 43 rows / 30 areas (ProbeAll43) | **Passed**: 43 PASS, 0 FAIL (`rows=43 covered=38 refused=5 fullPass=43 fullFail=0`) |
| New 15 unique rows + 2 differing default rows render proof | **Passed**: 17/17 render states changed pixels against null target texture (`renderPass=17 renderFail=0`) |
| Differing-copy default vs chosen version proof | **Passed**: 2/2 (F56 chosen payload differs, pixels unchanged only at identical constant UV texel; M09M12 pixels change 3 and payload differs 11245 bytes) |
| `scripts/Test-DqixAreaScenes.ps1 -SkipRealAreas -SkipUI` | **Passed**: 35 synthetic checks |
| `scripts/Test-DqixAreaScenes.ps1 -Workspace <local map workspace>` with UI | **Passed**: 174 area scene checks (real rows, selector, UI, exports choices, cache/release checks) |
| `tests/v1-01/Test-DqixMapSceneExport.ps1 -Workspace <local map workspace>` | **Passed**: 67 map scene export checks |
| `scripts/Test-DqixTestRegistry.ps1` | **Passed**: 3181 checks (279 scripts, 14 drivers, 145 gate suites, 5 unverified) |
| `scripts/Test-DqixPublicReadiness.ps1` (from worktree root) | **Passed with skips**: exit 0; all 145 ROM-free suites completed; 133 ran PASS, 12 skipped (14 skip reports, skipped suites are not passes); total 284,475 ms |
| Selector screenshots for F56 and M09M12 default/chosen | **Passed**: four PNGs present and inspected; selector shows both real versions with previews, source, bank count and selected state |
| 183 pink materials / rendering decisions / version 0.8.0 | **Preserved**: no change to pink exceptions, rendering, visibility, timing, menus or version text |

Passed / failed / skipped / not run (final):
- **Passed**: all tests and probes listed above; 17/17 new render states; 2/2 differing
  version exams; 43/43 real-ROM row classifications; screenshot inspection.
- **Failed**: 0 final automated checks.
- **Skipped**: 0 in the targeted area/export/registry suites; selector/UI checks were run,
  not skipped. The synthetic public-readiness gate completed all 145 suites with 12
  suites skipped because real fixtures are absent from this checkout:
  Test-DqixPreviewBackground.ps1, Test-DqixSymbolNativeAudit.ps1,
  Test-DqixOptionalFonts.ps1, Test-DqixFontSealedExport.ps1,
  Test-DqixMapGeometryContract.ps1, Test-DqixGpcVerifier.ps1, Test-DqixObg.ps1,
  Test-DqixOverlayEvidence.ps1, Test-DqixPlayerPreviewRealSample.ps1,
  Test-DqixPlayerPreviewWorkspaceInventory.ps1, Test-DqixTextureCoverage.ps1,
  Test-DqixTextureEvidence.ps1. Those skipped suites are not counted as passes.
- **Not run**: full clean-room gate (`Test-DqixCleanRoom.ps1`, requires ROM and explicit
  approval); release build; ROM preparation; individual reclassification of the 203
  logical-scan decode errors; no model-viewer file was edited. No skipped suite was
  bypassed or weakened.

### Model table (5 IDs, unchanged diagnoses)

| ID | Source / geometry | Cause found | Real-ROM evidence | Fix or refused reason |
|---|---|---|---|---|
| 1237 | `data/effect/ev145000000.chr > ev145000000.nsbmd`; 2 parts, 4 tris each, flat Z=0 | Collapsed bind-pose triangles: duplicate vertex pairs (3D area ~1e-6); line/trail effect until posed. Not alpha/culling. | Rest fill 0 px (wireframe 69 px), even with two-sided/ignore-alpha retries; clip frame 0 degenerate; mid pose 3,797 px fitted / 42,298 px rest camera; textures alpha 0..247, `NativeAlpha=0`, `HasAlpha=True`, single-sided. | Refused: needs clip-by-default or synthesized width; model files belong to Agent 1. |
| 3598 | `E01M06.amdj > E01M0602.nsbmd > decoded.nsbmd`; 4 parts x 8 tris, bounds 34.132x1.843x23.973 | Sparse sky/cloud quads: sub-pixel quads at canonical 256x192 yaw 0.5, pitch 0.15; not alpha. | 256x192 0 px; 512x384 12; 1024x768 28; 2048x1536 165; pitch 0.6 9; yaw 2.0 2; wire 19; textures 34x34 alpha 0..246, `NativeAlpha=31/0/0/0`, `HasAlpha=True`, single-sided. | Refused: needs higher resolution/framing or drawing change; model files belong to Agent 1. |
| 4790 | `M09.amdj > M09M00DD.nsbmd`; 1 part, 2 tris, vertical door plane | Edge-on at canonical yaw: plane parallel to forward ray, projected width 0.2 px; not alpha/culling. | yaw sweep 256x192: 0 -> 5,303 px; 0.25 -> 2,744; 0.5 -> 0; 0.75 -> 2,818; 1 -> 5,348; 1.5708 -> 9,443; `NativeAlpha=31`, `DoubleSided=True`, `HasAlpha=True`, texture 66x66 with 3,058 opaque texels. | Refused: needs camera-yaw/drawing change; model files belong to Agent 1. |
| 508 | `data/effect/b010011.chr > b010011.nsbmd`; 5 parts, 154 tris | Native clip collapses every vertex to one point frames 0-13, then explodes; mid frame 10 zero area; rest mesh tiny point cluster. | Frame sweep rest camera: frame 10 extents 0x0x0 framework 0 px; frames 14-20 0 px; rest mesh radius 0.000187; 1,914 px at rest camera. | Refused: needs animation/timing change or native clip repair; model files belong to Agent 1. |
| 5054 | `M12M03.amdj > M12M0303.nsbmd > decoded.nsbmd`; 1 part, 2 tris, material `m01m01fire03_scr` | Missing palette `m01m01fir10_pl`: own bank has texture `m12m01fir10` at index 4 but no palette; no workspace bank carries palette. | Full render 4,395/4,395 pink; production 44x44 thumbnail 334 non-background / 265 pink; texture count 0 because material is refused. | Refused: no palette exists to bind; documented 183-pink exception stays. |

No model row was changed in this follow-up. Previous report's 183-pink material count and
model diagnoses remain current.

## Remaining

- 5 map rows remain refused: 4 absent names (`C01/c01m00grd02`, `F06/f06pth01`,
  `X03M09/x03m09clf01`, `X04M08/x04_test01`) with no carrier anywhere in the unpacked-ROM
  logical search, and `S14M04/s14m01wll01` whose own texture exists but whose native
  rotation is refused by the bounded-SRT proof.
- The five model cases remain documented diagnoses; no blank/pink model was changed
  because each fix would alter viewer drawing, camera, animation timing, or Agent 1 files.
- 183 pink materials across 117 models remain unchanged, including `5054`.
- The 203 logical-scan decode errors remain unclassified (raw scan and `.ambl` scan found
  no carrier for the four absent names).

## Measurements

- Missing map rows after follow-up: **43 rows / 30 areas / 37 distinct names**. Covered:
  **38 rows / 32 names**: identical-copy 21 rows (19 names, 15 areas), unique-copy 15 rows
  (11 names, 10 areas), differing-copy selector 2 rows (2 names, 2 areas). Refused: **5
  rows / 5 names**: 4 absent + 1 rotation.
- Unique carriers: 681 `.ambl` archives, 737 banks; each of the 15 rows has exactly 1
  matching bank; carrier sizes 16x16 to 64x64, formats 1/3/6, decoded colors 15 to 27.
- Differing carriers: F56 `tex` = 2 banks / 2 versions (1 + 1 banks; 64x64 fmt 4; 56 vs
  45 decoded colors; image identities differ); M09M12 `m09m01wal01` = 9 banks / 2 versions
  (8 + 1 banks; 64x64 fmt 3; 15 vs 16 decoded colors; image identities differ). Bank
  lists: version 2 is only `M09M02/M09M01T1.nsbtx`; version 1 has the other 8 banks.
- Whole-ROM logical scan: `errors=203 files=7521 gpc=1671 gpcMembers=53639
  logicalBytes=633368254 lz=11166 narc=9313 narcMembers=51872 rawBytes=256085005`; exact
  needle hits 45, control hits 62; raw scan 7521 files / 256,085,005 bytes / 0 hits.
- Real-ROM probe: **43/43 PASS** (`fullPass=43 fullFail=0`); 38 covered (21 identical +
  15 unique + 2 differing default), 5 refused; **17/17** new render states pass
  (`renderPass=17 renderFail=0`); **2/2** differing version exams pass. Render modes for
  the 17: area-placement/area-part or isolated-part per table above; F56 pixels unchanged
  on chosen version because constant UV texel is identical in both versions, while its
  payload and exported PNG differ.
- Test counts: synthetic area checks **35**; full area checks with UI **174**; map scene
  export checks **67**; registry checks **3181** (279 scripts, 14 drivers, 145 gate
  suites, 5 unverified); public readiness gate: exit 0, 145 suites completed, 133 pass,
  12 skipped, 0 failed, 284,475 ms total (run from worktree root).
- Selector screenshots: 4 PNG files under
  `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/`.

## Defects

- No reader defect was proved in the 30 map areas: the reader loads every own `.ambl`
  bank and decodes every `.nsbtx`; covered names bind by exact proofs.
- Remaining refusals are explicit rule outcomes, not silent failures: the 4 absent names
  have no carrier anywhere in the searched ROM; `S14M04` fails the bounded-SRT rotation
  proof. Every refused panel/report entry includes its reason.
- Whole-ROM logical scan reported 203 decode errors (not individually classified). The
  separate raw whole-file scan found 0 hits and the `.ambl` index found 0 carriers, so no
  evidence contradicts the absent conclusion, but this scan limitation remains.
- F56's `tex` material is a single 3-vertex remapped triangle with constant UV sampling
  one identical texel in both versions; the selector and export/report carry the chosen
  payload and PNG hash, but rendered pixels cannot differ on that geometry. M09M12's
  chosen version changes 3 pixels in the full-area 256x192 camera (its preview and
  export PNG differ clearly).
- Existing visibility hides 7 covered states in every phase and occludes the small
  `Z05M01` shadow plane in full-area views; their bound parts render with the correct
  texture in isolation without changing rendering decisions.
- Model defects/observations remain as listed in the model table (`1237`, `3598`, `4790`,
  `508`, `5054`).

## Integration

- Branch used: **`work/q2e-missing-textures`** at `6ed3c5c` (merge had not landed; no new
  branch created). Prior docs commit `c4b7c7c` is the earlier report; this update and
  screenshots are committed on top.
- Product files changed: `src/DqixDesktop/Maps/DqixAreaScenes.cs` and
  `src/DqixDesktop/Maps/DqixMapGeometryExport.cs` (unique-copy proof, differing-copy
  selector, explicit/static export choices). Tests changed:
  `scripts/Test-DqixAreaScenes.ps1` and `tests/v1-01/Test-DqixMapSceneExport.ps1`. Report
  and screenshots: `docs/workbench/q2e-missing-textures-2026-12-23.md` and
  `docs/workbench/q2e-missing-textures-2026-12-23/screenshots/`.
- No Agent 1 file was edited; no menu changes; no version text; version is 0.8.0; 183
  pink materials and rendering decisions are unchanged.
- No ROM, accepted workspace, archive snapshot or tag was changed. Temporary probe
  workspace, caches, logs and test receipts remained inside the worktree scratch area and
  are removed before the commit.
- Push target: `work/q2e-missing-textures` to both `origin` and `gitlab-dqix`, using
  lease-protected force if the remote holds the pre-rebase tip. Master merges.

## Next action

- Master merges `work/q2e-missing-textures` into the release branch. No further legal
  fix exists for the 5 refused map rows without new carrier data (the 4 absent names are
  dead references with no stored texture/palette) or an approved bounded-SRT rotation
  proof for `S14M04`. For the five model IDs, authorize a drawing/camera/timing change or
  an Agent 1 viewer change if any is to be made visible; `5054` stays pink unless a
  palette carrier is proved.

## Blockers

- 4 absent names: no carrier in all 681 `.ambl` archives / 737 banks or the whole-ROM
  logical search; only own `.amdj` binding strings exist.
- `S14M04/s14m01wll01`: native rotation refused by the bounded-SRT proof; 183 pink
  exceptions stay.
- Models `1237`, `3598`, `4790`, `508`: no-drawing/timing-change rule and Agent 1's
  model-viewer files block fixes; `5054` has no palette carrier.
- Whole-ROM logical scan's 203 decode errors are not individually classified; raw scan
  found no hits.
