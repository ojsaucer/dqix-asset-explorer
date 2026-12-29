# Monster records, USA verification (2026-12-29)

## Result and scope

This report tests `data/data/prm/mon_moddata.nat` against the retail USA `YDQE` image and
`mon_btldata.nat`, then cross-checks monster names and values against the DQ9Recompiled
Companion static pack. The ROM was read only. The raw JSON dump and downloaded pack remain in
`%TEMP%`; the checked-in index contains decoded values and joins, not ROM byte dumps or assets.

USA image SHA-256: `a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32`.

| Input | Size | SHA-256 |
|---|---:|---|
| `mon_moddata.nat` | 28,036 | `a58e3c40466d0e930066a4f0fd98492f2b1b6bd501610ae865ca4930bca3ee17` |
| `mon_btldata.nat` | 57,820 | `667160c25d266f4177814d7a7c8f2c990f9696602e96b15c836a1bb38e734421` |
| `mon_data.gp2` | 59,036 | `3ad7e482584520e1d5c2b4befdad7788b90acd84130f7d7b83f5e3b989e5b559` |
| `mon_list.gp2` | 45,232 | `ca0aad1c052de3a545db1f1fd0a71c9fb03afc774be4420beebf643931204cc9` |

The research decoder is [dump-monsters.mjs](../../research/monster-records-2026-12-29/dump-monsters.mjs).
The compact 438-row result is [monster-records-index-2026-12-29.json](../../data/monster-records-index-2026-12-29.json).
The ROM-backed regression is [Test-DqixMonsterRecords.ps1](../../tests/Test-DqixMonsterRecords.ps1).
The full connected per-record profiles, encounter rows and animation-assignment evidence are in
[monster-profiles-connected-2026-12-29.md](monster-profiles-connected-2026-12-29.md) and
[monster-profiles-2026-12-29.json](../../data/monster-profiles-2026-12-29.json).

## Record identity and counts

The `mon_moddata.nat` header is a u32: low 12 bits = 438, high 20 bits = 0. The body closes
exactly at `4 + 438 * 64 = 28,036`, so there is no trailing string block. `mon_btldata.nat`
has 438 records of 132 bytes; `mon_data.gp2` has 438 English definition rows. All three tables
join one-to-one by internal monster number, with 0 misses. The table order also agrees for all
438 rows. The internal number is a sparse identifier, not the row ordinal: the 438 distinct
numbers span 1 through 900 in these ranges:

`1-64, 75-153, 157-208, 212-298, 300-347, 500-514, 600-660, 747-764, 769-779, 800-801, 900`.

There are 345 `mon_list_en.nat` rows. Its list count does not define the number of internal
battle records or bestiary entries.

## 64-byte layout and evidence states

**Verified** means directly checked against USA table structure or exact row-by-row equality.
**Corroborated** means the field role also agrees with an external description or independent
reference data. **Candidate** is a plausible interpretation lacking a decisive check.
**Conflicting** means evidence disagrees. **Unknown** means no field meaning is established.
No copied numeric field below conflicts with `mon_btldata`. Of 23 non-overlapping field slices, 13 are **Verified**, 7 **Corroborated**, and 3 remain **Unknown**; none is Candidate or Conflicting. The companion no-drop omissions are explained row by row below.

| Offset | Width / signedness | Meaning | State and result |
|---:|---|---|---|
| `+0x00` | u16 | Internal monster number | **Verified**; joins `mon_data +0x08` and low 15 bits of `mon_btldata +0x00`, 438/438. |
| `+0x02` | u16 | Max HP, points | **Verified**; equals `mon_btldata +0x5C`, 438/438. |
| `+0x04` | u16 | Max MP, points | **Verified**; equals `mon_btldata +0x5E`, 438/438. |
| `+0x06` | u16 | Agility | **Verified**; equals `mon_btldata +0x64`, 438/438. |
| `+0x08` | u16 | Attack | **Verified**; equals `mon_btldata +0x60`, 438/438. |
| `+0x0A` | u16 | Defence | **Verified**; equals `mon_btldata +0x62`, 438/438. |
| `+0x0C` | u32 | Selected/reordered bits from `mon_btldata +0x10` | **Verified** exact bit mapping on all rows; subfield labels below. |
| `+0x0C bits 0-2` | 3 bits | AI rule selector (source bits 5-7) | **Corroborated** by the DQIX wiki label. |
| `+0x0C bits 3-8` | 6 bits | Once-per-battle mask (source bits 20-25) | **Corroborated** by the DQIX wiki description. |
| `+0x0C bits 9-11` | 3 bits | Extra actions per turn (source bits 8-10) | **Corroborated**; matches Companion `acts` for all 307 base entries. |
| `+0x0C bits 12-19` | 8 bits | Source bits 11-18 | **Unknown** role; transfer is verified. |
| `+0x0C bits 20-21` | 2 bits | Source bits 3-4 | **Unknown** role; transfer is verified. |
| `+0x0C bits 22-31` | 10 bits | Constant zero | **Verified** value in 438/438; the former `+0x0F` row was not a separate field but part of this u32 word. |
| `+0x10..+0x25` | 22 x u8 | Element and ailment resistance values | **Verified** exact copy of `mon_btldata +0x6C..+0x81`; bytes use hundredths per wiki. |
| `+0x10..+0x16` | 7 x u8 | Seven elemental values | **Corroborated**; matches Companion `elements` for all 307 primary entries. |
| `+0x17` | u8 | Element 8 (plain Attack) resistance | **Corroborated**; this slot is 100 in all 438 USA rows, and the DQIX wiki identifies element 8 as plain Attack and reports 100 across all 438. |
| `+0x18..+0x25` | 14 x u8 | Ailment values | **Corroborated**; matches Companion `ailments` for all 307 primary entries. |
| `+0x26..+0x27` | 2 x u8 | Auxiliary bytes | **Unknown** meaning; both are zero in all rows and copy `mon_btldata +0x82..+0x83`. |
| `+0x28` | u32 | Experience | **Verified**; exact copy of `mon_btldata +0x08`, 438/438. |
| `+0x2C` | u32 | Gold | **Verified**; zero-extended copy of `mon_btldata +0x0C`, 438/438. |
| `+0x30..+0x31` | 2 x u8 | Drop chance steps | **Verified** copies of `mon_btldata +0x02..+0x03`, 438/438. |
| `+0x32..+0x3D` | 6 x u16 | Action numbers | **Corroborated** as the same six values at `mon_btldata +0x18..+0x23`; names/selection semantics remain unproved. |
| `+0x3E..+0x3F` | 2-byte tail padding | Native 64-byte monster-record struct padding | **Verified**; the USA decomp struct has 62 bytes of named fields and two tail-padding bytes under 4-byte alignment; every ROM row has zero there. |

The packed-word mapping is:

| Destination bits | Source in `mon_btldata +0x10` | Interpretation |
|---:|---:|---|
| 0-2 | 5-7 | AI rule selector |
| 3-8 | 20-25 | Once-per-battle mask |
| 9-11 | 8-10 | Extra actions |
| 12-19 | 11-18 | Unknown |
| 20-21 | 3-4 | Unknown |

The decoder independently reconstructed the packed destination from those source masks for all
438 rows. Source bits 0-2, 19, and 26-31 are omitted. The top ten destination bits are zero in
every row.

### Agility versus defence counterexample

The candidate interpretation that left `+0x06` and `+0x0A` ambiguous is rejected. The rows
below differ, and both values agree with the independently decoded battle-table offsets:

| Internal id | Monster | `+0x06` agility | `+0x0A` defence | `mon_btldata` |
|---:|---|---:|---:|---|
| 2 | She-slime | 25 | 18 | AGI 25 / DEF 18 |
| 4 | Dracky | 18 | 12 | AGI 18 / DEF 12 |
| 3 | Metal slime | 89 | 256 | AGI 89 / DEF 256 |

The first record is also consistent with HP 8, MP 2, ATK 10, AGI 7, DEF 7; the equal 7s
alone cannot settle the two fields.

## Reconciliation: 307, 309, and 438

These are different counting systems and should not be forced into a one-to-one mapping.

- The companion pack has **307 base bestiary entries** (keys 1-307) plus **2 added entries**,
  left claw (308) and right claw (309). Its base entries reference 343 distinct internal IDs;
  all 343 exist in the USA tables. The two additions reference six more IDs, also all present.
- The USA definition/battle tables have **438 internal rows** and **308 distinct `kind` values**
  including kind 0. There are 9 kind-zero rows and 130 rows beyond one-per-kind across 55
  multi-row kinds. Identical kinds and repeated model codes represent separate battle records.
- The companion's 17 `forms` groups contain 37 form rows; those are companion-defined progression
  forms, not a promise that each form has a separate USA `mon_data` row.
- The `mon_list` count is 345 rows, a UI/list table with its own selection and grouping behavior.

Examples:

- Slime bestiary 1 references IDs `1, 266, 267, 290, 291`; its companion form rows group
  distinct stats/model choices under one bestiary entry.
- Mortamor bestiary 303 has primary internal ID 508 and later internal battle rows 638-643.
  The companion separately adds left claw IDs `509, 776, 777` (model `b108b`) and right claw
  IDs `510, 778, 779` (model `b108c`), both linked to Mortamor. These are concrete reasons that
  a 309-entry library and the 438-row battle table are not the same inventory.
- Other rows not mapped by companion ID include legacy grotto-boss ranks: Dragonlord IDs 600-601
  share kind 295/model `b100a`, while Baramos IDs 606-609 share kind 297/model `b102a` with its
  primary record 502. These rows are not evidence of unused data.
- Kind zero includes the six added claws, Aquila (800), Corvus (801), and ID 900. ID 900 has a
  blank English name, model code `z060c`, and 32,000 HP. Their runtime encounter roles are not
  established here; do not label them unused solely from `kind == 0`.

Across all 438 rows there are 312 distinct model codes. Fifty-seven codes are shared by multiple
rows (183 rows total), including `b104a` for Psaro IDs 504 and 614-620 and `b111a` for Rhapthorne
IDs 513 and 654-660. The semantic index separately records 438 verified model-resource links.
Its 5,419 animation-resource relationships are **inferred package associations**: they point to
named clips in the same enemy package, but runtime clip selection was not traced. They are not
claims that `mon_moddata` contains animation IDs.

## 30-entry companion comparison

The decoder compared the primary USA record for each listed bestiary entry with the static
companion pack. All 30 matched HP, MP, attack, defence, agility, EXP, gold, extra actions, model
code, and family. The resistance arrays also match for all 30. Six cases below have unequal
DEF/AGI and therefore test orientation; equal-value examples are included as controls.

| Bestiary | Name | Internal id | DEF | AGI | Result |
|---:|---|---:|---:|---:|---|
| 1 | Slime | 1 | 7 | 7 | match |
| 2 | Cruelcumber | 57 | 9 | 10 | match |
| 3 | Teeny sanguini | 56 | 6 | 15 | match |
| 4 | Sacksquatch | 63 | 8 | 8 | match |
| 5 | Batterfly | 32 | 12 | 9 | match |
| 6 | Dracky | 4 | 12 | 18 | match |
| 7 | Bodkin archer | 23 | 12 | 10 | match |
| 8 | Bag o' laughs | 43 | 14 | 24 | match |
| 9 | Mecha-mynah | 20 | 38 | 9 | match |
| 10 | Firespirit | 7 | 9 | 9 | match |
| 14 | She-slime | 2 | 18 | 25 | match |
| 15 | Funghoul | 9 | 17 | 19 | match |
| 16 | Bubble slime | 26 | 15 | 8 | match |
| 17 | Wooper trooper | 60 | 24 | 28 | match |
| 18 | Betterfly | 33 | 16 | 44 | match |
| 19 | Meowgician | 12 | 20 | 32 | match |
| 20 | Ragged reaper | 142 | 24 | 36 | match |
| 46 | Metal slime | 3 | 256 | 89 | match |
| 54 | Drackyma | 6 | 58 | 70 | match |
| 70 | Beakon | 91 | 65 | 68 | match |
| 91 | Claw hammer | 207 | 90 | 90 | match |
| 180 | Blastoad | 151 | 160 | 101 | match |
| 250 | Mandrake monarch | 240 | 496 | 250 | match |
| 290 | Hammibal | 335 | 442 | 188 | match |
| 297 | Baramos | 502 | 400 | 200 | match |
| 300 | Estark | 505 | 590 | 320 | match |
| 301 | Nimzo | 506 | 520 | 170 | match |
| 302 | Murdaw | 507 | 415 | 240 | match |
| 303 | Mortamor | 508 | 520 | 300 | match |
| 307 | Rhapthorne | 513 | 550 | 230 | match |

Additional independent spot checks use the DQIX wiki's monster entries for Slime, She-slime,
Metal slime, Drackyma, Beakon, and Blastoad: name and the published experience/gold/stat values
agree. For drops, Slime's USA table resolves IDs 22000/22087 at steps 1/2 (1/8 and 1/16), and
Metal slime IDs 22001/22045 at steps 4/6 (1/64 and 1/256), matching published item/drop lists.

The 42 raw drop mismatches are all no-effective-drop cases, not EU/USA disagreements or parse
errors. In every row below, the companion omits the property; USA chance step 7 means “never”
according to the in-ROM chance table at `0x021FD888`, used by `func_ov023_021f454c`. Sixteen
rare rows retain a nonzero item id in the USA table, but step 7 makes those ids inert. This is a
sparse companion representation of no drop, not a second drop source.

| Drop | Bestiary | USA internal id | USA item id | USA step | Companion field | Reconciliation |
|---|---:|---:|---:|---:|---|---|
| common | 273 | 316 | 0 | 7 | omitted | no drop |
| common | 276 | 319 | 0 | 7 | omitted | no drop |
| common | 277 | 320 | 0 | 7 | omitted | no drop |
| rare | 257 | 300 | 0 | 7 | omitted | no drop |
| rare | 258 | 301 | 0 | 7 | omitted | no drop |
| rare | 259 | 302 | 0 | 7 | omitted | no drop |
| rare | 260 | 303 | 0 | 7 | omitted | no drop |
| rare | 261 | 304 | 0 | 7 | omitted | no drop |
| rare | 262 | 305 | 22108 | 7 | omitted | no drop; retained id is inactive |
| rare | 263 | 306 | 0 | 7 | omitted | no drop |
| rare | 264 | 307 | 0 | 7 | omitted | no drop |
| rare | 265 | 308 | 0 | 7 | omitted | no drop |
| rare | 266 | 309 | 0 | 7 | omitted | no drop |
| rare | 267 | 310 | 0 | 7 | omitted | no drop |
| rare | 268 | 311 | 0 | 7 | omitted | no drop |
| rare | 269 | 312 | 0 | 7 | omitted | no drop |
| rare | 270 | 313 | 22074 | 7 | omitted | no drop; retained id is inactive |
| rare | 271 | 314 | 22116 | 7 | omitted | no drop; retained id is inactive |
| rare | 272 | 315 | 18013 | 7 | omitted | no drop; retained id is inactive |
| rare | 273 | 316 | 0 | 7 | omitted | no drop |
| rare | 274 | 317 | 0 | 7 | omitted | no drop |
| rare | 275 | 318 | 0 | 7 | omitted | no drop |
| rare | 276 | 319 | 0 | 7 | omitted | no drop |
| rare | 277 | 320 | 0 | 7 | omitted | no drop |
| rare | 278 | 339 | 0 | 7 | omitted | no drop |
| rare | 279 | 341 | 0 | 7 | omitted | no drop |
| rare | 280 | 342 | 0 | 7 | omitted | no drop |
| rare | 281 | 343 | 0 | 7 | omitted | no drop |
| rare | 282 | 340 | 0 | 7 | omitted | no drop |
| rare | 295 | 500 | 22259 | 7 | omitted | no drop; retained id is inactive |
| rare | 296 | 501 | 22259 | 7 | omitted | no drop; retained id is inactive |
| rare | 297 | 502 | 22264 | 7 | omitted | no drop; retained id is inactive |
| rare | 298 | 503 | 22264 | 7 | omitted | no drop; retained id is inactive |
| rare | 299 | 504 | 22262 | 7 | omitted | no drop; retained id is inactive |
| rare | 300 | 505 | 22262 | 7 | omitted | no drop; retained id is inactive |
| rare | 301 | 506 | 22260 | 7 | omitted | no drop; retained id is inactive |
| rare | 302 | 507 | 22261 | 7 | omitted | no drop; retained id is inactive |
| rare | 303 | 508 | 22261 | 7 | omitted | no drop; retained id is inactive |
| rare | 304 | 514 | 0 | 7 | omitted | no drop |
| rare | 305 | 511 | 22260 | 7 | omitted | no drop; retained id is inactive |
| rare | 306 | 512 | 22263 | 7 | omitted | no drop; retained id is inactive |
| rare | 307 | 513 | 22263 | 7 | omitted | no drop; retained id is inactive |

All 42 omissions were checked against the Companion `game.json` property presence and the USA
`mon_btldata` item/step bytes. No companion internal ID is missing from the USA tables.
## Runtime consumer and existing-work audit

The direct consumer is now proved in the USA overlay, independently of the identical values:

1. Retail overlay 17 is mapped by `y9.bin` at RAM origin `0x0218B5A0`, expanded size 314,688. Its decoded data contains the NUL-terminated path `data/prm/mon_moddata.nat` at RAM address `0x021D7638` (overlay byte offset `0x4C098`). The stored USA overlay SHA-256 is `9291a7929484890ae3579f3944ef7db46605acaae42d191f460092471193d163`.
2. USA decomp function `func_ov017_0219fda0` (`src/Combat/Overlay_17/017_0219fda0.cpp`) passes that exact path to `LoadFileIntoMemory`, then calls `DeserializeElementBuffers020a8e9c` on success.
3. `DeserializeElementBuffers020a8e9c` copies the four-byte header, calls `GetElementsByteSize020a8f60`, and that function returns `count * 64`. The USA file header is `0x000001B6` (count 438); therefore this overlay allocates and copies exactly 28,032 body bytes as 438 64-byte entries. This is direct read/deserialization evidence from the runtime battle overlay.
4. Independently, `func_020a8fd0` declares a 64-byte `Struct020a9304` with the matching layout: six u16 values at `+0x00..+0x0B`, u32 at `+0x0C`, 24 bytes at `+0x10..+0x27`, u32s at `+0x28/+0x2C`, bytes at `+0x30/+0x31`, and six u16s at `+0x32..+0x3D`, then two bytes of compiler padding. It binary-searches entries by the first u16 and copies selected 64-byte records. This corroborates the row shape; the direct path in steps 1-3 already proves the file is read.

Pinned source links: [overlay loader at ZevyaDev/dqix-decomp@e40c44b](https://github.com/ZevyaDev/dqix-decomp/blob/e40c44b35bc9583a8a0afaca2e8751f8da294533/src/Combat/Overlay_17/017_0219fda0.cpp), [64-byte deserializer](https://github.com/ZevyaDev/dqix-decomp/blob/e40c44b35bc9583a8a0afaca2e8751f8da294533/src/Combat/Main/DeserializeElementBuffers020a8e9c.cpp), and [count-times-64 size function](https://github.com/ZevyaDev/dqix-decomp/blob/e40c44b35bc9583a8a0afaca2e8751f8da294533/src/Combat/Main/GetElementsByteSize020a8f60.cpp). The DQ9Recompiled hooks inspected read `mon_btldata`/`mon_data` for their companion report and `mon_data` for extra-monster mapping; they were not evidence for this runtime path. `DqixGameplayData.cs` remains a raw stride-64 preview; Generator 1.4 adds the verified and corroborated fields below to the semantic index. The reader's data model parses their values and provenance; the Avalonia shell, rendering code, and coverage ledger were not changed.

The overlay read proves the consumer and its record stride. It does not by itself prove which downstream battle operations read every byte; the three Unknown slices below remain unresolved at the byte-semantics level.

## Semantic index fields and consumer contract

Generator 1.4 adds an optional top-level `MonsterData` object to each monster entity. Its
`Fields` object contains `internalMonsterId`, `bestiaryNumber`, `localizedNames`, `modelCode`,
`maxHp`, `maxMp`, `attack`, `defence`, `agility`, `experience`, `gold`, `elementResistances`,
`plainAttackResistance`, `ailmentResistances`, `commonDrop`, `rareDrop`, `extraActions`, and
`actionNumbers`. Existing `Internal` and `Metadata` fields keep their names, types, and meanings.

Every field entry has `Value`, `Type`, `Unit`, `State`, and `Provenance`. Provenance contains
`SourceTable`, `Offset`, `InternalIdJoin`, and `Note`. Optional `DisplayValue` is presentation-only;
the raw value remains authoritative. Stats cite their exact `mon_btldata.nat` offset and the
matching `mon_moddata.nat` offset in the note. Resistance, extra-action, and action-number fields
retain their Corroborated state and cite their source offsets. Drop values retain numeric item IDs
and chance steps; step 7 carries `DisplayValue: "Never"`. Action numbers remain numeric. The three
Unknown slices are not serialized into the default `Fields` object.

Consumers read `SEMANTIC_INDEX/semantic-index.json` and check
`SEMANTIC_INDEX/semantic-index.manifest.json` for complete status and matching ROM identity.
Agent 2's reader/browser path is `src/DqixDesktop/Data/DqixSemanticIndex.cs` and
`src/DqixDesktop/Shell/DqixMonsterPage.cs`; the reader exposes values and provenance through
`DqixSemanticEntity.MonsterDataFields`. Agent 3's UI consumes the same JSON contract. Presentation
does not need to read the ROM tables directly.

## References and provenance

- DQIX wiki, [Monsters](https://github.com/DQIX/wiki/blob/main/Monsters.md),
  [Battle Resolution](https://github.com/DQIX/wiki/blob/main/Battle-Resolution.md), and
  [Battle AI](https://github.com/DQIX/wiki/blob/main/Battle-AI.md). license terms were not separately confirmed for this wiki repository; its monster
  layout text is EU-oriented, so this report only accepts claims independently checked on USA bytes.
- DQ9Recompiled, [source repository](https://github.com/birabittoh/DQ9Recompiled),
  [MIT license](https://github.com/birabittoh/DQ9Recompiled/blob/main/LICENSE), and
  [companion data/monster notes](https://github.com/birabittoh/DQ9Recompiled/tree/main/res/monsters).
  Its documentation describes the original game data as the source for base monsters and added
  monsters as extension records.
- The companion's public static pack was read from
  `https://companion.birabittoh.duckdns.org/packs/dq9/data/game.json` and
  `https://companion.birabittoh.duckdns.org/packs/dq9/data/text.en.json`. The companion app source
  repository (`birabittoh/recomp-companion`) had no published license file in the inspected GitHub
  metadata; the pack endpoint itself showed no separate license notice. Treat it as a credited
  comparison source, not a relicensed data source.
- USA decompilation source: [DQIX/dqix-decomp](https://github.com/DQIX/dqix-decomp) (Unlicense).
  The pinned overlay-17 source proves that `mon_moddata.nat` is loaded and split into 64-byte records.
- Related pinned USA code evidence: [dqix-monster-naming-pilot-sources.json](../../data/dqix-monster-naming-pilot-sources.json),
  pinned to ZevyaDev/dqix-decomp commit `e40c44b35bc9583a8a0afaca2e8751f8da294533` (Unlicense).

## Reassessed unknowns

Three field slices remain Unknown after direct cross-checks against USA bytes, companion arrays, the DQIX wiki, and the pinned decomp:

1. `+0x0C bits 12-19` (selected source bits 11-18): exact transfer from `mon_btldata +0x10` is verified for all 438, but the wiki and inspected runtime source do not assign semantics to these source bits. Resolving them needs an instruction-level read/use trace from the loaded record or a decomp annotation tied to the relevant bit tests.
2. `+0x0C bits 20-21` (selected source bits 3-4): same exact transfer proof, with no field-level use found in the inspected descriptions/code. Resolving them needs a decoded use site or runtime register/memory trace.
3. `+0x26..+0x27`: both are zero in all 438 rows and exactly copy `mon_btldata +0x82..+0x83`. The wiki calls those bytes copied beside the resistances but not established; the 64-byte native struct keeps them inside a 24-byte block without naming their individual roles. Resolving them needs a field-specific access trace or a trustworthy decomp description.

Three earlier unknowns are settled: `+0x17` is corroborated as element 8/plain Attack resistance (100 for all 438 in the USA data, also stated by the wiki); `+0x3E..+0x3F` are verified tail padding of the 64-byte C struct. `+0x0F` is not a separate field; it is within the packed u32 at `+0x0C`.
