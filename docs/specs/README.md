# Specs index

Format, data-layout and contract specifications for the DQIX resource families.
Current release state is in `docs/release/STATUS.md`; current technical notes are
in `docs/README.md` and `docs/workbench/README.md`. Each spec keeps its own dated
evidence and limits; where one disagrees with the current release record, the
current release record wins.

Current integration contracts to read first:

- [resource-accounting-contract.md](resource-accounting-contract.md) — shared
  count definitions, reconciliation rules and guarantees for the universal
  inventory and All Files.
- [all-files-resource-access-contract.md](all-files-resource-access-contract.md) —
  universal inventory schema and All Files access contract.
- [universal-resource-inventory.md](universal-resource-inventory.md) — universal
  resource inventory contract.
- [universal-resource-inventory-integration.md](universal-resource-inventory-integration.md) —
  integration requirements for the universal inventory.
- [movies-family.md](movies-family.md) — movie family contract and measured record.
- [model-texture-binding.md](model-texture-binding.md) — model to texture binding rules.

## All specifications

| Spec | Title |
| --- | --- |
| [actdamage-a-table.md](actdamage-a-table.md) | actdamage_a |
| [actdamage-b-table.md](actdamage-b-table.md) | actdamage_b |
| [actdt-a-table.md](actdt-a-table.md) | actdt_a |
| [actdt-b-table.md](actdt-b-table.md) | actdt_b |
| [actname-table.md](actname-table.md) | actname |
| [alchemy-table.md](alchemy-table.md) | Alchemy table |
| [all-files-resource-access-contract.md](all-files-resource-access-contract.md) | Universal inventory actual schema and All Files access contract |
| [ambl-bmbl.md](ambl-bmbl.md) | AMBL and BMBL: area groups and texture banks |
| [area-cast.md](area-cast.md) | Area cast (`<area>.npc`): who stands in an area, where |
| [battle-action-table.md](battle-action-table.md) | Battle action script (.bact) |
| [beff-effect-table.md](beff-effect-table.md) | BEFF effect table: evidence, not a proved layout |
| [beff.md](beff.md) | BEFF effects |
| [bin-scripts.md](bin-scripts.md) | `.bin` tables and scripts |
| [bmdj.md](bmdj.md) | BMDJ area placement script |
| [bstr-table.md](bstr-table.md) | bstr text tables |
| [coverage-method.md](coverage-method.md) | Coverage method: eight populations, kept apart |
| [equipment-table.md](equipment-table.md) | Equipment stats table (USA ROM) |
| [event-script.md](event-script.md) | SB2 script bank (`.stb`) |
| [expadj-table.md](expadj-table.md) | expadj |
| [font-banks.md](font-banks.md) | Font banks: the `fi` and `fd` headers |
| [gpc-method-3.md](gpc-method-3.md) | GPC2 compression method 3 (Huffman) |
| [gpc2.md](gpc2.md) | GPC2 container and Level-5 compression |
| [item-prices.md](item-prices.md) | Item prices |
| [item-tmn-table.md](item-tmn-table.md) | item_tmn |
| [itembtlprm-table.md](itembtlprm-table.md) | itembtlprm |
| [itemdrop2-table.md](itemdrop2-table.md) | itemdrop2 |
| [itemexpl-table.md](itemexpl-table.md) | Item explanation table (itemexpl) |
| [itemplace2-table.md](itemplace2-table.md) | itemplace2 |
| [items-table.md](items-table.md) | Items table |
| [lia-screen-layer.md](lia-screen-layer.md) | LIA screen layers |
| [lia.md](lia.md) | LIA layout screens |
| [map-extent.md](map-extent.md) | Map extent and the coordinate frame |
| [map-link-table.md](map-link-table.md) | Map link table (`.bmbl`): regions, doorways and the start point |
| [mapname.md](mapname.md) | `bin\mapname.bin`: a name table |
| [mbk.md](mbk.md) | MBK map blocks |
| [model-texture-binding.md](model-texture-binding.md) | Model to texture binding |
| [mods.md](mods.md) | MODS movie container (Nintendo DS "Mobiclip") |
| [mon-moddata-table.md](mon-moddata-table.md) | mon_moddata |
| [monster-records-verified-2026-12-29.md](monster-records-verified-2026-12-29.md) | Verified monster records and reconciliation |
| [mon-trv-table.md](mon-trv-table.md) | mon_trv1 and mon_trv2 |
| [monsters-table.md](monsters-table.md) | Monsters table |
| [movies-family.md](movies-family.md) | The movie family, contract and measured record |
| [nanr.md](nanr.md) | NANR (NBAN) cell animation bank |
| [ncer.md](ncer.md) | NCER (RECN) cell bank |
| [npc.md](npc.md) | `.npc` scenario archives |
| [nsbca.md](nsbca.md) | NSBCA (BCA0) skeletal animation |
| [nsbma.md](nsbma.md) | NSBMA (BMA0) material colour animation |
| [nsbmd.md](nsbmd.md) | NSBMD (BMD0) model |
| [nsbta.md](nsbta.md) | NSBTA (BTA0) texture-coordinate animation |
| [nsbtp.md](nsbtp.md) | NSBTP (BTP0) texture pattern animation |
| [nsbtx.md](nsbtx.md) | NSBTX (BTX0) texture bank |
| [pac-named-entry-chain.md](pac-named-entry-chain.md) | PAC named-entry chain (`.pac`) |
| [pac.md](pac.md) | PAC containers |
| [param-blocks.md](param-blocks.md) | `data/data/tmap/param.pac` blocks |
| [placement-shapes.md](placement-shapes.md) | `.bmbl` placement shapes: `0x73` and its `0x74` body |
| [quests-table.md](quests-table.md) | Quest tables |
| [refusals.md](refusals.md) | Refusals: what the 661 refused rows are |
| [resource-accounting-contract.md](resource-accounting-contract.md) | Resource accounting contract |
| [refused-tables.md](refused-tables.md) | Tables the script reader refuses |
| [screen-layers.md](screen-layers.md) | Screen layers: NCGR, NCLR, NSCR |
| [script-family.md](script-family.md) | Script family: the tagged data table |
| [script-opcodes.md](script-opcodes.md) | Script opcodes across the corpus |
| [skl-art-table.md](skl-art-table.md) | skl_art |
| [spr.md](spr.md) | `.spr` sprite sheets |
| [ssar-entry-walk.md](ssar-entry-walk.md) | SSAR entry walk: entry-bounded by default |
| [ssar-sound-effect-binding.md](ssar-sound-effect-binding.md) | SSAR sound-effect binding |
| [sseq-tick-walk.md](sseq-tick-walk.md) | SSEQ tick walk: variable-length values and the SSAR base (COV-07) |
| [string-bank.md](string-bank.md) | Id/offset string banks |
| [strstd-table.md](strstd-table.md) | strstd |
| [stub-events.md](stub-events.md) | Event scripts (SB2) |
| [tv-table.md](tv-table.md) | tv |
| [universal-resource-inventory-integration.md](universal-resource-inventory-integration.md) | Universal resource inventory: integration requirements |
| [universal-resource-inventory.md](universal-resource-inventory.md) | Universal resource inventory contract |

Older research records that are not specs live in `docs/workbench/`; see its
index for current notes and dated records.
