# Pink texture evidence: 117 models / 183 material parts (2026-12-22)

Read-only research on work branch `work/q2b-pink-texture-evidence`
(`C:/Users/johnn/Desktop/dqix-wt/q2b-pink`, base
`a3340cb8192bce98b395579456d0bff37c27de01`, release 0.8.0). No product code,
build, exe or GUI was changed or run. All game-data reads used the prepared
workspace copy `J:/q4-coverage/ws-copy/b-0cf8eb52468f`; the ROM and the accepted
workspace stayed read-only. `C:/Users/johnn/Desktop/dqix-wt/master` and
`work/q2-map-viewer` (`0352f11`) were not touched.

## Completed

- Matched all **183 pink material parts / 117 models** to their native BMD0
  material records from the current workspace copy. 0 parse errors, 0
  unmatched parts, 0 ambiguous material names.
- Classified every part into one of the five buckets named by the refusal
  strings. The counts match the Q1b audit facts: chain 56 models / 114 parts,
  identical copies 53 / 60, non-printable name 6 / 7, rotation 1 / 1, missing
  palette 1 / 1 (idx 5054).
- Parsed all 681 AMBL/AMDJ archives (667 have bank members), 0 errors, and all
  2,226 `.nsbtx` rows in `TEXTURE_EXPORT/files.csv`, 0 errors. Checked every
  chain bank against its loose file by decoded SHA-256: all matched.
- Reopened the local DQIX decomp clone (commit
  `38774452e47100a53ec596ae530866bba62df386`) and checked the prior binding
  spec, audit tables and research-repository register in this repo. No repo
  defines an alias table, bank-prefix rule or cross-area texture convention for
  the unresolved buckets.
- Measured three data-proven rules that recover **9 models / 12 material
  parts** (non-printable exact raw bytes 6 / 7; rotation transform 1 / 1;
  source-archive chain 2 / 4). The other **108 models / 171 parts** have no
  proof and stay pink.
- Analysed idx 5054 (`M12M0303`): no evidence for its palette binding; it
  stays pink.

## Verified

### Bucket summary and outcome

| Bucket | Models | Parts | Why the binding is refused | Proven rule? | Recovered |
| --- | ---: | ---: | --- | --- | ---: |
| Chain lacks name | 56 | 114 | The model's proved area bank(s) do not carry the requested texture/palette. | Partly: only the 2 models / 4 parts whose **source archive** bank carries the exact pair. | 2 / 4 |
| - absent everywhere | 25 | 58 | 52 names occur in no bank in the prepared workspace. | No. | 0 |
| - exists in other areas | 29 | 52 | 46 names occur in 2 to 10 other area banks; contents differ; no cross-area link is proved. | No. | 0 |
| - source archive carries pair | 2 | 4 | Manifest-selected chain differs from the archive that contained the model; that source archive's own bank carries both exact records. | Yes: use the source archive's own bank chain only. | 2 / 4 |
| Identical copies refused | 53 | 60 | 10 banks carry the name, but their palette payloads are 10 different palettes (and texture pixels differ for 2-4 variants). No way to pick one without guessing. | No. | 0 |
| Non-printable name | 6 | 7 | Model requests a raw 16-byte name; product stops at the raw16 check before bank lookup. The proved chain bank carries the **exact same raw 16 bytes** for texture and palette. | Yes: exact raw 16-byte match inside the proved chain bank. | 6 / 7 |
| Rotation | 1 | 1 | Texture/palette binding is already exact. The bounded SRT proof refuses flags bit2 = 0 (rotation present). | Yes: read the static rotation extension data proved by the decomp. | 1 / 1 |
| Missing palette (idx 5054) | 1 | 1 | Bank carries texture `m12m01fir10`, but no palette `m01m01fir10_pl` exists in the bank or anywhere in the workspace. | No. | 0 |
| **Total** | **117** | **183** | | | **9 / 12** |

After the three proven rules: **9 models / 12 parts recover; 108 models / 171
parts remain pink**.

### Proposed proven rules

#### R1. Non-printable names: exact raw 16-byte match in the proved chain bank (6 models / 7 parts)

**Rule.** Keep the material's raw 16-byte texture and palette names. Search the
proved area chain bank's TEX0 texture and palette dictionaries for those exact
16 bytes, using the same exact raw-name comparison as the own-TEX0 path. Do
not convert or guess ASCII names. Binding is allowed only when the exact raw
texture and exact raw palette both match one chain bank record.

**Proof in data.**
- The seven parts all have a proved chain bank carrying the exact raw bytes:
  - `C01M1000` idx 2846 part 2: `C01M10T1` texture index 6 and palette index 0.
  - `C01M2300` idx 2896 part 2: `C01M23T1` texture index 11 and palette index 0.
  - `F45M0700` idx 4241 part 4, `F45M0800` idx 4242 parts 6 and 8,
    `F45M1700` idx 4243 part 9, `F45M1800` idx 4244 part 9: `F45M00T1`
    texture index 30/29 and palette index 30/29.
- The current product stops at `DqixModelResources.cs` line ~1459:
  `if (texName.StartsWith("raw16:", ...)) { ... return false; }` before the
  bank search. The own-TEX0 path already permits exact raw names, and the bank
  dictionaries contain those same bytes.
- This contradicts the older note in
  `model-viewer-pink-textures-2026-12-18.md` that the banks carry ASCII-named
  variants only. The measured `C01M10T1`, `C01M23T1` and `F45M00T1`
  dictionaries carry the exact non-printable 16-byte entries shown below; no
  ASCII variant of those names exists in the bank.

**Relies on:** AMBL member bank bytes (identical to the loose export), TEX0
dictionary raw 16-byte names, the existing proved area chain selection. No new
naming convention is used.

#### R2. Static texture rotation: read `ExtensionData_Bit2` (1 model / 1 part)

**Rule.** When a material has `flags & 1` set and `flags & 4` clear (bit 2
clear), read the 4-byte `ExtensionData_Bit2` after any present scale data:
two little-endian signed 16-bit fix16 values, sine then cosine. Apply the
documented rotation around texture centre in the preview transform. The
texture binding itself does not change.

**Proof in data.**
- Decomp `include/Graphics/NSBXX/NSBXX.h` ~lines 400-470 defines
  `NSBXXMaterial`, says bits 1-3 mean "does *not* have type 1, 2, 3 extension
  data", and defines `ExtensionData_Bit2 { fix16_t sine_; fix16_t cosine_; }`
  as rotation around the texture centre.
- `src/Graphics/NSBXX/RenderCommands.cpp` ~lines 302-335 reads scale when
  `!(flags & 2)`, then rotation when `!(flags & 4)`, copying
  `extensionData->sine_` and `extensionData->cosine_`.
- `src/Graphics/NSBXX/RenderCommandProcs.cpp` ~lines 199-260 implements
  `CreateTextureMatrix_v0_RotateTranslateScale` and
  `CreateTextureMatrix_v0_RotateTranslate` using `rotationSine_` and
  `rotationCosine_` (and the symbol list has Rotate variants in USA/EUR/JPN).
  `src/Graphics/NSBXX/MAT.cpp` ~lines 253-260 confirms the same low-16
  sine / high-16 cosine word format for animated sincos.
- Only part in this bucket: idx 5644 `S14M04E1`, material
  `Mat_s14m01wll01_`, record offset 476, size 48, flags `0x1FCB`, params
  `0x40030000`, 64x64. Bit 0 = 1, bit 1 = 1 (no scale), bit 2 = 0 (rotation
  present), bit 3 = 1 (no translate), so the last 4 bytes of the 48-byte
  record are the rotation pair: `47 00 FF 0F` = sine `0x0047` (71),
  cosine `0x0FFF` (4095). The exact 16-byte texture/palette names bind to
  `S14M04T1` texture index 12 / palette index 12 (raw occurrences 1/1).
- Current guard: `DqixModelResources.cs` line ~1265
  `Check((a.Flags & 4) != 0, "Native texture rotation is not enabled in the
  bounded SRT proof.")`.

**Relies on:** decomp layout and reader code, plus the already exact chain
bank record. The binding exists today; only the transform is refused.

#### R3. Source-archive chain when the extracted model's own archive carries the pair (2 models / 4 parts)

**Rule.** A model extracted from an area archive (`.amdj`) belongs to that
archive's area. If the manifest/declaration-selected chain lacks the requested
texture and palette, but the archive that actually contained the model file
stores a bank in its own AMBL that carries the exact texture and palette names,
use that source archive's chain. Never use any other area for this rule.

**Proof in data.**
- `F07M0200` (idx 3774, parts 2 and 7, texture names `b01m22sdw01` and
  `b01m22bgi01`) is extracted from `data/map/F07M02.amdj`. The selected F07
  chain (`F07M00T1`, 55 textures) has neither name. The source archive's bank
  `F07M02T1` (AMBL member index 2, stored 60066, decoded 114616, SHA-256
  `ee6280078b7a98e7...`) carries both exact texture+palette pairs at texture
  indexes 1 and 0. `F07M02T2` (member index 3) does not carry them. No other
  area bank is needed.
- `F01M0100` (idx 4473, parts 0 and 2, texture names `m01m00wtr02` and
  `f01grs01`) is extracted from `data/map/M01M12.amdj`. The selected F01M01
  chain (`F01M01T1`, 29 textures) has neither name. The source archive's two
  banks carry them: `M01M12T2` (member 3, stored 29738, decoded 99524,
  SHA-256 `5ca98fb169350a26...`) has `m01m00wtr02` at texture 4 / palette 4;
  `M01M12T1` (member 2, stored 94069, decoded 127504, SHA-256
  `be614fe0efc7649b...`) has `f01grs01` at texture 17 / palette 17.
- Both names also exist in another archive as different resources: F07
  declares `F07M0200` with decoded SHA-256 `8b514c3a...` (F07M0000.bmdj,
  Mask=1, member index 7, stored 1596) and F01M01 declares `F01M0100` with
  decoded SHA-256 `058c6e61...` (F01M0100.bmdj, Mask=0, member index 2, stored
  17784). Those copies already render from their own chains. The pink copies
  are the literal members extracted from F07M02 (`1fda3cbb...`, F07M02.bmdj
  member index 2, stored 11449) and M01M12 (`ec83ac94...`, M01M1200.bmdj
  member index 1, stored 16161), whose source archives carry the banks above.
  The rule is tied to the source archive that actually contained the file,
  not to a model-name prefix. The F07M02 manifest marks the `F07M0200`
  declaration `Unavailable: true`; that is a manifest declaration flag, not
  bank content: F07M02T1's TEX0 still carries the exact pair.
- Both models are literal members of those source archives; the archive's own
  AMBL member list is the same bank list the game loads for the area. This
  uses no name heuristic and no other area.

**Relies on:** AMBL archive membership of the model file, source archive AMBL
bank members, exact texture/palette dictionary records. The other 54 chain
models have no such bank in their source archive and no rule is proposed for
them.

#### No rule: 108 models / 171 parts stay pink

- **Chain absent names (25 models / 58 parts, 52 names).** Neither the proved
  chain bank nor any of the 2,226 loose `.nsbtx` rows carries the requested
  texture/palette. No data source exists to bind. Stays pink.
- **Chain names in other areas (29 models / 52 parts, 46 names).** The name is
  carried by 2 to 10 other area banks; their images/palette combinations
  differ (copy counts 2..10, distinct pairs 2..10). No repo or decomp record
  gives a cross-area chain or area-to-area bank link. Binding one would be a
  guess. Stays pink.
- **Identical-copies refusal (53 models / 60 parts, 13 names).** Every part
  has 10 workspace bank copies. All 10 carry the requested name, but their
  **palette payloads are 10 distinct palettes** on every part (for example
  `p_h000a_00_pl` has 10 distinct hashes), and texture pixels have 2 to 4
  distinct images. The product's identical-copy rule requires byte-identical
  copies; these are not identical. The only player-part runtime trace
  (`ASSET-COVERAGE-DRAW-ROLE-RECONCILIATION.md`) proves a single executed path
  for `p_h030b` -> `p_h030a.nsbtx`, and `p_h030b` is not pink because all 10
  `p_h030a_00` copies are byte-identical (cache stamp `E937F61D4D8A`). It does
  not prove a general `*a/*b` bank rule; `ASSET-COVERAGE-NAT-RUNTIME-GP2-JOIN-PLAN.md`
  explicitly forbids inferring a model/texture relationship from prefix,
  archive order, visual similarity or extension. No trace or table covers
  these 53 models. Stays pink.
- **idx 5054 missing palette (1 model / 1 part).** No palette with the
  requested raw name exists in its bank or any bank in the workspace. Stays
  pink.

### idx 5054 detail

`M12M0303` (idx 5054) material `m01m01fire03_scr`, record offset 352, size
44, flags `0x1FCE`, params `0x30000`, 32x32. It requests texture
`m12m01fir10` and palette `m01m01fir10_pl`.

- Source `data/map/M12M03.amdj > M12M0303.nsbmd > decoded.nsbmd`.
- `M12M03T1` (AMBL member 2, stored 43514, decoded 71712, SHA-256
  `e19524d90b3d6113...`) has a 44-entry texture dictionary and 44-entry
  palette dictionary. Texture `m12m01fir10` is present at index 4
  (`name@688`, `entry@304`, params `0x05200400`, format 1, 32x32,
  `data@10592`, raw occurrences 1). No palette in the dictionary matches
  `m01m01fir10_pl`; raw palette occurrences are 0. The fir palettes present
  are `m12m01fir01_pl`, `m12m01fir02_pl`, `m12m01fir03_pl`.
- Across all 667 area archives with banks and all 2,226 `.nsbtx` rows, the
  palette name `m01m01fir10_pl` occurs **0** times. A full scan also finds
  `m12m01fir10_pl` 0 times. The 88 fir palettes in the corpus are other names
  (for example `c01m01fir10_pl`, `c04m01fir10_pl`, `b08m10fir10_pl`).
- Current refusal: `the bank carries no palette named m01m01fir10_pl`; the
  external fallback also says `more than one archive carries m12m01fir10`.
- It became pink at `6ef64e2` after the two-sided rest-view fallback: at
  `950b96a` it was blank (0 px) because `NativeAlpha=31` was single-sided and
  faced away; the two-sided view now draws the geometry untextured (pink).
- No evidence supports a palette alias (`m01m01fir10_pl` -> one of the three
  `m12m01fir*_pl` palettes). Stays pink.

## Worked examples (19 material parts across all buckets)

Offsets are absolute byte offsets in the decoded file named. Material record
offsets are in the decoded `.nsbmd`. Bank offsets are in the decoded BTX0
(`TEX0` section starts at offset 20; `dict@` is relative to `TEX0`, while
`names@`, `entry@`, `data@` are absolute file offsets). All chain-bank example
members are AMBL members and match their loose export by decoded SHA-256.
`flags`/`params` are the material record fields at record+30 and record+20;
`w x h` are record+32 and record+34. Name hex is the 16-byte dictionary entry.

### Chain bucket: names absent or elsewhere

#### 1. idx 2026 `B01M1601` part 0 (chain, absent name)

- Source: `data/map/B01M16.amdj > B01M1601.nsbmd > decoded.nsbmd`.
- Material `Mat_f01sta01_`, record offset 320, size 44, flags `0x1FCE`,
  params `0x00030000`, 128x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1D 01 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 80 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture name `f01sta01` = `66 30 31 73 74 61 30 31 00 00 00 00 00 00
  00 00`; palette `f01sta01_pl` = `66 30 31 73 74 61 30 31 5F 70 6C 00 00
  00 00 00 00`.
- Chain bank `B01M16T1.nsbtx` = AMBL member 2, stored 23992, decoded 41032,
  SHA-256 `5a057b3c595b9814...`, loose export
  `TEXTURE_EXPORT/assets/a004976/files/B01M16T1.nsbtx`. TEX0: 22 textures
  (dict@60, names@360, entries@184), 22 palettes (names@904, entries@816),
  palette block 40404, texel block 1236.
- No match in either dictionary; raw/printable occurrences 0/0/0. The bank's
  printable names include `b01m16*` and `f01clf01` etc., but not `f01sta01`.
- Refusal: proved chain does not carry `f01sta01`; no archive carries it.
  Stays pink (absent name).

#### 2. idx 2634 `B03M05N1` part 0 (chain, absent name)

- Source: `data/map/B03M05.amdj > B03M05N1.nsbmd > decoded.nsbmd`.
- Material `Mat_b03m05win02_`, record 320, size 44, flags `0x1FCE`, params
  `0x00030000`, 64x32.
- Record bytes: `00 00 2C 00 FF FF 29 25 00 00 00 00 83 00 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 40 00 20 00 00 10 00 00 00 10 00
  00`.
- Texture name `b03m05win02` = `62 30 33 6D 30 35 77 69 6E 30 32 00 00 00
  00 00`; palette `b03m05win02_pl` = `62 30 33 6D 30 35 77 69 6E 30 32 5F
  70 6C 00 00`.
- Bank `B03M05T1.nsbtx` = member 2, stored 23085, decoded 44732, SHA-256
  `07e4fb4382d0ce23...`, loose
  `TEXTURE_EXPORT/assets/a005178/files/B03M05T1.nsbtx`. TEX0: 23 textures
  (dict@60, names@372, entries@188), 23 palettes (names@940, entries@848),
  palette block 44040, texel block 1288.
- No match; occurrences 0/0/0. The bank has `b03m05win01` (not `02`).
- Refusal: chain lacks `b03m05win02`; no archive carries it. Stays pink.

#### 3. idx 5653 `T01M0001` part 0 (chain, absent name)

- Source: `data/map/T01.amdj > T01M0001.nsbmd > decoded.nsbmd`.
- Material `Material8`, record 348, size 44, flags `0x1FCE`, params
  `0x00030000`, 64x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 00 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 40 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture name `t60stn07` = `74 36 30 73 74 6E 30 37 00 00 00 00 00 00 00
  00`; palette `t60stn07_pl` = `74 36 30 73 74 6E 30 37 5F 70 6C 00 00 00
  00 00 00`.
- Bank `T01M00T1.nsbtx` = member 2, stored 57076, decoded 103584, SHA-256
  `32c8fe91861bdc7e...`, loose
  `TEXTURE_EXPORT/assets/a006146/files/T01M00T1.nsbtx`. TEX0: 36 textures
  (dict@60, names@528, entries@240), 36 palettes (names@1408, entries@1264),
  palette block 102444, texel block 1964.
- No match; occurrences 0/0/0. Stays pink.

#### 4. idx 2066 `B01M2402` part 0 (chain, name exists in other areas)

- Source: `data/map/B01M24.amdj > B01M2402.nsbmd > decoded.nsbmd`.
- Material `Mat_b01m14sky02_`, record 320, size 44, flags `0x1FCE`, params
  `0x00030000`, 128x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 00 13 02 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 80 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture name `b01m14sky02` = `62 30 31 6D 31 34 73 6B 79 30 32 00 00 00
  00 00`; palette `b01m14sky02_pl` = `62 30 31 6D 31 34 73 6B 79 30 32 5F
  70 6C 00 00`.
- Chain bank `B01M24T1.nsbtx` = member 2, stored 18544, decoded 34060,
  SHA-256 `6e8aa1df8ca74e0f...`, loose
  `TEXTURE_EXPORT/assets/a004984/files/B01M24T1.nsbtx`. TEX0: 15 textures
  (dict@60, names@276, entries@156), 15 palettes (names@652, entries@592),
  palette block 33640, texel block 872.
- No match; occurrences 0/0/0. The name occurs in 8 workspace copies with 4
  distinct hashes, in area banks of `B01M15`, `B01M14`, `E01M03`, `B01M74`.
- Refusal: proved chain does not carry it; another-bank copies are different
  and outside the chain. Stays pink.

#### 5. idx 3084 `C04M0400` part 8 (chain, name exists in other areas)

- Source: `data/map/C04M04.amdj > C04M0400.nsbmd > decoded.nsbmd`.
- Material `Mat_c04m01wal06`, record 2784, size 44, flags `0x1FCE`, params
  `0x00030000`, 32x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 20 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture name `c04m01wal06` = `63 30 34 6D 30 31 77 61 6C 30 36 00 00 00
  00 00`; palette `c04m01wal06_pl` = `63 30 34 6D 30 31 77 61 6C 30 36 5F
  70 6C 00 00`.
- Chain bank `C04M04T1.nsbtx` = member 2, stored 38083, decoded 83228,
  SHA-256 `0a9b59b5f6fe4ce3...`, loose
  `TEXTURE_EXPORT/assets/a005393/files/C04M04T1.nsbtx`. TEX0: 31 textures
  (dict@60, names@468, entries@220), 31 palettes (names@1228, entries@1104),
  palette block 82344, texel block 1704.
- No match; occurrences 0/0/0. 14 workspace copies with 7 distinct hashes in
  area banks `C04M02`, `C04M03`, `C04M05`, `C04M06`, `C04M07`, `C04M08`,
  `C04M09`.
- Refusal: proved chain does not carry it; other-area copies differ. Stays
  pink.

### Chain bucket: source archive carries the pair (R3)

#### 6. idx 3774 `F07M0200` part 2 (chain, source archive bank)

- Source: `data/map/F07M02.amdj > F07M0200.nsbmd > decoded.nsbmd`.
- Material `Mat_b01m22sdw01`, record 1376, size 44, flags `0x1FCE`, params
  `0x00000000`, 16x16.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 02 FF F8 1F 3F
  00 00 00 00 FF FF FF FF 00 00 CE 1F 10 00 10 00 00 10 00 00 00 10 00
  00`.
- Texture `b01m22sdw01` = `62 30 31 6D 32 32 73 64 77 30 31 00 00 00 00
  00`; palette `b01m22sdw01_pl` = `62 30 31 6D 32 32 73 64 77 30 31 5F 70
  6C 00 00`.
- Selected F07 chain `F07M00T1` (55 textures) does not carry the names.
  Source archive bank `F07M02T1` = member 2, stored 60066, decoded 114616,
  SHA-256 `ee6280078b7a98e7...`, loose
  `TEXTURE_EXPORT/assets/a005617/files/F07M02T1.nsbtx`: TEX0 has 62 textures
  (dict@60, names@840, entries@344), 62 palettes (names@2344, entries@2096),
  palette block 112756, texel block 3316.
- Match: texture index 1, name@856 = requested bytes, entry@352 params
  `0x04900200` (format 1, 16x16), data@7432; palette index 1, name@2360,
  entry@2100, data@112808. Raw occurrences 1/1.
- Source second bank `F07M02T2` (member 3, stored 67866, decoded 111900)
  does not carry the pair. R3 recovers this part.

#### 7. idx 3774 `F07M0200` part 7 (chain, source archive bank)

- Same source/model. Material `Mat_b01m22bgi01`, record 1332, size 44, flags
  `0x1FCE`, params `0x00030000`, 128x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 80 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture `b01m22bgi01` = `62 30 31 6D 32 32 62 67 69 30 31 00 00 00 00
  00`; palette `b01m22bgi01_pl` = `62 30 31 6D 32 32 62 67 69 30 31 5F 70
  6C 00 00`.
- `F07M02T1`: texture index 0, name@840 exact, entry@344 params `0x2DC00000`
  (format 3, 128x64), data@3336; palette index 0, name@2344, entry@2096,
  data@112776. Raw occurrences 1/1. `F07M02T2`: no match. R3 recovers this
  part.

#### 8. idx 4473 `F01M0100` part 0 (chain, source archive bank)

- Source: `data/map/M01M12.amdj > F01M0100.nsbmd > decoded.nsbmd`.
- Material `Mat_m01m00wtr02_`, record 4684, size 44, flags `0x1FCE`, params
  `0x00030000`, 64x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 40 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture `m01m00wtr02` = `6D 30 31 6D 30 30 77 74 72 30 32 00 00 00 00
  00`; palette `m01m00wtr02_pl` = `6D 30 31 6D 30 30 77 74 72 30 32 5F 70
  6C 00 00`.
- Selected F01M01 chain `F01M01T1` (29 textures) lacks both names. Source
  bank `M01M12T2.nsbtx` = AMBL member 3, stored 29738, decoded 99524, SHA-256
  `5ca98fb169350a26...`, loose
  `TEXTURE_EXPORT/assets/a005799/files/M01M12T2.nsbtx`. TEX0: 9 textures
  (dict@60, names@204, entries@132), 9 palettes (names@436, entries@400),
  palette block 99376, texel block 560.
- Match: texture index 4, name@268 exact, entry@164 params `0x0DB02880`
  (format 3, 64x64), data@83524; palette index 4, name@500, entry@416,
  data@99476. Raw occurrences 1/1. R3 recovers this part.

#### 9. idx 4473 `F01M0100` part 2 (chain, source archive bank)

- Same source/model. Material `Mat_f01grs01_`, record 4288, size 44, flags
  `0x1FCE`, params `0x00030000`, 64x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 40 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture `f01grs01` = `66 30 31 67 72 73 30 31 00 00 00 00 00 00 00 00`;
  palette `f01grs01_pl` = `66 30 31 67 72 73 30 31 5F 70 6C 00 00 00 00 00
  00`.
- Source bank `M01M12T1` = member 2, stored 94069, decoded 127504, SHA-256
  `be614fe0efc7649b...`, loose
  `TEXTURE_EXPORT/assets/a005799/files/M01M12T1.nsbtx`. TEX0: 72 textures
  (dict@60, names@960, entries@384), 72 palettes (names@2704, entries@2416),
  palette block 125180, texel block 3836.
- Match: texture index 17, name@1232 exact, entry@520 params `0x0DB010E0`
  (format 3, 64x64), data@38416; palette index 17, name@2976, entry@2484,
  data@125744. Raw occurrences 1/1. R3 recovers this part.

### Identical-copies refusal (no rule)

#### 10. idx 6504 `p_h000b` part 0

- Source: `data/pack_lv5/chara_pc.gp2 > p_h000b.nsbmd` (no `data/map` area).
- Material `p_h000a_00`, record 316, size 44, flags `0x1FCE`, params `0`,
  32x32.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 09 FF F8 1F 3F
  00 00 00 00 FF FF FF FF 00 00 CE 1F 20 00 20 00 00 10 00 00 00 10 00
  00`.
- Texture `p_h000a_00` = `70 5F 68 30 30 30 61 5F 30 30 00 00 00 00 00 00`;
  palette `p_h000a_00_pl` = `70 5F 68 30 30 30 61 5F 30 30 5F 70 6C 00 00
  00`.
- No proved chain. 10 workspace copies under
  `TEXTURE_EXPORT/assets/a006415/export/`: `p_h000a.nsbtx` through
  `p_h009a.nsbtx`, all carrying the texture and palette name (format 3,
  32x32). Texture content has 2 distinct hashes (the `p_h000a` copy differs);
  proper palette payloads have 10 distinct hashes (for example
  `14925F5038...`, `3861BF1DA3...`, `647EE446F6...`, ...), and text+palette
  pair hashes are 10 distinct.
- Refusal: no bank carries `p_h000a_00` with identical copies only; external
  binding refused because more than one archive carries it. No trace or table
  links `p_h000b` to one of the 10 variants. Stays pink.

#### 11. idx 6515 `p_h020b` part 0 (model has two parts)

- Source: `data/pack_lv5/chara_pc.gp2 > p_h020b.nsbmd`.
- Part 0 material `p_h020a_00`, record 348, size 44, flags `0x1FCE`, params
  `0`, 32x32. Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 C0 80 1F 08
  FF F8 1F 3F 00 00 00 00 FF FF FF FF 00 00 CE 1F 20 00 20 00 00 10 00 00
  00 10 00 00`. Part 1 also requests texture `p_h020a_01` with palette
  `p_h020a_00_pl`; both parts are pink.
- Texture `p_h020a_00` = `70 5F 68 30 32 30 61 5F 30 30 00 00 00 00 00 00`;
  palette `p_h020a_00_pl` = `70 5F 68 30 32 30 61 5F 30 30 5F 70 6C 00 00
  00`.
- 10 copies `p_h020a.nsbtx` through `p_h029a.nsbtx` under `a006415/export/`,
  all carrying the name; texture contents 3 distinct, proper palettes 10
  distinct, pairs 10 distinct. Refusal as example 10. Stays pink.

#### 12. idx 7560 `d_h010b` part 0

- Source: `data/pack_lv5/chara_pd.gp2 > d_h010b.nsbmd`.
- Material `d_h010a_00`, record 316, size 44, flags `0x1FCE`, params `0`,
  64x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 C0 80 1F 09 FF F8 1F 3F
  00 00 00 00 FF FF FF FF 00 00 CE 1F 40 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture `d_h010a_00` = `64 5F 68 30 31 30 61 5F 30 30 00 00 00 00 00 00`;
  palette `d_h010a_00_pl` = `64 5F 68 30 31 30 61 5F 30 30 5F 70 6C 00 00
  00`.
- 10 copies `d_h010a.nsbtx` through `d_h019a.nsbtx` under
  `TEXTURE_EXPORT/assets/a006416/export/`; texture contents 4 distinct,
  proper palettes 10 distinct, pairs 10 distinct. Refusal as example 10.
  Stays pink.

#### 13. idx 7649 `d_h180e` part 0

- Source: `data/pack_lv5/chara_pd.gp2 > d_h180e.nsbmd`.
- Material `d_h180a_00`, record 316, size 44, flags `0x1FCE`, params `0`,
  64x64.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 C0 80 1F 09 FF F8 1F 3F
  00 00 00 00 FF FF FF FF 00 00 CE 1F 40 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture `d_h180a_00` = `64 5F 68 31 38 30 61 5F 30 30 00 00 00 00 00 00`;
  palette `d_h180a_00_pl` = `64 5F 68 31 38 30 61 5F 30 30 5F 70 6C 00 00
  00`.
- 10 copies `d_h180a.nsbtx` through `d_h189a.nsbtx`; texture contents 2
  distinct, palettes 10 distinct, pairs 10 distinct. Refusal as example 10.
  Stays pink.

### Non-printable names (R1 recovers)

#### 14. idx 2846 `C01M1000` part 2

- Source: `data/map/C01M10.amdj > C01M1000.nsbmd > decoded.nsbmd`.
- Material name field `m10stn01_`; record 1232, size 44, flags `0x1FCE`,
  params `0x00030000`, 32x32.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 00 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 20 00 20 00 00 10 00 00 00 10 00
  00`.
- Texture raw name = `63 30 31 6D 31 30 82 93 82 94 82 8E 30 31 00 00`;
  palette raw name = `61 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00` ("a").
- Chain bank `C01M10T1.nsbtx` = member 2, stored 15932, decoded 22188,
  SHA-256 `7110a70d23ac2893...`, loose
  `TEXTURE_EXPORT/assets/a005319/files/C01M10T1.nsbtx`. TEX0: 7 textures
  (dict@60, names@180, entries@124), 7 palettes (names@364, entries@336),
  palette block 21960, texel block 456.
- Exact match: texture index 6, name@276 = requested raw bytes, entry@172
  params `0x0D200A40` (format 3, 32x32), data@21468; palette index 0, name@364
  = requested raw palette, entry@336, data@21980. Raw occurrences 1/1.
  R1 recovers this part.

#### 15. idx 2896 `C01M2300` part 2

- Source: `data/map/C01M23.amdj > C01M2300.nsbmd > decoded.nsbmd`.
- Material `Mat_c01m23stn01_`, record 1588, size 44, flags `0x1FCE`, params
  `0x00030000`, 32x32.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 20 00 20 00 00 10 00 00 00 10 00
  00`.
- Texture raw = `63 30 31 6D 32 33 82 93 82 94 82 8E 30 31 00 00`; palette
  raw = `61 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00`.
- Chain bank `C01M23T1.nsbtx` = member 2, stored 18382, decoded 25680,
  SHA-256 `63abf4ffef0d7f7d...`, loose
  `TEXTURE_EXPORT/assets/a005339/files/C01M23T1.nsbtx`. TEX0: 12 textures
  (dict@60, names@240, entries@144), 12 palettes (names@544, entries@496),
  palette block 25292, texel block 716.
- Exact match: texture index 11, name@416 exact, entry@232 params `0x0D200BC0`
  (format 3, 32x32), data@24800; palette index 0, name@544 exact, entry@496,
  data@25312. Raw occurrences 1/1. R1 recovers this part.

#### 16. idx 4241 `F45M0700` part 4

- Source: `data/map/F45.amdj > F45M0700.nsbmd > decoded.nsbmd`.
- Material `Mat_f45fst06`, record 2068, size 44, flags `0x1FCE`, params
  `0x00030000`, 64x32.
- Record bytes: `00 00 2C 00 FF FF 29 25 00 00 00 00 83 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 40 00 20 00 00 10 00 00 00 10 00
  00`.
- Texture raw = `82 86 34 35 66 73 74 30 36 00 00 00 00 00 00 00`; palette raw
  = `82 86 34 35 66 73 74 30 36 5F 70 6C 00 00 00 00`.
- Chain bank `F45M00T1.nsbtx` = member 2, stored 31322, decoded 48092,
  SHA-256 `218a4ff0a4389302...`, loose
  `TEXTURE_EXPORT/assets/a005688/files/F45M00T1.nsbtx`. TEX0: 31 textures
  (dict@60, names@468, entries@220), 31 palettes (names@1228, entries@1104),
  palette block 46760, texel block 1704.
- Exact match: texture index 30, name@948 exact, entry@460 params `0x05301500`
  (format 1, 64x32), data@44732; palette index 30, name@1708 exact, entry@1224,
  data@48060. Raw occurrences 1/1. R1 recovers this part.

#### 17. idx 4242 `F45M0800` part 8 (idx 4242 also has non-printable part 6)

- Source: `data/map/F45.amdj > F45M0800.nsbmd > decoded.nsbmd`.
- Material `Mat_f45brg01`, record 1832, size 44, flags `0x1FCE`, params
  `0x00030000`, 64x64.
- Record bytes: `00 00 2C 00 FF FF 29 25 00 00 00 00 83 80 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 40 00 40 00 00 10 00 00 00 10 00
  00`.
- Texture raw = `82 86 34 35 62 72 67 30 31 00 00 00 00 00 00 00`; palette raw
  = `82 86 34 35 62 72 67 30 31 5F 70 6C 00 00 00 00`.
- Chain bank `F45M00T1` (same member and offsets as example 16): texture index
  29, name@932 exact, entry@452 params `0x2DB01400` (format 3, 64x64),
  data@42684; palette index 29, name@1692 exact, entry@1220, data@48028. Raw
  occurrences 1/1. idx 4242 has two non-printable parts: part 6
  (`Mat_f45fst06` -> texture index 30, the `82 86 34 35 66 73 74 30 36`
  pair) and part 8 (`Mat_f45brg01` -> texture index 29, the `82 86 34 35 62
  72 67 30 31` pair). R1 recovers both.

### Rotation (R2 recovers)

#### 18. idx 5644 `S14M04E1` part 0

- Source: `data/map/S14M04.amdj > S14M04E1.nsbmd > decoded.nsbmd`.
- Material `Mat_s14m01wll01_`, record 476, size 48, flags `0x1FCB`, params
  `0x40030000`, 64x64.
- Record bytes: `00 00 30 00 FF FF 00 00 00 00 00 00 80 80 1C 08 FF F8 1F 3F
  00 00 03 40 FF FF FF FF 00 00 CB 1F 40 00 40 00 00 10 00 00 00 10 00
  00 47 00 FF 0F`.
- Texture `s14m01wll01` = `73 31 34 6D 30 31 77 6C 6C 30 31 00 00 00 00
  00`; palette `s14m01wll01_pl` = `73 31 34 6D 30 31 77 6C 6C 30 31 5F 70
  6C 00 00`.
- Chain bank `S14M04T1.nsbtx` = member 2, stored 29841, decoded 85512,
  SHA-256 `1f95252e2a2545b7...`, loose
  `TEXTURE_EXPORT/assets/a006140/files/S14M04T1.nsbtx`. TEX0: 14 textures
  (dict@60, names@264, entries@152), 14 palettes (names@616, entries@560),
  palette block 85332, texel block 820.
- Exact match: texture index 12, name@456 exact, entry@248 params `0x19B02544`
  (format 6, 64x64), data@77160; palette index 12, name@808 exact, entry@608,
  data@85496. Raw occurrences 1/1.
- The only refusal is rotation: flags bits show rotation data at record+44
  (`47 00 FF 0F`). R2 recovers this part after the decomp-proved rotation
  reader is implemented.

### Missing palette (no rule; idx 5054 stays pink)

#### 19. idx 5054 `M12M0303` part 0

- Source: `data/map/M12M03.amdj > M12M0303.nsbmd > decoded.nsbmd`.
- Material `m01m01fire03_scr`, record 352, size 44, flags `0x1FCE`, params
  `0x00030000`, 32x32.
- Record bytes: `00 00 2C 00 FF FF 00 00 00 00 00 00 80 00 1F 00 FF F8 1F 3F
  00 00 03 00 FF FF FF FF 00 00 CE 1F 20 00 20 00 00 10 00 00 00 10 00
  00`.
- Texture `m12m01fir10` = `6D 31 32 6D 30 31 66 69 72 31 30 00 00 00 00
  00`; palette `m01m01fir10_pl` = `6D 30 31 6D 30 31 66 69 72 31 30 5F 70
  6C 00 00`.
- Chain bank `M12M03T1.nsbtx` = member 2, stored 43514, decoded 71712,
  SHA-256 `e19524d90b3d6113...`, loose
  `TEXTURE_EXPORT/assets/a005969/files/M12M03T1.nsbtx`. TEX0: 44 textures
  (dict@60, names@624, entries@272), 44 palettes (names@1696, entries@1520),
  palette block 70348, texel block 2380.
- Texture match: index 4, name@688 exact, entry@304 params `0x05200400`
  (format 1, 32x32), data@10592; raw texture occurrences 1. Palette match:
  none; raw palette occurrences 0. The bank's fir palettes are
  `m12m01fir01_pl`, `m12m01fir02_pl`, `m12m01fir03_pl`.
- Workspace has 6 copies (3 banks x stored/decoded) of texture `m12m01fir10`
  from `M12M02T1`, `M12M03T1`, `M12M04T1`; 0 palette `m01m01fir10_pl`.
- Refusal is the missing palette. No rule; stays pink.

## Measurements

- Denominator: 117 pink models / 183 material parts (the Q1b 6ef64e2 reason
  table and the current workspace both give these totals).
- Bucket totals (models/parts): chain 56/114 (absent 25/58 with 52 names;
  elsewhere 29/52 with 46 names and hits in 2 to 10 other areas; source-archive
  pair present 2/4); identical 53/60 (13 names); non-printable 6/7;
  rotation 1/1; missing palette 1/1.
- Among the 52 elsewhere-carrying chain parts, 50 have 1 chain bank and 2
  have 2 chain banks (`idx 3576` `D17M07T1/T2`, `idx 3592` `E01M04T1/T2`).
  All parsed chain banks matched their loose exports by decoded SHA-256.
- Identical bucket: every one of the 60 parts has 10 workspace bank copies;
  all 10 carry the requested texture and palette name; distinct texture
  content hashes 2-4; distinct proper palette hashes 10; distinct pair hashes
  10. These are colour variants, not byte-identical copies.
- Non-printable bucket: all 7 parts matched exact raw 16-byte texture and
  palette entries in their proved chain bank (raw occurrences 1/1).
- Rotation: `S14M04T1` has exact texture/palette index 12 raw match; flags
  bit2=0 selects the 4-byte extension; sine 71, cosine 4095.
- Palette scan: 2,226 `.nsbtx` rows parsed, 0 errors; 681 area archives parsed
  (667 with banks), 0 errors; 0 `m01m01fir10_pl`, 0 `m12m01fir10_pl`; 88 fir
  palettes carry other names.
- Recovery under the three proven rules: non-printable 6 models / 7 parts,
  rotation 1 / 1, source-archive chain 2 / 4: total 9 models / 12 parts.
  Remaining pink: 108 models / 171 parts.
- Prior-doc count discrepancy: the older VIS-02 text in
  `docs/specs/model-texture-binding.md` describes an earlier snapshot (24
  absent-name models / 9 names, 145 open models in two banks) on a different
  prepared build. The measured current workspace has 25 absent-name models /
  58 parts / 52 names and 117 pink models / 183 parts. The bucket and rule
  counts in this report come from the current workspace and parser run, not
  from the older text. The old "ASCII-named variants only" note for
  non-printable names is contradicted by the exact raw entries measured here.

## Defects

- **Product palette read bug (not fixed, outside read-only scope).**
  `DqixModelResources.ReadPalettes` (`src/DqixDesktop/DqixModelResources.cs`
  ~line 6735) reads palette entries from `tex + offset + k * 2`, where
  `offset = U16(record) << 3`, and ignores the TEX0 palette block base
  `tex + U32(tex + 0x38)`. The correct TEX0 formula used by the same file's
  `ReadTex0` (`TexelBlock = tex + paletteBlock`) is
  `tex + paletteBlock + offset + k * 2`. This makes decoded palette colours
  (and palette-derived cache stamps) read header/dictionary bytes instead of
  palette data. Example: `p_h000a_00` cache stamp `3018C5C6771A` matches the
  wrong base, while the proper palette at `tex + 676` differs.
- **Effect on this report's conclusion:** none. Re-hashing the proper palette
  payloads (using palette block base) still gives 10 distinct palettes and 10
  distinct pairs on all 60 identical-bucket parts; the identical-copy rule
  still refuses them. The bug is real for palette display/caching and should
  be fixed separately by the owner.
- The prior doc `model-viewer-pink-textures-2026-12-18.md` says the
  non-printable bucket's banks carry ASCII-named variants only. This is
  disproved by the raw 16-byte dictionary entries in `C01M10T1`,
  `C01M23T1`, `F45M00T1` (examples 14-17); that note should not be used as
  proof of no carrier.

## Integration

- No product change was made. R1, R2 and R3 are proposals only and need
  separate product work and tests under the owner's rule.
- R1 implementation point: exact raw 16-byte lookup in the proved chain bank
  dictionary before the `raw16:` refusal in `TryGameRuleTexture` (line ~1459).
- R2 implementation point: extend
  `DqixModelResources.MaterialAddresses` around line 1265 to read
  `ExtensionData_Bit2` when flags bit0 is set and bit2 is clear, and pass
  sine/cosine into `ResolveTextureTransform`/raster texture matrix using the
  decomp `CreateTextureMatrix_v0_Rotate...` formulas. The material binding is
  already accepted; only the transform changes.
- R3 implementation point: when a model comes from an `.amdj` member, use that
  source archive's own AMBL bank list as its chain if the selected manifest
  chain lacks the names and the source bank carries exact texture+palette
  records. Do not widen to unrelated areas.
- Leave the existing 108 models / 171 parts pink; do not add prefix, ASCII
  guessing, cross-area search or palette aliasing.

## Next action

1. Decide with Jay whether to schedule R1, R2 and R3 as separate product
   changes (expected recovery 9 models / 12 parts); verify each against its
   worked example and a fresh full pink-probe run before integrating.
2. Separately fix the `ReadPalettes` palette-block base defect and re-measure
   palette cache stamps; this does not change the identical-bucket refusal.
3. Keep the remaining 108 models / 171 parts documented as pink exceptions
   unless new game data or a research-repo proof appears.

## Blockers

- No blocker for the three proposed rules; they need owner approval and
  product implementation outside this read-only research branch.
- No proof exists in the game data or research repos for the absent-name
  chain parts (25/58), the other-area chain parts (29/52), the identical-copy
  player/hair parts (53/60) or idx 5054 (1/1). They stay pink.
