# Coverage gap proof pack, 2026-12-26

Checked release `ffe3e24371bf5c98a28c789489f6ad9af1bdce2e` and confirmed
[GitLab pipeline 3251506231](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3251506231)
succeeded on it. Read the USA ROM with SHA-256
`a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`
and reused the temporary copy of Jay's `b-251d452f2153` prepared workspace.
The ledger and prepared inventory share all 104,031 resource IDs. All joins
and counts below cover their stated sets. Named examples identify rows only.

## Unreferenced ranges

I independently read the 7,516 FAT pairs. Their spans plus seven nonempty named
regions have an exact complement of 7,463 ranges, totaling 12,197,582 bytes.
Every range matched both the ledger and inventory SHA-256. The 7,461 alignment
ranges each contain only 0xFF, are 4 to 508 bytes long, and end on a 512-byte
boundary. Seven are adjacent to a non-FAT boundary on at least one side. The
tail is all 0xFF and ends at the physical end of the ROM. The extended header
is the fixed 0x200 to 0x4000 platform range.

| Family | Cause | Ledger / measured | Bytes | Example | Status and verdict |
| --- | --- | ---: | ---: | --- | --- |
| unreferenced | Erased alignment fill | 7,461 / 7,461 | 1,662,218 | gap:0x0009FD00 | Proven as physical padding. Provable now. |
| unreferenced | Erased ROM tail | 1 / 1 | 10,519,492 | gap:0x0F5F7C3C | Proven as physical tail fill. Provable now. |
| unreferenced | DSi extended-header metadata | 1 / 1 | 15,872 | gap:0x00000200 | Proven as the named platform range. Provable now. |

All 7,463 are outside FAT file spans. No group needs an arbitrary asset
assignment. A search for arbitrary runtime reads of absolute ROM offsets was
not run. The proof covers the game filesystem and named regions. The extended
header may be used as platform metadata. [Ledger](coverage-ledger.csv) ?
[Prior gap definitions](v1-unreferenced-ledger-2026-12-24.md)

## Known gaps

| Gap | Current ledger and measured workspace counts | Named example | Verdict and evidence needed |
| --- | --- | --- | --- |
| Texture-member preview refusals | 409 ledger preview=no. Of the 415 original refusals, the whole-set audit reproduced 13 conversions and 402 refusals. A further 7 former passes were revoked as blank PNGs. | fat:1444!0, tf_1_es.NCGR | Needs more research for the remaining bindings and layouts. See the breakdown below. |
| Equipment without own-number model | Entity measure. The resource ledger has no like-for-like count. Measured 233 of 944 equipment definitions. | equipment:12170, p_m170/d_m170 absent | Needs more research. Trace the native shared-part or fallback selection. |
| Tools without model | Entity measure. Measured 234 of 234 tool definitions, with no dedicated family under the proved rule. | item:22000 | Needs a rule decision from Jay only if tool rows are expected to show a 3D view without an evidenced native model. Their current metadata and icon paths remain available where supported. |
| Missing icons | Relationship measure. Measured 384 absent links, with 191 equipment rows plus 193 item rows. That represents 193 unique item IDs because 191 have both entity forms. | item:22125, expected d_i125.spr | Needs more research. Prove the fallback icon or native loader assignment. |
| Empty placeholders | 250 ledger preview=no and common-format export=no. Decoded all 250 from 50 ROM-matched packs. Every member is 16 bytes with zero payload and the same inventory SHA-256. | fat:3722!1, ev01350_de.bin | Provable now as payload-free. Any metadata-only success classification would need a rule decision from Jay. |
| 3D areas without 2D link | Area measure. Measured 219 of 669 with no admitted link, including 214 supported areas and 5 blocked. | B01M05 | Needs more research. Decode or trace a loader reference before adding any association. |
| Documented pink binding exceptions | Material measure. The resource ledger cannot express 183 parts across 117 models. Recounted the historical full-preview list and matched all 117 identities and stored model hashes on Jay's copy, with 50 source archive files matched directly to ROM bytes. A current full render was not run. | M12M0303, requested palette m01m01fir10_pl absent in the recorded evidence | Needs more research on native binding evidence. Keep the documented exceptions and exact binding rules. |

I checked all 2,122 equipment and item entities against 1,178 native item-name
IDs. Independent archive traversal reproduced the model and icon presence
decisions. The two model archives, the name archive and 985 distinct present
icon files matched the ROM bytes. The 233 equipment rows split into 93 weapons,
52 accessories, 27 body, 16 gloves, 14 footwear, 13 head, 10 shields and 8 legwear.
The two tool icon gaps are counted once each. Missing own-number resources
leave runtime fallback unresolved. [Equipment metadata](agent1-equipment-metadata-2026-12-26.md)

The map run resolved all 268 OBGs through the current association reader, with
243 OBGs yielding 450 distinct 3D targets. All 1,350 AMBL/AMDJ inputs, the
minimap package and maplist9 matched ROM bytes. The measured 219 is an
association count. It does not assert that those areas lack all possible 2D imagery.
[Association reader](../../src/DqixDesktop/Maps/DqixAreaScenes.cs#L1878)

The historical pink list has 116 visibly pink models and 182 visible parts,
plus one documented binding exception with a culled part, M12M0303. This
explains 116/182 versus 117/183 in the historical evidence. The dated
[material evidence](pink-texture-evidence-2026-12-22.md) identifies three
candidate strict rules for 12 parts across 9 models. Those are research
results and are not subtracted from the release exception register here.
[Exception register](model-viewer-pink-textures-2026-12-18.md) ?
[Historical whole-set full-preview list](models-tab-render-audit-2026-12-22-q1b-list.md)

## Texture refusal breakdown

Reran the independent texture verifier on Jay's copy with only a temporary
input-path adapter for its relative-path catalog. It passed 1,014 checks
with zero failures. The union of old and current refusal IDs has 422
members. All 422 prepared member hashes matched the inventory and manifest,
and all 62 distinct parent FAT files matched ROM bytes. Exactly 13 old
refusal IDs left the set and 7 former pass IDs entered it. Six revoked rows
were recorded as flat colour and one as all transparent. Fresh rendering of
those seven revoked rows was not run.

| Cause | Rows | Named example | Verdict and evidence needed |
| --- | ---: | --- | --- |
| BNSC palette choice | 91 | fat:42!0!1, cm_eyecol.bnsc | Needs more research. Prove which fitting BNCL the loader chooses. |
| BNCG unresolved palette pairing | 56 | fat:1468, windata3.bncg | Needs more research. Prove its companion, or distinguish competing companions for packed rows. |
| BNCG per-tile bank unresolved | 80 | fat:41!0, bg_bt.bncg | Needs more research. Prove a bound screen and bank for previously unreferenced tiles. |
| BNSC multiple fitting tilesets | 50 | fat:43!0!7, cm_face_woman_icon.bnsc | Needs more research. Trace which BNCG supplies the screen. |
| BNSC missing tileset companions | 15 | fat:99!0!0, non.bnsc | Needs more research. Trace the external tileset and palette source. |
| NCGR without palette or cell data in tf.gp2 | 85 | fat:1444!0, tf_1_es.NCGR | Needs more research. Trace the runtime palette and layout. |
| NCGR mode-2 incomplete tile coverage | 10 | fat:1395!0!1, obj_bt.NCGR | Needs more research. Corrected address arithmetic still leaves 149 tiles without proved use across the 10 rows. |
| NCGR with affine cell | 14 | fat:1406!1, obj_mm.NCGR | Needs more research. Capture the runtime affine matrix before a reader can apply it. |
| NCGR with no cell companion | 1 | fat:1400!0, obj_loading.NCGR | Needs more research. Prove the native layout. |
| Added blank-render refusals | 7 | fat:67!0!5, luida_m_selback.bnsc | Needs more research. Establish whether the native composition legitimately yields a blank layer or needs another proven input. |

The ledger measures 5,609 texture-member occurrences. Its 409 preview
refusals equal 402 plus 7. Its 789 common-format export refusals include
409 preview refusals and 380 preview passes. These columns measure separate
capabilities. The inventory and ledger counts for unreferenced ranges and
placeholders agree. The semantic, area and material totals use different
units and cannot be matched to one ledger row each.
[Conversion verifier](../../tests/agent1/Verify-DqixTextureMemberConversions.ps1) ?
[Current scoped preview manifest](manifests/preview-completion-scoped-2026-12-26.csv)

No window, executable build or new render audit was run. No original workspace
was modified. The two thumbnail issues and the glTF transparency issue were
outside this proof pack.
