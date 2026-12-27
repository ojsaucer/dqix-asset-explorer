# Fresh render audit and unresolved cases, 2026-12-27

Release `dd89b9c4fd9ef05f950dad773cffbe4dc0e73303`. Inputs were the read-only USA ROM
and the temporary copy of Jay's `b-251d452f2153` workspace. The production renderer
and readers were compiled into temporary helper DLLs. The temporary preview harness
changed only the target-count guard to accept the 409 texture-member IDs selected
from the checked-in ledger. No visible window was opened.

## Fresh texture-member preview

409 attempted, 409 refused, 0 passed, 0 skipped. All 402 original remaining
refusals stayed refused. The seven revoked rows were rendered again and rejected
by the pixel check. They are separate from the original 402.

| Refusal reason | Count | Example |
| --- | ---: | --- |
| BNSC palette pairing missing or ambiguous | 91 | fat:42!0!1, cm_eyecol.bnsc |
| BNCG companion palette missing or ambiguous | 56 | fat:42!0!0, cm_eyecol_chara.bncg |
| BNCG per-tile palette bank ambiguous | 80 | fat:41!0, bg_bt.bncg |
| BNSC multiple fitting tilesets | 50 | fat:43!0!7, cm_face_woman_icon.bnsc |
| BNSC no fitting sibling tileset | 15 | fat:99!0!0, non.bnsc |
| NCGR OBJ pairing ambiguous in tf.gp2 | 85 | fat:1444!0, tf_1_es.NCGR |
| NCGR cell coverage incomplete | 10 | fat:1395!0!1, obj_bt.NCGR |
| NCGR affine object unsupported | 14 | fat:1406!1, obj_mm.NCGR |
| NCGR OBJ pairing unproved | 1 | fat:1400!0, obj_loading.NCGR |
| **Original subtotal** | **402** | |
| Flat-colour blank | 6 | fat:67!0!5 through fat:67!4!5, plus fat:68!5. Each was 224 by 16 pixels with zero non-background pixels. |
| Fully transparent blank | 1 | fat:1418!1. 64 by 32 pixels, alpha zero throughout, zero non-background pixels. |
| **Total** | **409** | |

A blank result on the tested row does not establish why the native composition
contains that layer or whether another native input is needed.
[Production preview probe](../../tests/coverage/DqixPreviewCompletionProbe.cs)

## Converted-export refusal register

Joined every ledger texture-member row with common-format export=no to the
per-row converted export manifest. All 789 have a named refusal there.
This is a whole-set evidence join. A fresh converted export run was not performed.

| Manifest cause | Export refusals | Preview yes | Preview no | Example | Evidence needed |
| --- | ---: | ---: | ---: | --- | --- |
| BNCG palette | 148 | 12 | 136 | fat:41!0, bg_bt.bncg | A unique native palette association and per-tile bank mapping, including rendered tiles outside the known screen. |
| BNSC pairing | 291 | 129 | 162 | fat:41!3, bg_bt_large.bnsc | A native loader link to the exact tile and palette resources, plus SCRN tile and bank bounds. |
| NCGR no grid | 224 | 113 | 111 | fat:102!0!0, cm_cellobj_mainscr_chara.NCGR | Proved native geometry or cell layout and exact palette. This historical export refusal includes a later preview conversion. A current exporter run is required before changing the export result. |
| BCFG header variants | 126 | 126 | 0 | fat:5340!7, C01M03G1.bcfg | Variant-specific header and record layout verified against the native reader, including clip count and bounds. Preview provides a partial name table. |
| **Total** | **789** | **380** | **409** | | |

[Coverage ledger](coverage-ledger.csv) ?
[Common-format export manifest](export-texture-member-common-format-manifest-2026-12-23.tsv)

## Evidence needed for entity and area gaps

- **233 of 944 equipment definitions** lack their own-number part. Example
  `equipment:12170`. Resolve an affected ID by tracing the native selection
  to an exact fallback member and checking its archive identity and hash.
- **234 of 234 tools** lack a dedicated model under the current rule. Example
  `item:22000`. A native model-loader reference would establish a link.
  A presentation choice for a tool with no evidenced model would need Jay's decision.
- **384 icon links across 193 unique item IDs** remain missing. Example
  `item:22125`, whose expected `d_i125.spr` is absent. Trace the native icon
  selection or fallback field to an exact sprite and palette/context.
- **219 of 669 3D areas** remain unlinked, including five blocked areas.
  Example `B01M05`. All 268 OBGs were checked, and 243 OBGs linked to 450 distinct
  targets. An exact loader association through a BMMP opcode, DAT map code or
  verified native equivalent would close a link. The blocked cases also need their
  recorded area prerequisites resolved before viewer acceptance.

[ROM proof pack](proof-pack-coverage-gaps-2026-12-26.md) ?
[Area association reader](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L1878)


## Fresh full-render audit of the documented pink exceptions

The desktop startup service opened Jay's copy in a headless host. The
PowerShell startup route first stopped at its symbol-evidence check. The
desktop service succeeded and built the 8,804-context model index. All 117
historical exception sources matched distinct contexts and rendered using the
current model loader and software rasterizer in the full 256 by 192 rest-pose
recipe, at yaw 0.5 and pitch 0.15. No thumbnail, glTF export, or visible
window inspection was run.

| Full-render result | Models | Unbound textured parts |
| --- | ---: | ---: |
| Visible pink pixels | 108 | 174 |
| Other geometry visible, zero pink pixels | 8 | 8 |
| Blank | 1 | 1 |
| **Total** | **117** | **183** |

Zero load or render errors and zero texture-file read errors. The fixed
camera produced 312,106 exact pink pixels. B01M1601 showed 1,332 pink pixels.
M12M0303 was blank and retained its one unbound part. The eight models with
other visible geometry and one unbound part each were B06M1100, C04M0400,
C04M0700, C04M0900, F06M0400, F56M1100, M09M1200, and X03M0303. Their result
describes pixel visibility at this camera. All 183 parts still lack bindings.
The earlier audit reported 116 visible-pink models and one blank. This run
does not establish a cause for the difference in visibility.

[Documented exceptions](model-viewer-pink-textures-2026-12-18.md) ?
[Historical full-preview recipe](models-tab-render-audit-2026-12-22-q1b.md)

## Complete unresolved-case register

Numeric ranges are inclusive. IDs in the equipment table use the equipment: prefix. Their item twins share the same model gap.

| Equipment category | Count | IDs |
| --- | ---: | --- |
| accessory | 52 | 18000-18035, 18038-18040, 18043-18055 |
| body | 27 | 13010, 13013, 13022-13023, 13160, 13170, 13175-13176, 13179, 13185, 13196, 13198-13199, 13208, 13309, 13311, 13313-13314, 13324, 13326, 13328, 13507-13508, 13510-13511, 13701, 13794 |
| footwear | 14 | 17107, 17183-17184, 17186-17187, 17195, 17395-17398, 17409, 17412, 17415-17416 |
| gloves | 16 | 15014-15015, 15022, 15025-15026, 15041-15042, 15107-15108, 15283-15284, 15293-15294, 15296-15297, 15299 |
| head | 13 | 12170, 12181, 12185-12186, 12189, 12198-12199, 12212, 12296, 12413, 12418, 12791, 12793 |
| legwear | 8 | 16211, 16219-16221, 16230, 16232-16233, 16255 |
| shield | 10 | 21011-21012, 21093, 21095, 21193-21194, 21280, 21282, 21299, 21397 |
| weapon | 93 | 19052, 19054-19055, 19060, 19063, 19069-19070, 19157-19158, 19162, 19164, 19166-19167, 20007-20008, 20011, 20014, 20016, 20018, 20020-20021, 20023, 20027-20028, 20102-20103, 20106, 20108, 20110, 20112-20113, 20121-20122, 20202-20203, 20206-20207, 20209, 20211, 20214-20215, 20304-20305, 20308-20309, 20312, 20315-20316, 20319-20320, 20413, 20416-20417, 20504-20506, 20509, 20514, 20518-20519, 20521-20522, 20604-20605, 20608, 20616, 20619-20620, 20703, 20706-20707, 20709, 20711, 20713, 20717-20718, 20802-20803, 20807-20808, 20810, 20813, 20815, 20817, 20820-20821, 20902, 20906, 20908-20909, 20912, 20916-20917 |

**Tools.** All 234 IDs with the item: prefix are 22000-22039, 22041-22053, 22070-22126, 22129, 22131-22132, 22141-22144, 22158-22160, 22162, 22164-22214, 22216-22235, 22246-22247, 22249-22251, 22253, 22255-22290.

**Icons.** These 191 IDs lack links in both entity forms: 12170, 12181, 12185-12186, 12189, 12198-12199, 12212, 12296, 12403-12404, 12409, 12413, 12417-12421, 12428, 12433-12434, 12494, 12791, 12793, 13010, 13013, 13022-13023, 13160, 13175-13176, 13179, 13185, 13196, 13198-13199, 13208, 13309, 13311, 13313-13314, 13324, 13326, 13328, 13507-13508, 13510-13511, 13701, 13794, 15014-15015, 15022, 15025-15026, 15041-15042, 15107-15108, 15283-15284, 15293-15294, 15296-15297, 15299, 16211, 16219-16221, 16230, 16232-16233, 16255, 17107, 17183-17184, 17186-17187, 17195, 17395-17398, 17409, 17412, 17415-17416, 19052, 19054-19055, 19060, 19063, 19069-19070, 19157-19158, 19162, 19164, 19166-19167, 20007-20008, 20011, 20014, 20016, 20018, 20020-20021, 20023, 20027-20028, 20102-20103, 20106, 20108, 20110, 20112-20113, 20121-20122, 20202-20203, 20206-20207, 20209, 20211, 20214-20215, 20304-20305, 20308-20309, 20312, 20315-20316, 20319-20320, 20413, 20416-20417, 20504-20506, 20509, 20514, 20518-20519, 20521-20522, 20604-20605, 20608, 20616, 20619-20620, 20703, 20706-20707, 20709, 20711, 20713, 20717-20718, 20802-20803, 20807-20808, 20810, 20813, 20815, 20817, 20820-20821, 20902, 20906, 20908-20909, 20912, 20916-20917, 21011-21012, 21093, 21095, 21193-21194, 21280, 21282, 21299, 21397. The two tool-only gaps are 22125-22126.

**Unlinked 3D areas.** B01M05, B01M06, B01M07, B01M08, B01M09, B01M10, B01M11, B01M12, B01M13, B01M14, B01M15, B01M16, B01M17, B01M22, B01M23, B01M24, B01M25, B01M26, B01M27, B01M28, B01M29, B01M30, B01M31, B01M32, B01M33, B01M34, B01M35, B01M36, B01M37, B01M38, B01M39, B01M40, B01M41, B01M42, B01M43, B01M44, B01M45, B01M46, B01M47, B01M48, B01M49, B01M50, B01M51, B01M52, B01M53, B01M54, B01M55, B01M56, B01M57, B01M58, B01M59, B01M60, B01M61, B01M62, B01M63, B01M64, B01M65, B01M66, B01M67, B01M68, B01M69, B01M70, B01M71, B01M72, B01M73, B01M74, B01M75, B01M77, B01M78, B01M79, B01M80, B01M88, B02M01, B02M02, B02M03, B02M04, B02M05, B02M06, B02M07, B02M08, B02M09, B02M10, B02M11, B02M12, B02M13, B02M14, B02M15, B02M16, B02M17, B02M18, B02M20, B02M21, B02M23, B02M24, B02M25, B02M26, B02M27, B02M28, B02M30, B02M31, B02M32, B02M33, B02M34, B02M35, B02M36, B02M37, B02M38, B02M39, B03M01, B03M02, B03M03, B03M04, B03M05, B04M01, B04M02, B04M03, B04M04, B04M05, B04M06, B04M07, B04M08, B04M09, B04M10, B05M01, B05M02, B05M03, B05M05, B05M06, B05M07, B06M01, B06M02, B06M03, B06M04, B06M05, B06M06, B06M07, B06M08, B06M09, B06M10, B06M11, B07M01, B07M02, B07M03, B07M04, B07M05, B07M06, B07M07, B07M08, B07M09, B07M10, B07M11, B08M01, B08M02, B08M03, B08M04, B08M05, B08M06, B08M07, B08M08, B08M09, B08M10, B08M11, B08M12, B08M13, B08M15, B08M16, B08M17, B08M18, B09M01, B09M02, B09M03, B10M01, B10M02, B99M01, C04M10, D17M07, E01M01, E01M02, E01M03, E01M04, E01M05, E01M06, E01M07, E01M08, E01M10, E01M11, F01M01, F01M02, F07M02, F10M01, F34M01, F99, F99M01, F99M02, M01M12, M09M15, M12M10, M12M11, M13M99, O01a, O01b, S01M02, S14M05, T02M99, X01, X01M10, X03, X03M09, X04M25, X05, X05M10, X05M11, X05M12, X05M13, Z01M01, Z02M01, Z03M01, Z04M01, Z05M01.

**Blocked among those areas.** B01M73, B01M75, B02M02, B04M03, B08M03.

| Blocked area | Missing bank recorded by the workspace |
| --- | --- |
| B01M73 | B07M73T1 |
| B01M75 | B01M61T1 |
| B02M02 | B02M0200 |
| B04M03 | B04M04T1 |
| B08M03 | B08M01T3 |
